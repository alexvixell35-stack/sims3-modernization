// Release combine (docs/1020 §6-7): joins the two edition manifests (EA laptop, Steam laptop) of one release into one publish set,
// with no agent in the loop. Pure checks here; a GitHub Actions job on the dev repo (or either laptop) runs the CLI.
//   node tools/release/release-combine.ts --sha <rc sha> --tag vX.Y.Z --manifests <dir with ea.json + steam.json> --assets <assets.json>
//        [--pre-gate <pre-gate.json of --sha>] [--repo <checkout>]    exit 0 = publish set printed; 1 = one reason line + resume
//   node tools/release/release-combine.ts --classify <from sha> <to sha>   diff class between two shas (product | texts | tools)
//   node tools/release/release-combine.ts --self-check
// assets.json: [{ "name": "...", "sha256": "..." }] of the draft release on the dev repo (gh release view --json assets, digests added).
// The combine never builds, gates, tags or publishes: publishing stays `publish-public.ts release ... --yes` after Rodney's one OK.
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
// mutant: ["product path missed","/^(mods|native)\\//.test(p) ||","false ||"]
// mutant: ["texts counted as tools","if (TEXTS.some(r => r.test(p))) worst = worst === 'product' ? worst : 'texts';","if (false) worst = 'texts';"]
// mutant: ["branch name accepted as base","!/^[0-9a-f]{40}$/.test(m.gate.base ?? '')","false"]
// mutant: ["product diff carried over","if (cls === 'product') return stop(","if (false) return stop("]
// mutant: ["FAIL verdict accepted","m.gate.verdict !== 'PASS'","false"]
// mutant: ["start test skipped for a gated build","if (!carried && m.startTest?.verdict !== 'PASS')","if (false)"]
// mutant: ["asset hash not compared","if (!a || a.sha256 !== x.sha256)","if (!a)"]
// mutant: ["editions on different sources","if (ea.fixes.srcDigest !== st.fixes.srcDigest","if (false"]
// mutant: ["pre-gate of another sha","pre.sha !== sha","false"]
// mutant: ["partial pre-gate accepted","!/^P1-P[78]$/.test(pre.range)","false"]

export type Edition = 'ea' | 'steam';
export type Artifact = { name: string; sha256: string; kind: 'ts3fixes' | 'asi' | 'ini' | 'zip'; tuningDigest?: string; srcDigest?: string; version?: string };
export type Manifest = {
  schema: 1; edition: Edition; tag: string; sourceSha: string;          // the release branch sha the laptop built and gated
  game: string;                                                         // "Steam 1.67" | "EA app 1.69.47"
  gate: { verdict: 'PASS' | 'FAIL'; base: string; fullTiming: boolean; selftestTree: string; auditNow: string; logSha256: string };
  startTest?: { verdict: 'PASS' | 'FAIL'; queue: string; logSha256: string };
  preGate: { verdict: 'PASS' | 'FAIL'; sha256: string };               // the edition's own pre-gate record (built package included)
  artifacts: Artifact[];                                                // uploaded as draft-release assets, never as git blobs
  carriedFrom?: string;                                                 // set by the combine, never by a laptop
};
export type DiffClass = 'product' | 'texts' | 'tools';
// what the game loads or CI builds into a shipped file; a change here voids both editions' gates
const PRODUCT = [/^tools\/setup\/(build-fixes\.ts|fixes\.json)$/, /^tools\/ea-ini\.ts$/, /^tools\/ini-sections\.json$/, /^\.github\/workflows\/build\.yml$/];
// player-facing release texts: no game gate, but Rodney's OK names their digest (docs/1020 §4)
const TEXTS = [/^CHANGELOG\.md$/, /^README\.md$/, /^docs\/PLAYERS\.md$/, /^docs\/release-notes\//, /^release\/mts\//];
export function classify(paths: string[]): DiffClass {
  let worst: DiffClass = 'tools';
  for (const p of paths) {
    if (/^(mods|native)\//.test(p) || PRODUCT.some(r => r.test(p))) return 'product';
    if (TEXTS.some(r => r.test(p))) worst = worst === 'product' ? worst : 'texts';
  }
  return worst;
}
export const changedPaths = (repo: string, from: string, to: string) =>
  execFileSync('git', ['-C', repo, 'diff', '--name-only', '--no-renames', `${from}`, `${to}`], { windowsHide: true, encoding: 'utf8', maxBuffer: 1 << 28 }).split('\n').filter(Boolean);

export function validate(m: any, edition: Edition): string[] {
  const bad: string[] = [], hex = (n: number) => new RegExp(`^[0-9a-f]{${n}}$`);
  if (m?.schema !== 1) bad.push('schema is not 1');
  if (m?.edition !== edition) bad.push(`edition is ${m?.edition}, file says ${edition}`);
  if (!hex(40).test(m?.sourceSha ?? '')) bad.push('sourceSha is not a full sha');
  if (!m?.gate || !/^[0-9a-f]{40}$/.test(m.gate.base ?? '')) bad.push('gate.base is not a full sha (a branch name as base is not reproducible)');
  if (m?.gate && !m.gate.fullTiming) bad.push('gate is not --full-timing');
  if (!Array.isArray(m?.artifacts) || !m.artifacts.length) bad.push('no artifacts');
  for (const a of m?.artifacts ?? []) if (!hex(64).test(a?.sha256 ?? '') || !a?.name) bad.push(`artifact ${a?.name ?? '?'}: name and sha256 needed`);
  if (!(m?.artifacts ?? []).some((a: Artifact) => a.kind === 'ts3fixes' && a.tuningDigest && a.srcDigest)) bad.push('no ts3fixes artifact with tuningDigest + srcDigest');
  return bad;
}

export type CombineIn = { sha: string; tag: string; manifests: Partial<Record<Edition, Manifest>>; assets: { name: string; sha256: string }[];
  classOf: (from: string, to: string) => DiffClass; preGate?: { sha: string; verdict: string; range?: string } };
export type CombineOut = { ok: true; publish: Artifact[]; notes: string[] } | { ok: false; reason: string; resume: string };

export function combine(c: CombineIn): CombineOut {
  const notes: string[] = [], { sha } = c;
  const stop = (reason: string, resume: string): CombineOut => ({ ok: false, reason, resume });
  const pre = c.preGate;
  if (!pre || pre.sha !== sha || pre.verdict !== 'PASS' || (pre.range !== undefined && !/^P1-P[78]$/.test(pre.range))) return stop(`no PASS pre-gate record for ${sha.slice(0, 10)}`, `node tools/release/pre-gate.ts --ref ${sha} --tag ${c.tag} ... --json pre-gate.json`);
  const got: Partial<Record<Edition, Manifest>> = {};
  for (const e of ['ea', 'steam'] as Edition[]) {
    const m = c.manifests[e];
    if (!m) return stop(`no ${e} manifest`, `${e === 'ea' ? 'EA' : 'Steam'} laptop: node tools/release/release-edition.ts ${c.tag} --sha ${sha}`);
    const bad = validate(m, e);
    if (bad.length) return stop(`${e} manifest: ${bad[0]}`, `${e === 'ea' ? 'EA' : 'Steam'} laptop: node tools/release/release-edition.ts ${c.tag} --sha ${sha}`);
    if (m.tag !== c.tag) return stop(`${e} manifest is for ${m.tag}, not ${c.tag}`, `${e} laptop: release-edition.ts ${c.tag} --sha ${sha}`);
    if (m.gate.verdict !== 'PASS') return stop(`${e} gate is ${m.gate.verdict}`, `fix, then ${e} laptop: release-edition.ts ${c.tag} --sha <new sha>`);
    let carried: string | undefined;
    if (m.sourceSha !== sha) {
      const cls = c.classOf(m.sourceSha, sha);
      if (cls === 'product') return stop(`${e} manifest is for ${m.sourceSha.slice(0, 10)}; ${m.sourceSha.slice(0, 10)}..${sha.slice(0, 10)} changes product files: both editions re-gate`, `${e} laptop: release-edition.ts ${c.tag} --sha ${sha}`);
      carried = m.sourceSha; notes.push(`${e}: gate of ${m.sourceSha.slice(0, 10)} carried over (${cls} diff)`);
    }
    if (!carried && m.startTest?.verdict !== 'PASS') return stop(`${e} start test is ${m.startTest?.verdict ?? 'missing'}`, `${e} laptop: release-edition.ts ${c.tag} --sha ${sha} --from start-test`);
    if (m.preGate?.verdict !== 'PASS') return stop(`${e} edition pre-gate (built package) is ${m.preGate?.verdict ?? 'missing'}`, `${e} laptop: release-edition.ts ${c.tag} --sha ${sha}`);
    for (const x of m.artifacts) {
      const a = c.assets.find(y => y.name === x.name);
      if (!a || a.sha256 !== x.sha256) return stop(`${e} artifact ${x.name}: ${a ? `asset sha256 ${a.sha256.slice(0, 12)} != manifest ${x.sha256.slice(0, 12)}` : 'not uploaded to the draft'}`, `${e} laptop: release-edition.ts ${c.tag} --sha ${sha} --from upload`);
    }
    got[e] = { ...m, ...(carried ? { carriedFrom: carried } : {}) };
  }
  const fx = (m: Manifest) => m.artifacts.find(a => a.kind === 'ts3fixes')!, ea = { fixes: fx(got.ea!) }, st = { fixes: fx(got.steam!) };
  // one package ships for both editions (v0.3.5: the Steam-built file): both must be built from the same source with the same tuning
  if (ea.fixes.srcDigest !== st.fixes.srcDigest || ea.fixes.tuningDigest !== st.fixes.tuningDigest)
    return stop(`the editions built different ts3fixes (srcDigest ${ea.fixes.srcDigest!.slice(0, 12)} / ${st.fixes.srcDigest!.slice(0, 12)}, tuning ${ea.fixes.tuningDigest!.slice(0, 12)} / ${st.fixes.tuningDigest!.slice(0, 12)})`, 'both laptops: release-edition.ts on the same sha');
  const eaZip = got.ea!.artifacts.find(a => a.kind === 'zip');
  if (!eaZip) return stop('ea manifest has no ts3native-ea169 zip', `EA laptop: release-edition.ts ${c.tag} --sha ${sha}`);
  // the Steam ts3native zip is built by the public tag's CI and checked by publish-public.ts (verifyZip); not part of this set
  return { ok: true, publish: [{ ...st.fixes, name: 'ts3fixes.package' }, { ...eaZip, name: `ts3native-ea169-${c.tag}.zip` }], notes };
}

// ---------------------------------------------------------------- self-check
function selfCheck(): void {
  assert.equal(classify(['docs/1020-release-flow.md', 'tools/publish-public.ts', 'tools/harness/queues/x.json']), 'tools');
  assert.equal(classify(['tools/publish-public.ts', 'docs/PLAYERS.md']), 'texts', 'v0.3.5 final-5 -> final-6 shape (PLAYERS line + tool)');
  assert.equal(classify(['CHANGELOG.md', 'mods/ts3fixes/src/Fixes.cs']), 'product');
  assert.equal(classify(['native/ts3native/ts3native.ini']), 'product', 'the shipped ini');
  assert.equal(classify(['tools/setup/build-fixes.ts']), 'product', 'the tuning template is the package defaults');
  assert.equal(classify(['.github/workflows/build.yml']), 'product', 'CI builds the public asi');
  assert.equal(classify([]), 'tools');
  const S = (c: string) => c.repeat(40), H = (c: string) => c.repeat(64), sha = S('a'), old = S('b');
  const fixes = (src = 'c', tun = 'd'): Artifact => ({ name: 'ts3fixes.package', kind: 'ts3fixes', sha256: H('1'), tuningDigest: H(tun), srcDigest: H(src) });
  const man = (e: Edition, o: Partial<Manifest> = {}): Manifest => ({ schema: 1, edition: e, tag: 'v0.3.6', sourceSha: sha, game: e === 'ea' ? 'EA app 1.69.47' : 'Steam 1.67',
    gate: { verdict: 'PASS', base: S('e'), fullTiming: true, selftestTree: S('f'), auditNow: '2026-12-15T00:00:00Z', logSha256: H('2') },
    startTest: { verdict: 'PASS', queue: 'release-start', logSha256: H('3') }, preGate: { verdict: 'PASS', sha256: H('4') },
    artifacts: e === 'ea' ? [{ ...fixes(), sha256: H('5') }, { name: 'ts3native-ea169.zip', kind: 'zip', sha256: H('6') }] : [fixes()], ...o });
  const assets = [{ name: 'ts3fixes.package', sha256: H('1') }, { name: 'ts3native-ea169.zip', sha256: H('6') }];
  // the EA package is named differently on the draft in real use; here both editions' packages share the name, so give the EA one its own
  const eaMan = (o: Partial<Manifest> = {}) => { const m = man('ea', o); m.artifacts[0] = { ...m.artifacts[0], name: 'ts3fixes-ea169.package' }; return m; };
  const all = [...assets, { name: 'ts3fixes-ea169.package', sha256: H('5') }];
  const base: CombineIn = { sha, tag: 'v0.3.6', manifests: { ea: eaMan(), steam: man('steam') }, assets: all, classOf: () => 'tools', preGate: { sha, verdict: 'PASS' } };
  const ok = combine(base);
  assert.ok(ok.ok, JSON.stringify(ok)); if (ok.ok) assert.deepEqual(ok.publish.map(a => a.name), ['ts3fixes.package', 'ts3native-ea169-v0.3.6.zip']);
  const why = (c: Partial<CombineIn>) => { const r = combine({ ...base, ...c }); return r.ok ? 'ok' : r.reason; };
  assert.match(why({ preGate: undefined }), /no PASS pre-gate/); assert.match(why({ preGate: { sha, verdict: 'PASS', range: 'P1-P3' } }), /no PASS pre-gate/, 'a partial pre-gate (--until) is not enough'); assert.match(why({ preGate: { sha: old, verdict: 'PASS' } }), /no PASS pre-gate/, 'pre-gate of another sha');
  assert.match(why({ manifests: { ea: eaMan() } }), /no steam manifest/);
  assert.match(why({ manifests: { ea: eaMan(), steam: man('steam', { gate: { ...man('steam').gate, base: 'master' } }) } }), /gate\.base is not a full sha/, 'local branch name as base refused');
  assert.match(why({ manifests: { ea: eaMan(), steam: man('steam', { gate: { ...man('steam').gate, verdict: 'FAIL' } }) } }), /steam gate is FAIL/);
  assert.match(why({ manifests: { ea: eaMan(), steam: man('steam', { startTest: undefined }) } }), /steam start test is missing/);
  assert.match(why({ assets }), /ea artifact ts3fixes-ea169\.package: not uploaded/);
  assert.match(why({ assets: all.map(a => a.name === 'ts3fixes.package' ? { ...a, sha256: H('9') } : a) }), /asset sha256 999999999999 != manifest/);
  assert.match(why({ manifests: { ea: eaMan({ artifacts: [{ ...fixes('x'), name: 'ts3fixes-ea169.package', sha256: H('5') }, { name: 'ts3native-ea169.zip', kind: 'zip', sha256: H('6') }] }), steam: man('steam') } }), /different ts3fixes/);
  // a new sha: the Steam manifest of the old sha carries over for a tools or texts diff, never for a product diff
  const moved = { manifests: { ea: eaMan(), steam: man('steam', { sourceSha: old, startTest: undefined }) } };
  assert.match(why({ ...moved, classOf: () => 'product' }), /changes product files: both editions re-gate/);
  const carried = combine({ ...base, ...moved, classOf: () => 'texts' });
  assert.ok(carried.ok && carried.notes[0].includes('carried over (texts diff)'), JSON.stringify(carried));
  console.log('release-combine self-check ok');
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  const { values: a, positionals: p } = parseArgs({ allowPositionals: true, options: { sha: { type: 'string' }, tag: { type: 'string' }, manifests: { type: 'string' }, assets: { type: 'string' },
    'pre-gate': { type: 'string' }, repo: { type: 'string' }, classify: { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
  const repo = a.repo ?? resolve(import.meta.dirname, '..', '..');
  if (a['self-check']) selfCheck();
  else if (a.classify && p.length === 2) console.log(classify(changedPaths(repo, p[0], p[1])));
  else if (a.sha && a.tag && a.manifests && a.assets) {
    const rd = (f: string) => { try { return JSON.parse(readFileSync(f, 'utf8')); } catch { return undefined; } };
    const r = combine({ sha: a.sha, tag: a.tag, manifests: { ea: rd(join(a.manifests, 'ea.json')), steam: rd(join(a.manifests, 'steam.json')) }, assets: rd(a.assets) ?? [],
      classOf: (f, t) => classify(changedPaths(repo, f, t)), preGate: a['pre-gate'] ? rd(a['pre-gate']) : undefined });
    if (!r.ok) { console.log(`COMBINE STOP: ${r.reason}\nresume: ${r.resume}`); process.exit(1); }
    for (const n of r.notes) console.log(`note: ${n}`);
    console.log(`COMBINE OK ${a.tag} ${a.sha.slice(0, 10)}: ${r.publish.map(x => `${x.name} ${x.sha256.slice(0, 12)}`).join(', ')}`);
  } else { console.error('usage: release-combine.ts --sha <sha> --tag vX.Y.Z --manifests <dir> --assets <json> [--pre-gate <json>] | --classify <from> <to> | --self-check'); process.exit(2); }
}

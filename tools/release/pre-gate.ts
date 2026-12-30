// Release pre-gate (docs/1020 §3): every check that can fail at publish time, run on the release-candidate sha BEFORE the first game
// gate, so a tool-chain fault costs minutes instead of two gates (v0.3.5: four such faults surfaced one at a time after both gates).
//   node tools/release/pre-gate.ts --ref <sha> --tag vX.Y.Z --prev-ini <shipped ts3native.ini> --prev-package <shipped ts3fixes.package>
//        [--native-version V (default: TS3NATIVE_VERSION at <ref>)] [--package <built ts3fixes.package>]... [--public-paths <file> (default: the files of the fetched refs/remotes/pub/main)]
//        [--from P<n>] [--until P<n>] [--json <out file>] [--publish-dry-run]
//   node tools/release/pre-gate.ts --self-check
// Exit 0 = every check passed; 1 = the first failing check, printed as ONE reason line plus a resume command; 2 = usage.
// Checks, in order (cheap first). The tree, its data and its own check functions come from <ref> (`git archive`): the RC sha is what
// publishes, so its own publish-public.ts / release-defaults-check.ts judge it. Only the CI job runners fall back to this file's
// copy when <ref> predates them (the jobs themselves are always <ref>'s .github/workflows/build.yml).
//   P1 tree      no built or kit file in the tree (release assets only)
//   P2 version   tag form; --native-version equals the source version; a CI-style zip of the source version passes <ref>'s verifyZip
//                (v0.3.5 fault 5: rcBase kept -v035rc1, publish stopped after the tag)
//   P3 tuning    <ref>'s verifyPackage + pinnedTuningOff on the tuning template (tools/setup/build-fixes.ts) and on every --package
//                (fault 1: kCloudedSaveComplete pinned True, the release ships False)
//   P4 defaults  <ref>'s release-defaults check against the previous release's shipped ini and package
//   P5 strip     <ref>'s public strip lists applied, personal-name scrub, guard patterns, secret scan: what the public tree would be
//   P6 ci-node   the public CI `node` job of <ref>'s build.yml on the stripped tree, CI=true (fault 2: selftest-all named a stripped hook)
//   P7 ci-release the public CI `release` job scripts on the stripped tree, gh/zip/sha256sum stubbed (fault 3: PLAYERS.md, tag-only job)
//   P8 publish   only with --publish-dry-run: `publish-public.ts release <tag> --ref <ref>` dry run (reads the public repo, never --yes)
// No step reads the clock: the verdict depends on <ref> and the named inputs only (docs/1020 §5).
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, relative, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
import * as own from '../publish-public.ts';
import { zip } from '../mts-zip.ts';
import { FEATURES } from '../release-features.ts';
import { cleanGitEnv } from '../git-env.ts';
// mutant: ["first fail does not stop","if (!r.ok) return { sha, checks: out, failed: r };","if (false) return { sha, checks: out, failed: r };"]
// mutant: ["--from runs earlier checks","if (idx(c.id) < idx(from) && c.id !== 'P5') continue;","if (false) continue;"]
// mutant: ["--until ignored","if (idx(c.id) > idx(until)) break;","if (false) break;"]
// mutant: ["version mismatch accepted","if (o.nativeVersion && o.nativeVersion !== src) return","if (false) return"]
// mutant: ["tag form not checked","if (!/^v\\d+\\.\\d+\\.\\d+$/.test(o.tag)) return","if (false) return"]
// mutant: ["template pins skipped","...pins(m.parseTuning(tpl), 'tools/setup/build-fixes.ts'), ","...[], "]
// mutant: ["built package not checked","for (const p of o.packages) {","for (const p of [] as string[]) {"]
// mutant: ["guard hits ignored","if (hits.length) return","if (false) return"]
// mutant: ["guard read after the strip","[existsSync(baseF) ? JSON.parse(readFileSync(baseF, 'utf8')) : {}, extra]","[{}, extra]"]
// mutant: ["node job without CI=true","{ ...process.env, CI: 'true' }","{ ...process.env }"]
// mutant: ["publish dry run with --yes","'--message', `${o.tag} pre-gate dry run`];","'--message', `${o.tag} pre-gate dry run`, '--yes'];"]
// mutant: ["P8 tested ini dropped","if (o.ini) args.push('--ini', o.ini);","if (o.ini) args.push('--no-ini', o.ini);"]
// mutant: ["P8 extra strip list dropped","args.push('--strip-extra', o.stripExtra","args.push('--no-strip-extra', o.stripExtra"]
// mutant: ["P8 missing ini accepted","if (!o.ini) return fail('P8'","if (false) return fail('P8'"]

export type Check = { id: string; ok: boolean; detail: string };
export type Opts = { repo: string; ref: string; tag: string; nativeVersion?: string; prevIni?: string; prevPkg?: string; packages: string[]; ini?: string; stripExtra?: string;
  publicPaths?: string[]; from?: string; until?: string; publishDryRun?: boolean; run?: (cmd: string, args: string[], cwd: string, env?: NodeJS.ProcessEnv) => void };
// Default for --public-paths: the files of the last fetched public main (refs/remotes/pub/main). The real publish judges the paths the public
// repo already holds as public (a hook the contributors run stays); without this P5 failed on them offline. None fetched = none exempt.
function pubPathsFromRef(repo: string): string[] | undefined {
  try { return execFileSync('git', ['-c', 'core.quotePath=false', 'ls-tree', '-r', '--name-only', 'refs/remotes/pub/main'], { cwd: repo, encoding: 'utf8', maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'], windowsHide: true }).split('\n').filter(Boolean); } catch { return undefined; }
}
export const IDS = ['P1', 'P2', 'P3', 'P4', 'P5', 'P6', 'P7', 'P8'] as const;
const idx = (id: string) => IDS.indexOf(id as any);
const BIG = { maxBuffer: 1 << 30, windowsHide: true };
const sha256 = (b: Buffer | string) => createHash('sha256').update(b).digest('hex');

// the release define (not the TS3N_RFTEST one): the last `#define TS3NATIVE_VERSION "..."` of ts3native.cpp
export function sourceVersion(cpp: string): string | undefined {
  const all = [...cpp.matchAll(/^#define TS3NATIVE_VERSION "([^"]+)"/gm)].map(m => m[1]);
  return all.filter(v => !/rftest/i.test(v)).at(-1);
}
// the header line the asi logs (ts3native.cpp: Log("ts3native " TS3NATIVE_VERSION " %04d-..."), as bytes in a stand-in asi
export const fakeAsi = (v: string) => Buffer.from(`\0\0ts3native ${v} %04d-%02d-%02d %02d:%02d:%02d\0`, 'latin1');

// git archive <ref> into a fresh folder
export function extract(repo: string, ref: string, dir: string): string {
  const sha = execFileSync('git', ['-C', repo, 'rev-parse', '--verify', `${ref}^{commit}`], { windowsHide: true, ...BIG, encoding: 'utf8' }).trim();
  const tar = join(dir, 'src.tar'), tree = join(dir, 'tree');
  mkdirSync(tree, { recursive: true });
  execFileSync('git', ['-C', repo, 'archive', '--format=tar', '-o', tar, sha], { ...(BIG), windowsHide: true });
  execFileSync('tar', ['-xf', '../src.tar'], { windowsHide: true, ...BIG, cwd: tree }); // relative: GNU tar reads "C:" as a remote host
  rmSync(tar);
  return sha;
}
const walk = (d: string, out: string[] = []): string[] => { for (const e of readdirSync(d, { withFileTypes: true })) { if (e.name === '.git') continue; const p = join(d, e.name); if (e.isDirectory()) walk(p, out); else if (e.isFile()) out.push(p); } return out; };
async function load(tree: string, file: string): Promise<any> { const f = join(tree, file); return existsSync(f) ? import(pathToFileURL(f).href) : {}; }
const pick = (m: any, name: string) => typeof m[name] === 'function' ? m[name] : (own as any)[name];

export async function preGate(o: Opts, work: string): Promise<{ sha: string; checks: Check[]; failed?: Check }> {
  cleanGitEnv();
  const tree = join(work, 'tree'), sha = extract(o.repo, o.ref, work);
  const pp = await load(tree, 'tools/publish-public.ts'), rd = await load(tree, 'tools/release-defaults-check.ts');
  const m = { ...rd, verifyPackage: pp.verifyPackage, verifyZip: pp.verifyZip };
  const read = (p: string) => readFileSync(join(tree, p), 'latin1');
  const runner = o.run ?? ((cmd, args, cwd, env) => { execFileSync(cmd, args, { windowsHide: true, ...BIG, cwd, env, stdio: ['ignore', 'pipe', 'pipe'] }); });
  // the failing self-checks by name (selftest-all prints `  FAIL    <file> --self-check (..)`), else the last error-looking line
  const tail = (e: any) => { const ls = [e?.stdout, e?.stderr].map(x => String(x ?? '').trim()).filter(Boolean).join('\n').split('\n');
    const f = ls.filter(l => /^\s*FAIL\s+\S/.test(l)).map(l => l.trim().replace(/\s+/g, ' ')); return f.length ? f.slice(0, 4).join('; ') : ls.filter(l => /FAIL|Error|error|not /.test(l)).slice(-1)[0] ?? String(e?.message ?? e).split('\n')[0]; };
  const checks: { id: string; run: () => string | Check }[] = [
    { id: 'P1', run: () => { const b = own.binaryPaths(walk(tree).map(f => relative(tree, f).replaceAll('\\', '/'))); return b.length ? fail('P1', `built or kit files in the tree: ${b.slice(0, 3).join(', ')}`) : `${sha.slice(0, 10)}: no built files`; } },
    { id: 'P2', run: () => {
      if (!/^v\d+\.\d+\.\d+$/.test(o.tag)) return fail('P2', `tag ${o.tag}: want vX.Y.Z`);
      const src = sourceVersion(read('native/ts3native/ts3native.cpp'));
      if (!src) return fail('P2', 'no TS3NATIVE_VERSION define in native/ts3native/ts3native.cpp');
      if (o.nativeVersion && o.nativeVersion !== src) return fail('P2', `--native-version ${o.nativeVersion} is not the source version ${src}`);
      try { m.verifyZip(zip([['ts3native.asi', fakeAsi(src)], ['ts3native.ini', Buffer.from(read('native/ts3native/ts3native.ini'), 'latin1')]]), o.nativeVersion ?? src, Buffer.from(read('native/ts3native/ts3native.ini'), 'latin1')); }
      catch (e: any) { return fail('P2', `the publish zip check refuses the source version ${src}: ${String(e.message).split('\n')[0]}`); }
      return `${o.tag}, ts3native ${src}: the publish zip check accepts it`;
    } },
    { id: 'P3', run: () => {
      const tpl = read('tools/setup/build-fixes.ts'), ini = m.parseIni(read('native/ts3native/ts3native.ini'));
      // (tuning, ini, where) since a0fe7aac4; before it (tuning, where), the v0.3.5 final-3 shape
      const pins = (t: Record<string, string>, where: string): string[] => m.pinnedTuningOff.length >= 3 ? m.pinnedTuningOff(t, ini, where) : m.pinnedTuningOff(t, where);
      const bad = [...pins(m.parseTuning(tpl), 'tools/setup/build-fixes.ts'), ...m.verifyPackage(Buffer.from(tpl, 'latin1'), read('native/ts3native/ts3native.ini'), tpl)];
      for (const p of o.packages) { const b = readFileSync(p); bad.push(...pins(m.parseTuning(b.toString('latin1')), p), ...m.verifyPackage(b, read('native/ts3native/ts3native.ini'), tpl)); }
      return bad.length ? fail('P3', `package tuning: ${bad[0]}${bad.length > 1 ? ` (+${bad.length - 1} more)` : ''}`) : `tuning template${o.packages.length ? ` + ${o.packages.length} built package(s)` : ''}: shortcuts, release-features tunables, pinned keys ok`;
    } },
    { id: 'P4', run: () => {
      if (!o.prevIni || !o.prevPkg) return fail('P4', 'needs --prev-ini and --prev-package: the previous release\'s shipped ts3native.ini and ts3fixes.package (its public assets)');
      const bad: string[] = m.check(o.prevIni, o.prevPkg, tree);
      return bad.length ? fail('P4', `ON in the previous release, not in this tree: ${bad[0]}${bad.length > 1 ? ` (+${bad.length - 1} more)` : ''}`) : 'everything ON in the previous release is ON here';
    } },
    { id: 'P5', run: () => {
      const extraF = join(tree, 'tools/public-strip-preview.json'), extra = existsSync(extraF) ? JSON.parse(readFileSync(extraF, 'utf8')) : undefined;
      if (!extra) return fail('P5', 'no tools/public-strip-preview.json in the tree: a real publish refuses without the extra strip list');
      const baseF = join(tree, 'tools/public-strip.json'), guard = pick(pp, 'mergeGuard')([existsSync(baseF) ? JSON.parse(readFileSync(baseF, 'utf8')) : {}, extra]); // read before the strip removes the list
      if (!guard.text.length) return fail('P5', 'no guard.text patterns in the strip lists: a real publish refuses');
      const before = walk(tree).length;
      try { (pick(pp, 'publicStrip'))(tree, extra, o.publicPaths ?? []); } catch (e: any) { return fail('P5', String(e.message).split('\n')[0]); }
      const removed = before - walk(tree).length, scrub = pick(pp, 'scrub'), left: string[] = [];
      for (const f of walk(tree)) { const b = readFileSync(f), t = b.toString('latin1'), text = own.isText(b); if (text) { const s = scrub(t); if (s !== t) writeFileSync(f, s, 'latin1'); } for (const _ of pick(pp, 'leftovers')(text ? scrub(t) : t)) left.push(relative(tree, f)); }
      if (left.length) return fail('P5', `personal name left after the scrub: ${left[0]}`);
      const hits: string[] = pick(pp, 'guardHits')(walk(tree).map(f => ({ path: relative(tree, f).replaceAll('\\', '/'), data: readFileSync(f) })), guard, new Set(o.publicPaths ?? []));
      if (hits.length) return fail('P5', `private pattern in the public tree: ${hits[0]}${hits.length > 1 ? ` (+${hits.length - 1} more)` : ''}`);
      return `${removed} files stripped, scrub and guard clean`;
    } },
    { id: 'P6', run: () => {
      const g = (...a: string[]) => execFileSync('git', ['-c', 'user.name=pre-gate', '-c', 'user.email=pre-gate@example.invalid', '-c', 'core.autocrlf=false', ...a], { windowsHide: true, ...BIG, cwd: tree, stdio: 'ignore' });
      if (!existsSync(join(tree, '.git'))) { g('init', '-q', '-b', 'main'); g('add', '-A'); g('commit', '-q', '-m', `pre-gate ${sha.slice(0, 10)}`); }
      const cmds: string[][] = pick(pp, 'ciJobCommands')(read('.github/workflows/build.yml'), 'node');
      for (const args of cmds) { try { runner(process.execPath, args, tree, { ...process.env, CI: 'true' }); } catch (e: any) { return fail('P6', `public CI node job: node ${args.join(' ')}: ${tail(e)}`); } }
      return `public CI node job: ${cmds.length} step(s) green`;
    } },
    { id: 'P7', run: () => { try { return `public CI release job: ${pick(pp, 'releaseJobDry')(tree, o.tag)} run: step(s) green`; } catch (e: any) { const l = String(e.message).split('\n').filter(Boolean); return fail('P7', `public CI release job: ${(l.length > 1 ? l.slice(1) : l).join(' ').slice(0, 300)}`); } } },
    { id: 'P8', run: () => {
      if (!o.publishDryRun) return 'skipped (no --publish-dry-run; P5-P7 ran the same checks offline)';
      if (!o.ini) return fail('P8', 'publish dry run needs --ini <the tested ts3native.ini> (publish-public reads it; its default path is absent in a clean checkout)');
      const args = publishArgs(o, sha);
      try { runner(process.execPath, args, o.repo); } catch (e: any) { return fail('P8', `publish dry run: ${tail(e)}`); }
      return 'publish dry run green (stopped before the first network write)';
    } },
  ];
  const out: Check[] = [], from = o.from ?? 'P1', until = o.until ?? 'P8';
  if (idx(from) < 0 || idx(until) < 0) throw new Error(`--from/--until: want one of ${IDS.join(' ')}`);
  for (const c of checks) {
    if (idx(c.id) > idx(until)) break; // the edition pre-gate on a laptop: --until P3 (version, built package tuning)
    if (idx(c.id) < idx(from) && c.id !== 'P5') continue; // P5 builds the stripped tree P6/P7 read: never skipped once P6+ runs
    let v: string | Check;
    try { v = c.run(); } catch (e: any) { v = fail(c.id, `threw: ${String(e?.message ?? e).split('\n')[0]}`); } // a check that throws is a FAIL with its reason, never a crash
    const r = typeof v === 'string' ? { id: c.id, ok: true, detail: v } : v;
    out.push(r);
    if (!r.ok) return { sha, checks: out, failed: r };
  }
  return { sha, checks: out };
}
const fail = (id: string, detail: string): Check => ({ id, ok: false, detail });
export function publishArgs(o: Opts, sha: string): string[] {
  const args = ['tools/publish-public.ts', 'release', o.tag, '--ref', sha, '--native-version', o.nativeVersion ?? '', '--prev-ini', o.prevIni ?? '', '--prev-package', o.prevPkg ?? '',
    '--package', o.packages[0] ?? join(o.repo, 'tools/setup/build-fixes.ts'), '--message', `${o.tag} pre-gate dry run`];
  // publish-public reads the tested ini (default native/ts3native/out/ts3native.ini, absent in a clean checkout) and the extra strip list (a real push needs it)
  if (o.ini) args.push('--ini', o.ini);
  args.push('--strip-extra', o.stripExtra ?? 'tools/public-strip-preview.json');
  return args; // never --yes: a dry run stops before the first network write
}
export function resumeLine(argv: string[], id: string): string {
  const a = [...argv]; const i = a.indexOf('--from'); if (i >= 0) a.splice(i, 2);
  return `resume: node tools/release/pre-gate.ts ${[...a, '--from', id].join(' ')}`;
}

// ---------------------------------------------------------------- self-check (offline: fixture repos, no public remote)
async function selfCheck(): Promise<void> {
  cleanGitEnv();
  assert.equal(sourceVersion('#ifdef T\n#define TS3NATIVE_VERSION "0.36.189-rftest1"\n#else\n#define TS3NATIVE_VERSION "0.36.350-v035rc1"  // x\n#endif'), '0.36.350-v035rc1', 'release define, not the rftest one');
  assert.equal(sourceVersion('// #define TS3NATIVE_VERSION "1"'), undefined, 'commented define ignored');
  assert.deepEqual(resumeLine(['--ref', 'abc', '--from', 'P2', '--tag', 'v1.2.3'], 'P6').split(' ').slice(-6), ['--ref', 'abc', '--tag', 'v1.2.3', '--from', 'P6']);
  assert.ok(!publishArgs({ repo: '/r', ref: 'x', tag: 'v1.0.0', packages: [] }, 'abc').includes('--yes'), 'dry run only');
  const root = mkdtempSync(join(tmpdir(), 'ts3-pregate-check-'));
  try {
    const repo = join(root, 'repo'); mkdirSync(repo);
    const g = (...a: string[]) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.invalid', ...a], { windowsHide: true, ...BIG, cwd: repo, stdio: 'ignore' });
    const w = (p: string, t: string) => { mkdirSync(resolve(repo, p, '..'), { recursive: true }); writeFileSync(join(repo, p), t); };
    // a small release tree: the real check modules, ini, tuning template and code defaults of this checkout; a small build.yml, PLAYERS.md, CHANGELOG
    for (const f of ['package.json', 'tools/publish-public.ts', 'tools/harness/gh-dev.ts', 'tools/release-defaults-check.ts', 'tools/release-features.ts', 'tools/mts-zip.ts', 'tools/default-branch.ts', 'tools/git-env.ts', 'docs/data/release-default-exceptions.json',
      'native/ts3native/ts3native.ini', 'tools/setup/build-fixes.ts', 'mods/ts3fixes/src/Instantiator.cs'])
      w(f, readFileSync(join(import.meta.dirname, '..', '..', f), 'utf8')
        // the v0.3.5 rcBase (before task R4) and asi reader (cut at the '-'), so the fault-5 case below fails the same way whether
        // or not R4 and the whole-version reader are merged here
        .replace(/^export const rcBase = .*$/m, "export const rcBase = (v: string) => v.replace(/-(rc|m)\\d[0-9a-z]*$/, '');")
        .replace(/^export const asiVersions = .*$/m, "export const asiVersions = (asi: string) => [...asi.matchAll(/ts3native (\\d+\\.\\d+\\.\\d+[a-z]?)\\b/g)].map(m => m[1]);"));
    // this checkout's shipped ini, tuning template and code defaults: a tree that published; `save(off)` = v0.3.5's fault-1 shape
    const tplReal = readFileSync(join(repo, 'tools/setup/build-fixes.ts'), 'utf8'), ini = readFileSync(join(repo, 'native/ts3native/ts3native.ini'), 'latin1');
    const save = (complete: string) => tplReal.replace(/<kCloudedBorn value="\w+"/, '<kCloudedBorn value="True"').replace(/<kCloudedSaveComplete value="\w+"/, `<kCloudedSaveComplete value="${complete}"`);
    assert.ok(/<kCloudedSaveComplete value=/.test(tplReal) && /<kCloudedBorn value=/.test(tplReal), 'fixture: template names both clouding switches');
    w('native/ts3native/ts3native.cpp', '#define TS3NATIVE_VERSION "0.36.350-rc1215a"\n');
    w('tools/public-strip.json', JSON.stringify({ remove: ['private/', 'tools/public-strip.json'], guard: { text: [['private word', 'sec' + 'retword']] } }));
    w('tools/public-strip-preview.json', JSON.stringify({ remove: [] }));
    w('private/notes.md', 'held back\n'); w('docs/PLAYERS.md', '[GC]\nkGoHomeShortcut kBuildingTripShortcut kLotTripShortcut kVirtualHomeShortcut kCloudedBorn kCloudedSaveComplete\n');
    w('CHANGELOG.md', '# Changelog\n\n## v9.9.9\n\nnotes\n');
    w('.github/workflows/build.yml', 'jobs:\n  node:\n    steps:\n      - run: node tools/ok.ts\n  release:\n    steps:\n      - run: |\n          on=$(grep -oE \'k(GoHome|BuildingTrip|LotTrip|VirtualHome)Shortcut\' tools/setup/build-fixes.ts | sort -u)\n          missing=$(for f in $on; do grep -qF "$f" docs/PLAYERS.md || echo "$f"; done)\n          test -z "$missing" || { echo "docs/PLAYERS.md does not list: $missing"; exit 1; }\n');
    w('tools/ok.ts', 'if (process.env.CI !== "true") process.exit(3);\n');
    g('init', '-q', '-b', 'master'); g('add', '-A'); g('commit', '-q', '-m', 'rc');
    const prevIni = join(root, 'prev.ini'), prevPkg = join(root, 'prev.package');
    writeFileSync(prevIni, ini); writeFileSync(prevPkg, Buffer.concat([Buffer.from([0]), Buffer.from(tplReal)]));
    const runs: string[][] = [];
    const run: Opts['run'] = (cmd, args, cwd, env) => { runs.push(args); execFileSync(cmd, args, { windowsHide: true, ...BIG, cwd, env, stdio: 'ignore' }); };
    const base: Opts = { repo, ref: 'HEAD', tag: 'v9.9.9', prevIni, prevPkg, packages: [], run };
    const go = async (o: Partial<Opts> = {}) => { const d = mkdtempSync(join(root, 'w-')); return preGate({ ...base, ...o }, d); };
    let r = await go();
    assert.equal(r.failed, undefined, `green tree passes: ${JSON.stringify(r.failed)}`);
    assert.deepEqual(r.checks.map(c => c.id), [...IDS], 'every check ran in order');
    assert.match(r.checks.find(c => c.id === 'P5')!.detail, /^2 files stripped/, 'the private folder and the strip list were stripped');
    assert.deepEqual(runs.at(-1), ['tools/ok.ts'], 'node job ran with CI=true (tools/ok.ts exits 3 without it)');
    assert.equal((await go({ nativeVersion: '0.36.350-rc1215b' })).failed?.id, 'P2', 'version other than the source refused');
    // fault 5: the release RC suffix -v035rc1 that this rcBase cannot strip: caught on the RC sha, not after the tag
    w('native/ts3native/ts3native.cpp', '#define TS3NATIVE_VERSION "0.36.350-v035rc1"\n'); g('commit', '-qam', 'release rc version');
    r = await go(); assert.equal(r.failed?.id, 'P2', 'rcBase fault caught'); assert.match(r.failed!.detail, /asi version 0\.36\.350, want ts3native 0\.36\.350-v035rc1/);
    w('native/ts3native/ts3native.cpp', '#define TS3NATIVE_VERSION "0.36.350-rc1215a"\n'); g('commit', '-qam', 'rc version');
    assert.equal((await go({ tag: 'v9.9' })).failed?.id, 'P2', 'tag form refused');
    // fault 1: the release ships kCloudedSaveComplete=False while the package turns clouding on
    w('tools/setup/build-fixes.ts', save('False')); g('commit', '-qam', 'clouding on, save switch off');
    r = await go(); assert.equal(r.failed?.id, 'P3', `pinned save switch caught on the template: ${JSON.stringify(r.failed)}`); assert.match(r.failed!.detail, /kCloudedSaveComplete=False/);
    w('tools/setup/build-fixes.ts', tplReal); g('commit', '-qam', 'template back');
    const pkg = join(root, 'built.package'); writeFileSync(pkg, Buffer.concat([Buffer.from([0]), Buffer.from(save('False'))]));
    assert.equal((await go({ packages: [pkg] })).failed?.id, 'P3', 'a built package with the switch off is caught');
    assert.equal((await go({ prevIni: undefined })).failed?.id, 'P4', 'missing previous release refused');
    // guard: a private word in a public file
    w('docs/x.md', 'a SEC' + 'RETWORD b\n'); g('add', '-A'); g('commit', '-qm', 'leak');
    r = await go(); assert.equal(r.failed?.id, 'P5', 'guard pattern caught'); assert.match(r.failed!.detail, /docs\/x\.md: private word/);
    g('rm', '-q', 'docs/x.md'); g('commit', '-qm', 'unleak');
    // fault 2: the node job fails on the stripped tree
    w('tools/ok.ts', 'process.exit(1);\n'); g('commit', '-qam', 'red node job');
    r = await go(); assert.equal(r.failed?.id, 'P6', 'red node job caught'); assert.match(r.failed!.detail, /node tools\/ok\.ts/);
    w('tools/ok.ts', 'if (process.env.CI !== "true") process.exit(3);\n'); g('commit', '-qam', 'green');
    // fault 3: PLAYERS.md misses a shipped switch (the tag-only release job)
    w('docs/PLAYERS.md', '[GC]\nkGoHomeShortcut\n'); g('commit', '-qam', 'players short');
    r = await go(); assert.equal(r.failed?.id, 'P7', `PLAYERS.md caught: ${JSON.stringify(r.failed)}`); assert.match(r.failed!.detail, /does not list: kBuildingTripShortcut/);
    // --from P7 skips P1-P4 and P6 but still strips (P5)
    r = await go({ from: 'P7' }); assert.deepEqual(r.checks.map(c => c.id), ['P5', 'P7'], '--from keeps the strip');
    r = await go({ until: 'P3' }); assert.deepEqual(r.checks.map(c => c.id), ['P1', 'P2', 'P3'], '--until stops after P3');
    // P8 runs publish-public without --yes
    runs.length = 0; w('docs/PLAYERS.md', '[GC]\nkGoHomeShortcut kBuildingTripShortcut kLotTripShortcut kVirtualHomeShortcut\n'); g('commit', '-qam', 'players');
    const seen: string[][] = [];
    const dry = { publishDryRun: true, ini: 'tested.ini', run: (c: string, a: string[], cwd: string, env?: NodeJS.ProcessEnv) => { seen.push(a); if (a[0] !== 'tools/publish-public.ts') execFileSync(c, a, { windowsHide: true, ...BIG, cwd, env, stdio: 'ignore' }); } };
    r = await go(dry);
    assert.equal(r.failed, undefined); assert.ok(seen.some(a => a[0] === 'tools/publish-public.ts' && a[1] === 'release' && !a.includes('--yes')), 'P8: dry run, no --yes');
    const pa = seen.find(a => a[0] === 'tools/publish-public.ts')!;
    assert.equal(pa[pa.indexOf('--ini') + 1], 'tested.ini', 'P8 passes the tested ini'); assert.equal(pa[pa.indexOf('--strip-extra') + 1], 'tools/public-strip-preview.json', 'P8 passes the extra strip list');
    assert.equal(publishArgs({ ...base, stripExtra: 'x.json' }, 'abc').at(-1), 'x.json', 'explicit strip list wins');
    r = await go({ ...dry, ini: undefined }); assert.equal(r.failed?.id, 'P8', 'P8 without --ini refused'); assert.match(r.failed!.detail, /needs --ini/);
  } finally { rmSync(root, { recursive: true, force: true }); }
  console.log('pre-gate self-check ok');
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  const argv = process.argv.slice(2);
  const { values: a } = parseArgs({ args: argv, options: { ref: { type: 'string' }, tag: { type: 'string' }, 'native-version': { type: 'string' }, 'prev-ini': { type: 'string' },
    'prev-package': { type: 'string' }, package: { type: 'string', multiple: true }, 'public-paths': { type: 'string' }, from: { type: 'string' }, until: { type: 'string' }, json: { type: 'string' },
    'publish-dry-run': { type: 'boolean' }, ini: { type: 'string' }, 'strip-extra': { type: 'string' }, 'self-check': { type: 'boolean' } } });
  if (a['self-check']) await selfCheck();
  else if (!a.ref || !a.tag) { console.error('usage: node tools/release/pre-gate.ts --ref <sha> --tag vX.Y.Z --prev-ini <f> --prev-package <f> [--native-version V] [--package <f>]... [--public-paths <f>] [--from P<n>] [--until P<n>] [--json <out>] [--publish-dry-run --ini <tested ts3native.ini> [--strip-extra <json>]] | --self-check'); process.exit(2); }
  else {
    const work = mkdtempSync(join(tmpdir(), 'ts3-pregate-'));
    try {
      const r = await preGate({ repo: resolve(import.meta.dirname, '..', '..'), ref: a.ref, tag: a.tag, nativeVersion: a['native-version'], prevIni: a['prev-ini'], prevPkg: a['prev-package'],
        packages: a.package ?? [], publicPaths: a['public-paths'] ? readFileSync(a['public-paths'], 'utf8').split(/\r?\n/).filter(Boolean) : pubPathsFromRef(resolve(import.meta.dirname, '..', '..')), from: a.from, until: a.until, publishDryRun: !!a['publish-dry-run'], ini: a.ini, stripExtra: a['strip-extra'] }, work);
      for (const c of r.checks) console.log(`pre-gate ${c.id} ${c.ok ? 'ok  ' : 'FAIL'} ${c.detail}`);
      // the record names the sha and the inputs, never a time: the same sha and inputs give the same record
      if (a.json) writeFileSync(a.json, JSON.stringify({ schema: 1, sha: r.sha, tag: a.tag, inputs: { prevIni: a['prev-ini'] && sha256(readFileSync(a['prev-ini'])), prevPkg: a['prev-package'] && sha256(readFileSync(a['prev-package'])), packages: (a.package ?? []).map(p => sha256(readFileSync(p))) },
        verdict: r.failed ? 'FAIL' : 'PASS', range: `${r.checks[0]?.id}-${r.checks.at(-1)?.id}`, checks: r.checks }, null, 1) + '\n');
      if (r.failed) { console.log(`PRE-GATE FAIL ${r.failed.id} ${r.sha.slice(0, 10)}: ${r.failed.detail}\n${resumeLine(argv, r.failed.id)}`); process.exit(1); }
      console.log(`PRE-GATE PASS ${r.sha.slice(0, 10)} ${a.tag} (${r.checks[0]?.id}-${r.checks.at(-1)?.id})`);
    } finally { rmSync(work, { recursive: true, force: true }); }
  }
}

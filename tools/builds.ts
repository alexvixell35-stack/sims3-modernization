// Build database: which ts3native.asi / ts3fixes.package builds exist, so every test can prove it ran the build it names.
//   node tools/builds.ts list
//   node tools/builds.ts add <file> --name <n> [--commit c] [--note ...]        record a parked build (asi or ts3fixes package)
//   node tools/builds.ts add - --kind ts3fixes --sha256 <hex> --commit <c> --name <n> [--note ...]
//        a package that is not on disk (e.g. a published asset): the hash as published, tuning from build-fixes.ts at <c>
//   node tools/builds.ts add <file> --kind apex --name apex.<tag>|ts3wrap.<tag> [--version v] [--commit c] [--note ...]
//        an Apex Radiance fork build (ApexRadiance.asi or ts3wrap.exe): sha only; version from --version or the binary's "Apex Radiance X.Y.Z"
//   node tools/builds.ts add <file> --name ts3native.ini.<set>|ts3agent.package.<set> [--kind ini|ts3agent] [--commit c] [--allow-minimal] [--note ...]
//        an ini or agent package: sha only; the name gives the kind
//   node tools/builds.ts check <file> --expect <name>                            exit 1 when the file is not that build
//   add of a set build (ts3native.asi/ini, ts3fixes, ts3agent .<set>) stamps a lineage: --lineage <l>, else the set's own (or its base
//        set's) lineage, else lineageOf(set); none derivable = refused, so auto-repin and rule 7 always have data (docs/1014 #6)
//   node tools/builds.ts register <set> --lineage <l> [--no-repin]               stamp lineage on the set's entries, then repin.ts --auto <set>:
//        every not-started queue (and a running chain's remaining jobs) on an older set of that lineage moves to <set> (docs/1010)
//   node tools/builds.ts backfill [--dry-run]    stamp set rows a branch added with a builds.ts older than the lineage rule, as add would have
//        done; a set it cannot derive is listed (exit 1): register <set> --lineage <l> --no-repin with the evidence
//   node tools/builds.ts --self-check
// DB: docs/data/builds.json, one entry per line. asi entries are byte-identical builds (sha256 + the `ts3native X.Y.Z`
// version string in the binary). ts3fixes packages are NOT byte-reproducible: csc writes a new PE timestamp, MVID and
// <PrivateImplementationDetails>{guid} name plus a few dependent bytes on every build (2026-10-24: two builds of the same
// source differed in 47 bytes), so a package is identified by tuningDigest = sha256 of its tuning XML resource
// (0x0333406C, instance fnv64("Ts3Fixes.Instantiator"): the release defaults, what went wrong on 2026-10-24) and
// srcDigest = sha256 of `git ls-tree -r <commit> -- mods/ts3fixes/src` (the source blobs it was built from; provenance only,
// it cannot be read back from a package). queue.ts checks asi sha256 + version, and the installed package's tuningDigest.
import { execFileSync, spawnSync } from 'node:child_process';
// mutant: ["pinned agent rebuilt", "return !pin && !(pkg", "return !(pkg"]
// mutant: ["agent pin mismatch accepted", "if (pin && pkg !== pin)", "if (false)"]
// mutant: ["lineage not stamped", "b.lineage = lin; }", "}"]
// mutant: ["lineage change not noted", "b.lineage && b.lineage !== lin", "false"]
// mutant: ["register stamps all sets", "const mine = setEntries(db as any, set)", "const mine = (db as any[])"]
// mutant: ["rc not integration", "return 'integration';", "return undefined;"]
// mutant: ["earc mixed with retail", "return 'integration-ea';", "return 'integration';"]
// mutant: ["date suffix kept", "*\\d*[a-z]?$/i.exec(set)?.[1]", "*\\d*[a-z]?$/i.exec(set)?.[0]"]
// mutant: ["revision letter refused", "*\\d*[a-z]?$/i", "*\\d*$/i"]
// mutant: ["EA port in the Steam lineage", "return `${steam}-ea169`", "return steam"]
// mutant: ["EA variant inherits the Steam base", "isEa(setOf(b.name)!) === isEa(set) && ", ""]
// mutant: ["backfill restamps", "if (b.lineage || ", "if ("]
// mutant: ["backfill hides underivable sets", "else left.add(set)", ""]
// mutant: ["set lineage not inherited", "const own = db.find(b => b.lineage &&", "const own = db.find(b => false &&"]
// mutant: ["explicit lineage ignored", "if (explicit) return explicit;", ""]
// mutant: ["wrong kind for the name accepted", "kind !== undefined && kind !== want", "false"]
// mutant: ["any text is an ini", "(dbpf || !/^", "(dbpf && !/^"]
// mutant: ["any file is an agent package", "want === 'ts3agent' && !dbpf", "false"]
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import { readIndex } from './extract-assemblies.ts';
import { fnv64 } from './dbpf.ts';

const ROOT = resolve(import.meta.dirname, '..');
export const DB_PATH = join(ROOT, 'docs', 'data', 'builds.json');
const TYPE_XML = 0x0333406c;
const TUNING_INST = fnv64('Ts3Fixes.Instantiator');

export type AsiBuild = { name: string; kind: 'asi'; sha256: string; version: string; commit?: string; created: string; note?: string };
export type FixesBuild = { name: string; kind: 'ts3fixes'; sha256: string; tuningDigest: string; srcDigest?: string; commit?: string; created: string; note?: string;
  tuning: Record<string, boolean | number | string> };
// IniBuild: a shipped ts3native.ini (sha only; release pairs name it, the queue build check does not read it)
export type IniBuild = { name: string; kind: 'ini'; sha256: string; created: string; note?: string };
// AgentBuild: a ts3agent.package test build (sha only; chains install it to build/ and check it by sha)
export type AgentBuild = { name: string; kind: 'ts3agent'; sha256: string; commit?: string; created: string; note?: string };
// ApexBuild: an Apex Radiance fork build, ApexRadiance.asi (apex.<tag>) or ts3wrap.exe (ts3wrap.<tag>); sha only, checked by sha
export type ApexBuild = { name: string; kind: 'apex'; sha256: string; version?: string; commit?: string; created: string; note?: string };
// proofOf: hand-set mark, "functionally <set>'s source, other tunings": audit/pins.ts does not call <set> superseded by it
export type Build = (AsiBuild | FixesBuild | IniBuild | AgentBuild | ApexBuild) & { proofOf?: string };
// "Apex Radiance 4.0.11" in the asi's strings (the [Main] log line's source); ts3wrap.exe has none
export const apexVersion = (b: Buffer) => b.toString('latin1').match(/Apex Radiance (\d+\.\d+\.\d+(?:-[\w.]+)?)\0/)?.[1];

export const sha256 = (b: Buffer | string) => createHash('sha256').update(b).digest('hex');
const what = (b: Build) => b.kind === 'asi' ? `ts3native ${b.version}` : b.kind === 'ts3fixes' ? `tuning ${b.tuningDigest.slice(0, 12)}` : b.kind === 'apex' ? `Apex ${b.version ?? '-'}` : '-';
export const listLine = (b: Build) => `${b.name.padEnd(36)} ${b.kind.padEnd(8)} ${b.sha256.slice(0, 12)} ${what(b)} ${'commit' in b && b.commit || '-'} ${b.created.slice(0, 10)} ${b.note ?? ''}`;
export function loadDb(path = DB_PATH): Build[] { return existsSync(path) ? JSON.parse(readFileSync(path, 'utf8')).builds : []; }
export function saveDb(db: Build[], path = DB_PATH) { writeFileSync(path, `{ "builds": [\n${db.map(b => `  ${JSON.stringify(b)}`).join(',\n')}\n] }\n`); }
// The pinned agent file against docs/data/builds.json: the entry is found by the file's base name (as asi and ini pins), so
// game-copy/ts3agent.package.<tag> must be registered as ts3agent.package.<tag>. '' = registered and the bytes match;
// a registered name with other bytes refuses the job; an unregistered file only warns (older queues), but refuses a gate or release queue (strict).
// (moved from queue.ts: preflight.ts fails a queue on the same check)
export const isGateQueue = (file: string, q: any): boolean => typeof q?.gateBranch === 'string' || /(^|[-_])release([-_.]|$)/i.test(file.replace(/\\/g, '/').split('/').pop()!);
export function agentDbProblem(db: Build[], src: string, sha256: string, strict = false): { text: string; refuse: boolean } {
  const name = src.replace(/\\/g, '/').split('/').pop()!, e = db.find(b => b.kind === 'ts3agent' && b.name === name);
  if (!e) return { text: `not registered in builds.json as ${name}`, refuse: strict };
  return e.sha256 === sha256 ? { text: '', refuse: false } : { text: `is not ${name} of builds.json (sha256 ${sha256.slice(0, 12)}, registered ${e.sha256.slice(0, 12)})`, refuse: true };
}

// cycle.ts --restart: rebuild build/ts3agent.package from this checkout's source, or install it as it is? pin = sha256 of the
// queue's agentPackage (TS3_AGENT_PIN, '' = none): never rebuilt, other bytes throw. Without a pin only a package other than the
// last build (<package>.built) is kept. A fresh worktree has no .built, so the pin was rebuilt away (chain rc1219d-lenovo, 2026-12-19)
export function agentRebuild(pin: string, pkg: string | undefined, built: string | undefined): boolean {
  if (pin && pkg !== pin) throw new Error(`agentPackage pin ${pin.slice(0, 12)}, but the ts3agent.package to run is ${pkg?.slice(0, 12) ?? 'missing'} (refused before touching the game)`);
  return !pin && !(pkg && built && pkg !== built);
}

// the DLL holds the log line format "ts3native <version> %04d..." (queue.ts staleAsi reads the same string)
// build tags may mix letters and digits (0.36.283-g5p3: the old '-[a-z]+\d+' shape read none and every job on such a build refused)
// player test builds (0.36.168c-test1) carry the version as 'ts3native X-testN)' in the signature text, not as the log's 'X %04d' template
export const asiVersion = (b: Buffer) => { const s = b.toString('latin1'); return /ts3native (\d+\.\d+\.\d+[a-z]?(?:-[a-z][a-z0-9]*)?) %04d/.exec(s)?.[1] ?? /ts3native (\d+\.\d+\.\d+[a-z]?-[a-z]+\d+)\)/.exec(s)?.[1]; };
// first line of Bin/ts3native.log: "ts3native 0.36.40 2026-10-24 16:41:59"
export const logVersion = (log: string) => /^ts3native (\S+) /.exec(log)?.[1];

export function tuningMap(xml: string): Record<string, boolean | number | string> {
  const out: Record<string, boolean | number | string> = {};
  for (const m of xml.matchAll(/<(k\w+) value="([^"]*)"/g)) out[m[1]] = m[2] === 'True' ? true : m[2] === 'False' ? false : /^-?\d+(\.\d+)?$/.test(m[2]) ? Number(m[2]) : m[2];
  return out;
}
export function packageTuning(pkg: Buffer): { digest: string; tuning: Record<string, boolean | number | string> } {
  const e = readIndex(pkg).find(x => x.type === TYPE_XML && x.inst === TUNING_INST);
  if (!e) throw new Error('no Ts3Fixes.Instantiator tuning XML in the package');
  if (e.fileSize !== e.memSize) throw new Error('compressed tuning resource (build-fixes.ts writes it uncompressed)');
  const xml = pkg.subarray(e.offset, e.offset + e.fileSize);
  return { digest: sha256(xml), tuning: tuningMap(xml.toString('utf8')) };
}
// the TUNING_XML literal of tools/setup/build-fixes.ts (build-fixes writes it as UTF-8 bytes, so its digest is the package's)
export const tuningXmlOf = (src: string) => { const m = /const TUNING_XML = `([^`]*)`;/.exec(src); if (!m) throw new Error('no TUNING_XML in build-fixes.ts'); return m[1]; };
const git = (...a: string[]) => execFileSync('git', ['-C', ROOT, ...a], { windowsHide: true, maxBuffer: 64 << 20 }).toString();
export const srcDigestAt = (commit: string) => sha256(git('ls-tree', '-r', commit, '--', 'mods/ts3fixes/src'));

// queue.ts asi "tested" = the newest master build set asi (ts3native.asi.m<mmdd>[letter], copied to game-copy/ by the merger),
// so "tested" moves with master; the old pinned native/ts3native/out/ts3native.asi sat at 0.10.1 and every job warned STALE
export const MASTER_ASI_RE = /^ts3native\.asi\.m\d{4}[a-z]?$/;
export const testedBuild = (db: Build[]) =>
  db.filter((b): b is AsiBuild => b.kind === 'asi' && MASTER_ASI_RE.test(b.name)).sort((a, b) => a.created.localeCompare(b.created)).pop();

// ---- checks used by queue.ts: '' = ok, else why
// '' = the asi names its edition; else a warning (no edition string: eaEditionProblem cannot tell a wrong build)
export const noEditionString = (name: string, buf: Buffer) => buf.includes('EA app 1.69.47') || buf.includes('supports the Steam TS3W.exe only') ? '' : `WARNING: ${basename(name)} has no edition string (Steam or EA app 1.69.47), its edition is not checked`;
// "-ea169" in an asi's name = the EA 1.69 build (/DTS3A_TABLE carries its host name) and only that; saysEa = the queue's edition
export function eaEditionProblem(name: string, buf: Buffer, saysEa = false): string {
  const n = basename(name), ea = buf.includes('EA app 1.69.47'), tag = /-ea169(?![a-z0-9])/.test(n);
  if ((tag || saysEa) && !ea) return `${n} says EA (${tag ? '-ea169 name' : 'queue edition ea'}) but has no 'EA app 1.69.47' host string (a Steam build?)`;
  return ea && !tag && !saysEa ? `${n} is an EA app 1.69.47 build but its name has no -ea169` : '';
}
export function asiCheck(db: Build[], jobAsi: Buffer, jobAsiName: string, binAsi: Buffer): { fails: string[]; sha: string; names: string[]; version?: string } {
  const sha = sha256(jobAsi), fails: string[] = [];
  if (sha256(binAsi) !== sha) fails.push(`Bin/ts3native.asi (${sha256(binAsi).slice(0, 12)}) is not the job's asi ${jobAsiName} (${sha.slice(0, 12)})`);
  const named = db.find(b => b.kind === 'asi' && b.name === basename(jobAsiName));
  if (named && named.sha256 !== sha) fails.push(`${basename(jobAsiName)} is ${sha.slice(0, 12)}, the build DB has ${named.sha256.slice(0, 12)} under that name (parked build changed)`);
  const hits = db.filter((b): b is AsiBuild => b.kind === 'asi' && b.sha256 === sha), bin = asiVersion(jobAsi);
  for (const h of hits) if (h.version !== bin) fails.push(`DB ${h.name} says ts3native ${h.version}, the binary says ${bin ?? 'none'}`);
  const version = hits[0]?.version ?? bin;
  if (!version) fails.push(`no ts3native version string in ${jobAsiName}`);
  return { fails, sha, names: hits.map(h => h.name), version };
}
export function fixesCheck(db: Build[], installed: Buffer | null, expect: { name?: string; built?: Buffer | null }): { fails: string[]; sha?: string; digest?: string; names: string[]; expected?: string } {
  if (!installed) return { fails: ['Mods/Packages/ts3fixes.package missing'], names: [] };
  let got: { digest: string } | null = null;
  try { got = packageTuning(installed); } catch (e: any) { return { fails: [`installed ts3fixes.package: ${e.message}`], names: [], sha: sha256(installed) }; }
  const sha = sha256(installed), fails: string[] = [], names = db.filter(b => b.kind === 'ts3fixes' && b.tuningDigest === got!.digest).map(b => b.name);
  let expected: string | undefined;
  if (expect.name) {
    const e = db.find(b => b.name === expect.name);
    if (!e || e.kind !== 'ts3fixes') fails.push(`fixesBuild ${expect.name} is not a ts3fixes entry in docs/data/builds.json`);
    else if ((expected = e.tuningDigest) !== got.digest) fails.push(`installed ts3fixes.package tuning ${got.digest.slice(0, 12)} is not fixesBuild ${e.name} (${e.tuningDigest.slice(0, 12)})${diffTuning(e.tuning, packageTuning(installed).tuning)}`);
  } else {
    if (!expect.built) fails.push('build/ts3fixes.package missing (nothing to compare the installed package with)');
    else {
      expected = packageTuning(expect.built).digest;
      if (expected !== got.digest) fails.push(`installed ts3fixes.package tuning ${got.digest.slice(0, 12)} is not build/ts3fixes.package's ${expected.slice(0, 12)} (stale install)`);
      else if (sha256(expect.built) !== sha) fails.push(`installed ts3fixes.package (${sha.slice(0, 12)}) is not build/ts3fixes.package (${sha256(expect.built).slice(0, 12)}) byte for byte (stale code, same tuning)`);
    }
  }
  return { fails, sha, digest: got.digest, names, expected };
}
const diffTuning = (want: Record<string, unknown>, got: Record<string, unknown>) => {
  const d = [...new Set([...Object.keys(want), ...Object.keys(got)])].filter(k => want[k] !== got[k]).map(k => `${k} ${got[k] ?? 'absent'} (want ${want[k] ?? 'absent'})`);
  return d.length ? `: ${d.slice(0, 6).join(', ')}${d.length > 6 ? ` +${d.length - 6}` : ''}` : '';
};
export function logVersionCheck(log: string, want?: string): string {
  const v = logVersion(log);
  return v === want ? '' : `ts3native.log first line says ${v ? `ts3native ${v}` : 'no version'}, expected ${want ?? '?'} (the game did not load the expected asi)`;
}

// lineage of a set tag that register never named (docs/1014 #6): master / rc / rel / mNNNN sets = integration, earc (EA 1.69 packages share
// the ts3fixes.package. prefix with retail) = integration-ea, a lane set = its tag without the mmdd suffix (clouded-cost-1208z = clouded-cost,
// clouded-1207r1b = clouded); the EA 1.69 port of a Steam set never shares its lineage (clouded-1208l-ea169-sp-fix2 = clouded-ea169)
const isEa = (set: string) => /-ea169(?:-|$)/.test(set);
export function lineageOf(set: string): string | undefined {
  if (/^(?:master|rc|rel)(?:[-\d]|$)|^m\d{4}/.test(set)) return 'integration';
  if (/^earc(?:[-\d]|$)|^eam\d{4}/.test(set)) return 'integration-ea';
  const port = /^(.+?)-ea169(?:-|$)/.exec(set), steam = port && lineageOf(port[1]);
  if (steam) return `${steam}-ea169`;
  return /^([a-z][\w.+]*?(?:-\w[\w.+]*?)*)-?\d{4}[a-z]*\d*[a-z]?$/i.exec(set)?.[1];
}
// add: explicit --lineage, else an entry of the same set (or of its base set, for <set>-<variant>), else lineageOf
// an ini and an agent package carry no version or tuning: the name says the kind; '' = it fits, else why add refuses
export const plainKind = (name: string) => name.startsWith('ts3native.ini.') ? 'ini' as const : name.startsWith('ts3agent.package.') ? 'ts3agent' as const : undefined;
export function plainProblem(name: string, buf: Buffer, kind?: string, allowMinimal = false): string {
  const want = plainKind(name);
  if (kind !== undefined && kind !== want) return `--kind ${kind} needs a name ${kind === 'ini' ? 'ts3native.ini' : 'ts3agent.package'}.<set>`;
  const dbpf = buf.toString('latin1', 0, 4) === 'DBPF';
  if (want === 'ini' && (dbpf || !/^\[EaCrashFixes\]/m.test(buf.toString('latin1')))) return 'not a ts3native.ini (no [EaCrashFixes] section)';
  // the CI minimal EA ini (tools/ea-ini.ts ts3native-ea169.ini) zeroes every key incl. [SaveWrite] Enabled: a kit with it makes clouded refuse (2026-12-18 rc1219-fold-ea169)
  if (want === 'ini' && !allowMinimal && /ea169/.test(name) && /^\[SaveWrite\][^\[]*^\s*Enabled\s*=\s*0\b/m.test(buf.toString('latin1'))) return 'the CI-minimal ini ([SaveWrite] Enabled=0): kits ship ts3native-ea169-rc.ini (--allow-minimal to override)';
  return want === 'ts3agent' && !dbpf ? 'not a package (no DBPF header)' : '';
}
export function lineageFor(db: { name: string; lineage?: string }[], set: string, setOf: (n: string) => string | undefined, explicit?: string): string | undefined {
  if (explicit) return explicit;
  const own = db.find(b => b.lineage && (setOf(b.name) === set || isEa(setOf(b.name)!) === isEa(set) && set.startsWith(`${setOf(b.name)}-`)));
  return own?.lineage ?? lineageOf(set);
}
// set rows since this date must carry a lineage (docs/1014 #6)
const LINEAGE_SINCE = '2026-11-28';
// backfill: in file order, so a variant finds the lineage its base set just got; returns the rows stamped and the sets nothing derives
export function backfillLineage(db: Build[], setOf: (n: string) => string | undefined): { stamped: number; left: string[] } {
  const left = new Set<string>(); let stamped = 0;
  for (const b of db as (Build & { lineage?: string })[]) {
    const set = setOf(b.name);
    if (b.lineage || !set || (b.created ?? '') < LINEAGE_SINCE) continue;
    const lin = lineageFor(db, set, setOf);
    if (lin) { b.lineage = lin; stamped++; } else left.add(set);
  }
  return { stamped, left: [...left] };
}

// ---- CLI
// register: lineage on the set's entries (exact tag + ts3fixes tuning variants <set>-*, repin.ts setEntries); a set is superseded by a newer one of its lineage
export async function stampLineage(db: Build[], set: string, lin: string): Promise<{ names: string[]; notes: string[] }> {
  const { setEntries } = await import('./harness/repin.ts');
  const mine = setEntries(db as any, set) as (Build & { lineage?: string })[], notes: string[] = [];
  for (const b of mine) { if (b.lineage && b.lineage !== lin) notes.push(`note: ${b.name} lineage ${b.lineage} -> ${lin}`); b.lineage = lin; }
  return { names: mine.map(b => b.name), notes };
}
if (process.argv[1]?.endsWith('builds.ts')) {
  const args = process.argv.slice(2);
  const opt = (k: string) => { const i = args.indexOf(`--${k}`); return i >= 0 ? args[i + 1] : undefined; };
  const db = loadDb();
  if (args.includes('--self-check')) {
    const assert = (await import('node:assert')).strict;
    const { writePackage } = await import('./dbpf.ts');
    const xml = tuningXmlOf(readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8'));
    const pkg = (x: string) => writePackage([{ type: 0x073faa07, group: 0, instance: fnv64('Ts3Fixes'), data: Buffer.from('MZ asm') },
      { type: TYPE_XML, group: 0, instance: TUNING_INST, data: Buffer.from(x, 'utf8') }]);
    // a key twice (merge residue, kFireNre/kFireCount 2026-11-23) leaves the game's value to parser order
    const keys = [...xml.matchAll(/<(k\w+) value=/g)].map(m => m[1]);
    assert.deepEqual(keys.filter((k, i) => keys.indexOf(k) !== i), [], 'tuning key listed twice in build-fixes.ts');
    const p1 = pkg(xml), t1 = packageTuning(p1);
    const ab = (name: string, created: string) => ({ name, kind: 'asi' as const, sha256: '0', version: '0', created });
    assert.equal(testedBuild([ab('ts3native.asi.m1120u', '2026-11-20T13:20'), ab('ts3native.asi.m1121b', '2026-11-21T06:15'), ab('ts3native.asi.mkit2-1121', '2026-11-21T09:00'),
      ab('ts3native.asi.m1121', '2026-11-21T02:32'), ab('ts3native.asi.lane-1122', '2026-11-22T00:00')])?.name, 'ts3native.asi.m1121b', 'tested = newest master set, lane and kit builds skipped');
    { const [pin, other] = ['87'.repeat(32), 'fe'.repeat(32)]; // agentPackage pin (rc1219d-lenovo: pinned 875c870af63f, ran fe4b4514eb88)
      assert.equal(agentRebuild(pin, pin, undefined), false, 'fresh worktree without .built: the pin is kept');
      assert.equal(agentRebuild(pin, pin, pin), false, 'pin equal to the last build: not rebuilt from changed source');
      assert.throws(() => agentRebuild(pin, other, other), /agentPackage pin 878787878787, but .* is fefefefefefe \(refused before touching the game\)/);
      assert.throws(() => agentRebuild(pin, undefined, undefined), /is missing \(refused/);
      assert.deepEqual([agentRebuild('', undefined, undefined), agentRebuild('', pin, undefined), agentRebuild('', pin, pin), agentRebuild('', pin, other)], [true, true, true, false], 'no pin: as before'); }
    assert.equal(testedBuild([ab('ts3native.asi.mcname1-1119', '2026-11-19')]), undefined);
    assert.equal(t1.digest, sha256(Buffer.from(xml, 'utf8')), 'tuning digest = sha256 of the XML build-fixes.ts writes');
    assert.equal(t1.tuning.kInstantiator, true); assert.equal(typeof t1.tuning.kUnseenThrottleEvery, 'number');
    assert.deepEqual(tuningMap('<kA value="True" /><kB value="False" /><kC value="4" />'), { kA: true, kB: false, kC: 4 });
    const p2 = pkg(xml.replace('<kStuckCheckAsync value="True" />', '<kStuckCheckAsync value="False" />'));
    assert.notEqual(packageTuning(p2).digest, t1.digest);
    assert.throws(() => packageTuning(writePackage([])), /no Ts3Fixes/);
    // asi: version string, Bin vs job, parked-name drift, DB version
    const asi = Buffer.from('xx ts3native 0.36.37 %04d-%02d yy'), other = Buffer.from('ts3native 0.36.40 %04d');
    assert.equal(asiVersion(asi), '0.36.37'); assert.equal(asiVersion(Buffer.from('nothing')), undefined); assert.equal(asiVersion(Buffer.from('ts3native 0.36.283-g5p3 %04d-%02d')), '0.36.283-g5p3'); assert.equal(asiVersion(Buffer.from('ts3native 0.36.261-lanes1 %04d')), '0.36.261-lanes1'); assert.equal(asiVersion(Buffer.from('ts3native 0.36.283-G5 %04d')), undefined); assert.equal(asiVersion(Buffer.from('ts3native 0.36.168c-diag1)\r\nsignature id')), '0.36.168c-diag1'); assert.equal(asiVersion(Buffer.from('ts3native 0.36.168c-test1)\r\nsignature id')), '0.36.168c-test1');
    const fdb: Build[] = [{ name: 'ts3native.asi.t1', kind: 'asi', sha256: sha256(asi), version: '0.36.37', created: '' },
      { name: 'fx', kind: 'ts3fixes', sha256: sha256(p1), tuningDigest: t1.digest, created: '', tuning: t1.tuning }];
    assert.deepEqual(asiCheck(fdb, asi, 'game-copy/ts3native.asi.t1', asi), { fails: [], sha: sha256(asi), names: ['ts3native.asi.t1'], version: '0.36.37' });
    assert.match(asiCheck(fdb, asi, 'x', other).fails[0], /is not the job's asi/);
    assert.match(asiCheck(fdb, other, 'game-copy/ts3native.asi.t1', other).fails[0], /parked build changed/);
    assert.match(asiCheck([{ ...fdb[0], version: '0.1.0' } as Build], asi, 'y', asi).fails[0], /DB ts3native.asi.t1 says ts3native 0.1.0/);
    const eaBin = Buffer.from('host is not EA app 1.69.47'), steamBin = Buffer.from('host is not TS3W.exe at 0x400000');
    assert.match(eaEditionProblem('ts3native.asi.x-1228-ea169', steamBin), /says EA/);
    assert.match(eaEditionProblem('ts3native.asi.x-1228', eaBin), /name has no -ea169/);
    assert.match(noEditionString('ts3native.asi.x-1228', Buffer.from('MZ')), /no edition string/);
    assert.equal(noEditionString('a', Buffer.from('ts3native supports the Steam TS3W.exe only')) + noEditionString('a', Buffer.from('EA app 1.69.47')), '');
    assert.match(eaEditionProblem('ts3native.asi.x-1228-p1', steamBin, true), /queue edition ea/);
    for (const [n, b, q] of [['ts3native.asi.x-1228-ea169', eaBin], ['ts3native.asi.x-1228-ea169-p1', eaBin], ['ts3native.asi.x-1228', steamBin], ['ts3native.asi.x-p1', eaBin, true]] as const) assert.equal(eaEditionProblem(n, b, q), '');
    assert.equal(asiCheck(fdb, other, 'z', other).version, '0.36.40'); // not in the DB: the binary's string
    assert.match(asiCheck(fdb, Buffer.from('no'), 'z', Buffer.from('no')).fails[0], /no ts3native version/);
    // fixes: by DB name and by build/ (stale install = the 2026-10-24 case)
    assert.deepEqual(fixesCheck(fdb, p1, { name: 'fx' }).fails, []);
    assert.deepEqual(fixesCheck(fdb, p1, { name: 'fx' }).names, ['fx']);
    assert.match(fixesCheck(fdb, p2, { name: 'fx' }).fails[0], /is not fixesBuild fx .*kStuckCheckAsync false \(want true\)/);
    assert.match(fixesCheck(fdb, p1, { name: 'nope' }).fails[0], /not a ts3fixes entry/);
    assert.deepEqual(fixesCheck(fdb, p1, { built: p1 }).fails, []);
    assert.match(fixesCheck(fdb, p2, { built: p1 }).fails[0], /stale install/);
    assert.match(fixesCheck(fdb, Buffer.concat([p1, Buffer.from('x')]), { built: p1 }).fails[0], /byte for byte/);
    assert.match(fixesCheck(fdb, null, {}).fails[0], /missing/);
    assert.match(fixesCheck(fdb, p1, { built: null }).fails[0], /build\/ts3fixes.package missing/);
    // log first line
    assert.equal(logVersionCheck('ts3native 0.36.37 2026-10-24 06:49:01\nhost ...', '0.36.37'), '');
    assert.match(logVersionCheck('ts3native 0.36.40 2026-10-24\n', '0.36.37'), /says ts3native 0.36.40, expected 0.36.37/);
    assert.match(logVersionCheck('', '0.36.37'), /no version/);
    // the committed DB: unique names, valid hashes, versions on every asi, digests on every package
    const names = new Set<string>();
    for (const b of db) {
      assert.ok(!names.has(b.name), `duplicate DB name ${b.name}`); names.add(b.name);
      assert.match(b.sha256, /^[0-9a-f]{64}$/, `${b.name}: sha256`);
      if (b.proofOf) assert.ok(db.some(o => o.kind === b.kind && o.name.endsWith(`.${b.proofOf}`)), `${b.name}: proofOf ${b.proofOf} names no ${b.kind} entry`);
      if (b.kind === 'asi') assert.match(b.version, /^\d+\.\d+\.\d+/, `${b.name}: version`);
      else if (b.kind === 'ts3fixes') { assert.match(b.tuningDigest, /^[0-9a-f]{64}$/, `${b.name}: tuningDigest`); assert.ok(Object.keys(b.tuning).length > 10, `${b.name}: tuning`); }
      if (b.kind === 'apex') assert.match(b.name, /^(apex|ts3wrap)\.[\w.+-]+$/, `${b.name}: apex.<tag> or ts3wrap.<tag>`);
    }
    assert.equal(apexVersion(Buffer.from('x\0Apex Radiance 4.0.11\0Apex Radiance 4.0.11 stays idle\0', 'latin1')), '4.0.11');
    assert.equal(apexVersion(Buffer.from('Apex Radiance 4.0.12-dev.3\0', 'latin1')), '4.0.12-dev.3');
    assert.equal(apexVersion(Buffer.from('Apex Radiance 4.0.11 stays idle\0ts3native 0.36.37\0', 'latin1')), undefined);
    assert.equal(listLine({ name: 'apex.t', kind: 'apex', sha256: 'a'.repeat(64), version: '4.0.11', created: '2026-11-20' }), `${'apex.t'.padEnd(36)} apex     aaaaaaaaaaaa Apex 4.0.11 - 2026-11-20 `);
    { // register stamps the set and its fixes variants only
      const ldb: any[] = [{ name: 'ts3native.asi.s1', lineage: 'lane' }, { name: 'ts3native.ini.s1', lineage: 'integration' }, { name: 'ts3fixes.package.s1-arrive' }, { name: 'ts3native.asi.s1-x' }, { name: 'ts3native.asi.s2' }];
      const st = await stampLineage(ldb, 's1', 'integration');
      assert.deepEqual(st.names, ['ts3native.asi.s1', 'ts3native.ini.s1', 'ts3fixes.package.s1-arrive']); assert.deepEqual(st.notes, ['note: ts3native.asi.s1 lineage lane -> integration']);
      assert.deepEqual(ldb.map(b => b.lineage ?? '-'), ['integration', 'integration', 'integration', '-', '-']);
      assert.deepEqual((await stampLineage(ldb, 'nope', 'x')).names, []);
    }
    { // add of an ini or agent package: kind from the name, content checked
      const ini = Buffer.from('; x\n[EaCrashFixes]\nA=1\n'), pkg = Buffer.from('DBPF....');
      assert.deepEqual(['ts3native.ini.s', 'ts3agent.package.s', 'ts3native.asi.s', 'ts3fixes.package.s'].map(plainKind), ['ini', 'ts3agent', undefined, undefined]);
      assert.equal(plainProblem('ts3native.ini.s', ini, 'ini') + plainProblem('ts3native.ini.s', ini) + plainProblem('ts3agent.package.s', pkg, 'ts3agent'), '');
      assert.match(plainProblem('ts3native.asi.s', ini, 'ini'), /needs a name ts3native\.ini/);
      assert.match(plainProblem('ts3native.ini.s', pkg, 'ini'), /not a ts3native\.ini/);
      assert.match(plainProblem('ts3native.ini.s', Buffer.from('[Other]\n')), /not a ts3native\.ini/);
      assert.match(plainProblem('ts3agent.package.s', ini), /not a package/);
      const minIni = Buffer.from('[EaCrashFixes]\nA=0\n[SaveWrite]\nEnabled=0\n[Clouded]\nBorn=0\n'), rcIni = Buffer.from('[EaCrashFixes]\nA=1\n[SaveWrite]\nEnabled=1\n[Clouded]\nBorn=0\n');
      assert.match(plainProblem('ts3native.ini.s-ea169', minIni), /CI-minimal/);
      assert.equal(plainProblem('ts3native.ini.s-ea169', rcIni) + plainProblem('ts3native.ini.s-ea169', minIni, undefined, true) + plainProblem('ts3native.ini.s', minIni), '');
    }
    { // add derives or inherits a lineage (docs/1014 #6)
      assert.deepEqual(['rc-v034-1211c', 'rc-final-1211', 'master-1116b', 'm1212c', 'rel033', 'm1203dm1', 'eam1203sg', 'earc-v034-1211b', 'earc-fire1211', 'clouded-cost-1208z', 'clouded-integ-1205b2', 'recloud-rc1l-1205', 'clouded-rhquery-off-1205', '0311', 'lane', 'clouded-1207r1b', 'clouded-1208z-fix-1212c', 'clouded-1208l-ea169-sp-fix2', 'pkglock-ea169-1209', 'odd-ea169-x'].map(lineageOf),
        ['integration', 'integration', 'integration', 'integration', 'integration', 'integration', 'integration-ea', 'integration-ea', 'integration-ea', 'clouded-cost', 'clouded-integ', 'recloud-rc1l', 'clouded-rhquery-off', undefined, undefined, 'clouded', 'clouded-1208z-fix', 'clouded-ea169', 'pkglock-ea169', undefined]);
      const { setOf, superseded } = await import('./harness/repin.ts');
      assert.ok(superseded(db as any, 'rc-final-1211').includes('rc-v034-1210'), 'auto-repin has real data: rc-final-1211 supersedes rc-v034-1210');
      const ldb = [{ name: 'ts3native.asi.weird', lineage: 'mine' }];
      assert.equal(lineageFor(ldb, 'weird', setOf), 'mine', 'a set registered before keeps its lineage');
      assert.equal(lineageFor(ldb, 'weird-arrive', setOf), 'mine', 'a fixes variant inherits its base set');
      assert.equal(lineageFor(ldb, 'odd', setOf), undefined, 'nothing to derive: add refuses');
      assert.equal(lineageFor(ldb, 'weird', setOf, 'x'), 'x', 'explicit wins');
      assert.equal(lineageFor([{ name: 'ts3native.asi.ids-1209', lineage: 'ids' }], 'ids-1209-ea169', setOf), 'ids-ea169', 'an EA port never inherits the Steam set');
      assert.equal(lineageFor([{ name: 'ts3native.asi.ids-1209-ea169', lineage: 'x-ea169' }], 'ids-1209-ea169-s2', setOf), 'x-ea169', 'an EA variant inherits its EA base');
      const row = (set: string, lineage?: string, created = '2026-12-07') => ({ ...ab(`ts3native.asi.${set}`, created), ...(lineage && { lineage }) });
      const bf = [row('a-1207', 'kept'), row('a-1207-pc'), row('b-1207'), row('b-1207-pc'), row('odd-pc'), row('old-pc', undefined, '2026-11-01'), ab('apex.x', '2026-12-07')];
      assert.deepEqual(backfillLineage(bf, setOf), { stamped: 3, left: ['odd-pc'] });
      assert.deepEqual(bf.map(b => (b as any).lineage ?? '-'), ['kept', 'kept', 'b', 'b', '-', '-', '-'], 'backfill: base before variant, a stamped row and an old or non-set row untouched');
      const cur = db.filter(b => setOf(b.name) && (b.created ?? '') >= LINEAGE_SINCE), bare = cur.filter(b => !(b as any).lineage);
      assert.ok(cur.length && !bare.length, `every current set build has a lineage (${bare.length} without: ${bare.map(b => b.name).slice(0, 3).join(', ')}): node tools/builds.ts backfill`);
    }
    console.log(`builds self-check ok (${db.length} DB entries)`);
    process.exit(0);
  }
  const [cmd, file] = args;
  if (cmd === 'list') {
    for (const b of db) console.log(listLine(b));
    process.exit(0);
  }
  if (cmd === 'add' && file) {
    const name = opt('name'), commit = opt('commit'), note = opt('note');
    if (!name || !/^[\w.+-]+$/.test(name)) { console.error('add: --name <letters, digits, . _ + ->'); process.exit(2); }
    if (db.some(b => b.name === name)) { console.error(`add: ${name} is already in the DB`); process.exit(2); }
    let entry: Build;
    if (file === '-') { // not on disk: published hash, tuning from build-fixes.ts at the commit
      const sha = opt('sha256');
      if (opt('kind') !== 'ts3fixes' || !sha || !/^[0-9a-f]{64}$/.test(sha) || !commit) { console.error('add -: needs --kind ts3fixes --sha256 <64 hex> --commit <c>'); process.exit(2); }
      const xml = tuningXmlOf(git('show', `${commit}:tools/setup/build-fixes.ts`));
      entry = { name, kind: 'ts3fixes', sha256: sha, tuningDigest: sha256(Buffer.from(xml, 'utf8')), srcDigest: srcDigestAt(commit), commit, created: new Date().toISOString().slice(0, 10),
        note: note ?? `file not local; tuning from build-fixes.ts at ${commit}`, tuning: tuningMap(xml) };
    } else {
      const buf = readFileSync(file), created = statSync(file).mtime.toISOString().slice(0, 19);
      if (opt('kind') === 'apex') {
        if (!/^(apex|ts3wrap)\./.test(name)) { console.error('add --kind apex: --name apex.<tag> (ApexRadiance.asi) or ts3wrap.<tag> (ts3wrap.exe)'); process.exit(2); }
        const version = opt('version') ?? apexVersion(buf);
        entry = { name, kind: 'apex', sha256: sha256(buf), ...(version && { version }), ...(commit && { commit }), created, ...(note && { note }) };
      } else if (plainKind(name) || ['ini', 'ts3agent'].includes(opt('kind')!)) {
        const why = plainProblem(name, buf, opt('kind'), args.includes('--allow-minimal'));
        if (why) { console.error(`add: ${file}: ${why}`); process.exit(2); }
        entry = { name, kind: plainKind(name)!, sha256: sha256(buf), ...(commit && { commit }), created, ...(note && { note }) } as Build;
      } else if (opt('kind') !== undefined) { console.error(`add: --kind ${opt('kind')}: only apex, ini or ts3agent for a file (ts3fixes for add -)`); process.exit(2); }
      else if (buf.toString('latin1', 0, 4) === 'DBPF') {
        const t = packageTuning(buf), c = commit ?? git('rev-parse', '--short=8', 'HEAD').trim();
        entry = { name, kind: 'ts3fixes', sha256: sha256(buf), tuningDigest: t.digest, srcDigest: srcDigestAt(c), commit: c, created, ...(note && { note }), tuning: t.tuning };
      } else {
        const version = asiVersion(buf);
        if (!version) { console.error(`add: ${file}: no ts3native version string (not a ts3native.asi?)`); process.exit(2); }
        const wrong = eaEditionProblem(name, buf);
        if (wrong) { console.error(`add: ${wrong}`); process.exit(2); }
        const unsure = noEditionString(name, buf);
        if (unsure) console.log(unsure);
        entry = { name, kind: 'asi', sha256: sha256(buf), version, ...(commit && { commit }), created, ...(note && { note }) };
      }
    }
    { const { setOf } = await import('./harness/repin.ts'), set = setOf(name);
      if (set) { const lin = lineageFor(db, set, setOf, opt('lineage'));
        if (!lin) { console.error(`add: no lineage for set ${set}: pass --lineage <integration | lane name> (docs/1010; auto-repin needs it)`); process.exit(2); }
        if (!/^[\w.+-]+$/.test(lin)) { console.error('add: --lineage <letters, digits, . _ + ->'); process.exit(2); }
        (entry as Build & { lineage?: string }).lineage = lin; } }
    const same = db.filter(b => b.sha256 === entry.sha256).map(b => b.name);
    if (same.length) console.log(`note: same file as ${same.join(', ')}`);
    db.push(entry); saveDb(db);
    console.log(`added ${name}: ${entry.kind} ${entry.sha256.slice(0, 12)} ${what(entry)}`);
    // test-audit.ts register moment (docs/1011 §3.2): not-started queues on this set or its lineage, what is stale; prints only
    const set = name.replace(/^ts3(?:native\.(?:asi|ini)|fixes\.package|fixes|agent\.package|agent)\./, '');
    if (set !== name) try { execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'test-audit.ts'), '--at', 'register', set], { stdio: 'inherit', windowsHide: true, timeout: 300000 }); } catch { /* print-only */ }
    process.exit(0);
  }
  if (cmd === 'backfill') {
    const { setOf } = await import('./harness/repin.ts'), dry = args.includes('--dry-run'), r = backfillLineage(db, setOf);
    if (!dry) saveDb(db);
    console.log(`backfill${dry ? ' (dry run)' : ''}: ${r.stamped} rows stamped${r.left.length ? `; no lineage derivable for ${r.left.join(', ')}: register <set> --lineage <l> --no-repin` : ''}`);
    process.exit(r.left.length ? 1 : 0);
  }
  if (cmd === 'register' && file) { // file = the build set tag: stamp its lineage, then repin every queue still on a superseded set
    const lin = opt('lineage');
    if (!lin || !/^[\w.+-]+$/.test(lin)) { console.error('register <set> --lineage <integration | lane name> [--no-repin]'); process.exit(2); }
    const st = await stampLineage(db, file, lin);
    if (!st.names.length) { console.error(`register: no ts3native.asi / ini / ts3fixes / ts3agent entry of set ${file} (builds.ts add them first)`); process.exit(2); }
    for (const n of st.notes) console.log(n);
    saveDb(db);
    console.log(`register ${file}: lineage ${lin} on ${st.names.join(', ')}`);
    if (args.includes('--no-repin')) { console.log('auto-repin skipped (--no-repin: baseline work)'); process.exit(0); }
    const r = spawnSync(process.execPath, [join(ROOT, 'tools', 'harness', 'repin.ts'), '--auto', file], { stdio: 'inherit', windowsHide: true, cwd: ROOT, timeout: 3600000 });
    process.exit(r.status ?? 1);
  }
  if (cmd === 'check' && file && opt('expect')) {
    const want = db.find(b => b.name === opt('expect'));
    if (!want) { console.error(`check: no ${opt('expect')} in the DB`); process.exit(2); }
    const buf = readFileSync(file);
    const why = want.kind !== 'ts3fixes'  // asi, ini, ts3agent, apex: the bytes
      ? (sha256(buf) !== want.sha256 ? `sha256 ${sha256(buf).slice(0, 12)} is not ${want.name} (${want.sha256.slice(0, 12)})` : '')
      : fixesCheck(db, buf, { name: want.name }).fails.join('; ');
    console.log(why ? `MISMATCH: ${file}: ${why}` : `OK: ${file} is ${want.name}`);
    process.exit(why ? 1 : 0);
  }
  console.error('usage: node tools/builds.ts list | add <file|-> --name n [--commit c] [--note t] [--kind ts3fixes --sha256 h | --kind apex [--version v]] | check <file> --expect <name> | register <set> --lineage <l> [--no-repin] | --self-check');
  process.exit(2);
}

// The fixed script that runs INSIDE Windows Sandbox for one R7 build (docs/1022 §4). The poller copies this file from its own
// reviewed install (never from the branch under test) into the read-only stage folder; the Sandbox's LogonCommand runs it.
//   node C:\ci\stage\sandbox-run.ts --sha <40 hex> [--src C:\ci\src] [--out C:\ci\out] [--steam-ref C:\ci\ref-steam] [--ea-ref C:\ci\ref-ea]
//   node tools/ci/sandbox-run.ts --self-check
// Steps: copy the read-only source export to C:\work\src; link game-copy\assemblies to the Steam reference folder (read-only map)
// for the local-only self-checks; build ts3fixes against the Steam 1.67 and the EA 1.69 reference assemblies the way
// tools/setup/build-fixes.ts builds it today (TS3_REF_DIR + TS3_BUILD_DIR, Windows .NET Framework csc); run
// `node tools/selftest-all.ts --no-lock --defer-timing` (no game, no TIMING checks); write the logs, then result.json
// (schema ts3-ci-result/1, tools/ci/ci-common.ts parseResult) and done.flag into the one writable folder. The poller treats
// result.json as untrusted: the branch's own code ran in this VM and could have rewritten it.
// No imports from the repo: this file must run alone from the stage folder.
// mutant: ["summary line not anchored", "/^self-checks: (\\d+) PASS, (\\d+) FAIL, (\\d+) TIMEOUT, (\\d+) SKIP\\s*$/m", "/self-checks: (\\d+) PASS/m"]
// mutant: ["NOT PASS lines dropped", "NOT_PASS = /^\\s*NOT PASS (.+)$/gm", "NOT_PASS = /^\\s*NEVER (.+)$/gm"]
// mutant: ["unlisted scripts not failing", "summary.fail + unlisted", "summary.fail"]
// mutant: ["selftest exit code ignored", "code === 0 && s.fail === 0", "s.fail === 0"]
// mutant: ["build exit code ignored", "r.code === 0 && e.exists(pkg)", "e.exists(pkg)"]
// mutant: ["no EA refs counted as PASS", "verdict: 'SKIP'", "verdict: 'PASS'"]
// mutant: ["failing list not capped", ".slice(0, 20)", ".slice(0)"]
// mutant: ["csc message text kept", "return `${rel}:${m[2]} ${m[3]}`;", "return l;"]
// mutant: ["absolute csc path kept", "if (/^[A-Za-z]:|^[\\\\/]/.test(rel)) return m[3];", "if (false) return m[3];"]
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { cpSync, existsSync, mkdirSync, readFileSync, symlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { cleanGitEnv } from '../git-env.ts';

export type Exec = (step: string, cmd: string, args: string[], o: { cwd: string; env: Record<string, string>; timeoutS: number }) => { code: number; out: string; seconds: number };
export type Env = {
  exec: Exec; exists: (p: string) => boolean; sha256: (p: string) => string; copy: (from: string, to: string) => void;
  link: (target: string, at: string) => void; write: (name: string, text: string) => void; elapsedS: () => number;
};
export type Opts = { sha: string; src: string; out: string; steamRef: string; eaRef: string; work: string; node: string };
type Build = { verdict: 'PASS' | 'FAIL' | 'SKIP'; sha256?: string; seconds?: number };

// tools/selftest-all.ts prints `self-checks: N PASS, N FAIL, N TIMEOUT, N SKIP`, then `  NOT PASS <STATUS> <file>` per check, `  UNLISTED <file>`
export const SUMMARY = /^self-checks: (\d+) PASS, (\d+) FAIL, (\d+) TIMEOUT, (\d+) SKIP\s*$/m;
export const NOT_PASS = /^\s*NOT PASS (.+)$/gm;
export const UNLISTED = /^\s*UNLISTED (\S+)\s*$/gm;
// csc errors (`file.cs(12,5): error CS1002: ; expected`), build-fixes' own refusals, and node's uncaught errors
export const BUILD_ERR = /error CS\d{4}:|^missing game DLLs|^Error: |^\S+Error: /m;
// Failing lines carry names and file:line only (docs/1022 §1, Rodney's Q4 + review): the poller withholds any other line, so this
// script never writes message text, log tails or paths outside the source tree.
export const NOT_PASS_NAME = /^(COMPILE FAIL|FAIL|TIMEOUT|SKIP) ([^\s:]+)(?::|\s|$)/;
export const CSC_ERR = /^\s*(.+?)\((\d{1,6}),\d{1,6}\): error (CS\d{4}):/;
export const selftestName = (l: string) => { const m = NOT_PASS_NAME.exec(l.trim()); return m ? `${m[1]} ${m[2].replace(/\\/g, '/')}` : null; };
// `C:\work\src\mods\x.cs(12,5): error CS1002: ; expected` -> `mods/x.cs:12 CS1002`; a path outside the copied source -> the code alone
export function buildName(l: string, srcRoot: string): string | null {
  const m = CSC_ERR.exec(l);
  if (!m) return /^\s*missing game DLLs/.test(l) ? 'missing game DLLs' : null;
  const root = srcRoot.replace(/[\\/]+$/, '') + '\\';
  const rel = (m[1].toLowerCase().startsWith(root.toLowerCase()) ? m[1].slice(root.length) : m[1]).replace(/\\/g, '/');
  if (/^[A-Za-z]:|^[\\/]/.test(rel)) return m[3];
  return `${rel}:${m[2]} ${m[3]}`;
}

export function parseSelftest(out: string, code: number) {
  const m = SUMMARY.exec(out);
  const notPass = [...out.matchAll(NOT_PASS)].map(x => selftestName(x[1])).filter((x): x is string => !!x), unlisted = [...out.matchAll(UNLISTED)].map(x => `UNLISTED ${x[1]}`);
  if (!m) return { ran: false, pass: 0, fail: 0, timeout: 0, skip: 0, lines: ['selftest-all printed no summary', ...notPass], ok: false };
  const summary = { pass: Number(m[1]), fail: Number(m[2]), timeout: Number(m[3]), skip: Number(m[4]) };
  const s = { ...summary, fail: summary.fail + unlisted.length };
  return { ran: true, ...s, lines: [...notPass, ...unlisted], ok: code === 0 && s.fail === 0 && s.timeout === 0 };
}
// the build's error lines as names: csc file:line + code, or the fixed phrase; anything else stays in the log only
export function buildLines(out: string, srcRoot: string): string[] {
  return [...new Set(out.split(/\r?\n/).filter(l => BUILD_ERR.test(l)).map(l => buildName(l, srcRoot)).filter((x): x is string => !!x))];
}

export function runAll(o: Opts, e: Env): Record<string, unknown> {
  cleanGitEnv();
  const failing: string[] = [];
  e.copy(o.src, join(o.work, 'src'));
  const src = join(o.work, 'src');
  // local-only self-checks look for game-copy/assemblies (selftest-all.ts LOCAL_ONLY needs); the target is the read-only Steam map
  if (e.exists(o.steamRef)) e.link(o.steamRef, join(src, 'game-copy', 'assemblies'));
  const build = (tag: string, ref: string): Build => {
    if (!e.exists(ref)) { failing.push(`${tag}: no reference assemblies mapped`); return { verdict: 'SKIP' }; }
    const dir = join(o.work, `build-${tag}`);
    const r = e.exec(`${tag}-build`, o.node, [join('tools', 'setup', 'build-fixes.ts')], { cwd: src, env: { TS3_REF_DIR: ref, TS3_BUILD_DIR: dir }, timeoutS: 600 });
    e.write(`${tag}-build.log`, r.out);
    const pkg = join(dir, 'ts3fixes.package');
    const ok = r.code === 0 && e.exists(pkg);
    if (!ok) failing.push(...buildLines(r.out, src).map(l => `${tag}: ${l}`), ...(r.code === 0 ? [`${tag}: exit 0 but no ts3fixes.package`] : [`${tag}: build-fixes exit ${r.code}`]));
    return { verdict: ok ? 'PASS' : 'FAIL', seconds: Math.round(r.seconds), ...(ok ? { sha256: e.sha256(pkg) } : {}) };
  };
  const steam = build('steam', o.steamRef), ea = build('ea', o.eaRef);
  // the git archive has no .git; selftest-all and some checks ask git (HEAD, --changed vs master): a one-commit repo on master
  for (const a of [['init', '-q', '-b', 'master'], ['add', '-A'], ['-c', 'user.name=ts3-ci', '-c', 'user.email=ci@localhost', 'commit', '-q', '--no-verify', '-m', o.sha]])
    e.exec('git', 'git', a, { cwd: src, env: {}, timeoutS: 300 });
  // CI=1: the one-commit repo has no old base ref, which hookbodies reports as SKIP under CI instead of FAIL (smoke 1, 12-16)
  const t = e.exec('selftest', o.node, [join('tools', 'selftest-all.ts'), '--no-lock', '--defer-timing'], { cwd: src, env: { CI: '1' }, timeoutS: 1200 });
  e.write('selftest.log', t.out);
  const s = parseSelftest(t.out, t.code);
  if (!s.ok) failing.push(...s.lines.map(l => `selftest: ${l}`), ...(s.ran && t.code !== 0 && !s.lines.length ? [`selftest: selftest-all exit ${t.code}`] : []));
  const result = { schema: 'ts3-ci-result/1', sha: o.sha, steam, ea, selftest: { pass: s.pass, fail: s.fail, timeout: s.timeout, skip: s.skip, ran: s.ran },
    failing: failing.map(l => l.slice(0, 400)).slice(0, 20), durationS: Math.min(7200, Math.round(e.elapsedS())) };
  e.write('result.json', JSON.stringify(result, null, 1));
  e.write('done.flag', 'done\n');
  return result;
}

const LOG_CAP = 2 << 20;   // per log file; the out folder is size-capped by the poller too
function realEnv(out: string, t0: bigint): Env {
  return {
    exec: (step, cmd, args, o) => {
      const s = process.hrtime.bigint();
      const r = spawnSync(cmd, args, { cwd: o.cwd, env: { ...process.env, ...o.env }, encoding: 'utf8', maxBuffer: 64 << 20, windowsHide: true, timeout: o.timeoutS * 1000 });
      const text = `${r.stdout ?? ''}${r.stderr ?? ''}${r.error ? `\n${step}: ${r.error.message}` : ''}`;
      return { code: r.status ?? 1, out: text.length > LOG_CAP ? text.slice(-LOG_CAP) : text, seconds: Number(process.hrtime.bigint() - s) / 1e9 };
    },
    exists: existsSync,
    sha256: p => createHash('sha256').update(readFileSync(p)).digest('hex'),
    copy: (from, to) => { mkdirSync(to, { recursive: true }); cpSync(from, to, { recursive: true, verbatimSymlinks: true }); },
    link: (target, at) => { mkdirSync(join(at, '..'), { recursive: true }); symlinkSync(target, at, 'junction'); },
    write: (name, text) => writeFileSync(join(out, name), text),
    elapsedS: () => Number(process.hrtime.bigint() - t0) / 1e9,
  };
}

export function selfCheck(): void {
  cleanGitEnv();
  // real format lines (tools/selftest-all.ts console.log strings)
  const so = ['  PASS    tools/ci/ci-common.ts --self-check (0.4 s)', '  FAIL    tools/x.ts --self-check (1.0 s)', 'phases: 500 PURE (no lock, 40 s), 30 SLOW (4 slots per machine), 20 TIMING (exclusive lock per check), 20 TIMING deferred',
    'self-checks: 812 PASS, 1 FAIL, 0 TIMEOUT, 14 SKIP', '  NOT PASS FAIL tools/x.ts', 'without self-check: 9 listed in NO_SELF_CHECK, 1 UNLISTED (add a self-check or a NO_SELF_CHECK entry):', '  UNLISTED tools/new.ts', 'total 230.1 s (own run 229.0 s)'].join('\n');
  assert.ok(SUMMARY.test('self-checks: 812 PASS, 1 FAIL, 0 TIMEOUT, 14 SKIP') && !SUMMARY.test('self-checks so far: 3 PASS, 0 FAIL, 0 TIMEOUT, 2 did not run (run stopped, no stamp)') && !SUMMARY.test('x self-checks: 1 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP'));
  assert.deepEqual([...'  NOT PASS TIMEOUT tools/y.ts (120 s)\n  PASS    tools/z.ts'.matchAll(NOT_PASS)].map(m => m[1]), ['TIMEOUT tools/y.ts (120 s)']);
  assert.deepEqual([...'  UNLISTED tools/new.ts\nUNLISTED a b'.matchAll(UNLISTED)].map(m => m[1]), ['tools/new.ts']);
  const p = parseSelftest(so, 1);
  assert.deepEqual({ ran: p.ran, pass: p.pass, fail: p.fail, ok: p.ok, lines: p.lines }, { ran: true, pass: 812, fail: 2, ok: false, lines: ['FAIL tools/x.ts', 'UNLISTED tools/new.ts'] });
  // names only: the status and the file, never the reason text (real selftest-all.ts notPass shapes)
  for (const [l, want] of [['TIMEOUT tools/y.ts (120 s)', 'TIMEOUT tools/y.ts'], ['COMPILE FAIL tools/z.ts: SyntaxError: Unexpected token', 'COMPILE FAIL tools/z.ts'], ['FAIL tools/x.ts', 'FAIL tools/x.ts'],
    ['SKIP tools\\w.ts', 'SKIP tools/w.ts'], ['weird text 4d5a9000', null]] as [string, string | null][]) assert.equal(selftestName(l), want, l);
  assert.deepEqual(parseSelftest('  NOT PASS COMPILE FAIL tools/z.ts: SyntaxError: x\nboom: secret tail line\n', 1).lines, ['selftest-all printed no summary', 'COMPILE FAIL tools/z.ts'], 'no log tail');
  assert.equal(parseSelftest('self-checks: 5 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP\n', 0).ok, true);
  assert.equal(parseSelftest('self-checks: 5 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP\n', 1).ok, false, 'a non-zero exit (compile error) is not green');
  assert.equal(parseSelftest('self-checks: 5 PASS, 0 FAIL, 1 TIMEOUT, 0 SKIP\n', 0).ok, false);
  assert.equal(parseSelftest('FAIL run aborted: x\n', 1).ran, false);
  assert.ok(BUILD_ERR.test('mods\\ts3fixes\\src\\Sample.cs(12,5): error CS1002: ; expected') && BUILD_ERR.test('missing game DLLs in C:\\ci\\ref-ea: UI. Run tools/extract-assemblies.ts first.')
    && BUILD_ERR.test('TypeError: x is not a function') && !BUILD_ERR.test('warning CS0168: unused') && !BUILD_ERR.test('built build/ts3fixes.package'));
  assert.deepEqual(buildLines('a\nb\nc\nd\n', 'C:\\work\\src'), [], 'no log tail');
  assert.deepEqual(buildLines(['C:\\work\\src\\mods\\ts3fixes\\src\\Sample.cs(12,5): error CS1002: ; expected', 'mods\\ts3fixes\\src\\B.cs(3,1): error CS0246: The type or namespace name \'Foo\' could not be found',
    'C:\\ci\\ref-ea\\UI.dll(1,1): error CS0009: Metadata file could not be opened', 'missing game DLLs in C:\\ci\\ref-ea: UI. Run tools/extract-assemblies.ts first.', 'TypeError: x is not a function',
    'C:\\WORK\\SRC\\mods\\ts3fixes\\src\\Sample.cs(12,9): error CS1002: ; expected'].join('\r\n'), 'C:\\work\\src'),
    ['mods/ts3fixes/src/Sample.cs:12 CS1002', 'mods/ts3fixes/src/B.cs:3 CS0246', 'CS0009', 'missing game DLLs']);
  // a whole run with fakes: Steam builds, EA refs missing, selftest with one failure
  const files = new Set(['C:\\ci\\ref-steam']), wrote: Record<string, string> = {}, calls: string[] = [];
  const env = (over: Partial<Env> = {}): Env => ({
    exec: (step, _c, args, o) => { calls.push(`${step} ${args.join(' ')} ${JSON.stringify(o.env)}`); if (step === 'steam-build') files.add(join(o.env.TS3_BUILD_DIR, 'ts3fixes.package'));
      return step === 'selftest' ? { code: 1, out: so, seconds: 200 } : { code: 0, out: 'built', seconds: 70.4 }; },
    exists: f => files.has(f), sha256: () => 'c'.repeat(64), copy: (a, b) => calls.push(`copy ${a} ${b}`), link: (a, b) => calls.push(`link ${a} ${b}`),
    write: (n, t) => { wrote[n] = t; }, elapsedS: () => 400.2, ...over });
  const o: Opts = { sha: 'a'.repeat(40), src: 'C:\\ci\\src', out: 'C:\\ci\\out', steamRef: 'C:\\ci\\ref-steam', eaRef: 'C:\\ci\\ref-ea', work: 'C:\\work', node: 'node' };
  const r = runAll(o, env()) as any;
  assert.equal(r.steam.verdict, 'PASS'); assert.equal(r.steam.sha256, 'c'.repeat(64)); assert.equal(r.steam.seconds, 70);
  assert.deepEqual(r.ea, { verdict: 'SKIP' });
  assert.deepEqual(r.selftest, { pass: 812, fail: 2, timeout: 0, skip: 14, ran: true });
  assert.deepEqual(r.failing, ['ea: no reference assemblies mapped', 'selftest: FAIL tools/x.ts', 'selftest: UNLISTED tools/new.ts']);
  assert.equal(r.durationS, 400);
  assert.ok(calls[0].startsWith('copy C:\\ci\\src') && calls[1].startsWith('link C:\\ci\\ref-steam') && calls[2].includes('"TS3_REF_DIR":"C:\\\\ci\\\\ref-steam"'));
  assert.ok(calls.some(c => c.startsWith('selftest ') && c.includes('--no-lock --defer-timing')));
  const gc = calls.findIndex(c => c.startsWith('git ') && c.includes(' commit -q'));
  assert.ok(gc >= 0 && gc < calls.findIndex(c => c.startsWith('selftest ')) && calls.some(c => c.startsWith('git init -q -b master')), 'git repo made before selftest');
  assert.deepEqual(Object.keys(wrote), ['steam-build.log', 'selftest.log', 'result.json', 'done.flag'], 'result.json, then done.flag, last');
  assert.deepEqual(Object.keys(JSON.parse(wrote['result.json'])).sort(), ['durationS', 'ea', 'failing', 'schema', 'selftest', 'sha', 'steam']);
  // a failed build: no hash, error lines kept; exit 0 without a package is a FAIL too; failing capped at 20
  files.clear(); files.add('C:\\ci\\ref-steam'); files.add('C:\\ci\\ref-ea');
  const many = Array.from({ length: 30 }, (_, i) => `F${i}.cs(1,1): error CS1002: ; expected`).join('\n');
  const r2 = runAll(o, env({ exec: (step) => step === 'selftest' ? { code: 0, out: 'self-checks: 3 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP', seconds: 1 } : step === 'steam-build' ? { code: 1, out: many, seconds: 5 } : { code: 0, out: 'ok', seconds: 5 } })) as any;
  assert.deepEqual(r2.steam, { verdict: 'FAIL', seconds: 5 }); assert.equal(r2.ea.verdict, 'FAIL');
  assert.equal(r2.failing.length, 20); assert.equal(r2.failing[0], 'steam: F0.cs:1 CS1002');
  const r3 = runAll(o, env({ exec: (step) => step === 'selftest' ? { code: 0, out: 'self-checks: 3 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP', seconds: 1 } : { code: 0, out: 'ok', seconds: 5 } })) as any;
  assert.deepEqual(r3.failing, ['steam: exit 0 but no ts3fixes.package', 'ea: exit 0 but no ts3fixes.package']);
  // a package left from a build that then failed (non-zero exit) is not a PASS
  files.add(join('C:\\work', 'build-steam', 'ts3fixes.package'));
  const r4 = runAll(o, env({ exec: (step) => step === 'selftest' ? { code: 0, out: 'self-checks: 3 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP', seconds: 1 } : { code: 2, out: 'late failure', seconds: 5 } })) as any;
  assert.equal(r4.steam.verdict, 'FAIL'); assert.ok(r4.failing.includes('steam: build-fixes exit 2'));
  console.log('sandbox-run self-check ok');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values } = parseArgs({ options: { 'self-check': { type: 'boolean' }, sha: { type: 'string' }, src: { type: 'string' }, out: { type: 'string' }, 'steam-ref': { type: 'string' }, 'ea-ref': { type: 'string' } } });
  if (values['self-check']) selfCheck();
  else {
    const t0 = process.hrtime.bigint();
    if (!/^[0-9a-f]{40}$/.test(values.sha ?? '')) { console.error('--sha <40 hex> required'); process.exit(3); }
    const o: Opts = { sha: values.sha!, src: values.src ?? 'C:\\ci\\src', out: values.out ?? 'C:\\ci\\out', steamRef: values['steam-ref'] ?? 'C:\\ci\\ref-steam', eaRef: values['ea-ref'] ?? 'C:\\ci\\ref-ea', work: 'C:\\work', node: process.execPath };
    const r = runAll(o, realEnv(o.out, t0));
    console.log(JSON.stringify(r));
  }
}

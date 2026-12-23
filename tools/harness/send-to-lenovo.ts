// Send logs or other triage files to the Lenovo through the exchange share (Rodney 2026-12-13). Any agent may run it, no permission needed; it never prints file content.
//   node tools/harness/send-to-lenovo.ts --job <name> [--root <worktree>] --why "<reason>" [--big]
//   node tools/harness/send-to-lenovo.ts --file <path> [--file <path>...] [--name <label>] --why "<reason>" [--big]
//   node tools/harness/send-to-lenovo.ts --self-check
// --job copies that job's logs from <root>/probe-out/queue and <root>/probe-out (job log, probe log, ts3native, bridge logs, ScriptError xml, repro jsonl).
// Destination: only <lenovoDrop>/<UTC date>-<job|name>/ (config tools/harness/log-guard.config.json, checked after path resolving). Never overwrites; writes manifest-<HHMMSS>.txt with the reason.
// Refused: secrets (.env, credentials, keys, tokens, settings), Claude data/transcripts, anything outside the repo checkout and its worktrees (real path, so junctions do not escape),
// the game's Documents folder, crash report folders. Total above 2 GB needs --big. The config path is per machine: Windows here, edit it on Ubuntu/macOS.
// shortcut: paths compare lower-case on every OS, upgrade if two repos differing only by case ever exist.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, realpathSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { basename, dirname, join, relative, resolve, isAbsolute } from 'node:path';

export const BIG_BYTES = 2 * 1024 ** 3;
const norm = (p: string) => p.replace(/\\/g, '/').toLowerCase();
const SECRET_NAME = /^\.env|^\.npmrc$|^\.netrc$|credential|secret|token|passw|^id_(rsa|ed25519|ecdsa|dsa)|\.(pem|key|pfx|p12|ppk|kdbx|keystore|jks)$|^settings(\.local)?\.json$|^application[-.].*\.(ya?ml|properties)$|^usage-latest\.json$/;
const CRASH_DIR = /(^|\/)(crash-?reports?|crash_reports?|crashdumps|reportarchive|reportqueue|wer)(\/|$)/;
const JOB_EXT = /\.(log|txt|jsonl|xml|png|jpg)$/i;
export type Ctx = { roots: string[]; home: string };

/** Reason a real (resolved) path may not be sent, or null. */
export function refuse(real: string, ctx: Ctx, mut?: string): string | null {
  const n = norm(real), name = basename(n), home = norm(ctx.home);
  if (mut !== 'secret' && SECRET_NAME.test(name)) return 'secret-like file name';
  if (mut !== 'claude' && (/\/\.claude\/projects\//.test(n) || n.startsWith(home + '/.claude/'))) return 'Claude data or transcript';
  if (mut !== 'docs' && /\/documents\/electronic arts(\/|$)/.test(n)) return 'game Documents folder';
  if (mut !== 'crash' && CRASH_DIR.test(n)) return 'crash report folder';
  if (mut !== 'root' && !ctx.roots.some(r => n === norm(r) || n.startsWith(norm(r) + '/'))) return 'outside the repo and its worktrees';
  return null;
}
/** Files of one job in a directory listing: the job name bounded by - _ . on both sides. */
export function jobFiles(names: string[], job: string): string[] {
  const rx = new RegExp(`(^|[-_.])${job.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}([-_.]|$)`, 'i');
  return names.filter(f => JOB_EXT.test(f) && rx.test(f));
}
/** Day folder inside the drop; the label cannot climb out and the result is checked after resolving. */
export function dropDir(drop: string, label: string, date: string): string {
  if (!/^[A-Za-z0-9][A-Za-z0-9._-]*$/.test(label) || label.includes('..')) throw new Error(`bad label: ${label}`);
  const d = resolve(drop, `${date}-${label}`), rel = relative(resolve(drop), d);
  if (rel.startsWith('..') || isAbsolute(rel) || dirname(d) !== resolve(drop)) throw new Error('destination outside the drop folder');
  return d;
}
export const needsBig = (total: number, big: boolean) => total > BIG_BYTES && !big;

function main(a: string[]) {
  const all = (k: string) => a.flatMap((x, i) => (x === k && a[i + 1] ? [a[i + 1]] : []));
  const one = (k: string) => all(k).pop(), job = one('--job'), why = one('--why'), files = all('--file');
  if ((!job && !files.length) || !why || why.length < 10) { console.error('usage: --job <name> [--root <worktree>] | --file <path>...  [--name <label>]  --why "<reason, 10+ chars>"  [--big]'); process.exit(1); }
  const common = execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', windowsHide: true }).trim();
  const ctx: Ctx = { roots: [realpathSync(dirname(common))], home: homedir() };
  const cfg = JSON.parse(readFileSync(resolve(import.meta.dirname, 'log-guard.config.json'), 'utf8')), drop = String(cfg.lenovoDrop ?? '');
  if (!drop || !existsSync(drop)) { console.error('exchange drop folder missing (config lenovoDrop); nothing sent'); process.exit(3); }
  let paths = files.map(f => resolve(f));
  if (job) {
    const root = resolve(one('--root') ?? '.');
    for (const d of [join(root, 'probe-out', 'queue'), join(root, 'probe-out')]) if (existsSync(d)) paths.push(...jobFiles(readdirSync(d), job).map(f => join(d, f)).filter(f => statSync(f).isFile()));
  }
  const ok: { real: string; size: number }[] = []; let bad = 0;
  for (const p of new Set(paths)) {
    if (!existsSync(p) || !statSync(p).isFile()) { console.log(`REFUSED ${basename(p)}: not a file`); bad++; continue; }
    const real = realpathSync(p), why1 = refuse(real, ctx) ?? refuse(p, ctx);
    if (why1) { console.log(`REFUSED ${basename(p)}: ${why1}`); bad++; continue; }
    ok.push({ real, size: statSync(real).size });
  }
  const total = ok.reduce((s, f) => s + f.size, 0);
  if (needsBig(total, a.includes('--big'))) { console.error(`total ${total} bytes is above 2 GB: nothing sent, add --big if it is really needed`); process.exit(4); }
  if (!ok.length) { console.error('nothing to send'); process.exit(bad ? 5 : 6); }
  const now = new Date(), date = now.toISOString().slice(0, 10), hms = now.toISOString().slice(11, 19).replace(/:/g, '');
  const dir = dropDir(drop, job ?? one('--name') ?? 'files', date); mkdirSync(dir, { recursive: true });
  const sent: string[] = [];
  for (const f of ok) {
    const to = join(dir, basename(f.real));
    if (existsSync(to)) { console.log(`SKIP (exists) ${basename(to)}`); continue; }
    copyFileSync(f.real, to); sent.push(`${basename(to)} ${f.size}`); console.log(`${basename(to)} ${f.size}`);
  }
  if (sent.length) writeFileSync(join(dir, `manifest-${hms}.txt`), `sent ${now.toISOString()}\nwhy: ${why}\n${sent.join('\n')}\n`, { flag: 'wx' });
  console.log(`sent ${sent.length} file(s), ${total} bytes to ${basename(dir)}${bad ? `, ${bad} refused` : ''}`);
}

function selfCheck() {
  const ctx: Ctx = { roots: ['C:/r', 'C:/Users/<user>/Documents'], home: 'C:/Users/<user>' };
  const T: [string, string, boolean][] = [ // name, path, allowed
    ['job log', 'C:/r/probe-out/queue/q-j.log', true], ['worktree log', 'C:/r/.claude/worktrees/w/probe-out/queue/a-ts3native.log', true], ['screenshot', 'C:/r/probe-out/shot.png', true],
    ['.env', 'C:/r/.env', false], ['.env.local', 'C:/r/.env.local', false], ['credentials', 'C:/r/probe-out/credentials.json', false], ['pem', 'C:/r/k/server.pem', false], ['key', 'C:/r/id_rsa', false],
    ['token file', 'C:/r/probe-out/github-token.txt', false], ['settings', 'C:/r/.claude/settings.local.json', false], ['spring yml', 'C:/r/application-prod.yml', false],
    ['transcript', 'C:/Users/<user>/.claude/projects/p/s.jsonl', false], ['home claude', 'C:/Users/<user>/.claude/hooks/x.log', false], ['repo claude projects', 'C:/r/.claude/projects/p/s.jsonl', false],
    ['outside', 'C:/Users/<user>/Desktop/a.log', false], ['sibling prefix', 'C:/r2/a.log', false], ['backslash', 'C:\\r\\probe-out\\queue\\a.log', true],
    ['game Documents', 'C:/Users/<user>/Documents/Electronic Arts/The Sims 3/ts3native.log', false], ['crash reports', 'C:/r/probe-out/crash-reports/c1.txt', false], ['WER', 'C:/r/WER/a.log', false],
  ];
  const run = (mut?: string) => T.filter(([, p, ok]) => (refuse(p, ctx, mut) === null) !== ok).map(t => t[0]);
  assert.deepEqual(run(), [], 'refuse table');
  for (const m of ['secret', 'claude', 'docs', 'crash', 'root']) assert.ok(run(m).length > 0, `mutant ${m} survived`);
  const names = ['q-2026-j1-bp-careers.log', 'q-j1-bp-careers-probe.log', 'q-bp-careers-1015-ts3native.log', 'q-bp-careers2.log', 'xbp-careers.log', 'q-bp-careers.exe', 'q-bp.careers.xml'];
  assert.deepEqual(jobFiles(names, 'bp-careers'), ['q-2026-j1-bp-careers.log', 'q-j1-bp-careers-probe.log', 'q-bp-careers-1015-ts3native.log']);
  assert.deepEqual(jobFiles(names, 'bp.careers'), ['q-bp.careers.xml']); // dot is literal, not a wildcard
  const drop = resolve('C:/ex/to-lenovo');
  assert.equal(dropDir(drop, 'job-1', '2026-12-13'), resolve(drop, '2026-12-13-job-1'));
  for (const bad of ['../x', 'a/b', 'a\\b', '..', 'C:/x', '', '-x', 'a..b']) assert.throws(() => dropDir(drop, bad, '2026-12-13'), bad);
  assert.ok(needsBig(BIG_BYTES + 1, false) && !needsBig(BIG_BYTES + 1, true) && !needsBig(BIG_BYTES, false));
  console.log(`send-to-lenovo self-check ok (${T.length} path cases, 5 mutants killed)`);
}
if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) main(process.argv.slice(2));

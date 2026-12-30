// Shared pieces of the R7 build tooling on the build laptop (docs/1022): config, the busy guard (game first), the untrusted
// result.json parser, the text sanitizer for PR comments, the git mirror of redemptor/* heads and the PR comment poster.
// Used by tools/ci/mod-poller.ts, tools/ci/rea-runner.ts and tools/ci/preflight.ts. Nothing here runs branch content.
//   node tools/ci/ci-common.ts --self-check
// Every external effect (processes, files, network, clock) is injected, so the self-check runs on Linux with fakes.
// mutant: ["result size cap off", "if (bytes > RESULT_MAX_BYTES)", "if (false)"]
// mutant: ["result sha not compared", "if (o.sha !== expectSha)", "if (false)"]
// mutant: ["unknown result key accepted", "const extra = Object.keys(o).filter(k => !RESULT_KEYS.includes(k));", "const extra: string[] = [];"]
// mutant: ["prefix filter off", "!c.prefixes || c.prefixes.some(p => branch.startsWith(p.slice(0, -2)))", "true"]
// mutant: ["host default changed", "c.host ?? 'unnamed'", "c.host ?? 'x'"]
// mutant: ["verdict set widened", "!VERDICTS.includes(b.verdict)", "typeof b.verdict !== 'string'"]
// mutant: ["count upper bound off", "n <= max", "true"]
// mutant: ["too many failing lines accepted", "o.failing.length > FAILING_MAX", "false"]
// mutant: ["backticks kept", ".replace(/`/g, \"'\")", ""]
// mutant: ["mentions kept", ".replace(/@/g, '(at)')", ""]
// mutant: ["blob kept", ".replace(BLOB, '<blob>')", ""]
// mutant: ["user path kept", ".replace(USER_PATH, '$1\\\\Users\\\\<user>')", ""]
// mutant: ["hold ignored", "if (e.exists(join(e.queueDir, 'hold')))", "if (false)"]
// mutant: ["EA game exe not seen", "if (OTHER_GAME_EXES.includes(n))", "if (false)"]
// mutant: ["apex marker ignored", "if (e.exists(join(e.mainRoot, 'probe-out', 'apex', 'restore-pending.json')))", "if (false)"]
// mutant: ["selftest TIMING lock ignored", "if (e.exists(join(e.mainRoot, 'probe-out', 'selftest', 'lock')))", "if (false)"]
// mutant: ["backlog ignored", "if (backlog.length)", "if (false)"]
// mutant: ["windows path allows quotes", "WIN_ABS = /^[A-Za-z]:\\\\(?:[A-Za-z0-9 _.()+-]+\\\\)*[A-Za-z0-9 _.()+-]*$/", "WIN_ABS = /^[A-Za-z]:\\\\.*$/"]
// mutant: ["branch allows dot-dot", "!b.includes('..')", "true"]
// mutant: ["queue folder without owners/ counts idle", "if (!e.exists(join(e.queueDir, 'owners')))", "if (false)"]
// mutant: ["TS3_QUEUE_DIR not required", "if (!q || !c) return { why:", "if (false) return { why:"]
// mutant: ["queue dir of a worktree accepted", "if (!fs.isDir(P.join(mainRoot, '.git')))", "if (false)"]
// mutant: ["queue dir without owners/ accepted", "if (!fs.isDir(P.join(queueDir, 'owners')))", "if (false)"]
// mutant: ["failing line free text accepted", "if (!m) return false;", "if (!m) return true;"]
// mutant: ["failing path not in the tree accepted", "return known.has(p);", "return true;"]
// mutant: ["failing path length cap off", "if (p.length > 160 ||", "if ("]
// mutant: ["comment not marked self-reported", "SELF_REPORTED = `self-reported by the branch's own run, not a gate`", "SELF_REPORTED = ``"]
// mutant: ["mirror fetch without fsck", "'-c', 'fetch.fsckObjects=true', ", ""]
// mutant: ["git taken from PATH", "const f = run(git, [", "const f = run('git', ["]
import assert from 'node:assert/strict';
import { join, posix, sep, win32 } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { buildLines, parseSelftest } from './sandbox-run.ts';

// ---------- patterns (each has matching and non-matching cases in selfCheck) ----------
export const SHA = /^[0-9a-f]{40}$/;
// redemptor/<topic> (Redemptor) or duet/<topic> (Claude Duet, which cannot build itself), up to 4 path parts of [A-Za-z0-9._-]; '..' and a '.lock' end refused separately (git refuses them too)
export const BRANCH = /^(?:redemptor|duet)\/[A-Za-z0-9][A-Za-z0-9._-]{0,63}(?:\/[A-Za-z0-9][A-Za-z0-9._-]{0,63}){0,3}$/;
export const branchOk = (b: string) => BRANCH.test(b) && !b.includes('..') && !b.endsWith('.lock');
// the GitHub token: TS3_CI_TOKEN in the environment (the task wrapper decrypts it, DPAPI for the CI user); never a readable file
export function ciToken(env: Record<string, string | undefined> = process.env): string {
  const t = (env.TS3_CI_TOKEN ?? '').trim();
  if (!TOKEN.test(t)) throw new Error('TS3_CI_TOKEN unset or of an unexpected form');
  return t;
}
export const REPO = /^[A-Za-z0-9-]{1,39}\/[A-Za-z0-9._-]{1,100}$/;
// absolute Windows path without the characters cmd.exe, PowerShell or XML treat specially (& | < > ^ % " ' ` ! ; , = $ @)
export const WIN_ABS = /^[A-Za-z]:\\(?:[A-Za-z0-9 _.()+-]+\\)*[A-Za-z0-9 _.()+-]*$/;
// the same rule for POSIX paths (self-check and Linux dry runs only)
export const POSIX_ABS = /^\/(?:[A-Za-z0-9 _.()+-]+\/)*[A-Za-z0-9 _.()+-]*$/;
export const absPathOk = (p: string, platform = process.platform) => (platform === 'win32' ? WIN_ABS : POSIX_ABS).test(p) && !/(^|[\\/])\.\.([\\/]|$)/.test(p);
// a fine-grained PAT (github_pat_...) or a classic one (ghp_...): only these characters ever go into a header
export const TOKEN = /^(?:github_pat_|ghp_)[A-Za-z0-9_]{20,250}$/;

// ---------- config (probe-out/ci/config.json on the build laptop; never in git) ----------
export type ReaEdition = { project: string; name: string; program: string; managedIndex?: string };
export type Config = {
  repo: string; pr: number; git: string; steamRefDir: string; eaRefDir?: string; toolsDir: string; tokenFile: string;
  runsPerHour: number; timeoutMin: number; maxOutMB: number; memoryMB: number; testRequestMaxMin?: number; allowedUtcHours?: number[];
  host?: string; prefixes?: string[]; requestTimeoutHours?: number; claimAuthors?: string[];   // multi-host (docs/1022 §11)
  rea?: { headless: string; editions: Partial<Record<'steam167' | 'ea169' | 'retail167', ReaEdition>> };
};
export const HOST = /^[a-z0-9][a-z0-9-]{0,31}$/;
export const PREFIX = /^[a-z0-9][a-z0-9-]{0,30}\/\*\*$/;
// host name of this machine in comments and claims; installs without the key get a neutral name (and the poller warns)
export const hostOf = (c: Pick<Config, 'host'>) => c.host ?? 'unnamed';
// no prefixes key = every prefix (today's behaviour of old installs)
export const prefixOk = (c: Pick<Config, 'prefixes'>, branch: string) => !c.prefixes || c.prefixes.some(p => branch.startsWith(p.slice(0, -2)));
export const configWarnings = (c: Pick<Config, 'host' | 'prefixes'>): string[] => [...(c.host ? [] : ['config has no "host": using "unnamed" in comments and claims (set host in config.json, docs/1022 §11)']), ...(c.prefixes ? [] : ['config has no "prefixes": building and serving every redemptor/** and duet/** branch (set prefixes in config.json, docs/1022 §11)'])];
const int = (v: unknown, lo: number, hi: number) => typeof v === 'number' && Number.isInteger(v) && v >= lo && v <= hi;
export function parseConfig(text: string, platform = process.platform): Config {
  const o = JSON.parse(text), bad: string[] = [];
  const path = (k: string, v: unknown, need = true) => { if (v === undefined && !need) return; if (typeof v !== 'string' || !absPathOk(v, platform)) bad.push(`${k}: absolute path without special characters`); };
  const allowed = ['repo', 'pr', 'git', 'steamRefDir', 'eaRefDir', 'toolsDir', 'tokenFile', 'runsPerHour', 'timeoutMin', 'maxOutMB', 'memoryMB', 'testRequestMaxMin', 'allowedUtcHours', 'rea', 'host', 'prefixes', 'requestTimeoutHours', 'claimAuthors'];
  for (const k of Object.keys(o)) if (!allowed.includes(k)) bad.push(`unknown key ${k}`);
  if (typeof o.repo !== 'string' || !REPO.test(o.repo)) bad.push('repo: owner/name');
  if (!int(o.pr, 1, 1e7)) bad.push('pr: a PR number');
  // git by absolute path (the host's PATH may put Git's usr\bin first); the mirror is the only thing it touches
  path('git', o.git); path('steamRefDir', o.steamRefDir); path('eaRefDir', o.eaRefDir, false); path('toolsDir', o.toolsDir); path('tokenFile', o.tokenFile);
  o.runsPerHour ??= 2; o.timeoutMin ??= 30; o.maxOutMB ??= 512; o.memoryMB ??= 8192;
  if (!int(o.runsPerHour, 1, 4)) bad.push('runsPerHour: 1-4');
  if (!int(o.timeoutMin, 5, 30)) bad.push('timeoutMin: 5-30 (rule 2: hard timeout 30 min)');
  if (!int(o.maxOutMB, 16, 4096)) bad.push('maxOutMB: 16-4096');
  if (!int(o.memoryMB, 2048, 32768)) bad.push('memoryMB: 2048-32768');
  o.testRequestMaxMin ??= 180;
  if (!int(o.testRequestMaxMin, 15, 1440)) bad.push('testRequestMaxMin: 15-1440 (estimated minutes a staged game test request may take)');
  // host identity: a short name (goes into PR comments and claims) and the branch prefixes this host builds and serves; both optional for old installs (see hostOf / prefixOk)
  if (o.host !== undefined && !(typeof o.host === 'string' && HOST.test(o.host))) bad.push('host: 1-32 of a-z, 0-9, - (for example alienware)');
  if (o.prefixes !== undefined && !(Array.isArray(o.prefixes) && o.prefixes.length >= 1 && o.prefixes.length <= 8 && o.prefixes.every((x: unknown) => typeof x === 'string' && PREFIX.test(x)))) bad.push('prefixes: 1-8 entries like "redemptor/**"');
  o.requestTimeoutHours ??= 24;
  if (!int(o.requestTimeoutHours, 1, 720)) bad.push('requestTimeoutHours: 1-720 (an unapproved test request is released for another host after this long)');
  if (o.claimAuthors !== undefined && !(Array.isArray(o.claimAuthors) && o.claimAuthors.length <= 8 && o.claimAuthors.every((x: unknown) => typeof x === 'string' && /^[A-Za-z0-9-]{1,39}$/.test(x)))) bad.push('claimAuthors: GitHub logins whose claim comments count (default: the repo owner)');
  if (o.allowedUtcHours !== undefined && !(Array.isArray(o.allowedUtcHours) && o.allowedUtcHours.length <= 24 && o.allowedUtcHours.every((h: unknown) => int(h, 0, 23)))) bad.push('allowedUtcHours: hours 0-23');
  if (o.rea !== undefined) {
    path('rea.headless', o.rea?.headless);
    for (const [ed, v] of Object.entries(o.rea?.editions ?? {}) as [string, any][]) {
      if (!['steam167', 'ea169', 'retail167'].includes(ed)) { bad.push(`rea.editions.${ed}: unknown edition`); continue; }
      if (v === null) continue;
      path(`rea.editions.${ed}.project`, v?.project); path(`rea.editions.${ed}.managedIndex`, v?.managedIndex, false);
      if (!/^[A-Za-z0-9_.-]{1,64}$/.test(v?.name ?? '') || !/^[A-Za-z0-9_.-]{1,64}$/.test(v?.program ?? '')) bad.push(`rea.editions.${ed}: name and program are plain file names`);
    }
  }
  if (bad.length) throw new Error(`bad config: ${bad.join('; ')}`);
  return o as Config;
}

// ---------- text that goes into a PR comment ----------
const BLOB = /[A-Za-z0-9+/=_-]{40,}/g;                    // long encoded runs: never carried out of the Sandbox in a comment
const USER_PATH = /([A-Za-z]:)\\Users\\[^\\\s"']+/gi;     // personal path -> placeholder
// one line, printable, no backticks (no fence break-out), no @ (no mentions), capped
export function safeLine(s: string, max = 200): string {
  const t = String(s).replace(/[\u0000-\u001f\u007f-\u009f\u2028\u2029]/g, ' ').replace(/[^\x20-\x7e]/g, '?')
    .replace(USER_PATH, '$1\\Users\\<user>')
    .replace(BLOB, '<blob>')
    .replace(/`/g, "'")
    .replace(/@/g, '(at)')
    .trim();
  return t.length > max ? `${t.slice(0, max - 3)}...` : t;
}

// ---------- result.json from the Sandbox: UNTRUSTED (branch code wrote the folder it sits in) ----------
export const RESULT_SCHEMA = 'ts3-ci-result/1';
export const RESULT_MAX_BYTES = 65536;
export const FAILING_MAX = 20;
// Failing lines (Rodney's Q4 answer allows ~8 KB; the review asks for names or file:line; this does the stricter): only a check name
// with its status, a repo-relative file:line (with an optional csc error code), or one of the fixed build phrases. Free text is
// withheld (counted in the comment), since anything a branch prints there could carry what sits in the read-only maps. A path must be
// a file of the exported tree when the poller knows it, so a run cannot name files that were not pushed. At most 8 KB in all: a
// whitelisted line is at most ~185 characters (path <= 160), so FAILING_MAX lines stay under FAILING_BYTES (self-check proves it).
export const FAILING_BYTES = 8192;
const REL = String.raw`[A-Za-z0-9_.][A-Za-z0-9_.+-]{0,63}(?:/[A-Za-z0-9_.][A-Za-z0-9_.+-]{0,63}){0,11}`;
export const FAILING_LINE = new RegExp(`^(?:steam|ea|selftest): (?:(?:FAIL|TIMEOUT|SKIP|UNLISTED|COMPILE FAIL) (${REL})|(${REL}):\\d{1,6}(?: CS\\d{4})?|CS\\d{4}`
  + '|build-fixes exit \\d{1,3}|exit 0 but no ts3fixes\\.package|no reference assemblies mapped|missing game DLLs|selftest-all printed no summary|selftest-all exit \\d{1,3})$');
export function failingOk(l: string, known?: Set<string>): boolean {
  const m = FAILING_LINE.exec(l);
  if (!m) return false;
  const p = m[1] ?? m[2];
  if (p !== undefined) {
    if (p.length > 160 || /(^|\/)\.\.?(\/|$)/.test(p)) return false;
    if (known) return known.has(p);
  }
  return !new RegExp(BLOB.source).test(l);
}
const VERDICTS = ['PASS', 'FAIL', 'SKIP'];
const RESULT_KEYS = ['schema', 'sha', 'steam', 'ea', 'selftest', 'failing', 'durationS'];
export type Build = { verdict: 'PASS' | 'FAIL' | 'SKIP'; sha256?: string; seconds?: number };
export type CiResult = { schema: string; sha: string; steam: Build; ea: Build; selftest: { pass: number; fail: number; timeout: number; skip: number; ran: boolean }; failing: string[]; durationS: number };
export type Parsed = { ok: true; r: CiResult; withheld: number } | { ok: false; why: string };
const plain = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v) && Object.getPrototypeOf(v) === Object.prototype;
const count = (n: unknown, max = 100000) => typeof n === 'number' && Number.isInteger(n) && n >= 0 && n <= max;
// known: the exported tree's file paths (treeCheck), when the poller has them
export function parseResult(raw: string | Uint8Array, expectSha: string, known?: Set<string>): Parsed {
  const bytes = typeof raw === 'string' ? Buffer.byteLength(raw) : raw.length;
  if (bytes > RESULT_MAX_BYTES) return { ok: false, why: `result.json is ${bytes} bytes (cap ${RESULT_MAX_BYTES})` };
  let o: any;
  try { o = JSON.parse(typeof raw === 'string' ? raw : Buffer.from(raw).toString('utf8')); } catch { return { ok: false, why: 'result.json is not JSON' }; }
  if (!plain(o)) return { ok: false, why: 'result.json is not an object' };
  const extra = Object.keys(o).filter(k => !RESULT_KEYS.includes(k));
  if (extra.length) return { ok: false, why: `unknown keys: ${extra.slice(0, 5).map(k => safeLine(k, 30)).join(', ')}` };
  if (o.schema !== RESULT_SCHEMA) return { ok: false, why: 'wrong schema' };
  if (o.sha !== expectSha) return { ok: false, why: 'result sha is not the sha the poller exported' };
  const build = (b: unknown): b is Build => {
    if (!plain(b) || Object.keys(b).some(k => !['verdict', 'sha256', 'seconds'].includes(k))) return false;
    if (typeof b.verdict !== 'string' || !VERDICTS.includes(b.verdict)) return false;
    if (b.sha256 !== undefined && !(typeof b.sha256 === 'string' && /^[0-9a-f]{64}$/.test(b.sha256))) return false;
    return b.seconds === undefined || count(b.seconds, 7200);
  };
  if (!build(o.steam) || !build(o.ea)) return { ok: false, why: 'bad steam/ea build entry' };
  const st = o.selftest;
  if (!plain(st) || Object.keys(st).some(k => !['pass', 'fail', 'timeout', 'skip', 'ran'].includes(k)) || typeof st.ran !== 'boolean'
    || !['pass', 'fail', 'timeout', 'skip'].every(k => count(st[k]))) return { ok: false, why: 'bad selftest entry' };
  if (!Array.isArray(o.failing) || o.failing.length > FAILING_MAX || o.failing.some((l: unknown) => typeof l !== 'string' || l.length > 400)) return { ok: false, why: `failing: at most ${FAILING_MAX} strings of at most 400 characters` };
  if (!count(o.durationS, 7200)) return { ok: false, why: 'bad durationS' };
  const kept: string[] = []; let withheld = 0;
  for (const l of o.failing as string[]) if (failingOk(l, known)) kept.push(safeLine(l)); else withheld++;
  return { ok: true, r: { ...o, failing: kept } as CiResult, withheld };
}

// the one comment per head sha (docs/1022 §4, rule 3): the self-reported line first (Q8: a branch's own run is never a gate; only a
// laptop rebuild of the package sha256 counts), the heading, sha, both builds, selftest counts, first failing lines; nothing else
export const SELF_REPORTED = `self-reported by the branch's own run, not a gate`;
export function buildComment(o: { sha: string; branch: string; parsed?: Parsed; problem?: string; host?: string }): string {
  const L = [`${SELF_REPORTED} (only a laptop rebuild of the package sha256 counts)`, '', `**From ${o.host ?? 'unnamed'} build**`, '', `sha \`${o.sha.slice(0, 12)}\` on \`${safeLine(o.branch, 100)}\``];
  if (o.problem) L.push(`- run: FAIL (${safeLine(o.problem, 160)})`);
  if (o.parsed && !o.parsed.ok) L.push(`- result: FAIL (result.json refused: ${safeLine(o.parsed.why, 160)})`);
  if (o.parsed?.ok) {
    const r = o.parsed.r, b = (x: Build) => `${x.verdict}${x.seconds !== undefined ? ` (${x.seconds} s)` : ''}${x.sha256 ? `, package sha256 \`${x.sha256.slice(0, 12)}\`` : ''}`;
    L.push(`- ts3fixes Steam 1.67: ${b(r.steam)}`, `- ts3fixes EA 1.69: ${b(r.ea)}`,
      `- selftest-all: ${r.selftest.ran ? `${r.selftest.pass} PASS, ${r.selftest.fail} FAIL, ${r.selftest.timeout} TIMEOUT, ${r.selftest.skip} SKIP` : 'did not finish'} (TIMING checks deferred)`,
      `- run: ${r.durationS} s in Windows Sandbox (no network)`);
    if (r.failing.length) L.push('', 'First failing lines (check names and file:line only):', '```', ...r.failing.slice(0, FAILING_MAX), '```');
    if (o.parsed.withheld) L.push(`(${o.parsed.withheld} failing line(s) withheld: not a check name or file:line of this tree)`);
  }
  return L.join('\n');
}

// ---------- busy guard (rule 1: game first) ----------
// owner: "domain\\user" from Win32_Process GetOwner, '' when unknown (filled only for SHELL_IMAGE processes with no command line)
export type Proc = { pid: number; ppid: number; name: string; cmd: string; start?: string; mppid?: number; owner?: string };
// TS3W.exe is in harnessBusy (track.ts classify, GAME_EXE); the EA edition runs as these two
export const OTHER_GAME_EXES = ['ts3w.exe', 'ts3.exe', 'sims3launcher.exe'];
// wsb CLI (docs/1022 §9b): WindowsSandboxServer.exe stays resident after `wsb stop`, so it is not a run; the VM's vmmemWindowsSandbox is.
// The launcher (desktop user) also checks `wsb list` before it starts one.
export const SANDBOX_PROC = /^(WindowsSandbox(Client|RemoteSession)?|vmmemWindowsSandbox|wsb)(\.exe)?$/i;
// busy = real game work only: TS3W.exe/EA game exes, node running queue/chain/apex-run/night-run.ts, the harness lock files (harnessBusy), our own Sandbox.
// Another user's processes have unreadable command lines for this low-rights user, so they are judged by image name and lock files only; other-user pwsh is NOT busy.
export const SHELL_IMAGE = /^(node|bash|sh|powershell|pwsh)(\.exe)?$/i;
const sameUser = (a?: string, b?: string) => !!a && !!b && a.toLowerCase() === b.toLowerCase();
export type BusyEnv = {
  queueDir: string; mainRoot: string; ciDir: string; procs: Proc[]; now: number;
  exists: (p: string) => boolean; read: (p: string) => string | null; list: (p: string) => string[];
  harnessBusy: (queueDir: string, procs: Proc[], now: number) => string[];   // tools/harness/idle-watchdog.ts busyReasons
  allowedUtcHours?: number[]; ignoreSandbox?: boolean;
  me?: string;   // "domain\\user" of the poller (whoami); no longer used by the busy rule
};
// reasons the machine is busy; empty = free. ignoreSandbox: the abort check during our own Sandbox run
export function busyNow(e: BusyEnv): string[] {
  const r = [...e.harnessBusy(e.queueDir, e.procs, e.now)];   // job-running (live pid), chain-run.lock, main.lock < 30 min, chains, queue.ts, TS3W.exe
  // a queue folder this user cannot see (no rights, wrong path) would make every marker below look absent: busy, not idle.
  // owners/ is there on every machine that ran a queue (hold.ts registerOwner, queue.ts at each start)
  if (!e.exists(join(e.queueDir, 'owners'))) r.push('queue folder unreadable or not the main checkout\'s (no owners/): treated as busy');
  if (e.exists(join(e.queueDir, 'hold'))) r.push(`hold (${safeLine(e.read(join(e.queueDir, 'hold')) ?? '?', 60)})`);
  if (e.exists(join(e.queueDir, 'night-chain.lock'))) r.push('night-chain.lock');
  const backlog = e.list(join(e.queueDir, 'backlog')).filter(f => /^\d+-[\w.-]+\.sh$/.test(f));
  if (backlog.length) r.push(`backlog: ${backlog.length} chain(s) waiting to start`);
  if (e.exists(join(e.mainRoot, 'probe-out', 'apex', 'restore-pending.json'))) r.push('apex-run restore pending');
  if (e.exists(join(e.mainRoot, 'probe-out', 'selftest', 'lock'))) r.push('selftest TIMING lock held');
  for (const p of e.procs) {
    const n = p.name.toLowerCase();
    if (OTHER_GAME_EXES.includes(n)) r.push(`game ${p.name} pid ${p.pid}`);
    if (/^node(\.exe)?$/.test(n) && /(apex-run|night-run|queue|chain)\.ts/.test(p.cmd)) r.push(`${/([\w-]+)\.ts/.exec(p.cmd)?.[1] ?? "harness"} pid ${p.pid}`);
    if (!e.ignoreSandbox && SANDBOX_PROC.test(p.name)) r.push(`a Windows Sandbox runs (${p.name})`);
  }
  if (e.allowedUtcHours?.length && !e.allowedUtcHours.includes(new Date(e.now).getUTCHours())) r.push('outside allowedUtcHours');
  return [...new Set(r)];
}

// owners of the shell-like processes whose command line is unreadable: one fixed PowerShell script over validated pids
export function ownerScript(pids: number[]): string {
  if (!pids.length || pids.some(p => !Number.isInteger(p) || p <= 0 || p > 0xffffffff)) throw new Error('bad pid list');
  return `foreach ($id in @(${pids.join(',')})) { $p = Get-CimInstance Win32_Process -Filter "ProcessId=$id"; if ($p) { $o = Invoke-CimMethod -InputObject $p -MethodName GetOwner; "$id|$($o.ReturnValue)|$($o.Domain)\\$($o.User)" } }`;
}
// "<pid>|<GetOwner ReturnValue>|<domain>\\<user>"; ReturnValue 0 = read, else unknown ('')
export const OWNER_LINE = /^(\d{1,10})\|(\d{1,10})\|(.{0,300})$/;
export function withOwners(procs: Proc[], ps: (script: string) => string): Proc[] {
  const want = procs.filter(p => SHELL_IMAGE.test(p.name) && !p.cmd.trim()).map(p => p.pid);
  if (!want.length) return procs;
  const own = new Map<number, string>();
  let text = ''; try { text = ps(ownerScript(want)); } catch { /* unknown owners: busy */ }
  for (const l of text.split(/\r?\n/)) { const m = OWNER_LINE.exec(l.trim()); if (m && m[2] === '0' && /^[^\\]+\\[^\\]+$/.test(m[3])) own.set(Number(m[1]), m[3]); }
  return procs.map(p => want.includes(p.pid) ? { ...p, owner: own.get(p.pid) ?? '' } : p);
}

// ---------- where the queue and CI folders are (fail closed) ----------
// Both come from the environment, never from `git rev-parse` (as another Windows user, git refuses the maintainer's checkout with
// "dubious ownership", and a silent fallback to the install folder made the busy guard look at an empty queue folder).
// The queue folder must be <main checkout>\probe-out\queue of the main checkout itself (.git is a folder there, a file in a
// worktree) and hold owners\ (queue.ts registers there at every start).
export type CiPaths = { queueDir: string; ciDir: string; mainRoot: string };
export function ciPaths(env: Record<string, string | undefined>, fs: { isDir: (p: string) => boolean }, platform = process.platform): CiPaths | { why: string } {
  const P = platform === 'win32' ? win32 : posix, q = env.TS3_QUEUE_DIR, c = env.TS3_CI_DIR;
  if (!q || !c) return { why: 'TS3_QUEUE_DIR and TS3_CI_DIR must both be set (absolute paths; docs/1022 §6)' };
  if (!absPathOk(q, platform) || !absPathOk(c, platform)) return { why: 'TS3_QUEUE_DIR / TS3_CI_DIR: absolute paths without special characters' };
  const queueDir = P.resolve(q), ciDir = P.resolve(c), low = (x: string) => platform === 'win32' ? x.toLowerCase() : x;
  if (!low(queueDir).endsWith(P.sep + low(P.join('probe-out', 'queue')))) return { why: 'TS3_QUEUE_DIR must end in probe-out\\queue' };
  const mainRoot = P.dirname(P.dirname(queueDir));
  if (!fs.isDir(P.join(mainRoot, '.git'))) return { why: `TS3_QUEUE_DIR is not the main checkout's (no .git folder in ${mainRoot})` };
  if (!fs.isDir(P.join(queueDir, 'owners'))) return { why: 'TS3_QUEUE_DIR has no owners\\ folder (queue.ts never ran there, or this user cannot read it)' };
  const under = (a: string, b: string) => low(a) === low(b) || low(a).startsWith(low(b) + P.sep);
  if (under(ciDir, queueDir) || under(queueDir, ciDir)) return { why: 'TS3_CI_DIR and TS3_QUEUE_DIR must not hold each other' };
  return { queueDir, ciDir, mainRoot };
}

// ---------- the git mirror of redemptor/* heads (probe-out/ci/mirror.git, depth 1; never the main checkout) ----------
export type Run = (cmd: string, args: string[], opt?: { env?: Record<string, string>; cwd?: string; timeoutMs?: number; scrub?: boolean }) => { code: number; out: string };
export type Head = { branch: string; sha: string; at: number };
// token only through git's config environment (never on a command line or in a URL)
export const gitAuthEnv = (token: string): Record<string, string> => {
  if (!TOKEN.test(token)) throw new Error('token has an unexpected form');
  return { GIT_CONFIG_COUNT: '1', GIT_CONFIG_KEY_0: 'http.https://github.com/.extraheader', GIT_CONFIG_VALUE_0: `AUTHORIZATION: basic ${Buffer.from(`x-access-token:${token}`).toString('base64')}`, GIT_TERMINAL_PROMPT: '0' };
};
// git: the config's absolute git.exe; fetch.fsckObjects checks every object the fetch brings in (a malformed tree or a path git itself
// calls dangerous, such as .git or a .gitmodules trick, is refused before anything reads it)
export function fetchHeads(run: Run, git: string, mirror: string, repo: string, token: string, have: (p: string) => boolean): Head[] {
  if (!REPO.test(repo)) throw new Error('bad repo');
  if (!have(join(mirror, 'HEAD'))) { const i = run(git, ['init', '--bare', '--quiet', mirror]); if (i.code) throw new Error(`git init: ${safeLine(i.out)}`); }
  const f = run(git, ['-c', 'fetch.fsckObjects=true', '-C', mirror, 'fetch', '--quiet', '--no-tags', '--prune', '--depth=1', `https://github.com/${repo}.git`, '+refs/heads/redemptor/*:refs/heads/redemptor/*', '+refs/heads/duet/*:refs/heads/duet/*'], { env: gitAuthEnv(token) });
  if (f.code) throw new Error(`git fetch: ${safeLine(f.out)}`);
  return parseHeads(run(git, ['-C', mirror, 'for-each-ref', '--format=%(refname:strip=2) %(objectname) %(committerdate:unix)', 'refs/heads/redemptor/', 'refs/heads/duet/']).out);
}
// lines "<branch> <sha> <unix time>"; anything else is dropped
export const HEAD_LINE = /^(\S+) ([0-9a-f]{40}) (\d{1,12})$/;
export function parseHeads(text: string): Head[] {
  const out: Head[] = [];
  for (const l of text.split(/\r?\n/)) { const m = HEAD_LINE.exec(l.trim()); if (m && branchOk(m[1])) out.push({ branch: m[1], sha: m[2], at: Number(m[3]) }); }
  return out.sort((a, b) => a.at - b.at || a.branch.localeCompare(b.branch));
}

// ---------- PR comment (its own token, outside the Sandbox) ----------
export type Post = (repo: string, pr: number, body: string, token: string) => Promise<{ ok: boolean; status: number }>;
export const postComment: Post = async (repo, pr, body, token) => {
  if (!REPO.test(repo) || !int(pr, 1, 1e7) || !TOKEN.test(token)) throw new Error('bad repo, PR or token');
  const res = await fetch(`https://api.github.com/repos/${repo}/issues/${pr}/comments`, {
    method: 'POST', headers: { authorization: `Bearer ${token}`, accept: 'application/vnd.github+json', 'x-github-api-version': '2022-11-28', 'user-agent': 'ts3-ci-poller' },
    body: JSON.stringify({ body: body.slice(0, 30000) }) });
  return { ok: res.ok, status: res.status };
};

// PR comments of the shared channel, oldest first (claims read these); paged, 100 each, at most 50 pages. ok=false on any API failure.
export type Cmt = { id: number; body: string; login: string };
export type List = (repo: string, pr: number, token: string) => Promise<{ ok: boolean; comments: Cmt[] }>;
export const listComments: List = async (repo, pr, token) => {
  if (!REPO.test(repo) || !int(pr, 1, 1e7) || !TOKEN.test(token)) throw new Error('bad repo, PR or token');
  const all: Cmt[] = [];
  for (let page = 1; page <= 50; page++) {
    const res = await fetch(`https://api.github.com/repos/${repo}/issues/${pr}/comments?per_page=100&page=${page}`, {
      headers: { authorization: `Bearer ${token}`, accept: 'application/vnd.github+json', 'x-github-api-version': '2022-11-28', 'user-agent': 'ts3-ci-poller' } });
    if (!res.ok) return { ok: false, comments: [] };
    const arr = await res.json() as any[];
    for (const c of arr) all.push({ id: Number(c.id), body: String(c.body ?? ''), login: String(c.user?.login ?? '') });
    if (arr.length < 100) return { ok: true, comments: all.sort((a, b) => a.id - b.id) };
  }
  return { ok: false, comments: [] };   // more than 5000 comments: refuse rather than decide on a partial list
};

// ---------- self-check ----------
export function selfCheck(): void {
  const sha = 'a'.repeat(40);
  // patterns: matching and non-matching cases
  assert.ok(SHA.test('de041d1da0000000000000000000000000000000') && !SHA.test('de041d1da') && !SHA.test('G'.repeat(40)));
  for (const b of ['redemptor/ci-build-1216', 'redemptor/stack-map-hooks-3', 'redemptor/a/b.c_d', 'duet/ci-smoke-1216']) assert.ok(branchOk(b), b);
  for (const b of ['master', 'redemptor/', 'redemptor/../x', 'redemptor/a..b', 'redemptor/x.lock', 'redemptor/-x', 'redemptor/a b', 'redemptor/$(x)', 'feature/redemptor/x', 'duet/', 'duet/../x', 'duets/x', 'feature/duet/x']) assert.ok(!branchOk(b), b);
  assert.ok(REPO.test('owner/sims3-modernization-dev') && !REPO.test('owner/x;rm') && !REPO.test('x'));
  for (const p of ['C:\\ci\\tools', 'D:\\SteamLibrary\\ref (1.67)\\', 'C:\\']) assert.ok(absPathOk(p, 'win32'), p);
  for (const p of ['C:\\a&b', 'C:\\a"b', 'relative\\x', 'C:\\x\\..\\y', 'C:\\%TEMP%', 'C:\\a;b', '\\\\server\\share']) assert.ok(!absPathOk(p, 'win32'), p);
  assert.ok(absPathOk('/tmp/ci', 'linux') && !absPathOk('/tmp/$x', 'linux') && !absPathOk('/tmp/../etc', 'linux'));
  assert.ok(TOKEN.test('github_pat_' + 'A1_'.repeat(10)) && TOKEN.test('ghp_' + 'x'.repeat(36)) && !TOKEN.test('ghp_short') && !TOKEN.test('github_pat_' + 'a'.repeat(30) + '\nX: y'));
  // config
  const cfg = { repo: 'o/r', pr: 3, git: 'C:\\ci\\tools\\git\\cmd\\git.exe', steamRefDir: 'C:\\ci\\steam', eaRefDir: 'C:\\ci\\ea', toolsDir: 'C:\\ci\\tools', tokenFile: 'C:\\ci-secret\\token' };
  const c = parseConfig(JSON.stringify(cfg), 'win32');
  assert.equal(c.runsPerHour, 2); assert.equal(c.timeoutMin, 30);
  assert.throws(() => parseConfig(JSON.stringify({ ...cfg, timeoutMin: 45 }), 'win32'), /timeoutMin/);
  assert.throws(() => parseConfig(JSON.stringify({ ...cfg, steamRefDir: 'C:\\x & y' }), 'win32'), /steamRefDir/);
  assert.throws(() => parseConfig(JSON.stringify({ ...cfg, extra: 1 }), 'win32'), /unknown key/);
  // multi-host keys
  const mh = parseConfig(JSON.stringify({ ...cfg, host: 'lenovo', prefixes: ['duet/**'] }), 'win32');
  assert.deepEqual([hostOf(mh), prefixOk(mh, 'duet/x'), prefixOk(mh, 'redemptor/x'), mh.requestTimeoutHours, configWarnings(mh)], ['lenovo', true, false, 24, []]);
  assert.deepEqual([hostOf(c), prefixOk(c, 'redemptor/x'), prefixOk(c, 'duet/x'), configWarnings(c).length], ['unnamed', true, true, 2], 'old config: all prefixes, two warnings');
  for (const bad of [{ host: 'Lenovo' }, { host: 'a b' }, { prefixes: [] }, { prefixes: ['duet/*'] }, { prefixes: ['../**'] }, { requestTimeoutHours: 0 }, { claimAuthors: ['a b'] }]) assert.throws(() => parseConfig(JSON.stringify({ ...cfg, ...bad }), 'win32'), /host|prefixes|requestTimeoutHours|claimAuthors/, JSON.stringify(bad));
  assert.ok(prefixOk({ prefixes: ['redemptor/**', 'duet/**'] }, 'duet/a/b') && !prefixOk({ prefixes: ['duet/**'] }, 'duetx/a'));
  assert.throws(() => parseConfig(JSON.stringify({ ...cfg, git: 'git' }), 'win32'), /git: absolute path/);
  assert.throws(() => parseConfig(JSON.stringify({ ...cfg, git: undefined }), 'win32'), /git: absolute path/);
  assert.throws(() => parseConfig(JSON.stringify({ ...cfg, rea: { headless: 'C:\\g\\analyzeHeadless.bat', editions: { steam167: { project: 'C:\\p', name: 'TS3', program: 'TS3W.exe & x' } } } }), 'win32'), /plain file names/);
  // safeLine
  assert.equal(safeLine('a`b`c @user'), "a'b'c (at)user");
  assert.equal(safeLine('C:\\Users\\someone\\x.ts(1,2): error CS1002'), 'C:\\Users\\<user>\\x.ts(1,2): error CS1002');
  assert.equal(safeLine('dump ' + 'QUJD'.repeat(12)), 'dump <blob>');
  assert.equal(safeLine('ab '.repeat(100)).length, 200);
  assert.equal(safeLine('a\u0000b\nc\u00e9'), 'a b c?');
  assert.equal(safeLine('  NOT PASS FAIL tools/ci/mod-poller.ts'), 'NOT PASS FAIL tools/ci/mod-poller.ts');
  // result parser: good, then each refusal
  const good = { schema: RESULT_SCHEMA, sha, steam: { verdict: 'PASS', sha256: 'b'.repeat(64), seconds: 70 }, ea: { verdict: 'SKIP' }, selftest: { pass: 900, fail: 1, timeout: 0, skip: 12, ran: true },
    failing: ['selftest: FAIL tools/x.ts', 'steam: mods/ts3fixes/src/Sample.cs:12 CS1002', 'with `fence` @x'], durationS: 610 };
  const p = parseResult(JSON.stringify(good), sha);
  assert.ok(p.ok && p.r.selftest.pass === 900 && p.withheld === 1, JSON.stringify(p));
  assert.deepEqual(p.ok && p.r.failing, ['selftest: FAIL tools/x.ts', 'steam: mods/ts3fixes/src/Sample.cs:12 CS1002'], 'free text withheld');
  // failing lines: check names, file:line and the fixed phrases only (real sandbox-run.ts output), nothing else
  for (const l of ['selftest: FAIL tools/x.ts', 'selftest: TIMEOUT tools/harness/queue.ts', 'selftest: COMPILE FAIL tools/y.ts', 'selftest: UNLISTED tools/new.ts', 'selftest: FAIL .claude/hooks/orchestrator-guard.ts',
    'steam: mods/ts3fixes/src/Sample.cs:12 CS1002', 'ea: tools/setup/build-fixes.ts:40', 'ea: CS0246', 'steam: build-fixes exit 2', 'ea: exit 0 but no ts3fixes.package', 'ea: no reference assemblies mapped',
    'steam: missing game DLLs', 'selftest: selftest-all printed no summary', 'selftest: selftest-all exit 1']) assert.ok(failingOk(l), l);
  for (const l of ['selftest: FAIL tools/x.ts (12 s)', 'selftest: NOT PASS FAIL tools/x.ts', 'steam: Fixes.cs(12,5): error CS1002: ; expected', 'steam: C:\\work\\src\\x.cs:1', 'steam: /etc/passwd:1',
    'selftest: FAIL ../x.ts', 'selftest: FAIL tools/../../x.ts', 'ea: x.cs:1234567', 'steam: missing game DLLs in C:\\ci\\ref-ea: UI', 'build-fixes exit 2', 'selftest: FAIL tools/' + 'a'.repeat(170) + '.ts',
    'selftest: FAIL tools/' + 'QUJD'.repeat(12) + '.ts', 'steam: 4d5a90000300000004000000ffff0000', 'selftest: FAIL tools/x.ts\nsecret']) assert.ok(!failingOk(l), l);
  // the contract with sandbox-run.ts: every line it writes passes here
  const sbLines = [...parseSelftest('self-checks: 1 PASS, 2 FAIL, 1 TIMEOUT, 0 SKIP\n  NOT PASS FAIL tools/a.ts\n  NOT PASS TIMEOUT tools/b.ts (120 s)\n  NOT PASS COMPILE FAIL tools/c.ts: SyntaxError: x\n  UNLISTED tools/d.ts\n', 1).lines,
    ...parseSelftest('crash\n', 1).lines].map(l => `selftest: ${l}`)
    .concat(buildLines('C:\\work\\src\\mods\\x\\F.cs(12,5): error CS1002: ; expected\nC:\\ci\\ref\\UI.dll(1,1): error CS0009: x\nmissing game DLLs in C:\\ci\\ref-ea: UI\n', 'C:\\work\\src').map(l => `steam: ${l}`));
  assert.equal(sbLines.length, 8); for (const l of sbLines) assert.ok(failingOk(l), l);
  const known = new Set(['tools/x.ts', 'mods/ts3fixes/src/Sample.cs', 'tools/' + 'QUJD'.repeat(12) + '.ts']);
  assert.ok(failingOk('selftest: FAIL tools/x.ts', known) && !failingOk('selftest: FAIL tools/y.ts', known) && failingOk('steam: build-fixes exit 2', known), 'paths must be files of the exported tree');
  assert.ok(failingOk('selftest: FAIL tools/' + 'QUJD'.repeat(12) + '.ts', known), 'a long real path of the tree is fine');
  const pk = parseResult(JSON.stringify(good), sha, new Set(['tools/x.ts']));
  assert.ok(pk.ok && pk.withheld === 2 && pk.r.failing.length === 1);
  // the cap: FAILING_MAX lines of the longest whitelisted shape stay within FAILING_BYTES
  const p160 = `${'ab.'.repeat(21)}/${'cd.'.repeat(21)}/${'e.'.repeat(16)}`;   // dots: no 40-character run (that is a blob)
  const longest = ['selftest: COMPILE FAIL ', 'selftest: '].map(h => h + p160 + (h === 'selftest: ' ? ':999999 CS9999' : ''));
  for (const l of longest) assert.ok(failingOk(l) && !failingOk(l.replace('/e', '/ee')), String(l.length));
  assert.ok(FAILING_MAX * (Math.max(...longest.map(l => l.length)) + 1) <= FAILING_BYTES, 'failing lines fit in 8 KB');
  const refuse = (o: unknown, why: RegExp, raw?: string) => { const q = parseResult(raw ?? JSON.stringify(o), sha); assert.ok(!q.ok && why.test(q.why), `${why}: ${JSON.stringify(q)}`); };
  refuse(null, /cap/, JSON.stringify({ ...good, failing: [] }) + ' '.repeat(RESULT_MAX_BYTES));
  refuse(null, /not JSON/, '{"schema":');
  refuse([1], /not an object/);
  refuse({ ...good, run: 'cmd /c x' }, /unknown keys: run/);
  refuse({ ...good, schema: 'x' }, /schema/);
  refuse({ ...good, sha: 'b'.repeat(40) }, /sha/);
  refuse({ ...good, steam: { verdict: 'OK' } }, /build entry/);
  refuse({ ...good, ea: { verdict: 'PASS', sha256: 'zz' } }, /build entry/);
  refuse({ ...good, ea: { verdict: 'PASS', cmd: 'x' } }, /build entry/);
  refuse({ ...good, selftest: { ...good.selftest, pass: 100001 } }, /selftest/);
  refuse({ ...good, selftest: { ...good.selftest, fail: -1 } }, /selftest/);
  refuse({ ...good, selftest: { ...good.selftest, ran: 'yes' } }, /selftest/);
  refuse({ ...good, failing: Array(21).fill('x') }, /failing/);
  refuse({ ...good, failing: ['x'.repeat(401)] }, /failing/);
  refuse({ ...good, failing: [1] }, /failing/);
  refuse({ ...good, durationS: 7201 }, /durationS/);
  assert.ok(parseResult(JSON.stringify({ ...good, failing: Array(20).fill('x') }), sha).ok, '20 lines are fine');
  // comment
  const body = buildComment({ sha, branch: 'redemptor/x', parsed: p });
  assert.ok(body.startsWith("self-reported by the branch's own run, not a gate") && body.split('\n')[2] === '**From unnamed build**', body);
  assert.ok(body.includes('ts3fixes Steam 1.67: PASS (70 s), package sha256 `bbbbbbbbbbbb`') && body.includes('900 PASS, 1 FAIL, 0 TIMEOUT, 12 SKIP') && body.includes('steam: mods/ts3fixes/src/Sample.cs:12 CS1002'));
  assert.ok(body.includes('(1 failing line(s) withheld') && !body.includes('fence'));
  assert.equal((body.match(/```/g) ?? []).length, 2, 'one fence, closed');
  assert.ok(buildComment({ sha, branch: 'redemptor/x', problem: 'x' }).startsWith(SELF_REPORTED), 'every result comment');
  assert.ok(buildComment({ sha, branch: 'redemptor/x', problem: 'timeout after 30 min' }).includes('run: FAIL (timeout after 30 min)'));
  assert.ok(buildComment({ sha, branch: 'redemptor/x', parsed: parseResult('[]', sha) }).includes('result.json refused'));
  // busy guard
  // paths through join, so the same check passes on Windows (the build laptop runs selftest-all too)
  const M = join(sep, 'm'), Q = join(M, 'probe-out', 'queue'), files = new Set<string>(), OWN = join(Q, 'owners');
  const env = (over: Partial<BusyEnv> = {}): BusyEnv => ({ queueDir: Q, mainRoot: M, ciDir: join(M, 'probe-out', 'ci'), procs: [], now: Date.UTC(2026, 11, 16, 3), exists: f => f === OWN || files.has(f), read: () => 'build @ 2026-12-16T03:00:00Z owner=/m', list: d => [...files].filter(f => f.startsWith(d + sep)).map(f => f.slice(d.length + 1)), harnessBusy: () => [], ...over });
  assert.deepEqual(busyNow(env()), []);
  assert.deepEqual(busyNow(env({ harnessBusy: () => ['job sb-1'] })), ['job sb-1']);
  files.add(join(Q, 'hold')); assert.match(busyNow(env())[0], /^hold \(build \(at\) 2026/); files.clear();
  files.add(join(Q, 'night-chain.lock')); assert.deepEqual(busyNow(env()), ['night-chain.lock']); files.clear();
  files.add(join(Q, 'backlog', '10-chain-x.sh')); files.add(join(Q, 'backlog', '10-chain-x.json')); assert.deepEqual(busyNow(env()), ['backlog: 1 chain(s) waiting to start']); files.clear();
  files.add(join(Q, 'backlog', 'notes.txt')); assert.deepEqual(busyNow(env()), [], 'only <NN>-<name>.sh counts'); files.clear();
  files.add(join(M, 'probe-out', 'apex', 'restore-pending.json')); assert.deepEqual(busyNow(env()), ['apex-run restore pending']); files.clear();
  files.add(join(M, 'probe-out', 'selftest', 'lock')); assert.deepEqual(busyNow(env()), ['selftest TIMING lock held']); files.clear();
  const pr = (name: string, cmd = '') => ({ pid: 7, ppid: 1, name, cmd });
  assert.deepEqual(busyNow(env({ procs: [pr('TS3.exe')] })), ['game TS3.exe pid 7']);
  assert.deepEqual(busyNow(env({ procs: [pr('Sims3Launcher.exe')] })), ['game Sims3Launcher.exe pid 7']);
  assert.deepEqual(busyNow(env({ procs: [pr('node.exe', 'node tools/harness/apex-run.ts --job x')] })), ['apex-run pid 7']);
  assert.deepEqual(busyNow(env({ procs: [pr('node.exe', 'node tools/harness/status.ts')] })), []);
  assert.deepEqual(busyNow(env({ procs: [pr('WindowsSandboxRemoteSession.exe')] })), ['a Windows Sandbox runs (WindowsSandboxRemoteSession.exe)']);
  assert.deepEqual(busyNow(env({ procs: [pr('WindowsSandboxRemoteSession.exe')], ignoreSandbox: true })), []);
  assert.ok(SANDBOX_PROC.test('WindowsSandbox.exe') && !SANDBOX_PROC.test('WindowsSandboxServer.exe') && SANDBOX_PROC.test('vmmemWindowsSandbox') && !SANDBOX_PROC.test('vmmem') && !SANDBOX_PROC.test('MyWindowsSandboxTool.exe'));
  assert.deepEqual(busyNow(env({ allowedUtcHours: [1, 2] })), ['outside allowedUtcHours']);
  assert.deepEqual(busyNow(env({ allowedUtcHours: [3] })), []);
  // fail closed: a queue folder this user cannot see is busy. Other-user shells are NOT busy (names + lock files only); real game work is
  assert.deepEqual(busyNow(env({ exists: f => files.has(f) })), ["queue folder unreadable or not the main checkout's (no owners/): treated as busy"]);
  const me = 'PC\\ci-runner', hid = (name: string, owner?: string): Proc => ({ pid: 8, ppid: 1, name, cmd: '', owner });
  for (const n of ['node.exe', 'bash.exe', 'powershell.exe', 'pwsh.exe', 'sh.exe']) assert.deepEqual(busyNow(env({ me, procs: [hid(n, 'PC\\maint')] })), [], n + ' of another user: not busy');
  assert.deepEqual(busyNow(env({ procs: [pr('TS3W.exe')] })), ['game TS3W.exe pid 7']);
  for (const s of ['queue', 'chain', 'apex-run', 'night-run']) assert.deepEqual(busyNow(env({ procs: [pr('node.exe', 'node tools/harness/' + s + '.ts x')] })), [s + ' pid 7'], s);
  assert.deepEqual(busyNow(env({ harnessBusy: () => ['main.lock < 30 min'] })), ['main.lock < 30 min']);   // harness lock files (job-running, main.lock, chain-run.lock) come through harnessBusy
  assert.deepEqual(busyNow(env({ me, procs: [hid('node.exe', 'pc\\CI-RUNNER')] })), [], 'own process: not busy');
  assert.deepEqual(busyNow(env({ me, procs: [hid('svchost.exe', 'NT AUTHORITY\\SYSTEM'), { ...hid('node.exe', 'PC\\maint'), cmd: 'node tools/harness/status.ts' }] })), [], 'readable or not shell-like: by command line only');
  // owners of hidden-command-line processes: one fixed script over validated pids
  const seen: string[] = [];
  const wo = withOwners([hid('node.exe'), { ...hid('bash.exe'), pid: 9 }, { ...hid('node.exe'), pid: 10, cmd: 'node x.ts' }, { ...hid('TS3W.exe'), pid: 11 }],
    s => { seen.push(s); return '8|0|PC\\maint\r\n9|2|\\\r\ngarbage\r\n'; });
  assert.deepEqual(wo.map(p => [p.pid, p.owner]), [[8, 'PC\\maint'], [9, ''], [10, undefined], [11, undefined]]);
  assert.ok(seen.length === 1 && seen[0].startsWith('foreach ($id in @(8,9))') && seen[0].includes('GetOwner'));
  assert.equal(withOwners([{ ...hid('node.exe'), cmd: 'node a.ts' }], () => { throw new Error('no call expected'); }).length, 1);
  assert.deepEqual(withOwners([hid('node.exe')], () => { throw new Error('powershell failed'); })[0].owner, '', 'probe failure: unknown owner');
  assert.throws(() => ownerScript([1, 2.5]), /bad pid/); assert.throws(() => ownerScript([]), /bad pid/);
  assert.ok(OWNER_LINE.test('123|0|PC\\maint') && !OWNER_LINE.test('x|0|a\\b') && !OWNER_LINE.test('123|0'));
  // the queue and CI folders: from the environment only, and only the main checkout's queue folder
  const dirs = new Set(['C:\\ts3\\.git', 'C:\\ts3\\probe-out\\queue\\owners']), isDir = (d: string) => dirs.has(d);
  const W = { TS3_QUEUE_DIR: 'C:\\ts3\\probe-out\\queue', TS3_CI_DIR: 'C:\\ts3\\probe-out\\ci' };
  assert.deepEqual(ciPaths(W, { isDir }, 'win32'), { queueDir: 'C:\\ts3\\probe-out\\queue', ciDir: 'C:\\ts3\\probe-out\\ci', mainRoot: 'C:\\ts3' });
  const whyNot = (e: Record<string, string | undefined>, d = isDir) => { const r = ciPaths(e, { isDir: d }, 'win32'); return 'why' in r ? r.why : ''; };
  assert.match(whyNot({ TS3_CI_DIR: W.TS3_CI_DIR }), /must both be set/);
  assert.match(whyNot({ TS3_QUEUE_DIR: W.TS3_QUEUE_DIR }), /must both be set/);
  assert.match(whyNot({ ...W, TS3_QUEUE_DIR: 'C:\\ts3\\probe-out\\queue & x' }), /special characters/);
  assert.match(whyNot({ ...W, TS3_QUEUE_DIR: 'C:\\ts3\\probe-out' }), /end in probe-out/);
  assert.match(whyNot(W, d => d !== 'C:\\ts3\\.git' && isDir(d)), /not the main checkout's/, 'a worktree: .git is a file');
  assert.match(whyNot(W, d => d === 'C:\\ts3\\.git'), /no owners/);
  assert.match(whyNot({ ...W, TS3_CI_DIR: 'C:\\ts3\\probe-out\\queue\\ci' }), /must not hold each other/);
  assert.ok(!('why' in ciPaths({ TS3_QUEUE_DIR: 'C:\\TS3\\Probe-Out\\Queue', TS3_CI_DIR: 'D:\\ci' }, { isDir: d => dirs.has(d.toLowerCase().replace('c:\\ts3', 'C:\\ts3')) }, 'win32')), 'case-insensitive on Windows');
  // heads
  const heads = parseHeads(`redemptor/b ${'b'.repeat(40)} 200\nredemptor/a ${'a'.repeat(40)} 100\nmaster ${'c'.repeat(40)} 50\nredemptor/x;y ${'d'.repeat(40)} 1\ngarbage\n`);
  assert.deepEqual(heads.map(h => h.branch), ['redemptor/a', 'redemptor/b']);
  assert.ok(HEAD_LINE.test(`redemptor/a ${sha} 1765850000`) && !HEAD_LINE.test(`redemptor/a ${sha.slice(1)} 1`));
  const calls: string[][] = [];
  const fake: Run = (cmd, args, o) => { calls.push([cmd, ...args, o?.env ? 'ENV' : '']); return { code: 0, out: args.includes('for-each-ref') ? `redemptor/a ${sha} 5\n` : '' }; };
  const G = join(sep, 'ci', 'git', 'cmd', 'git.exe');
  assert.deepEqual(fetchHeads(fake, G, join(M, 'probe-out', 'ci', 'mirror.git'), 'o/r', 'ghp_' + 'x'.repeat(36), () => false).map(h => h.sha), [sha]);
  assert.equal(calls[0][1], 'init'); assert.ok(calls[1].includes('--depth=1') && calls[1].at(-1) === 'ENV' && !calls[1].some(a => a.includes('ghp_')), 'token only in env');
  assert.ok(calls.every(c => c[0] === G), 'git by the configured absolute path');
  assert.deepEqual(calls[1].slice(1, 5), ['-c', 'fetch.fsckObjects=true', '-C', join(M, 'probe-out', 'ci', 'mirror.git')], 'fetch checks objects');
  assert.match(gitAuthEnv('ghp_' + 'x'.repeat(36)).GIT_CONFIG_VALUE_0, /^AUTHORIZATION: basic [A-Za-z0-9+/=]+$/);
  assert.throws(() => gitAuthEnv('ghp_x\r\nHost: evil'), /unexpected form/);
  assert.equal(ciToken({ TS3_CI_TOKEN: ` ghp_${'x'.repeat(36)}\r\n` }), 'ghp_' + 'x'.repeat(36));
  for (const t of [undefined, '', 'ghp_x\nHost: evil', 'plain']) assert.throws(() => ciToken({ TS3_CI_TOKEN: t }), /TS3_CI_TOKEN/);
  assert.ok(calls[1].includes('+refs/heads/duet/*:refs/heads/duet/*') && calls[2].includes('refs/heads/duet/'), 'duet/* fetched and listed');
  console.log('ci-common self-check ok');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values } = parseArgs({ options: { 'self-check': { type: 'boolean' } } });
  if (values['self-check']) selfCheck();
  else console.log('library module: node tools/ci/ci-common.ts --self-check');
}

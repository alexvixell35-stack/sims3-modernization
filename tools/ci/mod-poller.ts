// R7 Part B (docs/1022 §4): builds ts3fixes (Steam 1.67 and EA 1.69) and runs selftest-all for every new redemptor/* head sha,
// inside Windows Sandbox on the build laptop, and posts one "From <host> build" comment per head sha on the dev repo PR.
// Run by a scheduled task every few minutes under a low-rights Windows user. The commands are fixed here; the branch only
// supplies the source tree, which is exported (git archive) and runs nowhere but inside the Sandbox.
//   node tools/ci/mod-poller.ts tick                one pass: off switch, lock, busy guard, rate limit, fetch, at most one Sandbox run
//   node tools/ci/mod-poller.ts --dry-run [--config <file>] [--local <git dir>]   the same decisions, prints the plan (.wsb, run.cmd,
//                                                   a sample comment); starts nothing, posts nothing, deletes nothing (Linux too)
//   node tools/ci/mod-poller.ts status              state, last runs, why it would not run now
//   node tools/ci/mod-poller.ts --self-check        fakes only
// Paths: TS3_QUEUE_DIR (the main checkout's probe-out\queue) and TS3_CI_DIR must both be set; nothing is derived from git
// (ci-common ciPaths: fail closed). Files (all under TS3_CI_DIR, the only place it writes or deletes):
//   config.json (see docs/1022 §6), state.json, poller.log, off (off switch: any content), tick.lock, mirror.git (depth-1 fetch of
//   redemptor/* and duet/*), runs/<sha12>/{src,out,stage} (deleted after each run), launch/{job.json,status.json,stop}.
// Sandbox start (docs/1022 §9b): this user (batch logon) cannot host the Store Sandbox, so it writes launch/job.json ({sha} only)
// and starts the fixed task ts3-ci-launcher (the desktop user, interactive): tools/ci/sandbox-launcher.ts validates the job and
// runs wsb start / exec -r System / stop. Desktop user not signed in: the job waits (no comment, no try counted).
// Busy guard (game first, rule 1): tools/harness/idle-watchdog.ts busyReasons (job-running, chain-run.lock, main.lock, chains,
// queue.ts, TS3W.exe) plus hold, night-chain.lock, backlog items, the apex-run marker and process, TS3.exe / Sims3Launcher.exe,
// the selftest TIMING lock and any running Windows Sandbox (tools/ci/ci-common.ts busyNow). Checked before the run and every
// 15 s during it: game work that starts mid-run stops the Sandbox at once (no comment; the sha is retried later).
// mutant: ["symlink in tree accepted", "if (mode === '120000' || mode === '160000')", "if (false)"]
// mutant: ["tree size cap off", "if (bytes > TREE_MAX_BYTES)", "if (false)"]
// mutant: ["rate limit off", "recent.length >= e.cfg.runsPerHour", "false"]
// mutant: ["done sha rebuilt", "!st.done[h.sha]", "true"]
// mutant: ["off switch ignored", "if (e.fs.exists(join(e.ciDir, 'off')))", "if (false)"]
// mutant: ["busy guard ignored", "if (busy.length) return say(`busy:", "if (false) return say(`busy:"]
// mutant: ["timeout never fires", "if (e.now() - t0 > o.timeoutMs)", "if (false)"]
// mutant: ["mid-run game start ignored", "if (b.length) { e.launcher.stop();", "if (false) { e.launcher.stop();"]
// mutant: ["out size cap off", "if (outBytes(ents) > o.maxOutBytes)", "if (false)"]
// mutant: ["networking left on", "<Networking>Disable</Networking>", "<Networking>Default</Networking>"]
// mutant: ["source map writable", "{ host: o.src, guest: 'C:\\\\ci\\\\src', ro: true }", "{ host: o.src, guest: 'C:\\\\ci\\\\src', ro: false }"]
// mutant: ["cleanup outside runs", "if (!inside(e.ciDir, 'runs', dir))", "if (false)"]
// mutant: ["token file inside a map", "if (under(m.host, tokenFile))", "if (false)"]
// mutant: ["colon in a tree path accepted", "/[\\u0000-\\u001f:\\\\<>\"|?*]/.test(c)", "/[\\u0000-\\u001f\\\\<>\"|?*]/.test(c)"]
// mutant: ["trailing dot accepted", "if (/[. ]$/.test(c))", "if (/[ ]$/.test(c))"]
// mutant: ["reserved device name accepted", "if (WIN_RESERVED.test(c))", "if (false)"]
// mutant: ["case collision accepted", "if (o !== undefined && o !== q)", "if (false)"]
// mutant: ["tar from PATH", "e.run(TAR_EXE, ['-xf'", "e.run('tar', ['-xf'"]
// mutant: ["export git from PATH", "e.run(e.cfg.git, ['-C', mirror, 'archive'", "e.run('git', ['-C', mirror, 'archive'"]
// mutant: ["link in out ignored", "if (e.kind === 'link') return", "if (false) return"]
// mutant: ["hard link in out ignored", "if (e.kind === 'file' && e.nlink > 1) return", "if (false) return"]
// mutant: ["out not checked before reading", "const op = outProblem(e.fs.walk(out));", "const op = null as string | null;"]
// mutant: ["result read through a link", "const rp = e.fs.readPlain(join(out, 'result.json'), RESULT_MAX_BYTES);", "const rp = { text: e.fs.read(join(out, 'result.json')) ?? undefined, why: undefined as string | undefined };"]
// mutant: ["link mid-run ignored", "if (op) { e.launcher.stop(); return `link:", "if (false) { e.launcher.stop(); return `link:"]
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { appendFileSync, closeSync, copyFileSync, existsSync, fstatSync, lstatSync, mkdirSync, openSync, readdirSync, readFileSync, readSync, rmdirSync, rmSync, statSync, unlinkSync, writeFileSync } from 'node:fs';
import { join, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { claim, release, trustedOf } from './claims.ts';
import { estMinOf, expirePending, scrubEnv, stageRequest, type StageEnv } from './test-request.ts';
import { absPathOk, branchOk, buildComment, busyNow, ciPaths, type CiPaths, type Config, configWarnings, fetchHeads, hostOf, listComments, prefixOk, type Head, parseConfig, parseHeads, parseResult, type Parsed, ciToken, type Post, postComment, type Proc, RESULT_MAX_BYTES, type Run, SANDBOX_PROC, SHA, withOwners } from './ci-common.ts';

export const TREE_MAX_BYTES = 1 << 30;   // an export over 1 GB is refused (the tree is ~250 MB today)
const MIN = 60000;
// Windows' own bsdtar by absolute path: a GNU tar from Git's usr\bin earlier on PATH reads C:\...\src.tar as host "C:" (rsh)
export const TAR_EXE = 'C:\\Windows\\System32\\tar.exe';
const SYS = 'C:\\Windows\\System32';

// ---------- the export: git ls-tree -r -l -z --full-tree <sha> ----------
// record (NUL-terminated, path unquoted): "<mode> <type> <object> <size|->\t<path>"; symlinks (120000) and submodules (160000) are
// refused: a symlink in the export could point anywhere on the host once extracted, and the build never needs one
export const LS_LINE = /^(\d{6}) (blob|tree|commit) ([0-9a-f]{40}) +(-|\d+)\t([\s\S]+)$/;
// a path part Windows (Win32 on NTFS) cannot hold as written, or reads as something else: ':' (alternate data stream, drive), '\'
// (a second separator), the characters Win32 refuses, control characters, a trailing dot or space (Win32 drops them), device names
export const WIN_RESERVED = /^(?:con|prn|aux|nul|com[0-9\u00b9\u00b2\u00b3]|lpt[0-9\u00b9\u00b2\u00b3]|conin\$|conout\$)(?:\..*)?$/i;
export function winPathProblem(p: string): string | null {
  for (const c of p.split('/')) {
    if (!c) return 'an empty path part';
    if (/[\u0000-\u001f:\\<>"|?*]/.test(c)) return 'a character Windows does not allow (: \\ < > " | ? * or a control character)';
    if (/[. ]$/.test(c)) return 'a path part ending in a dot or space';
    if (WIN_RESERVED.test(c)) return 'a reserved Windows device name';
  }
  return null;
}
const short = (p: string) => JSON.stringify(p.length > 80 ? `${p.slice(0, 77)}...` : p);
export function treeCheck(lsTree: string): { ok: boolean; why?: string; bytes: number; paths: Set<string> } {
  let bytes = 0;
  const paths = new Set<string>(), seen = new Map<string, string>();
  // NTFS compares names case-insensitively (upper-case table): two tree paths, or a file and a folder, that differ only in case
  // would land on one host file
  const claim = (q: string) => { const k = q.toUpperCase(), o = seen.get(k); if (o !== undefined && o !== q) return `case collision ${short(o)} / ${short(q)}`; seen.set(k, q); return null; };
  for (const l of lsTree.split('\0')) {
    if (!l) continue;
    const m = LS_LINE.exec(l);
    if (!m) return { ok: false, why: 'unreadable tree listing', bytes, paths };
    const mode = m[1], path = m[5];
    if (mode === '120000' || mode === '160000') return { ok: false, why: `${mode === '120000' ? 'symlink' : 'submodule'} in the tree`, bytes, paths };
    const wp = winPathProblem(path);
    if (wp) return { ok: false, why: `non-portable path ${short(path)}: ${wp}`, bytes, paths };
    const parts = path.split('/');
    for (let i = 1; i <= parts.length; i++) { const c = claim(parts.slice(0, i).join('/')); if (c) return { ok: false, why: c, bytes, paths }; }
    paths.add(path);
    bytes += m[4] === '-' ? 0 : Number(m[4]);
    if (bytes > TREE_MAX_BYTES) return { ok: false, why: `tree over ${TREE_MAX_BYTES >> 20} MB`, bytes, paths };
  }
  return { ok: true, bytes, paths };
}

// ---------- the writable out map: read or delete nothing through a link ----------
// The Sandbox user is an admin and can leave a symlink, junction or other reparse point in out (result.json -> a host file). Every
// entry is lstat'ed (readdir file types: libuv marks every reparse point a link) before anything is read or deleted.
export type Entry = { rel: string; kind: 'file' | 'dir' | 'link' | 'other'; nlink: number; size: number };
export function outProblem(entries: Entry[]): string | null {
  for (const e of entries) {
    if (e.kind === 'link') return `link in out: ${short(e.rel)}`;
    if (e.kind === 'other') return `special entry in out: ${short(e.rel)}`;
    if (e.kind === 'file' && e.nlink > 1) return `hard link in out: ${short(e.rel)}`;
  }
  return null;
}
export const outBytes = (entries: Entry[]) => entries.reduce((n, e) => n + (e.kind === 'file' ? e.size : 0), 0);

// ---------- Windows Sandbox config ----------
export type Map = { host: string; guest: string; ro: boolean };
const xml = (s: string) => s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
export function sandboxMaps(o: { src: string; out: string; stage: string; tools: string; steamRef: string; eaRef?: string }): Map[] {
  return [
    { host: o.src, guest: 'C:\\ci\\src', ro: true },
    { host: o.stage, guest: 'C:\\ci\\stage', ro: true },
    { host: o.tools, guest: 'C:\\ci\\tools', ro: true },
    { host: o.steamRef, guest: 'C:\\ci\\ref-steam', ro: true },
    ...(o.eaRef ? [{ host: o.eaRef, guest: 'C:\\ci\\ref-ea', ro: true }] : []),
    { host: o.out, guest: 'C:\\ci\\out', ro: false },
  ];
}
const norm = (p: string) => resolve(p).replace(/[\\/]+$/, '').toLowerCase();
const under = (dir: string, p: string) => { const d = norm(dir), q = norm(p); return q === d || q.startsWith(d + '\\') || q.startsWith(d + '/'); };
// one writable map, every path plain, no map reaching the token or the CI folder, no read-only map that holds the writable one
export function mapsProblem(maps: Map[], tokenFile: string, ciDir: string, platform = process.platform): string | null {
  if (maps.filter(m => !m.ro).length !== 1) return 'exactly one writable map';
  for (const m of maps) {
    if (!absPathOk(m.host, platform)) return `map path refused: ${m.host}`;
    if (under(m.host, tokenFile)) return `map ${m.guest} would expose the token file`;
    if (m.ro && m.guest !== 'C:\\ci\\src' && m.guest !== 'C:\\ci\\stage' && under(m.host, ciDir)) return `map ${m.guest} would expose probe-out/ci`;
    if (under(ciDir, m.host) === false && (m.guest === 'C:\\ci\\src' || m.guest === 'C:\\ci\\stage' || m.guest === 'C:\\ci\\out')) return `per-run map ${m.guest} must be under probe-out/ci`;
    for (const n of maps) if (n !== m && m.ro && !n.ro && under(m.host, n.host)) return `read-only map ${m.guest} holds the writable map`;
  }
  return null;
}
export function wsbXml(maps: Map[], memoryMB: number): string {
  const mf = maps.map(m => `    <MappedFolder><HostFolder>${xml(m.host)}</HostFolder><SandboxFolder>${m.guest}</SandboxFolder><ReadOnly>${m.ro}</ReadOnly></MappedFolder>`);
  return ['<Configuration>', '  <vGPU>Disable</vGPU>', '  <Networking>Disable</Networking>', '  <AudioInput>Disable</AudioInput>', '  <VideoInput>Disable</VideoInput>',
    '  <PrinterRedirection>Disable</PrinterRedirection>', '  <ClipboardRedirection>Disable</ClipboardRedirection>', '  <ProtectedClient>Enable</ProtectedClient>',
    `  <MemoryInMB>${memoryMB}</MemoryInMB>`, '  <MappedFolders>', ...mf, '  </MappedFolders>',
    '</Configuration>', ''].join('\r\n');
}
// run.cmd (wsb exec -r System runs it): fixed text, the only variable is the validated sha. Node and Git come from the read-only
// tools map; csc is the Windows .NET Framework one inside the Sandbox. The launcher stops the Sandbox (wsb stop) after it.
export function runCmd(sha: string): string {
  if (!SHA.test(sha)) throw new Error('bad sha');
  return ['@echo off', 'set "PATH=C:\\ci\\tools\\node;C:\\ci\\tools\\git\\cmd;C:\\ci\\tools\\git\\usr\\bin;%SystemRoot%\\Microsoft.NET\\Framework\\v4.0.30319;%PATH%"',
    `node C:\\ci\\stage\\sandbox-run.ts --sha ${sha} > C:\\ci\\out\\runner.log 2>&1`, ''].join('\r\n');
}

// ---------- state ----------
export type State = { done: Record<string, { branch: string; verdict: string; at: number }>; starts: number[]; infra: Record<string, number>; pending: { sha: string; body: string }[];
  reqRetry: Record<string, { branch: string; steam?: string; ea?: string; tries: number }> };   // PASS builds whose test request could not be claimed yet (GitHub API failure): retried each tick
export const loadState = (text: string | null): State => {
  try { const o = JSON.parse(text ?? ''); return { done: o.done ?? {}, starts: Array.isArray(o.starts) ? o.starts.filter((n: unknown) => typeof n === 'number') : [], infra: o.infra ?? {}, pending: Array.isArray(o.pending) ? o.pending : [], reqRetry: o.reqRetry && typeof o.reqRetry === 'object' ? o.reqRetry : {} }; }
  catch { return { done: {}, starts: [], infra: {}, pending: [], reqRetry: {} }; }
};

// ---------- environment ----------
// picked: the launcher task took the job (false = desktop user not signed in or task missing: the job waits, nothing is counted)
export type Launcher = { start: (sha: string) => void; notify?: (text: string) => void; running: () => boolean; stop: () => void; picked?: () => boolean };
export type Fs = { exists: (p: string) => boolean; read: (p: string) => string | null; write: (p: string, t: string) => void; list: (p: string) => string[]; mkdir: (p: string) => void;
  rm: (p: string) => void; copy: (a: string, b: string) => void;
  walk: (p: string) => Entry[];                                                  // every entry below p, lstat'ed, links not followed
  readPlain: (p: string, max: number) => { text?: string; why?: string } };      // only a plain file (no link, no hard link) of <= max bytes
export type TickEnv = {
  cfg: Config; ciDir: string; queueDir: string; mainRoot: string; selfDir: string; dry: boolean;
  now: () => number; sleep: (ms: number) => Promise<void>; procs: () => Proc[]; harnessBusy: (dir: string, procs: Proc[], now: number) => string[];
  fs: Fs; run: Run; launcher: Launcher; post: Post; token: () => string; log: (s: string) => void; alive: (pid: number) => boolean; pid: number;
  me?: string;   // "domain\\user" of this poller (whoami), for the busy guard's unreadable-process rule
  claim?: (id: string, sha: string) => Promise<'won' | 'lost' | 'error'>;   // PR #3 claim before a test request is staged (claims.ts); absent in self-checks
  release?: (id: string) => Promise<boolean>;
  heads?: () => Head[];   // dry run from a local clone; default: fetch into mirror.git
};
const inside = (ciDir: string, sub: string, p: string) => { const d = norm(join(ciDir, sub)), q = norm(p); return q.startsWith(d + '\\') || q.startsWith(d + '/'); };
function cleanup(e: TickEnv, dir: string) {
  if (!inside(e.ciDir, 'runs', dir)) throw new Error(`refusing to delete outside probe-out/ci/runs: ${dir}`);
  if (!e.dry) e.fs.rm(dir);
}

export type WaitOpts = { out: string; timeoutMs: number; maxOutBytes: number; tickMs: number; startMs: number };
// 'done' | 'exited' (closed without done.flag) | 'no-start' | 'no-launcher' | 'timeout' | 'outsize' | 'link: <why>' | 'aborted: <why>'
export async function waitRun(e: TickEnv, o: WaitOpts): Promise<string> {
  const t0 = e.now(); let seen = false;
  for (;;) {
    await e.sleep(o.tickMs);
    const up = e.launcher.running(); seen ||= up;
    if (e.fs.exists(join(o.out, 'done.flag'))) {
      for (let i = 0; i < 4 && e.launcher.running(); i++) await e.sleep(o.tickMs);
      if (e.launcher.running()) e.launcher.stop();
      return 'done';
    }
    if (seen && !up) return 'exited';
    if (!seen && e.now() - t0 > o.startMs) { const p = e.launcher.picked?.() ?? true; e.launcher.stop(); return p ? 'no-start' : 'no-launcher'; }
    if (e.now() - t0 > o.timeoutMs) { e.launcher.stop(); return 'timeout'; }
    const ents = e.fs.walk(o.out), op = outProblem(ents);
    if (op) { e.launcher.stop(); return `link: ${op}`; }
    if (outBytes(ents) > o.maxOutBytes) { e.launcher.stop(); return 'outsize'; }
    const b = busyNow({ queueDir: e.queueDir, mainRoot: e.mainRoot, ciDir: e.ciDir, procs: e.procs(), now: e.now(), exists: e.fs.exists, read: e.fs.read, list: e.fs.list, harnessBusy: e.harnessBusy, ignoreSandbox: true, me: e.me });
    if (b.length) { e.launcher.stop(); return `aborted: ${b[0]}`; }
  }
}

const stageEnvOf = (e: TickEnv): StageEnv => ({ cfg: e.cfg, ciDir: e.ciDir, mainRoot: e.mainRoot, fs: e.fs, run: e.run, now: e.now, estMin: estMinOf, node: process.execPath, host: hostOf(e.cfg), claim: e.claim });

// ---------- one tick ----------
export async function tick(e: TickEnv): Promise<string> {
  const say = (s: string) => { e.log(s); return s; };
  if (e.fs.exists(join(e.ciDir, 'off'))) return say('off: probe-out/ci/off present');
  const lock = join(e.ciDir, 'tick.lock');
  if (e.fs.exists(lock)) {
    const pid = Number(e.fs.read(join(lock, 'pid')) ?? 0);
    if (pid && e.alive(pid)) return say(`skip: tick ${pid} still running`);
    cleanupLock(e, lock);
  }
  if (!e.dry) { e.fs.mkdir(lock); e.fs.write(join(lock, 'pid'), String(e.pid)); }
  try { return await tickLocked(e, say); } finally { if (!e.dry) cleanupLock(e, lock); }
}
function cleanupLock(e: TickEnv, lock: string) { if (!e.dry) e.fs.rm(lock); }

async function tickLocked(e: TickEnv, say: (s: string) => string): Promise<string> {
  for (const w of configWarnings(e.cfg)) e.log(`WARN: ${w}`);
  const stFile = join(e.ciDir, 'state.json'), st = loadState(e.fs.read(stFile)), now = e.now();
  const save = () => { if (!e.dry) e.fs.write(stFile, JSON.stringify(st, null, 1)); };
  // comments that failed to post earlier go first (network only, nothing runs)
  for (const p of [...st.pending]) {
    if (e.dry) break;
    const r = await e.post(e.cfg.repo, e.cfg.pr, p.body, e.token()).catch(() => ({ ok: false, status: 0 }));
    if (r.ok) st.pending = st.pending.filter(x => x !== p); else e.log(`comment for ${p.sha.slice(0, 12)} still pending (HTTP ${r.status})`);
  }
  save();
  // test requests: no OK within requestTimeoutHours = release the claim, reject (docs/1022 §11); a claim that failed on GitHub's side is retried (no claim, no staging)
  if (!e.dry && e.release) {
    try { for (const id of await expirePending({ ciDir: e.ciDir, fs: e.fs, now: e.now, host: hostOf(e.cfg), release: e.release, post: async b => { st.pending.push({ sha: 'timeout', body: b }); } }, e.cfg.requestTimeoutHours ?? 24)) e.log(`test request ${id} timed out and was released`); } catch (x: any) { e.log(`test request expiry failed: ${String(x?.message).slice(0, 160)}`); }
    for (const [sha, r] of Object.entries(st.reqRetry)) {
      try {
        const s = await stageRequest(stageEnvOf(e), { branch: r.branch, sha }, { steam: { sha256: r.steam }, ea: { sha256: r.ea } });
        if (s === 'retry' && ++r.tries < 96) continue;   // about a day of 15-minute ticks
        delete st.reqRetry[sha];
        if (s && s !== 'retry') { st.pending.push({ sha, body: s.note }); e.log(`test request ${s.state}: ${s.id}`); if (s.toast) e.launcher.notify?.(s.toast); }
      } catch (x: any) { delete st.reqRetry[sha]; e.log(`test request staging failed: ${String(x?.message).slice(0, 160)}`); }
    }
    save();
  }
  const busy = busyNow({ queueDir: e.queueDir, mainRoot: e.mainRoot, ciDir: e.ciDir, procs: e.procs(), now, exists: e.fs.exists, read: e.fs.read, list: e.fs.list, harnessBusy: e.harnessBusy, allowedUtcHours: e.cfg.allowedUtcHours, me: e.me });
  if (busy.length) return say(`busy: ${busy.join('; ')}`);
  const recent = st.starts.filter(t => now - t < 60 * MIN);
  if (recent.length >= e.cfg.runsPerHour) return say(`rate: ${recent.length} run(s) in the last hour (max ${e.cfg.runsPerHour})`);
  // only heads under this host's prefixes: two laptops with disjoint prefixes never build the same push
  const heads = (e.heads ? e.heads() : fetchHeads(e.run, e.cfg.git, join(e.ciDir, 'mirror.git'), e.cfg.repo, e.token(), e.fs.exists)).filter(h => prefixOk(e.cfg, h.branch));
  const todo = heads.filter(h => !st.done[h.sha] && branchOk(h.branch) && SHA.test(h.sha));
  if (!todo.length) return say(`idle: ${heads.length} redemptor head(s), all built`);
  const h = todo[0], mirror = join(e.ciDir, 'mirror.git'), host = hostOf(e.cfg);
  const dir = join(e.ciDir, 'runs', h.sha.slice(0, 12)), src = join(dir, 'src'), out = join(dir, 'out'), stage = join(dir, 'stage');
  const finish = (verdict: string, body: string) => {
    st.done[h.sha] = { branch: h.branch, verdict, at: now }; st.pending.push({ sha: h.sha, body }); save();
  };
  const flush = async () => {
    for (const p of [...st.pending]) {
      const r = await e.post(e.cfg.repo, e.cfg.pr, p.body, e.token()).catch(() => ({ ok: false, status: 0 }));
      if (r.ok) st.pending = st.pending.filter(x => x !== p); else e.log(`comment for ${p.sha.slice(0, 12)} pending (HTTP ${r.status})`);
    }
    save();
  };
  // the export: tree checked first (no symlinks or submodules, portable Windows paths, no case collisions, size cap), then git archive
  // + Windows' tar into runs/<sha12>/src; git and tar by absolute path
  let known: Set<string> | undefined;
  if (!e.dry) {
    for (const d of e.fs.list(join(e.ciDir, 'runs'))) cleanup(e, join(e.ciDir, 'runs', d));   // leftovers of a killed tick
    const ls = e.run(e.cfg.git, ['-C', mirror, 'ls-tree', '-r', '-l', '-z', '--full-tree', h.sha]);
    const tc = ls.code ? { ok: false, why: 'git ls-tree failed', bytes: 0, paths: new Set<string>() } : treeCheck(ls.out);
    if (!tc.ok) { finish('FAIL', buildComment({ sha: h.sha, branch: h.branch, host, problem: `export refused: ${tc.why}` })); await flush(); return say(`refused ${h.branch} ${h.sha.slice(0, 12)}: ${tc.why}`); }
    known = tc.paths;
    for (const d of [src, out, stage]) e.fs.mkdir(d);
    const tar = join(dir, 'src.tar');
    const a = e.run(e.cfg.git, ['-C', mirror, 'archive', '--format=tar', '-o', tar, h.sha]);
    const x = a.code ? a : e.run(TAR_EXE, ['-xf', tar, '-C', src]);
    e.fs.rm(tar);
    if (x.code) { cleanup(e, dir); return say(`export failed for ${h.sha.slice(0, 12)}: ${x.out.slice(0, 200)}`); }
  }
  const maps = sandboxMaps({ src, out, stage, tools: e.cfg.toolsDir, steamRef: e.cfg.steamRefDir, eaRef: e.cfg.eaRefDir });
  const mp = mapsProblem(maps, e.cfg.tokenFile, e.ciDir);
  if (mp) { if (!e.dry) cleanup(e, dir); return say(`config refused: ${mp}`); }
  const wsb = wsbXml(maps, e.cfg.memoryMB), cmd = runCmd(h.sha);
  if (e.dry) {
    e.log(`would build ${h.branch} ${h.sha} (${todo.length} new head(s))`);
    e.log(`--- run.wsb\n${wsb}--- stage/run.cmd\n${cmd}--- sample comment (fake result)`);
    e.log(buildComment({ sha: h.sha, branch: h.branch, host, problem: 'dry run: nothing was built' }));
    return `dry: would build ${h.branch} ${h.sha.slice(0, 12)}`;
  }
  e.fs.copy(join(e.selfDir, 'sandbox-run.ts'), join(stage, 'sandbox-run.ts'));
  e.fs.write(join(stage, 'run.cmd'), cmd);
  st.starts = [...recent, now]; save();
  e.log(`start ${h.branch} ${h.sha.slice(0, 12)}`);
  e.launcher.start(h.sha);
  const how = await waitRun(e, { out, timeoutMs: e.cfg.timeoutMin * MIN, maxOutBytes: e.cfg.maxOutMB << 20, tickMs: 15000, startMs: 5 * MIN });
  let msg: string;
  if (how === 'no-launcher') {
    st.starts = recent; save();
    msg = `waiting: launcher task did not take the job (desktop user not signed in?); ${h.sha.slice(0, 12)} queued, no comment`;
  } else if (how.startsWith('aborted') || how === 'no-start') {
    st.infra[h.sha] = (st.infra[h.sha] ?? 0) + (how === 'no-start' ? 1 : 0);
    if (st.infra[h.sha] >= 3) finish('FAIL', buildComment({ sha: h.sha, branch: h.branch, host, problem: 'Windows Sandbox did not start (3 tries)' }));
    else save();
    msg = `${how}: ${h.sha.slice(0, 12)} retried later, no comment`;
  } else {
    // the Sandbox is closed here (waitRun stops it on every path); out is checked entry by entry before result.json is read
    const op = outProblem(e.fs.walk(out));
    const rp = e.fs.readPlain(join(out, 'result.json'), RESULT_MAX_BYTES);
    const raw = how === 'done' && !op && rp.text !== undefined ? rp.text : null;
    const parsed: Parsed | undefined = raw === null ? undefined : parseResult(raw, h.sha, known);
    const problem = how.startsWith('link: ') ? `${how.slice(6)}, Sandbox closed` : op ? op : how === 'timeout' ? `hard timeout after ${e.cfg.timeoutMin} min, Sandbox closed` : how === 'outsize' ? `output over ${e.cfg.maxOutMB} MB, Sandbox closed`
      : how === 'exited' ? 'Sandbox closed before the run finished' : raw === null ? (rp.why === 'missing' ? 'no result.json' : `result.json refused: ${rp.why}`) : undefined;
    const green = !problem && parsed?.ok && parsed.r.steam.verdict === 'PASS' && parsed.r.ea.verdict !== 'FAIL' && parsed.r.selftest.ran && parsed.r.selftest.fail === 0 && parsed.r.selftest.timeout === 0;
    finish(green ? 'PASS' : 'FAIL', buildComment({ sha: h.sha, branch: h.branch, host, parsed, problem }));
    // a PASS build with ci/test-request.json: stage it for Rodney's OK (docs/1022 §10); never enqueued here
    if (green && parsed?.ok) {
      try {
        const built = { steam: { sha256: parsed.r.steam.sha256 }, ea: { sha256: parsed.r.ea.sha256 } };
        const s = await stageRequest(stageEnvOf(e), h, built);
        if (s === 'retry') { st.reqRetry[h.sha] = { branch: h.branch, steam: built.steam.sha256, ea: built.ea.sha256, tries: 0 }; save(); e.log(`test request of ${h.sha.slice(0, 12)}: claim not possible now, retrying next tick`); }
        else if (s) { st.pending.push({ sha: h.sha, body: s.note }); save(); e.log(`test request ${s.state}: ${s.id}`); if (s.toast) e.launcher.notify?.(s.toast); }
      } catch (x: any) { e.log(`test request staging failed: ${String(x?.message).slice(0, 160)}`); }
    }
    msg = `${how}: ${h.branch} ${h.sha.slice(0, 12)} ${green ? 'PASS' : 'FAIL'}`;
  }
  cleanup(e, dir);
  await flush();
  return say(msg);
}

// ---------- real environment (Windows) ----------
// TS3_QUEUE_DIR and TS3_CI_DIR from the environment, validated (ci-common ciPaths); a refusal stops the tool before it does anything
export function realPaths(): CiPaths {
  const r = ciPaths(process.env, { isDir: d => { try { return statSync(d).isDirectory(); } catch { return false; } } });
  if ('why' in r) { console.error(`refused: ${r.why}`); process.exit(2); }
  return r;
}
export const LAUNCH_TASK = 'ts3-ci-launcher';
// the poller's side of the launcher hand-off: launch/job.json holds the sha only; status.json is the launcher's answer
export function jobLauncher(ciDir: string, fs: Fs, runTask: () => { code: number; out: string }, log: (s: string) => void, sleepMs: (ms: number) => void): Launcher {
  const L = join(ciDir, 'launch'), job = join(L, 'job.json'), status = join(L, 'status.json'), stopF = join(L, 'stop');
  let cur = '';
  const st = (): { sha?: string; state?: string } => { try { const o = JSON.parse(fs.read(status) ?? ''); return o?.sha === cur ? o : {}; } catch { return {}; } };
  return {
    start: sha => {
      if (!SHA.test(sha)) throw new Error('bad sha');
      cur = sha; fs.mkdir(L); for (const f of [status, stopF]) if (fs.exists(f)) fs.rm(f);
      fs.write(job, JSON.stringify({ sha }));
      const r = runTask(); if (r.code) log(`launcher task not started (${r.code}): ${r.out.trim().slice(0, 160)}`);
    },
    // desktop toast: the CI user cannot show one, so notify.json ({text} only) goes to the same desktop-user task as the jobs
    notify: text => { fs.mkdir(L); fs.write(join(L, 'notify.json'), JSON.stringify({ text })); const r = runTask(); if (r.code) log(`launcher task not started for the toast (${r.code})`); },
    picked: () => !!st().state,
    running: () => { const s = st().state; return s === 'picked' || s === 'running'; },
    stop: () => {
      if (st().state === 'picked' || st().state === 'running') {
        fs.write(stopF, 'stop');
        for (let i = 0; i < 60 && ['picked', 'running'].includes(st().state ?? ''); i++) sleepMs(2000);
      }
      if (fs.exists(job)) fs.rm(job);
    },
  };
}
export const runReal: Run = (cmd, args, o) => {
  try { return { code: 0, out: execFileSync(cmd, args, { encoding: 'utf8', windowsHide: true, maxBuffer: 256 << 20, cwd: o?.cwd, timeout: o?.timeoutMs, env: o?.scrub ? { ...scrubEnv(process.env), ...o.env } : o?.env ? { ...process.env, ...o.env } : undefined, stdio: ['ignore', 'pipe', 'pipe'] }) }; }
  catch (x: any) { return { code: typeof x.status === 'number' ? x.status : 1, out: `${x.stdout ?? ''}${x.stderr ?? ''}${x.message ?? ''}` }; }
};
// every entry below root, lstat'ed; a readdir entry type that is a link (libuv: any reparse point) or anything that is neither a plain
// file nor a folder is reported, never followed; an unreadable folder is 'other' (fail closed)
export function walkReal(root: string): Entry[] {
  const out: Entry[] = [];
  const go = (d: string, rel: string) => {
    let list; try { list = readdirSync(d, { withFileTypes: true }); } catch (x: any) { if (rel || x.code !== 'ENOENT') out.push({ rel: rel || '.', kind: 'other', nlink: 1, size: 0 }); return; }
    for (const f of list) {
      const q = join(d, f.name), r = rel ? `${rel}/${f.name}` : f.name;
      let l; try { l = lstatSync(q); } catch { out.push({ rel: r, kind: 'other', nlink: 1, size: 0 }); continue; }
      const kind = f.isSymbolicLink() || l.isSymbolicLink() ? 'link' : f.isDirectory() && l.isDirectory() ? 'dir' : f.isFile() && l.isFile() ? 'file' : 'other';
      out.push({ rel: r, kind, nlink: l.nlink, size: l.size });
      if (kind === 'dir') go(q, r);
    }
  };
  go(root, '');
  return out;
}
export function readPlainReal(p: string, max: number): { text?: string; why?: string } {
  let fd: number | undefined;
  try {
    let l; try { l = lstatSync(p); } catch { return { why: 'missing' }; }
    if (l.isSymbolicLink() || !l.isFile()) return { why: 'not a plain file' };
    if (l.nlink > 1) return { why: 'a hard link' };
    if (l.size > max) return { why: `${l.size} bytes (cap ${max})` };
    fd = openSync(p, 'r');
    const f = fstatSync(fd);
    if (!f.isFile() || f.ino !== l.ino || f.dev !== l.dev || f.size > max) return { why: 'changed while opened' };
    const b = Buffer.alloc(max + 1), n = readSync(fd, b, 0, max + 1, 0);
    return n > max ? { why: `over ${max} bytes` } : { text: b.subarray(0, n).toString('utf8') };
  } catch { return { why: 'unreadable' }; } finally { if (fd !== undefined) closeSync(fd); }
}
// delete a run folder without following anything: links (and other reparse points) go first, each as itself (unlink, else rmdir,
// which removes a junction and never its target), deepest first; then the plain files and folders
export function rmReal(p: string): void {
  for (const e of walkReal(p).filter(x => x.kind === 'link' || x.kind === 'other').reverse()) {
    const q = join(p, ...e.rel.split('/'));
    try { unlinkSync(q); } catch { try { rmdirSync(q); } catch { /* left: rmSync below does not follow it either */ } }
  }
  rmSync(p, { recursive: true, force: true });
}
const realFs: Fs = {
  exists: existsSync, read: p => { try { return readFileSync(p, 'utf8'); } catch { return null; } }, write: (p, t) => writeFileSync(p, t),
  list: p => { try { return readdirSync(p); } catch { return []; } }, mkdir: p => mkdirSync(p, { recursive: true }), rm: rmReal,
  copy: (a, b) => copyFileSync(a, b), walk: walkReal, readPlain: readPlainReal,
};
// the Windows process list with owners for the shell-like processes whose command line this user cannot read, and who "me" is
export async function realProcsWithOwners(): Promise<{ procs: () => Proc[]; me?: string }> {
  if (process.platform !== 'win32') return { procs: () => [] };
  const { realProcs } = await import('../harness/track.ts');
  const ps = (script: string) => runReal(`${SYS}\\WindowsPowerShell\\v1.0\\powershell.exe`, ['-NoProfile', '-NonInteractive', '-Command', script]).out;
  const who = runReal(`${SYS}\\whoami.exe`, []);
  return { procs: () => withOwners(realProcs(), ps), me: who.code === 0 && /^[^\\\s]+\\[^\\\s]+$/.test(who.out.trim()) ? who.out.trim() : undefined };
}
export async function realEnv(dry: boolean, cfgFile: string, paths: CiPaths, local?: string): Promise<TickEnv> {
  const cfg = parseConfig(readFileSync(cfgFile, 'utf8'), dry && process.platform !== 'win32' ? process.platform : 'win32');
  const { busyReasons } = await import('../harness/idle-watchdog.ts');
  const win = process.platform === 'win32';
  const { procs, me } = await realProcsWithOwners();
  const CI_DIR = paths.ciDir, logFile = join(CI_DIR, 'poller.log');
  return {
    cfg, ciDir: CI_DIR, queueDir: paths.queueDir, mainRoot: paths.mainRoot, selfDir: import.meta.dirname, dry, me,
    now: () => Date.now(), sleep: ms => new Promise(r => setTimeout(r, ms)), procs, harnessBusy: (d, p, n) => busyReasons(d, p, n),
    fs: realFs, run: runReal,
    launcher: jobLauncher(CI_DIR, realFs, () => win ? runReal(`${SYS}\\schtasks.exe`, ['/run', '/tn', LAUNCH_TASK]) : { code: 1, out: 'Windows only' }, s => console.log(s),
      ms => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms)),
    post: postComment,
    token: () => ciToken(),
    // claims on the shared PR (claims.ts); any failure (no token, API) is 'error' = not staged this tick
    claim: async (id, sha) => { try { return await claim({ repo: cfg.repo, pr: cfg.pr, token: ciToken(), host: hostOf(cfg), list: listComments, post: postComment, trusted: trustedOf(cfg), log: s => console.log(s) }, id, sha); } catch { return 'error'; } },
    release: async id => { try { return await release({ repo: cfg.repo, pr: cfg.pr, token: ciToken(), host: hostOf(cfg), post: postComment }, id); } catch { return false; } },
    log: s => { const line = `${new Date().toISOString().slice(0, 19)}Z ${s}`; console.log(line); if (!dry) { try { mkdirSync(CI_DIR, { recursive: true }); appendFileSync(logFile, line.split('\n')[0] + '\n'); } catch { /* log only */ } } },
    alive: pid => { try { process.kill(pid, 0); return true; } catch (x: any) { return x.code === 'EPERM'; } },
    pid: process.pid,
    // dry run: a local clone's origin/redemptor/* refs, else the mirror's refs as they are (no fetch, no token)
    heads: local ? () => parseHeads(runReal(cfg.git, ['-C', local, 'for-each-ref', '--format=%(refname:strip=3) %(objectname) %(committerdate:unix)', 'refs/remotes/origin/redemptor/']).out)
      : dry ? () => parseHeads(runReal(cfg.git, ['-C', join(CI_DIR, 'mirror.git'), 'for-each-ref', '--format=%(refname:strip=2) %(objectname) %(committerdate:unix)', 'refs/heads/redemptor/']).out) : undefined,
  };
}

// ---------- self-check ----------
export async function selfCheck(): Promise<void> {
  const sha = 'a'.repeat(40), sha2 = 'b'.repeat(40);
  // tree listing: real `git ls-tree -r -l -z --full-tree` records (NUL-terminated)
  const rec = (path: string, mode = '100644', size = '99') => `${mode} ${mode === '160000' ? 'commit' : 'blob'} ${'1'.repeat(40)} ${size.padStart(7)}\t${path}\0`;
  const ls = `100644 blob ${'1'.repeat(40)}    1234\tAGENTS.md\x00100755 blob ${'2'.repeat(40)}     99\ttools/x.sh\0`;
  const t0 = treeCheck(ls);
  assert.deepEqual([t0.ok, t0.bytes, [...t0.paths]], [true, 1333, ['AGENTS.md', 'tools/x.sh']]);
  assert.equal(treeCheck(ls + rec('game-copy', '120000', '9')).why, 'symlink in the tree');
  assert.equal(treeCheck(ls + rec('vendor/x', '160000', '-')).why, 'submodule in the tree');
  assert.match(treeCheck(rec('big.bin', '100644', String(TREE_MAX_BYTES + 1))).why!, /^tree over/);
  assert.equal(treeCheck('garbage\0').why, 'unreadable tree listing');
  assert.ok(LS_LINE.test(`100644 blob ${'1'.repeat(40)}    1234\tdocs/a b.md`) && !LS_LINE.test(`100644 blob ${'1'.repeat(39)} 1\tx`));
  // non-portable Windows paths and case collisions are refused before any export
  for (const [path, why] of [['docs/a:b.md', /character Windows/], ['src/x.cs:Zone.Identifier', /character Windows/], ['C:/x', /character Windows/], ['a\\b.txt', /character Windows/],
    ['a/b?.txt', /character Windows/], ['a/b*.txt', /character Windows/], ['a/b"c', /character Windows/], ['a/b|c', /character Windows/], ['a/b<c>', /character Windows/], ['a/b\nc', /character Windows/],
    ['docs/x.', /dot or space/], ['docs/x ', /dot or space/], ['dir./a.ts', /dot or space/], ['con', /reserved/], ['tools/NUL.txt', /reserved/], ['aux.c', /reserved/], ['x/COM1', /reserved/],
    ['lpt9.log', /reserved/], ['com\u00b9', /reserved/], ['CONOUT$', /reserved/]] as [string, RegExp][]) assert.match(treeCheck(ls + rec(path)).why ?? 'accepted', why, path);
  for (const path of ['docs/con-log.md', 'tools/console.ts', 'native/auxiliary.cpp', 'a/.gitattributes', 'docs/a b.md', 'com10.txt', 'x/nul-check.ts']) assert.ok(treeCheck(ls + rec(path)).ok, path);
  assert.match(treeCheck(ls + rec('agents.md')).why!, /^case collision "AGENTS.md" \/ "agents.md"$/);
  assert.match(treeCheck(ls + rec('Tools/y.ts')).why!, /^case collision "tools" \/ "Tools"$/, 'folder vs folder');
  assert.match(treeCheck(ls + rec('agents.MD/x')).why!, /^case collision/, 'file vs folder');
  assert.ok(treeCheck(ls + rec('tools/y.ts')).ok, 'same folder, same case');
  // the out map: links, hard links and special entries refused; sizes from plain files only
  const f = (rel: string, size = 10, nlink = 1): Entry => ({ rel, kind: 'file', nlink, size });
  assert.equal(outProblem([f('result.json'), { rel: 'logs', kind: 'dir', nlink: 1, size: 0 }, f('logs/a.log')]), null);
  assert.equal(outProblem([f('a.log'), { rel: 'result.json', kind: 'link', nlink: 1, size: 0 }]), 'link in out: "result.json"');
  assert.equal(outProblem([{ rel: 'x/j', kind: 'link', nlink: 1, size: 0 }]), 'link in out: "x/j"');
  assert.equal(outProblem([f('result.json', 10, 2)]), 'hard link in out: "result.json"');
  assert.equal(outProblem([{ rel: 'p', kind: 'other', nlink: 1, size: 0 }]), 'special entry in out: "p"');
  assert.equal(outBytes([f('a', 5), { rel: 'l', kind: 'link', nlink: 1, size: 999 }, f('b', 7)]), 12);
  // paths of this platform (the build laptop runs selftest-all on Windows, CI on Linux)
  const win = process.platform === 'win32', plat = win ? 'win32' : 'linux', R = win ? 'C:\\r' : '/r', X = (...p: string[]) => join(win ? 'C:\\' : '/', ...p);
  const CI = join(R, 'probe-out', 'ci'), run = (s: string) => join(CI, 'runs', s.slice(0, 12));
  // .wsb and run.cmd
  const base = { src: join(run(sha), 'src'), out: join(run(sha), 'out'), stage: join(run(sha), 'stage'), tools: X('ci-tools'), steamRef: X('refs', 'steam167'), eaRef: X('refs', 'ea169') };
  const w = wsbXml(sandboxMaps(base), 8192);
  for (const s of ['<Networking>Disable</Networking>', '<vGPU>Disable</vGPU>', '<ClipboardRedirection>Disable</ClipboardRedirection>']) assert.ok(w.includes(s), s);
  assert.ok(!w.includes('LogonCommand'), 'wsb exec runs run.cmd, no LogonCommand');
  assert.equal((w.match(/<ReadOnly>false<\/ReadOnly>/g) ?? []).length, 1, 'one writable map'); assert.equal((w.match(/<MappedFolder>/g) ?? []).length, 6);
  assert.ok(w.includes(`<HostFolder>${base.out}</HostFolder><SandboxFolder>C:\\ci\\out</SandboxFolder><ReadOnly>false</ReadOnly>`));
  assert.ok(w.includes(`<HostFolder>${base.src}</HostFolder><SandboxFolder>C:\\ci\\src</SandboxFolder><ReadOnly>true</ReadOnly>`));
  assert.equal(wsbXml([{ host: 'C:\\a&b<c', guest: 'C:\\ci\\x', ro: true }], 2048).includes('C:\\a&amp;b&lt;c'), true, 'XML-escaped');
  assert.equal(sandboxMaps({ ...base, eaRef: undefined }).length, 5);
  assert.ok(runCmd(sha).includes(`--sha ${sha} > C:\\ci\\out\\runner.log`) && !runCmd(sha).includes('shutdown'));
  assert.throws(() => runCmd('x & calc'), /bad sha/);
  const tok = X('secret', 'token');
  assert.equal(mapsProblem(sandboxMaps(base), tok, CI, plat), null);
  assert.match(mapsProblem(sandboxMaps({ ...base, tools: X('secret') }), tok, CI, plat)!, /token/);
  assert.match(mapsProblem(sandboxMaps({ ...base, steamRef: R }), tok, CI, plat)!, /probe-out\/ci|holds the writable/);
  assert.match(mapsProblem(sandboxMaps({ ...base, out: X('elsewhere', 'out') }), tok, CI, plat)!, /under probe-out\/ci/);
  assert.match(mapsProblem([...sandboxMaps(base), { host: base.tools, guest: 'C:\\x', ro: false }], tok, CI, plat)!, /one writable/);
  assert.match(mapsProblem(sandboxMaps({ ...base, tools: win ? 'C:\\a&b' : '/a$b' }), tok, CI, plat)!, /refused/);
  // whole ticks with fakes
  const files = new Map<string, string>(), log: string[] = [], posted: string[] = [], started: string[] = [];
  let clock = Date.UTC(2026, 11, 16, 3), sandboxUp = false, procsNow: Proc[] = [];
  const ranGit: string[][] = [];
  const GIT = X('ci-tools', 'git', 'cmd', 'git.exe');
  const cfg = parseConfig(JSON.stringify({ repo: 'o/r', pr: 3, git: GIT, steamRefDir: base.steamRef, eaRefDir: base.eaRef, toolsDir: base.tools, tokenFile: tok }), plat);
  const below = (p: string) => (k: string) => k.startsWith(p + sep);
  // links: paths the fake Sandbox made into links (a value in files is then the link's target, never read through)
  const links = new Set<string>();
  const fakeFs: Fs = { exists: p => files.has(p) || [...files.keys()].some(below(p)), read: p => files.get(p) ?? null, write: (p, t) => { files.set(p, t); },
    list: d => [...new Set([...files.keys()].filter(below(d)).map(k => k.slice(d.length + 1).split(sep)[0]))], mkdir: () => {},
    rm: p => { for (const k of [...files.keys()]) if (k === p || below(p)(k)) { files.delete(k); links.delete(k); } }, copy: (a, b) => files.set(b, `copy of ${a}`),
    walk: d => [...files.keys()].filter(below(d)).map(k => ({ rel: k.slice(d.length + 1).split(sep).join('/'), kind: links.has(k) ? 'link' as const : 'file' as const, nlink: 1, size: files.get(k)!.length })),
    readPlain: (p, max) => links.has(p) ? { why: 'not a plain file' } : !files.has(p) ? { why: 'missing' } : files.get(p)!.length > max ? { why: 'too big' } : { text: files.get(p)! } };
  const mkEnv = (over: Partial<TickEnv> = {}): TickEnv => ({
    cfg, ciDir: CI, queueDir: join(R, 'probe-out', 'queue'), mainRoot: R, selfDir: join(R, 'tools', 'ci'), dry: false,
    now: () => clock, sleep: async ms => { clock += ms; }, procs: () => procsNow, harnessBusy: () => [], fs: fakeFs,
    run: (cmd, args) => { ranGit.push([cmd, ...args]); return { code: 0, out: args.includes('ls-tree') ? ls + rec('tools/ci/ci-common.ts') : '' }; },
    launcher: { start: f => { started.push(f); sandboxUp = true; }, running: () => sandboxUp, stop: () => { sandboxUp = false; } },
    post: async (_r, _p, body) => { posted.push(body); return { ok: true, status: 201 }; }, token: () => 'ghp_' + 'x'.repeat(36), log: s => log.push(s),
    alive: () => false, pid: 42, heads: () => [{ branch: 'redemptor/a', sha, at: 1 }, { branch: 'redemptor/b', sha: sha2, at: 2 }], ...over });
  const stateNow = () => loadState(files.get(join(CI, 'state.json'))!);
  const OWNERS = join(R, 'probe-out', 'queue', 'owners', '4242');   // queue.ts registers here (hold.ts registerOwner)
  files.set(OWNERS, R);
  const good = { schema: 'ts3-ci-result/1', sha, steam: { verdict: 'PASS' }, ea: { verdict: 'PASS' }, selftest: { pass: 9, fail: 0, timeout: 0, skip: 1, ran: true }, failing: [] as string[], durationS: 500 };
  // the Sandbox "runs" for 3 ticks of 15 s, then writes result.json + done.flag and closes
  let ticks = 0;
  const finishes = (s: string, result: object, at = 3) => async (ms: number) => { clock += ms; if (sandboxUp && ++ticks === at) { files.set(join(run(s), 'out', 'result.json'), JSON.stringify(result)); files.set(join(run(s), 'out', 'done.flag'), 'done'); sandboxUp = false; } };
  let r = await tick(mkEnv({ sleep: finishes(sha, good) }));
  assert.equal(r, 'done: redemptor/a aaaaaaaaaaaa PASS');
  assert.deepEqual(started, [sha]);
  assert.equal(posted.length, 1); assert.ok(posted[0].startsWith("self-reported by the branch's own run, not a gate") && posted[0].includes('**From unnamed build**') && posted[0].includes('selftest-all: 9 PASS, 0 FAIL'));
  assert.ok(![...files.keys()].some(below(join(CI, 'runs'))), 'run folder deleted');
  assert.ok(!files.has(join(CI, 'tick.lock', 'pid')), 'lock released');
  assert.equal(files.get(join(run(sha), 'stage', 'sandbox-run.ts')), undefined, 'stage deleted with the run');
  assert.equal(stateNow().done[sha].verdict, 'PASS'); assert.equal(stateNow().pending.length, 0); assert.equal(stateNow().starts.length, 1);
  assert.ok(ranGit.some(a => a.includes('archive')) && ranGit.some(a => a[0] === TAR_EXE && a[1] === '-xf'), 'git archive + Windows tar');
  assert.ok(ranGit.filter(a => a[0] !== TAR_EXE).every(a => a[0] === GIT) && ranGit.some(a => a.includes('ls-tree') && a.includes('-z')), 'git by the configured path, ls-tree -z');
  assert.equal(TAR_EXE, 'C:\\Windows\\System32\\tar.exe');
  // second tick: rate limit 2/h allows one more; the next head is b; it closes without done.flag
  ticks = 0; posted.length = 0;
  r = await tick(mkEnv({ sleep: async ms => { clock += ms; if (sandboxUp && ++ticks === 2) sandboxUp = false; } }));
  assert.equal(r, 'exited: redemptor/b bbbbbbbbbbbb FAIL'); assert.ok(posted[0].includes('Sandbox closed before the run finished'));
  // third: a new head but 2 starts this hour -> rate; an hour later both old heads -> idle
  const sha3 = 'c'.repeat(40), heads3 = () => [{ branch: 'redemptor/c', sha: sha3, at: 3 }];
  assert.match(await tick(mkEnv({ heads: heads3 })), /^rate: 2 run\(s\)/);
  clock += 61 * MIN;
  assert.match(await tick(mkEnv()), /^idle: 2 redemptor head/);
  // busy before start, off switch, a live tick lock: nothing started
  started.length = 0;
  assert.match(await tick(mkEnv({ heads: heads3, harnessBusy: () => ['job sb-1'] })), /^busy: job sb-1/); assert.equal(started.length, 0);
  files.set(join(CI, 'off'), ''); assert.match(await tick(mkEnv({ heads: heads3 })), /^off/); files.delete(join(CI, 'off'));
  // fail closed: a queue folder this user cannot see
  files.delete(OWNERS); assert.match(await tick(mkEnv({ heads: heads3 })), /^busy: queue folder unreadable/); files.set(OWNERS, R);
  assert.equal(started.length, 0);
  files.set(join(CI, 'tick.lock', 'pid'), '7'); assert.match(await tick(mkEnv({ heads: heads3, alive: () => true })), /^skip: tick 7/); files.delete(join(CI, 'tick.lock', 'pid'));
  // game work starts mid-run: Sandbox stopped, no comment, sha not done
  posted.length = 0; let n = 0;
  r = await tick(mkEnv({ heads: heads3, sleep: async ms => { clock += ms; if (++n === 2) procsNow = [{ pid: 9, ppid: 1, name: 'TS3.exe', cmd: '' }]; } }));
  procsNow = [];
  assert.equal(r, 'aborted: game TS3.exe pid 9: cccccccccccc retried later, no comment'); assert.equal(posted.length, 0); assert.equal(sandboxUp, false);
  assert.equal(stateNow().done[sha3], undefined);
  // hard timeout: FAIL comment
  clock += 61 * MIN; posted.length = 0;
  r = await tick(mkEnv({ heads: heads3 }));
  assert.equal(r, 'timeout: redemptor/c cccccccccccc FAIL'); assert.ok(posted[0].includes('hard timeout after 30 min')); assert.equal(sandboxUp, false);
  // output over the cap: FAIL; a symlink in the tree: refused before any Sandbox
  clock += 61 * MIN; posted.length = 0; const sha4 = 'd'.repeat(40);
  r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/d', sha: sha4, at: 4 }], fs: { ...fakeFs, walk: () => [{ rel: 'big.log', kind: 'file', nlink: 1, size: (cfg.maxOutMB << 20) + 1 }] } }));
  assert.equal(r, 'outsize: redemptor/d dddddddddddd FAIL');
  clock += 61 * MIN; posted.length = 0; started.length = 0; const sha5 = 'e'.repeat(40);
  r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/e', sha: sha5, at: 5 }], run: (_c, a) => ({ code: 0, out: a.includes('ls-tree') ? `120000 blob ${'3'.repeat(40)}      9\tx\n` : '' }) }));
  assert.match(r, /^refused redemptor\/e eeeeeeeeeeee: symlink/); assert.equal(started.length, 0); assert.ok(posted[0].includes('export refused: symlink in the tree'));
  // result.json lies about its sha: refused, FAIL
  clock += 61 * MIN; posted.length = 0; ticks = 0; const sha6 = 'f'.repeat(40);
  r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/f', sha: sha6, at: 6 }], sleep: finishes(sha6, { ...good, sha }, 1) }));
  assert.equal(r, 'done: redemptor/f ffffffffffff FAIL'); assert.ok(posted[0].includes('result.json refused: result sha'));
  // failing lines: names and file:line of the exported tree only
  clock += 61 * MIN; posted.length = 0; ticks = 0; const shaF = '5'.repeat(40);
  r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/fl', sha: shaF, at: 6 }], sleep: finishes(shaF, { ...good, sha: shaF, selftest: { ...good.selftest, fail: 2 },
    failing: ['selftest: FAIL tools/ci/ci-common.ts', 'selftest: FAIL tools/not-in-tree.ts', 'selftest: 4d5a9000 dump of TS3W.exe'] }, 1) }));
  assert.equal(r, 'done: redemptor/fl 555555555555 FAIL');
  assert.ok(posted[0].includes('selftest: FAIL tools/ci/ci-common.ts') && !posted[0].includes('not-in-tree') && !posted[0].includes('4d5a9000') && posted[0].includes('(2 failing line(s) withheld'), posted[0]);
  // a link in out: refused before anything is read, at the end of the run and in the middle of it
  for (const [at, closes] of [[1, true], [2, false]] as [number, boolean][]) {
    clock += 61 * MIN; posted.length = 0; ticks = 0; const shaL = (at === 1 ? '3' : '4').repeat(40);
    const linky = async (ms: number) => { clock += ms; if (sandboxUp && ++ticks === at) {
      const rj = join(run(shaL), 'out', 'result.json'); files.set(rj, JSON.stringify({ ...good, sha: shaL })); links.add(rj);
      if (closes) { files.set(join(run(shaL), 'out', 'done.flag'), 'done'); sandboxUp = false; } } };
    r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/l', sha: shaL, at: 7 }], sleep: linky }));
    assert.equal(r, `${closes ? 'done' : 'link: link in out: "result.json"'}: redemptor/l ${shaL.slice(0, 12)} FAIL`);
    assert.ok(posted[0].includes('run: FAIL (link in out: "result.json"') && !posted[0].includes('selftest-all: 9 PASS'), posted[0]);
    assert.equal(sandboxUp, false); assert.ok(![...files.keys()].some(below(run(shaL))), 'run folder deleted, link included');
  }
  // result.json that is not a plain file within the cap: refused, nothing parsed
  clock += 61 * MIN; posted.length = 0; ticks = 0; const shaB = '2'.repeat(40);
  r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/big', sha: shaB, at: 8 }], sleep: finishes(shaB, { ...good, sha: shaB, failing: ['x'.repeat(70000)] }, 1) }));
  assert.equal(r, 'done: redemptor/big 222222222222 FAIL'); assert.ok(posted[0].includes('result.json refused: too big'), posted[0]);
  // a green result with an EA build failure is FAIL
  clock += 61 * MIN; posted.length = 0; ticks = 0; const shaE = '6'.repeat(40);
  r = await tick(mkEnv({ heads: () => [{ branch: 'redemptor/ea', sha: shaE, at: 6 }], sleep: finishes(shaE, { ...good, sha: shaE, ea: { verdict: 'FAIL' } }, 1) }));
  assert.equal(r, 'done: redemptor/ea 666666666666 FAIL');
  // a failed post stays pending and goes out on the next tick
  clock += 61 * MIN; const sha7 = '7'.repeat(40); ticks = 0; let ok = false; posted.length = 0;
  const post: Post = async (_a, _b, body) => { posted.push(body); return { ok, status: ok ? 201 : 502 }; };
  await tick(mkEnv({ heads: () => [{ branch: 'redemptor/g', sha: sha7, at: 7 }], post, sleep: async ms => { clock += ms; if (sandboxUp && ++ticks === 2) sandboxUp = false; } }));
  assert.equal(stateNow().pending.length, 1); ok = true;
  await tick(mkEnv({ heads: () => [{ branch: 'redemptor/g', sha: sha7, at: 7 }], post }));
  assert.equal(stateNow().pending.length, 0); assert.equal(posted.length, 2);
  // the Sandbox never comes up: no comment until the third try
  const sha8 = '9'.repeat(40), h8 = () => [{ branch: 'redemptor/n', sha: sha8, at: 9 }], dead = { start: () => {}, running: () => false, stop: () => {} };
  for (let i = 1; i <= 3; i++) {
    clock += 61 * MIN; posted.length = 0;
    assert.equal(await tick(mkEnv({ heads: h8, launcher: dead })), 'no-start: 999999999999 retried later, no comment');
    assert.equal(posted.length, i === 3 ? 1 : 0, `try ${i}`);
  }
  assert.ok(posted[0].includes('Windows Sandbox did not start (3 tries)'));
  // the launcher task never takes the job (desktop user signed out): the job waits, no try and no start counted, no comment
  const sha9 = '0123456789ab'.padEnd(40, '0'), away = { start: () => {}, running: () => false, stop: () => {}, picked: () => false };
  clock += 61 * MIN; posted.length = 0;
  for (let i = 0; i < 4; i++) assert.equal(await tick(mkEnv({ heads: () => [{ branch: 'duet/x', sha: sha9, at: 10 }], launcher: away })), 'waiting: launcher task did not take the job (desktop user not signed in?); 0123456789ab queued, no comment');
  assert.equal(posted.length, 0); assert.equal(stateNow().infra[sha9] ?? 0, 0); assert.ok(!stateNow().done[sha9]);
  // jobLauncher: job.json holds the sha only, stale status/stop removed, status of another sha ignored, stop waits for the launcher
  { const jf = new Map<string, string>(), L = join(CI, 'launch'); let ran = 0;
    const jfs = { ...fakeFs, exists: (p: string) => jf.has(p), read: (p: string) => jf.get(p) ?? null, write: (p: string, t: string) => { jf.set(p, t); }, rm: (p: string) => { jf.delete(p); }, mkdir: () => {} } as Fs;
    jf.set(join(L, 'stop'), 'x'); jf.set(join(L, 'status.json'), JSON.stringify({ sha: sha2, state: 'running' }));
    const jl = jobLauncher(CI, jfs, () => { ran++; return { code: 0, out: '' }; }, () => {}, () => { jf.set(join(L, 'status.json'), JSON.stringify({ sha, state: 'done' })); });
    jl.start(sha); assert.deepEqual([JSON.parse(jf.get(join(L, 'job.json'))!), ran, jf.has(join(L, 'stop')), jl.picked!()], [{ sha }, 1, false, false]);
    jf.set(join(L, 'status.json'), JSON.stringify({ sha: sha2, state: 'running' })); assert.equal(jl.running(), false, 'other sha');
    jf.set(join(L, 'status.json'), JSON.stringify({ sha, state: 'running' })); assert.ok(jl.running() && jl.picked!());
    jl.stop(); assert.ok(jf.has(join(L, 'stop')) && !jf.has(join(L, 'job.json')) && !jl.running());
    assert.throws(() => jl.start('../x'), /bad sha/); }
  // the dry run starts nothing, writes nothing, posts nothing
  const before = [...files.keys()]; started.length = 0; posted.length = 0; log.length = 0;
  r = await tick(mkEnv({ dry: true, heads: () => [{ branch: 'redemptor/h', sha: '8'.repeat(40), at: 8 }] }));
  assert.equal(r, 'dry: would build redemptor/h 888888888888'); assert.equal(started.length, 0); assert.equal(posted.length, 0);
  assert.deepEqual([...files.keys()], before); assert.ok(log.some(l => l.includes('<Networking>Disable</Networking>')));
  // a PASS build whose commit carries ci/test-request.json: staged in pending/, PR note queued, toast sent, nothing enqueued
  const shaN = '1e2d3c4b5a'.padEnd(40, '0'), reqBody = JSON.stringify({ jobs: [{ id: 'j1', asi: 'tested', save: 'menu', timeoutMin: 20, run: { repro: 'r-one' } }] }), toasts: string[] = [];
  files.set(join(R, 'tools', 'harness', 'repros.json'), '[{"id":"r-one"}]');
  const reqRun = (withFile: boolean): TickEnv['run'] => (cmd, args) => {
    ranGit.push([cmd, ...args]);
    if (args.includes('cat-file')) return withFile ? { code: 0, out: `${reqBody.length}\n` } : { code: 128, out: 'fatal' };
    if (args.includes('show')) return { code: 0, out: reqBody };
    if (args.includes('log')) return { code: 0, out: 'Redemptor\n' };
    return { code: 0, out: args.includes('ls-tree') ? ls + rec('tools/ci/ci-common.ts') : '' };
  };
  const launcher9 = { start: (f: string) => { started.push(f); sandboxUp = true; }, running: () => sandboxUp, stop: () => { sandboxUp = false; }, notify: (t: string) => { toasts.push(t); } };
  const before9 = posted.length;
  r = await tick(mkEnv({ run: reqRun(false), launcher: launcher9, heads: () => [{ branch: 'redemptor/n', sha: shaN, at: 9 }], sleep: finishes(shaN, { ...good, sha: shaN }, ++ticks + 2) }));
  assert.equal(r, 'done: redemptor/n 1e2d3c4b5a00 PASS'); assert.equal(toasts.length, 0); assert.equal(posted.length, before9 + 1, 'no request file: no staging note');
  const shaM = '2f3e4d5c6b'.padEnd(40, '0');
  r = await tick(mkEnv({ run: reqRun(true), launcher: launcher9, heads: () => [{ branch: 'redemptor/m', sha: shaM, at: 9 }], sleep: finishes(shaM, { ...good, sha: shaM }, ++ticks + 2) }));
  assert.equal(r, 'done: redemptor/m 2f3e4d5c6b00 PASS');
  assert.ok(files.has(join(CI, 'test-requests', 'pending', `redemptor-m-${'2f3e4d5c6b00'}.json`)), 'staged in pending');
  assert.ok(posted.slice(before9 + 1).some(b => b.includes('Test request staged') && b.includes("Waiting for Rodney's OK")));
  assert.deepEqual(toasts, ['TS3 CI (unnamed): test request from redemptor/m @2f3e4d5c waiting for your OK (20 min)']);
  assert.ok(![...files.keys()].some(k => k.includes('approved')) && !ranGit.some(c => c.includes('idle-watchdog.ts')), 'nothing enqueued');
  // multi-host (docs/1022 §11): prefixes, host name in comments, claim retry, claim lost, timeout release
  {
    clock += 2 * 3600e3;   // out of the rate window
    const shaZ = '5a6b7c8d9e'.padEnd(40, '0');
    r = await tick(mkEnv({ dry: true, cfg: { ...cfg, host: 'lenovo', prefixes: ['duet/**'] }, heads: () => [{ branch: 'redemptor/q', sha: '7'.repeat(40), at: 1 }, { branch: 'duet/z', sha: shaZ, at: 2 }] }));
    assert.equal(r, 'dry: would build duet/z 5a6b7c8d9e00', 'a duet-only host skips redemptor heads');
    r = await tick(mkEnv({ dry: true, cfg: { ...cfg, host: 'alienware', prefixes: ['redemptor/**'] }, heads: () => [{ branch: 'duet/z', sha: shaZ, at: 2 }] }));
    assert.match(r, /^idle: 0 redemptor head/, 'a redemptor-only host never builds duet heads');
    log.length = 0;
    r = await tick(mkEnv({ dry: true, heads: () => [{ branch: 'duet/z', sha: shaZ, at: 2 }] })); assert.match(r, /^dry: would build duet\/z/, 'no prefixes key: every prefix, as before');
    assert.ok(log.some(l => l.startsWith('WARN: config has no "prefixes"')) && log.some(l => l.startsWith('WARN: config has no "host"')), 'old config warns');
    const shaR = '4a5b6c7d8e'.padEnd(40, '0'), shaS = '6b7c8d9e0f'.padEnd(40, '0'), seen: string[] = [], rels: string[] = [];
    const cfgH = { ...cfg, host: 'alienware', prefixes: ['redemptor/**'], requestTimeoutHours: 24 };
    let verdict: 'won' | 'lost' | 'error' = 'error';
    const claimFn: TickEnv['claim'] = async id => (seen.push(id), verdict), relFn: TickEnv['release'] = async id => (rels.push(id), true);
    const base = (sh: string, br: string, over: Partial<TickEnv> = {}) => mkEnv({ cfg: cfgH, claim: claimFn, release: relFn, run: reqRun(true), launcher: launcher9, heads: () => [{ branch: br, sha: sh, at: 10 }], ...over });
    const pfR = join(CI, 'test-requests', 'pending', `redemptor-r-${shaR.slice(0, 12)}.json`);
    const p0 = posted.length;
    r = await tick(base(shaR, 'redemptor/r', { sleep: finishes(shaR, { ...good, sha: shaR }, ++ticks + 2) }));
    assert.equal(r, 'done: redemptor/r 4a5b6c7d8e00 PASS'); assert.ok(posted[p0].includes('**From alienware build**'), 'build comment names the host');
    assert.ok(!files.has(pfR) && stateNow().reqRetry[shaR]?.tries === 0, 'claim API failure: nothing staged, retry queued');
    verdict = 'won'; r = await tick(base(shaR, 'redemptor/r'));
    assert.match(r, /^idle/); assert.ok(files.has(pfR), 'retry staged it'); assert.deepEqual(stateNow().reqRetry, {});
    r = await tick(base(shaR, 'redemptor/r'));   // flushes the staged note
    assert.ok(posted.some(b => b.includes('staged on host `alienware`')));
    verdict = 'lost'; const pfS = join(CI, 'test-requests', 'pending', `redemptor-s-${shaS.slice(0, 12)}.json`), p1 = posted.length;
    await tick(base(shaS, 'redemptor/s', { sleep: finishes(shaS, { ...good, sha: shaS }, ++ticks + 2) }));
    assert.ok(!files.has(pfS) && !stateNow().reqRetry[shaS], 'claim lost: not staged, no retry'); assert.ok(!posted.slice(p1 + 1).some(b => b.includes('Test request')), 'a loser posts nothing about it');
    // 25 h later, never approved: released, rejected, noted
    clock += 25 * 3600e3; r = await tick(base(shaR, 'redemptor/r'));
    assert.ok(rels.includes(`redemptor-r-${shaR.slice(0, 12)}`), "released"); assert.ok(!files.has(pfR) && files.has(join(CI, 'test-requests', 'rejected', `redemptor-r-${shaR.slice(0, 12)}.json`)));
    await tick(base(shaR, 'redemptor/r')); assert.ok(posted.some(b => b.includes('timed out on host `alienware`')));
  }
  // cleanup refuses anything outside probe-out/ci/runs
  assert.throws(() => cleanup(mkEnv(), join(R, 'probe-out', 'queue')), /refusing/);
  assert.throws(() => cleanup(mkEnv(), join(CI, 'runs')), /refusing/);
  console.log('mod-poller self-check ok');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, 'dry-run': { type: 'boolean' }, config: { type: 'string' }, local: { type: 'string' } } });
  if (values['self-check']) await selfCheck();
  else if (values['dry-run'] || positionals[0] === 'tick') {
    const paths = realPaths();
    const e = await realEnv(!!values['dry-run'], values.config ?? join(paths.ciDir, 'config.json'), paths, values.local);
    if (!values['dry-run'] && process.platform !== 'win32') { console.error('tick runs on Windows only; use --dry-run'); process.exit(3); }
    console.log(await tick(e));
  } else if (positionals[0] === 'status') {
    const CI_DIR = realPaths().ciDir;
    const st = loadState(realFs.read(join(CI_DIR, 'state.json')));
    console.log(`off: ${existsSync(join(CI_DIR, 'off')) ? 'yes' : 'no'}; done: ${Object.keys(st.done).length}; pending comments: ${st.pending.length}; starts last hour: ${st.starts.filter(t => Date.now() - t < 60 * MIN).length}`);
    for (const [s, d] of Object.entries(st.done).slice(-10)) console.log(`  ${s.slice(0, 12)} ${d.branch} ${d.verdict} ${new Date(d.at).toISOString().slice(0, 16)}Z`);
  } else console.log('usage: node tools/ci/mod-poller.ts tick | --dry-run | status | --self-check');
}

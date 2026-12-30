// R7 Sandbox launcher (docs/1022 §9b). The Store Windows Sandbox cannot start from the CI user's batch logon (its server crashes in
// session 0), so the poller (CI user) hands each run to this fixed launcher, registered once as the desktop user ("run only when
// user is logged on", trigger at logon + on demand; the CI user may start it). It takes nothing from the CI user but a sha:
//   <ciDir>\launch\job.json   {"sha": "<40 hex>"}  (written by mod-poller.ts; any other key, a link or a big file is refused)
// Everything else comes from its own config (C:\ts3ci\launcher.json: writable by admins only) and its own install folder:
// the maps (mod-poller sandboxMaps + mapsProblem), the .wsb XML, and the check that stage\run.cmd and stage\sandbox-run.ts are
// byte-equal to the fixed run.cmd for that sha and to the installed sandbox-run.ts. Then: `wsb list` must be empty, `wsb start`,
// `wsb exec -r System` (headless, no window), `wsb stop` on every path (stop file from the poller, timeout, error).
// Writes only <ciDir>\launch\status.json ({sha, state: picked|running|done|refused, why?, code?}) by temp file + rename, never
// through a link. The CI user owns <ciDir>, so every path the launcher touches is lstat'ed first.
//   node tools/ci/sandbox-launcher.ts run --config C:\ts3ci\launcher.json     one job if job.json is there (the task action)
//   node tools/ci/sandbox-launcher.ts --self-check
// mutant: ["extra job key accepted", "if (keys.length !== 1 || keys[0] !== 'sha')", "if (false)"]
// mutant: ["job sha unchecked", "if (!SHA.test(o.sha))", "if (false)"]
// mutant: ["run dir link accepted", "if (kind(d) !== 'dir')", "if (false)"]
// mutant: ["foreign run.cmd accepted", "if (read(join(stage, 'run.cmd')) !== runCmd(sha))", "if (false)"]
// mutant: ["foreign sandbox-run.ts accepted", "if (read(join(stage, 'sandbox-run.ts')) !== e.selfRunTs)", "if (false)"]
// mutant: ["running Sandbox ignored", "if (GUID.test(l.out))", "if (false)"]
// mutant: ["no stop after exec", "e.wsb(['stop', '--id', id]);", ""]
// mutant: ["notify extra key accepted", "Object.keys(o).length !== 1 || typeof o.text", "typeof o.text"]
// mutant: ["notify text unchecked", "|| !toastOk(o.text)", ""]
// mutant: ["notify not removed", "e.rmNotify?.();", ""]
// mutant: ["stop file ignored", "if (e.exists(join(L, 'stop')))", "if (false)"]
import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { closeSync, existsSync, fstatSync, lstatSync, openSync, readFileSync, readSync, renameSync, unlinkSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { parseArgs } from 'node:util';
import { absPathOk, SHA } from './ci-common.ts';
import { mapsProblem, runCmd, sandboxMaps, wsbXml } from './mod-poller.ts';
import { showToast, toastOk } from './test-request.ts';

export type LauncherCfg = { ciDir: string; toolsDir: string; steamRefDir: string; eaRefDir?: string; tokenFile: string; memoryMB: number; timeoutMin: number };
export function parseLauncherCfg(text: string, platform = process.platform): LauncherCfg {
  const o = JSON.parse(text), allowed = ['ciDir', 'toolsDir', 'steamRefDir', 'eaRefDir', 'tokenFile', 'memoryMB', 'timeoutMin'];
  const extra = Object.keys(o).filter(k => !allowed.includes(k)); if (extra.length) throw new Error(`unknown keys: ${extra.join(', ')}`);
  for (const k of ['ciDir', 'toolsDir', 'steamRefDir', 'tokenFile', ...(o.eaRefDir === undefined ? [] : ['eaRefDir'])]) if (typeof o[k] !== 'string' || !absPathOk(o[k], platform)) throw new Error(`bad ${k}`);
  const n = (v: unknown, d: number, lo: number, hi: number) => v === undefined ? d : Number.isInteger(v) && (v as number) >= lo && (v as number) <= hi ? v as number : (() => { throw new Error('bad number'); })();
  return { ciDir: o.ciDir, toolsDir: o.toolsDir, steamRefDir: o.steamRefDir, eaRefDir: o.eaRefDir, tokenFile: o.tokenFile, memoryMB: n(o.memoryMB, 8192, 2048, 32768), timeoutMin: n(o.timeoutMin, 30, 5, 180) };
}

export type Kind = 'dir' | 'file' | 'link' | 'other' | 'missing';
export type LEnv = {
  cfg: LauncherCfg; selfRunTs: string;
  kind: (p: string) => Kind;                     // lstat, never follows
  read: (p: string) => string | null;            // a plain file (kind 'file', one link) of <= 64 KB, else null
  exists: (p: string) => boolean;
  status: (o: object) => void;                   // temp + rename into launch\status.json
  rmJob: () => void;
  rmNotify?: () => void; toast?: (text: string) => string;   // desktop toast for a staged test request (docs/1022 §10)
  wsb: (args: string[]) => { code: number; out: string };
  exec: (id: string) => { done: () => number | null; kill: () => void };   // wsb exec ... -r System, async
  sleep: (ms: number) => Promise<void>; now: () => number; log: (s: string) => void;
};
export const GUID = /[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}/;
export const EXEC_CMD = 'cmd.exe /d /c C:\\ci\\stage\\run.cmd';

// the job: a sha and nothing else; the run folder is derived, every part of it a plain folder (no junction to elsewhere)
export function checkJob(e: Pick<LEnv, 'cfg' | 'kind' | 'read' | 'selfRunTs'>): { sha: string; dir: string } | { why: string } {
  const { kind, read } = e, L = join(e.cfg.ciDir, 'launch');
  if (kind(e.cfg.ciDir) !== 'dir' || kind(L) !== 'dir') return { why: 'ciDir or launch folder is not a plain folder' };
  const text = read(join(L, 'job.json')); if (text === null) return { why: 'no job (or job.json not a plain small file)' };
  let o: any; try { o = JSON.parse(text); } catch { return { why: 'job.json is not JSON' }; }
  const keys = o && typeof o === 'object' && !Array.isArray(o) ? Object.keys(o) : [];
  if (keys.length !== 1 || keys[0] !== 'sha') return { why: 'job.json must hold exactly {"sha"}' };
  if (!SHA.test(o.sha)) return { why: 'bad sha' };
  const sha: string = o.sha, dir = join(e.cfg.ciDir, 'runs', sha.slice(0, 12)), stage = join(dir, 'stage');
  for (const d of [join(e.cfg.ciDir, 'runs'), dir, join(dir, 'src'), join(dir, 'out'), stage]) if (kind(d) !== 'dir') return { why: `not a plain folder: ${d}` };
  if (read(join(stage, 'run.cmd')) !== runCmd(sha)) return { why: 'stage\\run.cmd is not the fixed run.cmd' };
  if (read(join(stage, 'sandbox-run.ts')) !== e.selfRunTs) return { why: 'stage\\sandbox-run.ts is not the installed one' };
  return { sha, dir };
}

// launch\notify.json: {"text"} and nothing else, plain ASCII (test-request.ts toastOk); shown once, then removed whatever it held
export function takeNotify(e: Pick<LEnv, 'cfg' | 'kind' | 'read' | 'rmNotify' | 'toast' | 'log'>): string | null {
  const f = join(e.cfg.ciDir, 'launch', 'notify.json');
  if (e.kind(f) === 'missing' || !e.toast) return null;
  const text = e.kind(e.cfg.ciDir) === 'dir' && e.kind(join(e.cfg.ciDir, 'launch')) === 'dir' ? e.read(f) : null;
  e.rmNotify?.();
  let o: any; try { o = JSON.parse(text ?? ''); } catch { return 'notify refused: not JSON'; }
  if (!o || typeof o !== 'object' || Object.keys(o).length !== 1 || typeof o.text !== 'string' || !toastOk(o.text)) return 'notify refused: must be {"text"} of plain printable ASCII';
  return e.toast(o.text);
}

export async function launch(e: LEnv): Promise<string> {
  const L = join(e.cfg.ciDir, 'launch'), note = takeNotify(e);
  if (note) e.log(note);
  const j = checkJob(e);
  if ('why' in j) { if (e.exists(join(L, 'job.json'))) { e.status({ sha: '', state: 'refused', why: j.why }); e.rmJob(); } return `refused: ${j.why}`; }
  const { sha, dir } = j, say = (state: string, x: object = {}) => e.status({ sha, state, ...x });
  say('picked');
  const maps = sandboxMaps({ src: join(dir, 'src'), out: join(dir, 'out'), stage: join(dir, 'stage'), tools: e.cfg.toolsDir, steamRef: e.cfg.steamRefDir, eaRef: e.cfg.eaRefDir });
  const mp = mapsProblem(maps, e.cfg.tokenFile, e.cfg.ciDir);
  const fail = (why: string) => { say('refused', { why }); e.rmJob(); return `refused: ${why}`; };
  if (mp) return fail(mp);
  const l = e.wsb(['list']);
  if (l.code) return fail(`wsb list failed (${l.code})`);
  if (GUID.test(l.out)) return fail('a Windows Sandbox already runs');
  const s = e.wsb(['start', '--config', wsbXml(maps, e.cfg.memoryMB).replace(/\r?\n\s*/g, '')]);
  const id = GUID.exec(s.out)?.[0];
  if (s.code || !id) return fail(`wsb start failed (${s.code}): ${s.out.trim().slice(0, 200)}`);
  say('running', { id });
  let how = 'done', code: number | null = null;
  try {
    const x = e.exec(id), t0 = e.now();
    for (;;) {
      code = x.done(); if (code !== null) break;
      const n2 = takeNotify(e); if (n2) e.log(n2);   // a request staged while this build runs
      if (e.exists(join(L, 'stop'))) { how = 'stopped'; x.kill(); break; }
      if (e.now() - t0 > (e.cfg.timeoutMin + 5) * 60000) { how = 'timeout'; x.kill(); break; }
      await e.sleep(3000);
    }
  } finally { e.wsb(['stop', '--id', id]); }
  say('done', { how, code }); e.rmJob();
  return `${how}: ${sha.slice(0, 12)} exit ${code}`;
}

// ---------- real environment (the desktop user) ----------
const WSB = join(process.env.LOCALAPPDATA ?? 'C:\\missing', 'Microsoft', 'WindowsApps', 'wsb.exe');
const kindReal = (p: string): Kind => { try { const l = lstatSync(p); return l.isSymbolicLink() ? 'link' : l.isDirectory() ? 'dir' : l.isFile() ? 'file' : 'other'; } catch { return 'missing'; } };
function readSmall(p: string): string | null {
  let fd: number | undefined;
  try {
    const l = lstatSync(p); if (l.isSymbolicLink() || !l.isFile() || l.nlink > 1 || l.size > 65536) return null;
    fd = openSync(p, 'r'); const f = fstatSync(fd); if (f.ino !== l.ino || f.size > 65536) return null;
    const b = Buffer.alloc(65537), n = readSync(fd, b, 0, 65537, 0); return n > 65536 ? null : b.subarray(0, n).toString('utf8');
  } catch { return null; } finally { if (fd !== undefined) closeSync(fd); }
}
function realEnv(cfg: LauncherCfg): LEnv {
  const L = join(cfg.ciDir, 'launch');
  const run = (args: string[]) => { try { return { code: 0, out: execFileSync(WSB, args, { encoding: 'utf8', windowsHide: true, timeout: 180000 }) }; } catch (x: any) { return { code: x.status ?? 1, out: `${x.stdout ?? ''}${x.stderr ?? ''}${x.message ?? ''}` }; } };
  return {
    cfg, selfRunTs: readFileSync(join(import.meta.dirname, 'sandbox-run.ts'), 'utf8'), kind: kindReal, read: readSmall, exists: existsSync,
    status: o => {
      if (kindReal(L) !== 'dir') return;   // never write through a link the CI user left
      const tmp = join(L, `status.${process.pid}.tmp`);
      if (kindReal(tmp) !== 'missing') unlinkSync(tmp);
      writeFileSync(tmp, JSON.stringify({ ...o, at: new Date().toISOString() }), { flag: 'wx' });   // O_EXCL: no link followed
      renameSync(tmp, join(L, 'status.json'));                                                     // replaces a link, never its target
    },
    rmJob: () => { const f = join(L, 'job.json'); if (kindReal(f) !== 'missing') unlinkSync(f); },
    rmNotify: () => { const f = join(L, 'notify.json'); if (kindReal(f) !== 'missing') unlinkSync(f); },
    toast: text => showToast(text, (cmd, args, o) => { try { execFileSync(cmd, args, { windowsHide: true, timeout: 30000, env: { ...process.env, ...o?.env }, stdio: 'ignore' }); return { code: 0, out: '' }; } catch (x: any) { return { code: x.status ?? 1, out: '' }; } }, false),
    wsb: run,
    exec: id => {
      let code: number | null = null;
      const c = spawn(WSB, ['exec', '--id', id, '-c', EXEC_CMD, '-r', 'System'], { windowsHide: true, stdio: 'ignore' });
      c.on('exit', n => { code = n ?? 1; }); c.on('error', () => { code = 1; });
      return { done: () => code, kill: () => { try { c.kill(); } catch { /* gone */ } } };
    },
    sleep: ms => new Promise(r => setTimeout(r, ms)), now: () => Date.now(),
    log: s => console.log(`${new Date().toISOString().slice(0, 19)}Z ${s}`),
  };
}

// ---------- self-check ----------
export async function selfCheck(): Promise<void> {
  const CI = 'C:\\ts3\\probe-out\\ci', sha = 'a'.repeat(40), RUN = join(CI, 'runs', sha.slice(0, 12)), RTS = '// sandbox-run\n';
  const cfg = parseLauncherCfg(JSON.stringify({ ciDir: CI, toolsDir: 'C:\\ts3ci\\tools', steamRefDir: 'C:\\ref\\steam', tokenFile: 'C:\\ts3ci\\secret\\token.dpapi' }), 'win32');
  assert.deepEqual([cfg.memoryMB, cfg.timeoutMin], [8192, 30]);
  assert.throws(() => parseLauncherCfg(JSON.stringify({ ...cfg, extra: 1 }), 'win32'), /unknown keys/);
  assert.throws(() => parseLauncherCfg(JSON.stringify({ ...cfg, ciDir: 'C:\\a&b' }), 'win32'), /bad ciDir/);
  const mk = (over: Partial<LEnv> = {}, files: Record<string, string> = {}, kinds: Record<string, Kind> = {}) => {
    const f: Record<string, string> = { [join(CI, 'launch', 'job.json')]: JSON.stringify({ sha }), [join(RUN, 'stage', 'run.cmd')]: runCmd(sha), [join(RUN, 'stage', 'sandbox-run.ts')]: RTS, ...files };
    const dirs = new Set([CI, join(CI, 'launch'), join(CI, 'runs'), RUN, join(RUN, 'src'), join(RUN, 'out'), join(RUN, 'stage')]);
    const st: any[] = [], calls: string[][] = [];
    const e: LEnv = {
      cfg, selfRunTs: RTS, kind: p => kinds[p] ?? (dirs.has(p) ? 'dir' : p in f ? 'file' : 'missing'), read: p => (kinds[p] ?? 'file') === 'file' ? f[p] ?? null : null,
      exists: p => p in f, status: o => st.push(o), rmJob: () => { delete f[join(CI, 'launch', 'job.json')]; },
      wsb: a => { calls.push(a); return a[0] === 'start' ? { code: 0, out: 'Windows Sandbox environment started successfully:\nId: 6b06f4a7-1090-4ce0-bdcb-316f521e578a\n' } : { code: 0, out: '' }; },
      exec: () => { let n = 0; return { done: () => (++n >= 2 ? 0 : null), kill: () => {} }; },
      sleep: async () => {}, now: () => 0, log: () => {}, ...over,
    };
    return { e, st, calls, f };
  };
  const ok = mk(); assert.deepEqual(checkJob(ok.e), { sha, dir: RUN });
  // manifest validation: only {"sha"}, a real sha, plain folders, the fixed run.cmd and the installed sandbox-run.ts
  const J = join(CI, 'launch', 'job.json');
  for (const [files, kinds, why] of [
    [{ [J]: JSON.stringify({ sha, cmd: 'calc' }) }, {}, /exactly/], [{ [J]: JSON.stringify({ sha: '../../x' }) }, {}, /bad sha/], [{ [J]: '[1]' }, {}, /exactly/],
    [{ [J]: 'not json' }, {}, /not JSON/], [{}, { [J]: 'link' }, /no job/], [{}, { [join(RUN, 'out')]: 'link' }, /not a plain folder/],
    [{}, { [join(CI, 'launch')]: 'link' }, /launch folder/], [{}, { [join(CI, 'runs')]: 'link' }, /not a plain folder/],
    [{ [join(RUN, 'stage', 'run.cmd')]: runCmd(sha) + 'del /q C:\\x\r\n' }, {}, /fixed run.cmd/], [{ [join(RUN, 'stage', 'sandbox-run.ts')]: 'evil' }, {}, /installed one/],
  ] as [Record<string, string>, Record<string, Kind>, RegExp][]) {
    const c = mk({}, files, kinds), w = checkJob(c.e);
    assert.ok('why' in w && why.test(w.why), `${JSON.stringify(files).slice(0, 80)} ${JSON.stringify(kinds)} -> ${JSON.stringify(w)}`);
    assert.match(await launch(c.e), /^refused/); assert.equal(c.calls.length, 0, 'no wsb call on a refused job');
  }
  // happy path: list, start, exec, stop; status picked -> running -> done; job removed
  let r = await launch(ok.e);
  assert.equal(r, 'done: aaaaaaaaaaaa exit 0');
  assert.deepEqual(ok.calls.map(c => c[0]), ['list', 'start', 'stop']); assert.deepEqual(ok.calls[2], ['stop', '--id', '6b06f4a7-1090-4ce0-bdcb-316f521e578a']);
  assert.ok(!ok.calls[1][2].includes('\n') && ok.calls[1][2].includes('<Networking>Disable</Networking>'), 'one-line XML, no network');
  assert.deepEqual(ok.st.map(s => s.state), ['picked', 'running', 'done']); assert.ok(!(J in ok.f));
  // a Sandbox already runs: refused before start
  const busy = mk({ wsb: a => (busy.calls.push(a), { code: 0, out: a[0] === 'list' ? '6b06f4a7-1090-4ce0-bdcb-316f521e578a\n' : '' }) });
  assert.equal(await launch(busy.e), 'refused: a Windows Sandbox already runs'); assert.deepEqual(busy.calls.map(c => c[0]), ['list']);
  // stop file from the poller: exec killed, Sandbox stopped; a throwing exec still stops it
  let killed = false;
  const stp = mk({ exec: () => ({ done: () => null, kill: () => { killed = true; } }) }, { [join(CI, 'launch', 'stop')]: 'stop' });
  assert.equal(await launch(stp.e), 'stopped: aaaaaaaaaaaa exit null'); assert.ok(killed && stp.calls.at(-1)![0] === 'stop');
  const thr = mk({ exec: () => { throw new Error('boom'); } });
  await assert.rejects(launch(thr.e), /boom/); assert.equal(thr.calls.at(-1)![0], 'stop');
  // notify.json: exactly {"text"}, plain ASCII, removed once, never reaches a Sandbox call
  const NF = join(CI, 'launch', 'notify.json'), shown: string[] = [];
  const nv = (text: string | undefined, kinds: Record<string, Kind> = {}) => { const c = mk({ toast: t => (shown.push(t), 'shown'), rmNotify: () => {} }, text === undefined ? {} : { [NF]: text }, kinds); return { c, r: takeNotify(c.e) }; };
  assert.equal(nv(JSON.stringify({ text: 'TS3 CI: test request from redemptor/x @aaaaaaaa waiting for your OK (30 min)' })).r, 'shown'); assert.equal(shown.length, 1);
  for (const bad of [JSON.stringify({ text: 'x', cmd: 'calc' }), JSON.stringify({ text: 'say "hi" & calc' }), JSON.stringify({ text: 'a'.repeat(300) }), JSON.stringify([1]), 'nope', JSON.stringify({ text: 5 })]) assert.match(nv(bad).r ?? '', /^notify refused/, bad.slice(0, 30));
  assert.equal(shown.length, 1, 'refused text never shown'); assert.equal(nv(undefined).r, null); assert.match(nv(JSON.stringify({ text: 'ok' }), { [NF]: 'link' }).r ?? '', /refused/);
  let dnf: Record<string, string> = {}; const dn = mk({ toast: t => (shown.push(t), 'shown'), rmNotify: () => { delete dnf[NF]; } }, { [NF]: JSON.stringify({ text: 'TS3 CI: x' }) }); dnf = dn.f; await launch(dn.e); assert.equal(shown.length, 2, 'launch shows a pending toast'); assert.equal(dn.calls.some(c => c[0] === 'start'), true);
  console.log('sandbox-launcher self-check ok');
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, config: { type: 'string' } } });
  if (values['self-check']) await selfCheck();
  else if (positionals[0] === 'run' && values.config) {
    if (process.platform !== 'win32') { console.error('Windows only'); process.exit(3); }
    const e = realEnv(parseLauncherCfg(readFileSync(values.config, 'utf8')));
    e.log(await launch(e).catch(x => `error: ${x.message}`));
  } else console.log('usage: node tools/ci/sandbox-launcher.ts run --config <launcher.json> | --self-check');
}

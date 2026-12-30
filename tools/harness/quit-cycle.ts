// Quit-to-desktop repro (diag/quit-finalizer-crash, player twopointjj 2026-11-14): on the loaded save, play N minutes (autopilot
// clears dialogs), save under a new name, quit to desktop (ts3agent quit_game: GameStates.TransitionToGameStateQuitNoCheck), wait
// for TS3W.exe to exit and judge the exit from ts3native.log written since the quit: an access violation in game code or ntdll,
// or a [QuitDiag] "quitdiag crash" line, or an Apex / EA crash report written since the quit = "FAIL: game died at quit"; still running after --exit-s = "FAIL: quit hang".
// Before the quit it writes /memory and /native to $TS3_AFTERRUN_FILE (queue.ts quitsGame jobs read their "after" numbers there).
// Run by queue.ts as run.script (job quitsGame: true; the game is gone at the end by design).
//   node tools/harness/quit-cycle.ts [--minutes 2] [--save-name QuitCrash-x] [--exit-s 120] [--port 47891] [--patches '{"quitsimreset":true}'] [--reset-sim]
//     [--record <file>] writes the Sim ids before the save and the reset Sim; [--expect <file>] in the job that loads that save
//     checks them first: right file loaded, no id missing or doubled, the reset Sim still there. Paths: from the repo root.
//   node tools/harness/quit-cycle.ts --self-check
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import assert from 'node:assert/strict';
import { BIN, gameRunning } from './game-exe.ts';
import { saveAndCheck } from './save-written.ts';

// a crash line of ts3native's [Crash] Log=1 handler: an AV (or wild call) at a TS3W.exe code address or inside ntdll
// (the player crash: "exception C0000005 at 0x77xxxxxx (ntdll.dll+0x40185)"), or [QuitDiag]'s crash line
export const CRASH_RE = /^exception (C0000005|C000001D|C0000096) at 0x00(?:[4-9A-E][0-9A-F]{5}|F[0-8][0-9A-F]{4})\b|^exception C0000005 at 0x[0-9A-F]{8} \(ntdll\.dll\+|^  quitdiag crash: /;
export const QD_RE = /^quitdiag: |^  quitdiag /;

// crash reports written after the quit (Apex's ApexRadiance_Crash.txt, EA's xcpt): their exception line counts as a crash line,
// since a wild call (player report 11-27: EIP A8EAB8A2 in EA's TriggerService teardown) is outside CRASH_RE's ranges
export const CRASH_FILE_RE = /^(ApexRadiance_Crash\.txt|xcpt .*\.txt)$/i;
const firstException = (t: string) => { const ls = t.split(/\r?\n/); return (ls.find(l => /exception/i.test(l)) ?? ls[0] ?? '').trim().slice(0, 200); };
export function freshCrashFiles(dirs: string[], since: number): string[] {
  return dirs.filter(d => existsSync(d)).flatMap(d => readdirSync(d).filter(n => CRASH_FILE_RE.test(n)).map(n => join(d, n)))
    .filter(p => statSync(p).mtimeMs >= since).map(p => `${basename(p)}: ${firstException(readFileSync(p, 'latin1'))}`);
}

export function judgeExit(logSince: string, exited: boolean, exitS: number, crashFiles: string[] = []): string[] {
  const lines = logSince.split(/\r?\n/);
  const crash = [...lines.filter(l => CRASH_RE.test(l)), ...crashFiles];
  const qd = lines.filter(l => QD_RE.test(l));
  const out = [`quit timeline: ${qd.filter(l => l.startsWith('quitdiag: ')).length} quitdiag lines`];
  if (crash.length) out.push(`FAIL: game died at quit: ${crash[0].trim().slice(0, 300)}`, ...qd.filter(l => /crash|BAD/.test(l)).slice(0, 12).map(l => `  ${l.trim().slice(0, 400)}`));
  else if (!exited) out.push(`FAIL: quit hang: ${'TS3W'} still running ${exitS} s after quit_game`);
  else out.push('PASS: quit to desktop, no crash line');
  return out;
}

export type CensusRecord = { save: string; ids: string[]; reset: string };
export const RESET_RE = /quit_game reset_sim: done \w+ id ([1-9]\d*)/;

// the loaded save against what the recording job saw; [] = all there
export function censusCheck(rec: CensusRecord, loaded: string, ids: string[], dupes: number): string[] {
  const have = new Set(ids), missing = rec.ids.filter(i => !have.has(i)), bad: string[] = [];
  if (loaded !== `${rec.save}.sims3`) bad.push(`loaded ${loaded}, not ${rec.save}.sims3`);
  if (!rec.ids.length) bad.push('no Sim ids recorded');
  if (missing.length) bad.push(`${missing.length} of ${rec.ids.length} Sims missing, e.g. ${missing.slice(0, 5).join(' ')}`);
  if (dupes !== 0) bad.push(`${dupes} duplicate Sims`);
  if (!have.has(rec.reset)) bad.push(`the reset Sim ${rec.reset} is gone`);
  return bad;
}

function selfCheck() {
  const rec = { save: 'S', ids: ['1', '2'], reset: '2' };
  assert.deepEqual(censusCheck(rec, 'S.sims3', ['1', '2', '3'], 0), []);
  assert.equal(censusCheck(rec, 'T.sims3', ['1'], 1).length, 4);
  assert.deepEqual(censusCheck({ ...rec, ids: [] }, 'S.sims3', ['2'], 0), ['no Sim ids recorded']);
  assert.equal(RESET_RE.exec('quit_game reset_sim: done True id 77')![1], '77');
  assert.ok(!RESET_RE.test('quit_game reset_sim: done True id 0'));
  const yes = ['exception C0000005 at 0x77A40185 (ntdll.dll+0x40185) (info 00000001 00420031) thread 2008 eip 77A40185 esp 0019F0A0; stack code refs: 00E78E47',
    'exception C0000005 at 0x00E78E47 (info 00000000 0042002D) thread 2008 eip 00E78E47 esp 0019F0A0; stack code refs:',
    '  quitdiag crash: eip 77A40185, domain pass 1 entry 12 of 40, run_finalize calls 13, bad 1, world quit seen; mono thread: ...'];
  const no = ['exception C0000005 at 0x6A1B2C3D (ApexRadiance.dll+0x1B2C3D) (info 00000000 00000000) thread 77 eip 6A1B2C3D esp 0019F0A0; stack code refs:',
    'exception E06D7363 at 0x76C3B522 (info 19930520 0019F000) thread 2008 eip 76C3B522 esp 0019F000; stack code refs:',
    'exception C0000005 at 0x0FAB0000 (info 00000000 00000000) thread 9 eip 0FAB0000 esp 0019F0A0; stack code refs:',
    'quitdiag: world event 3 (world quit); mono thread: worker up state 2'];
  for (const l of yes) assert.ok(CRASH_RE.test(l), `should match: ${l}`);
  for (const l of no) assert.ok(!CRASH_RE.test(l), `should not match: ${l}`);
  assert.ok(QD_RE.test(no[3]) && QD_RE.test(yes[2]) && !QD_RE.test(yes[0]));
  assert.match(judgeExit(yes[0] + '\n' + no[3], true, 120).join('\n'), /FAIL: game died at quit: exception C0000005 at 0x77A40185/);
  assert.match(judgeExit(no.join('\n'), true, 120).at(-1)!, /^PASS: /);
  assert.match(judgeExit('', false, 120).at(-1)!, /^FAIL: quit hang/);
  assert.match(judgeExit(no[3], true, 120)[0], /1 quitdiag lines/);
  // a wild-EIP crash only Apex's report names: fresh file = FAIL, older file ignored
  const d = mkdtempSync(join(tmpdir(), 'qc-'));
  writeFileSync(join(d, 'ApexRadiance_Crash.txt'), 'Apex Radiance 4.1.7 (normal mode) crash report\nException C0000005 at A8EAB8A2 (not mapped), reading A8EAB8A2\n');
  writeFileSync(join(d, 'ApexRadiance_LOG.txt'), 'exception C0000005 here but not a crash file');
  const f = freshCrashFiles([d, join(d, 'missing')], Date.now() - 60000);
  assert.deepEqual(f, ['ApexRadiance_Crash.txt: Exception C0000005 at A8EAB8A2 (not mapped), reading A8EAB8A2']);
  assert.deepEqual(freshCrashFiles([d], Date.now() + 60000), []);
  assert.match(judgeExit(no.join('\n'), true, 120, f).at(-1)!, /^FAIL: game died at quit: ApexRadiance_Crash\.txt: Exception C0000005 at A8EAB8A2/);
  assert.ok(CRASH_FILE_RE.test('xcpt PC 26-11-27 11.11.59.txt') && !CRASH_FILE_RE.test('ApexRadiance_Crash.dmp'));
  rmSync(d, { recursive: true, force: true });
  console.log('quit-cycle self-check ok');
}

if (import.meta.main ?? process.argv[1]?.endsWith('quit-cycle.ts')) {
  const { values } = parseArgs({ options: { minutes: { type: 'string', default: '2' }, 'save-name': { type: 'string', default: `QuitCrash-${new Date().toISOString().slice(11, 16).replace(':', '')}` },
    'exit-s': { type: 'string', default: '120' }, port: { type: 'string', default: '47891' }, patches: { type: 'string' }, 'reset-sim': { type: 'boolean', default: false }, record: { type: 'string' }, expect: { type: 'string' }, 'self-check': { type: 'boolean', default: false } } });
  if (values['self-check']) { selfCheck(); process.exit(0); }
  const base = `http://127.0.0.1:${values.port}`;
  const get = async (p: string, ms = 20000) => { try { return await (await fetch(`${base}/${p}`, { signal: AbortSignal.timeout(ms) })).json(); } catch { return null; } };
  const ag = (cmd: string, args?: object, ms = 10000) => get(`agent?${new URLSearchParams({ cmd, timeout: String(ms), ...(args ? { args: JSON.stringify(args) } : {}) })}`, ms + 20000);
  const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
  const stamp = () => new Date().toISOString().slice(11, 19);
  const LOG = join(BIN, 'ts3native.log');
  const minutes = Number(values.minutes), exitS = Number(values['exit-s']), name = values['save-name']!;

  const inRepo = (p: string) => resolve(import.meta.dirname, '..', '..', p);
  const census = async () => {
    const c = await ag('sim_census', { list: true }, 30000);
    if (!c?.ok || !c.result?.list) { console.log(`FAIL: sim_census: ${c?.error ?? 'no id list'}`); process.exit(1); }
    return c.result as { list: string[]; dupes: number };
  };
  if (values.record) rmSync(inRepo(values.record), { force: true });  // a stale record must not pass the load job
  if (values.expect) {
    if (!existsSync(inRepo(values.expect))) { console.log(`FAIL: no census record ${values.expect} (the recording job did not pass)`); process.exit(1); }
    const rec: CensusRecord = JSON.parse(readFileSync(inRepo(values.expect), 'utf8'));
    const g = await ag('game_state'), c = await census();
    const bad = censusCheck(rec, g?.result?.load_file ?? '?', c.list, c.dupes);
    if (bad.length) { console.log(`FAIL: census: ${bad.join('; ')}`); process.exit(1); }
    console.log(`${stamp()} census: ${rec.ids.length} recorded Sims there, 0 duplicates, reset Sim ${rec.reset} there`);
  }
  // 1. play: autopilot at normal speed clears dialogs; two missed answers in a row = the game died during play (fail fast)
  await ag('autopilot', { enabled: true, speed: 'normal', dialogs: true });
  if (values.patches) {
    const p = await ag('patches', JSON.parse(values.patches));
    if (!p?.ok) { console.log(`FAIL: patches ${values.patches}: ${p?.error ?? 'no answer'}`); process.exit(1); }
  }
  let miss = 0;
  for (const end = Date.now() + minutes * 60000; Date.now() < end;) {
    await sleep(30000);
    const t = await ag('time');
    miss = t?.ok ? 0 : miss + 1;
    console.log(`${stamp()} play: ${t?.ok ? `sim ${t.result?.clock ?? '?'}` : 'no answer'}`);
    if (miss >= 2) { console.log(`FAIL: game died during play (no answer twice; game ${gameRunning() ? 'still running' : 'gone'})`); process.exit(1); }
  }
  // 2. save under a new name (never the Baseline save): the save runs as a game task; the game does not answer meanwhile
  await ag('autopilot', { enabled: false });
  await ag('set_speed', { speed: 'pause' });
  const before = values.record ? await census() : null;
  if (before && before.dupes !== 0) { console.log(`FAIL: census: ${before.dupes} duplicate Sims before the save`); process.exit(1); }
  const sv = await saveAndCheck({ ag, log: l => console.log(`${stamp()} ${l}`) }, name);
  // mutant: ["failed save does not stop", "if (sv.error) {", "if (false) {"]
  if (sv.error) { console.log(`FAIL: save_game ${name}: ${sv.error}`); process.exit(1); }
  console.log(`${stamp()} saved ${name}`);
  await sleep(5000);  // the player quit some seconds after the save
  // 3. the run's "after" numbers while the game still answers
  if (process.env.TS3_AFTERRUN_FILE) writeFileSync(process.env.TS3_AFTERRUN_FILE, JSON.stringify({ mem: await get('memory'), native: await get('native') }));
  // 4. quit to desktop; the game may not answer the command itself
  const off = existsSync(LOG) ? statSync(LOG).size : 0, quitT = Date.now();
  const q = await ag('quit_game', values['reset-sim'] ? { reset_sim: true } : undefined, 5000);
  console.log(`${stamp()} quit_game: ${q?.ok ? 'ok' : q?.error ?? 'no answer (expected while quitting)'}`);
  let exited = false;
  for (const t0 = Date.now(); Date.now() - t0 < exitS * 1000 && !(exited = !gameRunning());) await sleep(1000);
  await sleep(2000);  // the log's last lines
  const since = existsSync(LOG) ? readFileSync(LOG).subarray(off).toString('latin1') : '';
  const user = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
  const v = judgeExit(since, exited, exitS, freshCrashFiles([join(user, 'Apex Radiance'), BIN, user], quitT - 2000));
  if (before) {
    const reset = RESET_RE.exec(since)?.[1];
    if (!reset) v.push('FAIL: census: no reset Sim id in the log');
    else if (!v.some(l => l.startsWith('FAIL'))) {
      const f = inRepo(values.record!);
      mkdirSync(dirname(f), { recursive: true });
      writeFileSync(f, JSON.stringify({ save: name, ids: before.list, reset }));
    }
  }
  for (const l of v) console.log(l);
  process.exit(v.some(l => l.startsWith('FAIL')) ? 1 : 0);
}

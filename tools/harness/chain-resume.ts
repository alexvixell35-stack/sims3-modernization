// Restart guard and chain resume (docs/1011 rule 75, package 9; docs/409 "Restart guard and chain resume"). Night 12-11/12 a
// Windows Update restart killed chain 1208z (6 of 17 queues done) and nothing resumed it (~5 machine-hours).
//   guard: read-only Windows checks (reg.exe query; never changes a setting) for a pending restart and the active hours window.
//          chain.ts start/resume and the idle-watchdog tick that starts a backlog item print / log the warning; nothing is held.
//   resume: a chain.ts chain whose pid is dead with no clean end (no `ended`, no `stopped`: chain.ts stop and track.ts stop/switch
//          set `stopped`) is put back once: the idle-watchdog tick queues backlog/00-resume-<name>.sh, which runs
//          `chain.ts resume <name>`: the queue that was running goes back to `wait` (its partial run is never counted) and reruns
//          from the job named by the stale job-running marker (`--from <job>`), else from its first job; done queues stay done.
//          At most 1 auto-resume per chain per 24 h, only for a chain last written < 18 h ago and not superseded by a chain started
//          after its death (a person or agent took over). Heartbeat: a RESUMED line in chain-<name>.log, `resumed:` in chain.ts
//          status, the watchdog tick line.
//   node tools/harness/chain-resume.ts status        restart guard + dead chains and what the tick would do
//   node tools/harness/chain-resume.ts --self-check
import { spawnSync } from 'node:child_process';
import { readdirSync, readFileSync, renameSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { QUEUE_DIR } from './hold.ts';
import type { State } from './chain.ts';

// mutant: ["age cutoff flipped", "o.now - c.mtime > MAX_AGE_H * H", "o.now - c.mtime < MAX_AGE_H * H"]
// mutant: ["active window start exclusive", "s < e ? h >= s && h < e : h >= s || h < e", "s < e ? h > s && h < e : h >= s || h < e"]
// mutant: ["resume limit flipped", "o.now - last < RESUME_EVERY_H * H", "o.now - last > RESUME_EVERY_H * H"]
// mutant: ["superseded by older chain", "stampMs(x.started) > died", "stampMs(x.started) < died"]
// mutant: ["after follower supersedes", "!x.after?.includes(s.name) && ", ""]
// mutant: ["child alive ignored", "if (s.child && o.alive(s.child))", "if (false && o.alive(s.child))"]
// mutant: ["from any pid", "Number(pid) === s.child && ", ""]
export const MAX_AGE_H = 18, RESUME_EVERY_H = 24;
const H = 3600000;
export const stampMs = (s?: string) => (s ? Date.parse(s.replace(' ', 'T') + 'Z') : NaN); // chain.ts stamps are UTC "YYYY-MM-DD HH:MM:SS"

// ---- restart guard
const KEYS: [string, string][] = [
  ['RebootRequired (Windows Update)', 'HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired'],
  ['RebootPending (servicing)', 'HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootPending'],
];
const UX = 'HKLM\\SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings';
export type Win = { pending: string[]; active?: [number, number] };
type Reg = (args: string[]) => { status: number | null; stdout?: string };
const realReg: Reg = args => spawnSync('reg.exe', args, { windowsHide: true, encoding: 'utf8', timeout: 15000, stdio: ['ignore', 'pipe', 'ignore'] });
export function readWin(reg: Reg = realReg, win = process.platform === 'win32'): Win | null {
  if (!win) return null;
  const pending = KEYS.filter(([, k]) => reg(['query', k]).status === 0).map(([n]) => n), ux = String(reg(['query', UX]).stdout ?? '');
  const h = (n: string) => { const m = new RegExp(`^\\s*${n}\\s+REG_DWORD\\s+0x([0-9a-f]+)\\s*$`, 'im').exec(ux); return m ? parseInt(m[1], 16) : undefined; };
  const s = h('ActiveHoursStart'), e = h('ActiveHoursEnd');
  return { pending, ...(s !== undefined && e !== undefined ? { active: [s, e] as [number, number] } : {}) };
}
// active hours [start, end) on the local clock, wrapping past midnight (6-0 = 06:00 to 24:00); equal ends = unknown, counted active
export const inActive = (h: number, [s, e]: [number, number]) => (s === e ? true : s < e ? h >= s && h < e : h >= s || h < e);
const hh = (n: number) => `${String(n).padStart(2, '0')}:00`;
export function restartWarning(w: Win | null, hour: number): string[] {
  if (!w?.pending.length) return [];
  const ah = w.active ? `active hours ${hh(w.active[0])}-${hh(w.active[1])}` : 'active hours unknown';
  const when = !w.active ? `Windows may restart outside its active hours (${ah})` : inActive(hour, w.active) ? `Windows may restart after ${hh(w.active[1])} (end of ${ah})` : `now outside ${ah}: Windows may restart at any moment`;
  return [`WARNING restart pending (${w.pending.join(', ')}); ${when}`,
    '  not changed here: pause it in Settings > Windows Update > Pause updates (start ms-settings:windowsupdate) or restart before the chain; a chain killed by a restart is resumed once per day by the idle-watchdog tick'];
}
export const guardNow = (now = new Date()) => restartWarning(readWin(), now.getHours());

// ---- resume
export type Seen = { s: State; mtime: number };
// '' = resume it; else why not
export function whyNot(c: Seen, o: { now: number; boot: number; alive: (pid: number) => boolean; others: State[] }): string {
  const s = c.s;
  if (s.ended || s.stopped) return 'ended cleanly';
  if (!s.pid || o.alive(s.pid)) return 'running';
  if (s.child && o.alive(s.child)) return `its queue.ts ${s.child} still runs`;
  if (!s.queues.some(q => q.status !== 'done')) return 'nothing left';
  if (o.now - c.mtime > MAX_AGE_H * H) return `last written over ${MAX_AGE_H} h ago`;
  const last = Math.max(0, ...(s.resumes ?? []).map(stampMs).filter(n => !isNaN(n)));
  if (o.now - last < RESUME_EVERY_H * H) return `already resumed ${s.resumes!.at(-1)} (max 1 per ${RESUME_EVERY_H} h)`;
  // died at the restart (state written before boot) or at its last write: a chain started after that took over
  const died = Math.max(c.mtime, o.boot), by = o.others.find(x => x.name !== s.name && !x.after?.includes(s.name) && stampMs(x.started) > died);
  if (by) return `superseded by chain ${by.name} (started ${by.started})`;
  return '';
}
function loadChains(dir: string): Seen[] {
  const seen: Seen[] = [];
  for (const f of readdirSync(dir)) {
    if (!/^chain-[\w.-]+\.json$/.test(f)) continue;
    try { const p = join(dir, f), s = JSON.parse(readFileSync(p, 'utf8')) as State; if (s?.name && Array.isArray(s.queues)) seen.push({ s, mtime: statSync(p).mtimeMs }); } catch { /* not a chain.ts state */ }
  }
  return seen;
}
export function deadChains(dir: string, o: { now: number; boot: number; alive: (pid: number) => boolean }): { s: State; why: string }[] {
  const seen = loadChains(dir), others = seen.map(x => x.s);
  return seen.filter(c => !c.s.ended && !c.s.stopped).map(c => ({ s: c.s, why: whyNot(c, { ...o, others }) }))
    .sort((a, b) => stampMs(a.s.started) - stampMs(b.s.started)); // older first: an --after chain sees its anchor live again
}
// the queued item runs (chain.ts resume --queued), maybe hours after the tick: ask again, with the queue time as the chain's last
// write (a chain started since took over) and without the 24 h limit the item itself was queued under. go() runs only on ''
export function resumeQueued(dir: string, name: string, o: { now: number; alive: (pid: number) => boolean }, go: () => void): string {
  const seen = loadChains(dir), c = seen.find(x => x.s.name === name);
  if (!c) return 'no chain state';
  const queued = stampMs(c.s.resumes?.at(-1));
  const why = whyNot({ s: { ...c.s, resumes: [] }, mtime: isNaN(queued) ? c.mtime : queued }, { ...o, boot: 0, others: seen.map(x => x.s) });
  if (!why) go();
  return why;
}
// state for the rerun: the running queue back to wait (from the job the stale job-running marker names, when it belongs to that
// queue.ts pid and that queue); returns the heartbeat line
export function prepare(s: State, jobRunning: string | null, jobIds: (q: State['queues'][number]) => string[], at: string): string {
  const [id, pid] = (jobRunning ?? '').trim().split(/\s+/), rerun: string[] = [];
  for (const q of s.queues) {
    if (q.status !== 'run') continue;
    const from = id && s.child && Number(pid) === s.child && jobIds(q).includes(id) ? id : '';
    const flags = (q.flags ?? []).filter((f, i, a) => f !== '--from' && a[i - 1] !== '--from');
    if (from) flags.push('--from', from);
    q.status = 'wait'; delete q.start; delete q.end; delete q.exit; delete q.preflight; delete q.propagate;
    if (flags.length) q.flags = flags; else delete q.flags;
    rerun.push(`${q.queue}${from ? ` from job ${from}` : ' from its first job'}`);
  }
  const left = s.queues.filter(q => q.status !== 'done').length;
  s.pid = 0; s.child = undefined;
  return `RESUMED ${at} after an unexpected end (pid gone, no end line): ${rerun.length ? `rerun ${rerun.join(', ')}` : 'no queue was running'}; ${s.queues.length - left} done, ${left} left`;
}
export const jobIdsOf = (file: string) => { try { const j = JSON.parse(readFileSync(file, 'utf8')); return (Array.isArray(j) ? j : j.jobs ?? []).map((x: { id?: string }) => x?.id).filter(Boolean) as string[]; } catch { return []; } };
// track.ts stop/switch and chain.ts stop: a deliberate stop is never resumed
export function markStopped(s: State, at: string) {
  if (s.ended || s.stopped) return false;
  s.stopped = at; s.child = undefined;
  for (const q of s.queues) if (q.status === 'run') { q.status = 'done'; q.exit = 130; q.end = at; }
  return true;
}
// track.ts: a killed `chain-<name>.ts` (node chain.ts run) gets `stopped` in its state file; '' when not a chain.ts chain or already ended
export function stopState(dir: string, script: string, at: string): string {
  const m = /^chain-([\w.-]+)\.ts$/.exec(script); if (!m) return '';
  const f = join(dir, `chain-${m[1]}.json`);
  let s: State; try { s = JSON.parse(readFileSync(f, 'utf8')); } catch { return ''; }
  if (!markStopped(s, at)) return '';
  writeFileSync(f + '.tmp', JSON.stringify(s, null, 1)); renameSync(f + '.tmp', f);
  return `chain ${m[1]} marked stopped (never auto-resumed)`;
}

if (import.meta.main) {
  const cmd = process.argv[2];
  if (cmd === '--self-check') {
    const assert = (await import('node:assert')).strict;
    const { mkdtempSync, utimesSync, rmSync } = await import('node:fs'), { tmpdir } = await import('node:os');
    // guard
    const reg = (pend: boolean[], ux: string): Reg => a => (a[1] === UX ? { status: 0, stdout: ux } : { status: pend[KEYS.findIndex(k => k[1] === a[1])] ? 0 : 1 });
    const UXT = '\r\nHKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings\r\n    ActiveHoursEnd    REG_DWORD    0x0\r\n    ActiveHoursStart    REG_DWORD    0x6\r\n    SmartActiveHoursEnd    REG_DWORD    0x1\r\n';
    assert.equal(readWin(reg([true, false], UXT), false), null, 'not Windows: no check');
    assert.deepEqual(readWin(reg([true, false], UXT), true), { pending: ['RebootRequired (Windows Update)'], active: [6, 0] }, 'Smart* lines are not the active hours');
    assert.deepEqual(readWin(reg([false, true], ''), true), { pending: ['RebootPending (servicing)'] });
    assert.deepEqual(readWin(reg([false, false], UXT.replace('0x6', '0x11')), true), { pending: [], active: [17, 0] }, 'hex');
    assert.ok(inActive(6, [6, 0]) && inActive(23, [6, 0]) && !inActive(0, [6, 0]) && !inActive(5, [6, 0]), 'wrap past midnight');
    assert.ok(inActive(8, [8, 17]) && !inActive(17, [8, 17]) && !inActive(7, [8, 17]) && inActive(3, [5, 5]), 'plain window; equal = active');
    assert.deepEqual(restartWarning({ pending: [] , active: [6, 0] }, 2), [], 'nothing pending: no warning');
    assert.deepEqual(restartWarning(null, 2), []);
    assert.match(restartWarning({ pending: ['A'], active: [6, 0] }, 2)[0], /^WARNING restart pending \(A\); now outside active hours 06:00-00:00: Windows may restart at any moment$/);
    assert.match(restartWarning({ pending: ['A', 'B'], active: [6, 0] }, 12)[0], /\(A, B\); Windows may restart after 00:00 \(end of active hours 06:00-00:00\)$/);
    assert.match(restartWarning({ pending: ['A'] }, 12)[0], /outside its active hours \(active hours unknown\)$/);
    assert.match(restartWarning({ pending: ['A'] }, 12)[1], /not changed here: .*ms-settings:windowsupdate/);
    // resume decision
    const T = stampMs('2026-12-12 06:00:00'), boot = stampMs('2026-12-11 18:35:00'), live = new Set([5]);
    assert.equal(T, Date.parse('2026-12-12T06:00:00Z'), 'chain.ts stamps are UTC');
    const mk = (name: string, x: Partial<State> = {}, st: ('wait' | 'run' | 'done')[] = ['done', 'run', 'wait']): State =>
      ({ name, pid: 11, stopOnFail: false, started: '2026-12-11 14:00:00', queues: st.map((status, i) => ({ spec: `q${i}`, cwd: '/r', queue: `q${i}.json`, status })), ...x });
    const o = (others: State[] = []) => ({ now: T, boot, alive: (p: number) => live.has(p), others });
    const w = (s: State, mtime = boot - H, others: State[] = []) => whyNot({ s, mtime }, o([s, ...others]));
    assert.equal(w(mk('a')), '', 'dead, no end line, recent: resume');
    assert.equal(w(mk('a', { ended: 'x' })), 'ended cleanly'); assert.equal(w(mk('a', { stopped: 'x' })), 'ended cleanly');
    assert.equal(w(mk('a', { pid: 5 })), 'running'); assert.equal(w(mk('a', { pid: 0 })), 'running', 'pid 0 = never launched / being resumed');
    assert.match(w(mk('a', { child: 5 })), /queue\.ts 5 still runs/); assert.equal(w(mk('a', { child: 12 })), '');
    assert.equal(w(mk('a', {}, ['done', 'done'])), 'nothing left');
    assert.match(w(mk('a'), T - 19 * H), /over 18 h/); assert.equal(w(mk('a'), T - 17 * H), '');
    assert.match(w(mk('a', { resumes: ['2026-12-11 07:00:00'] })), /already resumed .*max 1 per 24 h/);
    assert.equal(w(mk('a', { resumes: ['2026-12-11 05:59:00'] })), '', '24 h after the last resume: again');
    assert.match(w(mk('a'), boot - H, [mk('b', { started: '2026-12-12 05:00:00', pid: 5 })]), /superseded by chain b/, 'a chain started after the restart took over');
    assert.equal(w(mk('a'), boot - H, [mk('b', { started: '2026-12-11 18:00:00' })]), '', 'a chain armed before the restart does not supersede');
    assert.equal(w(mk('a'), boot - H, [mk('b', { started: '2026-12-12 05:00:00', after: ['a'] })]), '', 'its own --after follower does not supersede');
    assert.match(w(mk('a'), stampMs('2026-12-12 03:00:00'), [mk('b', { started: '2026-12-12 04:00:00' })]), /superseded/, 'no restart: started after its last write');
    // prepare
    { const s = mk('a', { child: 12 }); s.queues[1].exit = 1; s.queues[1].start = 'x'; s.queues[1].flags = ['--only', 'j1,j2', '--from', 'j0'];
      const line = prepare(s, 'j2 12 owner=main\n', () => ['j0', 'j1', 'j2'], '2026-12-12 06:00:00');
      assert.deepEqual(s.queues.map(q => q.status), ['done', 'wait', 'wait']); assert.deepEqual(s.queues[1].flags, ['--only', 'j1,j2', '--from', 'j2'], 'old --from replaced, --only kept');
      assert.ok(s.queues[1].exit === undefined && s.queues[1].start === undefined && s.pid === 0 && s.child === undefined, 'rerun never counted');
      assert.equal(line, 'RESUMED 2026-12-12 06:00:00 after an unexpected end (pid gone, no end line): rerun q1.json from job j2; 1 done, 2 left'); }
    { const s = mk('a', { child: 12 }); prepare(s, 'j2 99', () => ['j2'], 'x'); assert.equal(s.queues[1].flags, undefined, 'marker of another queue.ts pid: whole queue'); }
    { const s = mk('a', { child: 12 }); prepare(s, 'smoke 12', () => ['j2'], 'x'); assert.equal(s.queues[1].flags, undefined, 'job not in this queue (smoke): whole queue'); }
    { const s = mk('a'); delete s.child; prepare(s, 'j2 12', () => ['j2'], 'x'); assert.equal(s.queues[1].flags, undefined, 'no child recorded: whole queue'); }
    { const s = mk('a', {}, ['done', 'wait']); assert.match(prepare(s, null, () => [], 'x'), /no queue was running; 1 done, 1 left$/); }
    // markStopped
    { const s = mk('a'); assert.equal(markStopped(s, 't'), true); assert.deepEqual([s.stopped, s.queues[1].status, s.queues[1].exit], ['t', 'done', 130]); assert.equal(markStopped(s, 'u'), false); assert.equal(s.stopped, 't'); }
    // deadChains over a temp dir: files, mtimes, order, non-chain json
    const d = mkdtempSync(join(tmpdir(), 'chain-resume-'));
    try {
      const put = (s: State, mt: number) => { const f = join(d, `chain-${s.name}.json`); writeFileSync(f, JSON.stringify(s)); utimesSync(f, mt / 1000, mt / 1000); };
      put(mk('late', { started: '2026-12-11 16:00:00' }), boot - H); put(mk('early', { started: '2026-12-11 15:00:00' }), boot - H); put(mk('old'), T - 30 * H);
      put(mk('done', { ended: 'x' }), boot - H); writeFileSync(join(d, 'chain-run.lock.json'), '{}'); writeFileSync(join(d, 'chain-bad.json'), '{');
      const r = deadChains(d, o());
      assert.deepEqual(r.map(x => [x.s.name, x.why]), [['old', 'last written over 18 h ago'], ['early', ''], ['late', '']], 'clean ends and non-states skipped; oldest start first');
      assert.equal(stopState(d, 'chain-early.ts', 't'), 'chain early marked stopped (never auto-resumed)');
      assert.equal(JSON.parse(readFileSync(join(d, 'chain-early.json'), 'utf8')).stopped, 't'); assert.equal(stopState(d, 'chain-early.ts', 'u'), '', 'already stopped');
      assert.equal(stopState(d, 'chain-x.sh', 't'), '', 'a bash chain has no state'); assert.equal(stopState(d, 'chain-none.ts', 't'), '');
      assert.deepEqual(deadChains(d, o()).map(x => x.s.name), ['old', 'late'], 'stopped chain no longer listed');
      // queued at tick time, run later: superseded / stopped meanwhile = not started
      let started = 0;
      const rq = (name: string) => resumeQueued(d, name, o(), () => { started++; });
      const q = mk('q', { resumes: ['2026-12-12 02:15:00'] });
      put(q, T); // state mtime after the other chain's start: only the queue time may decide
      put(mk('early', { stopped: 'x' }), boot - H); put(mk('late', { stopped: 'x' }), boot - H);
      assert.deepEqual([rq('q'), started], ['', 1], 'still valid: started, its own queued resume does not count against the 24 h limit');
      put(mk('next', { started: '2026-12-12 02:18:00', pid: 5 }), T - H);
      assert.deepEqual([rq('q'), started], ['superseded by chain next (started 2026-12-12 02:18:00)', 1], 'superseded while queued');
      rmSync(join(d, 'chain-next.json')); put({ ...q, stopped: 't' }, T);
      assert.deepEqual([rq('q'), started], ['ended cleanly', 1], 'stopped while queued');
      put({ ...q, queues: mk('q', {}, ['done']).queues }, T);
      assert.deepEqual([rq('q'), rq('none'), started], ['nothing left', 'no chain state', 1]);
      assert.deepEqual(jobIdsOf(join(d, 'none.json')), []); writeFileSync(join(d, 'q.json'), JSON.stringify({ jobs: [{ id: 'a' }, { id: 'b' }] })); assert.deepEqual(jobIdsOf(join(d, 'q.json')), ['a', 'b']);
    } finally { rmSync(d, { recursive: true, force: true }); }
    console.log('chain-resume self-check ok');
  } else if (cmd === 'status') {
    const { uptime } = await import('node:os'), now = Date.now();
    for (const l of guardNow()) console.log(l);
    if (!guardNow().length) console.log('restart guard: no pending restart reported');
    const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
    for (const c of deadChains(QUEUE_DIR, { now, boot: now - uptime() * 1000, alive }).filter(c => !/over \d+ h ago|^running$/.test(c.why))) console.log(`chain ${c.s.name}: ${c.why || 'would be resumed at the next idle-watchdog tick'}`);
  } else { console.error('usage: node tools/harness/chain-resume.ts status | --self-check'); process.exit(2); }
}

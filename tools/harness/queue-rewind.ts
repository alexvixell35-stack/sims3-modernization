// Rewind reuse in queue.ts (docs/270 §30, Rodney 2026-11-16: "use the tool whenever we can"). Consecutive jobs with the same game
// start (queue.ts keyOf: asi + sha, ini, fixes, save, content, configs, pin) whose run starts from the loaded world share one game:
// after the first job's load the rewind tool (tools/harness/rewind, `rewind-spike serve`) takes a snapshot, and each later job of
// the group starts from a rewind to it instead of quit + relaunch + load (fresh start ~2 min on BP, rewind ~2-2.5 s). Only what a
// job changes at runtime may differ inside a group (profile.ab / fixesOn / fixesOff / native_set steps / repro): a different asi,
// ini value, package, script DLL, config or save is a different key and relaunches. The rewind puts memory, counters, switches and
// the sim clock back to the snapshot, so every job reads its own /native and patches baselines after it, as after a fresh load.
//   rewindBlock(job)       '' or why a job cannot start from a rewind
//   rewindGroups(...)      runs of >= 2 consecutive eligible jobs with equal start keys (Map job -> group number)
//   rewindSession(pid, io) one serve process per load: snapshot() after the load, rewind() before each later job; the probe's Frida
//                          agent is out of the game during every op (docs/270 §24), the route worker parks first (§21)
//   node tools/harness/queue-rewind.ts state <queue.json>   prints the Bin state a chain sets for the queue: apex-rewind or apex
//   node tools/harness/queue-rewind.ts --self-check
// Needs Bin state apex-rewind (the patched bridge pair, rewindMode = True) and ts3native [Rewind] Park=1 Offline=1 (REWIND_INI,
// added to every grouped job; ProbeSnap.CallSites off as in the rewind queues). Anything missing: the job starts fresh, logged.
import assert from 'node:assert/strict';
import { existsSync, readFileSync, statSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { EXE, GONE_S, MODES, parseRow, REWIND_ON, serve, type Row } from './rewind-smoke.ts';
import type { Switches } from './session-reuse.ts';

export type RewindMode = 'auto' | 'off';
// shortcut: off until the pilot job proves rewind in a real queue (docs/270 §30.4), then 'auto' as the default for every queue
export const REWIND_DEFAULT: RewindMode = 'off';
export const parseRewindMode = (v: unknown, at = 'rewind', dflt: RewindMode = REWIND_DEFAULT): RewindMode => {
  if (v === undefined) return dflt;
  if (v === 'auto' || v === 'off') return v;
  throw new Error(`${at} must be "auto" or "off"`);
};
// queue-level "rewind" (TS3_REWIND=auto|off overrides it: dry-run census of old queues, a chain forcing it off)
// dflt: queue.ts passes 'auto' when the Bin's bridge pair has rewind mode (Bin state player-rewind, docs/270 §41; Rodney 12-05)
export const queueRewind = (queueJson: any, env: Record<string, string | undefined> = process.env, dflt: RewindMode = REWIND_DEFAULT): RewindMode =>
  parseRewindMode(env.TS3_REWIND || (Array.isArray(queueJson) ? undefined : queueJson?.rewind), env.TS3_REWIND ? 'TS3_REWIND' : 'queue rewind', dflt);
// PoolPark (docs/270 §40, ts3native with RewindPoolParkInit; older asis ignore the key): EA pool workers stop ending after 500 ms idle
export const REWIND_INI = { 'Rewind.Park': 1, 'Rewind.Offline': 1, 'Rewind.PoolPark': 1 } as const;
// job key rewindRequire: '' or why the job fails it (snapshot: one was taken after this job's load; rewind: it started from one)
export const rewindRequireFail = (kind: 'snapshot' | 'rewind', row: { snapshot?: string; start?: string }): string =>
  kind === 'snapshot' ? (/^taken \(\d+ ms\)/.test(row.snapshot ?? '') ? '' : `rewindRequire snapshot: ${row.snapshot ?? 'no snapshot after this job'}`)
    : /^rewind \(\d+ ms\)$/.test(row.start ?? '') ? '' : `rewindRequire rewind: start ${row.start ?? '?'}`;
// dry-run gate: a rewindRequire the planned groups can never meet (snapshot: the next job shares the group; rewind: the previous one does)
// (clouded-fxjig-rerun1-1207: OL travel job with rewindRequire snapshot, no group, no snapshot ever tried, FAIL after 14 min)
export const rewindRequireUnmet = <J>(jobs: J[], groups: Map<J, number>, j: J, kind: 'snapshot' | 'rewind'): boolean => {
  const g = groups.get(j), n = jobs.indexOf(j);
  return g === undefined || groups.get(jobs[kind === 'snapshot' ? n + 1 : n - 1]) !== g;
};

// '' when a job may start from a rewind (its run plays from the loaded world and ends in it), else why not
// steps: the repro's steps of a save "menu" repro job (menu-prefix groups, docs/270 §42); without them a menu job has no save to share
export function rewindBlock(j: any, vanilla = false, steps?: any[]): string {
  if (j.rewind === false) return 'rewind: false';
  if (vanilla || j.ourMods === false) return 'no ts3native ([Rewind] Park needs it)';
  if (j.d3d9Dll) return 'd3d9Dll: not the bridge';
  // a held snapshot keeps the save's file handles (docs/270): EA then may not load it (bp-desimsave-save 2026-12-11)
  if (j.run?.repro && steps?.some(x => x?.cmd === 'load_save')) return 'the repro loads a save in-session';
  if (j.callSites === true) return 'callSites: true';
  if (Number(j.ini?.['ProbeSnap.CallSites'])) return 'ProbeSnap.CallSites on (int3 sites)';
  if (j.save === 'menu' && j.run?.repro && steps) return prefixKey(steps) ? '' : 'menu repro without a hard picker_play step before any clouded_sweep/delete_scratch: no in-world point to share';
  if (!j.save || j.save === 'menu') return 'no save to share';
  const p = j.run?.profile;
  if (p) {
    if (p.travel) return 'profile.travel changes the world';
    if (p.story) return 'profile.story plays a scratch save copy';
    // one kept frame-times session per load (--frames-shared) stays in the game: the tool's frida-agent guard would refuse
    if (p.repros) return 'profile.repros keeps a frames session in the game';
    return '';
  }
  if (j.run?.repro) return '';
  return `run.${Object.keys(j.run ?? {})[0]}: only profile and repro runs start from a rewind (others restart, save, travel or quit)`;
}

// docs/270 §42 menu-prefix groups (Rodney 12-06: "rewinds for all tests"): a save "menu" repro job loads its world itself. Jobs
// whose repros run the same steps up to the first hard picker_play (same world, same first load; the queue key covers asi, ini and
// content) share one game: the group's first job runs the shared steps (the prefix, repro.ts --steps 0:cut), queue.ts snapshots
// there, then it runs its own steps (--steps cut:); later jobs rewind and run only their own steps. cut = the longest step prefix
// all members share that ends right after a hard picker_play (in world, live; for the born repros the born game's Play).
// A step's "note" is not part of the comparison; clouded_sweep and delete_scratch (files outside the game) end the candidates.
// note and progress (an until's read-only stall watch) never change the game state a snapshot holds (queue-wiring-selftest 2026-12-19: a progress key split clouded-native-defer-sv off)
const stepKey = (s: any) => JSON.stringify(s, (k, v) => (k === 'note' || k === 'progress' ? undefined : v));
export function playCuts(steps: any[]): number[] {
  const out: number[] = [];
  for (const [i, s] of steps.entries()) { if (s?.cmd === 'clouded_sweep' || s?.cmd === 'delete_scratch') break; if (s?.cmd === 'picker_play' && !s.soft) out.push(i + 1); }
  return out;
}
// group key part: the steps up to the first cut ('' = no in-world point to share)
export function prefixKey(steps: any[]): string { const c = playCuts(steps)[0]; return c ? steps.slice(0, c).map(stepKey).join('\n') : ''; }
export function groupCut(lists: any[][]): number {
  const [a, ...rest] = lists;
  let cut = 0;
  for (const c of playCuts(a ?? [])) { if (rest.every(b => playCuts(b).includes(c) && a.slice(0, c).every((s, i) => stepKey(s) === stepKey(b[i])))) cut = c; else break; }
  return cut;
}
// docs/270 §51 two-level snapshots per world (Rodney 12-06). A job's "rewindAt" names the state its own steps start from:
//   S1  = the first Play of the first-visit load (no skip list: born clouds no lot, the vanilla lot set; first hard picker_play)
//   S2  = S1 + in-world runtime steps (re-cloud every eligible lot); a repro step with "snapshot": "S2" ends them
//   S2b = the born game's Play (main_menu + a load with the skip list; born state is only reachable by a load)
// cut = steps 0..cut-1 make the state; 0 = the repro has no such point. A "snapshot": "<name>" step marks any level explicitly.
//   Final = a shared save + reload at the end of a fold group (fold-queue.ts), marked by its load_save step's "snapshot": "Final"
export const SNAP_NAMES = ['S1', 'S2', 'S2b', 'Final'] as const;
export type SnapName = typeof SNAP_NAMES[number];
export function snapCut(steps: any[], name: SnapName): number {
  const c = playCuts(steps), m = steps.findIndex(s => s?.snapshot === name);
  if (m >= 0) return c[0] && m + 1 >= c[0] ? m + 1 : 0; // a marker before the first Play is no in-world point
  if (name === 'S1') return c[0] ?? 0;
  if (name === 'S2b') return c.find(x => x > c[0] && steps.slice(c[0], x).some(s => s?.cmd === 'main_menu')) ?? 0;
  return 0;
}
// how a group job starts after the job before it kept the game (the held snapshot = that job's): 'rewind' (same steps to the same
// cut), 'derive' (rewind to the held one, run the in-world steps between the cuts, then a new snapshot: S1 -> S2), 'fresh' (anything
// else: the game closes, the job starts fresh and runs its own prefix; S2b after S1 or S2, since a world reload inside a rewound
// session was never run). One snapshot slot: the tool (rewind-spike serve) and the bridge server hold one snapshot each.
//         'leave' (want.leave, a fold group's shared final): rewind to the held one, DROP it, run the steps that save and reload, new snapshot.
export type Snap = { cut: number; steps: any[]; leave?: boolean };
// A snapshot must not be held over a menu quit, load or travel (bp-desimsave-save 12-11). True when a repro's own steps (after the
// cut) do one, or hold a rewind session of their own (clouded_sweep): drop the snapshot first, and no later job rewinds past it.
const LEAVES = /^(main_menu|load_world|load_save|travel_\w+|clouded_sweep|quit\w*)$/;
export const leavesWorld = (steps: any[], cut: number) => steps.slice(cut).some(s => LEAVES.test(s?.cmd ?? ''));
const NOT_IN_WORLD = /^(main_menu|load_world|load_save|save_game|picker_play|travel_\w+|clouded_sweep|delete_scratch)$/;
export function snapPlan(held: Snap | undefined, want: Snap | undefined): 'rewind' | 'derive' | 'leave' | 'fresh' {
  if (!held?.cut || leavesWorld(held.steps, held.cut) || !want?.cut || want.cut < held.cut) return 'fresh';
  if (!held.steps.slice(0, held.cut).every((s, i) => stepKey(s) === stepKey(want.steps[i]))) return 'fresh';
  if (want.cut === held.cut) return 'rewind';
  return want.steps.slice(held.cut, want.cut).some(s => NOT_IN_WORLD.test(s?.cmd ?? '')) ? (want.leave ? 'leave' : 'fresh') : 'derive';
}
// 1208z reload failures (docs/370 §220.3a): a snapshot held while the game quits to the main menu and loads again makes EA's LoadWorld
// fail (OnWorldLoadFailed before any born list line). '' or the first step from `cut` on that goes to the menu, loads or travels
// (a soft picker_play loads nothing); a group member with such a step runs fresh (no group, no snapshot) instead of holding one.
const RELOAD_STEP = /^(main_menu|load_world|load_save|picker_play|travel_\w+)$/;
export function reloadStepAfter(steps: any[], cut: number): string {
  const i = steps.findIndex((s, n) => n >= cut && RELOAD_STEP.test(s?.cmd ?? '') && !s.soft);
  return i < 0 ? '' : `step ${i} ${steps[i].cmd}`;
}
// repro.ts --steps a:b (either end may be empty) -> [from, to) within n steps
export function stepRange(v: string | undefined, n: number): [number, number] {
  if (v === undefined) return [0, n];
  const m = /^(\d*):(\d*)$/.exec(v);
  if (!m) throw new Error(`--steps must be <from>:<to>, got ${v}`);
  const a = m[1] ? Number(m[1]) : 0, b = m[2] ? Number(m[2]) : n;
  if (a > b || b > n) throw new Error(`--steps ${v} out of range (0..${n})`);
  return [a, b];
}

// group number per job for runs of >= 2 consecutive jobs that may rewind and share the start key; others are not in the map
export function rewindGroups<J>(jobs: J[], on: (j: J) => boolean, block: (j: J) => string, key: (j: J) => string): Map<J, number> {
  const out = new Map<J, number>();
  let g = 0;
  for (let i = 0; i < jobs.length;) {
    let e = i + 1;
    if (on(jobs[i]) && !block(jobs[i])) { const k = key(jobs[i]); while (e < jobs.length && on(jobs[e]) && !block(jobs[e]) && key(jobs[e]) === k) e++; }
    if (e - i >= 2) { g++; for (let x = i; x < e; x++) out.set(jobs[x], g); }
    i = e;
  }
  return out;
}

// queue key rewindGroupBySave: true (docs/272 §3; the dry-run census found 773 of 1900 neighbouring job pairs differing only by
// save): a stable reorder so jobs with the same start key sit next to each other. Barriers keep their place and are never crossed:
// a job that cannot start from a rewind (it restarts, saves, travels or quits), a stopQueueOnFail gate (later jobs wait on its
// verdict) and a smoke job (id with "smoke"). Between two barriers keys keep the order of their first job, jobs of one key their
// own order (ABBA order inside one save stays).
export function groupBySave<J>(jobs: J[], key: (j: J) => string, barrier: (j: J) => string): J[] {
  const out: J[] = [];
  let seg: J[] = [];
  const flush = () => {
    const by = new Map<string, J[]>();
    for (const j of seg) { const k = key(j); by.set(k, [...(by.get(k) ?? []), j]); }
    for (const g of by.values()) out.push(...g);
    seg = [];
  };
  for (const j of jobs) if (barrier(j)) { flush(); out.push(j); } else seg.push(j);
  flush();
  return out;
}
// dry-run line: rewind starts with the queue order vs the grouped order (rewind assumed on)
export function bySaveGain<J>(before: J[], after: J[], block: (j: J) => string, key: (j: J) => string, on: boolean): string {
  const starts = (js: J[]) => { const g = rewindGroups(js, () => true, block, key); return g.size - new Set(g.values()).size; };
  const a = starts(before), b = starts(after), moved = before.filter((j, i) => after[i] !== j).length;
  return `rewindGroupBySave ${on ? 'on' : 'off'}: ${a} -> ${b} of ${before.length} jobs start from a rewind when grouped (${b - a >= 0 ? '+' : ''}${b - a}, ~${Math.round((b - a) * (FRESH_EST_MS - REWIND_EST_MS) / 60000)} min; ${moved} jobs move)${on ? '' : b > a ? '; set "rewindGroupBySave": true to use it' : ''}`;
}

// real ts3native.log lines (rewind-bridge-1115 bp-rewind-bridge-apply, 2026-11-15): the asi has [Rewind] and the ini turned it on
export const PARK_ON = /^\[Rewind\] Park on: /m, OFFLINE_ON = /^\[Rewind\] Offline on: /m;
// ts3native patched combase's RPC cache idle wait to INFINITE (docs/270 §32): no settle wait before a snapshot
export const COMBASE_KEPT = /^\[Rewind\] combase keepalive: patched /m;
// '' when a snapshot may be taken in this game, else why not (the job then runs without one and the next job starts fresh)
// exe 'stale': older than its sources (chain-1117g 11-17: a pre-merge exe answered the queue's "probe agent out" with its usage
// line, refused the snapshot and left the route worker parked for the whole job: 0 async jobs, run void)
// rewind-spike.exe: false = missing, 'stale' = older than a source next to it (rewindReady refuses both); queue.ts and repro.ts (clouded sweep)
// 'stale' also when the exe lacks the source's serve command list: an mtime says nothing about a copy (12-07 spawngate-repro-sv-1207: the
// main checkout's 11-26 exe copied into a worktree after its checkout looked newer, answered `closed` with its usage line and still pinned
// file handles by object, so the world reload after the snapshot failed, docs/270 §43)
// shortcut: catches a command-set change only, not a pure behaviour change; upgrade to a source sha baked into the exe if that bites
export const serveCommands = (cpp: string): string | null => cpp.match(/commands: snapshot[^"\\]*/)?.[0] ?? null;
export const rewindExeState = (exe = EXE): boolean | 'stale' => {
  if (!existsSync(exe)) return false;
  if (['rewind-spike.cpp', 'rewind-toy.h', 'rewind-selftest.inl'].map(s => join(dirname(exe), '..', s)).some(s => existsSync(s) && statSync(s).mtimeMs > statSync(exe).mtimeMs)) return 'stale';
  const cpp = join(dirname(exe), '..', 'rewind-spike.cpp'), cmds = existsSync(cpp) ? serveCommands(readFileSync(cpp, 'latin1')) : null;
  return cmds && !readFileSync(exe).includes(cmds, 0, 'latin1') ? 'stale' : true;
};
export function rewindReady(x: { exe: boolean | 'stale'; conf: string | null; bridgeRuns: boolean; log: string }): string {
  if (!x.exe) return 'rewind-spike.exe missing (tools\\harness\\rewind\\build.cmd)';
  if (x.exe === 'stale') return 'rewind-spike.exe older than tools\\harness\\rewind\\rewind-spike.cpp or its headers, or built from other sources: run tools\\harness\\rewind\\build.cmd';
  if (x.conf === null || !REWIND_ON.test(x.conf)) return 'Bin state is not apex-rewind (no rewindMode = True in Bin\\bridge.conf)';
  if (!x.bridgeRuns) return 'NvRemixBridge.exe does not run';
  if (!PARK_ON.test(x.log)) return 'no "[Rewind] Park on" line in ts3native.log (asi without [Rewind]?)';
  if (!OFFLINE_ON.test(x.log)) return 'no "[Rewind] Offline on" line in ts3native.log';
  return '';
}

// the agent's game speed names (time / game_state "speed") as set_speed arguments
const SPEED: Record<string, string> = { Pause: 'pause', Normal: 'normal', Double: 'fast', Triple: 'ultra' };
export const speedArg = (s: unknown) => SPEED[String(s)] ?? 'normal';
export type Io = { agent: (cmd: string, args?: object) => Promise<any>; get: (path: string, timeoutMs?: number) => Promise<any>; log: (m: string) => void; settleS?: number; settleBusy?: boolean; later?: number };
// code 0 = done and verified; 2 = refused before any change (game as it was); 3 = failed after a change or the game does not answer
export type Op = { code: number; why: string[]; ms: number; row?: Row };
// a rewind counts only with code 0 and, when the tool reports it, the memory hash equal to the snapshot's
export const rewindOk = (r: Row) => r.code === 0 && (r.stats?.hashEqual === undefined || r.stats.hashEqual === 1);
// switches (session-reuse.ts readSwitches) read after a rewind that differ from the read after the load; a switch the second read
// did not return is not counted (a read error is not a rewind error; the memory verify already covers the bytes)
export const switchDiff = (a: Switches, b: Switches): string[] => [
  ...Object.entries(a.patches).filter(([k, v]) => k in b.patches && b.patches[k] !== v).map(([k, v]) => `${k} ${v} -> ${b.patches[k]}`),
  ...Object.entries(a.native).filter(([k, v]) => k in b.native && b.native[k] !== v).map(([k, v]) => `${k} ${v} -> ${b.native[k]}`)];
// wall time: a fresh start (cycle.ts --restart, launch, load) measured ~2 min on BP (more on IP and big saves); a rewind op with
// park, pause, probe detach/attach and the switch read-back ~8 s; one snapshot per group about the same
export const FRESH_EST_MS = 120000, REWIND_EST_MS = 8000;
// before each snapshot: wait up to this long for combase's RPC cache workers to end (30 s idle timeout, docs/270 §32)
export const SETTLE_S = 40;
// combase kept alive: wait up to this long for a cache worker lent to COM's remote-object ping loop to be back idle (docs/270 §36)
export const BUSY_S = 60;
// when only workers in the ping loop are left: wait up to this much longer. The loop runs ~5.3 min after the process released
// its last out-of-process proxy (toy, TS3W's own DxDiag VRAM query at start-up and a WMI query: 321 s and 314-322 s), so the
// snapshot after a fresh load waits until about 6.5 min after the launch (docs/270 §39)
export const PING_S = 420;
// the ping-loop wait only while it can pay back: later jobs x (fresh - rewind) minus the busy wait already spent. chain-night-1118
// step 4 (asi 0.36.269, before DxDiagCache): 210 s for 1 later job that saves ~2 min = a loss. Since 0.36.270 [Rewind] Park=1
// forces DxDiagCache 2 (no DxDiag, no ping loop: chain-1117h bp-ddc-park1 settle busy 0 s, snapshot 6.5 s), so this caps old asis
export const pingBudgetS = (later = 1) => Math.max(0, Math.min(PING_S, Math.round(later * (FRESH_EST_MS - REWIND_EST_MS) / 1000) - BUSY_S));
// snapshot precondition (docs/270 §40): with the game paused and the probe agent out, no thread may start or end for
// STEADY_WINDOW_S in a row (transient workers end first), at most STEADY_S; else refused with the threads named, no snapshot
export const STEADY_S = 60, STEADY_WINDOW_S = 10;
const sum = (x: number[]) => x.reduce((a, b) => a + b, 0);
// dry run (plan) or end of a run (with rewinds/fresh: what happened, saved against this run's own fresh starts when it had any)
export function rewindSummary(x: { groups: number; members: number; jobs: number; planned?: number; rewinds?: number[]; fresh?: number[]; refused?: number; failed?: number }): string {
  const planned = x.planned ?? x.members - x.groups; // planned: per-job snapshot plans (docs/270 §51) start some group jobs fresh
  if (!x.rewinds) return `${planned} of ${x.jobs} jobs start from a rewind (${x.groups} groups); est. saving ~${Math.round((planned * (FRESH_EST_MS - REWIND_EST_MS) - x.groups * REWIND_EST_MS) / 60000)} min (fresh start ${FRESH_EST_MS / 1000} s, rewind ~${REWIND_EST_MS / 1000} s)`;
  const fresh = x.fresh ?? [], est = fresh.length ? sum(fresh) / fresh.length : FRESH_EST_MS, n = x.rewinds.length;
  return `rewind: ${n} of ${planned} planned jobs started from a rewind${n ? ` (${(sum(x.rewinds) / n / 1000).toFixed(1)} s each)` : ''}, ${x.refused ?? 0} refused, ${x.failed ?? 0} failed (fresh load instead); `
    + `~${Math.round((n * est - sum(x.rewinds)) / 60000)} min saved vs fresh starts (${Math.round(est / 1000)} s each: ${fresh.length ? `mean of this run's ${fresh.length} fresh starts` : 'estimate'})`;
}
export const startLine = (op: Op | null) => !op ? 'fresh' : op.code === 0 ? `rewind (${op.ms} ms)`
  : `${op.code === 2 ? 'rewind refused' : 'rewind failed'} -> fresh (${op.why.join('; ').slice(0, 200)})`;

// the bridge server's own reason when it gave a snapshot up (its cap, rewindMaxKeptMB); '' = none logged
export const bridgeGivenUp = (log64: string) => log64.split(/\r?\n/).filter(l => l.includes('[Rewind] The snapshot is given up')).pop()?.trim() ?? '';

export function rewindSession(pid: number, io: Io, dep = { serve, settleMs: 1000 }) {
  const s = dep.serve(pid, MODES['bridge-apply'].flags);
  let speed = 'normal', ap: string | undefined; // game speed and the autopilot's speed target before the snapshot (set_speed changes the target)
  const op = async (c: 'snapshot' | 'rewind'): Promise<Op> => {
    const t0 = Date.now(), why: string[] = [];
    const settleS = io.settleS ?? SETTLE_S;
    if (c === 'snapshot' && settleS > 0) { // combase's RPC cache workers end after 30 s idle: snapshot after they did (docs/270 §32)
      const st = await s.cmd(`settle ${settleS}`, settleS + 30);
      io.log(`rewind: settle ${Math.round((st.stats?.settleMs ?? 0) / 1000)} s, ${st.stats?.settleLeft ?? '?'} combase worker(s) left`);
    } else if (c === 'snapshot' && io.settleBusy) {
      for (const [secs, what] of [[BUSY_S, 'busy'], [pingBudgetS(io.later), 'ping loop']] as const) {
        if (!secs) { io.log(`rewind: settle ping loop skipped (it cannot pay back for ${io.later ?? 1} later job(s); asi without DxDiagCache?)`); break; }
        const st = await s.cmd(`settle ${secs} combase.dll busy`, secs + 30), left = st.stats?.settleLeft;
        io.log(`rewind: settle ${what} ${Math.round((st.stats?.settleMs ?? 0) / 1000)} s, ${left ?? '?'} combase worker(s) out of their idle wait${st.notes?.length ? ` (${st.notes.join('; ')})` : ''}`);
        // only workers lent to the remote-object ping loop left (docs/270 §39): it ends a few minutes after the last proxy release
        if (!left || st.stats?.settlePing !== left) break;
      }
    }
    if (c === 'snapshot') { speed = speedArg((await io.agent('time'))?.result?.speed); ap = (await io.agent('autopilot'))?.result?.speed; }
    const p = await s.cmd('park', 30); // before the pause: a route job waits for script ticks (docs/270 §21); held until the op ends
    if (p.code) why.push(`park: ${p.why.join('; ')}`);
    const ps = await io.agent('set_speed', { speed: 'pause' });
    if (!ps?.ok) { await s.cmd('plan', 300); return { code: 2, why: [...why, `pause: ${ps?.error ?? 'no answer'}`], ms: Date.now() - t0 }; } // plan ends the park hold
    await new Promise(r => setTimeout(r, dep.settleMs));
    const d = await io.get('fridadetach', 60000);
    // the agent unloads a little after the detach; the tool reads the 32-bit module list (tasklist /M sees only WOW64's) and
    // refuses when another Frida session keeps it loaded (docs/270 §36): then no op, the plan ends the park hold
    const g = await s.cmd(`gone ${GONE_S}`, GONE_S + 30);
    io.log(`rewind: probe agent out (${!d?.detached ? `detach: ${d?.error ?? 'no answer'}` : g.code ? g.why.join('; ') : `unloaded after ${((g.stats?.goneMs ?? 0) / 1000).toFixed(1)} s`})`);
    const sd = c === 'snapshot' && !g.code ? await s.cmd(`steady ${STEADY_S} ${STEADY_WINDOW_S}`, STEADY_S + 30) : null;
    if (sd) io.log(`rewind: thread set ${sd.code ? `not steady: ${sd.why.join('; ')}` : `steady after ${((sd.stats?.steadyMs ?? 0) / 1000).toFixed(1)} s (${sd.stats?.threads ?? '?'} threads)`}`);
    const stop = g.code ? g : sd?.code ? sd : null;
    if (stop) await s.cmd('plan', 300);
    const row = stop ? { ...stop, code: 2 } : await s.cmd(c, 300); // the tool's frida-agent module guard stays as the last check
    // code 3: the tool ended the game (TerminateProcess); an attach then only adds STATUS_PROCESS_IS_TERMINATING noise (0xc000010a)
    const a = row.code === 3 ? { attached: true } : await io.get('fridaattach', 60000);
    const ok = c === 'snapshot' ? row.code === 0 : rewindOk(row);
    if (row.code === 0 && !ok) row.why.push('memory hash differs from the snapshot');
    const code = ok ? 0 : row.code === 2 ? 2 : 3;
    if (!a?.attached) return { code: 3, why: [...row.why, `probe attach: ${a?.error ?? 'no answer'}`], ms: Date.now() - t0, row };
    if (code !== 3) {
      const sp = await io.agent('set_speed', { speed });
      if (sp?.ok && typeof ap === 'string') await io.agent('autopilot', { speed: ap });
      const st = await io.agent('game_state');
      if (!sp?.ok || !st?.ok || !st.result?.in_world) return { code: 3, why: [...row.why, `game does not answer after the ${c} (${sp?.error ?? st?.error ?? 'not in world'})`], ms: Date.now() - t0, row };
    }
    return { code, why: [...(code ? why : []), ...row.why], ms: Date.now() - t0, row };
  };
  // docs/270 §43: snapshot handles the game closed since; the tool's pin keeps each one open (read-only, no freeze)
  return { snapshot: () => op('snapshot'), rewind: () => op('rewind'), closed: () => s.cmd('closed', 60), quit: () => s.quit() };
}

async function selfCheck() {
  // grouping: equal keys, eligible, consecutive, >= 2
  const J = (id: string, k: string, x: any = {}) => ({ id, k, save: 'Baseline-BP-Spring', run: { profile: { minutes: 10 } }, ...x });
  const js = [J('a', 'A'), J('b', 'A'), J('c', 'A', { rewind: false }), J('d', 'A'), J('e', 'B'), J('f', 'B', { run: { repro: 'r' } }), J('g', 'B', { run: { script: ['x.ts'] } }), J('h', 'B')];
  const gs = rewindGroups(js, () => true, j => rewindBlock(j), j => j.k);
  assert.deepEqual(js.map(j => gs.get(j) ?? 0), [1, 1, 0, 0, 2, 2, 0, 0], 'a+b, e+f; c opts out, d and h alone, g a script');
  assert.equal(rewindGroups(js, () => false, j => rewindBlock(j), j => j.k).size, 0, 'rewind off: no groups');
  assert.equal(rewindGroups([J('a', 'A')], () => true, () => '', j => j.k).size, 0, 'one job: nothing to share');
  // rewindGroupBySave: the re-baseline block form (bp/ip/sv alternate) groups per save; barriers stay and are never crossed
  const bar = (j: any) => rewindBlock(j) || (j.stopQueueOnFail ? 'stopQueueOnFail' : '') || (/smoke/i.test(j.id) ? 'smoke job' : '');
  const rb = ['bp-1', 'ip-1', 'sv-1', 'ip-2', 'bp-2', 'ip-3', 'sv-2', 'ip-4'].map(id => J(id, id.split('-')[0]));
  const gb = groupBySave(rb, j => j.k, bar);
  assert.deepEqual(gb.map(j => j.id), ['bp-1', 'bp-2', 'ip-1', 'ip-2', 'ip-3', 'ip-4', 'sv-1', 'sv-2'], 'first-appearance key order, stable inside a key');
  assert.equal(bySaveGain(rb, gb, bar, j => j.k, false), 'rewindGroupBySave off: 0 -> 5 of 8 jobs start from a rewind when grouped (+5, ~9 min; 6 jobs move); set "rewindGroupBySave": true to use it');
  const wb = [J('bp-1', 'bp'), J('ip-1', 'ip'), J('gate', 'bp', { stopQueueOnFail: true }), J('bp-2', 'bp'), J('ip-2', 'ip'), J('ip-smoke', 'ip'), J('bp-3', 'bp'), J('bp-s', 'bp', { run: { script: ['x.ts'] } }), J('ip-5', 'ip'), J('bp-4', 'bp')];
  assert.deepEqual(groupBySave(wb, j => j.k, bar).map(j => j.id), ['bp-1', 'ip-1', 'gate', 'bp-2', 'ip-2', 'ip-smoke', 'bp-3', 'bp-s', 'ip-5', 'bp-4'], 'every segment already grouped: nothing moves across a gate, smoke or script job');
  const same = [J('a', 'A'), J('b', 'A')];
  assert.match(bySaveGain(same, groupBySave(same, j => j.k, bar), bar, j => j.k, true), /^rewindGroupBySave on: 1 -> 1 of 2 jobs .*\(\+0, ~0 min; 0 jobs move\)$/);
  for (const [x, re] of [[{ save: 'menu' }, /no save/], [{ ourMods: false }, /ts3native/], [{ d3d9Dll: 'x.dll' }, /bridge/], [{ callSites: true }, /callSites/], [{ ini: { 'ProbeSnap.CallSites': 1 } }, /int3/],
    [{ run: { profile: { minutes: 5, travel: 'egypt' } } }, /travel/], [{ run: { profile: { minutes: 5, repros: ['a'] } } }, /frames/], [{ run: { matrix: [] } }, /run\.matrix/],
    [{ run: { saveReload: [] } }, /run\.saveReload/], [{ run: { age: {} } }, /run\.age/], [{ run: { profile: { minutes: 5, story: {} } } }, /story/]] as const)
    assert.match(rewindBlock(J('x', 'A', x)), re, JSON.stringify(x));
  assert.match(rewindBlock(J('x', 'A'), true), /ts3native/, 'vanilla');
  assert.equal(rewindBlock(J('x', 'A', { run: { repro: 'r' } })), '');
  // menu-prefix groups (docs/270 §42): real step shapes of clouded-born-* / recloud-* (load, Play, quit, load, [hold], Play)
  const load = (w: string) => ({ cmd: 'load_world', args: { file: `${w}.world`, state: 'PlayFlow' } }), play = { cmd: 'picker_play', args: {} };
  const bc = (a: string, note = '') => ({ cmd: 'reflect_call', args: { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [a] }, note });
  const g1 = (w: string) => [{ cmd: 'game_state' }, { cmd: 'dialog_expect' }, load(w), play], menu = { cmd: 'main_menu' };
  const born = (w: string, ...tail: any[]) => [...g1(w), bc('status'), menu, load(w), bc('hold'), play, bc('status'), ...tail];
  const recl = (w: string, ...tail: any[]) => [...g1(w), bc('status'), menu, load(w), play, ...tail];
  assert.deepEqual(playCuts(born('SV')), [4, 9]);
  // reload while holding a snapshot (docs/370 §220.3a): steps from the cut on; the born prefix (cut 9) holds none, cut 4 does
  assert.equal(reloadStepAfter(born('SV', bc('x')), 9), '', 'cut after the born Play: the reload is in the prefix');
  assert.equal(reloadStepAfter(born('SV', bc('x')), 4), 'step 5 main_menu', 'cut after the first Play: menu + load follow');
  assert.equal(reloadStepAfter([...g1('SV'), { ...play, soft: true }, bc('x')], 4), '', 'a soft Play loads nothing');
  assert.equal(reloadStepAfter([load('SV'), bc('x')], 0), 'step 0 ' + load('SV').cmd, 'no cut (save job): any load counts');
  assert.equal(reloadStepAfter([{ cmd: 'travel_to' }], 0), 'step 0 travel_to');
  assert.equal(groupCut([born('SV', bc('npcpick')), born('SV', bc('recloud'))]), 9, 'same born game: cut after the born Play');
  assert.equal(groupCut([born('SV', bc('a')), recl('SV', bc('b'))]), 4, 'hold vs no hold: cut after the first Play');
  assert.equal(groupCut([[...g1('SV'), bc('status', 'x'), menu, load('SV'), bc('hold'), play], born('SV')]), 9, 'notes do not split the prefix');
  assert.equal(groupCut([born('SV'), [...g1('SV'), bc('status'), menu, load('SV'), bc('hold'), { ...play, soft: true }, bc('status')]]), 4, 'mutation: a soft Play is no cut');
  assert.equal(groupCut([born('SV'), born('BP')]), 0, 'mutation: other world, nothing shared');
  assert.equal(groupCut([born('SV')]), 9, 'one list: its deepest cut');
  assert.deepEqual(playCuts([...g1('SV'), { cmd: 'clouded_sweep' }, play]), [4], 'no cut after a sweep');
  assert.deepEqual(playCuts([...g1('SV'), { ...play, soft: true }]), [4], 'a soft Play is no cut');
  assert.notEqual(prefixKey(born('SV')), prefixKey(born('BP')));
  assert.equal(prefixKey(born('SV')), prefixKey(recl('SV')), 'first-load key shared by born and recloud repros');
  assert.equal(prefixKey([{ cmd: 'game_state' }, load('SV')]), '', 'no Play: no key');
  const MJ = (id: string, x: any = {}) => ({ id, save: 'menu', clearUserDirs: ['ts3native/lw/clouded/skip'], run: { repro: id }, ...x });
  assert.equal(rewindBlock(MJ('m'), false, born('SV')), '', 'menu repro with a Play: may rewind');
  assert.match(rewindBlock(MJ('m')), /no save/, 'mutation: steps not given -> as before');
  assert.match(rewindBlock(MJ('m'), false, [load('SV')]), /picker_play/, 'no Play step');
  assert.equal(rewindBlock(MJ('m', { sweepRewind: true }), false, born('SV')), '', 'a sweep may join a group (it starts from the rewind, then drops the snapshot)');
  { // no snapshot over a load (fold-tests-by-world): a job that leaves the world ends the chain of rewinds; 'leave' only for a marked final
    const pre = born('SV').slice(0, groupCut([born('SV')])), c = pre.length, sv = { cmd: 'save_game' }, mm = { cmd: 'main_menu' }, ls = { cmd: 'load_save' };
    for (const x of [mm, ls, { cmd: 'travel_vacation' }, { cmd: 'clouded_sweep' }]) {
      assert.equal(leavesWorld([...pre, x], c), true, x.cmd);
      assert.equal(snapPlan({ cut: c, steps: [...pre, x] }, { cut: c, steps: pre }), 'fresh', `mutation: rewind after ${x.cmd}`);
    }
    assert.equal(leavesWorld(pre, c), false, 'the loads of the prefix itself do not count');
    assert.equal(snapPlan({ cut: c, steps: pre }, { cut: c - 1, steps: pre }), 'fresh', 'mutation: a want cut below the held one starts fresh, never derives backwards');
    assert.equal(snapCut([{ cmd: 'x' }, { cmd: 'y', snapshot: 'S2' }, { cmd: 'picker_play', args: {} }, { cmd: 'z' }], 'S2'), 0, 'mutation: a marker before the first Play is no in-world point');
    assert.equal(leavesWorld([...pre, sv], c), false, 'a save alone stays in the world');
    const fin = (t: string) => [...pre, sv, mm, { ...ls, snapshot: 'Final' }, bc(t)], fc = snapCut(fin('a'), 'Final');
    assert.equal(fc, c + 3);
    assert.equal(snapPlan({ cut: c, steps: pre }, { cut: fc, steps: fin('a'), leave: true }), 'leave');
    assert.equal(snapPlan({ cut: c, steps: pre }, { cut: fc, steps: fin('a') }), 'fresh', 'not marked: as before');
    assert.equal(snapPlan({ cut: fc, steps: fin('a'), leave: true }, { cut: fc, steps: fin('b'), leave: true }), 'rewind', 'the second final rewinds to after the reload');
  }
  assert.match(rewindBlock(MJ('m'), false, [...born('SV'), { cmd: 'load_save', args: { file: 'x.sims3' } }]), /loads a save/);
  const mjs = [MJ('sv1'), MJ('sv2'), MJ('sv3'), MJ('bp1'), MJ('bp2'), MJ('dv1'), MJ('sv4', { sweepRewind: true })];
  const stepsOf: Record<string, any[]> = { sv1: born('SV'), sv2: recl('SV'), sv3: born('SV', bc('x')), bp1: born('BP'), bp2: born('BP', bc('y')), dv1: born('DV'), sv4: born('SV') };
  const mg = rewindGroups(mjs, () => true, j => rewindBlock(j, false, stepsOf[j.id]), j => prefixKey(stepsOf[j.id]));
  assert.deepEqual(mjs.map(j => mg.get(j) ?? 0), [1, 1, 1, 2, 2, 0, 0], 'one group per world; a lone world stays fresh; sv4 is not beside its world');
  assert.equal(groupCut(mjs.filter(j => mg.get(j) === 1).map(j => stepsOf[j.id])), 4);
  assert.equal(groupCut(mjs.filter(j => mg.get(j) === 2).map(j => stepsOf[j.id])), 9);
  // two-level snapshots (docs/270 §51): S1 / S2 (marker) / S2b on the real shapes; plans between neighbours, each mutation fails
  const s2 = (w: string, ...tail: any[]) => [...g1(w), bc('status'), { cmd: 'set_speed' }, { cmd: 'recloud_all' }, { ...bc('status'), snapshot: 'S2' }, ...tail];
  assert.deepEqual([snapCut(born('SV'), 'S1'), snapCut(born('SV'), 'S2b'), snapCut(born('SV'), 'S2'), snapCut(recl('SV'), 'S2b'), snapCut(s2('SV'), 'S2'), snapCut(s2('SV'), 'S2b')], [4, 9, 0, 8, 8, 0]);
  assert.equal(snapCut([{ ...g1('SV')[0], snapshot: 'S2' }, ...g1('SV').slice(1)], 'S2'), 0, 'mutation: a marker before the first Play is no point');
  assert.equal(snapCut([...g1('SV'), bc('status'), { ...play, soft: true }], 'S2b'), 0, 'soft Play: no born point');
  const at = (st: any[], n: SnapName): Snap => ({ cut: snapCut(st, n), steps: st });
  assert.equal(snapPlan(at([...g1('SV'), bc('x')], 'S1'), at(recl('SV', bc('y')), 'S1')), 'rewind', 'S1 shared by an in-world and a recloud repro');
  assert.equal(snapPlan(at(born('SV', bc('x')), 'S1'), at(recl('SV', bc('y')), 'S1')), 'fresh', 'a born repro leaves S1 through the menu: no snapshot over it');
  assert.equal(snapPlan(at(g1('SV'), 'S1'), at(s2('SV'), 'S2')), 'derive', 'S1 -> S2: in-world steps only');
  assert.equal(snapPlan(at(s2('SV', bc('a')), 'S2'), at(s2('SV', bc('b')), 'S2')), 'rewind');
  assert.equal(snapPlan(at(s2('SV'), 'S2'), at(born('SV'), 'S1')), 'fresh', 'back to S1 after S2: one slot, fresh');
  assert.equal(snapPlan(at(g1('SV'), 'S1'), at(born('SV'), 'S2b')), 'fresh', 'mutation: S1 -> S2b reloads the world: fresh, never derived');
  assert.equal(snapPlan(at(s2('SV'), 'S2'), at(born('SV'), 'S2b')), 'fresh');
  assert.equal(snapPlan(at(born('SV'), 'S2b'), at(recl('SV'), 'S2b')), 'fresh', 'hold vs no hold: other born state');
  assert.equal(snapPlan(at(born('SV'), 'S2b'), at(born('SV', bc('z')), 'S2b')), 'rewind');
  assert.equal(snapPlan(at(g1('SV'), 'S1'), at(s2('BP'), 'S2')), 'fresh', 'mutation: other world');
  assert.equal(snapPlan(at([...g1('SV'), bc('other')], 'S1'), at([...g1('SV'), bc('status'), { ...bc('status'), snapshot: 'S2' }], 'S2')), 'derive', 'held own steps do not matter');
  assert.equal(snapPlan(at(born('SV'), 'S1'), { cut: 0, steps: [] }), 'fresh');
  assert.equal(snapPlan(undefined, at(born('SV'), 'S1')), 'fresh');
  assert.deepEqual([stepRange(undefined, 9), stepRange('0:4', 9), stepRange('4:', 9), stepRange(':', 9)], [[0, 9], [0, 4], [4, 9], [0, 9]]);
  for (const v of ['4', '5:4', '0:10', 'a:b']) assert.throws(() => stepRange(v, 9), /--steps/, v);
  // rewindRequire on the row strings queue.ts writes (real lines: chain-1117h park pair, chain-night-1118 step 4)
  assert.equal(rewindRequireFail('snapshot', { snapshot: 'taken (6461 ms)' }), '');
  assert.match(rewindRequireFail('snapshot', { snapshot: 'refused: thread set not steady for 10 s within 60 s; last change: 59696 (start msvcr80.dll+29e1) ended;' }), /not steady/);
  assert.match(rewindRequireFail('snapshot', {}), /no snapshot/);
  assert.equal(rewindRequireFail('rewind', { start: 'rewind (9247 ms)' }), '');
  assert.match(rewindRequireFail('rewind', { start: 'rewind refused -> fresh (thread 59696 (start msvcr80.dll+29e1) exited after the snapshot)' }), /exited after the snapshot/);
  assert.match(rewindRequireFail('rewind', { start: 'fresh' }), /start fresh/);
  // mg above: sv1 sv2 sv3 group 1, bp1 bp2 group 2, dv1 and sv4 no group
  assert.deepEqual(mjs.map(j => rewindRequireUnmet(mjs, mg, j, 'snapshot')), [false, false, true, false, true, true, true]);
  assert.deepEqual(mjs.map(j => rewindRequireUnmet(mjs, mg, j, 'rewind')), [true, false, false, true, false, true, true]);
  // modes
  assert.equal(parseRewindMode(undefined), REWIND_DEFAULT);
  assert.throws(() => parseRewindMode('on'), /auto/);
  assert.equal(queueRewind({ rewind: 'auto', jobs: [] }, {}), 'auto');
  assert.equal(queueRewind({ rewind: 'auto', jobs: [] }, { TS3_REWIND: 'off' }), 'off');
  assert.equal(queueRewind([], { TS3_REWIND: 'auto' }), 'auto');
  assert.equal(queueRewind({ jobs: [] }, {}, 'auto'), 'auto', 'player-rewind Bin: default auto');
  assert.equal(queueRewind({ rewind: 'off', jobs: [] }, {}, 'auto'), 'off', 'a queue opt-out wins over the default');
  assert.equal(queueRewind({ jobs: [] }, { TS3_REWIND: 'off' }, 'auto'), 'off');
  // readiness, on the real lines (rewind-bridge-1115 bp-rewind-bridge-apply ts3native.log, Bin bridge.conf of the install copy)
  const park = '[Rewind] Park on: the route worker parks in its idle wait when Local\\rewind-ts3n-59840 asks';
  const off = '[Rewind] Offline on: 18 wininet imports of TS3W.exe turned away, 1 left (InternetCrackUrlA only expected); TSLHost.dll not loaded (no internet session, no wininet pool work for EA online code)';
  const logOk = `ts3native 0.36.261-lanes1 2026-11-15 09:44:15\r\n${park}\r\n${off}\r\n`, conf = 'serverChannelMemSize = 72MB\r\n\r\nrewindMode = True\r\n';
  assert.equal(rewindReady({ exe: true, conf, bridgeRuns: true, log: logOk }), '');
  assert.match(rewindReady({ exe: false, conf, bridgeRuns: true, log: logOk }), /build\.cmd/);
  assert.match(rewindReady({ exe: 'stale', conf, bridgeRuns: true, log: logOk }), /older than .*build\.cmd/);
  { // content check on the real source line and the real 11-26 exe usage (its queue answer at 12-07 03:54:59): newer mtime, other commands = stale
    const newLine = '    else printf("result {\\"op\\":\\"?\\",\\"code\\":1,\\"why\\":[\\"commands: snapshot | rewind | plan | ticks <n> | settle <s> [module] [busy] | steady <s> [window] | gone <s> | park | closed | quit\\"]}\\n"), fflush(stdout);';
    const oldUsage = 'commands: snapshot | rewind | plan | ticks <n> | settle <s> [module] [busy] | steady <s> [window] | gone <s> | park | quit';
    assert.equal(serveCommands(newLine), 'commands: snapshot | rewind | plan | ticks <n> | settle <s> [module] [busy] | steady <s> [window] | gone <s> | park | closed | quit');
    assert.equal(serveCommands('printf("usage: rewind-spike selftest <rewind-toy.exe>\\n");'), null, 'no serve line: no content check');
    const { mkdtempSync, mkdirSync, writeFileSync, rmSync } = await import('node:fs'), { tmpdir } = await import('node:os');
    const d = mkdtempSync(join(tmpdir(), 'qrw-exe-')), x = join(d, 'out', 'rewind-spike.exe');
    try {
      mkdirSync(join(d, 'out')); writeFileSync(join(d, 'rewind-spike.cpp'), newLine);
      writeFileSync(x, Buffer.concat([Buffer.from([0x4D, 0x5A, 0, 1]), Buffer.from(`result {"op":"?","code":1,"why":["${oldUsage}"]}`, 'latin1')]));
      assert.equal(rewindExeState(x), 'stale', 'copied older exe (newer mtime, no `closed`): stale');
      writeFileSync(x, Buffer.from(`\0${serveCommands(newLine)}"]}\n\0`, 'latin1'));
      assert.equal(rewindExeState(x), true, 'exe with the source command list: ok');
    } finally { rmSync(d, { recursive: true, force: true }); }
  }
  assert.match(rewindReady({ exe: true, conf: 'serverChannelMemSize = 72MB\n# rewindMode = True\n', bridgeRuns: true, log: logOk }), /apex-rewind/);
  assert.match(rewindReady({ exe: true, conf: null, bridgeRuns: true, log: logOk }), /apex-rewind/);
  assert.match(rewindReady({ exe: true, conf, bridgeRuns: false, log: logOk }), /NvRemixBridge/);
  assert.match(rewindReady({ exe: true, conf, bridgeRuns: true, log: off }), /Park on/);
  assert.match(rewindReady({ exe: true, conf, bridgeRuns: true, log: park }), /Offline on/);
  assert.ok(!PARK_ON.test('FAIL [Rewind] Park: mapping Local\\rewind-ts3n-1 (err 5)') && !OFFLINE_ON.test('; [Rewind] Offline on: comment'), 'non-matches');
  // result rows (real serve lines of the same job, 2026-11-15 20:30) and what the queue does with each code
  const good = parseRow('result {"op":"rewind","code":0,"why":[],"ms":{"park":110,"freeze":25,"plan":38.7,"handles":0.1,"map":2,"memory":498.7,"writeWatch":255,"threads":2,"verify":903.3,"resume":0.9},"stats":{"hashEqual":1}}')!;
  const refused = parseRow('result {"op":"rewind","code":2,"why":["thread 39152 (start 77e34e70) exited after the snapshot"],"ms":{"park":109.8,"freeze":7.4,"plan":35.7},"stats":{}}')!;
  const ended = parseRow('result {"op":"rewind","code":3,"why":["no clear answer to the rewind op: the bridge server state is unknown (target ended)"],"ms":{},"stats":{}}')!;
  assert.deepEqual([rewindOk(good), rewindOk(refused), rewindOk(ended), rewindOk({ ...good, stats: { hashEqual: 0 } })], [true, false, false, false]);
  const sw = { patches: { unseenpark: true, jit: false }, native: { routeworker: 1, kduncutceil: 0 } };
  assert.deepEqual(switchDiff(sw, sw), []);
  assert.deepEqual(switchDiff(sw, { patches: { unseenpark: false }, native: { routeworker: 1, kduncutceil: 1 } }), ['unseenpark true -> false', 'kduncutceil 0 -> 1'], 'missing reads not counted');
  assert.equal(rewindSummary({ groups: 2, members: 7, jobs: 9 }), '5 of 9 jobs start from a rewind (2 groups); est. saving ~9 min (fresh start 120 s, rewind ~8 s)');
  assert.equal(rewindSummary({ groups: 1, members: 3, jobs: 3, rewinds: [4000, 6000], fresh: [150000], refused: 0, failed: 0 }),
    'rewind: 2 of 2 planned jobs started from a rewind (5.0 s each), 0 refused, 0 failed (fresh load instead); ~5 min saved vs fresh starts (150 s each: mean of this run\'s 1 fresh starts)');
  assert.match(rewindSummary({ groups: 1, members: 2, jobs: 2, rewinds: [], fresh: [], refused: 1, failed: 0 }), /^rewind: 0 of 1 planned jobs started from a rewind, 1 refused, .* ~0 min saved .*estimate\)$/);
  assert.equal(startLine(null), 'fresh');
  assert.equal(bridgeGivenUp('a\r\n12:00 [Rewind] The snapshot is given up, it keeps 1024 MB alive (rewindMaxKeptMB)\r\nb\r\n'), '12:00 [Rewind] The snapshot is given up, it keeps 1024 MB alive (rewindMaxKeptMB)');
  assert.equal(bridgeGivenUp('nothing'), '');
  assert.equal(startLine({ code: 0, why: [], ms: 4100 }), 'rewind (4100 ms)');
  assert.equal(startLine({ code: 2, why: refused.why, ms: 900 }), 'rewind refused -> fresh (thread 39152 (start 77e34e70) exited after the snapshot)');
  assert.match(startLine({ code: 3, why: ended.why, ms: 900 }), /^rewind failed -> fresh \(no clear answer/);
  assert.deepEqual(['Pause', 'Normal', 'Double', 'Triple', undefined].map(speedArg), ['pause', 'normal', 'fast', 'ultra', 'normal']);
  // the op sequence on fakes: park, pause, detach, op, attach, speed back, game_state; and the fallback paths
  const run = async (rows: Row[], o: { attach?: boolean; inWorld?: boolean; pause?: boolean; settleS?: number; settleBusy?: boolean; gone?: Row; steady?: Row } = {}) => {
    const calls: string[] = [];
    const fake = (_pid: number, _f: string[]) => ({ cmd: async (c: string) => { calls.push(`tool ${c}`); return c === 'park' ? { op: 'park', code: 0, why: [] } : c.startsWith('settle') ? { op: 'settle', code: 0, why: [], stats: { settleMs: 31000, settleLeft: 0 } } : c.startsWith('gone') ? (o.gone ?? { op: 'gone', code: 0, why: [], stats: { goneMs: 400 } }) : c.startsWith('steady') ? (o.steady ?? { op: 'steady', code: 0, why: [], stats: { steadyMs: 10000, threads: 60 } }) : c === 'plan' ? { op: 'plan', code: 0, why: [] } : rows.shift()!; }, quit: async () => 0 });
    const io: Io = { settleS: o.settleS, settleBusy: o.settleBusy, log: () => {}, get: async (p: string) => { calls.push(p); return p === 'fridadetach' ? { detached: true } : { attached: o.attach !== false }; },
      agent: async (c: string, a?: any) => { calls.push(`${c}${a?.speed ? ` ${a.speed}` : ''}`); return c === 'time' ? { ok: true, result: { speed: 'Triple' } } : c === 'autopilot' ? { ok: true, result: { speed: 'none' } } : c === 'game_state' ? { ok: true, result: { in_world: o.inWorld !== false } } : { ok: c !== 'set_speed' || a.speed !== 'pause' || o.pause !== false, error: 'game speed is locked' }; } };
    const s = rewindSession(1, io, { serve: fake as any, settleMs: 0 });
    return { snap: await s.snapshot(), rew: rows.length ? await s.rewind() : null, calls };
  };
  const snapRow = parseRow('result {"op":"snapshot","code":0,"why":[],"ms":{"park":150.3,"freeze":37.9,"copy":1645.7,"handles":5.1,"views":953.5,"resume":0.5},"stats":{}}')!;
  const a = await run([snapRow, good]);
  assert.deepEqual([a.snap.code, a.rew!.code], [0, 0]);
  assert.deepEqual(a.calls.slice(0, 13), ['tool settle 40', 'time', 'autopilot', 'tool park', 'set_speed pause', 'fridadetach', `tool gone ${GONE_S}`, `tool steady ${STEADY_S} ${STEADY_WINDOW_S}`, 'tool snapshot', 'fridaattach', 'set_speed ultra', 'autopilot none', 'game_state'], 'speed and autopilot target read first, put back after');
  assert.deepEqual((await run([{ ...snapRow }, refused])).rew!.code, 2, 'refused: fresh, nothing changed');
  assert.ok(!(await run([{ ...snapRow }, good], { settleS: 0 })).calls.some(c => c.startsWith('tool settle')), 'combase patched: no settle');
  const busy = (await run([{ ...snapRow }, good], { settleS: 0, settleBusy: true })).calls;
  assert.deepEqual([busy[0], busy.filter(c => c.startsWith('tool settle')).length], [`tool settle ${BUSY_S} combase.dll busy`, 1], 'combase patched: settle until the cache workers are idle, before the snapshot only');
  // a worker still out of its idle wait after BUSY_S: one more settle only when every one left is in the ping loop (docs/270 §39)
  const settleRuns = async (rows: Row[], later = 4) => {
    const calls: string[] = [], logs: string[] = [];
    const fake = (_pid: number, _f: string[]) => ({ cmd: async (c: string) => { calls.push(c); return c.startsWith('settle') ? rows.shift()! : c.startsWith('gone') ? { op: 'gone', code: 0, why: [], stats: { goneMs: 1 } } : { op: c, code: 0, why: [] }; }, quit: async () => 0 });
    const io: Io = { settleS: 0, settleBusy: true, later, log: m => logs.push(m), get: async (p: string) => p === 'fridadetach' ? { detached: true } : { attached: true },
      agent: async (c: string) => c === 'game_state' ? { ok: true, result: { in_world: true } } : { ok: true, result: { speed: 'Normal' } } };
    await rewindSession(1, io, { serve: fake as any, settleMs: 0 }).snapshot();
    return { settles: calls.filter(c => c.startsWith('settle')), logs: logs.filter(l => l.startsWith('rewind: settle')) };
  };
  // the stats as the tool prints them (settle busy on the probe target after a DxDiag query, 2026-11-17)
  const pingRow = parseRow('result {"op":"settle","code":0,"why":[],"notes":["1 combase.dll thread(s) still out of their idle wait after 60 s: 43344 (in NtWaitForMultipleObjects count 1 alertable 0, the remote-object ping loop); the snapshot is taken anyway (a rewind refuses if one is back idle)"],"ms":{},"stats":{"settleMs":60078,"settleLeft":1,"settlePing":1}}')!;
  const idleRow: Row = { op: 'settle', code: 0, why: [], stats: { settleMs: 120000, settleLeft: 0, settlePing: 0 } } as any;
  const otherRow: Row = { op: 'settle', code: 0, why: [], stats: { settleMs: 60000, settleLeft: 2, settlePing: 1 } } as any;
  let sr = await settleRuns([pingRow, idleRow]);
  assert.deepEqual(sr.settles, [`settle ${BUSY_S} combase.dll busy`, `settle ${pingBudgetS(4)} combase.dll busy`], 'ping loop only: wait longer (4 later jobs)');
  assert.deepEqual([pingBudgetS(0), pingBudgetS(1), pingBudgetS(4), pingBudgetS(12)], [0, 52, 388, PING_S], 'wait only what the later jobs pay back');
  const one = await settleRuns([pingRow], 0);
  assert.deepEqual([one.settles.length, /skipped/.test(one.logs[1] ?? '')], [1, true], 'no later job to pay for it: no ping-loop wait');
  assert.match(sr.logs[1], /^rewind: settle ping loop 120 s, 0 combase worker/);
  sr = await settleRuns([otherRow]);
  assert.deepEqual(sr.settles, [`settle ${BUSY_S} combase.dll busy`], 'another wait left: no longer wait (it would refuse anyway)');
  sr = await settleRuns([{ ...idleRow, stats: { settleMs: 2000, settleLeft: 0, settlePing: 0 } } as any]);
  assert.deepEqual(sr.settles.length, 1, 'idle at once: one settle');
  // ts3native log line formats (RewindCombaseKeep; offset as on combase 10.0.26100.9818)
  assert.ok(COMBASE_KEPT.test('[Rewind] combase keepalive: patched (combase 10.0.26100.9818, CRpcThread::WorkerLoop idle wait at +e78bf: 30 s -> INFINITE, this process only)'));
  assert.ok(!COMBASE_KEPT.test('[Rewind] combase keepalive: pattern not found, settle wait used (combase 10.0.26100.9818, 0 matches)'));
  const e3 = await run([{ ...snapRow }, ended]);
  assert.deepEqual(e3.rew!.code, 3, 'ended: kill + fresh');
  assert.equal(e3.calls.filter(c => c === 'fridaattach').length, 1, 'ended: no probe attach to the ended game (only after the snapshot)');
  assert.deepEqual((await run([{ ...snapRow }, { ...good, stats: { hashEqual: 0 } }])).rew!.code, 3, 'hash differs: kill + fresh');
  assert.equal((await run([{ ...snapRow }], { attach: false })).snap.code, 3, 'probe not back: kill');
  assert.equal((await run([{ ...snapRow }], { inWorld: false })).snap.code, 3, 'game does not answer: kill');
  // a Frida session left in the game (docs/270 §36, the kept frames session): refused before the op, park released, agent back
  const still = parseRow('result {"op":"gone","code":2,"why":["module frida-agent.dll is still loaded 30 s after the probe detached: another Frida session is in the game (a kept frames session?)"],"notes":[],"ms":{},"stats":{"goneMs":30012}}')!;
  const st = await run([{ ...snapRow }, good], { gone: still });
  assert.deepEqual([st.snap.code, st.snap.why[0], st.calls.includes('tool snapshot'), st.calls.filter(c => c === 'tool plan').length, st.calls.includes('fridaattach')],
    [2, still.why[0], false, 2, true], 'agent still loaded: refused (code 2) before the snapshot and the rewind, park ended by a plan, probe back');
  // a transient thread never ends (docs/270 §40): refused before the snapshot, named, park ended by a plan, probe back
  const moving = parseRow('result {"op":"steady","code":2,"why":["thread set not steady for 10 s within 60 s; last change: 59696 (start msvcr80.dll+29e1) ended;"],"notes":[],"ms":{},"stats":{"steadyMs":60010,"threads":61}}')!;
  const mv = await run([{ ...snapRow }, good], { steady: moving });
  assert.deepEqual([mv.snap.code, mv.snap.why[0], mv.calls.includes('tool snapshot'), mv.calls.includes('fridaattach')], [2, moving.why[0], false, true], 'not steady: no snapshot');
  assert.equal(a.calls.filter(c => c.startsWith('tool steady')).length, 1, 'steady before the snapshot only, not before a rewind');
  const np = await run([{ ...snapRow }], { pause: false });
  assert.deepEqual([np.snap.code, np.calls.includes('tool plan'), np.calls.includes('fridadetach')], [2, true, false], 'pause refused: park released by a plan, nothing detached');
  console.log('queue-rewind self-check ok (grouping, blocks, readiness on real lines, op order and every fallback path)');
}

const [cmd, arg] = process.argv.slice(2);
if (import.meta.filename === resolve(process.argv[1] ?? '')) {
  if (cmd === '--self-check') await selfCheck();
  else if (cmd === 'state' && arg) console.log(queueRewind(JSON.parse(readFileSync(arg, 'utf8'))) === 'auto' && existsSync(EXE) ? 'apex-rewind' : 'apex');
  else { console.error('usage: node tools/harness/queue-rewind.ts --self-check | state <queue.json>'); process.exit(2); }
}

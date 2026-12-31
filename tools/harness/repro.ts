// Repro library runner: reproduce a bug on demand from a saved situation, then check whether a fix handles it.
//   node tools/harness/repro.ts list
//   node tools/harness/repro.ts run <id> [--no-load] [--set a=true,b=false]   (needs the probe server; loads the entry's save unless --no-load)
//   node tools/harness/repro.ts run-many <id,id,...> [--no-load] [--set ...]  several repros in one load: same save, areas at
//     least 150 m apart and no shared Sims, else the conflicting ones are left for another batch; all watched together
// Entries live in tools/harness/repros.json: { id, bug, fix, save, steps: [{cmd, args, waitS?}], watch, expect }.
//   watch.kind "stuck":  watch these Sims (or all, if "sims" is empty) for watch.minutes; PASS when none is stuck
//                        (same spot and interaction for 6 checks of 30 s, or routing without moving for 3).
//   watch.kind "counter": PASS when patches.<watch.counter> rose by at least watch.min within watch.minutes.
//   watch.kind "native": PASS when the ts3native counter deltas (steps + watch.minutes) meet every watch.checks entry.
// Steps are agent commands (place_sim, sim_go_home, do_interaction, patches {name:false}, ...), run in order.
import { execFileSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { mayBeStuck } from './stuck-rule.ts';
import { logTail, stallGuard, watchGame } from './game-alive.ts';
import { BIN, GAME_EXE } from './game-exe.ts';
import { cloudedSweep, type Deps as SweepDeps } from './clouded-sweep.ts';
import { venueGated } from './sweep-venues.ts';
import { recloudAll } from './recloud-all.ts';
import { COMBASE_KEPT, rewindExeState, rewindReady, rewindSession, SETTLE_S, stepRange } from './queue-rewind.ts';
import { recloudFree } from './recloud-free.ts';
import { cameraAway } from './camera-pose.ts';
import { pidOf } from './rewind-smoke.ts';
import { readSwitches } from './session-reuse.ts';
import { logMatchAnswer, mustMatchFail, mustMatchOnPoll, mustMatchRetry, valueWindowStep, verdictFail, stepFailText } from './fixes-require.ts';
import { armWait, menuReload, classifyRefusal, hollowTag, ignoredKeys, showKeys as show, MENU_LOCKED, MODAL_MAX_S, menuDrop, modalStuck, progressBad, progressSignal, progressStuck, sameStuck, softGate, loadNotSent, softVerdict, untilAll, untilMenuSettled, untilUnlocked } from './repro-loop.ts';
import { runTiers, TIER_HOLLOW } from './tiers.ts';
import { deleteScratch, noSave, keepSave, stageSave, claimSave, exitClaimed, sweepClaimed } from './scratch-files.ts';
import { farFail, fillStep, keepLoad, keepOpen, keepStore, keepVars, movesSeen, newMoves, walkTarget } from './walk-target.ts';
import { npcLedger } from './npc-ledger.ts';
import { liveTour } from './live-tour.ts';
import { festivalRead } from './festival-read.ts';
import { routeSave, saveHashStep } from './save-hash.ts';
import { carryDiffStep } from './carry-diff.ts';
import { lotCensusStep, lotRoutesStep, saveLotStep, type LotStore } from './lot-check.ts';
import { newGame } from './new-game.ts';
import { missingSave, startSave } from './save-written.ts';
import { alarmcarryStep } from './alarmcarry-check.ts';
import { hhStep } from './hhcleanup-check.ts';
import { pageFilesBack, pageFilesStep, type PageMark } from './page-files.ts';
const saveHashes = new Map<string, string>(); // save_hash labels (clouded carry-save queue e)
import { homedir } from 'node:os';
import { probeReader, readLine } from './read-chain.ts';
import { clockSteps, notWritten, retryStep, rereadVerdict, saveRefused } from './setup-retry.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const USER = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
const pageMark: PageMark = {}, startedAt = Date.now(); // page_files (page-files.ts)
const lotCounts: LotStore = new Map(); // lot_census / save_lot labels (lot-check.ts)
const lotRoutes = new Map(); // lot_routes labels
const LIB = JSON.parse(readFileSync(join(ROOT, 'tools', 'harness', 'repros.json'), 'utf8')) as any[];
const [cmd, id] = process.argv.slice(2);
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
const stamp = () => new Date().toISOString().slice(11, 19);
let logStart = 0; try { logStart = statSync(join(BIN, 'ts3native.log')).size; } catch { /* no log yet */ }
// "log_match" {match} runs here: the regex over this run's whole ts3native.log text, so a back reference can tie two lines to one Sim and
// lot (a world-wide counter cannot). Answers "log_match: <last matched line>" or "log_match: none"; also as an until command.
// mutant: ["log_match reads lines from before the run", "logTail(1 << 24, logStart)", "logTail(1 << 24, 0)"]
const logMatch = (match: string) => ({ ok: true, result: logMatchAnswer(logTail(1 << 24, logStart), match) });
const valueMarks = new Map<string, number>(); // value_mark / value_check windows (fixes-require.ts valueWindowStep)
// timeoutS: a step's own reply timeout, as profile-world.ts. A forced step may wait inside EA's code: curing a vampire rebuilds the outfits
// (12 s), a route plan in the agent's task polls up to 1000 frames (r22-w1). After 8 s it counted as hung and took the repros behind it along.
const ag = async (c: string, args?: object, timeoutS = /_(force|saveload)$/.test(c) ? 60 : 8): Promise<any> => {
  if (c === 'log_match') return logMatch((args as { match: string }).match);
  const q = new URLSearchParams({ cmd: c, timeout: String(timeoutS * 1000) });
  if (args) q.set('args', JSON.stringify(args));
  try { return await (await fetch(`http://127.0.0.1:47891/agent?${q}`, { signal: AbortSignal.timeout(Math.max(20000, timeoutS * 1000 + 5000)) })).json(); } catch (e) { return { ok: false, error: String(e) }; }
};

if (cmd === 'list' || !cmd) {
  for (const r of LIB) console.log(`${r.id.padEnd(28)} ${r.save.padEnd(26)} ${r.bug}`);
  process.exit(0);
}
// run-many: merge compatible entries into one virtual entry (one save, areas apart, no shared Sims)
let r: any;
if (cmd === 'run-many') {
  const want = (id ?? '').split(',').map(x => LIB.find(e => e.id === x)).filter(Boolean);
  const batch: any[] = [], later: string[] = [];
  const simsOf = (e: any) => new Set([...(e.watch?.sims ?? []), ...(e.steps ?? []).map((s: any) => s.args?.sim).filter(Boolean)]);
  for (const e of want) {
    const clash = batch.find(b => b.save !== e.save
      || (b.area && e.area && Math.hypot(b.area[0] - e.area[0], b.area[1] - e.area[1]) < 150)
      || [...simsOf(e)].some(n => simsOf(b).has(n)));
    if (clash) later.push(e.id); else batch.push(e);
  }
  if (!batch.length) { console.error('no matching entries'); process.exit(2); }
  if (later.length) console.log(`not in this batch (same place, Sim or another save): ${later.join(', ')}`);
  const counters = batch.filter(e => e.watch?.kind === 'counter' || e.watch?.kind === 'native');
  if (counters.length) console.log(`counter / native watches run separately: ${counters.map(e => e.id).join(', ')}`);
  const stuckOnes = batch.filter(e => e.watch?.kind !== 'counter' && e.watch?.kind !== 'native');
  r = { id: stuckOnes.map(e => e.id).join('+'), bug: `${stuckOnes.length} repros together`, fix: '-', save: batch[0].save,
    steps: stuckOnes.flatMap(e => e.steps ?? []),
    watch: { kind: 'stuck', sims: stuckOnes.flatMap(e => e.watch?.sims ?? []), minutes: Math.max(0, ...stuckOnes.map(e => e.watch?.minutes ?? 0)) },
    expect: 'every repro passes' };
} else r = LIB.find(x => x.id === id);
if ((cmd !== 'run' && cmd !== 'run-many') || !r) { console.error('usage: repro.ts list | run <id> | run-many <id,id,...> [--no-load] [--set ...]'); process.exit(2); }
// check for the mutants (no self-check of its own; the wiring checks live there): --check "node tools/harness/repro-loop.ts && node tools/selftest/reprostep/run.ts"
// mutant: ["an ignored step key runs", "if (ignored.length)", "if (false)"]
const ignored = ignoredKeys(r, 'repro'); // a key this runner passes over makes a hollow PASS
if (ignored.length) { console.error(`FAIL: repro ${r.id}: keys repro.ts ignores: ${ignored.join('; ')}`); process.exit(2); }
// a lot/Sim id as a bare JSON number past 2^53 reaches the game rounded (rerun3 1221: venue 0x7D6F001A00D62480 queued as ...2400): quote it
const lossy = (r.steps ?? []).filter((s: any) => s.cmd === 'reflect_call' && (s.args?.args ?? []).some((v: unknown) => typeof v === 'number' && !Number.isSafeInteger(v) && Number.isInteger(v)));
if (lossy.length) { console.error(`FAIL: repro ${r.id}: reflect_call args with an integer past 2^53 (quote it): ${lossy.map((s: any) => s.args.path).join(', ')}`); process.exit(2); }

// clouded_sweep rewind isolation + crash-safe progress (clouded-sweep.ts, docs/370 §81.2): the game-side deps; a resume job
// (queue.ts <id>-resumeN) passes --sweep-resume
const probeGet = async (p: string, ms = 20000): Promise<any> => { try { return await (await fetch(`http://127.0.0.1:47891/${p}`, { signal: AbortSignal.timeout(ms) })).json(); } catch (e) { return { error: String(e) }; } };
const userDir = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
function sweepDeps(a: any): Partial<SweepDeps> {
  const nlog = join(BIN, 'ts3native.log'), conf = join(BIN, 'bridge.conf'), pf = join(ROOT, 'probe-out', 'queue', 'clouded-sweep', `${r.id}.jsonl`);
  const nativeLog = () => existsSync(nlog) ? readFileSync(nlog, 'latin1') : '';
  return {
    rewind: () => {
      let bridgeRuns = true;
      try { pidOf('NvRemixBridge.exe'); } catch { bridgeRuns = false; }
      const why = rewindReady({ exe: rewindExeState(), conf: existsSync(conf) ? readFileSync(conf, 'utf8') : null, bridgeRuns, log: nativeLog() });
      if (why) return why;
      const kept = COMBASE_KEPT.test(nativeLog());   // as queue.ts rwSnapshot: combase patched = no idle-end wait
      return rewindSession(pidOf(GAME_EXE), { agent: ag, get: probeGet, log: l => console.log(`${stamp()} sweep ${l}`), settleS: kept ? 0 : SETTLE_S, settleBusy: kept });
    },
    switches: () => readSwitches({ ag, get: p => probeGet(p) }),
    scriptErrors: () => { try { return readdirSync(userDir).filter(n => /^ScriptError_.*\.xml$/i.test(n)).length; } catch { return 0; } },
    progress: {
      read: () => existsSync(pf) ? readFileSync(pf, 'utf8') : '',
      append: x => { mkdirSync(dirname(pf), { recursive: true }); appendFileSync(pf, JSON.stringify({ ...x, at: new Date().toISOString() }) + '\n'); },
      reset: () => rmSync(pf, { force: true }) },
    alive: async () => (await ag('game_state'))?.ok === true,
    // args.reload: the born-clouded load steps (main_menu, load_world, picker_play, ...): cmd + args, optional until / mustMatch
    reload: Array.isArray(a.reload) ? async () => {
      for (const s of a.reload) {
        const gone = s.cmd === 'load_save' ? missingSave(s.args?.file) : '';
        if (gone) return `load_save: ${gone}`;
        const menu = await menuReload(ag, s.cmd, s.args, { sleep, now: Date.now, log: l => console.log(`${stamp()} ${l}`) });
        if (menu.why) return `load_save: ${menu.why}`;
        const res = await ag(s.cmd, menu.args, s.timeoutS), mm = mustMatchFail(s, res);
        const err = !res?.ok && !s.until ? `${s.cmd}: ${res?.error ?? 'failed'}` : mm;
        if (err && s.soft) { console.log(`${stamp()} SOFT FAIL reload ${s.cmd}: ${String(err).slice(0, 900)}`); continue; } // a status read, not the load
        if (err) return err;
        if (s.waitS) await sleep(s.waitS * 1000);
        if (!s.until) continue;
        const u = s.until, t0 = Date.now(), base: Record<string, number> = {}, get = (o: any, p: string) => p ? p.split('.').reduce((x, k) => x?.[k], o) : o;
        for (;;) {
          const x = await ag(u.cmd, u.args ?? {}, u.timeoutS);
          if (x?.ok && untilAll(u.all, base, p => get(x.result, p))) break;
          if (Date.now() - t0 > (u.maxS ?? 300) * 1000) return `${hollowTag(u)}${s.cmd} until not met in ${u.maxS ?? 300} s`;
          await sleep((u.everyS ?? 5) * 1000);
        }
      }
      return '';
    } : undefined };
}

pageFilesBack(USER, console.log); // page folders a killed run left away, before the game loads
process.on('exit', () => { pageFilesBack(USER, console.log); });
const swept = sweepClaimed(USER); if (swept) console.log(swept);
process.on('exit', code => { try { const l = exitClaimed(USER, code); if (l) console.log(`failed run: ${l}`); } catch (e) { console.log(`claimed saves not deleted, the next start retries: ${e}`); } });
console.log(`${stamp()} ${r.id}: ${r.bug}\n  fix under test: ${r.fix}`);
if (!process.argv.includes('--no-load'))
  execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'cycle.ts'), '--save', `${r.save}.sims3`], { windowsHide: true, stdio: 'inherit' });
const alive = watchGame(); // FAIL as soon as the game dies, never a PASS on a dead game
// a "listedDialogs" repro starts at the main menu with autopilot dialogs off until its new game is live (new-game.ts)
await ag('autopilot', { enabled: true, speed: 'ultra', dialogs: !((r.steps ?? []) as any[]).some(x => x.listedDialogs) });
// --set a=true,b=false: switch fixes for this run (patches command), e.g. to bisect which one causes a bug
const set = process.argv.indexOf('--set');
if (set > 0) {
  const sw = Object.fromEntries(process.argv[set + 1].split(',').map(kv => { const [k, v] = kv.split('='); return [k, v !== 'false']; }));
  console.log(`${stamp()} switches ${JSON.stringify(sw)}: ${(await ag('patches', sw)).ok ? 'ok' : 'failed'}`);
}
// tell stuck-scan.ts which Sims this repro uses, so it does not report them as new cases
const ACTIVE = join(ROOT, 'probe-out', 'repro-active.json');
mkdirSync(dirname(ACTIVE), { recursive: true });  // a fresh checkout has no probe-out/: ENOENT here made s2350's combo checks VOID
writeFileSync(ACTIVE, JSON.stringify({ id: r.id, sims: [...new Set([...(r.watch?.sims ?? []), ...(r.steps ?? []).map((x: any) => x.args?.sim).filter(Boolean)])] }));
process.on('exit', () => rmSync(ACTIVE, { force: true }));
// counter baseline before the steps: a step can trigger the counted event itself (bp-overwatch-stuckcheck)
const counterStart = r.watch?.kind === 'counter' ? (await ag('patches')).result?.[r.watch.counter] ?? 0 : 0;
// watch.kind "native": ts3native counters (/native) before the steps and after watch.minutes; PASS when every delta check holds,
// checks: [{name, atLeast | atMost | equals | equalsName (same delta as that counter)}] (pet-guard-cancel: T-D5)
const native = async (): Promise<any> => {
  try { return await (await fetch('http://127.0.0.1:47891/native', { signal: AbortSignal.timeout(20000) })).json(); } catch { return null; }
};
const nativeStart = r.watch?.kind === 'native' ? await native() : null;
// "memory": true on the entry logs the probe's /memory (commitMB, privateMB, largest free block) before the steps and after each,
// plus allocations >= 32 MB from /allocations that are new or gone since the previous log (docs/08 M9)
// "reads": [{name, chain, bytes?}] (read-chain.ts) logs one "reads <what>: name=value ..." line at the same points, read-only
let allocs: Map<string, any> | null = null;
const mem = async (what: string) => {
  if (r.reads) console.log(`${stamp()} reads ${what}: ${await readLine(probeReader(), r.reads)}`);
  if (!r.memory) return;
  try {
    const m: any = await (await fetch('http://127.0.0.1:47891/memory', { signal: AbortSignal.timeout(20000) })).json();
    console.log(`${stamp()} memory ${what}: commit ${m.commitMB} private ${m.privateMB} largest free ${m.largestFreeMB} MB`);
  } catch (e) { console.log(`${stamp()} memory ${what}: ? (${e})`); }
  try {
    const a: any = await (await fetch('http://127.0.0.1:47891/allocations?minMB=32', { signal: AbortSignal.timeout(20000) })).json();
    const now = new Map<string, any>(a.allocations.map((x: any) => [`${x.base}/${x.reservedMB}`, x]));
    if (allocs) {
      for (const [k, x] of now) if (!allocs.has(k)) console.log(`${stamp()}   new alloc ${x.base} ${x.reservedMB} MB reserved, ${x.committedMB} committed, ${x.type}${x.owner ? ` ${x.owner}` : ''}`);
      for (const [k, x] of allocs) if (!now.has(k)) console.log(`${stamp()}   gone alloc ${x.base} ${x.reservedMB} MB ${x.type}`);
    } else console.log(`${stamp()}   ${a.count} allocations >= 32 MB`);
    allocs = now;
  } catch (e) { console.log(`${stamp()}   allocations ${what}: ? (${e})`); }
};
await mem('before');
// "cleanup": [{cmd, args?, max?}] (max: reply chars logged, default 160) runs before a FAIL exit, e.g. window_restore so a failed clock-minimize-pause never leaves the
// game minimized (and paused) for the next job
// "soft": true on a step (docs/370 §37): its failure (step error, mustMatch, until timeout) is logged as "SOFT FAIL" and the
// repro goes on, so one run reaches the save, the reload and the round trip and reports every difference; the run ends FAIL
// listing them. Crash, hang (stallGuard, watchGame) and a hard step stay immediate stops.
const softFails: string[] = [];
const fail = async (msg: string) => {
  if (softFails.length) console.log(`${stamp()} soft failures before this stop (${softFails.length}): ${softFails.join(' | ').slice(0, 1500)}`);
  console.log(msg);
  for (const c of r.cleanup ?? []) { const res = await ag(c.cmd, c.args); console.log(`${stamp()} cleanup ${c.cmd}: ${res.ok ? JSON.stringify(res.result).slice(0, c.max ?? 160) : 'ERROR ' + res.error}`); if (c.waitS && res.ok) await sleep(c.waitS * 1000); }
  process.exit(1);
};
const bad = async (s: any, i: number, msg: string): Promise<boolean> => { // true = soft: recorded, the caller goes on
  if (!softGate(softFails, s, i, msg)) { await fail(msg); return false; }
  console.log(`${stamp()} ${s.soft === 'ok' ? 'SOFT IGNORED' : 'SOFT FAIL'} step ${i} ${s.cmd}: ${msg.slice(0, 900)}`);
  return true;
};
// --steps a:b (docs/270 §42): only steps a..b-1; queue.ts menu-prefix rewind groups run 0:cut (the shared prefix, then the snapshot)
// and cut: (the job's own steps, after the prefix or a rewind). A rewound game's agent forgot later dialog_expect calls: replay them
const [stepFrom, stepTo] = stepRange(process.argv.includes('--steps') ? process.argv[process.argv.indexOf('--steps') + 1] : undefined, (r.steps ?? []).length);
for (const s of stepFrom ? (r.steps as any[]).slice(0, stepFrom).filter(x => x.cmd === 'dialog_expect') : []) { const x = await ag(s.cmd, s.args); console.log(`${stamp()} replay ${s.cmd}: ${x.ok ? 'ok' : 'ERROR ' + x.error}`); }
let prev: any = null, stepNo = stepFrom - 1;
// "keep": {name: path} keeps a value of this step's answer; a later step's args, until and mustMatch name it as {{name}}
// (walk-target.ts keepVars / fillStep: make_household's lot for walk_target). A name no earlier step kept fails that step.
// Entry keys "keepTo" / "keepFrom": <name>: the kept values go to / come from a side file of another job's repro (keepStore, keepLoad).
// mutant: ["keepFrom not read", "if (r.keepFrom) try", "if (false) try"]
// mutant: ["keepTo not written", "if (r.keepTo) keepStore(", "if (false) keepStore("]
const vars: Record<string, string> = {}, keepFile = (name: string) => join(ROOT, 'probe-out', 'repro-keep', `${name}.json`);
if (r.keepTo && !stepFrom) keepOpen(keepFile(r.keepTo));
if (r.keepFrom) try { Object.assign(vars, keepLoad(keepFile(r.keepFrom))); console.log(`${stamp()} kept values from ${r.keepFrom}: ${JSON.stringify(vars)}`); } catch (e: any) { await fail(`FAIL: ${e.message}`); }
for (const s0 of (r.steps ?? []).slice(stepFrom, stepTo)) {
  stepNo++;
  let s: any = s0;
  // mutant: ["{{name}} is not filled in", "try { s = fillStep(s0, vars); }", "try { s = s0; }"]
  try { s = fillStep(s0, vars); } catch (e: any) { if (await bad(s0, stepNo, `FAIL: ${e.message}`)) continue; }
  // "probe": "<ts3probe path?query>" instead of cmd: one probe call (e.g. squeeze?targetMB=300, Atlas docs/040 §8); an error reply fails
  if (s.probe) {
    let j: any; try { j = await (await fetch(`http://127.0.0.1:47891/${s.probe}`, { signal: AbortSignal.timeout(60000) })).json(); } catch (e) { j = { error: String(e) }; }
    console.log(`${stamp()} step probe ${s.probe}: ${JSON.stringify(j).slice(0, s.max ?? 300)}`);
    if (!j || j.error) await bad(s, stepNo, 'FAIL: probe step failed');
    if (s.waitS) await new Promise(res => setTimeout(res, s.waitS * 1000));
    await mem(`after probe ${s.probe}`);
    continue;
  }
  // "keysFromPrev": true fills args.keys with the keys of the previous step's items (e.g. cas_parts -> wear_parts)
  let args = s.keysFromPrev && prev?.items ? { ...s.args, keys: prev.items.map((x: any) => x.key) } : s.args;
  if (s.listedDialogs) {
    const why = await newGame(args.file, { ag, sleep, now: Date.now, log: l => console.log(`${stamp()} ${l}`) });
    if (why) await fail(`${stamp()} FAIL: step ${stepNo} new game: ${why}`);
    await ag('autopilot', { dialogs: true }); // in the world: the autopilot rules of every repro
    continue;
  }
  // "delete_scratch" runs here, not in the game: removes Repro-* scratch saves and Atlas placement sidecars (scratch-files.ts)
  // a load from the menu waits until EA has left the old world (repro-loop.ts untilMenuSettled, sv-clouded-integ 2026-12-05)
  if (s.cmd === 'load_world' || (s.cmd === 'load_save' && !args?.reload)) {
    const why = await untilMenuSettled(ag, { sleep, now: Date.now, log: l => console.log(`${stamp()} ${l}`) });
    if (why) await bad(s, stepNo, why);
  }
  const gone = s.cmd === 'load_save' ? missingSave(args?.file) : ''; // a hard stop, soft or not: every later step would run in the wrong world
  if (gone) await fail(`${stamp()} FAIL: step ${stepNo} load_save: ${gone}`);
  const menu = await menuReload(ag, s.cmd, args, { sleep, now: Date.now, log: l => console.log(`${stamp()} ${l}`) });
  if (menu.why) await fail(`${stamp()} FAIL: step ${stepNo} load_save: ${menu.why}`); // as a missing save: later steps would run in the wrong world
  args = menu.args;
  // Save As writes only after later steps answer its dialogs, so the disk check (10 s dialog limit) would stop the job before them
  // mutant: ["Save As waits on the disk check", "s.cmd === 'save_game' && !args?.save_as ?", "s.cmd === 'save_game' ?"]
  const save = s.cmd === 'save_game' && !args?.save_as ? startSave({ ag, sleep }) : null;
  // "clouded_sweep" runs here too: the per-world page-in / re-cloud loop over every clouded lot (clouded-sweep.ts, docs/370 §81)
  // "waitUntil" (+ minS, maxS, sameMaxS): repro-loop.ts armWait, counted from before the step; a cap is a FAIL here
  const guardW = s.waitUntil ? stallGuard(`${s.cmd} waitUntil`) : null;
  const armed = await armWait({ ...s, args }, { ag: (c, a, ms) => ag(c, a as object, ms && ms / 1000), step: async () => null, now: Date.now, halted: () => false,
    sleep: async ms => { const why = await guardW?.(); if (why) await fail(`${stamp()} FAIL: ${why}`); await sleep(ms); } }, [], true)
    .catch(async (e: Error) => { await fail(`${stamp()} FAIL: ${e.message}`); throw e; });
  const res0 = s.cmd === 'clouded_sweep'
    ? venueGated(args, await cloudedSweep({ ...(args ?? {}), resume: process.argv.includes('--sweep-resume') || args?.resume }, { ...sweepDeps(args ?? {}), ag, out: l => console.log(`${stamp()} ${l}`), sleep, now: Date.now, logSince: from => logTail(1 << 22, from),
      logEnd: () => { try { return statSync(join(BIN, 'ts3native.log')).size; } catch { return 0; } } }), l => console.log(`${stamp()} ${l}`))   // args.requireVenues: sweep-venues.ts
    : s.cmd === 'recloud_all' // docs/270 §51: re-cloud every eligible lot (snapshot S2), one managed op at a time
    ? await recloudAll(args ?? {}, { ag, sleep, now: Date.now, out: l => console.log(`${stamp()} ${l}`) })
    : s.cmd === 'value_mark' || s.cmd === 'value_check' // as profile-world.ts
    ? await valueWindowStep({ ...s, args }, { log: () => readFileSync(join(BIN, 'ts3native.log'), 'latin1'), ag }, valueMarks)
    : s.cmd === 'recloud_free' // one re-cloud, the NPC visits that refuse it ended first (recloud-free.ts)
    ? await recloudFree(args, { ag, sleep, now: Date.now, out: l => console.log(`${stamp()} ${l}`), log: () => logTail(1 << 24, logStart) })
    : s.cmd === 'camera_away' ? await cameraAway(args, ag)
    : s.cmd === 'walk_target' // a routable Go Here target on the made lot, route-tested first (walk-target.ts)
    ? await walkTarget(args, { ag, log: l => console.log(`${stamp()} ${l}`), now: Date.now })
    : s.cmd === 'npc_ledger' ? await npcLedger(args, ag, join(ROOT, 'probe-out', 'npc-ledger'))
    : s.cmd === 'live_tour' ? await liveTour(args, ag, { sleep, now: Date.now, out: l => console.log(`${stamp()} ${l}`) })
    : s.cmd === 'festival_read' ? await festivalRead(args, ag, { sleep, now: Date.now, out: l => console.log(`${stamp()} ${l}`) }, (r.steps as any[]).find(x => x.cmd === 'live_tour')?.args.places.find((p: any) => p.event)?.from)
    : s.cmd === 'keep_save' ? (() => { try { return { ok: true, result: keepSave(USER, join(ROOT, 'probe-out', 'workday-repro-1213'), args ?? {}, startedAt) }; } catch (e) { return { ok: false, error: String(e) }; } })()
    : s.cmd === 'stage_save' ? (() => { try { return { ok: true, result: stageSave(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), join(ROOT, 'game-copy'), args ?? {}) }; } catch (e) { return { ok: false, error: String(e) }; } })()
    : s.cmd === 'carry_diff' // test-only, read-only (carry-diff.ts, queue a byte-diff)
    ? carryDiffStep(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), existsSync(join(BIN, 'ts3native.log')) ? readFileSync(join(BIN, 'ts3native.log'), 'latin1') : '', args)
    : s.cmd === 'save_hash' || s.cmd === 'save_check' || s.cmd === 'save_classes' // test-only, read-only (save-hash.ts)
    ? saveHashStep(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), s.cmd, args, saveHashes)
    : s.cmd === 'route_save' // test-only (save-hash.ts): walk + save until a save holds a plan hook frame
    ? await routeSave(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), args ?? {}, { ag, sleep, now: Date.now, log: l => console.log(`${stamp()} ${l}`) })
    : s.cmd === 'lot_routes' ? await lotRoutesStep(args, lotRoutes, ag)
    : s.cmd === 'lot_census' ? await lotCensusStep(args, lotCounts, { ag, sleep, now: Date.now }) // test-only, read-only (lot-check.ts)
    : s.cmd === 'save_lot' ? saveLotStep(USER, args, lotCounts)
    : s.cmd === 'alarmcarry_check' ? alarmcarryStep(logTail(1 << 24, logStart)) // alarmcarry-check.ts
    : s.cmd.startsWith('hh_') ? await hhStep(s.cmd, args, ag, USER, l => console.log(`${stamp()} ${l}`), () => logTail(1 << 24, logStart)) // test-only (hhcleanup-check.ts)
    : s.cmd === 'page_files' // test-only (page-files.ts): our page files away for one load; the game must not be in a world then
    ? (args?.op === 'away' || args?.op === 'defer-guid') && (await ag('game_state')).result?.in_world !== false ? { ok: false, error: 'page_files away / defer-guid: the game is in a world (or does not answer)' } : pageFilesStep(USER, args, pageMark, startedAt, () => logTail(1 << 24, logStart))
    : s.cmd === 'no_save'
    ? (() => { try { const result = noSave(USER, args ?? {}); claimSave(USER, (args as { save: string }).save); return { ok: true, result }; } catch (e) { return { ok: false, error: String(e) }; } })()
    : s.cmd === 'delete_scratch'
    ? (() => { try { return { ok: true, result: deleteScratch(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), args ?? {}) }; } catch (e) { return { ok: false, error: String(e) }; } })()
    : s.tiers ? await runTiers(s.cmd, s.tiers, a => ag(s.cmd, a as object, s.timeoutS), l => console.log(`${stamp()} ${l}`)) // tiers.ts: run-time pick, then the hard-coded target, else hollow
    : s.cmd === 'clock_hour' // one hour at a time, the game runs in between (setup-retry.ts)
    ? await clockSteps(args, x => ag(s.cmd, x, s.timeoutS), sleep)
    : await ag(s.cmd, args, s.timeoutS);
  let resL = res0;
  for (let i = 0; loadNotSent(s.cmd, resL) && i < 24; i++) {
    await sleep(5000);
    if (!(await ag('game_state'))?.ok) continue; // the earlier request still has no answer
    console.log(`${stamp()} ${s.cmd}: not sent (previous request still pending); sending it again (${i + 1})`);
    resL = await ag(s.cmd, args, s.timeoutS);
  }
  // set_speed while a dialog locks the speed (recloud-rc1i 2026-12-05: Smart Phone tutorial right after Play): retry as profile-world.ts;
  // main_menu refused while a dialog is open the same way (ip-clouded-integ 2026-12-05)
  const lockIo = { sleep, now: Date.now, log: (l: string) => console.log(`${stamp()} ${l}`),
    dialog: async () => JSON.stringify((await ag('pending_dialogs').catch(() => null))?.result ?? null).slice(0, 300) };
  let res = s.cmd === 'set_speed' ? await untilUnlocked(() => ag(s.cmd, args, s.timeoutS), res0, lockIo)
    : s.cmd === 'main_menu' ? await untilUnlocked(() => ag(s.cmd, args, s.timeoutS), res0, lockIo, MENU_LOCKED, 'main_menu: dialog') : await retryStep(s, resL, { redo: () => ag(s.cmd, args, s.timeoutS), ready: () => ag('repro_ready', {}), ...lockIo });
  if ((res as any).na) { // route_save: the trigger did not happen
    console.log(`N/A: not triggered: ${(res as any).na}`);
    for (const c of r.cleanup ?? []) { const x = await ag(c.cmd, c.args); console.log(`${stamp()} cleanup ${c.cmd}: ${x.ok ? 'ok' : 'ERROR ' + x.error}`); }
    process.exit(1);
  }
  // "show": "<prefix>" prints only the result keys with that prefix (the 160-char cut hid the compaction_* counters, 2026-11-02); "max": chars logged
  const shown = res.ok ? JSON.stringify(show(res.result, s.show)) : '', cutAt = s.max ?? (s.show ? 1200 : 160);
  const vm = /verdict: [A-Z][A-Z ]*[A-Z]/.exec(shown), vTail = vm && vm.index + vm[0].length > cutAt ? ` ... ${vm[0]}` : ''; // a cut verdict stays readable
  console.log(`${stamp()} step ${s.cmd} ${JSON.stringify(args ?? {}).slice(0, 200)}: ${res.ok ? shown.slice(0, cutAt) + vTail : 'ERROR ' + res.error}`);
  // the disk decides on a save, also with "until" or "optional" (both hide a refused save); "expectRefused": true = the game must refuse it
  let spentMs = 0;
  if (save) {
    const v = await save.finish(res, { name: args?.name, expectRefused: s.expectRefused });
    console.log(`${stamp()} ${v.line}`);
    if (v.error) await bad(s, stepNo, `FAIL: save not written: ${v.error}`);
    else res = { ...res, ok: true }; // a lost answer does not matter once the file is there
    spentMs = v.spentMs;
  }
  // a step with "until" lets the poll decide: its own command may get no reply when the game is between worlds (the
  // compaction's direct route after a save or an answered offer, 2026-11-02 20:23 / 20:36); the poll tolerates a silent agent
  // "expectError": "<text>": the step must fail with that text (negative check: the arm without the mod proves the action can fail)
  if (s.expectError) { if (res.ok || !String(res.error).includes(s.expectError)) await bad(s, stepNo, `FAIL: step should fail with '${s.expectError}'`); continue; }
  // walk_target's own "hollow: ..." (no routable target, not the made lot): the FAIL says hollow, as an until's hollow does; so does
  // clouded_sweep's (sweep-venues.ts: a required venue with 0 swept lots), unless a lot FAILed: verdict.ts puts a hollow line before every FAIL
  // mutant: ["walk_target's hollow reads as a plain step failure", "const walkHollow = ((s.cmd === 'walk_target' || s.cmd === 'recloud_free' || sweepHollow) && /^hollow: /.test(String(res.error))) || (!!s.tiers && TIER_HOLLOW.test(String(res.error)));", "const walkHollow = false;"]
  // mutant: ["a hollow far repro check reads as a plain step failure", "else if (/(far repro check: WRONG|farwalk check): HOLLOW: /.test(String(res.error)))", "else if (false)"]
  // mutant: ["a lot FAIL under a missing venue reads hollow", "!res.rows?.some((x: any) => x.kind === 'FAIL')", "true"]
  const sweepHollow = s.cmd === 'clouded_sweep' && !res.rows?.some((x: any) => x.kind === 'FAIL');
  const walkHollow = ((s.cmd === 'walk_target' || s.cmd === 'recloud_free' || sweepHollow) && /^hollow: /.test(String(res.error))) || (!!s.tiers && TIER_HOLLOW.test(String(res.error)));
  if (!res.ok && (!s.optional || s.tiers) && !s.until) { if ((s.cmd === 'value_check' || s.cmd === 'save_lot' || s.cmd === 'camera_away') && /^hollow repro: /.test(String(res.error))) await bad(s, stepNo, `FAIL: ${res.error}`); else if (walkHollow) await bad(s, stepNo, s.tiers ? `FAIL: ${String(res.error)}` : `FAIL: hollow repro: ${String(res.error).slice(8)}`); else if (/(far repro check: WRONG|farwalk check): HOLLOW: /.test(String(res.error))) await bad(s, stepNo, `FAIL: hollow repro: ${String(res.error).replace(/^.*?HOLLOW: /, '')}`); else await bad(s, stepNo, stepFailText(s, res.error)); }
  if (!res.ok && !s.optional && s.until && saveRefused(s, res)) await bad(s, stepNo, 'FAIL: step failed'); // a refused save is not waited for (setup-retry.ts)
  // "mustMatch": the answer must match (as profile-world.ts), e.g. a read-back of a value
  const onPoll = mustMatchOnPoll(s, args); // the until re-sends this step: mustMatch is checked on the answer that met it
  // otherwise the `left 0` race: re-read while the fill drains (mustMatchRetry, master 5d1037613)
  const { r: resF, fail: mm } = onPoll ? { r: res, fail: null as string | null } : await mustMatchRetry(s, res, () => ag(s.cmd, args, s.timeoutS), sleep).then(x => rereadVerdict(s, x, () => ag(s.cmd, args, s.timeoutS), sleep));
  // "preNeed": "<need>" (precheck.ts, docs/400): this mustMatch states a fact about the world, not the fix under test (the picked lot is still
  // clouded): a miss is "FAIL: HOLLOW-PRE <need>: ..." (hollow, harness), never a clouding FAIL
  if (mm) await bad(s, stepNo, 'FAIL: ' + (s.preNeed ? `HOLLOW-PRE ${s.preNeed}: ` : '') + mm);
  // mutant: ["expected verdict not tested", "if (vf) await bad(s, stepNo, 'FAIL: ' + vf);", ""]
  const vf = verdictFail(r.expect, resF);
  if (vf) await bad(s, stepNo, 'FAIL: ' + vf);
  const ff = s.cameraFarFrom ? farFail(s.cameraFarFrom, resF.ok ? resF.result : undefined) : null;
  if (ff) await bad(s, stepNo, 'FAIL: hollow repro: ' + ff);
  if (resF.ok) prev = resF.result;
  if (s.keep) try { console.log(`${stamp()}   kept ${keepVars(s.keep, resF.ok ? resF.result : undefined, vars)}`); if (r.keepTo) keepStore(keepFile(r.keepTo), vars); } catch (e: any) { await bad(s, stepNo, `FAIL: ${e.message}`); }
  // mutant: ["waitUntil not waited for", "const waited = await armed.wait(spentMs)", "const waited = await Promise.resolve({ t0: 0, why: 'signal' })"]
  const waited = await armed.wait(spentMs).catch(async (e: Error) => { await bad(s, stepNo, `${stamp()} FAIL: ${e.message}`); return null; });
  if (waited && s.waitUntil) console.log(`${stamp()}   waitUntil met after ${((Date.now() - waited.t0) / 1000).toFixed(0)} s`);
// the wait logic below is checked by repro-wiring-selftest.ts (run-mutants.ts ... --check "node tools/harness/repro-wiring-selftest.ts --self-check")
// mutant: ["delta base reset on every poll", "res?.ok && untilAll(u.all, base,", "res?.ok && untilAll(u.all, {},"]
// mutant: ["bad progress entry accepted", "if (prBad) await fail(", "if (false) await fail("]
// mutant: ["progress checked against the default maxS", "progressBad(pr, u.maxS ?? 300)", "progressBad(pr)"]
// mutant: ["progress guard never fails", "if (still && await bad(", "if (false && await bad("]
// mutant: ["the wait's own values not passed", "value: u.all.map((x: any) => get(last?.result, x.path)) }", "value: 0 }"]
// mutant: ["the signal not polled", "await signal!(), Date.now(), pr)", "{ ok: true, value: 0 }, Date.now(), pr)"]
// mutant: ["a silent game counts as answering", "progressStuck(seenPr, { ok: last?.ok,", "progressStuck(seenPr, { ok: true,"]
// mutant: ["a soft stuck wait reads as met", "${still}`)) { met = false;", "${still}`)) { met = true;"]
// mutant: ["hollow text dropped from a stuck wait", "if (still && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}", "if (still && await bad(s, stepNo, `${stamp()} FAIL: "]
// mutant: ["sameMaxS runs on through silence", "if (!last?.ok) seenSame.since = undefined;", ""]
// mutant: ["native_log signal reads another file", "{ ag, log: join(BIN, 'ts3native.log')", "{ ag, log: join(BIN, 'other.log')"]
// mutant: ["missing save is loaded","if (gone) await fail(","if (false) await fail("]
// mutant: ["unwritten save passes","if (v.error) await bad(","if (false) await bad("]
// mutant: ["expectRefused not passed","expectRefused: s.expectRefused","expectRefused: undefined"]
// mutant: ["a lost answer fails a written save","else res = { ...res, ok: true };",""]
// mutant: ["check time added to waitS","armed.wait(spentMs)","armed.wait()"]
// mutant: ["saves_mark signal reads another folder", "'The Sims 3'), 'Saves') }) : null", "'The Sims 3'), 'Other') }) : null"]
  // "until": poll an agent command until every condition holds (fail-fast: give up after maxS with a FAIL), e.g. the
  // warm-up waits for temperature instead of a fixed time and the save step for save_in_progress false (2026-10-17);
  // "hollow": "<text>": a timed-out poll says the condition under test never happened (FAIL: hollow repro: <text>)
  // "naOn": {"matches","why","path"?}: see the loop below
  // "failOn": "<path>": a truthy value there is a FAIL at once (the wrong outcome is already known, e.g. compat_visit_status failed)
  if (s.until) {
    const u = s.until, t0 = Date.now(), get = (o: any, path: string) => path ? path.split('.').reduce((x, k) => x?.[k], o) : o;  // path "": the whole answer (a bare reflect_call value)
    const base: Record<string, number> = {}; // cond.delta: atLeast counts from the first answer (sim minutes since this step, world-liveness)
    // "moves": {times?, minM?, x?, z?} (walk-target.ts): met only once the polled position also changed on `times` polls in a row
    const mv = u.moves ? newMoves() : null;
    // mutant: ["until ignores moves", "const moved = mv ? movesSeen(mv, u.moves, res, Date.now()) : true;", "const moved = true;"]
    const ok = (res: any) => { const moved = mv ? movesSeen(mv, u.moves, res, Date.now()) : true; return moved && res?.ok && untilAll(u.all, base, p => get(res.result, p)); };
    let last: any = null, met = true;
    const seenMenu: { since?: number } = {}, seenModal: { title?: string; since?: number } = {}, seenSame: { v?: string; since?: number } = {};
    let unknownLogged = false;
    const pr = u.progress, seenPr: { v?: string; since?: number } = {}, signal = pr ? progressSignal(pr, { ag, log: join(BIN, 'ts3native.log'), saves: join(process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3'), 'Saves') }) : null;
    const prBad = pr ? progressBad(pr, u.maxS ?? 300) : '';
    if (prBad) await fail(`${stamp()} FAIL: harness: step ${stepNo}: ${prBad}`);
    const guard = stallGuard(`${s.cmd} until`); // progress every 30 s, two misses fail (docs/236 #18)
    while (!ok(last = await ag(u.cmd, u.args ?? {}, u.timeoutS))) {
      // "naOn": {"matches","why"}: an answer matching it means the precondition does not exist in this world (e.g. no eligible houseboat unit): "N/A: not triggered: <why>: <answer>", cleanup, exit 1 (queue.ts: N/A row, never a FAIL or a hollow PASS)
      const naTxt = u.naOn ? String(get(last?.result, u.naOn.path ?? '') ?? '') : '';
      if (u.naOn && new RegExp(u.naOn.matches).test(naTxt)) {
        console.log(`N/A: not triggered: ${u.naOn.why}: ${naTxt.slice(0, 300)}`);
        for (const c of r.cleanup ?? []) { const x = await ag(c.cmd, c.args); console.log(`${stamp()} cleanup ${c.cmd}: ${x.ok ? JSON.stringify(x.result).slice(0, c.max ?? 160) : 'ERROR ' + x.error}`); }
        process.exit(1);
      }
      const why = await guard();
      if (why) await fail(`${stamp()} FAIL: ${why}`);
      // refusal classes (repro-loop.ts REFUSALS): permanent fails at once with the reason, unknown is logged once and polled on
      if (last && last.ok === false && last.error) {
        const rc = classifyRefusal(String(last.error));
        if (rc.cls === 'permanent' && await bad(s, stepNo, `${stamp()} FAIL: ${s.cmd} until refused (${rc.why}): ${String(last.error).slice(0, 300)}`)) { met = false; break; }
        if (rc.cls === 'unknown' && !unknownLogged) { unknownLogged = true; console.log(`${stamp()}   until refused-unknown: ${String(last.error).slice(0, 300)}`); }
      }
      // a dialog that stays up fails the wait in ~60 s with its title, not after maxS (c13 sv-smoke: World.OnWorldLoadFailed, 900 s)
      const stuck = s.cmd === 'load_world' || s.cmd === 'load_save' || u.modalMaxS ? modalStuck(seenModal, last?.result, Date.now(), u.modalMaxS ?? MODAL_MAX_S) || (s.cmd === 'load_save' ? menuDrop(seenMenu, last, Date.now()) : '') : '';
      if (stuck && await bad(s, stepNo, `${stamp()} FAIL: ${s.cmd} until: ${stuck}`)) { met = false; break; }
      // "progress": neither the polled values nor the signal moved for progress.maxS (repro-loop.ts progressStuck)
      const still = pr ? progressStuck(seenPr, { ok: last?.ok, value: u.all.map((x: any) => get(last?.result, x.path)) }, await signal!(), Date.now(), pr) : '';
      if (still && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}${s.cmd} until ${JSON.stringify(u.all)}: ${still}`)) { met = false; break; }
      if (!last?.ok) seenSame.since = undefined; // a silent game (load, blocked sim thread) is stallGuard's, as for progress
      // "sameMaxS": the polled value (all[0].path) unchanged that long fails the wait (docs/370 §210), not after maxS; a hollow until says so here too (hollowTag)
      const same = u.sameMaxS && last?.ok ? sameStuck(seenSame, get(last.result, u.all[0]?.path ?? ''), Date.now(), u.sameMaxS) : '';
      // mutant: ["sameMaxS ignored", "if (same && await bad(", "if (false && await bad("]
      // mutant: ["sameMaxS stop drops the hollow text", "if (same && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}", "if (same && await bad(s, stepNo, `${stamp()} FAIL: "]
      if (same && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}${s.cmd} until ${JSON.stringify(u.all)}: ${same}`)) { met = false; break; }
      // "retryOn": {"path","matches","maxS"}: a failOn answer whose text at path matches is a transient refusal (P1 page-out of a lot a Sim is routing near): re-send the step every everyS until maxS, then FAIL as before; without failOn the text match alone retries (recloud: a final refusal "in use" re-begins the re-cloud)
      const ro = u.retryOn, rt = ro && (!u.failOn || get(last?.result, u.failOn)) ? String(get(last.result, ro.path) ?? '') : '';
      if (ro && rt && new RegExp(ro.matches).test(rt) && Date.now() - t0 <= (ro.maxS ?? 60) * 1000) {
        console.log(`${stamp()}   retry: ${rt.slice(0, 200)}`);
        await sleep((u.everyS ?? 5) * 1000);
        await ag(ro.cmd ?? s.cmd, ro.cmd ? ro.args ?? {} : args, s.timeoutS); // retryOn.cmd/args: re-send another command (a read-only check step re-begins the re-cloud)
        await sleep(2000); // let State leave the refused answer
        continue;
      }
      if (u.failOn && get(last?.result, u.failOn) && await bad(s, stepNo, `${stamp()} FAIL: ${s.cmd} ${u.failOn}: ${JSON.stringify(last.result).slice(0, 400)}`)) { met = false; break; }
      // mutant: ["maxS stop drops the hollow text", "* 1000 && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}", "* 1000 && await bad(s, stepNo, `${stamp()} FAIL: "]
      if (Date.now() - t0 > (u.maxS ?? 300) * 1000 && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}${s.cmd} until ${JSON.stringify(u.all)} not met in ${u.maxS ?? 300} s${mv ? ` (moves: ${mv.line || 'no move seen'})` : ''}: ${JSON.stringify(show(last?.result, u.show) ?? last?.error).slice(0, u.show ? 1200 : 2000)}`)) { met = false; break; } // 2000: a timed-out poll keeps the whole state (travel_state travel_phase / inworld_post_init were cut at 200)
      await sleep((u.everyS ?? 5) * 1000);
    }
    if (met) console.log(`${stamp()}   until met after ${((Date.now() - t0) / 1000).toFixed(0)} s: ${JSON.stringify(show(last.result, u.show)).slice(0, u.show ? 1200 : 160)}`);
    if (met && mv) console.log(`${stamp()}   ${mv.line}`);
    const mp = met && onPoll ? mustMatchFail(s, last) : null;
    if (mp) await bad(s, stepNo, 'FAIL: ' + mp);
    const lost = met && s.cmd === 'save_game' ? notWritten({ ...s, args }, await ag('game_state')) : null;
    if (lost) await bad(s, stepNo, `${stamp()} FAIL: ${lost}`);
  }
  await mem(`after ${s.cmd}`);
}

if (stepTo < (r.steps ?? []).length) { // a prefix run: no watch, no verdict line; soft failures fail it (the snapshot needs a clean prefix)
  await alive.check();
  if (softFails.length) await fail(`${stamp()} FAIL: prefix steps ${stepFrom}-${stepTo - 1}: soft failures: ${softFails.join(' | ').slice(0, 1500)}`);
  console.log(`${stamp()} ${r.id}: prefix steps ${stepFrom}-${stepTo - 1} done`);
  process.exit(0);
}
const w = r.watch ?? { kind: 'none' }, t0 = Date.now(); // no watch: a steps-only repro (e.g. making a base save)
let verdict = w.kind === 'none' ? 'PASS: steps done (no watch)' : '';
if (w.kind === 'counter') {
  const start = counterStart;
  while (Date.now() - t0 < w.minutes * 60000) {
    await sleep(15000);
    const n = ((await ag('patches')).result?.[w.counter] ?? 0) - start;
    console.log(`${stamp()} ${w.counter} +${n}`);
    if (n >= w.min) { verdict = 'PASS'; break; }
  }
  verdict ||= `FAIL: ${w.counter} rose less than ${w.min} in ${w.minutes} min`;
} else if (w.kind === 'native') {
  while (Date.now() - t0 < w.minutes * 60000) await sleep(Math.min(30000, w.minutes * 60000 - (Date.now() - t0))); // game death ends it (watchGame)
  const end = await native();
  if (!nativeStart || !end || nativeStart.error || end.error) verdict = `FAIL: /native unreadable (${nativeStart?.error ?? end?.error ?? 'no answer'})`;
  else {
    const d = (n: string) => (end[n] ?? 0) - (nativeStart[n] ?? 0);
    const miss = (w.checks as any[]).flatMap(c => [c.name, c.equalsName]).filter(n => n !== undefined && !(n in end)); // docs/236: absent is not 0
    console.log(`${stamp()} native deltas: ${(w.checks as any[]).map(c => `${c.name} ${d(c.name)}`).join(', ')}`);
    const bad = (w.checks as any[]).filter(c => {
      const v = d(c.name);
      return c.equalsName !== undefined ? v !== d(c.equalsName) : c.equals !== undefined ? v !== c.equals
        : c.atLeast !== undefined ? v < c.atLeast : c.atMost !== undefined ? v > c.atMost : !v;
    });
    verdict = miss.length ? `UNKNOWN: counters missing from /native: ${[...new Set(miss)].join(', ')}` : bad.length ? `FAIL: ${bad.map(c => JSON.stringify(c)).join('; ')}` : 'PASS';
  }
} else if (w.kind !== 'none') {
  const seen = new Map<string, { key: string; checks: number }>();
  const stuck = new Set<string>();
  let answered = 0;
  while (Date.now() - t0 < w.minutes * 60000) {
    await sleep(30000);
    const act = await ag('sims_activity');
    if (act.ok) answered++;
    if (!act.ok) { console.log(`${stamp()} stuck: ? (no answer: ${act.error})`); continue; } // a failed call is not "no stuck Sims"
    for (const s of act.result) {
      if (w.sims?.length && !w.sims.includes(s.name)) continue;
      const key = `${s.x},${s.z},${s.interaction},${s.routing}`;
      const p = seen.get(s.id);
      const e = p && p.key === key ? { key, checks: p.checks + 1 } : { key, checks: 1 };
      seen.set(s.id, e);
      if (mayBeStuck(s.interaction, !!s.routing, !!s.in_transit) && e.checks >= (s.routing ? 3 : 6)) stuck.add(`${s.name} on ${s.interaction} at ${s.lot ?? 'street'}`);
    }
    console.log(`${stamp()} stuck: ${stuck.size ? [...stuck].join('; ') : 'none'}`);
  }
  verdict = stuck.size ? `FAIL: ${stuck.size} stuck` : answered < 2 ? `UNKNOWN: sims_activity answered ${answered} times, stuck check not done` : 'PASS'; // docs/236
}
await alive.check();
if (softFails.length) { // docs/370 §37: the run went on past soft steps; it ends FAIL with every one listed
  console.log(`${stamp()} soft failures (${softFails.length}): ${softFails.join(' | ').slice(0, 3000)}`);
  verdict = softVerdict(verdict, softFails);
}
console.log(`${stamp()} ${r.id}: ${verdict} (expected: ${r.expect})`);
process.exit(verdict.startsWith('PASS') ? 0 : 1);

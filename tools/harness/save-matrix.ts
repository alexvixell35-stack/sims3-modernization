// Save-safety test matrix: proves the save-path fixes write the same save as the game, in one load, before a release.
//   node tools/harness/save-matrix.ts [--cases control,identical,...] [--travel] [--to france|university|future] [--direct] [--case-timeout 900]
//   --direct: university / future skip the queued trip interaction (agent `direct: true`; future: out and back); default the real queued trip
//   --stay: travel case only goes out and stays (no save away, no trip back) and leaves the save fixes as they are; for
//     profile-world.ts --travel, which runs a repro in the destination world after this exits (docs/117 §2.11)
//     A vacation trip is then 5 days, not 2: a 2-day trip ended during the 10 min ep-wa-tomb repro at x3 (2026-11-15 fr/cn/eg:
//     EA's trip-end timer sent the household home to Bridgeport mid-repro and the destination world's Sims, spawn_sims ones too, unloaded)
//   --trips N: travel case repeats the round trip (out, save away, back, save home) N times (default 1)
//   --clear-recovery: vacation trip 1 also sends clear_recovery (for callers that run one trip per call after an earlier vacation)
//   --mem-marks: travel case brackets the trips with [MemDiag] samples (agent mem_mark / mem_gc, docs/191; repro
//     leak-travel-roundtrip-x3): base + mem_gc before trip 1, then per trip marks away / home and a mem_gc at home; same tags
//     every trip, so node tools/mem-report.ts report shows per-trip deltas (gc-after = per trip after GC)
//   node tools/harness/save-matrix.ts --list            cases and what each checks
//   --trip-reload: case travel then loads its travel-home save and its travel-away save again, each against its own snapshot (two restarts)
//   node tools/harness/save-matrix.ts --reload-check    second half of case `reload`, after loading its ON save (printed commands)
//   node tools/harness/save-matrix.ts --reload-check --off   same for its OFF save in a second load; the later check compares both
//   --set kCloudedOtherSims[,name]   sets ts3fixes Instantiator bool tunables true before the first case (exit 1 if one does not
//     read back true) and logs them at the end
//   --script-on savestackmap[,name]   turns ts3fixes switches on before the first case and reads them back there and at the end: a
//     default-off save fix gets its matrix before it ships on. Exit 1 when one does not answer true.
//   node tools/harness/save-matrix.ts --self-check      log parsing and diff filtering, no game
//   --refuse-first (with --recloud-first --cases reload, no --lot; docs/370 §106.2): spawner spawn and AshPile on a lot, its re-cloud
//     held past the old clear point and refused by a save; the seeded objects stay; then that lot goes out in the reload case
//   --lot 0x<16 hex>: with --recloud-first, cloud that lot only; fails if it cannot be clouded
//   --recloud-first: before the first case, one re-cloud through recloud-free.ts (NPC visits and tied queues that refuse it are
//     cleared first, non-household Sims only; household and unknown scope never touched) until a lot is out (objects>=1), so the
//     cases save with a lot out (save-matrix-recloud-slot 2026-12-19: no lot out, every save-report carried=0). None out = "FAIL:
//     hollow repro: ..." and exit 1 before any case, never a PASS.
//   --new-game <file.world>: the job starts at the main menu (queue save "menu") and makes a new game on that world first; only the
//     NEW_GAME_DIALOGS titles are clicked there, any other dialog with a button fails the job and is named.
//     --strict-dialogs (set by queue.ts on both reload loads of such a job, also cycle.ts --save): the same title check, no new game.
//     Order: a lot clouded earlier this session, then no Sim on it, far from household Sims and camera, fewest objects. A lasting
//     role refusal drops the lot, a household one holds it until the list runs out (then 60 s wait), any other asks it again (5 tries). Limit 360 s, 900 s before travel-home; refusals counted per reason.
//   --fixes shipped: release mode (queue job key "saveMatrix": {"fixes": "shipped"}). The save fixes stay as the shipped ini and
//     ts3fixes defaults set them (never switched); "fixes" in every case = the shipped routing features [RouteAsync]
//     (/native?routeasync) and [Discourage] (counters +0x1074): "all on" = both on, "all off" = both off. [RouteGate] has no
//     runtime switch: on in both sides (its gates only wait while an async job runs, so with routeasync 0 the off side
//     never waits on them [inferred, ini notes]); reported as info. Every other check is unchanged. The queue runs the
//     reload case's two loads itself in this mode.
// Needs the probe server and a world in live mode (cycle.ts --save <save>). Never loads, launches or closes the game.
// Fixes under test, switched at runtime: ts3fixes `fastreftable` and `cachedreflection` (agent patches), ts3native footprint index
// (export ts3native_footprintMode), save compress (ts3native_counters +0x150, Verify +0x154) and save flush (+0x180).
// Every save is a new Matrix-<world>-<label>-<n> (Baseline-* refused); overwrites only hit the current Matrix-* save.
// Output: probe-out/save-matrix/<date>.jsonl (one row per case) and docs/data/results/<date>-save-matrix.md (one table per run).
// Windows-only by nature (game paths); times UTC.
import { menuReload } from './repro-loop.ts';
import { CAM_CLEAR_M, clearOfLot, farPoses, type V3 } from './camera-pose.ts';
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { appendFileSync, cpSync, existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync, openSync, readSync, closeSync } from 'node:fs';
import { homedir } from 'node:os';
import { join, resolve } from 'node:path';
import { tmpdir } from 'node:os';
import { parseArgs } from 'node:util';
import { readIndex, refpack } from '../extract-assemblies.ts';
import { GUARD_MS, stallGuard } from './game-alive.ts';
import { matchKnown } from './known-script-errors.ts';
import { BIN } from './game-exe.ts';
import { vanilla } from './vanilla.ts';
import { inWhy, recloudFree, type FreeIO, TRANSIENT } from './recloud-free.ts';
import { fileURLToPath } from 'node:url';
import { answerListed, NEW_GAME_DIALOGS, strictArgs } from './listed-dialogs.ts';
export { answerListed, NEW_GAME_DIALOGS };

const { values } = parseArgs({ options: {
  cases: { type: 'string' }, list: { type: 'boolean' }, 'self-check': { type: 'boolean' }, travel: { type: 'boolean' },
  to: { type: 'string', default: 'france' }, direct: { type: 'boolean' }, stay: { type: 'boolean' }, 'reload-check': { type: 'boolean' }, 'trip-reload': { type: 'boolean' }, off: { type: 'boolean' }, 'case-timeout': { type: 'string', default: '900' },
  trips: { type: 'string', default: '1' }, 'mem-marks': { type: 'boolean' }, port: { type: 'string', default: '47891' }, 'clear-recovery': { type: 'boolean' }, fixes: { type: 'string', default: 'all' }, 'script-on': { type: 'string', default: '' }, set: { type: 'string', default: '' },
  'recloud-first': { type: 'boolean' },
  // with --recloud-first: queue.ts adds extra loads after ON and OFF (held, held-check; second-check with --double-save)
  'save-held': { type: 'boolean' }, 'double-save': { type: 'boolean' }, extra: { type: 'string' },
  lot: { type: 'string' }, // with --recloud-first: cloud this lot only, never another
  'setup-repro': { type: 'string' }, // repros.json id run first in the loaded game (repro.ts run --no-load), before the world check
  'refuse-first': { type: 'boolean' }, // with --recloud-first --cases reload: seed a lot and have its clouding refused before the case
  'new-game': { type: 'string' }, 'strict-dialogs': { type: 'boolean' },
} });
if (values['refuse-first'] && (!values['recloud-first'] || values.lot !== undefined || values.cases !== 'reload')) { console.error('--refuse-first needs --recloud-first --cases reload and no --lot'); process.exit(2); }
if (values['save-held'] && !values['recloud-first']) { console.error('--save-held needs --recloud-first'); process.exit(2); }
if (values['double-save'] && !values['save-held']) { console.error('--double-save needs --save-held'); process.exit(2); }
if (values.lot !== undefined && (!values['recloud-first'] || !/^0x[0-9a-f]{16}$/i.test(values.lot))) { console.error(`--lot needs --recloud-first and 0x plus 16 hex digits, not ${values.lot}`); process.exit(2); }
let LOT = values.lot && '0x' + values.lot.slice(2).toUpperCase(); // --refuse-first sets it to the seeded lot
if (!['all', 'shipped'].includes(values.fixes!)) { console.error(`--fixes must be all or shipped, not ${values.fixes}`); process.exit(2); }
const SHIPPED = values.fixes === 'shipped';
const TRIPS = Number(values.trips);
if (!(Number.isInteger(TRIPS) && TRIPS >= 1 && TRIPS <= 10) || (TRIPS > 1 && values.stay)) { console.error(`--trips must be 1..10 and not with --stay, not ${values.trips}`); process.exit(2); }
const ROOT = resolve(import.meta.dirname, '..', '..');
const USER_DIR = process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
const SAVES = join(USER_DIR, 'Saves');
const LOG = join(BIN, 'ts3native.log');
const OUT = join(ROOT, 'probe-out', 'save-matrix');
const RES = join(ROOT, 'docs', 'data', 'results');
const PENDING = join(OUT, 'reload-pending.json');
const date = new Date().toISOString().slice(0, 10);
const base = `http://127.0.0.1:${values.port}`;
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
const stamp = () => new Date().toISOString().slice(11, 19);
const log = (m: string) => console.log(`${stamp()} ${m}`);

// ---------------------------------------------------------------- pure parts (covered by --self-check)

// null = in the new game in live mode, else what did not happen.
export async function newGame(file: string, io: { ag: (c: string, a?: object) => Promise<any>; sleep: (ms: number) => Promise<unknown>; now: () => number; log: (m: string) => void }): Promise<string | null> {
  let bad = '', menu = false, silent = ''; // silent: the newest reply was missing or slow
  const ag = async (c: string, a?: object) => {
    const t0 = io.now(), r = await io.ag(c, a), s = Math.round((io.now() - t0) / 1000);
    silent = r?.ok === false ? `no answer from ${c}: ${r.error}` : s >= 10 ? `late answer: ${c} took ${s} s` : '';
    return r;
  };
  const fail = (what: string) => bad || (silent ? `${what} (${silent})` : what);
  const answer = async () => {
    const r = await answerListed({ ag, log: io.log });
    bad = r.bad;
    if (r.clicked === NEW_GAME_DIALOGS[0]) menu = true;
  };
  const until = async (what: string, maxS: number, probe: () => Promise<boolean>) => {
    for (const t0 = io.now(); io.now() - t0 < maxS * 1000; await io.sleep(5000)) {
      await ag('dialog_expect', { seconds: 900 }); // no accept: the in-game autopilot leaves every dialog to this loop
      await answer();
      if (bad) return false;
      if (await probe()) { io.log(`new-game: ${what}`); return true; }
    }
    return false;
  };
  const picker = async (...keys: string[]) => { const r = (await ag('picker_state')).result; return keys.every(k => r?.[k] === true); };
  await ag('autopilot', { dialogs: false }); // the in-game autopilot clicks unknown dialogs: off for the whole job
  if (!await until('menu', 330, async () => menu)) return fail('no main menu');
  await ag('load_world', { file, state: 'PlayFlow' }); // the answer can be lost to the load: the picker state decides
  if (!await until('family picker', 600, () => picker('controller', 'model_ready'))) return fail(`no family picker for ${file}`);
  await ag('picker_play');
  if (!await until('live', 300, () => picker('live', 'target_active'))) return fail('picker_play did not reach live mode');
  await ag('dialog_expect', { seconds: 0 });
  return null;
}

const SAVE_FIXES = ['fastreftable', 'cachedreflection', 'footprint', 'compress', 'flush'] as const;
const ROUTE_FIXES = ['routeasync', 'discourage'] as const; // --fixes shipped
type Fix = typeof SAVE_FIXES[number] | typeof ROUTE_FIXES[number];
// --set names, read back: off = answered and not true; unread = the agent call itself failed (ag() gives {ok:false} on an
// error or time-out; the call after a time-out answers "previous request still pending"), asked once more after 10 s.
// A failed read is reported as a failed read, never as off and never as on (othersims triage 1230: a time-out read as "NOT ON").
export type TunableRead = { off: string[]; unread: string[] };
export async function tunablesRead(ag: (c: string, a?: any) => Promise<any>, names: string[], pause: (ms: number) => Promise<unknown> = sleep, raw?: (n: string, r: any) => void): Promise<TunableRead> {
  const off: string[] = [], unread: string[] = [];
  for (const n of names) {
    const get = () => ag('reflect_get', { path: `Ts3Fixes.Instantiator.${n}` });
    let r = await get();
    if (r?.ok === false) { await pause(10000); r = await get(); }
    raw?.(n, r);
    // mutant: ["a failed read counts as off","if (r?.ok === false) unread.push(","if (false) unread.push("]
    if (r?.ok === false) unread.push(`${n} (${String(r.error ?? 'no answer').slice(0, 120)})`);
    // mutant: ["a false read counts as on","else if (!/^true$/i.test(String(r?.result))) off.push(n)","else if (false) off.push(n)"]
    else if (!/^true$/i.test(String(r?.result))) off.push(n);
  }
  return { off, unread };
}
export const tunablesLine = (names: string[], t: TunableRead) => t.off.length || t.unread.length
  ? [t.off.length ? `NOT ON: ${t.off.join(', ')}` : '', t.unread.length ? `NOT READ (agent call failed): ${t.unread.join(', ')}` : ''].filter(Boolean).join('; ')
  : `${names.join(', ')} on`;
// --recloud-first with --set kCloudedOtherSims: another Sim has to be gone from a far lot before the first save, or the cases test nothing.
// The line as ts3native.log has it: DiagLine text is written as "ts3fixes: <line>" (userdiag.cpp UdOtherLine), never bare.
export const LEFT = /^ts3fixes: other-sims: type=\S+ [^\r\n]* act=left [^\r\n]*/m;
const OTHER_LINE = /^ts3fixes: other-sims(?:-pass)?: [^\r\n]*/gm;
// RecloudTriggerCore.kHarnessQuietS: every harness re-cloud op (recloud-poll too) holds RtGate, so the other-Sims own pass
// (OsPass) does not run for this long after recloud-first's last poll. The wait for a Sim that left starts after it.
export const HARNESS_QUIET_S = 120;
// only the placed Sim on the placed lot, the caller's log starts at the placement; ids are hex in the log
export type Placed = { sim: string; lot: string };
export async function otherLeft(io: { now: () => number; sleep: (ms: number) => Promise<unknown>; log: () => string }, placed: Placed, maxS = 180, quietS = HARNESS_QUIET_S, holdS = Infinity): Promise<string> {
  let held: number | undefined;
  for (const end = io.now() + (quietS + maxS) * 1000; ;) {
    const log = io.log(), m = [...log.matchAll(new RegExp(LEFT, 'gm'))].find(x => {
      const id = / id=([0-9A-F]+) lot=([0-9A-F]+) act=left /.exec(x[0]);
      // mutant: ["any Sim on any lot counts","return !!id && BigInt('0x' + id[1])","return true || !!id && BigInt('0x' + id[1])"]
      return !!id && BigInt('0x' + id[1]) === BigInt(placed.sim) && BigInt('0x' + id[2]) === BigInt(placed.lot);
    });
    if (m) return `other-left: PASS ${m[0]}`;
    const last = [...log.matchAll(OTHER_LINE)].map(x => / id=([0-9A-F]+) lot=\S+ act=(\w+)/.exec(x[0])).filter(x => x && BigInt('0x' + x[1]) === BigInt(placed.sim)).at(-1);
    held = last?.[2] === 'hold' ? held ?? io.now() : undefined;
    // mutant: ["a held Sim is waited for","io.now() - held > holdS * 1000","false"]
    if (held !== undefined && io.now() - held > holdS * 1000) return `other-left: HELD ${last![0].trim()}`;
    // mutant: ["no Sim left passes","return `FAIL: hollow repro: other-left: no other Sim left","return `other-left: PASS no other Sim left"]
    if (io.now() >= end) {
      const seen = log.match(OTHER_LINE) ?? [];
      return `FAIL: hollow repro: other-left: the placed Sim did not leave its lot in ${maxS} s after the ${quietS} s harness quiet; other-sims lines in the log: ${seen.length}${seen.length ? `, last: ${seen.at(-1)}` : ' (the own pass asked no Sim)'}`;
    }
    await io.sleep(2000);
  }
}
// The placed Sim is a staff role Sim or a tourist and the shipped hold list keeps both, so a test run takes those two words out. restore() puts the
// list back; an error nobody catches restores it too. A killed process does not (the value lives in that game process only).
export async function holdWithoutTourist(ag: (c: string, a?: any) => Promise<any>, out: (l: string) => void, proc: { once: (e: any, f: any) => unknown; exit: (n: number) => unknown } = process) {
  const path = 'Ts3Fixes.Instantiator.kCloudedOtherSimsHold';
  const set = async (value: string) => {
    await ag('reflect_set', { path, value });
    const r = await ag('reflect_get', { path });
    return r?.ok === true && r.result === value;
  };
  const got = await ag('reflect_get', { path });
  const was: unknown = got?.result;
  out(`hold list before the test: ${JSON.stringify(got)}`);
  // mutant: ["an unread hold list is written","if (got?.ok !== true || typeof was !== 'string')","if (false)"]
  if (got?.ok !== true || typeof was !== 'string') return { fail: 'the hold list was not read', restore: async () => true };
  const restore = async () => {
    const ok = await set(was);
    out(`hold list restored: ${ok ? 'yes' : 'NO'}`);
    return ok;
  };
  proc.once('uncaughtException', async (e: unknown) => {
    console.error(e);
    // mutant: ["a crash leaves the list changed","await restore().catch(() => false);",""]
    await restore().catch(() => false);
    proc.exit(1);
  });
  // mutant: ["the placed types stay held","filter(x => !['tourist', 'staff'].includes(x.trim().toLowerCase()))","filter(x => true)"]
  const next = was.split(',').filter(x => !['tourist', 'staff'].includes(x.trim().toLowerCase())).join(',');
  const ok = await set(next);
  out(`hold list for the test (tourist and staff taken out), read back ${ok ? 'yes' : 'NO'}: ${next}`);
  return { fail: ok ? '' : 'the hold list without tourist and staff was not read back', restore };
}
// The forced situation for other-left: a non-household Sim on a far, unseen, loaded lot, read back through the product's own
// checks. Anything unread, unanswered or not as needed is HOLLOW: never a PASS, never a product FAIL.
export const LOT_DIAG_M = 91; // 64 x 64 lot diagonal: a camera distance to one point, less this, bounds the distance to the lot
const DEC = /^\d+$/;
export async function placeOther(ag: (c: string, a?: any) => Promise<any>, recloudLot?: string | string[], skip: string[] = [], out: (l: string) => void = () => {}): Promise<string> {
  const hollow = (why: string) => `FAIL: hollow repro: other-place: ${why}`;
  const ask = async (cmd: string, a?: any): Promise<any> => {
    const r = await ag(cmd, a);
    // mutant: ["no answer is taken as an answer","if (!r?.ok || r.result === undefined || r.result === null)","if (false)"]
    if (!r?.ok || r.result === undefined || r.result === null) throw new Error(`no answer from ${cmd} ${a?.path ?? ''}: ${r?.error ?? 'empty'}`);
    return r.result;
  };
  const F = 'Ts3Fixes.Fixes.', LOTS = 'Sims3.Gameplay.Core.LotManager.AllLots';
  const call = (name: string, ...args: any[]) => ask('reflect_call', { path: F + name, args });
  const bool = async (name: string, ...args: any[]) => {
    const v = String(await call(name, ...args)).toLowerCase();
    if (v !== 'true' && v !== 'false') throw new Error(`${name} answered ${v}`);
    return v === 'true';
  };
  const num = (v: any, what: string) => { if (typeof v !== 'number' || !Number.isFinite(v)) throw new Error(`${what} is not a number`); return v; };
  const point = async (cmd: string, path: string) => { const v = await ask(cmd, { path }); return { x: num(v.x, path), z: num(v.z, path) }; };
  try {
    const home: any[] = await ask('list_sims', { scope: 'household' });
    const members = home.filter(s => s.in_world);
    if (!members.length) return hollow('no household Sim in the world to measure from');
    const outM = num(await call('RtOutM'), 'RtOutM'), camM = num(await call('RtCamM'), 'RtCamM');
    // reflect answers a 64-bit lot id as a JSON number: matched by its rounding, and an id that shares it is not used
    const ids = (await ask('list_lots')).map((l: any) => String(l.id)).filter((i: string) => DEC.test(i));
    const byNum = new Map<number, string | null>();
    for (const i of ids) byNum.set(Number(i), byNum.has(Number(i)) ? null : i);
    const cam: { x: number; z: number }[] = [];
    for (const m of ['GetTarget', 'GetPosition']) cam.push(await point('reflect_call', `Sims3.SimIFace.CameraController.${m}`));
    // every reason this lot (and the point p on it) does not hold the situation; empty = it does
    const why = async (id: string, lot: string, p: { x: number; z: number }) => {
      // mutant: ["the recloud-first lot is used","if ([recloudLot ?? []].flat().some(x => BigInt(id) === BigInt(x)))","if (false)"]
      if ([recloudLot ?? []].flat().some(x => BigInt(id) === BigInt(x))) return 'it is the recloud-first lot';
      // mutant: ["a born clouded lot is used","if (Number(await call('CbIndex', id)) !== -1)","if (false)"]
      if (Number(await call('CbIndex', id)) !== -1) return 'born clouded';
      // mutant: ["a lot already out or held is used","if (await bool('RcIsOut', id) || await bool('PlHeld', id))","if (false)"]
      if (await bool('RcIsOut', id) || await bool('PlHeld', id)) return 'out or held';
      // mutant: ["a camera near the lot passes","if (cam.some(c => Math.hypot(c.x - p.x, c.z - p.z) - LOT_DIAG_M < camM))","if (false)"]
      if (cam.some(c => Math.hypot(c.x - p.x, c.z - p.z) - LOT_DIAG_M < camM)) return 'camera near';
      // mutant: ["an exempt, seen or death-pass lot is used","if (await bool(n, lot))","if (false)"]
      for (const n of ['FarLotExempt', 'RtSeen', 'OsDeathPass']) if (await bool(n, lot)) return n;
      // mutant: ["a lot near the household is used","< outM) return `household near","< -1) return `household near"]
      for (const m of members) if (num(await call('CldDist', `@obj:${m.object_id}.Position`, lot), 'CldDist') < outM) return `household near (${m.name})`;
      return '';
    };
    // the placed Sim: an off-hours role Sim (a town has them at any hour), a tourist when no such one is left
    const roles = ['staff', 'tourist'], refused: string[] = [];
    const refuse = (w: string) => { refused.push(w); out(`other-place: refused ${w}`); };
    // empty = the Sim is on the lot, the product would let it leave, and the lot still holds the situation
    const check = async (target: { id: string; lot: string }, put: any): Promise<string> => {
      // mutant: ["a wrong lot from os_role passes","if (!/^[0-9A-F]+$/i.test(put.lot) || BigInt(`0x${put.lot}`) !== BigInt(target.id))","if (false)"]
      if (!/^[0-9A-F]+$/i.test(put.lot) || BigInt(`0x${put.lot}`) !== BigInt(target.id)) return `os_role put ${put.name} on lot=${put.lot}, not the target lot`;
      const world: any[] = await ask('list_sims', { scope: 'world' });
      const npc = world.find(s => s.object_id && String(s.id) === BigInt(`0x${put.id}`).toString());
      if (!npc) return `${put.name} is not in the world Sim list after os_role`;
      const sim = `@obj:${npc.object_id}`;
      const on = await ask('reflect_get', { path: `${sim}.LotCurrent.LotId` });
      // mutant: ["a Sim not on the lot passes","if (on !== Number(target.id))","if (false)"]
      if (on !== Number(target.id)) return `${npc.name} is not on the target lot after os_role`;
      // true covers household and unknown scope
      // mutant: ["a Sim that became household passes","if (await bool('CqHousehold', sim, null)) return `after","if (false) return `after"]
      if (await bool('CqHousehold', sim, null)) return `after the move ${npc.name} is household or unknown scope`;
      for (const [i, m] of ['GetTarget', 'GetPosition'].entries()) cam[i] = await point('reflect_call', `Sims3.SimIFace.CameraController.${m}`);
      const bad = await why(target.id, target.lot, await point('reflect_get', `${sim}.Position`));
      // mutant: ["a failed read-back passes","if (bad) return","if (false) return"]
      if (bad) return `after the move: ${bad}`;
      const says = String(await call('OtherSimsCheck', `ask ${put.id}`));
      // mutant: ["a Sim the product holds passes","if (!/ (leave|hold leaving)( |$)/.test(says))","if (false)"]
      if (!/ (leave|hold leaving)( |$)/.test(says)) return `the product does not let it leave: ${says}`;
      return '';
    };
    let asked = 0, fit = 0;
    // one candidate per lot: a refused Sim stays where it was put and would hold that lot
    for (let n = 0; n < 600 && roles.length && skip.length < 24; n++) {
      const lot = `${LOTS}[${n}]`, got = await ag('reflect_get', { path: `${lot}.LotId` });
      if (!got?.ok) break; // past the last lot
      const id = byNum.get(got.result);
      if (!id) continue; // world lot, or an id that is not told apart
      asked++;
      // shortcut: Lot.Position as the drop point; a Sim that does not land on the lot fails the read-back below
      const p = await point('reflect_get', `${lot}.Position`);
      if (await why(id, lot, p)) continue;
      // a lot the product keeps in for good (the household names the lab or the subway there) could not be clouded after the Sim left
      // mutant: ["a lot the re-cloud pick refuses is used","if (!await bool('RcPickOk', lot, null, null)) continue;",""]
      if (!await bool('RcPickOk', lot, null, null)) continue;
      fit++;
      const hex = BigInt(id).toString(16).toUpperCase(), target = { id, lot };
      while (roles.length) {
        // setup only: os_role picks the Sim (never a held type) and puts it on the lot; the leave stays the product's own exit
        const r = await ag('os_role', { do: 'place', lot: hex, role: roles[0], skip: skip.join(','), strip: true });
        if (!r?.ok || !r.result) { refuse(`role ${roles.shift()}: no answer from os_role : ${r?.error ?? 'empty'}`); continue; }
        const put = r.result;
        skip.push(String(put.id).toUpperCase());
        const bad = await check(target, put).catch((e: any) => String(e.message));
        if (!bad) return `other-place: PASS ${put.name} id=0x${put.id} on lot=0x${hex.padStart(16, '0')}`;
        refuse(`${put.name} id=0x${put.id} role=${roles[0]} lot=0x${hex}: ${bad}`);
        break;
      }
    }
    if (!fit) return hollow(`no loaded lot holds the situation (${asked} of ${ids.length} asked)`);
    return hollow(`no candidate passed (${fit} lots tried, ${skip.length} Sims), last: ${refused.at(-1)}`);
  } catch (e: any) {
    return hollow(e.message);
  }
}
export async function setTunables(ag: (c: string, a?: any) => Promise<any>, names: string[], pause: (ms: number) => Promise<unknown> = sleep): Promise<TunableRead> {
  const t: TunableRead = { off: [], unread: [] };
  for (const n of names) {
    const path = `Ts3Fixes.Instantiator.${n}`;
    await ag('reflect_set', { path, value: true });
    const r = await tunablesRead(ag, [n], pause);
    t.off.push(...r.off); t.unread.push(...r.unread);
  }
  // the role hooks follow kCloudedOtherSims only through this call
  // mutant: ["a failed role hook call passes",".ok) t.off.push('ApplyOtherSimsRole')",".ok) t.off.push()"]
  if (names.includes('kCloudedOtherSims') && !(await ag('reflect_call', { path: 'Ts3Fixes.Fixes.ApplyOtherSimsRole' })).ok) t.off.push('ApplyOtherSimsRole');
  return t;
}
// the --script-on switches that the agent's `patches` answer does not show as on
export const scriptNotOn = (names: string[], p: any) => names.filter(n => p?.[n] !== true);
// --recloud-first: the verdict line; a lot out with objects>=1 is the only PASS
export const RECLOUD_ACCEPT = '^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ';
export const RECLOUD_ROUNDS_S = 360, RECLOUD_ROUND_MS = 30_000; // rounds over every lot until this budget; a new round after this wait
export const RECLOUD_HOME_S = 900; // travel-home only: after the trip no lot went out within 360 s (chain195)
const TRIP_LOT = '0xF59000345CBEAE40'; // went out in 5 of 5 trip smoke runs, 97 objects; others are the fallback
const RECLOUD_SAME_TRIES = 5, RECLOUD_RETRY_MS = 10_000; // a one-time refusal: the same lot again after this quiet pause
// a role refusal drops the lot for good. A household refusal can pass after travel: the lot is held until the list has run out
const RECLOUD_ROLE = /a role, situation or service refers to the lot/;
// `desim in flight` is the one household-lives-here answer that passes at once
const RECLOUD_HOUSEHOLD = /a household lives here(?! \(desim kept: desim in flight)|frozen lot cancelled \(household\)|: household(?= \(accept |$)/;
const RECLOUD_HOUSEHOLD_MS = 60_000; // no agent call during this wait
const RECLOUD_NEAR_M = 100; // shortcut: ordering only, no check hangs on it
export interface LotFacts { was: boolean; sims: number; near: boolean; homed?: boolean; single?: boolean; objects: number }
// best first: more than one object to compare, clouded earlier this session, no Sim on it, far from household Sims and camera, no household, not empty (cannot pass), fewest objects
export const lotOrder = (a: LotFacts, b: LotFacts): number =>
  // mutant: ["facts do not order the lots","+b.was - +a.was ||","0 ||"]
  +!!a.single - +!!b.single || +b.was - +a.was || +(a.sims > 0) - +(b.sims > 0) || +a.near - +b.near || +!!a.homed - +!!b.homed || +(a.objects === 0) - +(b.objects === 0) || a.objects - b.objects || 0;
// compare: given for a save whose clouded lot is compared by id after load; counts its objects to compare, 0 = never picked
export async function recloudFirst(io: FreeIO, budgetS = RECLOUD_ROUNDS_S, compare?: (lot: string) => number, reread?: (lot: string) => Promise<void>, first?: string, only?: string): Promise<string> {
  const path = 'Ts3Fixes.Fixes.CloudedBornCheck', ask = async (op: string) => {
    if (op.startsWith('recloud:')) await reread?.(op.slice(8)); // the list to compare is the one right before the lot goes out
    // mutant: ["another lot passes for the chosen one","only ? RECLOUD_ACCEPT.replace","false ? RECLOUD_ACCEPT.replace"]
    return recloudFree({ path, op, accept: only ? RECLOUD_ACCEPT.replace('0x[0-9A-F]{16}', only) : RECLOUD_ACCEPT, maxS: 600 }, io);
  };
  const end = io.now() + budgetS * 1000;
  const refused = new Map<string, string>(), counts = new Map<string, number>(), dropped = new Set<string>(), held = new Set<string>();
  let skip: string | undefined, lots: any[] | null = null;
  const hex = (id: unknown) => '0x' + BigInt(id as string).toString(16).toUpperCase().padStart(16, '0');
  const seen = () => new Set([...io.log().matchAll(/recloud (?:out|in) lot=(0x[0-9A-F]{16})/g)].map(m => m[1]));
  // a fact that cannot be read only moves the lot back in the order
  const fact = async (cmd: string, args: object): Promise<any> => { try { return (await io.ag(cmd, args))?.result; } catch { return undefined; } };
  const ordered = async (l: any[]): Promise<any[]> => {
    const home = await fact('reflect_get', { path: 'Sims3.Gameplay.CAS.Household.ActiveHousehold.LotHome.LotId' });
    const points: any[] = [await fact('reflect_call', { path: 'Sims3.SimIFace.CameraController.GetTarget' })];
    for (const s of (await fact('list_sims', { scope: 'household' })) ?? []) if (s.in_world) points.push(await fact('reflect_get', { path: `@obj:${s.object_id}.Position` }));
    const was = seen(), out: (LotFacts & { x: any })[] = [];
    for (const x of l) {
      // the reflected id is a JSON number: compared by its rounding
      // mutant: ["the household's home lot is asked","if (Number(x.id) === home) continue;",""]
      if (Number(x.id) === home) continue;
      if (dropped.has(hex(x.id)) || !(x.household || String(x.type).startsWith('community') || was.has(hex(x.id)))) continue;
      const o = await fact('lot_objects', { lot: x.id, samples: 0 }), c = o?.lot?.centre;
      out.push({ x, single: compare?.(hex(x.id)) === 1, homed: !!x.household, was: was.has(hex(x.id)), sims: o?.sims ?? 1, objects: o?.objects ?? Number.MAX_SAFE_INTEGER, near: !c || points.some(p => p && Math.hypot(p.x - c.x, p.z - c.z) < RECLOUD_NEAR_M) });
    }
    return out.sort(lotOrder).map(f => f.x).sort((a, b) => +(hex(b.id) === first) - +(hex(a.id) === first));
  };
  // the next lot the product may let out, in lotOrder; homes only when recloud-would accepts (RcOut's own refusals still apply)
  const next = async (): Promise<string | undefined> => {
    if (!lots) {
      const l = (await io.ag('list_lots', { args: [] }))?.result;
      lots = Array.isArray(l) ? await ordered(l) : [];
    }
    for (let x = lots.shift(); x; x = lots.shift()) {
      const id = hex(x.id);
      // mutant: ["the refused pick is asked again at once", "id === skip || ", ""]
      if (id === skip || dropped.has(id) || held.has(id)) continue;
      // mutant: ["a lot with nothing to compare is picked","compare && !compare(id)","false"]
      if (compare && !compare(id)) {
        await reread?.(id);
        if (!compare(id)) {
          // a clouded lot lists no objects: held for a later round, not dropped
          const state = String((await io.ag('reflect_call', { path, args: [`recloud-instate:${id}`] }))?.result);
          if (/ clouded=1 /.test(state)) { held.add(id); refused.set(id, 'clouded while listed'); } else { dropped.add(id); refused.set(id, 'no object to compare (empty, or moving types only)'); }
          continue;
        }
      }
      if (x.household) {
        const would = String((await io.ag('reflect_call', { path, args: [`recloud-would:${id}`] }))?.result);
        if (!/ accept$/.test(would)) { refused.set(id, would); continue; }
      }
      return id;
    }
  };
  const why = () => [...refused].map(([l, w]) => `${l}: ${w}`).join('; ');
  const tally = () => [...counts].map(([w, n]) => `${w} x${n}`).join(', ');
  // every lot had its turn: Sims move while the clock runs, so new rounds until the limit; none left but dropped ones ends it
  const nextRound = async (): Promise<string | undefined> => {
    let id = await next();
    while (!id && [...refused.keys()].some(l => l !== 'pick' && !dropped.has(l)) && io.now() < end) {
      // mutant: ["one round only", "lots = null; skip = undefined;", "break;"]
      // mutant: ["a household lot is dropped for good","held.clear();",""]
      await io.sleep(held.size ? RECLOUD_HOUSEHOLD_MS : RECLOUD_ROUND_MS); // selftest-pure-ok: injected clock, the self-check passes a fake one
      held.clear();
      lots = null; skip = undefined;
      id = await next();
      if (io.now() >= end) return undefined;
    }
    return id;
  };
  // a lot this session put out and still out counts (chain212: the job's first re-cloud left one out, travel-start asked for a second).
  // With `compare` only one that listed objects when the census was taken: a lot out lists none.
  const session = io.log(), puts = session.slice(Math.max(0, session.lastIndexOf('recloud: world quit with ')));   // the quit world's lots are gone
  const last = new Map([...puts.matchAll(/recloud (out|in) lot=(0x[0-9A-F]{16}) ([^\r\n]*)/g)].map(m => [m[2], m]));
  for (const [, way, id, rest] of last.values()) {
    // mutant: ["a lot back in is reused","way !== 'out' || ",""]
    // mutant: ["an empty lot out is reused","objects=[1-9]","objects=[0-9]"]
    // mutant: ["a reused lot needs nothing to compare"," || (compare && !compare(id))",""]
    if ((only && id !== only) || way !== 'out' || !/^objects=[1-9][0-9]* census=0x[0-9A-F]+ /.test(rest) || (compare && !compare(id))) continue;
    const state = String((await io.ag('reflect_call', { path, args: [`recloud-instate:${id}`] }))?.result);
    // mutant: ["the log alone says the lot is out","/ clouded=1 /.test(state)","true"]
    if (/ clouded=1 /.test(state)) return `recloud-first: PASS already out: recloud out lot=${id} ${rest}`;
  }
  // with `compare` the product's own pick cannot be held to it; else a lot from earlier in this session goes first, else that pick
  // mutant: ["the chosen lot is ignored","only ?? (","("]
  let lot = only ?? (compare ? await nextRound() : seen().size ? await next() : undefined);
  if (compare && !lot) return `FAIL: hollow repro: recloud-first: no lot with an object to compare was free: ${why()}`;
  let r = await ask(lot ? `recloud:${lot}` : 'recloud');
  if (!lot) lot = skip = [...io.log().matchAll(/recloud pick lot=(0x[0-9A-F]{16})/g)].at(-1)?.[1];
  let tries = 0;
  while (!r.ok) {
    // a job still running is no refusal: one job slot, and asking another lot would lose its late success
    // mutant: ["a running job counts as refused","if (/running recloud/.test(String(r.error)))","if (false)"]
    if (/running recloud/.test(String(r.error))) return `FAIL: recloud-first: job still running after 600 s: ${[why(), `${lot ?? 'pick'}: ${String(r.error).replace(/^hollow: /, '')}`].filter(Boolean).join('; ')}`;
    const msg = String(r.error).replace(/^hollow: /, ''), kind = msg.replace(/^recloud: (?:recloud refused |REFUSED )?(?:lot=)?(?:0x[0-9A-F]+: )?/, '').replace(/ sim=.*$| \(accept .*$/g, '').replace(/\b\d+\b/g, 'N');
    refused.set(lot ?? 'pick', msg);
    counts.set(kind, (counts.get(kind) ?? 0) + 1);
    io.out(`recloud-first: refused (${refused.size} lots): ${lot ?? 'pick'}: ${msg}`);
    // mutant: ["a refused re-cloud ends the case", "if (io.now() >= end) break;", "break;"]
    // a chosen lot is the case: no other lot stands in for it
    if (only || io.now() >= end) break;
    // mutant: ["a role refusal is retried","const role = RECLOUD_ROLE.test(msg)","const role = false"]
    const role = RECLOUD_ROLE.test(msg), household = RECLOUD_HOUSEHOLD.test(msg);
    if (lot && role) dropped.add(lot);
    else if (lot && household) held.add(lot);
    // mutant: ["a one-time refusal leaves the lot","++tries < RECLOUD_SAME_TRIES","false"]
    // mutant: ["one lot is asked forever","++tries < RECLOUD_SAME_TRIES","true"]
    else if (lot && ++tries < RECLOUD_SAME_TRIES) {
      await io.sleep(RECLOUD_RETRY_MS); // selftest-pure-ok: injected clock; no agent call during the pause
      if (io.now() >= end) break;
      r = await ask(`recloud:${lot}`);
      continue;
    }
    tries = 0;
    const id = await nextRound();
    if (!id) break;
    lot = id;
    r = await ask(`recloud:${id}`);
  }
  // mutant: ["a refused re-cloud passes", "r.ok ?", "true ?"]
  return r.ok ? `recloud-first: PASS ${r.result}` : `FAIL: hollow repro: recloud-first: ${only ? `chosen lot ${only} not clouded: ` : ''}refusals: ${tally()}; lots: ${why()}`;
}
// exactly this lot: a refusal is asked again on it, no other lot is taken
export async function cloudLot(io: FreeIO, lot: string, budgetS = 360): Promise<string> {
  const accept = `^recloud: recloud out lot=${lot} objects=[1-9][0-9]* `;
  for (const end = io.now() + budgetS * 1000; ;) {
    const r = await recloudFree({ path: 'Ts3Fixes.Fixes.CloudedBornCheck', op: `recloud:${lot}`, accept, maxS: 600 }, io);
    if (r.ok) return `cloud-lot: PASS ${r.result}`;
    const why = String(r.error).replace(/^hollow: /, '');
    // mutant: ["a refused lot passes","return `FAIL: hollow repro: cloud-lot: ${lot}","return `cloud-lot: PASS ${lot}"]
    if (/running recloud/.test(why) || io.now() >= end) return `FAIL: hollow repro: cloud-lot: ${lot}: ${why}`;
    io.out(`cloud-lot: refused, same lot again: ${why}`);
    await io.sleep(10_000);
  }
}
export type PlacedCensus = Census & { lot: string; sim: string; home: string };
type Ag = (cmd: string, args?: object) => Promise<any>;
// EA's own way home for a tourist (GoHome.SendTouristHome): the role ends and the Sim is packed into a MiniSimDescription
export const PACKED = "EA's record of Sims from other worlds";
// the household of a Sim by SimDescription id (hex), or PACKED; '' = no record, or no household
export const simHome = async (ag: Ag, sim: string): Promise<string> => {
  const id = BigInt(sim).toString(), r = await ag('sim_details', { sim: id });
  if (r?.ok) return String(r.result?.household ?? '');
  const m = await ag('reflect_call', { path: 'Sims3.Gameplay.CAS.MiniSimDescription.Find', args: [id] });
  // mutant: ["a Sim without any record counts as packed","m?.ok && m.result ? PACKED","true ? PACKED"]
  return m?.ok && m.result ? PACKED : '';
};
// the placed lot (objects by lot id, loaded) and the placed Sim's household; nothing to compare = HOLLOW
export async function placedCensus(ag: Ag, placed: Placed, take: (ag: Ag, lot: string) => Promise<Census & { lot: string }> = takeCensus): Promise<PlacedCensus> {
  const census = await take(ag, BigInt(placed.lot).toString()), home = await simHome(ag, placed.sim);
  // mutant: ["a lot with nothing to compare passes","if (!census.objects.length)","if (false)"]
  if (!census.objects.length) throw new Error(`FAIL: hollow repro: placed-census: no stable object on lot ${placed.lot}`);
  // mutant: ["an unread Sim record passes","if (!home)","if (false)"]
  if (!home) throw new Error(`FAIL: hollow repro: placed-census: no household read for Sim ${placed.sim}`);
  return { ...census, sim: placed.sim, home };
}
export const simCheck = (before: PlacedCensus, home: string): Check => {
  // a packed tourist may be called back into town at any time: only a Sim with no record at all is gone then
  // mutant: ["a gone Sim passes","home !== '' && (home === before.home || before.home === PACKED)","true"]
  // mutant: ["a Sim moved to another household passes","home === before.home || before.home === PACKED","true"]
  const ok = home !== '' && (home === before.home || before.home === PACKED);
  return { name: 'placed Sim', status: ok ? 'pass' : 'fail', why: ok ? `${before.sim} still in ${home}` : `${before.sim} gone from household ${before.home} (now ${home || 'no record'})` };
};
// '' = both other-Sims switches read True; else the FAIL reason with the raw answers
export async function switchesOn(ag: (c: string, a?: any) => Promise<any>, when: string, pause: (ms: number) => Promise<unknown> = sleep, out: (n: string, r: any) => void = () => {}): Promise<string> {
  const raw: string[] = [];
  const t = await tunablesRead(ag, ['kCloudedOtherSims', 'kCloudedOtherSimsOwnPass'], pause, (n, r) => { raw.push(`${n}=${JSON.stringify(r)}`); out(n, r); });
  // mutant: ["a switch that is off passes","t.off.length || t.unread.length ?","false ?"]
  return t.off.length || t.unread.length ? `FAIL: other-Sims switches not True ${when}: ${raw.join('; ')}` : '';
}
// the reload check's switches after a load: `set` is the reload case's --set list from the pending file
// mutant: ["a pending file without set passes","if (!set) return","if (false) return"]
export async function reloadSwitches(set: string[] | undefined, ag: (c: string, a?: any) => Promise<any>, side: string, pause?: (ms: number) => Promise<unknown>, out?: (n: string, r: any) => void): Promise<Check[]> {
  if (!set) return [{ name: 'switches after load', status: 'fail', why: 'pending file has no set (saved by an older tool): run case reload again' }];
  const why = set.includes('kCloudedOtherSims') ? await switchesOn(ag, `after the ${side} load`, pause, out) : '';
  return why ? [{ name: 'switches after load', status: 'fail', why }] : [];
}
// PENDING (exit 0) only while the other load is still to come and this one failed nothing
// mutant: ["a failed first load stays pending","!done && !checks.some(c => c.status === 'fail')","!done"]
export const reloadPending = (done: boolean, checks: Check[]): boolean => !done && !checks.some(c => c.status === 'fail');
// a hollow stop between the two reload saves: the save-off checks are still reported
export const hollowAfterOff = (off: Check[], why: string): Check[] => [...off, { name: 'case ran', status: 'fail', why }];
// mutant: ["a switch that stayed off passes","names.filter(n => p?.[n] !== true)","names.filter(n => false)"]
// a re-cloud before `save`; refused = the job fails with the product's reasons, never a save without its lot
// notCovered (travel-away, travel-home): no free lot is a skip row, never a pass; a job still running stays a failure
export async function reCloud(save: string, put: () => Promise<string>, notCovered?: Check[]): Promise<void> {
  const v = await put();
  if (v.startsWith('recloud-first: PASS')) return;
  if (!notCovered || !v.startsWith('FAIL: hollow repro: ')) throw new Error(`${save}: no lot could be put out: ${v}`);
  notCovered.push({ name: `${save} clouded lot`, status: 'skip', why: `not covered: ${v}` });
}
// trip claim: the lot is out right before the trip starts, and in again (census equal) before the trip's first save
export async function tripLotOut(io: Pick<FreeIO, 'ag'>, lot: string): Promise<Check> {
  const state = String((await io.ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [`recloud-instate:${lot}`] }))?.result);
  const out = / clouded=1 /.test(state);
  return { name: 'lot out at trip start', status: out ? 'pass' : 'fail', why: out ? `lot ${lot} clouded=1` : `hollow repro: lot ${lot} did not reach the trip clouded: ${state}` };
}
export function tripPageIn(log: string, off: number, lot: string): Check {
  const c = lotsInCheck('trip-out travel', log, off, log.length, lot);
  // a Sim can load the lot after the clouded=1 check: then the travel save's page-in was never tested
  const why = inWhy(log.slice(off), lot), ok = c.status === 'pass', save = why.n > 0 && /^save(complete)?\b/.test(why.why); // the save barrier pages in as savecomplete too
  const by = !why.n ? 'no `recloud in-why` line' : save ? 'loaded by save' : `loaded by other (why=${why.why})`;
  return { name: 'trip lot in before the travel save', status: ok && save ? 'pass' : 'fail', why: `${ok && !save ? 'hollow repro: ' : ''}${by}; ${c.why}` };
}
export function fixSet(shipped: boolean): readonly Fix[] { return shipped ? ROUTE_FIXES : SAVE_FIXES; }

// Why a save fix is not in this game, from ts3native.log (rewritten per game start) and ts3fixes.applied. `broken` = it
// was meant to install and did not (SKIP/FAIL line, cachedreflection probe not ok, fastreftable missing): fix-on cases
// still fail on it. Everything else (ini Enabled=0 = the release default for footprint/compress/flush, Apex stand-down,
// [SaveFlush] without [SaveWrite], cachedreflection off as shipped or its methods compiled before ts3fixes patched them)
// is dropped from the fix-on cases with a skip line.
const NOT_LOADED: Record<'footprint' | 'compress' | 'flush', RegExp> = {
  footprint: /^(?:footprint index disabled|compat: stood down for Apex \w+: \[FootprintIndex\]|(?:SKIP|FAIL) footprint index)[^\r\n]*/m,
  compress: /^(?:save compress off|compat: stood down for Apex \w+: \[SaveCompress\]|(?:SKIP|FAIL) save compress)[^\r\n]*/m,
  flush: /^(?:save flush off|(?:SKIP|FAIL) save flush)[^\r\n]*/m,
};
export function notLoadedWhy(nativeLog: string, applied: string[]): { why: Partial<Record<Fix, string>>; broken: Fix[] } {
  const why: Partial<Record<Fix, string>> = {}, broken: Fix[] = [];
  for (const [f, re] of Object.entries(NOT_LOADED) as [Fix, RegExp][]) {
    const line = nativeLog.match(re)?.[0];
    why[f] = line ?? 'no start line in ts3native.log';
    if (!line || (/^(SKIP|FAIL) /.test(line) && !/needs the \[SaveWrite\]/.test(line))) broken.push(f);
  }
  if (applied.some(s => /^CachedReflection probe /.test(s) && !/: ok$/.test(s))) broken.push('cachedreflection');
  return { why, broken };
}

// world names as travel_state reports them (GameUtils.GetCurrentWorld); case and punctuation never decide a trip
function sameWorld(a: unknown, b: unknown): boolean {
  const norm = (x: unknown) => String(x ?? '').replace(/[^A-Za-z0-9]/g, '').toLowerCase();
  return norm(a) !== '' && norm(a) === norm(b);
}

// No-progress rule for a trip (Rodney 2026-10-16): world loaded, in_travel, no save running, and still in the start world
// or in another world with no active household. Lasting over STALL_S = the switch hangs (2026-10-16 University: arrived,
// no household for 20 min; future: in_travel, never left Bridgeport). Also world loaded, no switch running and no active
// household in any world (2026-10-18 University: the trip home removed the student, nothing switched for 8 min).
// '' = progress or a load in between.
export const STALL_S = 90;
export function tripStall(s: { loaded: boolean; inTravel: boolean; saving: boolean; world: unknown; household: unknown }, from: string): string {
  if (!s.loaded || s.saving) return '';
  if (!s.inTravel) return s.household ? '' : `in ${s.world}, no world switch running and no active household`;
  if (sameWorld(s.world, from)) return `in_travel but still in ${from}`;
  return s.household ? '' : `in_travel in ${s.world} with no active household`;
}
// Second no-progress rule: the trip status line (travel_state + queue, see statusLine) unchanged for STALE_S while the
// world is loaded. Feed it a line every ~10 s; '' resets (loading screen, travel save, University arrival grace).
export const STALE_S = 120;
export function staleClock(limitS = STALE_S) {
  let line = '', since = 0;
  return (l: string, now: number): string => {
    if (!l || l !== line) { line = l; since = now; return ''; }
    return now - since > limitS * 1000 ? `no progress: trip status unchanged for ${Math.round((now - since) / 1000)} s: ${l}` : '';
  };
}

// '' = the lot is out and stays out; else why not
export async function lotBack(ag: (c: string, a?: any) => Promise<any>, hex: string): Promise<string> {
  const F = 'Ts3Fixes.Fixes.';
  const r = await ag('reflect_call', { path: `${F}RcIsOut`, args: [BigInt(hex).toString()] });
  if (String(r?.result).toLowerCase() !== 'true') return `paged in again (RcIsOut ${r?.result ?? r?.error})`;
  const s = String((await ag('reflect_call', { path: `${F}CloudedBornCheck`, args: [`recloud-instate:${hex}`] }))?.result);
  if (pageInPending(s)) return `page-in waiting: ${s}`;
  // RcIsOut reads true for a loaded lot whose check still waits (it has a record): only clouded=1 says it is out
  return /(^| )clouded=1( |$)/.test(s) ? '' : `loaded, check waiting: ${s}`;
}
// the hard check right before a save: a lot that came back is HOLLOW, never PASS
export async function assertOut(ag: (c: string, a?: any) => Promise<any>, lots: string[], save: string): Promise<void> {
  for (const hex of lots) {
    const why = await lotBack(ag, hex);
    if (why) throw new Error(`hollow repro: save ${save}: lot ${hex} not out: ${why}`);
  }
}

// re-clouds the lots that are back (or have a page-in waiting). The clock runs only for those: with all out the save stays in
// the paused state of the one before it
export async function recloudBack(ag: (c: string, a?: any) => Promise<any>, lots: string[], cloud: (hex: string) => Promise<void>,
  wait: (ms: number) => Promise<unknown>): Promise<void> {
  const back: string[] = [];
  for (const hex of lots) if (await lotBack(ag, hex)) back.push(hex);
  if (!back.length) return;
  const speed = (await ag('time')).result?.speed;
  await ag('set_speed', { speed: 'normal' });
  for (const hex of back) {
    for (let i = 0; i < 60 && /^page-in waiting/.test(await lotBack(ag, hex)); i++) await wait(1000);
    if (await lotBack(ag, hex)) await cloud(hex);
  }
  await ag('set_speed', { speed: ({ Normal: 'normal', Double: 'fast', Triple: 'ultra' } as Record<string, string>)[speed] ?? 'pause' });
}
// a lot the save neither paged in nor wrote from its page (a page-in put off until after the save, docs/405) was not out while it ran:
// the save proves nothing about it
export function assertPagedIn(log: string, lots: string[], save: string): void {
  for (const hex of lots) if (!new RegExp(`recloud save (?:page-in lot=${hex} objects|paged lot=${hex} page)=[1-9]`).test(log))
    throw new Error(`hollow repro: save ${save}: no "recloud save page-in" with objects for lot ${hex}`);
}

type Check = { name: string; status: 'pass' | 'fail' | 'info' | 'skip'; why: string };
export type SaveEv = { result: number; travel: string; totalMs: number; backup: string; deferred: number;
  footprint?: { verify: string; mismatches: number; mode: number; fallbacks: number }; compressMismatches?: number;
  mismatchLines: number; flush?: { calls: number; files: number; fails: number; ms: number } };

// ts3native.log lines of the saves since an offset. footprint and compress lines come during the save, before its
// `save:` line; the flush worker logs after it.
export function parseLog(text: string): SaveEv[] {
  const evs: SaveEv[] = [];
  let fp: SaveEv['footprint'], cm: number | undefined, mm = 0, m: RegExpMatchArray | null;
  for (const line of text.split(/\r?\n/)) {
    if ((m = line.match(/^footprint: .* verify (off|ok|mismatches (\d+)) \(mode (\d+) fallbacks (\d+)/)))
      fp = { verify: m[1].split(' ')[0], mismatches: Number(m[2] ?? 0), mode: Number(m[3]), fallbacks: Number(m[4]) };
    else if (/^save compress MISMATCH/.test(line)) mm++;
    else if ((m = line.match(/^save compress: \d+ records.* mismatches (\d+)/))) cm = Number(m[1]);
    else if ((m = line.match(/^save: result (\d+) travel (\d+\/\d+) total (\d+) ms: .*backup (?:\d+|not measured) \(([^,]+),(?:.*flushes deferred (\d+))?/))) {
      evs.push({ result: Number(m[1]), travel: m[2], totalMs: Number(m[3]), backup: m[4], deferred: Number(m[5] ?? 0), footprint: fp, compressMismatches: cm, mismatchLines: mm });
      fp = undefined; cm = undefined; mm = 0;
    } else if ((m = line.match(/^save flush: (\d+) calls, (\d+) files flushed on the worker, (\d+) fails, (\d+) ms/)) && evs.length)
      evs.at(-1)!.flush = { calls: Number(m[1]), files: Number(m[2]), fails: Number(m[3]), ms: Number(m[4]) };
  }
  return evs;
}

// file -> resource key (type:group:instance, or 'raw' for a non-package file) -> sha1 of the uncompressed bytes
export type Snap = Map<string, Map<string, string>>;
// resource types (or raw:<file>) with any changed, missing or extra resource
export function differingTypes(a: Snap, b: Snap): Map<string, string> {
  const out = new Map<string, string>();
  for (const f of new Set([...a.keys(), ...b.keys()])) {
    const x = a.get(f) ?? new Map(), y = b.get(f) ?? new Map();
    for (const k of new Set([...x.keys(), ...y.keys()])) {
      const t = k === 'raw' ? `raw:${f}` : k.split(':')[0];
      const why = !x.has(k) ? 'only in B' : !y.has(k) ? 'only in A' : x.get(k) !== y.get(k) ? 'changed' : '';
      if (why) out.set(t, `${out.has(t) ? out.get(t)! + ', ' : ''}${f.slice(-24)} ${k} ${why}`.slice(0, 300));
    }
  }
  return out;
}
export function judgeDiff(diff: Map<string, string>, unstable: Set<string>) {
  const bad = [...diff.keys()].filter(t => !unstable.has(t)), ignored = [...diff.keys()].filter(t => unstable.has(t));
  return { ok: bad.length === 0, bad: bad.map(t => `${t} (${diff.get(t)})`), ignored };
}
// per-fix with a closing off save E (v0.3.3 gate 2026-12-03: an EA image 00b2d882 first written ~2.5 min into live mode sat
// in every later save, all-off ones too, and failed per-fix): a type counts only if B differs from both off saves A and E
export function judgeBracket(a: Snap, e: Snap, b: Snap, unstable: Set<string>) {
  const ja = judgeDiff(differingTypes(a, b), unstable), late = new Set(differingTypes(e, b).keys());
  const bad = ja.bad.filter(x => late.has(x.split(' ')[0])), drift = ja.bad.filter(x => !late.has(x.split(' ')[0])).map(x => x.split(' ')[0]);
  return { ok: bad.length === 0, bad, ignored: ja.ignored, drift };
}
// identical and per-fix bracket with a closing off save, so a paused world that moves on its own passes: name the types that
// differ between consecutive off saves ('' = none), so such a change stays visible (route-savefix3 SV 2026-12-23)
export function movedWhileOff(off: [string, Snap][], unstable: Set<string>): string {
  return off.slice(1).flatMap(([name, s], i) => {
    const types = [...differingTypes(off[i][1], s).keys()].filter(t => !unstable.has(t));
    return types.length ? [`${types.sort().join(', ')} between ${off[i][0].match(/off-\d+$/)?.[0] ?? off[i][0]} and ${name.match(/off-\d+$/)?.[0] ?? name}`] : [];
  }).join('; ');
}
// [SaveWrite] Enabled=0 (apex-ab-saveprep, docs/148 §10) logs no `save:` line: a save is done when its folder exists and the
// game says no save in progress (exists = folder changed since the save call), after it was seen saving or after one idle guard period (a save shorter than one poll)
export function savedWithoutLine(exists: boolean, inProgress: unknown, seenBusy: boolean, idle: number): boolean {
  return exists && inProgress === false && (seenBusy || idle >= 1);
}
export function assertSafeName(n: string) {
  if (/^baseline-/i.test(n)) throw new Error(`refusing to write save ${n}: Baseline-* saves are read-only`);
  if (!n.startsWith('Matrix-')) throw new Error(`refusing to write save ${n}: matrix saves start with Matrix-`);
}

// ScriptError_*.xml -> signature: the error text before the assembly list, numbers/addresses masked (ids differ per load)
export function errSig(xml: string): string {
  const body = (xml.match(/<Content>([\s\S]*?)(?:Loaded Assemblies:|<\/Content>)/)?.[1] ?? xml).replace(/0x[0-9a-f]+/gi, '#').replace(/\d+/g, '#');
  return body.split(/\r?\n/).map(l => l.trim()).filter(Boolean).slice(0, 8).join(' | ');
}
// reload verdict: an error that also appears after loading the OFF save is the game's, not ours (2026-10-14 ReadBook)
// known: ids of known EA errors (known-script-errors.json) found on this side; their files are left out of sigs
export type ReloadSide = { save: string; households: string[]; files: string[]; sigs: string[]; known?: string[]; expected?: string[] };
// what a load changed against the households at its own save (the game runs between the two saves with --recloud-first)
const without = (a: string[], b: string[]) => { const c = [...b]; return a.filter(x => { const i = c.indexOf(x); if (i < 0) return true; c.splice(i, 1); return false; }); };
const hhDelta = (s: ReloadSide) => s.expected ? [...without(s.expected, s.households).map(h => `-${h}`), ...without(s.households, s.expected).map(h => `+${h}`)] : s.households;
// NRaas ErrorTrap also writes its cleanup report ("-- Correction Logs --": out-of-world or destroyed objects it fixed) as a
// ScriptError file. What it lists changes from load to load, so one side having it is no new error (2026-11-04 #208 matrix:
// a CarHatchback out of world after the ON load, compaction not run)
// The same report can open with "-- Dereferencing --" (what still holds a destroyed object): also a cleanup report, but only
// without stack frames (2026-11-06 ip-wf-matrix: a Paparazzi SocialJigOnePerson report on the ON load only, EA chance).
const CORRECTION_LOG = /--\s*(?:Correction Logs|Dereferencing)\s*--/;
export const isCorrectionReport = (x: string): boolean => CORRECTION_LOG.test(x) && !/^\s*#\d+:\s*0x[0-9a-f]+/im.test(x);
export function reloadErrors(xmls: string[]): { sigs: string[]; known: string[] } {
  const sigs: string[] = [], known: string[] = [];
  for (const x of xmls) { const k = isCorrectionReport(x) ? { id: 'nraas-errortrap-correction-log' } : matchKnown(x); if (k) known.push(k.id); else sigs.push(errSig(x)); }
  return { sigs, known };
}
// ErrorTrap writes a report some ms to seconds after the row it belongs to (2026-11-06 ip-wf-matrix: the OFF report landed 250 ms after
// the listing): poll the list until two polls in a row agree (at least minMs, at most maxMs), then use the last list
export async function settledList(list: () => string[], sleepFn: (ms: number) => Promise<void> = ms => new Promise(r => setTimeout(r, ms)), stepMs = 1000, minMs = 3000, maxMs = 10000): Promise<string[]> {
  let prev = list(), waited = 0, same = 0;
  while (waited < maxMs) {
    await sleepFn(stepMs); waited += stepMs;
    const cur = list();
    same = cur.join('|') === prev.join('|') ? same + 1 : 0;
    prev = cur;
    if (waited >= minMs && same >= 2) break;
  }
  return prev;
}
const countIds = (ids: string[]) => [...new Set(ids)].map(id => `${id} x${ids.filter(x => x === id).length}`).join(', ');
// a pending case (its loads still to run) with a failed check is a FAIL row: the later load must not hide it (false PASS 2026-12-30).
// "reload: PENDING" stays, queue.ts starts the loads on it; the FAIL lines are what reloadFinal keeps.
export function rowOf(id: string, pending: boolean | undefined, failed: string[]) {
  // mutant: ["a pending row with a failed check is only pending","pending && !failed.length","pending"]
  return { id, pass: !failed.length && !pending, pending: !!(pending && !failed.length), failed };
}
export function caseLines(id: string, pending: boolean | undefined, failed: string[]): string[] {
  if (!pending) return [`${id}: ${caseLabel(!failed.length, failed)}${failed.length ? '\n    ' + failed.join('\n    ') : ''}`];
  // mutant: ["a pending case prints no FAIL line","...failed.map(","...[].map("]
  return [`reload: PENDING (reload commands above${id === 'reload' ? '' : `; case ${id}`})`, ...failed.map(f => `FAIL: ${id}: ${f}`)];
}
export function compareReload(on: ReloadSide, off: ReloadSide): Check[] {
  const offSigs = new Set(off.sigs), fresh = [...new Set(on.sigs.filter(x => !offSigs.has(x)))];
  const dOn = hhDelta(on), dOff = hhDelta(off), same = JSON.stringify(dOn) === JSON.stringify(dOff);
  return [
    { name: 'ON and OFF households', status: same ? 'pass' : 'fail', why: same ? `ON ${on.households.length}, OFF ${off.households.length} households, same load changes` : `ON only ${without(dOn, dOff).join(', ') || '-'}; OFF only ${without(dOff, dOn).join(', ') || '-'}` },
    { name: 'ScriptError files per save', status: 'info', why: `ON ${on.files.length}, OFF ${off.files.length}` },
    ...(on.known?.length || off.known?.length ? [{ name: 'known EA errors', status: 'info' as const, why: `known EA error ${countIds([...(on.known ?? []), ...(off.known ?? [])])} (ignored): ON ${on.known?.length ?? 0}, OFF ${off.known?.length ?? 0}` }] : []),
    { name: 'new errors with fixes on', status: fresh.length ? 'fail' : 'pass', why: fresh.length ? `${fresh.length} not seen with OFF: ${fresh.map(x => x.slice(0, 150)).join('; ')}` : `0 (ON ${new Set(on.sigs).size} distinct, all also with OFF)` },
  ];
}

// reload census (v0.3.6 rc4 matrix): what the world held before the save against what it holds after the load.
// Lots and objects are the ids on the lot the save was made on; objects that come and go (cars, food, carried items) are left out.
// Resets (Sims that start over, ObjectStackLoadFailed) are a known limit: counted, never a FAIL; an unarmed counter is a FAIL (a false 0).
// mutant: ["lost lot not judged","lost.length ? 'fail' : 'pass', why: lost.length ? `${lost.length} lot","false ? 'fail' : 'pass', why: lost.length ? `${lost.length} lot"]
// mutant: ["unarmed reset count accepted","if (!c?.resets_armed)","if (false)"]
// agentArm sim_gone_load keeps delegates of the agent on the household Sims until 60 s after the load, and a save writes
// them with the Sims: a save inside that window and one after it differ in the script state with no fix involved
export const simWatchOver = (r: any): boolean => !!r && (!r.sim_gone_load_armed || r.sim_gone_load_done === true);
export type Census = { lots: string[]; objects: string[]; simsHh: string[]; simsOther: string[] };
export const MOVING_OBJECT = /Sim$|Vehicle|Car|Food|Meal|Plate|Dish|Snack|Drink|Cup|Mug|Bottle|Book|Newspaper|Letter|Bill|Trash|Garbage|Fish|Bug|Insect|Gem|Metal|Fruit|Vegetable|Seed|Pet|Cat|Dog|Horse|Baby|Toddler|Fetus|Coin|Flower|Bouquet|Cake|Pizza|Serving/i;
// lot compare only: fixed furniture that MOVING_OBJECT catches by name (Book, Trash, and "geM" as in LoungeModern or FridgeModern as Gem)
const FIXED_FURNITURE = /^(Bookshelf|Trashcan|Dishwasher|FoodProcessor|PetBowl|Carpet|FishTank)|geM[a-z]/;
export const movingType = (t: string): boolean => MOVING_OBJECT.test(t) && !FIXED_FURNITURE.test(t);
export const stableObjects = (rows: { id: string; type: string }[]): string[] => rows.filter(r => !MOVING_OBJECT.test(r.type)).map(r => String(r.id)).sort();
export function censusChecks(before: Census, after: Census, c: { resets_armed?: boolean; reset_household?: number; reset_other?: number } | null | undefined): Check[] {
  const miss = (a: string[], b: string[]) => a.filter(x => !b.includes(x)), out: Check[] = [];
  if (!c?.resets_armed) out.push({ name: 'Sims reset at load', status: 'fail', why: 'save_census gave no armed counter (agentArm sim_gone_load missing or no answer): a 0 would be false' });
  else out.push({ name: 'Sims reset at load', status: 'info', why: `household ${c.reset_household ?? 0}, others ${c.reset_other ?? 0} (known limit, not a FAIL)` });
  const hh = miss(before.simsHh, after.simsHh), oth = miss(before.simsOther, after.simsOther);
  out.push({ name: 'lost household Sims', status: hh.length ? 'fail' : 'pass', why: hh.length ? `gone after load: ${hh.join(', ')}` : `${before.simsHh.length} household Sims all present` });
  out.push({ name: 'lost other Sims', status: 'info', why: `${oth.length} of ${before.simsOther.length} not in the world after load (NPCs come and go)${oth.length ? ': ' + oth.slice(0, 8).join(', ') : ''}` });
  const lost = miss(before.lots, after.lots);
  out.push({ name: 'lost lots', status: lost.length ? 'fail' : 'pass', why: lost.length ? `${lost.length} lot ids gone: ${lost.slice(0, 8).join(', ')}` : `${before.lots.length} lots all present` });
  const objs = miss(before.objects, after.objects);
  out.push({ name: 'missing objects', status: objs.length ? 'fail' : 'pass', why: objs.length ? `${objs.length} of ${before.objects.length} stable objects gone: ${objs.slice(0, 8).join(', ')}` : `${before.objects.length} stable objects all present` });
  return out;
}
// the clouded lot, object by object (the lot census above reads the selected Sim's lot). before: taken with the lot in, before it
// was put out; after: right after loading the ON save. Same tolerance as above: MOVING_OBJECT types may go, come or double (a new
// id of any other class is a FAIL, EA-spawned ones too). Ids as list_objects gives them: InWorld objects only, no inventories.
export type LotObj = { id: string; type: string };
export const lotRecloudOut = (log: string, lot: string): boolean =>
  [...log.matchAll(new RegExp(`recloud (out|in) lot=${lot} `, 'g'))].at(-1)?.[1] === 'out';
// a save load can born-defer the compared lot again ([Clouded] SaveLoad=1): list_objects then gives 0 with nothing lost.
// undefined = the lot is in; else why it is not. Same as in the trip lane, but a lot that is already in keeps the game paused.
export async function lotIn(io: Pick<FreeIO, 'ag' | 'sleep' | 'now' | 'out'>, lot: string, maxS = 120): Promise<string | undefined> {
  const call = async (op: string): Promise<string> => String((await io.ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [`${op}:${lot}`] }))?.result);
  const end = io.now() + maxS * 1000;
  // mutant: ["a half loaded lot is compared","/ clouded=0 .* loading=0 check=none /.test(s)","/ clouded=0 /.test(s)"]
  const whole = (s: string) => / clouded=0 .* loading=0 check=none /.test(s);
  let state = await call('recloud-instate'), asked = '';
  io.out(`lot state before compare: ${state}`);
  if (whole(state)) return undefined;
  await io.ag('set_speed', { speed: 'normal' }); // the page-in needs the clock
  // mutant: ["a clouded lot is compared","!whole(state) && io.now() < end","false"]
  while (!whole(state) && io.now() < end) {
    if (/ clouded=1 /.test(state)) asked = await call('recloud-in'); // asked again each round: a one-shot ask can be refused
    await io.sleep(5000); // selftest-pure-ok: injected clock, the self-check passes a fake one
    state = await call('recloud-instate');
  }
  await io.ag('set_speed', { speed: 'pause' });
  io.out(`lot state after recloud-in: ${state}`);
  return whole(state) ? undefined : `lot ${lot} did not come in (${maxS} s): ${state}${asked ? `; ${asked}` : ''}`;
}
// the lot brought in and listed, or why that says nothing about lost objects. log: this load's. spawns: the caller compares spawned
// objects by id or count; a born mark at load clears those by design (via=born), so nothing can be said about them.
export async function lotRows(io: Pick<FreeIO, 'ag' | 'sleep' | 'now' | 'out' | 'log'>, lot: string, spawns: boolean): Promise<{ rows?: LotObj[]; hollow?: string }> {
  const notIn = await lotIn(io, lot);
  if (notIn) return { hollow: `hollow repro: not compared: ${notIn}` };
  // mutant: ["a born clear reads as a loss","spawns && gone.sum > 0","false"]
  const gone = clearedOn(io.log(), lot);
  if (spawns && gone.sum > 0) return { hollow: `hollow repro: not compared: since the load the spawn gate cleared ${gone.sum} spawned objects on lot ${lot} (via=${gone.via.join(',')})` };
  const r = (await io.ag('list_objects', { lot: String(BigInt(lot)), limit: 100000, include_sims: false }))?.result;
  if (!Array.isArray(r)) return { hollow: `hollow repro: not compared: list_objects gave no list for lot ${lot}` };
  return { rows: r.map((o: any) => ({ id: String(o.id), type: String(o.type) })) };
}
export const lotHex = (id: string): string => '0x' + BigInt(id).toString(16).toUpperCase().padStart(16, '0');
// the ON reload load must itself hold lots (its own ts3native.log): a job-wide logRequire would pass on another load's line
export function heldAtLoad(log: string): Check {
  const m = /cloudedsaveload: hold lots ([1-9]\d*) objects/.exec(log);
  return { name: 'lots held at load', status: m ? 'pass' : 'fail', why: m ? `${m[1]} lots held at this load` : 'hollow repro: this load held no lot (no "cloudedsaveload: hold lots N")' };
}
// The held save (--save-held): lots held at this load are saved while still held. As shipped the save pages them in first.
const PAGED_AT_SAVE = /clouded: born pagein-native lot=(0x[0-9A-F]{16}) rc=(-?\d+)/g;
export const deferredIn = (status: string): number | undefined => { const m = / deferred (\d+) holds /.exec(status); return m ? +m[1] : undefined; };
export function heldSaveChecks(held: Check, before: number | undefined, save: { ok: boolean; error?: string } | undefined, after: number | undefined, log: string): { ids: string[]; checks: Check[] } {
  const hollow = (why: string) => ({ ids: [], checks: [held, { name: 'page-in at save', status: 'fail' as const, why: `hollow repro: ${why}` }] });
  if (held.status !== 'pass') return { ids: [], checks: [held] };
  if (!before) return hollow(`no lot held when the save started (deferred ${before ?? 'not read'})`);
  if (!save) return hollow('no save ran');
  const hits = [...log.matchAll(PAGED_AT_SAVE)], last = new Map(hits.map(m => [m[1], m[2]])), ids = [...last.keys()];
  // a lot's last try decides; rc=-21 is in too (CloudedIdentityCore.LotIn), heldCompare judges its objects
  const bad = [...last].filter(([, rc]) => rc !== '0' && rc !== '-21').map(([id, rc]) => `${id} rc=${rc}`);
  const why = !save.ok ? `save refused or incomplete${save.error ? `: ${save.error}` : ''}`
    : bad.length ? `page-in failed: ${bad.join(', ')}`
    : after !== 0 ? `${after ?? 'unknown'} lots still deferred after the save` : '';
  if (why) return { ids, checks: [held, { name: 'page-in at save', status: 'fail', why }] };
  if (!ids.length) return hollow(`${before} lots held, but the save logged no page-in`);
  if (ids.length < before) return hollow(`${before} lots held at the start, but the save logged a page-in for only ${ids.length}`);
  return { ids, checks: [held, { name: 'page-in at save', status: 'pass', why: `page-in at save: ${before} lots held at the start, paged in ${ids.join(', ')}` }] };
}
// the objects of every lot the held save paged in, by id, on a load of that save
export function heldCompare(ids: string[], before: Record<string, LotObj[]>, after: Record<string, { rows?: LotObj[]; hollow?: string }>, ...logs: string[]): Check[] {
  if (!ids.length) return [{ name: 'held lots compared', status: 'fail', why: 'hollow repro: no held lot to compare' }];
  return ids.flatMap(id => {
    const a = after[id], c: Check = a?.hollow || !a ? { name: 'clouded lot objects', status: 'fail', why: a?.hollow ?? 'lot not read' } : lotObjectCheck(id, before[id], a.rows, false, clearedIn(logs, id));
    return [{ ...c, name: `held lot ${id} objects` }, ...knownDiffRow(id, c)];
  });
}
// --double-save: save_result "second" proves the queueing (ts3agent reads the game's own line), then both `save:` lines count
export function secondSaveCheck(state: string, results: number[]): Check {
  const name = 'second save queued';
  if (state.startsWith('error')) return { name, status: 'fail', why: `second save ${state}` };
  if (state !== 'queued') return { name, status: 'fail', why: `hollow repro: the second save was not queued behind the first (${state})` };
  const ok = results.length >= 2 && results[0] === 0 && results[1] === 0;
  return { name, status: ok ? 'pass' : 'fail', why: `queued; save results ${results.join(', ') || 'none'}` };
}
// spawn gate clears (CloudedSpawnGateCore.ClearedLine): the objects our own mod destroys at page-in
const CLEARED = /spawngate cleared \d+ oneshot \d+ native-drop=\d+ lot=(0x[0-9A-F]{16}) via=(\S+) kept=\d+ hh=\d+ sum=(\d+)/;
// the ids of one clear (CloudedSpawnGateCore.IdLines); round = the product's clear number
const CLEARED_IDS = /spawngate ids lot=(0x[0-9A-F]{16}) round=(\d+) total=(\d+) ids=([0-9,]*)/g;
export type Cleared = { sum: number; via: string[]; ids: string[]; cut: string };
export const NOTHING_CLEARED: Cleared = { sum: 0, via: [], ids: [], cut: '' };
export function clearedOn(log: string, lot: string): Cleared {
  const hits = [...log.matchAll(new RegExp(CLEARED, 'g'))].filter(m => m[1] === lot && +m[3] > 0);
  const rounds = new Map<string, { total: number; ids: Set<string> }>();
  for (const m of log.matchAll(CLEARED_IDS)) {
    if (m[1] !== lot) continue;
    const r = rounds.get(m[2]) ?? { total: +m[3], ids: new Set<string>() };
    for (const id of m[4].split(',')) if (id) r.ids.add(id);
    rounds.set(m[2], r);
  }
  const short = [...rounds].filter(([, r]) => r.ids.size < r.total).map(([n, r]) => `round ${n} has ${r.ids.size} of ${r.total} ids`);
  if (rounds.size < hits.length) short.push(`${hits.length} clears, ${rounds.size} id lists`);
  // total= counts only ids seen destroyed, so the lists are also held against cleared + oneshot
  const sum = hits.reduce((n, m) => n + +m[3], 0), got = [...rounds.values()].reduce((n, r) => n + r.ids.size, 0);
  if (got < sum) short.push(`${got} ids for ${sum} cleared`);
  if (/ts3fixes: cloudedborn lines capped at \d+/.test(log)) short.push('cloudedborn lines capped');
  return { sum, via: [...new Set(hits.map(m => m[2]))], ids: [...rounds.values()].flatMap(r => [...r.ids]), cut: short.join(', ') };
}
// one log per game: round= restarts in each, so joined logs would merge two clears
export function clearedIn(logs: string[], lot: string): Cleared {
  const c = logs.map(l => clearedOn(l, lot));
  return { sum: c.reduce((n, x) => n + x.sum, 0), via: [...new Set(c.flatMap(x => x.via))], ids: c.flatMap(x => x.ids), cut: c.map(x => x.cut).filter(Boolean).join(', ') };
}
// space rocks stay on the lot. Asked before the MOVING_OBJECT filter: a rock class can carry Gem or Metal in its name
const ROCK = /(^|[.+])\w*Rock$/;
// A clear of a lot that had a re-cloud attempt must follow that round's `recloud in ... census=equal`; none between
// `recloud begun` and that lot's commit or refusal. shortcut: an attempt's lot is read from its op, pick or end line; an attempt
// that logs none of them is not seen.
export function clearOrderCheck(log: string): Check {
  const name = 'spawngate clear order', state = new Map<string, string>(), bad: string[] = [];
  let open: { lot: string; line: string }[] | null = null;
  const attempted = (lot: string, how: string) => {
    state.set(lot, how);
    // mutant: ["a clear inside an attempt passes","c.lot === lot","false"]
    for (const c of open ?? []) if (c.lot === lot) bad.push(`inside an attempt: ${c.line}`);
  };
  for (const line of log.split(/\r?\n/)) {
    let m: RegExpExecArray | null;
    if (line.includes('recloud: world quit with ')) { state.clear(); open = null; }
    else if ((m = /recloud begun (?:recloud:(0x[0-9A-F]{16}))?/.exec(line))) { open = []; if (m[1]) state.set(m[1], 'attempt'); }
    else if ((m = /recloud pick lot=(0x[0-9A-F]{16})/.exec(line))) state.set(m[1], 'attempt');
    else if ((m = /recloud-commit: lot=(0x[0-9A-F]{16})|recloud refused lot=(0x[0-9A-F]{16})|recloud: out lot=(0x[0-9A-F]{16}) (?:FAIL|fail|refused)/.exec(line))) { attempted(m[1] ?? m[2] ?? m[3], m[1] ? 'out' : 'refused'); open = null; }
    else if ((m = /recloud in lot=(0x[0-9A-F]{16}) .*?census=(\w+)/.exec(line))) state.set(m[1], m[2] === 'equal' ? 'in' : 'in census differs');
    else if ((m = CLEARED.exec(line)) && +m[3] > 0) {
      const was = state.get(m[1]);
      open?.push({ lot: m[1], line }); // judged at this attempt's end, when its lot is known
      // mutant: ["a clear before the page-in passes","was && was !== 'in'","false"]
      if (was && was !== 'in') bad.push(`before census=equal (${was}): ${line}`);
    }
  }
  return { name, status: bad.length ? 'fail' : 'pass', why: bad.length ? bad.slice(0, 5).join(' | ') : 'no clear before the page-in of its round' };
}
// A failed lot compare of the fix-ON load is kept in the pending file, so the OFF load that runs next cannot hide it.
export function carryLotFail(p: { lotFail?: string }, off: boolean, c?: Check): Check[] {
  if (!off) p.lotFail = c?.status === 'fail' ? c.why : undefined;
  // mutant: ["the OFF load hides an ON fail","off && p.lotFail","false"]
  return off && p.lotFail ? [{ name: 'clouded lot objects (ON load)', status: 'fail', why: p.lotFail }] : c ? [c] : [];
}
export function lotObjectCheck(lot: string, before: LotObj[] | undefined, after: LotObj[] | undefined, out = false, cleared: Cleared = NOTHING_CLEARED, max = 10, moves: string[] = []): Check {
  const name = 'clouded lot objects', kept = (rows: LotObj[] = []) => rows.filter(r => !movingType(r.type));
  const b = kept(before), a = kept(after);
  // mutant: ["an empty census passes","!b.length || !a.length || out","false"]
  if (!b.length || !a.length || out) return { name, status: 'fail', why: `not compared: lot ${lot || '-'} ${out ? 'is still out at the second census' : `has ${b.length} objects before, ${a.length} after`}` };
  const count = (rows: LotObj[]) => rows.reduce((m, r) => m.set(r.id, (m.get(r.id) ?? 0) + 1), new Map<string, number>());
  const bn = count(b), an = count(a), type = new Map([...b, ...a].map(r => [r.id, r.type]));
  // mutant: ["a doubled object passes","n > was","false"]
  const diffs = [...new Set([...bn.keys(), ...an.keys()])].flatMap(id => {
    const was = bn.get(id) ?? 0, n = an.get(id) ?? 0;
    const what = !n ? 'missing' : !was ? 'extra' : n > was ? 'doubled' : '';
    return what ? [`${what} ${type.get(id)} ${id}`] : [];
  });
  const here = new Set((after ?? []).map(r => r.id)), rocks = (before ?? []).filter(r => ROCK.test(r.type) && !here.has(r.id));
  // only an id the product logged as destroyed on this lot may be missing
  const listed = new Set(cleared.ids), logged = (d: string) => listed.has(d.slice(d.lastIndexOf(' ') + 1));
  // mutant: ["an unlisted missing object passes","&& logged(d)",""]
  const excused = (d: string) => d.startsWith('missing ') && logged(d);
  const ok = diffs.filter(excused).length, left = diffs.filter(d => !excused(d));
  // mutant: ["a missing Rock passes","...rocks.map","...[].map"]
  const all = [...new Set([...left, ...rocks.map(r => `missing ${r.type} ${r.id}`), ...moves])];
  // moving types are not judged here (they come and go in play), but a loss is never silent
  const moved = (before ?? []).filter(r => movingType(r.type) && !ROCK.test(r.type) && !here.has(r.id) && !listed.has(r.id));
  const note = (ok ? `; ${ok} missing accepted: ids logged by spawngate via=${cleared.via.join(',')}` : cleared.sum ? `; spawngate cleared sum=${cleared.sum}, no missing stable id listed` : '')
    + (moved.length ? `; ${moved.length} moving-type objects gone, not judged: ${moved.slice(0, 5).map(r => `${r.type} ${r.id}`).join(', ')}` : '');
  // mutant: ["a cut id list passes","|| cleared.cut","|| ''"]
  const bad = all.length || cleared.cut;
  return { name, status: bad ? 'fail' : 'pass', why: (all.length ? `lot ${lot}: ${all.length} differences: ${all.slice(0, max).join(', ')}` : `lot ${lot}: ${b.length - ok} stable objects equal`) + (cleared.cut ? `; cleared list cut: ${cleared.cut}` : '') + note };
}
// the trip lot: every difference with its position; a moved fixed object fails, moved or new loose ones are listed. The second row
// fails a gone moving-type object unless goneKind or the spawn gate's cleared ids explain it; an object still there without a
// position on both sides makes it a hollow repro when nothing else failed
export type PosMap = Map<string, { x: number; y: number; z: number }>;
export async function readPos(ag: FreeIO['ag'], rows: LotObj[], budgetMs = 25_000, now = Date.now): Promise<PosMap> {
  const at: PosMap = new Map(), end = now() + budgetMs;
  for (const r of rows) {
    if (now() > end) break; // shortcut: ids past the budget print "@?" and make the run hollow; add a bulk position command then
    try { const p = (await ag('reflect_get', { path: `@obj:${r.id}.Position` }))?.result; if (typeof p?.x === 'number') at.set(r.id, p); } catch { /* gone: no position */ }
  }
  return at;
}
// what play can take off a lot while the clock runs. A word must end at the name part (Cupboard and Cart are not Cup and Car)
export const goneKind = (t: string): string | undefined => !movingType(t) || ROCK.test(t) ? undefined
  : /(Food|Meal|Plate|Dish|Snack|Drink|Cup|Mug|Bottle|Newspaper|Fruit|Vegetable|Cake|Pizza|Serving)(?![a-z])/.test(t) ? 'consumable'
  : /(Vehicle|Vehicles|Car)(?![a-z])/.test(t) ? 'vehicle'
  : new RegExp(`(${COLLECTIBLE.source})(?![a-z])`).test(t) ? 'spawned' : undefined;
export function tripLotRows(lot: string, before: LotObj[], after: LotObj[] | undefined, out: boolean, was: PosMap, now: PosMap, cleared: Cleared = NOTHING_CLEARED): Check[] {
  const xyz = (p: PosMap, id: string) => { const v = p.get(id); return v ? `${v.x},${v.y},${v.z}` : '?'; };
  const at = (id: string) => was.has(id) ? xyz(was, id) : xyz(now, id);
  const old = new Set(before.map(r => r.id)), here = new Set((after ?? []).map(r => r.id));
  const both = before.filter(r => here.has(r.id) && was.has(r.id) && now.has(r.id));
  const moved = both.filter(r => { const a = was.get(r.id)!, b = now.get(r.id)!; return Math.hypot(a.x - b.x, a.y - b.y, a.z - b.z) > 0.15; }); // the agent rounds to 0.1
  const move = (r: LotObj) => `moved ${r.type} ${r.id} @${xyz(was, r.id)} to @${xyz(now, r.id)}`;
  const c = lotObjectCheck(lot, before, after, out, cleared, Infinity, moved.filter(r => !movingType(r.type) || ROCK.test(r.type)).map(move));
  const why = c.why.replace(/\b(missing|extra|doubled) (\S+) (\d+)/g, (m, _w, _t, id) => `${m} @${at(id)}`);
  const loose = (rows: LotObj[], what: string) => rows.filter(r => movingType(r.type) && !ROCK.test(r.type)).map(r => `${what} ${r.type} ${r.id} @${at(r.id)}`);
  const vanished = before.filter(r => after && !here.has(r.id)), listed = new Set(cleared.ids);
  // mutant: ["a cleared id fails","listed.has(r.id) ? 'cleared' : ","" ]
  const kind = (r: LotObj) => listed.has(r.id) ? 'cleared' : goneKind(r.type);
  const gone = loose(vanished.filter(r => !kind(r)), 'gone'), unread = before.filter(r => !after || here.has(r.id)).length - both.length;
  const excused = vanished.filter(r => movingType(r.type) && !ROCK.test(r.type) && kind(r));
  const counts = [...excused.reduce((m, r) => m.set(kind(r)!, (m.get(kind(r)!) ?? 0) + 1), new Map<string, number>())].map(([k, n]) => `${k} ${n}`);
  const accepted = excused.length ? `; ${excused.length} gone accepted (${counts.join(', ')}): ${excused.map(r => `${r.type} ${r.id} @${at(r.id)}`).join(', ')}` : '';
  // mutant: ["unread positions read FAIL over hollow","unread && !gone.length && c.status !== 'fail'","false"]
  const hollow = unread && !gone.length && c.status !== 'fail' ? `hollow repro: ${unread} objects without a position on both sides; ` : '';
  const info = [...moved.filter(r => movingType(r.type) && !ROCK.test(r.type)).map(move),
    ...gone, ...loose((after ?? []).filter(r => !old.has(r.id)), 'new')];
  return [{ ...c, name: 'trip lot objects', why }, { name: 'trip lot moving-type objects', status: gone.length || unread ? 'fail' : 'pass', why: `${hollow}positions compared for ${both.length} of ${before.length}; ${info.join(', ') || 'none moved, gone or new'}${accepted}` }];
}
// --setup-repro: '' = done, else the hollow line (repro.ts exits non-zero on a failed step).
export function setupRepro(id: string, run: (file: string, args: string[], o: object) => unknown = execFileSync): string {
  try { run(process.execPath, [join(import.meta.dirname, 'repro.ts'), 'run', id, '--no-load'], { stdio: 'inherit' }); return ''; }
  // mutant: ["a failed setup repro passes","return `FAIL: hollow repro: setup repro","return '' && `"]
  catch (e: any) { return `FAIL: hollow repro: setup repro ${id} failed (exit ${e?.status ?? e?.message})`; }
}
// a seed FAIL "no community lot" remembers no lot and destroys its AshPile (CloudedSpawnGateCheck "seed"), so it is asked again
// later in the game day; a spawner spawn may stay on a rejected lot, a later try reuses it
export const SEED_TRIES = 5, SEED_WAIT_MS = 60_000;
export const SEED_RETRY = /spawngate check seed FAIL no community lot /;

// --refuse-first (docs/370 §106.2): a refused clouding destroys nothing. recloud-askhold holds the job past the point the old code
// cleared the spawns at; a save cancels it there. Verdicts: "refuse-first: PASS", "FAIL: refuse-first:", "FAIL: hollow repro: refuse-first:".
export type SeedObj = LotObj & { pos?: { x: number; y: number; z: number } };
const ASH = /AshPile/, HOLLOW_R = 'FAIL: hollow repro: refuse-first: ', CANDIDATES = 40;
export const REFUSED_SAVE = /^recloud: REFUSED frozen lot cancelled \(save\)$/;
export function refusedUnchanged(a: SeedObj[], b: SeedObj[], seeded: string[]): string {
  // mutant: ["a lot without the AshPile passes","!a.some(r => ASH.test(r.type))","false"]
  if (!a.some(r => ASH.test(r.type))) return `${HOLLOW_R}no AshPile on the lot before the refusal`;
  // mutant: ["a seeded object without a position passes","a.some(r => seeded.includes(r.id) && !r.pos)","false"]
  if (a.some(r => seeded.includes(r.id) && !r.pos)) return `${HOLLOW_R}a seeded object has no position`;
  // mutant: ["a seeded object of a moving type is filtered","seeded.includes(r.id) ||","false ||"]
  // mutant: ["a rock of a moving type is filtered","ROCK.test(r.type) ||","false ||"]
  const kept = (rows: SeedObj[]) => rows.filter(r => seeded.includes(r.id) || ROCK.test(r.type) || !MOVING_OBJECT.test(r.type));
  const bad: string[] = [], rest = [...kept(b)];
  for (const r of kept(a)) {
    const i = rest.findIndex(x => x.id === r.id);
    if (i < 0) { bad.push(`missing ${r.type} ${r.id}`); continue; }
    const [now] = rest.splice(i, 1), p = r.pos, q = now.pos;
    // mutant: ["a moved object passes","> 0.05","> 1e9"]
    if (p && (!q || Math.hypot(p.x - q.x, p.y - q.y, p.z - q.z) > 0.05)) bad.push(`moved ${r.type} ${r.id}`);
  }
  // a refused clouding destroys nothing, so a lost seed or gem counts too; moving types may still come and move
  const there = new Set(b.map(r => r.id));
  // mutant: ["a lost seed passes after a refusal","!there.has(r.id)","false"]
  bad.push(...a.filter(r => !kept([r]).length && !there.has(r.id)).map(r => `missing ${r.type} ${r.id}`));
  // mutant: ["an extra object passes","...rest.map","...[].map"]
  bad.push(...rest.map(r => `extra ${r.type} ${r.id}`));
  return bad.length ? `FAIL: refuse-first: ${bad.length} differences after the refusal: ${bad.slice(0, 10).join(', ')}` : `refuse-first: PASS ${kept(a).length} objects equal, ${seeded.length} seeded at their position`;
}
export async function refuseFirst(io: FreeIO, save: () => Promise<boolean>): Promise<{ lot: string; ash: string[]; v: string }> {
  let lot = '', ash: string[] = [];
  const end = (v: string) => ({ lot, ash, v }), hollow = (why: string) => end(HOLLOW_R + why);
  const call = async (op: string, check = 'CloudedBornCheck', timeoutS?: number) => { const r = await io.ag('reflect_call', { path: `Ts3Fixes.Fixes.${check}`, args: [op] }, timeoutS); return String(r?.result ?? r?.error ?? 'no answer'); };
  let pre: Record<string, LotObj[]>, seed = '', tries = 0;
  // one sim-thread call over every spawner, a house walk (about 0.5 s on Bridgeport) per lot it rejects: past the 8 s default. A call with no reply is never repeated (it could seed twice)
  const SEED_OK = /spawngate check seed ok lot=(0x[0-9A-F]{16}) spawns=[1-9]\d* oneshot=1 /;
  for (;;) {
    pre = await takeLotCensus(io.ag); // the seed picks the lot, so every lot is read first
    // mutant: ["the seed gets the 8 s default","'CloudedSpawnGateCheck', 120)","'CloudedSpawnGateCheck')"]
    seed = await call('seed', 'CloudedSpawnGateCheck', 120);
    // mutant: ["the seed is asked without a bound","++tries >= SEED_TRIES","++tries > SEED_TRIES"]
    if (++tries >= SEED_TRIES || !SEED_RETRY.test(seed)) break;
    io.out(`refuse-first: seed found no usable lot (try ${tries}/${SEED_TRIES}), running ${SEED_WAIT_MS / 1000} s at ultra: ${seed}`);
    await io.ag('set_speed', { speed: 'ultra' });
    await io.sleep(SEED_WAIT_MS); // selftest-pure-ok: injected clock, the self-check passes a fake one
    await io.ag('set_speed', { speed: 'normal' });
  }
  const m = SEED_OK.exec(seed);
  if (!m) return hollow(`seed, ${tries} tries: ${seed}`);
  lot = m[1];
  io.out(`refuse-first: ${seed}`);
  let seeded: string[] | undefined;
  const census = async (): Promise<SeedObj[]> => {
    const rows: SeedObj[] = ((await io.ag('list_objects', { lot: String(BigInt(lot)), limit: 100000, include_sims: false })).result ?? []).map((o: any) => ({ id: String(o.id), type: String(o.type) }));
    const was = new Set((pre[lot] ?? []).map(r => r.id));
    seeded ??= rows.filter(r => !was.has(r.id) || ASH.test(r.type)).map(r => r.id);
    for (const r of rows) if (seeded.includes(r.id)) r.pos = (await io.ag('object_details', { target: r.id })).result?.position;
    return rows;
  };
  // the seed takes the same first spawner lot each call and no lot argument. That lot can be refused at the job start (never at the old
  // clear point) or be the known-difference lot, so the seeded AshPile (class B) and a spawn (class A: it stays in its spawner's set, the
  // clear takes it where it stands) are moved to the next lot with the existing move_object
  const spawned = (r: LotObj) => COLLECTIBLE.test(r.type) && !ROCK.test(r.type);
  const rows = await census();
  const pile = rows.find(r => ASH.test(r.type))?.id;
  if (!pile) return hollow(`no AshPile on the seeded lot ${lot}`);
  // the forced spawn (new on the seed lot), else one already there
  const was = new Set((pre![lot] ?? []).map(r => r.id));
  const spawn = (rows.find(r => spawned(r) && !was.has(r.id)) ?? rows.find(spawned))?.id;
  // another lot than the seeded one proves something only with a spawned object of its own
  // never the lot with known round-trip differences: its compare after a load fails for another reason
  const seedLot = lot, lots = [lot, ...Object.keys(pre!).filter(l => l !== lot).sort((x, y) => pre[y].length - pre[x].length)].filter(l => l !== KNOWN_DIFF_LOT && (l === seedLot || !!spawn || pre![l].some(spawned))).slice(0, CANDIDATES);
  await io.ag('set_speed', { speed: 'normal' });
  const until = io.now() + 900_000;
  const refusals = new Set<string>();
  let a: SeedObj[] = [], held = false;
  for (const next of lots) {
    if (io.now() >= until) break;
    if (next !== seedLot) {
      let there = true;
      for (const id of spawn ? [pile, spawn] : [pile]) {
        const r = await io.ag('move_object', { target: id, near: String(BigInt(next)) });
        // mutant: ["a lot the AshPile did not reach is tried","BigInt(r.result?.lot ?? 0) !== BigInt(next)","false"]
        if (BigInt(r.result?.lot ?? 0) !== BigInt(next)) { io.out(`refuse-first: object ${id} not moved to lot ${next}: ${r.error ?? r.result?.lot}`); there = false; break; }
      }
      if (!there) continue;
    }
    lot = next;
    seeded = undefined;
    a = await census();
    ash = a.filter(r => ASH.test(r.type)).map(r => r.id);
    await io.ag('set_speed', { speed: 'normal' });
    while (!held) {
      // a background re-cloud (the WeatherStone lot's, at world load) runs once the clock does: it would take the hold meant for this lot
      // mutant: ["the hold is asked under another job","while (/^recloud: running /.test(await call('recloud-poll')) &&","while (false &&"]
      while (/^recloud: running /.test(await call('recloud-poll')) && io.now() < until) await io.sleep(1000); // selftest-pure-ok: injected clock, the self-check passes a fake one
      await call('recloud-askhold');
      let last = await call(`recloud:${lot}`);
      if (/recloud: begun /.test(last)) do {
        await io.sleep(1000); // selftest-pure-ok: injected clock, the self-check passes a fake one
        // mutant: ["a refusal before the hold counts","/state=holding$/.test(","/state=/.test("]
        held = /state=holding$/.test(await call('recloud-askstate'));
        if (!held) last = await call('recloud-poll');
      } while (!held && /^recloud: running /.test(last) && io.now() < until);
      if (held) break;
      // shortcut: a tied or routing Sim is waited out, never cancelled; use recloudFree's handling if the live run stays hollow on it
      refusals.add(last);
      // mutant: ["a page-in check in flight is final","|page-in check in flight$/","/"]
      const again = TRANSIENT.test(last) || /\(retry\)$|REFUSED busy |page-in check in flight$/.test(last);
      if (again && io.now() < until) { await io.sleep(3000); continue; } // selftest-pure-ok: injected clock, the self-check passes a fake one
      const task = /\(id (\d+)\) runs a script task/.exec(last);
      if (task) io.out(`refuse-first: task object ${task[1]} on lot ${lot}: ${JSON.stringify((await io.ag('object_details', { target: task[1] })).result).slice(0, 300)}`);
      io.out(`refuse-first: refused before the old clear point, lot ${lot}: ${last}`);
      // an answer that is no refusal (the lot went out unheld, the job never ended) stops the whole step
      // mutant: ["a lot that went out unheld is passed over","!/refused/i.test(last)","false"]
      if (!/refused/i.test(last) || io.now() >= until) return hollow(`refused before the old clear point, lot ${lot}: ${[...refusals].join(' | ')}`);
      break;
    }
    if (held) break;
  }
  // mutant: ["only the last refusal is named","every lot tried: ${[...refusals].join(' | ')}","every lot tried: ${[...refusals].pop()}"]
  if (!held) return hollow(`refused before the old clear point on every lot tried: ${[...refusals].join(' | ')}`);
  if (lot !== seedLot && !a.some(r => spawn ? r.id === spawn : spawned(r))) return hollow(`no spawned object on lot ${lot}, only the moved AshPile`);
  io.out(`refuse-first: lot ${lot} held past the old clear point, ${seeded!.length} seeded objects; saving`);
  if (!await save()) return hollow('the cancelling save failed');
  let last = await call('recloud-poll');
  for (const t = io.now() + 60_000; /^recloud: running /.test(last) && io.now() < t; last = await call('recloud-poll')) await io.sleep(1000); // selftest-pure-ok: injected clock, the self-check passes a fake one
  // mutant: ["no refusal line passes","!REFUSED_SAVE.test(last)","false"]
  if (!REFUSED_SAVE.test(last)) return hollow(`no refusal line: ${last}`);
  // mutant: ["a clear before the refusal passes","clearedOn(io.log(), lot).sum > 0","false"]
  if (clearedOn(io.log(), lot).sum > 0) return end(`FAIL: refuse-first: lot ${lot} had a spawn gate clear without a page-in`);
  return end(refusedUnchanged(a, await census(), seeded!));
}
// Butterfly Esplanade's known round-trip differences (docs/370 §106.2): named on a row of their own; the lot check is not loosened.
export const KNOWN_DIFF_LOT = '0x6C1100342B1C14A0', KNOWN_DIFF = /MinorPetBirdLarge|TreePalmDate|WorldBuilderData/g;
export function knownDiffRow(lot: string, lotCheck: Check): Check[] {
  const hit = lot === KNOWN_DIFF_LOT && lotCheck.status === 'fail' ? [...new Set(lotCheck.why.match(KNOWN_DIFF))] : [];
  return hit.length ? [{ name: 'known BP round-trip difference (docs/370)', status: 'info', why: `${hit.join(', ')} on lot ${lot}; the clouded lot objects row stays FAIL` }] : [];
}
// load_file is the loaded path; save_name can still name the save just written, so it is not read. No load_file: hollow, never the right save.
export function wrongSave(state: any, target: string): string {
  const f = String(state?.load_file ?? '').split(/[\\/]/).pop()!.replace(/\.sims3$/, '');
  // mutant: ["no load_file passes","if (!f) return","if (false) return"]
  if (!f) return `hollow repro: game_state gave no load_file, expected ${target}`;
  return f !== target ? `loaded ${f}, expected ${target}` : '';
}
// A load of a save made with every object on the lot: stable ids equal, the AshPile ids still there, and per class no fewer
// collectibles. Their ids are not trusted across a load; a paused save and load has no play that could take one.
const COLLECTIBLE = /Insect|Bug|Gem|Metal|Fish|Seed/;
export function loadedLotChecks(label: string, lot: string, before: LotObj[] | undefined, after: LotObj[] | undefined, ash: string[]): Check[] {
  const c = lotObjectCheck(lot, before, after), here = new Set((after ?? []).map(r => r.id));
  const count = (rows: LotObj[] = []) => rows.filter(r => COLLECTIBLE.test(r.type) && !ROCK.test(r.type)).reduce((m, r) => m.set(r.type, (m.get(r.type) ?? 0) + 1), new Map<string, number>());
  const now = count(after), was = count(before);
  // mutant: ["a lost collectible passes","(now.get(t) ?? 0) < n","false"]
  const fewer = [...was].filter(([t, n]) => (now.get(t) ?? 0) < n).map(([t, n]) => `${t} ${n} then ${now.get(t) ?? 0}`);
  // mutant: ["a lost AshPile passes","!here.has(id)","false"]
  const gone = ash.filter(id => !here.has(id));
  return [{ ...c, name: `${c.name} (${label})` },
    { name: `seeded AshPile kept (${label})`, status: gone.length || !ash.length ? 'fail' : 'pass', why: gone.length ? `missing ${gone.join(', ')}` : ash.length ? `${ash.length} present` : 'no seeded id recorded' },
    { name: `collectibles per class (${label})`, status: fewer.length ? 'fail' : 'pass', why: fewer.length ? fewer.join(', ') : `no class has fewer; ${[...was.values()].reduce((a, b) => a + b, 0)} counted` }];
}
// The AshPile is one-time: the clear after the page-in takes it, and the reload must not bring it back.
export function ashCheck(ash: string[], after: LotObj[]): Check {
  // mutant: ["a surviving AshPile passes","ash.includes(r.id)","false"]
  const left = after.filter(r => ash.includes(r.id));
  return { name: 'seeded AshPile cleared after page-in', status: left.length || !ash.length ? 'fail' : 'pass', why: left.length ? `still on the lot: ${left.map(r => r.id).join(', ')}` : ash.length ? `${ash.length} gone` : 'no seeded id recorded' };
}
export const comparable = (all: Record<string, LotObj[]>) => (lot: string): number => stableObjects(all[lot] ?? []).length;
// the claim of a reload check: saves that had a lot out, and loads whose lot was compared by id
export const lotsById = (p: { outAt?: string[]; on?: { save?: string; byId?: string }; off?: { save?: string; byId?: string } }): string =>
  `lot out at save: ${p.outAt?.join(', ') || 'none recorded'}; compared by id: ${[p.on, p.off].filter(x => x?.byId).map(x => `${x!.save} ${x!.byId}`).join(', ') || 'none'}`;
// reads the census through the agent: list_lots, list_objects on the lot given (or the selected Sim's), sims_activity
async function takeCensus(agent: (cmd: string, args?: object) => Promise<any>, lot?: string): Promise<Census & { lot: string }> {
  const lots: any[] = (await agent('list_lots')).result ?? [];
  const where = lot ?? ''; // '' = the selected Sim's lot, the same Sim at save and after load
  const objs: any[] = (await agent('list_objects', { ...(where ? { lot: where } : {}), limit: 100000, include_sims: false })).result ?? [];
  const sims: any[] = (await agent('sims_activity')).result ?? [];
  return { lot: where, lots: lots.map(l => String(l.id)).sort(), objects: stableObjects(objs.map(o => ({ id: String(o.id), type: String(o.type) }))),
    simsHh: sims.filter(s => s.active_household).map(s => String(s.name)).sort(), simsOther: sims.filter(s => !s.active_household).map(s => String(s.name)).sort() };
}

// every lot's objects: which lot goes out is known only after the pick
async function takeLotCensus(agent: (cmd: string, args?: object) => Promise<any>): Promise<Record<string, LotObj[]>> {
  const all: Record<string, LotObj[]> = {};
  for (const l of (await agent('list_lots')).result ?? []) all[lotHex(l.id)] = ((await agent('list_objects', { lot: String(l.id), limit: 100000, include_sims: false })).result ?? []).map((o: any) => ({ id: String(o.id), type: String(o.type) }));
  return all;
}

const probeDone = (r: any) => r?.sim_gone_load_done === true;
const CORE_NEEDS = ['Hunger', 'Bladder', 'Energy', 'Social', 'Hygiene', 'Fun'];
if (values['self-check']) {
  const lw = lowNeeds({ Tiara: { Hygiene: 60.4, Hunger: 95, Mood: 10 } });
  if (lw.join() !== 'Tiara Hygiene 60.4') throw new Error(`lowNeeds ${lw}`);
  const assert = (await import('node:assert')).strict;
  assert.equal(probeDone({ sim_gone_load_armed: true, sim_gone_load_done: false }), false, 'probe still running');
  assert.equal(probeDone({ sim_gone_load_done: true }), true);
  { const c = { x: 500, y: 10, z: 1500 };
    assert.ok(farPoses(c).every(p => clearOfLot(c, p.pos, p.target)));
    assert.ok(!clearOfLot(c, { x: 500 + 250 + 64, y: 10, z: 1500 })); // the old keepClear distance
    const src = readFileSync(import.meta.filename, 'utf8');
    assert.match(src, /const on = await ag\('lot_objects', \{ lot: String\(BigInt\(lot\)\), samples: 0 \}\)/, 'the lot centre is read without a camera jump');
    assert.match(src, /await recloudFirst\(io, budgetS, undefined, reread, undefined, lot\)/, 'the second re-cloud reads the lot list again');
    assert.ok(pageInPending('recloud: instate lot=0x1 clouded=1 sliced=1 queued=1 loading=0'));
    assert.ok(!pageInPending('recloud: instate lot=0x1 clouded=1 sliced=1 queued=0 flight=1 loading=0'));
    // a lot that came back before the save: HOLLOW, never PASS
    const L = '0x00000000000000AB', was = `recloud out lot=${L} objects=4 \nrecloud in lot=${L} census=equal \n`;
    const r = lotsInCheck('s', `${was}save: start #1, travel 0\n`, was.length, was.length + 30, L);
    assert.equal(r.status, 'fail'); assert.match(r.why, /^hollow repro: lot .* came back before save #1/); }
  assert.equal(heldAtLoad('ts3fixes: cloudedsaveload: hold lots 3 objects 40\n').status, 'pass');
  assert.match(heldAtLoad('ts3fixes: cloudedsaveload: hold lots 0 objects 0\n').why, /^hollow repro: /);
  { const L = '0x0000000000000001', ok = heldAtLoad('cloudedsaveload: hold lots 1 objects 4'), paged = (rc: number) => `clouded: born pagein-native lot=${L} rc=${rc} objects=4\n`;
    const run = (before: number | undefined, save: { ok: boolean } | undefined, after: number | undefined, log: string, held = ok) => heldSaveChecks(held, before, save, after, log).checks.at(-1)!;
    assert.equal(deferredIn('cloudedborn: x deferred 2 holds 1'), 2); assert.equal(deferredIn('no answer'), undefined);
    assert.equal(run(1, { ok: true }, 0, paged(0)).status, 'pass');
    assert.match(run(1, { ok: true }, 0, paged(0), heldAtLoad('')).why, /^hollow repro: /, 'no lot held at load');
    assert.match(run(0, undefined, undefined, '').why, /^hollow repro: no lot held when/);
    assert.match(run(1, { ok: true }, 0, '').why, /^hollow repro: .*no page-in/);
    assert.match(run(2, { ok: true }, 0, paged(0)).why, /^hollow repro: 2 lots held .* only 1$/, 'fewer page-ins than lots held');
    assert.match(run(1, { ok: false }, 0, paged(0)).why, /^save refused/);
    assert.match(run(1, { ok: true }, 0, paged(3)).why, /^page-in failed/);
    assert.match(run(1, { ok: true }, 1, paged(0)).why, /still deferred/);
    assert.equal(run(1, { ok: true }, 0, paged(-21)).status, 'pass', 'rc=-21 is in');
    assert.equal(run(1, { ok: true }, 0, paged(-20) + paged(0)).status, 'pass', 'refused, then in');
    assert.match(run(1, { ok: true }, 0, paged(0) + paged(-20)).why, /^page-in failed/, 'the last try decides');
    assert.equal(heldCompare(heldSaveChecks(ok, 1, { ok: true }, 0, paged(-21)).ids, {}, {}, '')[0].status, 'fail', 'rc=-21 and not compared');
    const o = (id: string) => ({ id, type: 'Chair' }) as LotObj, cmp = (ids: string[], rows?: LotObj[], hollow?: string) => heldCompare(ids, { [L]: [o('1'), o('2')] }, { [L]: { rows, hollow } }, '')[0];
    assert.equal(cmp([L], [o('1'), o('2')]).status, 'pass');
    assert.equal(cmp([L], [o('1')]).status, 'fail', 'an object missing');
    assert.equal(cmp([L], undefined, 'not paged in').status, 'fail');
    assert.match(cmp([]).why, /^hollow repro: /);
    const game = (id: string) => `spawngate cleared 1 oneshot 0 native-drop=0 lot=${L} via=recloud kept=0 hh=0 sum=1\nts3fixes: spawngate ids lot=${L} round=1 total=1 ids=${id}\n`;
    assert.equal(heldCompare([L], { [L]: [o('1'), o('2'), o('3')] }, { [L]: { rows: [o('3')] } }, game('1'), game('2'))[0].status, 'pass', 'round=1 in two games');
    assert.equal(secondSaveCheck('queued', [0, 0]).status, 'pass');
    for (const [st, res] of [['queued', [0]], ['queued', [0, 1]], ['error: x', [0, 0]]] as const) { const c = secondSaveCheck(st, [...res]); assert.equal(c.status, 'fail'); assert.doesNotMatch(c.why, /^hollow/); }
    for (const st of ['not queued', 'not asked: the first save had ended']) assert.match(secondSaveCheck(st, [0, 0]).why, /^hollow repro: /); }
  const text = [
    'OK   footprint index: 0x00666488, 0x0082C940, 0x00AAC320 (Mode=1 Verify=0)',
    'footprint: levels 120 entries 5000 matched 5000 calls 40 ms 12 verify ok (mode 1 fallbacks 0 worldSave ms 900)',
    'save compress MISMATCH: len 10 flags 0x0 game 1 ours 2',
    'save compress: 900 records, 40 jobs (12 MB), hits 880, misses 20, run here 0, mismatches 1, commit 300 ms, wait 2 ms, peak 8 MB',
    'save: result 0 travel 0/0 total 4100 ms: info 10, write 3000, backup 200 (worker copy, worker 150, wait 0), copy 5, final 2 ms, flushes deferred 2',
    'save flush: 2 calls, 31 files flushed on the worker, 0 fails, 410 ms',
    'save: result 5 travel 1/1 total 9000 ms: info 10, write 3000, backup 0 (game, worker 0, wait 0), copy 5, final 2 ms, flushes deferred 0',
  ].join('\r\n');
  const e = parseLog(text);
  assert.equal(e.length, 2);
  assert.deepEqual(e[0].footprint, { verify: 'ok', mismatches: 0, mode: 1, fallbacks: 0 });
  assert.equal(e[0].compressMismatches, 1); assert.equal(e[0].mismatchLines, 1); assert.equal(e[0].backup, 'worker copy');
  assert.deepEqual(e[0].flush, { calls: 2, files: 31, fails: 0, ms: 410 });
  // docs/25 §10: write method marks and 'not measured' phases
  assert.equal(parseLog('save: result 0 travel 0/0 total 18000 ms: info 10, write ~15000 (gate span), backup not measured (game, worker 0, wait 0), copy 5, final 2 ms, flushes deferred 1')[0].deferred, 1);
  assert.equal(e[1].result, 5); assert.equal(e[1].travel, '1/1'); assert.equal(e[1].footprint, undefined); assert.equal(e[1].flush, undefined);
  assert.equal(parseLog('footprint: levels 1 entries 1 matched 0 calls 1 ms 0 verify mismatches 3 (mode 1 fallbacks 2 worldSave ms 1)\nsave: result 0 travel 0/0 total 1 ms: info 0, write 0, backup 0 (game, worker 0, wait 0), copy 0, final 0 ms, flushes deferred 0')[0].footprint!.mismatches, 3);
  const snap = (o: Record<string, Record<string, string>>): Snap => new Map(Object.entries(o).map(([f, r]) => [f, new Map(Object.entries(r))]));
  const A = snap({ 'w.nhd': { 'd84e7fc6:0:1': 'a', '0166038c:0:1': 'x', '0166038c:0:2': 'y' }, 'thumb.jpg': { raw: 'p' } });
  const B = snap({ 'w.nhd': { 'd84e7fc6:0:1': 'b', '0166038c:0:1': 'x', '025ed6f4:0:9': 'z' }, 'thumb.jpg': { raw: 'q' } });
  const d = differingTypes(A, B);
  assert.deepEqual([...d.keys()].sort(), ['0166038c', '025ed6f4', 'd84e7fc6', 'raw:thumb.jpg']);
  const j = judgeDiff(d, new Set(['d84e7fc6', 'raw:thumb.jpg']));
  assert.equal(j.ok, false); assert.deepEqual(j.ignored.sort(), ['d84e7fc6', 'raw:thumb.jpg']); assert.equal(j.bad.length, 2);
  assert.equal(judgeDiff(differingTypes(A, A), new Set()).ok, true);
  { // per-fix bracket: an image that appears between the off saves (in E and B) is drift; one only in B fails
    const img = (x: Record<string, string>) => snap({ 'w.nhd': { '0166038c:0:1': 'x', ...x } });
    const a = img({}), e = img({ '00b2d882:1:7000000000000': 'i' });
    const jb = judgeBracket(a, e, img({ '00b2d882:1:7000000000000': 'i' }), new Set());
    assert.equal(jb.ok, true); assert.deepEqual(jb.drift, ['00b2d882']);
    assert.equal(judgeBracket(a, a, img({ '00b2d882:1:7000000000000': 'i' }), new Set()).ok, false, 'only in the fix save: FAIL');
    assert.equal(judgeBracket(a, e, img({ '00b2d882:1:7000000000000': 'j' }), new Set()).ok, false, 'differs from both off saves: FAIL');
  }
  { // identical bracket: on-only change FAILs, an off world that settles passes with world-moved-while-off, no change passes
    const w = (h: string) => snap({ 'w.nhd': { '06b981ed:0:1': h } });
    const row = (o2: string, o3: string, on: string, o4: string) => ({ ok: judgeBracket(w(o3), w(o4), w(on), new Set()).ok,
      moved: movedWhileOff([['Matrix-W-off-2', w(o2)], ['Matrix-W-off-3', w(o3)], ['Matrix-W-off-4', w(o4)]], new Set()) });
    assert.deepEqual(row('x', 'x', 'y', 'x'), { ok: false, moved: '' });
    assert.deepEqual(row('bee74c53', 'b4a2549e', 'b8d23935', 'b8d23935'), { ok: true, moved: '06b981ed between off-2 and off-3; 06b981ed between off-3 and off-4' });
    assert.deepEqual(row('x', 'x', 'x', 'x'), { ok: true, moved: '' });
    assert.equal(movedWhileOff([['off-1', w('x')], ['off-2', w('y')]], new Set(['06b981ed'])), '', 'unstable in control');
  }
  const xe = (t: string) => `<NRaas.ErrorTrap>\n<Content>\n\n${t}\n\nLoaded Assemblies:\n Ts3Fixes\n</Content>`;
  assert.equal(errSig(xe('Destroyed Object Found: Glass 0x1A2B id 42')), errSig(xe('Destroyed Object Found: Glass 0xFFFF id 7')));
  { const b: Census = { lots: ['1','2','3'], objects: ['10','11'], simsHh: ['A B'], simsOther: ['C D'] }, armed = { resets_armed: true, reset_household: 0, reset_other: 2 };
    const st = (cs: Check[], n: string) => cs.find(x => x.name === n)?.status;
    const good = censusChecks(b, { ...b, simsOther: [] }, armed);
    assert.ok(!good.some(x => x.status === 'fail'), 'good load: no FAIL, resets and NPCs only info');
    assert.match(good[0].why, /others 2/);
    assert.equal(st(censusChecks(b, { ...b, lots: ['1','3'] }, armed), 'lost lots'), 'fail', 'lost lot');
    assert.equal(st(censusChecks(b, { ...b, objects: ['10'] }, armed), 'missing objects'), 'fail', 'missing object');
    assert.equal(st(censusChecks(b, { ...b, simsHh: [] }, armed), 'lost household Sims'), 'fail', 'lost household Sim');
    assert.equal(st(censusChecks(b, b, armed), 'Sims reset at load'), 'info', 'a reset is no FAIL');
    assert.equal(st(censusChecks(b, b, { resets_armed: false }), 'Sims reset at load'), 'fail', 'unarmed counter');
    assert.equal(st(censusChecks(b, b, null), 'Sims reset at load'), 'fail', 'no answer');
    assert.deepEqual([undefined, {}, { sim_gone_load_armed: true, sim_gone_load_done: false }, { sim_gone_load_armed: true, sim_gone_load_done: true }].map(simWatchOver), [false, true, false, true], 'saves wait for the load watch to end');
    assert.deepEqual(stableObjects([{ id: '1', type: 'Sofa' }, { id: '2', type: 'CarHatchback' }, { id: '3', type: 'FoodPlate' }]), ['1'], 'moving types left out'); }
  const side = (sigs: string[], hh = ['A:2']) => ({ save: 's', households: hh, files: sigs.map((_, i) => `f${i}`), sigs });
  const book = errSig(xe('ReadBook: no carry state machine')), ours = errSig(xe('NullReferenceException at Ts3Fixes.X'));
  const v = (c: Check[], n: string) => c.find(x => x.name === n)!.status;
  assert.equal(v(compareReload(side([book]), side([book, book])), 'new errors with fixes on'), 'pass');
  assert.equal(v(compareReload(side([book, ours]), side([book])), 'new errors with fixes on'), 'fail');
  assert.equal(v(compareReload(side([]), side([], ['B:1'])), 'ON and OFF households'), 'fail');
  assert.deepEqual(rowOf('reload', true, []), { id: 'reload', pass: false, pending: true, failed: [] }, 'second load missing: never PASS');
  assert.deepEqual(rowOf('reload', true, ['lots: x']), { id: 'reload', pass: false, pending: false, failed: ['lots: x'] }, 'writeMd counts it as failed');
  assert.equal(rowOf('reload', false, []).pass, true);
  assert.deepEqual(caseLines('travel', true, ['lots: x']), ['reload: PENDING (reload commands above; case travel)', 'FAIL: travel: lots: x']);
  assert.deepEqual(caseLines('reload', true, []), ['reload: PENDING (reload commands above)']);
  assert.deepEqual(caseLines('reload', false, []), ['reload: PASS']);
  assert.match(readFileSync(import.meta.filename, 'utf8'), /const lots = values\['trip-reload'\] \? await takeLotCensus\(ag\) : \{\};.*\s+await beforeSave\('travel-home', values\['trip-reload'\] \? lots : undefined, checks\);/, 'lot objects read before the re-cloud');
  assert.match(readFileSync(import.meta.filename, 'utf8'), /const s2 = await save\('travel-home'\);[^]{0,500}?homeLots = await takeLotCensus\(ag\)/, 'held reference read after the travel-home save');
  assert.match(readFileSync(import.meta.filename, 'utf8'), /cloud = \{ lot, objects: lots\[lot\] \};\s+\}\s+s = await save\('reload-on'\);[^]{0,1300}?const heldLots = values\['save-held'\] \? await takeLotCensus\(ag\)[^]{0,500}?heldFields\(heldLots, s\.name\)/, 'held reference read after the reload-on save, older compare keeps its own');
  { const born = { ...side([], ['A:2']), expected: ['A:2'] }, later = { ...side([], ['A:2', 'H:1']), expected: ['A:2', 'H:1'] };
    assert.equal(v(compareReload(later, born), 'ON and OFF households'), 'pass', 'born between the saves');
    assert.equal(v(compareReload(later, { ...born, households: [] }), 'ON and OFF households'), 'fail', 'OFF load lost one');
    assert.equal(v(compareReload({ ...later, households: ['A:2'] }, born), 'ON and OFF households'), 'fail', 'ON load lost the new one'); }
  // known EA error (wedding NRE, all-EA stack): ignored and reported; same stack with a ts3fixes frame stays new
  const wedFrames = ['Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony:CleanUp', 'Sims3.Gameplay.Autonomy.Sims3.Gameplay.Autonomy.Situation:Exit', 'Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony+RouteToWeddingArch:OnRouteFailed', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const wed = (fr: string[]) => xe(`System.NullReferenceException: A null value was found\n${fr.map((f, i) => `#${i}: 0x00031 callvirt   in ${f} () ()`).join('\n')}`);
  const kn = reloadErrors([wed(wedFrames)]), mod = reloadErrors([wed([...wedFrames.slice(0, 3), 'Ts3Fixes.Ts3Fixes.X:Y', wedFrames[3]])]);
  assert.deepEqual(kn, { sigs: [], known: ['ea-wedding-cleanup-nre'] }); assert.equal(mod.known.length, 0); assert.equal(mod.sigs.length, 1);
  const kc = compareReload({ ...side([book]), known: kn.known }, side([book]));
  assert.equal(v(kc, 'new errors with fixes on'), 'pass'); assert.match(kc.find(x => x.name === 'known EA errors')!.why, /known EA error ea-wedding-cleanup-nre x1 \(ignored\): ON 1, OFF 0/);
  assert.equal(v(compareReload({ ...side([book]), ...mod }, side([book])), 'new errors with fixes on'), 'fail');
  const corr = reloadErrors([xe('-- Correction Logs --\nOut of World Object Found 1: Sims3.Gameplay.Objects.Vehicles.CarHatchback')]);
  assert.deepEqual(corr, { sigs: [], known: ['nraas-errortrap-correction-log'] }, 'ErrorTrap correction report: known, not new');
  assert.ok(sameWorld('NewDowntownWorld', 'newdowntownworld')); assert.ok(!sameWorld('NewDowntownWorld', 'University'));
  assert.ok(!sameWorld(undefined, undefined)); assert.ok(!sameWorld('NewDowntownWorld', undefined));
  { // Dereferencing report without stack frames is a cleanup report, with a stack frame it still counts; a late report is seen
    const deref = '-- Dereferencing --\nPotential Object Found: Sims3.Gameplay.Core.SocialJigOnePerson (ID=0x38b400f517b0bac0, W=False, I=False)\nReference Continue: Sims3.Gameplay.Roles.RolePaparazzi+FollowCelebrity mJig';
    assert.deepEqual(reloadErrors([xe(deref)]), { sigs: [], known: ['nraas-errortrap-correction-log'] }, 'Dereferencing without a stack frame: known');
    assert.equal(reloadErrors([xe(`${deref}\n#0: 0x00031 callvirt   in Ts3Fixes.Ts3Fixes.X:Y () ()`)]).sigs.length, 1, 'Dereferencing with a stack frame still counts');
    let calls = 0; const slept: number[] = [];
    const late = await settledList(() => (++calls >= 3 ? ['a.xml', 'late.xml'] : ['a.xml']), async ms => { slept.push(ms); }, 1000, 3000, 10000);
    assert.deepEqual(late, ['a.xml', 'late.xml'], 'a report landing after the first poll is seen');
    assert.ok(slept.length >= 3 && slept.length <= 10, 'bounded wait');
    assert.deepEqual(await settledList(() => ['x.xml'], async () => {}, 1000, 3000, 10000), ['x.xml']);
    let n = 0; await settledList(() => [`f${n++}`], async () => {}, 1000, 3000, 10000); assert.ok(n <= 12, 'never waits past maxMs on a list that keeps changing');
  }
  const ts = (o: object) => ({ loaded: true, inTravel: true, saving: false, world: 'NewDowntownWorld', household: 'H', ...o });
  assert.match(tripStall(ts({}), 'NewDowntownWorld'), /still in/); // future 2026-10-16
  assert.equal(tripStall(ts({ saving: true }), 'NewDowntownWorld'), ''); // the travel save runs here
  assert.equal(tripStall(ts({ loaded: false }), 'NewDowntownWorld'), ''); // loading screen
  assert.match(tripStall(ts({ world: 'University', household: null }), 'NewDowntownWorld'), /no active household/); // University 2026-10-16
  assert.equal(tripStall(ts({ world: 'University' }), 'NewDowntownWorld'), '');
  assert.match(tripStall(ts({ inTravel: false, household: null, world: 'University' }), 'University'), /no active household/); // trip home 2026-10-18
  assert.equal(tripStall(ts({ inTravel: false, household: null, loaded: false }), 'NewDowntownWorld'), '');
  assert.equal(tripStall(ts({ inTravel: false, world: 'University' }), 'University'), ''); // walking to the van
  const clk = staleClock(120), line = 'loaded true in_travel false world University dest University away true; queue no active household';
  assert.equal(clk(line, 0), ''); assert.equal(clk(line, 60000), ''); assert.equal(clk(line, 120000), '');
  assert.match(clk(line, 130000), /unchanged for 130 s: .*no active household/);
  assert.equal(clk('', 131000), ''); assert.equal(clk(line, 140000), ''); // reset (load, travel save, grace)
  assert.equal(clk(line.replace('false', 'true'), 300000), ''); // a changed line restarts the clock
  const old = '1:00 travel_future direct -> error: Exception: old';
  assert.deepEqual(tripErrors([old], [old, '1:01 auto_dialog #3 -> error: x', '1:02 travel_university -> ok',
    '1:03 travel_future direct -> error: TargetInvocationException: y > inner NullReferenceException: z']), ['1:03 travel_future direct -> error: TargetInvocationException: y > inner NullReferenceException: z']);
  assert.equal(tripErrors([], ['1:04 uni_move_in 12 -> error: E: q']).length, 1);
  assert.throws(() => assertSafeName('Baseline-BP')); assert.throws(() => assertSafeName('MySave')); assertSafeName('Matrix-BP-off-1');
  { const L = '0x08F2B21DABEA34F0', M = '0x6C11001BA64BDAF0', o = (l = L) => `ts3fixes: recloud out lot=${l} objects=4 \n`, b = (l = L, n = 4, rc = 0) => `clouded: born pagein-native lot=${l} rc=${rc} objects=${n} vanilla=4 \n`, i = (l = L, k = 4, m = 4) => `ts3fixes: recloud in lot=${l} census=equal objects=${k}/${m} \n`;
    const S = (n = 1) => `save: start #${n}, travel 0\n`, run = (log: string, off = 0, end = log.length) => lotsInCheck('s', log, off, end);
    assert.match(run(o() + S()).why, new RegExp(`save #1 started with lot ${L} out`));
    assert.equal(run(o() + S()).status, 'fail');
    await assert.rejects(reCloud('travel-away', async () => 'FAIL: hollow repro: recloud-first: household'), /^Error: travel-away: no lot could be put out: .*household/, 'refused fails the job');
    await reCloud('travel-away', async () => 'recloud-first: PASS x');
    const good = run(o() + i() + S()); assert.equal(good.status, 'pass'); assert.ok(good.why.includes(`save #1: ${L} out before it, back in`));
    assert.equal(run(i() + o() + S()).status, 'fail');
    // the re-cloud before each new save point: that save must load that lot back
    for (const at of ['identical on', 'travel-start', 'travel-away', 'travel-home']) {
      const of = (log: string) => lotsInCheck(at, log, 0, log.length, L);
      assert.equal(of(o() + b() + i() + S()).status, 'pass', `${at}: loaded back for the save`);
      for (const bad of [S(), o() + i() + S(), o() + b() + S()]) assert.equal(of(bad).status, 'fail', `${at}: ${bad}`);
      const own = readFileSync(fileURLToPath(import.meta.url), 'utf8');
      assert.match(own, new RegExp(`await beforeSave\\('${at}'[^;]*\\);\\s+const \\w+ = await save\\('${at.split(' ').at(-1)}'\\);`), `${at}: re-cloud before the save`);
    }
    assert.equal(run(o() + `ts3fixes: recloud in-why lot=${L} why=x\n` + S()).status, 'fail', 'in-why is not in');
    const two = run(o() + o(M) + i(M) + S()); assert.equal(two.status, 'fail'); assert.ok(two.why.includes(L) && !two.why.includes(M));
    const first = o() + i() + S(1), log = first + o(M) + S(2);
    assert.equal(run(log, 0, first.length).status, 'pass'); assert.equal(run(first + S(2), first.length).status, 'skip', 'nothing out since the save before'); assert.match(run(log, first.length).why, new RegExp(`save #2 .*${M}`));
    assert.equal(run(o() + i() + S(2), 0, o().length).status, 'fail', 'no start line of its own, a later save has one');
    assert.equal(run(i()).status, 'skip', 'no lot out is no proof'); assert.equal(run(o() + i()).status, 'fail');
    const d = `ts3fixes: recloud in lot=${L} census=differs objects=97/98 \n`, N = '0x0000000000000001', q = 'ts3fixes: recloud: world quit with 1 re-clouded lots (x)\n';
    const one = run(o() + d + S()); assert.equal(one.status, 'fail'); assert.ok(one.why.includes(L) && one.why.includes('census=differs objects=97/98'));
    assert.equal(run(o() + o(M) + o(N) + d + i(M) + i(N) + S()).status, 'fail');
    assert.equal(run(o() + `ts3fixes: recloud in lot=${L} objects=4 \n` + S()).status, 'fail', 'no census');
    assert.equal(run(o() + q + S()).status, 'skip'); assert.equal(run(o() + q + o(M) + S()).status, 'fail');
    const R = `ts3fixes: recloud save page-in lot=${L} objects=0 ms=1.0 rc-fail\n`, K = `ts3fixes: recloud save kept paged lot=${L} \n`;
    const own = (log: string) => lotsInCheck('s', log, 0, log.length, L).status, all = (log: string) => rcFailCheck(log)?.status;
    for (const [what, mid] of [['rc-fail only', R], ['success before the rc-fail', b() + i() + R + i()], ['census=differs', R + b() + d + i()], ['other lot', R + o(M) + b(M) + i(M)], ['other lot page-in', R + b(M) + i()],
      ['wrong count', R + b(L, 3) + i()], ['rc not 0 or -21', R + b(L, 4, -20) + i()], ['rc=-21 short census', R + b(L, 3, -21) + i(L, 3, 4)], ['rc=-21 fewer objects', R + b(L, 3, -21) + i(L, 3, 3)], ['rc=-21 no in line', R + b(L, 3, -21)], ['no census', R + b()], ['kept paged', R + K + b() + i()]]) {
      assert.equal(own(o() + mid + S()), 'fail', what); assert.equal(all(o() + mid + S()), 'fail', what);
    }
    assert.equal(own(o() + b(L, 3, -21) + i() + S()), 'pass', 'rc=-21, census complete');
    assert.equal(pageInWhy(o() + b(L, 3, -21) + i(), L, '4'), ''); assert.notEqual(pageInWhy(b() + i() + o(), L, '4'), '', 'page-in before the put-out');
    assert.equal(own(o() + R + S() + b() + i()), 'fail', 'success after save start'); assert.equal(all(o() + R + S() + b() + i()), 'fail');
    assert.equal(all(o() + R + b() + i()), 'fail', 'no save start'); assert.equal(all(o() + b() + i() + S()), undefined);
    // chain190 (release-0-trip-smoke-rerun1-1230), the lot's lines in log order
    const T = '0xF5900032D8AD2250', f = (ms: string) => `ts3fixes: recloud save page-in lot=${T} objects=0 ms=${ms} rc-fail\n`, p = `ts3fixes: recloud save paged lot=${T} page=15 beside=0 saved=15\n`;
    const real = `ts3fixes: recloud out lot=${T} objects=15 census=0x0EFC3C5D same=0 kept=0\n` + `ts3fixes: cloudedborn: pagein-after-flush lot=${T} why=save deferred cause=settle handles=0\n`
      + p + f('1.0') + p + f('1.0') + p + f('1.3') + p + f('1.0') + p + f('1.0') + p + f('1.0')
      + `clouded: born pagein-native lot=${T} rc=0 objects=15 vanilla=15 census=ok defer=0x0 left=0\nts3fixes: recloud save keep lot=${T} state=-1 same=0\n`
      + `ts3fixes: recloud in lot=${T} census=equal objects=15/15 same=0 kept=0/0\nsave: start #5, normal save, uptime 14 min\nsave: end #5 result 0 after 12969 ms\n`;
    assert.equal(lotsInCheck('s', real, 0, real.length, T).status, 'pass', 'chain190'); assert.equal(all(real), 'pass', 'chain190'); }
  assert.ok(savedWithoutLine(true, false, true, 0)); assert.ok(savedWithoutLine(true, false, false, 1));
  assert.ok(!savedWithoutLine(false, false, true, 2)); assert.ok(!savedWithoutLine(true, true, true, 0)); assert.ok(!savedWithoutLine(true, undefined, true, 0));
  assert.ok(!savedWithoutLine(true, false, false, 0)); // folder of an earlier attempt, save not started yet
  assert.deepEqual(fixSet(true), ['routeasync', 'discourage']); assert.ok(fixSet(false).includes('cachedreflection') && !fixSet(true).includes('cachedreflection'));
  // apex-save-matrix 2026-10-22: release ini (all three Enabled=0) + cachedreflection compiled before ts3fixes = skips, not fails
  const nl = notLoadedWhy('save flush off (Enabled=0)\r\nsave compress off (Enabled=0)\r\nfootprint index disabled (Enabled=0)\r\n',
    ['PersistedClass.Init: already compiled', 'CachedReflection: not patched, off']);
  assert.deepEqual(nl.broken, []); assert.equal(nl.why.compress, 'save compress off (Enabled=0)');
  assert.deepEqual(notLoadedWhy('compat: stood down for Apex FastCacheCompression: [SaveCompress] not installed (x)\nSKIP save flush: needs the [SaveWrite] hooks (Enabled=1)\nSKIP footprint index: bytes differ\n', []).broken, ['footprint']);
  assert.deepEqual(notLoadedWhy('', ['CachedReflection probe 12 objects: bytes differ']).broken, ['footprint', 'compress', 'flush', 'cachedreflection']);
  { const a = { Tiara: { Hygiene: 68.4, Hunger: 80 }, Bob: { Hunger: 70 } }, b = { Tiara: { Hygiene: 68.4, Hunger: 85 }, Bob: { Hunger: 70 } };
    assert.deepEqual(frozenNeeds(a, b), ['Tiara Hygiene 68.4', 'Bob Hunger 70']);
    assert.deepEqual(frozenNeeds({ Bob: { Hunger: 60 } }, { Bob: { Hunger: 70 } }), []);
    assert.ok(!frozenNeeds(a, { ...b, Tiara: { Hygiene: 70, Hunger: 85 } }).includes('Tiara Hygiene 70')); } // changed value is not frozen
  { const io = (answer: string, members = [{ name: 'Nick Alto' }]): FreeIO => { let t = 0;
      return { now: () => t, sleep: async ms => { t += ms; }, out: () => {}, log: () => '', ag: async (cmd, a: any) => cmd === 'household_where' ? { ok: true, result: { members } }
        : cmd === 'cancel_interactions' ? assert.fail('household or unknown Sim cancelled') : a.args[0] === 'recloud-poll' ? { ok: true, result: answer } : { ok: true, result: 'recloud: begun recloud' } }; };
    const L = 'lot=0x6C11001BA64BDAF0';
    assert.match(await recloudFirst(io(`recloud: recloud out ${L} objects=4 `)), /^recloud-first: PASS /);
    assert.match(await recloudFirst(io(`recloud: recloud out ${L} objects=0 `)), /^FAIL: hollow repro: recloud-first: /, 'an empty lot out is no lot out');
    { const P = '0x0000000000000001', Q = '0x0000000000000002', ops: string[] = [];
      const c = comparable({ [P]: [{ id: '1', type: 'Wildflower' }], [Q]: [{ id: '2', type: 'Chair' }] });
      assert.deepEqual([c(P), c(Q), c('0x0000000000000003')], [0, 1, 0]);
      const two = (ids: string[]): FreeIO => ({ ...io(''), ag: async (cmd, a: any) => {
        if (cmd === 'list_lots') return { ok: true, result: ids.map(id => ({ id: Number(id), type: 'community' })) };
        if (a?.args?.[0] === 'recloud-poll') return { ok: true, result: `recloud: recloud out lot=${Q} objects=1 ` };
        if (a?.args) ops.push(a.args[0]);
        return { ok: true, result: a?.args ? 'recloud: begun recloud' : undefined }; } });
      assert.match(await recloudFirst(two(['1', '2']), undefined, c), /^recloud-first: PASS /); assert.deepEqual(ops.filter(o => !o.startsWith('recloud-instate:')), [`recloud:${Q}`], 'the lot of moving objects only is passed over');
      ops.length = 0; assert.match(await recloudFirst(two(['1']), undefined, c), /^FAIL: hollow repro: recloud-first: no lot with an object to compare was free: 0x0000000000000001: no object /); assert.deepEqual(ops.filter(o => !o.startsWith('recloud-instate:')), [], 'none: nothing put out');
      // every home refused at the first pick: asked again in the next round
      let t = 0, asked = 0;
      const homes: FreeIO = { ...two([]), now: () => t, sleep: async ms => { t += ms; }, ag: async (cmd, a: any) => {
        if (cmd === 'list_lots') return { ok: true, result: [{ id: 2, type: 'residential', household: 'X' }] };
        if (a?.args?.[0] === `recloud-would:${Q}`) return { ok: true, result: ++asked > 1 ? 'recloud: would accept' : 'recloud: would refuse: near a household Sim' };
        return two([]).ag(cmd, a); } };
      assert.match(await recloudFirst(homes, undefined, c), /^recloud-first: PASS /); assert.deepEqual([asked, ops.filter(o => !o.startsWith('recloud-instate:'))], [2, [`recloud:${Q}`]]); assert.ok(t > 0); }
    { const base = { was: false, sims: 0, near: false, objects: 5 };
      assert.ok(lotOrder({ ...base, objects: 50 }, { ...base, single: true }) < 0, 'more than one object to compare goes first');
    assert.ok(lotOrder({ ...base }, { ...base, was: true, single: true }) < 0, 'a one-object lot is last, also when clouded before');
    // a lot clouded at load is paged in, then compared; one that does not come in fails with its own reason
    { const L = '0x0000000000000001', ops: string[] = []; let t = 0, comes = true, half = false;
      const io = { now: () => t, sleep: async (ms: number) => { t += ms; }, out: () => {}, ag: async (cmd: string, a: any) => { if (cmd === 'set_speed') return { ok: true }; const op = a.args[0].split(':')[0]; ops.push(op);
        const inn = comes && ops.includes('recloud-in');
        return { ok: true, result: op === 'recloud-in' ? 'recloud: in asked 1 started 1' : `recloud: instate lot=${L} clouded=${inn || half ? 0 : 1} sliced=1 loading=${half ? 1 : 0} check=none checks=0` }; } };
      assert.equal(await lotIn(io, L), undefined); assert.deepEqual(ops, ['recloud-instate', 'recloud-in', 'recloud-instate']);
      half = true; assert.match((await lotIn(io, L))!, /did not come in .*loading=1/, 'clouded=0 alone is not in'); half = false;
      comes = false; assert.match((await lotIn(io, L))!, /did not come in .*clouded=1/); }
      assert.equal(lotsById({ outAt: ['a 0x1', 'b 0x2'], on: { save: 'b', byId: 'lot 0x2 pass' }, off: { save: 'a' } }), 'lot out at save: a 0x1, b 0x2; compared by id: b lot 0x2 pass'); }
    assert.match(await recloudFirst(io(`recloud: recloud refused ${L}: household`)), /^FAIL: hollow repro: /);
    const tied = `recloud: recloud refused ${L}: a tied Sim routes to the lot: sim=Ann Bo route=near (retry)`;
    for (const m of [[{ name: 'Ann Bo' }], []]) assert.match(await recloudFirst(io(tied, m)), /^FAIL: hollow repro: .*not cancelled/, 'household or unknown scope: hollow, untouched'); }
  { // a household cancel on the pick: the next lot that may go out is asked, the refusal is logged
    let op = ''; const out: string[] = [], ops: string[] = [], P = '0x6C11001BA64BDAF0', Q = '0x6C11001BA64BDAF1';
    let t = 0;
    const io = (good: string): FreeIO => ({ now: () => t, sleep: async ms => { t += ms; }, out: l => out.push(l), log: () => `recloud pick lot=${P} `, ag: async (cmd, a: any) => {
      if (cmd === 'list_lots') return { ok: true, result: [P, Q].map(id => ({ id: BigInt(id).toString(), type: 'community:x' })) };
      if (a.args[0] !== 'recloud-poll') { op = a.args[0]; ops.push(op); return { ok: true, result: 'recloud: begun recloud' }; }
      return { ok: true, result: op === good ? `recloud: recloud out lot=${Q} objects=4 ` : 'recloud: REFUSED frozen lot cancelled (household)' }; } });
    assert.match(await recloudFirst(io(`recloud:${Q}`)), /^recloud-first: PASS /); assert.deepEqual(ops, ['recloud', `recloud:${Q}`]); assert.match(out.join(), /refused \(1 lots\): .*household/);
    ops.length = 0; assert.match(await recloudFirst(io('none')), /^FAIL: hollow repro: recloud-first: refusals: .*\(household\) x\d+; lots: /); assert.ok(ops.length > 2 && ops.length < 40, 'household lots come back until the limit'); }
  { // order, retry against drop, limit
    const P = '0x0000000000000001', Q = '0x0000000000000002', H = '0x0000000000000003', R = '0x0000000000000004';
    const f = (o: Partial<LotFacts>): LotFacts => ({ was: false, sims: 0, near: false, objects: 5, ...o });
    const rows = [f({ sims: 1 }), f({ near: true }), f({ objects: 0 }), f({ objects: 9 }), f({}), f({ was: true, sims: 2 })];
    assert.deepEqual([...rows].sort(lotOrder), [5, 4, 3, 2, 1, 0].map(i => rows[i]));
    let t = 0; const ops: string[] = [];
    const io = (answer: (op: string) => string, log = ''): FreeIO => ({ now: () => t, sleep: async ms => { t += ms; }, out: () => {}, log: () => log, ag: async (cmd, a: any) => {
      if (cmd === 'list_lots') return { ok: true, result: [P, Q, H, R].map(id => ({ id: BigInt(id).toString(), type: 'community:x' })) };
      if (cmd === 'lot_objects') return { ok: true, result: { sims: 0, objects: a.lot === '1' ? 50 : 10, lot: { centre: { x: a.lot === '4' ? 0 : 500, z: 0 } } } };
      if (cmd === 'list_sims') return { ok: true, result: [] };
      if (cmd === 'situation_clear') return { ok: true, result: { found: 0, refused: 0, errors: 0, listed_types: [] } };
      if (a.path?.endsWith('LotHome.LotId')) return { ok: true, result: 3 };
      if (a.path?.endsWith('GetTarget')) return { ok: true, result: { x: 0, z: 0 } };
      if (a.args[0] !== 'recloud-poll') { ops.push(a.args[0]); return { ok: true, result: 'recloud: begun recloud' }; }
      return { ok: true, result: answer(ops.at(-1)!) }; } });
    const out = `recloud: recloud out lot=${Q} objects=4 `, no = (why: string) => `recloud: recloud refused lot=${Q}: ${why}`;
    assert.match(await recloudFirst(io(() => out, `recloud in lot=${P} census=equal `)), /^recloud-first: PASS /);
    assert.deepEqual(ops, [`recloud:${P}`], 'the lot of this session first');
    ops.length = 0; assert.match(await recloudFirst(io(op => op === `recloud:${Q}` && ops.length > 2 ? out : no('walk stale'))), /^recloud-first: PASS /);
    assert.deepEqual(ops, ['recloud', `recloud:${Q}`, `recloud:${Q}`], 'fewest objects, home and near lot behind; a one-time refusal stays on the lot');
    ops.length = 0; t = 0; assert.match(await recloudFirst(io(() => no('walk stale'))), /refusals: walk stale x\d+; /);
    assert.equal(ops.slice(1, 7).filter(o => o === `recloud:${Q}`).length, 5, 'five tries, then the next lot'); assert.ok(!ops.includes(`recloud:${H}`), 'home lot never asked');
    const short = ops.length; ops.length = 0; t = 0; await recloudFirst(io(() => no('walk stale')), RECLOUD_HOME_S); assert.ok(ops.length > 2 * short, 'the longer limit is used');
    ops.length = 0; t = 0; assert.match(await recloudFirst(io(() => ops.length > 4 ? out : 'recloud: REFUSED frozen lot cancelled (household)')), /^recloud-first: PASS /);
    assert.deepEqual(ops, ['recloud', `recloud:${Q}`, `recloud:${P}`, `recloud:${R}`, `recloud:${Q}`], 'all refuse household in round 1, one goes out in round 2'); assert.ok(t >= RECLOUD_HOUSEHOLD_MS && t < RECLOUD_HOUSEHOLD_MS + 10_000, 'one 60 s wait');
    ops.length = 0; t = 0; await recloudFirst(io(() => no('a role, situation or service refers to the lot'))); assert.deepEqual(ops, ['recloud', `recloud:${Q}`, `recloud:${P}`, `recloud:${R}`], 'a role lot once');
    assert.ok(t < RECLOUD_ROUND_MS, 'nothing left to retry: hollow at once');
  }
  { // a household home listed first: the lot without a household is asked before it
    const ops: string[] = [], H = '0x6C11001BA64BDAF2', Q = '0x6C11001BA64BDAF1';
    const io: FreeIO = { now: () => 0, sleep: async () => {}, out: () => {}, log: () => '', ag: async (cmd, a: any) => {
      if (cmd === 'list_lots') return { ok: true, result: [{ id: BigInt(H).toString(), type: 'residential', household: 'Goth' }, { id: BigInt(Q).toString(), type: 'community:x' }] };
      if (a.args[0] !== 'recloud-poll') { ops.push(a.args[0]); return { ok: true, result: 'recloud: begun recloud' }; }
      return { ok: true, result: ops.at(-1) === `recloud:${Q}` ? `recloud: recloud out lot=${Q} objects=4 ` : 'recloud: REFUSED frozen lot cancelled (household)' }; } };
    assert.match(await recloudFirst(io), /^recloud-first: PASS /); assert.deepEqual(ops, ['recloud', `recloud:${Q}`]); }
  { // a lot already out counts only while it is really out, with objects, a census and (with compare) something listed to compare
    const P = '0x6C11001BA64BDAF0', out = `ts3fixes: recloud out lot=${P} objects=97 census=0x3C9D50C8 same=0\n`;
    const run = async (log: string, clouded: number, n?: number) => { const ops: string[] = [];
      const v = await recloudFirst({ now: () => 0, sleep: async () => {}, out: () => {}, log: () => log, ag: async (cmd, a: any) => {
        if (cmd !== 'reflect_call') return { ok: true, result: [] };
        if (a.args[0] === `recloud-instate:${P}`) return { ok: true, result: `recloud: instate lot=${P} clouded=${clouded} sliced=1` };
        if (a.args[0] !== 'recloud-poll') ops.push(a.args[0]);
        return { ok: true, result: a.args[0] === 'recloud-poll' ? 'recloud: recloud out lot=0x0000000000000002 objects=4 ' : 'recloud: begun recloud' }; } }, 0, n === undefined ? undefined : () => n);
      return { v, asked: ops.length }; };
    const reused = await run(out, 1);
    assert.equal(reused.asked, 0); assert.match(reused.v, new RegExp(`^recloud-first: PASS .*?recloud out lot=${P} objects=97 `));
    assert.ok((await run(out, 0)).asked, 'not out any more');
    assert.ok((await run(`${out}ts3fixes: recloud in lot=${P} census=equal objects=97/97\n`, 1)).asked, 'back in by the log');
    assert.ok((await run(`${out}ts3fixes: recloud: world quit with 1 lots out\n`, 1)).asked, 'another world');
    assert.ok((await run(out.replace('objects=97', 'objects=0'), 1)).asked, 'empty');
    assert.ok((await run(out.replace(' census=0x3C9D50C8', ''), 1)).asked, 'no census');
    assert.match((await run(out, 1, 0)).v, /^FAIL: hollow repro: /, 'nothing to compare it with');
    assert.equal((await run(out, 1, 2)).asked, 0);
  }
  { // a job still running is waited for past 180 s; one that never ends fails and no other lot is asked
    const io = (doneMs: number, ops: string[]): FreeIO => { let t = 0; return { now: () => t, sleep: async ms => { t += ms; }, out: () => {}, log: () => '', ag: async (_c, a: any) => {
      if (a.args[0] !== 'recloud-poll') { ops.push(a.args[0]); return { ok: true, result: 'recloud: begun recloud' }; }
      return { ok: true, result: t > doneMs ? 'recloud: recloud out lot=0x6C11001BA64BDAF0 objects=179 ' : 'recloud: running recloud' }; } }; };
    const ops: string[] = [];
    assert.match(await recloudFirst(io(200_000, ops)), /^recloud-first: PASS /);
    assert.match(await recloudFirst(io(Infinity, ops)), /^FAIL: recloud-first: job still running after 600 s: /);
    assert.deepEqual(ops, ['recloud', 'recloud']); }
  assert.deepEqual(scriptNotOn(['a', 'b', 'c'], { a: true, b: false }), ['b', 'c']); assert.deepEqual(scriptNotOn(['a'], undefined), ['a']); assert.deepEqual(scriptNotOn(['a'], { a: true }), []);
  { // keepSaves copies the folder where save-diff.ts looks under TS3_USER; a missing save is skipped
    const d = join(tmpdir(), `sm-keep-${process.pid}`), src = join(d, 'src');
    mkdirSync(join(src, 'Matrix-X-off-1.sims3'), { recursive: true }); writeFileSync(join(src, 'Matrix-X-off-1.sims3', 'w.nhd'), 'x');
    keepSaves(['Matrix-X-off-1', 'Matrix-X-none-1'], join(d, 'out'), src);
    assert.equal(readFileSync(join(d, 'out', 'Saves', 'Matrix-X-off-1.sims3', 'w.nhd'), 'utf8'), 'x');
    rmSync(d, { recursive: true, force: true });
  }
  { const L = '0x08F3005501B73BF0', o = (id: string, type = 'Chair') => ({ id, type }), b = [o('1'), o('2', 'Bed'), o('3', 'Plate')];
    const run = (after?: LotObj[], out = false, before: LotObj[] | undefined = b) => lotObjectCheck(L, before, after, out);
    assert.equal(run(b).status, 'pass', 'equal');
    assert.match(run([o('1'), o('3', 'Plate')]).why, /0x08F3005501B73BF0: 1 differences: missing Bed 2$/);
    assert.match(run([...b, o('4', 'Sink')]).why, /extra Sink 4/);
    assert.match(run([...b, o('2', 'Bed')]).why, /doubled Bed 2/);
    assert.equal(run([o('1'), o('2', 'Bed'), o('9', 'Plate'), o('9', 'Plate')]).status, 'pass', 'moving types come, go and double');
    const many = run([...b, ...Array.from({ length: 12 }, (_, i) => o(String(100 + i)))]);
    assert.ok(many.why.includes('12 differences') && many.why.split('extra ').length === 11, 'at most 10 named');
    for (const c of [run(undefined), run([]), run(b, true), run(b, false, []), lotObjectCheck(L, undefined, b)]) { assert.equal(c.status, 'fail'); assert.match(c.why, /^not compared/); }
    assert.equal(lotHex('644859536745118704'), L);
    assert.ok(lotRecloudOut(`recloud in lot=${L} x\nrecloud out lot=${L} objects=4 `, L));
    assert.ok(!lotRecloudOut(`recloud out lot=${L} objects=4 \nrecloud in lot=${L} census=equal `, L)); }
  { // trip lot: fixed furniture is judged, every difference has a position, only a fixed move fails
    const L = '0x08F3005501B73BF0', o = (id: string, type: string) => ({ id, type });
    for (const t of ['BookshelfModern', 'TrashcanOutside', 'ChairLoungeModern', 'FridgeModern', 'DishwasherCheap', 'FoodProcessor', 'PetBowl', 'CarpetRound', 'FishTankWall']) assert.ok(!movingType(t), t);
    for (const t of ['Book', 'TrashPile', 'Gem', 'CutGem', 'Wildflower', 'Car']) assert.ok(movingType(t), t);
    const b = [o('1', 'BookshelfModern'), o('2', 'Book'), ...Array.from({ length: 12 }, (_, i) => o(String(100 + i), 'Chair'))];
    const at = (x: number, ids: string[]): PosMap => new Map(ids.map(id => [id, { x, y: 0, z: 1 }])), ids = b.map(r => r.id);
    const run = (after: LotObj[], now: PosMap) => tripLotRows(L, b, after, false, at(5, ids), now);
    assert.deepEqual(run(b, at(5, ids)).map(c => c.status), ['pass', 'pass']);
    const unread = run(b, at(5, ids.slice(1)))[1]; assert.equal(unread.status, 'fail'); assert.match(unread.why, /^hollow repro: 1 objects without/);
    const loss = run(b.slice(0, -1), at(5, ids.slice(1))); assert.equal(loss[0].status, 'fail'); assert.doesNotMatch(loss[1].why, /hollow/, 'a real loss beats unread');
    const bookLoss = run(b.filter(r => r.id !== '2'), at(5, ids.slice(1)))[1]; assert.equal(bookLoss.status, 'fail'); assert.doesNotMatch(bookLoss.why, /hollow/);
    const late = await readPos(async () => ({ ok: true, result: { x: 5, y: 0, z: 1 } }), b, 1, (t => () => t++)(0));
    assert.equal(late.size, 1); assert.match(run(b, late)[1].why, /^hollow repro: /, 'the read budget ran out');
    const eaten = [o('20', 'Sims3.Gameplay.Objects.FoodObjects.Snack'), o('21', 'Newspaper'), o('22', 'Sims3.Gameplay.Objects.Vehicles.CarHatchback'), o('23', 'Gem'), o('24', 'Book')];
    const fine = tripLotRows(L, [...b, ...eaten], b, false, at(5, ids), at(5, ids), { sum: 1, via: ['recloud'], ids: ['24'], cut: '' });
    assert.deepEqual(fine.map(c => c.status), ['pass', 'pass']); assert.match(fine[1].why, /5 gone accepted \(consumable 2, vehicle 1, spawned 1, cleared 1\)/);
    for (const t of ['Book', 'Sim', 'Cupboard', 'ShoppingCart', 'FishingSpot', 'Dishwasher', 'Chair', '']) assert.equal(goneKind(t), undefined, t);
    const loose = run(b, new Map([...at(5, ids), ...at(9, ['2'])])); assert.equal(loose[0].status, 'pass'); assert.match(loose[1].why, /moved Book 2 @5,0,1 to @9,0,1/);
    const fixed = run(b, new Map([...at(5, ids), ...at(9, ['1'])])); assert.equal(fixed[0].status, 'fail'); assert.match(fixed[0].why, /moved BookshelfModern 1 @5,0,1 to @9,0,1/);
    const gone = run([o('7', 'Book'), o('100', 'Chair')], at(3, ['7', '100']).set('100', { x: 5, y: 0, z: 1 }));
    assert.equal(gone[0].why.split(' @5,0,1').length, 13, 'all 12 missing, each with its position');
    assert.match(gone[1].why, /gone Book 2 @5,0,1, new Book 7 @3,0,1/); assert.equal(gone[1].status, 'fail');
    let asked = ''; const read = await readPos(async (_c, a: any) => { asked = a.path; return { ok: true, result: { x: 1, y: 2, z: 3 } }; }, [o('4', 'Chair')], 1, () => 0);
    assert.equal(asked, '@obj:4.Position'); assert.deepEqual(read.get('4'), { x: 1, y: 2, z: 3 }); }
  { // lot out at trip start: clouded right before the trip, else hollow; paged in with equal census before the travel save
    const L = '0x6C11001BA64BDAF0', state = (c: number) => ({ ag: async () => ({ ok: true, result: `recloud: instate lot=${L} clouded=${c} sliced=1` }) });
    assert.equal((await tripLotOut(state(1), L)).status, 'pass');
    const no = await tripLotOut(state(0), L); assert.equal(no.status, 'fail'); assert.match(no.why, /^hollow repro: /);
    const out = `ts3fixes: recloud out lot=${L} objects=4 \n`, born = `clouded: born pagein-native lot=${L} rc=0 objects=4 vanilla=4 \n`, i = `ts3fixes: recloud in lot=${L} census=equal objects=4/4 \n`, S = 'save: start #2, travel 1\n';
    const w = (by: string) => `ts3fixes: recloud in-why lot=${L} why=${by}\n`;
    const ok = tripPageIn(out + born + w('save') + i + S, out.length, L); assert.equal(ok.status, 'pass'); assert.match(ok.why, /^loaded by save; /);
    assert.equal(tripPageIn(out + born + w('savecomplete') + i + S, out.length, L).status, 'pass', 'the save barrier');
    assert.match(readFileSync(import.meta.filename, 'utf8'), /checks\.push\(paged\);\s+if \(paged\.why\.startsWith\('hollow repro: '\)\) return \{ fixes, saves, checks \};/, 'a hollow trip page-in ends the case');
    for (const by of [w('must-load: a Sim refers to the lot'), '']) { const r = tripPageIn(out + born + by + i + S, out.length, L); assert.equal(r.status, 'fail'); assert.match(r.why, /^hollow repro: (loaded by other|no )/); }
    for (const bad of [out + S, out + S + born + i, out + born + i]) assert.equal(tripPageIn(bad, out.length, L).status, 'fail', bad);
    const rows: Check[] = [];
    await reCloud('travel-home', async () => 'FAIL: hollow repro: recloud-first: household', rows);
    assert.deepEqual(rows.map(c => [c.name, c.status]), [['travel-home clouded lot', 'skip']]);
    await assert.rejects(reCloud('travel-home', async () => 'FAIL: recloud-first: job still running after 600 s: x', rows), /job still running/);
  }
  { const L = '0x08F3005501B73BF0', o = (id: string, type = 'Chair') => ({ id, type }), rock = 'Sims3.Gameplay.Objects.SpaceRock';
    const cl = (n: number, l = L) => `cloudedborn: spawngate cleared ${n} oneshot 0 native-drop=${n} lot=${l} via=recloud kept=0 hh=0 sum=${n}\n`;
    const il = (ids: string, total = ids.split(',').length, round = 1) => `cloudedborn: spawngate ids lot=${L} round=${round} total=${total} ids=${ids}\n`;
    assert.deepEqual(clearedOn(cl(1) + il('2') + cl(1) + il('3', 1, 2) + cl(9, '0x0000000000000001'), L), { sum: 2, via: ['recloud'], ids: ['2', '3'], cut: '' });
    const b = [o('1'), o('2'), o('3'), o('4', rock)], two = clearedOn(cl(2) + il('2,3'), L), run = (after: LotObj[]) => lotObjectCheck(L, b, after, false, two);
    assert.equal(run([b[0], b[3]]).status, 'pass'); assert.match(run([b[0], b[3]]).why, /2 missing accepted: ids logged by spawngate via=recloud/);
    assert.equal(run([b[3]]).status, 'fail', 'one more than listed');
    assert.match(run([b[1], b[3]]).why, /missing Chair 1/, 'same count as listed, an unlisted id gone'); assert.equal(run([b[1], b[3]]).status, 'fail');
    const cut = clearedOn(cl(2) + il('2', 2), L);
    assert.match(lotObjectCheck(L, b, b, false, cut).why, /cleared list cut: round 1 has 1 of 2 ids/); assert.equal(lotObjectCheck(L, b, b, false, cut).status, 'fail');
    assert.match(clearedOn(cl(2), L).cut, /1 clears, 0 id lists/);
    assert.match(clearedOn(cl(2) + il('2', 1), L).cut, /1 ids for 2 cleared/, 'a short list with a matching total=');
    { const rows = [o('1'), o('2', 'X.Gem'), o('9', 'AshPile')], run = (after: LotObj[]) => loadedLotChecks('t', L, rows, after, ['9']).map(c => c.status).join();
      assert.equal(run(rows), 'pass,pass,pass');
      assert.equal(run([rows[0], o('7', 'X.Gem'), rows[2]]), 'pass,pass,pass', 'a new id of the same class');
      assert.equal(run([rows[0], rows[2]]), 'pass,pass,fail', 'a gem lost');
      assert.equal(run([rows[0], rows[1]]), 'fail,fail,pass', 'the AshPile lost'); }
    assert.match(clearedOn('ts3fixes: cloudedborn lines capped at 400\n', L).cut, /capped/);
    assert.equal(lotObjectCheck(L, b, [b[0], b[3]], false, clearedOn(cl(2).replace('via=recloud', 'via=born') + il('8,9'), L)).status, 'fail', 'born clear of other ids');
    assert.match(lotObjectCheck(L, [...b, o('6', 'Seed')], b).why, /1 moving-type objects gone, not judged: Seed 6/);
    assert.match(run([b[0], b[1], b[2]]).why, /missing .*SpaceRock 4/);
    assert.equal(lotObjectCheck(L, [o('1'), o('5', 'X.MetalRock')], [o('1')], false, two).status, 'fail', 'a rock filtered as moving');
    const begun = 'recloud begun recloud\n', commit = `recloud-commit: lot=${L} ms\n`, no = `recloud refused lot=${L}: household\n`, inn = `recloud in lot=${L} census=equal objects=1/1\n`;
    const st = (x: string) => clearOrderCheck(x).status;
    assert.match(clearOrderCheck(begun + cl(1) + commit).why, /inside an attempt: cloudedborn: spawngate cleared 1 /);
    assert.equal(st(begun + cl(1) + no), 'fail'); assert.equal(st(begun + no + cl(1)), 'fail'); assert.equal(st(begun + commit + cl(1) + inn), 'fail');
    assert.equal(st(begun + commit + inn + cl(1)), 'pass'); assert.equal(st(cl(1) + begun + cl(1, '0x0000000000000001') + commit + inn), 'pass'); assert.equal(st(begun + commit + cl(0) + inn), 'pass');
    const p: { lotFail?: string } = {};
    assert.equal(carryLotFail(p, false, run([b[3]]))[0].status, 'fail');
    assert.equal(carryLotFail(p, true)[0].status, 'fail', 'ON fail then OFF pass');
    carryLotFail(p, false, run(b)); assert.deepEqual(carryLotFail(p, true), []); }
  { const L = '0x08F3005501B73BF0', ops: string[] = [];
    const io = (answer: string): FreeIO => ({ now: () => 0, sleep: async () => {}, out: () => {}, log: () => '', ag: async (_c, a: any) => {
      if (a.args[0] !== 'recloud-poll') { ops.push(a.args[0]); return { ok: true, result: 'recloud: begun recloud' }; }
      return { ok: true, result: answer }; } });
    assert.match(await recloudFirst(io(`recloud: recloud out lot=${L} objects=4 `), undefined, undefined, undefined, undefined, L), /^recloud-first: PASS /);
    assert.match(await recloudFirst(io(`recloud: REFUSED lot ${L} not found`), undefined, undefined, undefined, undefined, L), /^FAIL: .*chosen lot 0x08F3005501B73BF0 not clouded/);
    assert.match(await recloudFirst(io('recloud: recloud out lot=0x0000000000000001 objects=4 '), undefined, undefined, undefined, undefined, L), /^FAIL: /, 'another lot');
    assert.deepEqual(ops, Array(3).fill(`recloud:${L}`)); }
  { const L = '0x00000000000000AA', at = { x: 1, y: 0, z: 1 }, o = (id: string, type = 'Chair', pos?: typeof at) => ({ id, type, pos });
    const a = [o('1'), o('2', 'AshPile', at), o('3', 'GemRock', at), o('4', 'MetalRock'), o('5', 'Gem')], seeded = ['2', '3'];
    const v = (b: SeedObj[], was: SeedObj[] = a) => refusedUnchanged(was, b, seeded);
    assert.match(v(a), /^refuse-first: PASS /);
    assert.match(v(a.filter(r => r.id !== '2')), /^FAIL: refuse-first: .*missing AshPile 2/, 'the old behaviour: B lacks the AshPile');
    assert.match(v(a.filter(r => r.id !== '3')), /missing GemRock 3/);
    assert.match(v(a.filter(r => r.id !== '4')), /missing MetalRock 4/);
    assert.match(v(a.filter(r => r.id !== '5')), /^FAIL: refuse-first: .*missing Gem 5/, 'an unseeded moving object is still a loss after a refusal');
    assert.match(v(a, [...a, o('7', 'Seed')]), /missing Seed 7/);
    assert.match(refusedUnchanged(a.map(r => r.id === '5' ? o('5', 'Gem', at) : r), a.filter(r => r.id !== '5'), ['5']), /missing Gem 5/);
    assert.match(v(a.map(r => r.id === '2' ? o('2', 'AshPile', { ...at, x: 2 }) : r)), /moved AshPile 2/);
    assert.match(v([...a, o('9')]), /extra Chair 9/);
    assert.match(v(a, a.filter(r => r.id !== '2')), /hollow repro: .*no AshPile/);
    assert.match(v(a, a.map(r => r.id === '2' ? o('2', 'AshPile') : r)), /hollow repro: .*no position/);
    assert.equal(ashCheck(['2'], [o('1')]).status, 'pass');
    assert.equal(ashCheck(['2'], a).status, 'fail');
    assert.equal(ashCheck([], []).status, 'fail');
    const fake = (p: { seed?: string; poll?: string; hold?: boolean; after?: SeedObj[]; log?: string; saved?: boolean; busy?: number; first?: string[] }) => {
      let saved = false, t = 0, seededNow = false, busy = p.busy ?? 0;
      return refuseFirst({ sleep: async () => {}, now: () => t += 1000, out: () => {}, log: () => p.log ?? '', ag: async (cmd: string, args: any, timeoutS?: number) => {
        if (cmd === 'list_lots') return { result: [{ id: '170' }] };
        if (cmd === 'list_objects') return { result: !seededNow ? [o('1')] : saved && p.after ? p.after : [o('1'), o('2', 'AshPile')] };
        if (cmd === 'object_details') return { result: { position: at } };
        if (cmd !== 'reflect_call') return { ok: true };
        const op = args.args[0];
        if (op === 'seed') { assert.equal(timeoutS, 120); seededNow = true; return { result: p.seed ?? `cloudedborn: spawngate check seed ok lot=${L} spawns=1 oneshot=1 spawner=S` }; }
        if (op === 'recloud-askhold') assert.equal(busy, 0, 'no hold asked while another job runs');
        if (op === 'recloud-poll' && busy) { busy--; return { result: 'recloud: running recloud:0x1 (waits: paused)' }; }
        if (op === 'recloud-askstate') return { result: `recloud: askstate armed=0 state=${p.hold === false ? 'none' : 'holding'}` };
        if (op === 'recloud-poll') return { result: p.poll ?? 'recloud: REFUSED frozen lot cancelled (save)' };
        return { result: (op.startsWith('recloud:') && p.first?.shift()) || 'recloud: begun x' };
      } }, async () => { saved = true; return p.saved ?? true; });
    };
    const flight = `recloud: recloud refused lot=${L}: page-in check in flight`, held = `recloud: recloud refused lot=${L}: objects not started (ensure held)`;
    assert.match((await fake({ first: [flight] })).v, /^refuse-first: PASS /, 'a passing refusal before the hold is asked again');
    assert.match((await fake({ first: [flight, held], hold: false })).v, /hollow repro: .*page-in check in flight \| .*ensure held/, 'every refusal is named');
    let asked = 0;
    const retry = async (fails: number, why = 'cloudedborn: spawngate check seed FAIL no community lot with a spawner that RecloudDecide accepts') => {
      asked = 0; const speeds: string[] = [];
      const r = await refuseFirst({ sleep: async () => {}, now: (() => { let t = 0; return () => t += 1_000_000; })(), out: () => {}, log: () => '', ag: async (cmd: string, args: any) => {
        if (cmd === 'set_speed') speeds.push(args.speed);
        if (cmd === 'list_lots' || cmd === 'list_objects') return { result: [] };
        if (cmd !== 'reflect_call' || args.args[0] !== 'seed') return { result: 'recloud: recloud refused' };
        return { result: ++asked > fails ? `cloudedborn: spawngate check seed ok lot=${L} spawns=1 oneshot=1 spawner=S` : why };
      } }, async () => true);
      return { r, speeds };
    };
    const late = await retry(2); assert.equal(asked, 3); assert.equal(late.r.lot, L); assert.deepEqual(late.speeds.slice(0, 4), ['ultra', 'normal', 'ultra', 'normal']);
    assert.match((await retry(99)).r.v, new RegExp(`hollow repro: .*seed, ${SEED_TRIES} tries: .*no community lot`)); assert.equal(asked, SEED_TRIES);
    await retry(99, 'no answer'); assert.equal(asked, 1, 'a call with no reply is not repeated');
    assert.equal(setupRepro('x', (_f, a) => { assert.deepEqual(a.slice(1), ['run', 'x', '--no-load']); }), '');
    assert.match(setupRepro('x', () => { throw Object.assign(new Error('boom'), { status: 1 }); }), /^FAIL: hollow repro: setup repro x failed \(exit 1\)/);
    const bird: Check = { name: 'clouded lot objects', status: 'fail', why: 'lot x: 1 differences: missing MinorPetBirdLarge 9' };
    assert.equal(knownDiffRow(KNOWN_DIFF_LOT, bird)[0].status, 'info');
    assert.deepEqual(knownDiffRow(L, bird), []);
    assert.deepEqual(knownDiffRow(KNOWN_DIFF_LOT, { ...bird, status: 'pass' }), []);
    const ok = await fake({});
    assert.match(ok.v, /^refuse-first: PASS /);
    assert.deepEqual([ok.lot, ok.ash], [L, ['2']]);
    assert.match((await fake({ busy: 3 })).v, /^refuse-first: PASS /);
    assert.match((await fake({ after: [o('1')] })).v, /^FAIL: refuse-first: .*missing AshPile 2/);
    assert.match((await fake({ seed: 'cloudedborn: spawngate check seed FAIL no community lot' })).v, /hollow repro: .*seed, 1 tries: .*no community lot/);
    assert.match((await fake({ hold: false, poll: `recloud: recloud refused lot=${L}: a role refers to the lot` })).v, /hollow repro: .*before the old clear point/);
    assert.match((await fake({ hold: false, poll: `recloud: recloud out lot=${L} objects=2 ` })).v, /hollow repro: .*before the old clear point/);
    assert.match((await fake({ poll: 'recloud: idle' })).v, /hollow repro: .*no refusal line/);
    // two lots: the seeded one (L) is refused for a task, the AshPile moves to the next one
    const L2 = '0x00000000000000BB';
    const two = async (p: { moved?: string; second?: string; first?: string; bare?: boolean; gone?: boolean; seed?: string; stuck?: boolean }) => {
      const S = p.seed ?? L; let on = S, spawnOn = S, asked = ''; const out: string[] = [];
      const r = await refuseFirst({ sleep: async () => {}, now: (() => { let t = 0; return () => t += 1000; })(), out: l => out.push(l), log: () => '', ag: async (cmd: string, args: any) => {
        if (cmd === 'list_lots') return { result: [{ id: '170' }, { id: '187' }] };
        if (cmd === 'list_objects') { const l = BigInt(args.lot) === BigInt(S) ? S : L2; const gem = l === L2 && !p.bare && !(p.gone && asked) ? [o('3', 'Gem')] : []; return { result: [o('1'), ...gem, ...(l === on && asked ? [o('2', 'AshPile')] : []), ...(p.seed && l === spawnOn && asked ? [o('4', 'Gem')] : [])] }; }
        if (cmd === 'move_object') { if (args.target === '4') { if (p.stuck) return { error: 'no free spot found there' }; spawnOn = L2; } else if (!p.moved) on = L2; return { result: { lot: String(BigInt(p.moved ?? L2)) } }; }
        if (cmd === 'object_details') return { result: { position: at, type: 'T' } };
        if (cmd !== 'reflect_call') return { ok: true };
        const op = args.args[0];
        if (op === 'seed') { asked = 'seed'; return { result: `cloudedborn: spawngate check seed ok lot=${S} spawns=1 oneshot=1 spawner=S` }; }
        if (op.startsWith('recloud:')) { asked = op.slice(8); return { result: asked === S && !p.seed ? p.first ?? `recloud: recloud refused lot=${L}: object X (id 9) runs a script task the save would end` : p.second ?? 'recloud: begun x' }; }
        if (op === 'recloud-askstate') return { result: 'recloud: askstate armed=0 state=holding' };
        return { result: 'recloud: REFUSED frozen lot cancelled (save)' };
      } }, async () => true);
      return { ...r, out: out.join('\n') };
    };
    const next = await two({});
    assert.match(next.v, /^refuse-first: PASS /); assert.deepEqual([next.lot, next.ash], [L2, ['2']]);
    assert.match(next.out, /task object 9 on lot .*"type":"T"/);
    const bare = await two({ bare: true });
    assert.match(bare.v, /hollow repro: .*every lot tried: /, 'a next lot without a spawned object is not tried'); assert.equal(bare.lot, L);
    assert.match((await two({ gone: true })).v, /hollow repro: .*no spawned object on lot /);
    assert.equal(wrongSave({ load_file: 'C:\\Saves\\Matrix-A-refuse-1.sims3' }, 'Matrix-A-refuse-1'), '');
    assert.match(wrongSave({ load_file: 'C:/Saves/Other.sims3' }, 'Matrix-A-refuse-1'), /^loaded Other, expected /);
    for (const none of [undefined, {}, { load_file: null }, { load_file: '', save_name: 'Matrix-A-refuse-1' }]) assert.match(wrongSave(none, 'Matrix-A-refuse-1'), /^hollow repro: .*no load_file/);
    // a lot deferred by the load is brought in before it is listed; one that stays out, or lost its spawns to the born mark, is hollow
    { const A = '0x0000000000000001', ops: string[] = []; let t = 0, comes = true, inn = false, half = false, log = '', list: any = [{ id: 7, type: 'X.Chair' }];
      const io = { now: () => t, sleep: async (ms: number) => { t += ms; }, out: () => {}, log: () => log, ag: async (cmd: string, a: any) => {
        if (cmd === 'set_speed') { ops.push(a.speed); return { ok: true }; }
        if (cmd === 'list_objects') { ops.push('list'); return { ok: true, result: list }; }
        const op = a.args[0].split(':')[0]; ops.push(op);
        if (op === 'recloud-in') { inn = comes; return { ok: true, result: 'recloud: in asked 1 started 1' }; }
        return { ok: true, result: `recloud: instate lot=${A} clouded=${inn || half ? 0 : 1} sliced=1 queued=0 flight=0 queue=0 loading=${half ? 1 : 0} check=none checks=0` }; } };
      assert.deepEqual(await lotRows(io, A, true), { rows: [{ id: '7', type: 'X.Chair' }] });
      assert.deepEqual(ops, ['recloud-instate', 'normal', 'recloud-in', 'recloud-instate', 'pause', 'list']);
      ops.length = 0; await lotRows(io, A, true); assert.deepEqual(ops, ['recloud-instate', 'list'], 'a lot that is in: the game stays paused');
      log = `ts3fixes: spawngate cleared 2 oneshot 1 native-drop=3 lot=${A} via=born kept=0 hh=0 sum=3 \n`;
      assert.match((await lotRows(io, A, true)).hollow!, /^hollow repro: .*cleared 3 spawned objects .*via=born/); assert.ok((await lotRows(io, A, false)).rows);
      log = ''; list = undefined; assert.match((await lotRows(io, A, true)).hollow!, /^hollow repro: .*no list/);
      ops.length = 0; inn = comes = false; assert.match((await lotRows(io, A, true)).hollow!, /^hollow repro: .*did not come in .*clouded=1/); assert.ok(!ops.includes('list'));
      half = true; assert.match((await lotRows(io, A, true)).hollow!, /did not come in .*loading=1/, 'clouded=0 alone is not in'); }
    const known = await two({ seed: KNOWN_DIFF_LOT });
    assert.match(known.v, /^refuse-first: PASS /, 'a seed on the known-difference lot: AshPile and spawn move on'); assert.equal(known.lot, L2);
    assert.match((await two({ seed: KNOWN_DIFF_LOT, stuck: true })).v, /hollow repro: .*every lot tried/, 'a spawn that cannot move: no lot is refused without it');
    assert.match((await two({ moved: L })).v, /hollow repro: .*every lot tried: .*runs a script task/);
    assert.match((await two({ second: `recloud: recloud refused lot=${L2}: home` })).v, /every lot tried: .*script task.* \| .*: home$/);
    const out = await two({ first: `recloud: recloud out lot=${L} objects=2 ` });
    assert.match(out.v, /hollow repro: .*recloud out/); assert.equal(out.lot, L);
    assert.match((await fake({ saved: false })).v, /hollow repro: .*save failed/);
    assert.match((await fake({ log: `spawngate cleared 1 oneshot 0 native-drop=1 lot=${L} via=recloud kept=0 hh=0 sum=1` })).v, /^FAIL: refuse-first: .*without a page-in/); }
  { const game = async (title: string, buttons = ['OK'], at = 'pending_dialogs') => { // --new-game: what gets a click
      let t = 0; const clicks: string[] = [], cmds: string[] = []; let shown = '';
      const e = await newGame('X.world', { now: () => t, sleep: async ms => { t += ms; }, log: () => {}, ag: async (c, a: any) => {
        cmds.push(c);
        if (c === 'load_world') shown = 'load';
        if (c === 'auto_dialog') clicks.push(shown === 'load' ? title : 'Mod Scripts Found');
        if (c === 'dialog_expect') assert.ok(!a.accept && !a.accept_all, 'nothing in the game may accept a dialog');
        if (c === at) return { result: shown !== 'load' ? { open: true, dialog: { text: ['Mod Scripts Found'], buttons: ['OK'] } }
          : { open: !clicks.includes(title), dialog: { text: [title], buttons } } };
        return { result: { controller: true, model_ready: true, live: true, target_active: true } };
      } });
      return { e, clicks, cmds };
    };
    const no = await game('Delete save?');
    assert.equal(no.e, 'unknown dialog "Delete save?" (buttons OK), not answered');
    assert.deepEqual(no.clicks, ['Mod Scripts Found'], 'an unknown dialog gets no click');
    assert.ok(!no.cmds.includes('picker_play'), 'and the job stops there');
    const yes = await game('Check Out Your Smart Phone!');
    assert.equal(yes.e, null);
    assert.deepEqual(yes.clicks, ['Mod Scripts Found', 'Check Out Your Smart Phone!'], 'a listed dialog is clicked once');
    const loading = await game('Loading...', []);
    assert.equal(loading.e, null, 'no buttons: not an unknown dialog');
    assert.deepEqual(loading.clicks, ['Mod Scripts Found'], 'no buttons: nothing to click');
    const stuck = async (ms: number, reply: object) => { let t = 0; return newGame('X.world', { now: () => t, sleep: async d => { t += d; }, log: () => {}, ag: async c => { if (c === 'pending_dialogs') t += ms; return c === 'pending_dialogs' ? reply : { result: {} }; } }); };
    assert.equal(await stuck(0, { ok: false, error: 'timeout' }), 'no main menu (no answer from pending_dialogs: timeout)');
    assert.equal(await stuck(400_000, { ok: true, result: { open: false } }), 'no main menu (late answer: pending_dialogs took 400 s)');
    let t = 0; const seen: string[] = [];
    assert.match((await newGame('X.world', { now: () => t, sleep: async ms => { t += ms; }, log: () => {}, ag: async c => { seen.push(c); return { result: { open: true, dialog: { text: ['Delete save?'], buttons: ['Yes'] } } }; } }))!, /^unknown dialog "Delete save\?"/, 'at the menu too');
    assert.ok(!seen.includes('auto_dialog') && !seen.includes('load_world'), 'unknown menu dialog: no click, no load');
    assert.ok(yes.cmds.indexOf('autopilot') === 0, 'autopilot dialogs off before anything else');
    const src = readFileSync(import.meta.filename, 'utf8');
    assert.ok(!/ag\('autopilot'[^)]*dialogs: true/.test(src), 'no step turns autopilot dialogs back on in a --new-game job');
    assert.match(src, /async function dialogs\(accept = false\) \{ if \(strict\) return newGameDialogs\(\);/, 'late dialogs go through the title check');
    assert.match(src, /if \(newGameBad\) record\(/, 'an unlisted dialog fails the job');
    const late: string[] = [];
    assert.match((await answerListed({ log: () => {}, ag: async c => { late.push(c); return { result: { open: true, dialog: { text: ['Delete save?'], buttons: ['Yes'] } } }; } })).bad, /"Delete save\?"/);
    assert.deepEqual(late, ['pending_dialogs'], 'late unknown dialog: read, not clicked');
    const sent: any[] = [];
    const swap = await answerListed({ log: () => {}, ag: async (c, a) => c === 'pending_dialogs' ? { result: { open: true, dialog: { text: ['Mod Scripts Found'], buttons: ['OK'] } } }
      : (sent.push(a), { result: { open: true, title: 'Delete save?', clicked: '#1 ok (only button)' } }) });
    assert.deepEqual(sent, [{ rules: false }], 'the click never asks to accept');
    assert.match(swap.bad, /^unknown dialog "Delete save\?" replaced "Mod Scripts Found"/, 'a swapped dialog fails the job by name');
    assert.match(readFileSync(join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'Handlers', 'ControlHandlers.cs'), 'utf8'), /Register\("pending_dialogs"[\s\S]*d\["text"\] = texts;[\s\S]*d\["buttons"\] = buttons;/, 'the fields newGame reads');
    // the reload case's two loads of a --new-game job (queue.ts): the same title check, every other job as before
    assert.deepEqual(strictArgs(['--cases', 'reload', '--new-game', 'X.world']), ['--strict-dialogs']);
    assert.deepEqual(strictArgs(['--cases', 'reload']), []);
    const q = readFileSync(join(ROOT, 'tools', 'harness', 'queue.ts'), 'utf8'), c = readFileSync(join(ROOT, 'tools', 'harness', 'cycle.ts'), 'utf8');
    assert.match(q, /H\('cycle\.ts'\), '--save', saveFile\(name\), \.\.\.strictArgs\(j\.run\.matrix\)/, 'reload load');
    assert.match(q, /'--reload-check', [^\n]*\.\.\.strictArgs\(j\.run\.matrix\)\]/, 'reload check');
    assert.equal(c.match(/agent\('auto_dialog'/g)!.length, c.match(/(strict \?|else \{|^ {8})[^\n]*agent\('auto_dialog'/gm)!.length, 'no auto_dialog of a strict load skips the title check');
    assert.match(c, /dialogs: !strict \}/, 'autopilot dialogs off in a strict load');
    assert.match(src, /if \(strict\) \{ const r = await answerListed[^\n]*'only listed dialogs'/, 'reload check names a waiting dialog');
  }
  // simHome, simCheck: a tourist EA packed is not a lost Sim
  {
    const home = (sim: any, mini: any) => simHome(async c => c === 'sim_details' ? sim : mini, '0x2');
    const none = { ok: false, error: 'no sim with id 2' }, at = (h: string) => ({ sim: '0x2', home: h }) as PlacedCensus;
    assert.equal(await home({ ok: true, result: { household: 'A1' } }, none), 'A1');
    assert.equal(await home(none, { ok: true, result: '<MiniSimDescription>' }), PACKED);
    assert.equal(await home(none, { ok: true, result: null }), '', 'no record');
    assert.equal(await home(none, none), '', 'the mini record could not be read');
    for (const [before, after, want] of [['A1', 'A1', 'pass'], ['A1', 'B2', 'fail'], ['A1', '', 'fail'], [PACKED, PACKED, 'pass'], [PACKED, 'A1', 'pass'], [PACKED, '', 'fail']] as const)
      assert.equal(simCheck(at(before), after).status, want, `${before} -> ${after}`);
  }
  // placeOther: a fake agent; `bad` overrides one answer
  {
    const L = '7786000000000000000', fake = (bad: Record<string, any> = {}) => async (c: string, a?: any) => {
      const key = c === 'list_sims' ? a.scope : a?.path?.replace(/^Ts3Fixes\.Fixes\.|^Sims3\.\S*?(?=AllLots|CameraController)/, '') ?? c;
      if (key in bad) return bad[key];
      const ok = (result: any) => ({ ok: true, result });
      if (key === 'os_role') return ok({ id: '2', name: 'Ann Lee', lot: BigInt(L).toString(16).toUpperCase() });
      if (key === 'household') return ok([{ id: '1', object_id: '11', in_world: true, name: 'Me' }]);
      if (key === 'world') return ok([{ id: '1', object_id: '11', in_world: true, selectable: true, age: 'Adult' }, { id: '2', object_id: '22', in_world: true, age: 'Adult', name: 'Ann Lee' }]);
      if (key === 'list_lots') return ok([{ id: L }]);
      if (key === 'AllLots[0].LotId' || key === '@obj:22.LotCurrent.LotId') return ok(Number(L));
      if (/^AllLots\[\d+\]\.LotId$/.test(key)) return { ok: false, error: 'index out of range' };
      if (key === 'AllLots[0].Position' || key === '@obj:22.Position') return ok({ x: 1000, z: 1000 });
      if (/CameraController/.test(key)) return ok({ x: 0, z: 0 });
      if (key === 'CbIndex') return ok(-1);
      if (key === 'RcPickOk') return ok(true);
      if (key === 'OtherSimsCheck') return ok('other-sims-check: ask 2 | Ann Lee staff leave role Bartender');
      if (key === 'RtOutM' || key === 'CldDist') return ok(300);
      if (key === 'RtCamM') return ok(200);
      return ok(false);
    };
    const yes = { ok: true, result: true }, hol = /^FAIL: hollow repro: other-place: /;
    assert.match(await placeOther(fake()), /^other-place: PASS Ann Lee id=0x2 on lot=0x6C0D/);
    assert.match(await placeOther(fake({ CqHousehold: yes })), /after the move Ann Lee is household or unknown scope/, 'household Sim, or unknown scope: CqHousehold answers true');
    assert.match(await placeOther(fake({ CqHousehold: { ok: false, error: 'threw' } })), hol, 'unknown scope');
    for (const bad of [{ CbIndex: { ok: true, result: 0 } }, { RcPickOk: { ok: true, result: false } }, { RcIsOut: yes }, { PlHeld: yes }, { FarLotExempt: yes }, { RtSeen: yes }, { OsDeathPass: yes },
      { CldDist: { ok: true, result: 10 } }, { 'CameraController.GetTarget': { ok: true, result: { x: 1000, z: 1000 } } }]) assert.match(await placeOther(fake(bad)), /other-place: no loaded lot/, Object.keys(bad)[0]);
    assert.match(await placeOther(fake(), `0x${BigInt(L).toString(16).toUpperCase()}`), /no loaded lot/, 'recloud-first lot');
    for (const k of ['household', 'world', 'list_lots', 'RtOutM', 'RtSeen', 'os_role', '@obj:22.LotCurrent.LotId', '@obj:22.Position'])
      assert.match(await placeOther(fake({ [k]: { ok: false, error: 'x' } })), hol, `no answer: ${k}`);
    assert.match(await placeOther(fake({ '@obj:22.LotCurrent.LotId': { ok: true, result: 5 } })), /not on the target lot/);
    assert.match(await placeOther(fake({ RtSeen: { ok: false, result: false, error: 'x' } })), /no answer from reflect_call/, 'a failed call with a value is no answer');
    assert.match(await placeOther(fake({ '@obj:22.Position': { ok: true, result: { x: 0, z: 0 } } })), /after the move: camera near/);
    assert.match(await placeOther(fake({ os_role: { ok: true, result: { id: '2', name: 'Ann Lee', lot: '5' } } })), /os_role put Ann Lee on lot=5, not the target lot/);
    const lines: string[] = [], roles: string[] = [];
    const agent = fake(), two = async (c: string, a?: any) => c === 'os_role' ? (roles.push(a.role), a.role === 'staff' ? { ok: false, error: 'hollow: os_role: no Sim for staff' } : agent(c, a)) : agent(c, a);
    assert.match(await placeOther(two, undefined, [], l => lines.push(l)), /^other-place: PASS Ann Lee/, 'no staff Sim: a tourist');
    assert.deepEqual(roles, ['staff', 'tourist']); assert.match(lines.join(), /refused role staff: .*no Sim for staff/);
    assert.match(await placeOther(fake({ OtherSimsCheck: { ok: true, result: 'other-sims-check: ask 2 | Ann Lee staff hold role Bartender: carries items' } })), /does not let it leave.*carries items/);
    // the hold list: a fake game that keeps the value
    const game = (start: string, stuck = false) => {
      const g = { v: start, ag: async (c: string, a?: any) => { if (c === 'reflect_set' && !stuck) g.v = a.value; return { ok: true, result: g.v }; } };
      return g;
    };
    const quiet = () => {}, none = { once: () => {}, exit: () => {} };
    const g = game('genie,tourist,staff,staff.rolehours,homeless'), h = await holdWithoutTourist(g.ag, quiet, none);
    assert.equal(h.fail, ''); assert.equal(g.v, 'genie,staff.rolehours,homeless', 'the list without tourist and staff');
    assert.match(await placeOther(fake({ os_role: { ok: false, error: 'hollow' } })), hol);
    assert.equal(await h.restore(), true); assert.equal(g.v, 'genie,tourist,staff,staff.rolehours,homeless', 'restore after a failed placeOther');
    let crash: any, code = 0; const c = game('a,tourist');
    await holdWithoutTourist(c.ag, quiet, { once: (_e: any, f: any) => { crash = f; }, exit: (n: number) => { code = n; } });
    const say = console.error; console.error = quiet;
    try { await crash(new Error('x')); } finally { console.error = say; }
    assert.equal(c.v, 'a,tourist', 'restore after an uncaught error'); assert.equal(code, 1);
    assert.match((await holdWithoutTourist(game('a,tourist', true).ag, quiet, none)).fail, /not read back/);
    let writes = 0; assert.match((await holdWithoutTourist(async cmd => { if (cmd === 'reflect_set') writes++; return { ok: false }; }, quiet, none)).fail, /not read/); assert.equal(writes, 0);
  }
  { // a lot that came back before the save is HOLLOW with its id and reason, never PASS
    const H = '0x00000000000000AB', game = (out: string, instate = 'recloud: instate lot=0xAB clouded=1 queued=0 loading=0') => async (_c: string, a?: any) => ({ ok: true, result: /RcIsOut$/.test(a.path) ? out : instate });
    await assertOut(game('True'), [H], 's');
    for (const g of [game('False'), game('True', 'recloud: instate lot=0xAB clouded=1 queued=1 loading=0')])
      await assert.rejects(assertOut(g, [H], 's'), /hollow repro: save s: lot 0x00000000000000AB not out: (paged in again|page-in waiting)/);
    await assert.rejects(assertOut(game('True', 'recloud: instate lot=0xAB clouded=0 sliced=1 queued=0 flight=0 queue=0 loading=0 check=passes=1'), [H], 's'), /lot 0x00000000000000AB not out: loaded, check waiting/);
    const centre = { x: 500, y: 10, z: 1500 };
    assert.ok(farPoses(centre).every(p => clearOfLot(centre, p.pos, p.target)));
    assert.ok(!clearOfLot(centre, { x: 500 + 456, y: 10, z: 1500 }));
    // all lots out: the clock is never started before a save; a lot that is back runs it and is re-clouded
    for (const [out, speeds, clouds] of [['True', [], []], ['False', ['normal', 'pause'], [H]]] as const) {
      const set: string[] = [], done: string[] = [], g = game(out);
      await recloudBack(async (c, a) => c === 'set_speed' ? (set.push(a.speed), { ok: true }) : c === 'time' ? { ok: true, result: { speed: 'Pause' } } : g(c, a),
        [H], async h => { done.push(h); }, async () => {});
      assert.deepEqual([set, done], [speeds, clouds]);
    }
    const line = `ts3fixes: recloud save page-in lot=${H} objects=97 ms=1.0`;
    assertPagedIn(line, [H], 's');
    assertPagedIn(`ts3fixes: recloud save paged lot=${H} page=134 beside=0 saved=134\n${line.replace('=97', '=0')} rc-fail`, [H], 's');
    for (const [l, lots] of [['', [H]], [line.replace('=97', '=0'), [H]], [`ts3fixes: recloud save paged lot=${H} page=0 beside=0 saved=0`, [H]], [line, [H, '0x00000000000000CD']]] as const)
      assert.throws(() => assertPagedIn(l, [...lots], 's'), /hollow repro: save s: no "recloud save page-in" with objects for lot 0x/);
  }
  console.log('self-check ok');
  process.exit(0);
}

// ---------------------------------------------------------------- game access

let deadline = Infinity; // per case; every wait checks it
async function get(path: string, timeoutMs = 30000): Promise<any> {
  return (await fetch(`${base}/${path}`, { signal: AbortSignal.timeout(timeoutMs) })).json();
}
async function ag(cmd: string, args?: object, timeoutS = 8): Promise<any> {
  const q = new URLSearchParams({ cmd, timeout: String(timeoutS * 1000) });
  if (args) q.set('args', JSON.stringify(args));
  try { return await get(`agent?${q}`, Math.max(20000, timeoutS * 1000 + 5000)); } catch (e) { return { ok: false, error: String(e) }; }
}
// guard: fail-fast check (game-alive.ts stallGuard or a wait's own), run outside check() so its verdict is not swallowed.
// Default: progress checked every 30 s, two misses fail, instead of only the case timeout (docs/236 #18).
async function until(what: string, limitS: number, check: () => Promise<boolean>, everyMs = 500, guard: () => Promise<string> = stallGuard(what, { port: Number(values.port) })): Promise<number> {
  const t0 = Date.now();
  while (!(await check().catch(() => false))) {
    if (Date.now() - t0 > limitS * 1000) throw new Error(`${what}: not reached within ${limitS} s`);
    if (Date.now() > deadline) throw new Error(`case timeout while waiting for ${what}`);
    const why = await guard?.();
    if (why) throw new Error(why);
    await sleep(everyMs);
  }
  return Date.now() - t0;
}
const logSize = () => existsSync(LOG) ? statSync(LOG).size : 0;
function logFrom(off: number): string {
  if (!existsSync(LOG)) return '';
  const fd = openSync(LOG, 'r'), n = statSync(LOG).size - off;
  try { if (n <= 0) return ''; const b = Buffer.alloc(n); readSync(fd, b, 0, n, off); return b.toString('latin1'); } finally { closeSync(fd); }
}
const NATIVE_KEYS = ['saveCount', 'saveFallbacks', 'compressReady', 'compressMode', 'compressVerify', 'compressJobs', 'compressHits',
  'compressMisses', 'compressMismatches', 'flushReady', 'flushMode', 'flushJobs', 'flushWaits', 'flushFails'];
async function counters() {
  const n = await get('native').catch(() => null);
  const p = (await ag('patches')).result ?? {};
  const fp = await get('nativeexport?name=ts3native_footprintMode').catch(() => null);
  return { native: n ? Object.fromEntries(NATIVE_KEYS.map(k => [k, n[k]])) : null, footprintMode: fp?.value ?? null,
    fastreftable: p.fastreftable ?? null, reftable_converted: p.reftable_converted ?? null, reftable_max_entries: p.reftable_max_entries ?? null,
    reftable_grows: p.reftable_grows ?? null, cachedreflection: p.cachedreflection ?? null, typecache_started: p.typecache_started ?? null,
    typecache_hits: p.typecache_hits ?? null, typecache_stored: p.typecache_stored ?? null };
}
type Counters = Awaited<ReturnType<typeof counters>>;
const delta = (a: Counters, b: Counters, k: string) => (b.native?.[k] ?? 0) - (a.native?.[k] ?? 0);

// ---------------------------------------------------------------- fixes

const FIXES = fixSet(SHIPPED);
const ready: Record<Fix, boolean> = { fastreftable: false, cachedreflection: false, footprint: false, compress: false, flush: false, routeasync: false, discourage: false };
// release mode: [RouteGate] is part of the shipped set but cannot be switched at runtime
const ROUTEGATE_NA: Check[] = SHIPPED ? [{ name: 'routegate', status: 'info', why: 'N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0)' }] : [];
const notReady: Partial<Record<Fix, string>> = {}; // reason when known
const broken = new Set<Fix>(); // not ready although meant to install (notLoadedWhy): fix-on cases fail on these
async function probeReady() {
  const p = await ag('patches');
  ready.fastreftable = p.ok && typeof p.result?.fastreftable === 'boolean' && !!p.result?.applied;
  // the mod's startup probe (byte-identical test serialization with the cache off and on) must have passed
  ready.cachedreflection = p.ok && typeof p.result?.cachedreflection === 'boolean'
    && (p.result?.applied ?? []).some((s: unknown) => /^CachedReflection probe .*: ok$/.test(String(s)));
  // why not: its three patch lines and the probe line from ts3fixes.applied (none = Fixes.Apply stopped before it)
  const cr = (p.result?.applied ?? []).map(String).filter((s: string) => /^(CachedReflection|PersistedClass(DB)?\.|Persist\.)/.test(s));
  notReady.cachedreflection = ready.cachedreflection ? '' : !p.ok ? `patches: ${p.error}` : cr.length ? cr.join('; ').slice(0, 400) : 'no CachedReflection line in ts3fixes.applied';
  // the export exists whenever ts3native loads; only the OK line says the hooks are in (log is rewritten per game start)
  ready.footprint = (await get('nativeexport?name=ts3native_footprintMode').catch(() => null)) != null && /^OK +footprint index/m.test(logFrom(0));
  const n = await get('native').catch(() => null);
  ready.compress = n?.compressReady === 1;
  ready.flush = n?.flushReady === 1;
  const nl = notLoadedWhy(logFrom(0), (p.result?.applied ?? []).map(String));
  for (const f of ['footprint', 'compress', 'flush'] as Fix[]) notReady[f] = ready[f] ? '' : nl.why[f];
  for (const f of nl.broken) if (!ready[f]) broken.add(f);
  if (!ready.fastreftable) { broken.add('fastreftable'); notReady.fastreftable = p.ok ? 'not in ts3fixes patches (shipped on)' : `patches: ${p.error}`; }
  if (vanilla()) { broken.clear(); for (const f of FIXES) notReady[f] = 'N/A: vanilla (TS3_VANILLA=1, no ts3native or ts3fixes)'; } // docs/236: fix arms run as plain saves
  // shipped routing features: installed, and on at start (= the shipped ini turned them on)
  ready.routeasync = n?.asyncReady === 1 && n?.asyncMode === 1;
  ready.discourage = n?.discReady === 1 && n?.discMode === 1;
  notReady.routeasync = ready.routeasync ? '' : `asyncReady ${n?.asyncReady ?? '-'}, asyncMode ${n?.asyncMode ?? '-'} at start (shipped ini: [RouteAsync] Enabled=1 Mode=1, needs [RouteGate] Enabled/Sites/Enforce=1)`;
  notReady.discourage = ready.discourage ? '' : `discReady ${n?.discReady ?? '-'}, discMode ${n?.discMode ?? '-'} at start (shipped ini: [Discourage] Enabled=1)`;
}
const nx = (q: string) => get(`nativeexport?${q}`).catch(() => null);
async function setFix(f: Fix, on: boolean): Promise<boolean | null> {
  if (!ready[f]) return null;
  const v = on ? 1 : 0;
  if (f === 'fastreftable') return (await ag('patches', { fastreftable: on })).result?.fastreftable ?? null;
  if (f === 'cachedreflection') return (await ag('patches', { cachedreflection: on })).result?.cachedreflection ?? null;
  if (f === 'routeasync') { const n = await get(`native?routeasync=${v}`).catch(() => null); return n?.asyncMode == null ? null : n.asyncMode === 1; }
  if (f === 'discourage') { const r = await nx(`name=ts3native_counters&offset=0x1074&value=${v}`); return r ? r.value === 1 : null; }
  const r = f === 'footprint' ? await nx(`name=ts3native_footprintMode&value=${v}`)
    : await nx(`name=ts3native_counters&offset=${f === 'compress' ? '0x150' : '0x180'}&value=${v}`);
  return r ? r.value === 1 : null;
}
async function setFixes(on: Partial<Record<Fix, boolean>>) {
  const got: Record<string, boolean | null> = {};
  for (const f of FIXES) got[f] = await setFix(f, on[f] ?? false);
  return got;
}
const allOn = Object.fromEntries(FIXES.map(f => [f, true])) as Record<Fix, boolean>;

// ---------------------------------------------------------------- saves

type SaveRec = { second?: { name: string; state: string; results: number[] }; name: string; ok: boolean; error?: string; wallMs: number; ev?: SaveEv; before: Counters; after: Counters; off: number; end?: number; lot?: string };
let cloudOut: string | undefined;   // the lot put out for the next save
let world = '';
function nextName(label: string): string {
  let n = 1;
  while (existsSync(join(SAVES, `Matrix-${world}-${label}-${n}.sims3`))) n++;
  const name = `Matrix-${world}-${label}-${n}`;
  assertSafeName(name);
  return name;
}
// accept: a dialog this step opened itself (trip confirm, PlayFlow venue prompt); else the agent's safe button (docs/236 #3)
// accept also arms the in-game accept-on-match for 60 s (dialog_expect accept:true, ts3agent 413f985: the agent clicks it the frame it opens,
// kDialogRules still apply); older agents ignore accept and leave the dialog to this call (03e2bfe)
// --new-game, or a reload load of such a job: no default accept anywhere
const strict = !!(values['new-game'] || values['strict-dialogs']);
let newGameBad = '';
async function newGameDialogs() { const r = await answerListed({ ag, log }); if (r.bad) throw new Error(newGameBad = r.bad); }
async function dialogs(accept = false) { if (strict) return newGameDialogs(); if (accept) await ag('dialog_expect', { seconds: 60, accept: true }); const d = await ag('auto_dialog', accept ? { accept: true } : {}); if (d.ok && d.result?.open) log(`dialog "${String(d.result.title ?? '').slice(0, 60)}" -> ${d.result.clicked}`); }
async function pause() { await ag('set_speed', { speed: 'pause' }); }

// label: new save Matrix-<world>-<label>-<n>; overwrite: that existing Matrix-* name again. Always by name: a nameless
// save goes to the game's current file, which may still be the save you loaded.
async function save(label: string, o: { overwrite?: string; keepSpeed?: boolean; flushWait?: boolean; second?: string } = {}): Promise<SaveRec> {
  const name = o.overwrite ?? nextName(label);
  assertSafeName(name);
  const second = o.second ? nextName(o.second) : undefined;
  if (second) assertSafeName(second);
  let asked = 'not asked';
  const lot = cloudOut; cloudOut = undefined;
  await ensureClouded(lot);
  if (!o.keepSpeed) await pause();
  await dialogs();
  await assertOut(ag, cloudedLots, name);
  const before = await counters(), off = logSize(), t0 = Date.now();
  let r: any;
  try {
    await until('save accepted', 30, async () => {
      r = await ag('save_game', { name, second });
      return r.ok || !/in progress|cannot save|dialog/.test(String(r.error)); // previous save still finishing: retry
    }, 250);
  } catch { /* still refused after 30 s: reported below with the game's last answer */ }
  if (!r.ok) { log(`save ${name}: refused: ${r.error}`); return { name, ok: false, error: String(r.error), wallMs: 0, before, after: before, off }; }
  let ev: SaveEv | undefined, fileDone = false;
  const lineless = vanilla() || /^save write disabled/m.test(logFrom(0)); // [SaveWrite] Enabled=0 or vanilla (no ts3native): no `save:` line will come
  try {
    // fail fast: the agent answers, no save in progress and no save line in ts3native.log, twice ~30 s apart = the save
    // never ran (the heartbeat moves while paused, so only this sees it); the 600 s limit stays for slow saves
    let idle = 0, idleAt = Date.now() + GUARD_MS, seenBusy = false;
    await until(`save ${name}`, 600, async () => {
      ev = parseLog(logFrom(off))[0];
      const gs = await ag('game_state');
      if (gs.result?.save_in_progress === true) seenBusy = true;
      if (!ev && Date.now() >= idleAt) { idleAt = Date.now() + GUARD_MS; idle = gs.ok && gs.result?.save_in_progress === false ? idle + 1 : 0; }
      if (lineless) return fileDone = savedWithoutLine(newestMtime(dirOf(name)) >= t0 - 2000, gs.result?.save_in_progress, seenBusy, idle);
      if (second) asked = String((await ag('save_result')).result?.second); // a queued second writes its own line later
      return !!ev && gs.result?.save_in_progress === false && (!second || asked !== 'waiting' && (asked !== 'queued' || parseLog(logFrom(off)).length >= 2));
    }, 500, async () => idle >= 2 ? `save ${name}: not in progress and no save line in ts3native.log for ~${2 * GUARD_MS / 1000} s (fail-fast guard)` : '');
    if (ev && ev.deferred > 0 && o.flushWait !== false)
      await until(`save flush ${name}`, 60, async () => !!(ev = parseLog(logFrom(off))[0])?.flush).catch(() => {});
  } catch (e) { log(`save ${name}: ${e}`); }
  const wallMs = Date.now() - t0, after = await counters();
  log(`saved ${name}: ${ev ? `result ${ev.result} travel ${ev.travel} total ${ev.totalMs} ms, backup ${ev.backup}, flush ${ev.flush ? `${ev.flush.fails} fails` : ev.deferred ? 'pending' : 'none'}` : fileDone ? 'save folder written, no save line ([SaveWrite] off), result not logged' : 'NO save line in ts3native.log'} (${(wallMs / 1000).toFixed(1)} s)`);
  const ok = ev ? ev.result === 0 : fileDone;
  if (ok) assertPagedIn(logFrom(off), cloudedLots, name); // a failed save is its own FAIL row
  return { name, ok, ev, wallMs, before, after, off, end: logSize(), lot, ...(second ? { second: { name: second, state: asked, results: parseLog(logFrom(off)).map(e => e.result) } } : {}) };
}

// checks every save gets; strict also fails fallbacks (backup copied by the game, footprint index not used)
// per save: every lot that went out is back in before the save starts. An end-of-job count of page-ins cannot say that: a Sim
// going home brings the lot back early. log: the whole ts3native.log; off..end: this save's own part of it.
// lot: the one re-clouded for this save. It must be paged in by this save (pageInWhy): a Sim going home brings it back too.
// why this stretch of the log does not show `lot` paged in with all `objects`; '' = it does. rc-fail lines before a success are
// retries (the save waits out the settle time, chain190 triage 2026-12-30).
// mutant: ["rc-fail alone accepted","if (!born) return","if (!born) return ''; if (false) return"]
// mutant: ["success before the last rc-fail accepted","fails.at(-1)?.index ?? 0,","0,"]
// mutant: ["census=differs accepted","if (differs.test(part))","if (false)"]
// mutant: ["other lot's success accepted","born pagein-native lot=${lot} rc=","born pagein-native lot=0x[0-9A-F]{16} rc="]
// mutant: ["wrong born count accepted at rc=0","0 objects=${objects}(?![0-9])","0 objects=[0-9]+"]
// mutant: ["short census accepted","census=equal objects=${objects}/${objects}(?![0-9])","census=equal"]
// mutant: ["any rc accepted","(?:0 objects=${objects}(?![0-9])|-21 )","-?[0-9]+ "]
// mutant: ["page-in before the put-out accepted","part.lastIndexOf(`recloud out lot=${lot} `)","0"]
// mutant: ["success without census=equal accepted","if (!equal.test(tail.slice(born.index)))","if (false)"]
// mutant: ["kept paged accepted","if (kept.test(part))","if (false)"]
export function pageInWhy(part: string, lot: string, objects: string): string {
  const kept = new RegExp(`save kept paged lot=${lot}(?![0-9A-F])`), differs = new RegExp(`recloud in lot=${lot} census=differs`);
  if (kept.test(part)) return '`save kept paged`';
  if (differs.test(part)) return '`census=differs`';
  const fails = [...part.matchAll(new RegExp(`recloud save page-in lot=${lot} [^\r\n]*rc-fail`, 'g'))];
  const tail = part.slice(Math.max(0, fails.at(-1)?.index ?? 0, part.lastIndexOf(`recloud out lot=${lot} `)));
  // rc=-21: the lot is in (CloudedIc.LotIn), native-only effects are remade by their owners after the native count; the census counts them
  const born = new RegExp(`born pagein-native lot=${lot} rc=(?:0 objects=${objects}(?![0-9])|-21 )`).exec(tail), equal = new RegExp(`recloud in lot=${lot} census=equal objects=${objects}/${objects}(?![0-9])`);
  if (!born) return `no \`born pagein-native rc=0 objects=${objects}\` or \`rc=-21\`${fails.length ? ' after rc-fail' : ''}`;
  if (!equal.test(tail.slice(born.index))) return `no \`recloud in census=equal objects=${objects}/${objects}\` after the page-in`;
  return '';
}
function outObjects(before: string, lot: string): string { return [...before.matchAll(new RegExp(`recloud out lot=${lot} objects=([0-9]+)`, 'g'))].at(-1)?.[1] ?? '?'; }
// every `rc-fail` page-in in the whole log, travel saves (made by EA, in no case's saves) too: it must succeed before the next save
// starts. The queues forbid only `threw`: a regex cannot say "followed by success". null = no rc-fail line.
// mutant: ["rc-fail with no save start accepted","if (!start)","if (false)"]
export function rcFailCheck(log: string): Check | null {
  const fails = [...log.matchAll(/recloud save page-in lot=(0x[0-9A-F]{16}) [^\r\n]*rc-fail/g)];
  if (!fails.length) return null;
  const bad = new Set<string>();
  for (const f of fails) {
    const lot = f[1], start = [...log.slice(f.index).matchAll(/^save: start #(\d+)/gm)][0];
    if (!start) { bad.add(`lot ${lot}: rc-fail, no \`save: start\` after it`); continue; }
    const why = pageInWhy(log.slice(f.index, f.index + start.index), lot, outObjects(log.slice(0, f.index), lot));
    if (why) bad.add(`save #${start[1]}: lot ${lot}: rc-fail, then ${why}`);
  }
  const name = 'page-in retries';
  return bad.size ? { name, status: 'fail', why: [...bad].join('; ') } : { name, status: 'pass', why: `${fails.length} rc-fail lines, each paged in before its save` };
}
// a page-in the camera already asked for still completes after the camera left
export function pageInPending(instate: string) { return / (queued|loading)=[1-9]/.test(instate); }
export function lotsInCheck(save: string, log: string, off: number, end: number, lot?: string): Check {
  const name = `${save} lots in at save`, ev = /recloud (out|in) lot=(0x[0-9A-F]{16}) ([^\r\n]*)/g;
  const starts = [...log.matchAll(/^save: start #(\d+)/gm)], mine = starts.filter(m => m.index >= off && m.index < end);
  if (!mine.length) return /recloud out lot=0x[0-9A-F]{16} /.test(log)
    ? { name, status: 'fail', why: 'a lot was put out, but this save has no `save: start #` line: not provable' } : { name, status: 'skip', why: 'no lot was ever out: not proof of a page-in' };
  const bad: string[] = [], seen: string[] = [];
  let proof = false;   // a save with no lot out before it proves nothing: skip, never pass
  for (const m of mine) {
    const before = log.slice(0, m.index), since = starts.filter(x => x.index < m.index).at(-1)?.index ?? 0;
    const quit = Math.max(0, before.lastIndexOf('recloud: world quit with '));   // the quit world's lots are gone
    const last = new Map([...before.slice(quit).matchAll(ev)].map(x => [x[2], x]));
    // the lot put out for this save was in again before the save was asked for: the save held no clouded lot
    if (lot && m === mine[0] && [...log.slice(quit, off).matchAll(ev)].filter(x => x[2] === lot).at(-1)?.[1] === 'in')
      return { name, status: 'fail', why: `hollow repro: lot ${lot} came back before save #${m[1]}: ${pageInWhy(before.slice(quit), lot, outObjects(before.slice(quit), lot)) || 'no page-in reason logged'}` };
    const out = [...last].filter(([, x]) => x[1] === 'out').map(([lot]) => lot);
    if (out.length) bad.push(`save #${m[1]} started with lot ${out.join(', ')} out`);
    for (const [lot, x] of last) if (x[1] === 'in' && !/(^| )census=equal( |$)/.test(x[3])) bad.push(`save #${m[1]}: lot ${lot} page-in census not equal: ${x[0].trim()}`);
    const back = new Set([...before.slice(Math.max(since, quit)).matchAll(ev)].filter(x => x[1] === 'out').map(x => x[2]));
    proof ||= back.size > 0;
    const own = lot && m === mine[0] ? pageInWhy(before.slice(Math.max(off, since, quit)), lot, outObjects(before.slice(quit), lot)) : '';
    if (own) bad.push(`save #${m[1]}: lot ${lot} was put out for this save but not loaded back by it (${own})`);
    seen.push(`save #${m[1]}: ${back.size ? `${[...back].join(', ')} out before it, back in` : 'no lot out since the save before'}`);
  }
  return bad.length ? { name, status: 'fail', why: bad.join('; ') } : { name, status: proof ? 'pass' : 'skip', why: seen.join('; ') };
}
function saveChecks(s: SaveRec, strict = false): Check[] {
  const c: Check[] = [];
  const ev = s.ev;
  c.push({ name: `${s.name} result 0`, status: s.ok ? 'pass' : 'fail', why: s.error ?? (ev ? `result ${ev.result}` : s.ok ? (vanilla() ? 'save folder written, agent save_in_progress went false (vanilla: no ts3native save line, no result code)' : 'save folder written; [SaveWrite] off, so no save line and no result code') : 'no save line in ts3native.log') });
  // vanilla (docs/236): compress, flush, footprint and the save fallback counters are ts3native's; N/A, never PASS
  if (vanilla()) { c.push({ name: `${s.name} compress/flush/footprint/fallback checks`, status: 'skip', why: 'N/A: vanilla (no ts3native log or counters)' }); return c; }
  c.push(lotsInCheck(s.name, logFrom(0), s.off, s.end ?? logSize(), s.lot), clearOrderCheck(logFrom(0)));
  const cm = delta(s.before, s.after, 'compressMismatches') + (ev?.compressMismatches ?? 0) + (ev?.mismatchLines ?? 0);
  c.push({ name: `${s.name} compress mismatches`, status: cm ? 'fail' : 'pass', why: `counter +${delta(s.before, s.after, 'compressMismatches')}, log ${ev?.compressMismatches ?? '-'} / ${ev?.mismatchLines ?? 0} lines` });
  const ff = delta(s.before, s.after, 'flushFails') + (ev?.flush?.fails ?? 0);
  c.push({ name: `${s.name} flush fails`, status: ff ? 'fail' : ev?.deferred && !ev.flush ? 'fail' : 'pass',
    why: ev?.deferred && !ev.flush ? `${ev.deferred} flushes deferred, no flush line within 60 s` : `counter +${delta(s.before, s.after, 'flushFails')}, log ${ev?.flush?.fails ?? '-'}` });
  if (ev?.footprint) c.push({ name: `${s.name} footprint verify`, status: ev.footprint.verify === 'mismatches' ? 'fail' : 'pass', why: `verify ${ev.footprint.verify}${ev.footprint.mismatches ? ' ' + ev.footprint.mismatches : ''}` });
  const fb = (ev?.footprint?.fallbacks ?? 0), sf = delta(s.before, s.after, 'saveFallbacks');
  c.push({ name: `${s.name} fallbacks`, status: fb || sf || ev?.backup === 'fallback' ? (strict ? 'fail' : 'info') : 'pass', why: `footprint ${fb}, save backup ${ev?.backup ?? '-'} (counter +${sf})` });
  return c;
}

const dirOf = (n: string) => join(SAVES, `${n}.sims3`);
// an overwrite rewrites files in place: the folder's own mtime may not move, so the newest file counts too
const newestMtime = (d: string) => existsSync(d) ? Math.max(statSync(d).mtimeMs, ...readdirSync(d).map(f => statSync(join(d, f)).mtimeMs)) : 0;
function snapshot(dir: string): Snap {
  const out: Snap = new Map();
  for (const f of readdirSync(dir)) {
    const pkg = readFileSync(join(dir, f)), m = new Map<string, string>();
    if (pkg.toString('latin1', 0, 4) !== 'DBPF') m.set('raw', createHash('sha1').update(pkg).digest('hex'));
    else for (const e of readIndex(pkg)) { // same resource keys and decompression as save-diff.ts
      const raw = pkg.subarray(e.offset, e.offset + e.fileSize);
      const hex = (n: number) => n.toString(16).padStart(8, '0');
      m.set(`${hex(e.type)}:${hex(e.group)}:${e.inst.toString(16).padStart(16, '0')}`, createHash('sha1').update(e.compressed === 0xffff ? refpack(raw) : raw).digest('hex'));
    }
    out.set(f, m);
  }
  return out;
}
const fileHashes = (dir: string) => existsSync(dir) ? Object.fromEntries(readdirSync(dir).sort().map(f => [f, createHash('sha1').update(readFileSync(join(dir, f))).digest('hex')])) : null;

// a failed identical keeps its save folders (the next job's cleanup deletes Matrix-*): TS3_USER=<dest> node tools/harness/save-diff.ts A B
export function keepSaves(names: string[], dest: string, saves = SAVES): void {
  for (const n of names) if (existsSync(join(saves, `${n}.sims3`))) cpSync(join(saves, `${n}.sims3`), join(dest, 'Saves', `${n}.sims3`), { recursive: true });
}

let unstable: Set<string> | null = null;
let controlOff: string[] = []; // the control's two off saves, the start of identical's off-save chain
const snaps = new Map<string, Snap>(); // per-fix compares one off save four times
const snap = (n: string) => snaps.get(n) ?? snaps.set(n, snapshot(dirOf(n))).get(n)!;
function diffCheck(a: SaveRec, b: SaveRec, what: string, e?: SaveRec): Check {
  if (!a.ok || !b.ok || (e && !e.ok)) return { name: `${what} identical`, status: 'fail', why: 'a save failed, nothing to compare' };
  const j = e ? judgeBracket(snap(a.name), snap(e.name), snap(b.name), unstable ?? new Set()) : { ...judgeDiff(differingTypes(snap(a.name), snap(b.name)), unstable ?? new Set()), drift: [] as string[] };
  return { name: `${what} identical`, status: j.ok ? 'pass' : 'fail',
    why: `${j.ok ? 'all stable resources identical' : 'differs: ' + j.bad.join('; ')}${j.ignored.length ? `; ignored (unstable in control): ${j.ignored.join(', ')}` : ''}${j.drift.length ? `; ignored (same in the closing off save): ${j.drift.join(', ')}` : ''}` };
}
function missingCheck(fixes: Record<string, boolean | null>, want: Fix[]): Check[] {
  const miss = want.filter(f => fixes[f] !== true);
  const why = miss.filter(f => notReady[f]).map(f => `; ${f}: ${notReady[f]}`).join('');
  return miss.length ? [{ name: 'fixes switched on', status: 'fail', why: `not available or did not switch: ${miss.join(', ')} (check ts3native.ini Enabled=1 and ts3fixes)${why}` }] : [];
}
// fix-on cases switch only the fixes this build and ini installed: a fix not in this game by config (ini Enabled=0,
// Apex stand-down, ts3fixes probe/compile refusal) is dropped with a skip line naming why (2026-10-20/22 identical FAILs
// were only that); one that is available and does not switch, or was meant to install and did not (`broken`), still
// fails. strict (release mode, --fixes shipped): every shipped routing feature must switch.
function availableCheck(fixes: Record<string, boolean | null>, strict = SHIPPED): Check[] {
  const off = FIXES.filter(f => !strict && !ready[f] && !broken.has(f));
  return [...missingCheck(fixes, FIXES.filter(f => !off.includes(f))),
    ...(off.length ? [{ name: 'fixes skipped (not in this build/ini)', status: 'skip' as const, why: off.map(f => `${f}${notReady[f] ? ` (${notReady[f]})` : ''}`).join(', ') }] : [])];
}

// ---------------------------------------------------------------- cases

type Result = { fixes: Record<string, unknown>; saves: SaveRec[]; checks: Check[]; pending?: boolean };
type Case = { id: string; desc: string; optIn?: boolean; timeoutS?: number; run: () => Promise<Result> };

// one line a minute while a trip is pending, so a stalled trip shows where it stopped (2026-10-16 bp-future-travel-2:
// 20 min with no arrival and nothing in the log to tell "never left" from "never arrived")
let lastTrip = 0;
async function queueNow(): Promise<string> {
  const q = await ag('queues').catch(() => null);
  return q?.ok ? q.result.map((i: any) => `${i.sim}:${i.name ?? i.type}`).join(', ') || 'empty' : q?.error ?? '?';
}
// what the game shows when a trip leg fails: the interaction that replaced the trip, the destination it still holds
async function tripContext(): Promise<string> {
  const ts = await ag('travel_state').catch(() => null), t = ts?.ok ? ts.result : {};
  const gs = await ag('game_state').catch(() => null);
  return `world ${t.world} dest ${t.destination} in_travel ${t.in_travel} household ${t.household ?? '-'} state ${gs?.result?.sub_state ?? '?'}; queue ${await queueNow()}; travel_state ${ts?.ok ? JSON.stringify(t) : ts?.error ?? '?'}`;
}
async function statusLine(): Promise<string> {
  const st = await get('agentstatus', 5000).catch(() => null);
  const ts = await ag('travel_state').catch(() => null), t = ts?.ok ? ts.result : {};
  return `loaded ${st?.worldLoaded} in_travel ${t.in_travel} world ${t.world} dest ${t.destination} away ${t.away}; queue ${await queueNow()}`;
}
async function tripStatus(): Promise<void> {
  if (Date.now() - lastTrip < 60000) return;
  lastTrip = Date.now();
  log(`trip status: ${await statusLine()}`);
}

// every shown need of every household Sim to max, then check the six core needs (occult/pet motives have other ranges)
// end every household Sim's current and queued actions (wakes a sleeping Sim); set_motive also maxes every need and
// lists the household's Sims by full name
async function cancelAll(): Promise<string[]> {
  const mo = await ag('set_motive', { sim: 'household' });
  if (!mo.ok) throw new Error(`set_motive household: ${mo.error}`);
  for (const sim of Object.keys(mo.result)) {
    const c = await ag('cancel_interactions', { sim });
    if (!c.ok) log(`cancel_interactions ${sim}: ${c.error}`);
  }
  return Object.keys(mo.result);
}

// Autonomy off for the travellers until arrival. The agent tracks what it switched off (AppDomain data) and takes back only
// that; restoreAutonomy runs after arrival, on every trip failure and at exit, so no Sim stays disabled.
let autonomyOff = false;
async function restoreAutonomy(always = false): Promise<void> {
  if (!autonomyOff && !always) return;
  const r = await ag('autonomy', { enabled: true });
  if (!r.ok) { log(`autonomy restore: ${r.error}`); return; } // world loading or an older agent: the next restore retries
  if (r.result.changed.length || r.result.tracked.length) log(`autonomy back on: ${r.result.changed.join(', ') || '-'}${r.result.tracked.length ? `; still off (not in this world): ${r.result.tracked.join(', ')}` : ''}`);
  autonomyOff = r.result.tracked.length > 0;
}

// Clean-repro order before a trip (Rodney 2026-10-16, option A): paused, end every household Sim's actions and max needs;
// ~3 s at normal speed so the cancels finish (they run on the Sims' ticks); pause; autonomy off for the travellers (who:
// agent sim arg) and a second cancel for what autonomy queued in those 3 s. The caller queues the trip, then unpauses.
async function prepTrip(who: string): Promise<void> {
  await pause();
  const sims = await cancelAll();
  await ag('set_speed', { speed: 'normal' });
  await sleep(3000);
  await pause();
  const au = await ag('autonomy', { sim: who, enabled: false });
  if (!au.ok) throw new Error(`autonomy off (${who}): ${au.error}`);
  autonomyOff = true;
  await cancelAll();
  log(`actions ended: ${sims.join(', ')}; autonomy off: ${au.result.changed.join(', ') || '(already off)'}`);
}

export function lowNeeds(r: Record<string, Record<string, number>>): string[] {
  return Object.entries(r).flatMap(([sim, m]) => Object.entries(m).filter(([k, v]) => CORE_NEEDS.includes(k) && v < 90).map(([k, v]) => `${sim} ${k} ${v}`));
}

// low needs ("sim Motive value", as lowNeeds prints) whose value is identical in both set_motive results: frozen motives (Motive.SetValue ignores writes)
export function frozenNeeds(a: Record<string, Record<string, number>>, b: Record<string, Record<string, number>>): string[] {
  return lowNeeds(b).filter(s => { const [sim, k] = s.split(' '); return a[sim]?.[k] === b[sim]?.[k]; });
}

async function maxNeeds(): Promise<void> {
  const setAll = async () => {
    const mo = await ag('set_motive', { sim: 'household' });
    if (!mo.ok) throw new Error(`set_motive household: ${mo.error}`);
    const r = mo.result as Record<string, Record<string, number>>;
    return { mo, low: lowNeeds(r) };
  };
  let { mo, low } = await setAll();
  if (low.length) { // a motive frozen by a cancelled interaction (pool Hygiene pause) ignores set_motive while paused: tick once, retry
    log(`needs low (${low.join(', ')}): one normal-speed tick, then set again`);
    const first = mo.result as Record<string, Record<string, number>>;
    await ag('set_speed', { speed: 'normal' }); await sleep(2000); await pause();
    ({ mo, low } = await setAll());
    const frozen = frozenNeeds(first, mo.result as Record<string, Record<string, number>>);
    for (const f of low.filter(l => frozen.includes(l))) log(`WARN need frozen (value unchanged across both set_motive attempts), trip proceeds: ${f}`);
    low = low.filter(l => !frozen.includes(l));
  }
  if (low.length) throw new Error(`needs not at max before the trip: ${low.join(', ')}`);
  log(`needs at max: ${Object.keys(mo.result).join(', ')}`);
}

// travel saves seen during the current trip leg, logged as they appear (kept when the leg fails later)
let tripEvs: SaveEv[] = [];
function watchTravelSaves(off: number): boolean {
  const evs = parseLog(logFrom(off)).filter(e => e.travel.startsWith('1/'));
  for (const e of evs.slice(tripEvs.length)) log(`travel save seen: result ${e.result} travel ${e.travel} total ${e.totalMs} ms, backup ${e.backup}`);
  const fresh = evs.length > tripEvs.length;
  tripEvs = evs;
  return fresh; // a finished travel save is progress
}

// Trip work that runs on a game task (direct trips, the University enrolment, uni_move_in) reports its exception only
// in the agent's async_log ("<time> <label> -> error: <type: message > inner ...> | stack: ..."), docs/77 §4.1.
export function tripErrors(before: string[], now: string[]): string[] {
  const seen = new Set(before);
  return now.filter(e => !seen.has(e) && /\b(travel_\w+|uni_move_in)\b.* -> error/.test(e));
}
async function asyncLog(): Promise<string[]> {
  const r = await ag('async_log');
  return r.ok && Array.isArray(r.result) ? r.result : [];
}

// who: the travellers for the autonomy switch (agent sim arg: active | household)
async function enterWorld(cmd: string, args: object, from: string, who: string): Promise<{ world: string; travelEvs: SaveEv[] }> {
  const off = logSize();
  tripEvs = []; travelSaveSeen = false;
  const before = await asyncLog();
  try { return await enterWorldInner(cmd, args, from, who, off, before); }
  catch (e) {
    // the game-task exception is the cause; the wait that noticed it only says "dropped" or "no progress"
    const errs = tripErrors(before, await asyncLog());
    const msg = String(e).replace(/^Error: /, '');
    const why = errs.length && !msg.includes(errs[0]) ? `${msg}; async_log: ${errs.join(' || ')}` : msg;
    // the game's own state at the failure, so a verdict names what replaced the trip (2026-10-16 runs: "trip aborted" alone)
    throw new Error(`${why}; at failure: ${await tripContext()}`);
  }
  finally { await restoreAutonomy(); } // after arrival, and on every failure (no-op when nothing is tracked)
}
async function enterWorldInner(cmd: string, args: object, from: string, who: string, off: number, before: string[]): Promise<{ world: string; travelEvs: SaveEv[] }> {
  // A tired Sim drops a queued trip for "Sleep Until Fully Rested" (2026-10-16 university and future runs): every
  // household need at max before the trip, checked. Test-only cheat; the trip's travel saves are what is under test.
  await prepTrip(who);
  await maxNeeds();
  const r = await ag(cmd, args);
  if (!r.ok) throw new Error(`${cmd}: ${r.error}`);
  log(`${cmd} ${JSON.stringify(r.result)}`);
  // the agent answers queued:false when the trip cannot start (e.g. time portal not active): fail now, not after 20 min
  if (r.result?.queued === false) throw new Error(`${cmd}: trip not queued (${JSON.stringify(r.result)})`);
  // the trip is a queued interaction: it never starts while the clock is paused (save() pauses; 2026-10-15 IP run)
  await ag('set_speed', { speed: 'fast' });
  // Fail fast (Rodney 2026-10-16): every 30 s check the trip is still alive; two misses in a row (~1 min) end the case
  // instead of the 15/20 min waits. `until` swallows errors from its check, so a dead trip is flagged and thrown after.
  let n = 0, w = '', dead = '', misses = 0;
  const tripQueued = async (): Promise<boolean | null> => {
    const q = await ag('queues');
    return q.ok ? q.result.some((i: any) => /travel|moving ?van|portal/i.test(`${i.type} ${i.name}`)) : null;
  };
  // `from` must be a travel_state world name: undefined (a failed read) would make the left check pass at once
  if (!from) throw new Error(`${cmd}: start world unknown (travel_state failed before the trip)`);
  // no-progress clock (tripStall), shared by both waits: in_travel without a world switch or an arrival for STALL_S fails
  let stallSince = 0, inTravelSeen = false;
  const stale = staleClock();
  // second rule (staleClock): every ~10 s compare the status line; reset wherever stallSince is reset for progress
  const staleNow = async (): Promise<string> => n % 10 === 0 ? stale(Date.now() < uniGrace ? '' : await statusLine(), Date.now()) : '';
  const gameTaskError = (now: string[]): string => {
    const errs = tripErrors(before, now);
    return errs.length ? `${cmd} failed on its game task: ${errs.join(' || ')}` : '';
  };
  // University arrival (docs/77 §2.1): the game waits in the play-flow lot picker; uni_move_in moves the household into a
  // dorm. The fly-through and the move-in mini load count as progress for the stall rule (grace 300 s / 180 s).
  const uni = cmd === 'travel_university';
  let moveIn = '', uniGrace = 0;
  const uniMoveIn = async (t: any): Promise<string> => {
    if (moveIn !== 'started' && (await ag('game_state')).result?.sub_state === 'PlayFlowState') {
      await dialogs(true); // the required-venue prompt PlayFlow may open
      const m = await ag('uni_move_in');
      if (!m.ok) return `uni_move_in: ${m.error}`;
      if (m.result.started || m.result.started_before) {
        moveIn = 'started'; uniGrace = Date.now() + 180000;
        log(`uni_move_in: ${m.result.household ?? ''} -> ${m.result.lot_name ?? '(started before)'} lot ${m.result.lot ?? '-'}`);
      } else if (m.result.waiting) {
        uniGrace ||= Date.now() + 300000;
        if (m.result.waiting !== moveIn) log(`uni_move_in waiting: ${m.result.waiting} (${t.world})`);
        moveIn = m.result.waiting;
      }
    }
    if (Date.now() < uniGrace) stallSince = 0;
    return '';
  };
  const stalled = async (loaded: boolean, t: any): Promise<string> => {
    const saving = !!t && t.in_travel === true && (await ag('game_state')).result?.save_in_progress === true;
    if (saving) travelSaveSeen = true;
    const why = t ? tripStall({ loaded, inTravel: t.in_travel === true, world: t.world, household: t.household, saving }, from) : '';
    if (!why) { stallSince = 0; return ''; }
    stallSince ||= Date.now();
    return Date.now() - stallSince > STALL_S * 1000 ? `no progress: ${why} for ${STALL_S} s (loaded, no save running)` : '';
  };
  let leftBy = '';
  // left = the start world unloaded or another world answers; in_travel alone is not enough (2026-10-16 future: in_travel
  // set, Bridgeport never unloaded): the stall rule covers that phase
  await ag('dialog_expect', { seconds: 60, accept: true }); // the trip confirm: the agent accepts it, the autopilot must not cancel it first
  await until(`left ${from}`, 900, async () => {
    if (++n % 3 === 0) await dialogs(true); // trip confirm
    if (n % 5 === 0 && (dead = gameTaskError(await asyncLog()))) return true;
    if (n % 60 === 0) await maxNeeds().catch(e => log(String(e))); // keep needs full while the Sim walks to the trip
    await tripStatus();
    if (watchTravelSaves(off)) { stallSince = 0; stale('', Date.now()); }
    if ((await get('agentstatus', 5000)).worldLoaded === false) { leftBy = 'world unloaded'; return true; }
    const ts = await ag('travel_state');
    if (ts.ok && !sameWorld(ts.result.world, from)) { leftBy = `world ${ts.result.world}`; return true; }
    if (ts.ok && ts.result.in_travel === true && !inTravelSeen) { inTravelSeen = true; log(`in_travel set, still in ${from}`); }
    if ((dead = await stalled(true, ts.ok ? ts.result : null))) return true;
    if ((dead = await staleNow())) return true;
    if (n % 30 === 0 && !(ts.ok && ts.result.in_travel)) { // a trip in progress has left the queue
      misses = (await tripQueued()) === false ? misses + 1 : 0;
      if (misses >= 2) { dead = `trip dropped: no travel interaction in the household queue and no world switch for ~1 min (still in ${from}; direct trips: see async_log)`; return true; }
    }
    return false;
  }, 1000);
  if (dead) throw new Error(dead);
  log(`left ${from}: ${leftBy}`); // which signal ended the wait (2026-10-16 future run: passed within ~30 s, cause not logged)
  misses = 0;
  await ag('dialog_expect', { seconds: 60, accept: true });
  await until('arrived in live mode', 1200, async () => {
    await tripStatus();
    if (watchTravelSaves(off)) { stallSince = 0; stale('', Date.now()); }
    if ((await get('agentstatus', 5000)).worldLoaded !== true) { misses = 0; stallSince = 0; stale('', Date.now()); return false; }
    if (++n % 10 === 0) await dialogs(true);
    if (n % 5 === 0 && (dead = gameTaskError(await asyncLog()))) return true;
    const ts = await ag('travel_state');
    if (uni && ts.ok && ts.result.in_travel && sameWorld(ts.result.world, 'University') && (dead = await uniMoveIn(ts.result))) return true;
    if ((dead = await stalled(true, ts.ok ? ts.result : null))) return true;
    if ((dead = await staleNow())) return true;
    if (!ts.ok || ts.result.in_travel) { misses = 0; return false; }
    if (sameWorld(ts.result.world, from)) { // loaded, not travelling, still the start world: the switch was called off
      if (n % 30 === 0 && ++misses >= 2) { dead = `trip aborted: back in live mode in ${from} for ~1 min without travelling`; return true; }
      return false;
    }
    w = ts.result.world;
    // arrival = live mode with an active household (University: after uni_move_in)
    return (await ag('game_state')).result?.sub_state === 'LiveModeState' && !!ts.result.household;
  }, 1000, stallGuard('trip world load', { port: Number(values.port) })); // loading screen: process, probe and some counter moving
  if (dead) throw new Error(dead);
  log(`arrived in ${w}`);
  watchTravelSaves(off); // final read: the flush line of the last travel save may have come since
  return { world: w, travelEvs: tripEvs };
}
// vanilla: no `save: ... travel 1/1` line; the agent's save_in_progress seen during in_travel (stalled(), polled every ~1 s) is the only signal
let travelSaveSeen = false;
function travelSaveChecks(what: string, evs: SaveEv[]): Check[] {
  if (vanilla()) return [{ name: `${what} travel save`, status: travelSaveSeen ? 'pass' : 'skip',
    why: travelSaveSeen ? 'agent game_state save_in_progress true while in_travel (vanilla: no ts3native result line, so no result code)' : 'N/A: vanilla, save_in_progress not seen true during the leg (polled ~1 s; the leg itself is judged by the world switches)' }];
  if (!evs.length) return [{ name: `${what} travel save`, status: 'fail', why: 'no `save: ... travel 1/1` line during the trip' }];
  return evs.map((e, i) => ({ name: `${what} travel save ${i + 1}`, status: e.result === 0 && !(e.flush?.fails) && !e.compressMismatches && !e.mismatchLines && e.footprint?.verify !== 'mismatches' ? 'pass' : 'fail',
    why: `result ${e.result} travel ${e.travel} total ${e.totalMs} ms, flush fails ${e.flush?.fails ?? '-'}, compress mismatches ${e.compressMismatches ?? '-'}` }));
}
async function householdsNow() {
  const h = (await ag('list_households')).result ?? [];
  return { households: h.map((x: any) => `${x.name}:${x.members}`).sort(), sims_in_world: (await ag('travel_state')).result?.sims_in_world ?? null };
}

function printReload(name: string, flag: string) {
  const s = strict ? ' --strict-dialogs' : '';
  console.log(`\nreload: run these yourself (restart closes the game):\n  node tools/harness/cycle.ts --restart\n  python tools/probe/ts3probe.py serve --launch\n  node tools/harness/cycle.ts --save ${name}.sims3${s}\n  node tools/harness/save-matrix.ts --reload-check${flag}${s}\n`);
}

const CASES: Case[] = [
  { id: 'control', desc: 'two saves with all fixes off; the resource types that differ are naturally unstable in this world (identical/per-fix ignore exactly those)', run: async () => {
    const fixes = await setFixes({});
    const a = await save('off'), b = await save('off');
    const checks = [...saveChecks(a), ...saveChecks(b)];
    if (a.ok && b.ok) {
      const d = differingTypes(snapshot(dirOf(a.name)), snapshot(dirOf(b.name)));
      unstable = new Set(d.keys());
      controlOff = [a.name, b.name];
      checks.push({ name: 'unstable types', status: 'info', why: unstable.size ? [...d].map(([t, w]) => `${t} (${w.slice(0, 120)})`).join('; ') : 'none' });
      if (!unstable.has('d84e7fc6')) checks.push({ name: 'known per-save type d84e7fc6', status: 'info', why: 'did not differ in this world' });
    } else checks.push({ name: 'unstable types', status: 'fail', why: 'control saves failed; identical/per-fix cannot run' });
    return { fixes, saves: [a, b], checks };
  } },
  { id: 'identical', desc: 'paused: save all fixes off, all on, all off again; a stable resource type fails only if the on save differs from both off saves', run: async () => {
    await setFixes({});
    const a = await save('off');
    const fixes = await setFixes(allOn);
    await beforeSave('identical on');
    const b = await save('on');
    await setFixes({});
    let e: SaveRec;
    try { e = await save('off'); } catch (x) { // a hollow closing save must not turn the diff already found into a HOLLOW row
      const d = diffCheck(a, b, 'off vs on');
      if (d.status !== 'fail' || !/\bhollow repro: /.test((x as Error).message)) throw x;
      return { fixes, saves: [a, b], checks: [...availableCheck(fixes), ...ROUTEGATE_NA, ...saveChecks(a), ...saveChecks(b), d, { name: 'closing save', status: 'info', why: (x as Error).message }] };
    }
    const diff = diffCheck(a, b, 'off vs on', e), saves = [a, b, e];
    const checks = [...availableCheck(fixes), ...ROUTEGATE_NA, ...saveChecks(a), ...saveChecks(b), ...saveChecks(e), diff];
    const off = [...controlOff, a.name, e.name];
    const moved = a.ok && e.ok ? movedWhileOff(off.map(n => [n, snap(n)]), unstable ?? new Set()) : '';
    if (moved) { log(`world-moved-while-off: ${moved}`); checks.push({ name: 'world-moved-while-off', status: 'info', why: moved }); }
    if (diff.status === 'fail' && a.ok && b.ok && e.ok) {
      const dest = join(OUT, 'kept', String(Date.now()));
      keepSaves(saves.map(x => x.name), dest);
      checks.push({ name: 'identical evidence', status: 'info', why: `saves kept in ${dest}` });
    }
    return { fixes, saves, checks };
  } },
  { id: 'per-fix', desc: 'each fix alone on vs all off (an off save before and after), identical check: a type fails only if the fix save differs from both off saves; names the fix that changes a save', run: async () => {
    await setFixes({});
    const a = await save('pf-off');
    const saves = [a], checks = [...ROUTEGATE_NA, ...saveChecks(a)], fixes: Record<string, unknown> = {};
    for (const f of FIXES) {
      const got = await setFixes({ [f]: true });
      fixes[f] = got[f];
      if (got[f] !== true) { checks.push({ name: `${f} alone`, status: SHIPPED || ready[f] || broken.has(f) ? 'fail' : 'skip', why: `fix not available or did not switch: ${notReady[f] || 'no reason logged'}` }); continue; }
      saves.push(await save(`pf-${f}`));
    }
    await setFixes({});
    const e = await save('pf-off');  // closing off save: a type that changed in both off saves is the world's drift, not the fix
    checks.push(...saveChecks(e));
    for (const b of saves.slice(1)) checks.push(...saveChecks(b), diffCheck(a, b, `${b.name.replace(/^.*-pf-|-\d+$/g, '')} alone vs off`, e));
    saves.push(e);
    return { fixes, saves, checks };
  } },
  { id: 'overwrite', desc: 'fixes on: new save, then save over it twice; result 0, .backup equals the previous save byte for byte, no mismatches/fails/fallbacks', run: async () => {
    const fixes = await setFixes(allOn);
    const s1 = await save('ow');
    const saves = [s1], checks = [...availableCheck(fixes), ...saveChecks(s1, true)];
    let prev = fileHashes(dirOf(s1.name));
    for (let i = 2; i <= 3; i++) {
      const s = await save('ow', { overwrite: s1.name });
      saves.push(s); checks.push(...saveChecks(s, true));
      const bak = fileHashes(`${dirOf(s.name)}.backup`);
      const same = !!bak && !!prev && JSON.stringify(bak) === JSON.stringify(prev);
      const why = !bak ? `${s.name}.sims3.backup missing` : same ? `${Object.keys(bak).length} files equal the previous save`
        : `differs: ${Object.keys({ ...bak, ...prev }).filter(f => bak[f] !== prev?.[f]).join(', ')}`;
      checks.push({ name: `overwrite ${i - 1} backup = previous save`, status: same ? 'pass' : 'fail', why });
      prev = fileHashes(dirOf(s.name));
    }
    return { fixes, saves, checks };
  } },
  { id: 'back-to-back', desc: 'fixes on: second save right after the first returns (flush worker wait path); result 0 both, no fails', run: async () => {
    const fixes = await setFixes(allOn);
    const a = await save('b2b', { flushWait: false }), b = await save('b2b');
    a.ev = parseLog(logFrom(a.off))[0] ?? a.ev; // the first save's flush line came while the second waited
    const fw = delta(a.before, b.after, 'flushWaits');
    return { fixes, saves: [a, b], checks: [...availableCheck(fixes), ...saveChecks(a), ...saveChecks(b),
      { name: 'flush waits', status: vanilla() ? 'skip' : 'info', why: vanilla() ? 'N/A: vanilla (no ts3native counters)' : `+${fw} (0 means the worker had finished before the second save)` }] };
  } },
  { id: 'unpaused', desc: 'fixes on: save while the game runs at speed 3 (normal player behaviour)', run: async () => {
    const fixes = await setFixes(allOn);
    await ag('set_speed', { speed: 'ultra' });
    await sleep(5000);
    const sp = (await ag('time')).result?.speed;
    const s = await save('run', { keepSpeed: true });
    await pause();
    return { fixes, saves: [s], checks: [...availableCheck(fixes), { name: 'running at save', status: sp === 'Triple' ? 'pass' : 'fail', why: `speed ${sp}` }, ...saveChecks(s)] };
  } },
  { id: 'build-mode', desc: 'fixes on: save in build mode (agent build_mode)', run: async () => {
    const fixes = await setFixes(allOn);
    await pause();
    const r = await ag('build_mode', { on: true });
    if (!r.ok) return { fixes, saves: [], checks: [{ name: 'enter build mode', status: 'fail', why: String(r.error) }] };
    let st = '';
    await until('build mode', 120, async () => /Build/.test(st = (await ag('game_state')).result?.sub_state ?? ''));
    let s: SaveRec;
    try { s = await save('build', { keepSpeed: true }); }
    finally {
      await ag('build_mode', { on: false });
      await until('live mode', 120, async () => { await dialogs(); return (await ag('game_state')).result?.sub_state === 'LiveModeState'; });
    }
    // the game itself refuses saves in build mode (CanSaveGame false): nothing of ours to test there
    if (!s.ok && /cannot save/.test(s.error ?? ''))
      return { fixes, saves: [s], checks: [{ name: 'save in build mode', status: 'skip', why: `game refuses: ${s.error}` }] };
    return { fixes, saves: [s], checks: [...availableCheck(fixes), { name: 'in build mode at save', status: 'pass', why: st }, ...saveChecks(s)] };
  } },
  { id: 'verify-counters', desc: 'fixes on with compress Verify (+0x154, runtime) on: game compressor runs too, mismatches 0; footprint verify if the ini has it', run: async () => {
    const fixes = await setFixes(allOn);
    const checks = availableCheck(fixes);
    const vOk = ready.compress && (!SHIPPED || fix0.native?.compressMode === 1); // release mode: only when shipped on
    const prev = vOk ? (await nx('name=ts3native_counters&offset=0x154'))?.value : null;
    if (vOk) await nx('name=ts3native_counters&offset=0x154&value=1');
    const s = await save('verify');
    if (prev === 0 || prev === 1) await nx(`name=ts3native_counters&offset=0x154&value=${prev}`);
    checks.push(...saveChecks(s));
    // 0.10.1: parallel compression has no batch path in a real save (records compress on close, docs/15 Phase 10), so the
    // compress line only measures; verify has nothing to compare unless a batch ran
    checks.push(vOk && s.ev?.compressMismatches !== undefined ? { name: 'compress verify ran', status: s.ev.compressMismatches === 0 && !s.ev.mismatchLines ? 'pass' : 'fail', why: `log mismatches ${s.ev.compressMismatches}` }
      : { name: 'compress verify ran', status: 'skip', why: vOk ? 'no batched compression in a save (measurement only)' : SHIPPED && ready.compress ? 'save compress off as shipped' : 'save compress not loaded' });
    const fv = s.ev?.footprint?.verify;
    checks.push(fv === 'ok' ? { name: 'footprint verify ran', status: 'pass', why: 'verify ok' }
      : fv === 'mismatches' ? { name: 'footprint verify ran', status: 'fail', why: `${s.ev!.footprint!.mismatches} mismatches` }
      : { name: 'footprint verify ran', status: 'skip', why: 'verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only)' });
    return { fixes, saves: [s], checks };
  } },
  { id: 'reload', desc: 'paused: save all off, then all on; load each (two restarts): households match, 60 s at speed 3, game alive; FAIL only on ScriptErrors with ON that OFF does not have', run: async () => {
    await setFixes({});
    const a = await save('reload-off');
    // --refuse-first: the seeded lot by id too, so the OFF load is compared with it
    // the OFF load is judged against the world at the OFF save: the re-cloud below runs the game (a household born there is no loss)
    const off = { save: a.name, expected: (await householdsNow()), census: await takeCensus(ag), ...(values['refuse-first'] ? { objects: (await takeLotCensus(ag))[LOT!] } : {}) };
    const fixes = await setFixes(allOn);
    // the save before paged the re-clouded lot in: put one out again, or this save holds no clouded lot
    let cloud: { lot: string; objects?: LotObj[]; cleared?: Cleared; ash?: string[] } | undefined, from = 0, lots: Record<string, LotObj[]> = {};
    let before: PlacedCensus | undefined, s: SaveRec;
    try {
      before = placed ? await censusPlaced(placed) : undefined; // pages the placed lot in; save() puts it out again
      if (values['recloud-first']) {
        from = logSize();
        lots = await takeLotCensus(ag); // the save before left every lot in
        const v = await putOut(undefined, lots); if (!v.startsWith('recloud-first: PASS')) throw new Error(`reload-on: ${v}`);
        const lot = /recloud out lot=(0x[0-9A-F]{16}) /.exec(v)![1];
        cloud = { lot, objects: lots[lot] };
      }
      s = await save('reload-on');
    } catch (e) {
      const why = (e as Error).message;
      if (!/\bhollow repro: /.test(why)) throw e;
      return { fixes, saves: [a], checks: [...availableCheck(fixes), ...ROUTEGATE_NA, ...hollowAfterOff(saveChecks(a), why)] };
    }
    if (cloud) cloud.cleared = clearedOn(logFrom(from).slice(0, (s.end ?? logSize()) - from), cloud.lot);
    if (cloud && values['refuse-first']) {
      cloud.ash = seededAsh;
      if (!cloud.cleared!.sum) throw new Error(`hollow repro: refuse-first: the successful re-cloud of ${cloud.lot} cleared 0 objects`);
    }
    // held reference: what the ON save holds (the clock and the page-in clears are behind it); cloud.objects stays from before putOut
    const heldLots = values['save-held'] ? await takeLotCensus(ag) : {};
    const exp = await householdsNow();
    writeFileSync(PENDING, JSON.stringify({ world, save: s.name, t: Date.now(), expected: exp, census: before ?? await takeCensus(ag), set: SET, cloud, outAt: [a, s].filter(x => x.lot).map(x => `${x.name} ${x.lot}`), on: { save: s.name }, off,
      ...heldFields(heldLots, s.name) }, null, 1));
    printReload(s.name, '');
    return { fixes, saves: [a, s], checks: [...availableCheck(fixes), ...ROUTEGATE_NA, ...saveChecks(a), ...saveChecks(s)], pending: true };
  } },
  { id: 'travel', optIn: true, timeoutS: 3600, desc: 'fixes on: vacation (travel save), save in the vacation world, travel home (travel save), save at home', run: async () => {
    const fixes = values.stay ? {} : await setFixes(allOn); // --stay: the trip is a means, fixes as the job's ini set them
    // the travel saves go to the game's current file; the loaded save may still be it, so never travel from a Baseline-*
    const start = String(st.result.save_name ?? '');
    if (/^baseline-/i.test(start)) return { fixes, saves: [], checks: [{ name: 'start save', status: 'fail', why: `${start} is a Baseline-* save: the travel saves could overwrite it; load a copy (e.g. a Matrix-* save) first` }] };
    const startDir = join(SAVES, `${start.replace(/.sims3$/, '')}.sims3`), startM = existsSync(startDir) ? statSync(startDir).mtimeMs : 0;
    if (!values['trip-reload']) await beforeSave('travel-start');
    const s0 = await save('travel-start'); // save-as: makes a Matrix-* save the current one
    cloudedLots.length = 0; // the lots are this world's: the trip's saves cannot hold them
    // only fixes this game has: a fix its startup probe refused (cachedreflection, 2026-10-16) is listed, not failed
    const checks = [...(values.stay ? [] : availableCheck(fixes, false)), ...saveChecks(s0)];
    if (!s0.ok) return { fixes, saves: [s0], checks };
    const home = (await ag('travel_state')).result?.world;
    await ag('autopilot', { enabled: true, speed: 'none', dialogs: !strict });
    // --to university | future use their own trip actions (same save function, different data); anything else is a vacation world.
    // Default the real queued trip (moving van / portal Travel) after prepTrip; --direct skips the interaction (agent direct: true)
    const uni = values.to === 'university', fut = values.to === 'future', direct = !!values.direct && (uni || fut);
    const trip = uni ? ['travel_university', { days: 2, direct }] as const
      : fut ? ['travel_future', { prepare: true, direct }] as const : ['travel_vacation', { world: values.to, days: values.stay ? 5 : 2 }] as const;
    const route = direct ? 'direct (no interaction)' : uni ? 'queued moving van' : fut ? 'queued portal Travel' : 'queued car on the world lot';
    log(`trip route: ${trip[0]} ${route}`);
    checks.push({ name: 'trip route', status: 'info', why: `${trip[0]}: ${route}` });
    const saves = [s0];
    let leg = 'trip out';
    // --trip-reload: each travel save's world as written; on = travel-home (loaded first), off = travel-away
    let away: object | undefined, home2: { save: string; expected: any; census: Census } | undefined, cloud: { lot: string; objects?: LotObj[] } | undefined;
    let homeLots: Record<string, LotObj[]> = {};
    // --mem-marks: a failed mark or GC fails the case (the samples are the point of the run)
    const mark = async (tag: string) => { const r = await ag('mem_mark', { tag }); if (!r.ok || !r.result?.accepted) throw new Error(`mem_mark ${tag}: ${r.error ?? 'not accepted ([MemDiag] / [UserDiag] off?)'}`); };
    // at normal speed: each GC round sleeps 2 sim ticks for the finalizer drain; save() leaves the game paused
    const memGc = async () => {
      await ag('set_speed', { speed: 'normal' });
      const r = await ag('mem_gc', { rounds: 2 });
      if (!r.ok) throw new Error(`mem_gc: ${r.error}`);
      let g: any;
      await until('mem_gc done', 60, async () => (g = await ag('mem_gc', { result: true })).result?.done === true, 3000);
      await pause();
      if (g.result.error) throw new Error(`mem_gc: ${g.result.error}`);
    };
    try {
      if (values['mem-marks']) { leg = 'mem baseline'; await mark('base'); await memGc(); }
      for (let t = 1; t <= TRIPS; t++) {
        const nth = TRIPS > 1 ? ` ${t}` : '';
        leg = `trip out${nth}`;
        // autonomy off for the travellers only: University / future take the active Sim alone, a vacation the household
        // trip 2+ to a vacation world: the game refuses Sims back from a vacation ("still recovering", WentToLocation buff);
        // clear_recovery drops that buff (STRESS shortcut, not a player flow; alloc-sites 2026-10-26 trip 2 failed on it)
        const again = (t > 1 || values['clear-recovery']) && trip[0] === 'travel_vacation';
        if (again && (t === 2 || (t === 1 && values['clear-recovery']))) checks.push({ name: 'vacation cooldown', status: 'info', why: 'trips 2+ clear the WentToLocation buff (stress shortcut)' });
        // --trip-reload: a lot goes out after the last save and stays out into the trip (its travel save must page it in)
        let trip1: { lot: string; objects: LotObj[]; pos: PosMap } | undefined, off = 0;
        if (values['trip-reload'] && values['recloud-first']) {
          const before = await takeLotCensus(ag);
          // positions now, not at the put-out's re-read: the reads must not widen that window (a fallback lot is read at its re-read)
          const pos = new Map<string, PosMap>(before[TRIP_LOT] ? [[TRIP_LOT, await readPos(ag, before[TRIP_LOT])]] : []);
          const v = await putOut(undefined, before, TRIP_LOT, pos);
          const lot = cloudOut; cloudOut = undefined;
          if (!lot) throw new Error(`trip start: no lot could be put out: ${v}`);
          trip1 = { lot, objects: before[lot], pos: pos.get(lot) ?? new Map() };
          off = logSize();
          const atStart = await tripLotOut({ ag }, lot);
          checks.push(atStart);
          if (atStart.status !== 'pass') return { fixes, saves, checks };
        }
        const out = await enterWorld(trip[0], again ? { ...trip[1], clear_recovery: true } : trip[1], home, uni || fut ? 'active' : 'household');
        checks.push(...travelSaveChecks(leg, out.travelEvs));
        if (trip1) {
          const paged = tripPageIn(logFrom(0), off, trip1.lot);
          checks.push(paged);
          if (paged.why.startsWith('hollow repro: ')) return { fixes, saves, checks }; // nothing left to test: no away/home legs, no reloads
        }
        if (values.stay) { checks.push({ name: 'stay', status: 'info', why: `staying in ${out.world} (--stay)` }); return { fixes, saves, checks }; }
        if (values['mem-marks']) await mark('away');
        const awayLots = values['trip-reload'] ? await takeLotCensus(ag) : {};
        await beforeSave('travel-away', values['trip-reload'] ? awayLots : undefined, checks);
        const s1 = await save('travel-away'); saves.push(s1); checks.push(...saveChecks(s1));
        if (values['trip-reload']) away = { save: s1.name, expected: await householdsNow(), census: await takeCensus(ag), cloud: s1.lot ? { lot: s1.lot, objects: awayLots[s1.lot] } : undefined };
        leg = `trip back${nth}`;
        // away, the household is the travellers; --direct future also returns without the portal interaction (agent direct: true)
        const back = await enterWorld('travel_home', fut && direct ? { direct } : {}, out.world, 'household');
        checks.push(...travelSaveChecks(leg, back.travelEvs), { name: `back home${nth}`, status: sameWorld(back.world, home) ? 'pass' : 'fail', why: `${back.world} (home ${home})` });
        if (values['mem-marks']) await mark('home');
        if (trip1) {
          const notIn = await lotIn({ ag, sleep, now: Date.now, out: l => log(l) }, trip1.lot);
          const after = notIn ? undefined : (await ag('list_objects', { lot: String(BigInt(trip1.lot)), limit: 100000, include_sims: false })).result;
          const rows = after?.map((o: any) => ({ id: String(o.id), type: String(o.type) }));
          checks.push(...notIn ? [{ name: 'trip lot objects', status: 'fail' as const, why: `not compared, page-in failed (not missing objects): ${notIn}` }]
            : tripLotRows(trip1.lot, trip1.objects, rows, lotRecloudOut(logFrom(0), trip1.lot), trip1.pos, await readPos(ag, rows ?? []), clearedOn(logFrom(0), trip1.lot)));
        }
        const lots = values['trip-reload'] ? await takeLotCensus(ag) : {}; // before the re-cloud: a lot out lists no objects
        await beforeSave('travel-home', values['trip-reload'] ? lots : undefined, checks);
        const s2 = await save('travel-home'); saves.push(s2); checks.push(...saveChecks(s2));
        if (values['trip-reload']) {
          home2 = { save: s2.name, expected: await householdsNow(), census: await takeCensus(ag) };
          cloud = s2.lot ? { lot: s2.lot, objects: lots[s2.lot] } : undefined;
          if (values['save-held']) homeLots = await takeLotCensus(ag); // still paused: trip-home holds are in only since this save
        }
        if (values['mem-marks']) { leg = `mem gc${nth}`; await memGc(); } // gc-before / gc-after marks (agent)
      }
    } catch (e) {
      // keep the travel saves seen before the failure (they are the evidence; ts3native.log goes with the next game start)
      if (tripEvs.length) checks.push(...travelSaveChecks(`${leg} (before the failure)`, tripEvs));
      checks.push({ name: leg, status: 'fail', why: String(e) });
      return { fixes, saves, checks };
    }
    const nowM = existsSync(startDir) ? statSync(startDir).mtimeMs : 0;
    checks.push({ name: 'travel saves target', status: 'info', why: nowM === startM ? `${start} untouched (travel saves went to the Matrix save)` : `${start} was rewritten by the travel saves (its .backup has the previous version)` });
    if (home2) {
      // shortcut: compareReload also compares ScriptErrors of the two loads, here in two worlds: an error only home's load has is a FAIL
      writeFileSync(PENDING, JSON.stringify({ world, save: home2.save, t: Date.now(), expected: home2.expected, census: home2.census, cloud, outAt: saves.filter(x => x.lot).map(x => `${x.name} ${x.lot}`), on: home2, off: away, ...heldFields(homeLots, home2.save) }, null, 1));
      printReload(home2.save, '');
    }
    return { fixes, saves, checks, pending: !!home2 };
  } },
];

if (values.list) {
  for (const c of CASES) console.log(`${c.id.padEnd(16)}${c.optIn ? '(--travel) ' : ''}${c.desc}`);
  process.exit(0);
}

// ---------------------------------------------------------------- run

mkdirSync(OUT, { recursive: true }); mkdirSync(RES, { recursive: true });
const jsonl = join(OUT, `${date}.jsonl`), md = join(RES, `${date}-save-matrix.md`);
let build = '';
try { build = execFileSync('git', ['-C', ROOT, 'rev-parse', '--short', 'HEAD'], { windowsHide: true }).toString().trim() + (execFileSync('git', ['-C', ROOT, 'status', '--porcelain', '-uno'], { windowsHide: true }).toString().trim() ? '+dirty' : ''); } catch { build = '?'; }
const rows: { id: string; pass: boolean; pending?: boolean; failed: string[] }[] = [];
const mdRows: string[] = [];
// a case that failed only because nothing was proven; queue.ts still gets exit 1 and the "FAIL: hollow repro: " lines, which verdict.ts reads as HOLLOW
// mutant: ["a real failure beside a hollow one reads hollow", "failed.every(", "failed.some("]
function caseLabel(pass: boolean, failed: string[]) { return pass ? 'PASS' : failed.length && failed.every(f => /\bhollow repro: /.test(f)) ? 'HOLLOW' : 'FAIL'; }
function record(c: { id: string; desc: string }, r: Result | null, err: string | null, before: Counters | null, after: Counters | null) {
  const checks = r?.checks ?? [];
  if (err) checks.push({ name: 'case ran', status: 'fail', why: err });
  const failed = checks.filter(x => x.status === 'fail').map(x => `${x.name}: ${x.why}`);
  const row = rowOf(c.id, r?.pending, failed), { pass } = row;
  rows.push(row);
  appendFileSync(jsonl, JSON.stringify({ time: new Date().toISOString(), world, build, case: c.id, desc: c.desc, pass, pending: !!r?.pending, fixes: r?.fixes ?? null,
    saves: (r?.saves ?? []).map(s => ({ name: s.name, ok: s.ok, error: s.error, wallMs: s.wallMs, ev: s.ev })), counters: { before, after }, checks }) + '\n');
  const saves = r?.saves ?? [];
  mdRows.push(`| ${stamp()} | ${c.id} | ${row.pending ? 'pending' : pass ? 'PASS' : `**${caseLabel(pass, failed)}**`} | ${saves.map(s => s.name).join(', ')} | ${saves.map(s => s.ev?.totalMs ?? '-').join(', ')} | ${(failed.length ? failed : checks.filter(x => x.status !== 'pass').map(x => `${x.status} ${x.name}: ${x.why}`)).join('<br>').replace(/\|/g, '/').slice(0, 900) || 'all checks pass'} |`);
  for (const l of caseLines(c.id, r?.pending, failed)) log(l);
}
function writeMd(title: string) {
  const head = existsSync(md) ? '' : `# Save matrix ${date}\n\nTool: \`tools/harness/save-matrix.ts\` (docs/TESTING.md). Times UTC. Save ms = ts3native \`save:\` total per save.\n`;
  const n = rows.filter(r => !r.pending).length, p = rows.filter(r => r.pass).length, f = rows.filter(r => !r.pass && !r.pending);
  const summary = `${n} cases, ${p} passed, ${f.length} failed${f.length ? ` (${f.map(r => r.id).join(', ')})` : ''}${rows.some(r => r.pending) ? `, pending: ${rows.filter(r => r.pending).map(r => r.id).join(', ')}` : ''}`;
  appendFileSync(md, `${head}\n## ${title}\n\n| time | case | result | saves | save ms | failed checks / notes |\n|---|---|---|---|---|---|\n${mdRows.join('\n')}\n\n${summary}\n`);
  log(`summary: ${summary}`);
  log(`results: ${jsonl}, ${md}`);
  return f.length;
}

const { watchGame } = await import('./game-alive.ts');
if (values['new-game']) {
  const e = await newGame(values['new-game'], { ag, sleep, now: Date.now, log });
  if (e) { console.error(`new-game: ${e}`); process.exit(2); }
}
if (values['setup-repro']) { const why = setupRepro(values['setup-repro']); if (why) { console.log(why); process.exit(1); } }
const st = await ag('game_state');
if (!st.ok || !st.result?.in_world) { console.error(`not in a world: ${JSON.stringify(st)}`); process.exit(2); }
world = String((await ag('travel_state')).result?.world ?? 'World').replace(/[^A-Za-z0-9]/g, '');
if (!vanilla() && !existsSync(LOG)) { console.error(`no ts3native.log at ${LOG} (set TS3_BIN)`); process.exit(2); }

if (values['reload-check']) {
  await pause(); // Insects can leave between the load and the lot list
  const p = existsSync(PENDING) ? JSON.parse(readFileSync(PENDING, 'utf8')) : null;
  if (!p) { console.error(`no ${PENDING}: run case reload first`); process.exit(2); }
  const alive = watchGame(() => { record({ id: 'reload', desc: 'reload check' }, null, 'game died', null, null); writeMd(`${new Date().toISOString().slice(0, 16)} ${world} reload check, build ${build}`); });
  const side = values.off ? 'off' : 'on', other = values.off ? 'on' : 'off';
  if (values.extra) {
    const extra = values.extra, target = String(p[extra]?.load ?? p[extra]?.save ?? '');
    if (!['held', 'held-check', 'second-check'].includes(extra) || !target) { console.error(`no ${extra} load in ${PENDING}: run case reload --save-held again`); process.exit(2); }
    const loaded = st.result.save_name ?? String(st.result.load_file ?? '').split(/[\\/]/).pop()?.replace(/\.sims3$/, '');
    const checks: Check[] = [{ name: 'loaded the reload save', status: loaded === target ? 'pass' : 'fail', why: `loaded ${loaded}, expected ${target}` }];
    const saves: SaveRec[] = [], before = await counters();
    const loadIo = { ag, sleep, now: Date.now, out: (l: string) => log(l), log: () => logFrom(0) };
    if (extra === 'held') {
      const deferred = async () => deferredIn(String((await ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: ['status'] })).result));
      const held = heldAtLoad(logFrom(0)), start = await deferred();
      const s = held.status === 'pass' && start ? await save('held', p.held.second ? { second: 'second' } : {}) : undefined;
      const slice = s ? logFrom(s.off).slice(0, (s.end ?? logSize()) - s.off) : '';
      const h = heldSaveChecks(held, start, s, s ? await deferred() : undefined, slice);
      checks.push(...h.checks);
      if (s) { saves.push(s); checks.push(...saveChecks(s)); }
      // the clears of this page-in are in this game's log only; the later loads need them
      p.heldIds = h.ids; p.heldLog = slice.split('\n').filter(l => l.includes('spawngate ')).join('\n') + '\n';
      if (s?.ok) p['held-check'] = { save: s.name };
      if (s?.second) {
        const c = secondSaveCheck(s.second.state, s.second.results);
        checks.push(c);
        if (c.status === 'pass') p['second-check'] = { save: s.second.name };
      }
      writeFileSync(PENDING, JSON.stringify(p, null, 1));
    } else {
      const after: Record<string, { rows?: LotObj[]; hollow?: string }> = {};
      for (const id of p.heldIds ?? []) after[id] = await lotRows(loadIo, id, false);
      checks.push(...heldCompare(p.heldIds ?? [], p.lots ?? {}, after, p.heldLog ?? '', logFrom(0)));
    }
    checks.push({ name: 'game alive', status: (await ag('game_state')).ok ? 'pass' : 'fail', why: 'agent answers' });
    record({ id: 'reload', desc: `${extra} load of ${target}` }, { fixes: {}, saves, checks }, null, before, await counters());
    process.exit(writeMd(`${new Date().toISOString().slice(0, 16)} ${world} reload ${extra} of ${target}, build ${build}`) ? 1 : 0);
  }
  p.on ??= { save: p.save }; // pending file from before the OFF save existed
  const target: string = p[side]?.save;
  if (!target) { console.error(`no ${side} save in ${PENDING}: run case reload again`); process.exit(2); }
  const checks: Check[] = [];
  // save_name stays null after load_save until the first save; load_file is the loaded path
  const name = st.result.save_name ?? String(st.result.load_file ?? '').split(/[\\/]/).pop()?.replace(/\.sims3$/, '');
  checks.push({ name: 'loaded the reload save', status: name === target ? 'pass' : 'fail', why: `loaded ${name}, expected ${target}` });
  if (!values.off && !vanilla()) checks.push(heldAtLoad(logFrom(0)));
  const now = await householdsNow();
  const at = { expected: p[side]?.expected ?? p.expected, census: p[side]?.census ?? p.census }; // the world when this side's save was written
  const miss = at.expected.households.filter((h: string) => !now.households.includes(h)), extra = now.households.filter((h: string) => !at.expected.households.includes(h));
  checks.push({ name: 'households and members', status: miss.length || extra.length ? 'fail' : 'pass', why: miss.length || extra.length ? `missing ${miss.join(', ') || '-'}; new ${extra.join(', ') || '-'}` : `${now.households.length} households match` });
  checks.push({ name: 'sims in world', status: 'info', why: `${at.expected.sims_in_world} before save, ${now.sims_in_world} after load (NPCs come and go)` });
  { const c = (await ag('save_census')).result; // right after the load, before the 60 s play
    if (at.census?.sim) checks.push(...censusChecks(at.census, await censusAfter(at.census), c), simCheck(at.census, await simHome(ag, at.census.sim)));
    else if (at.census) checks.push(...censusChecks(at.census, await takeCensus(ag, at.census.lot), c)); else checks.push({ name: 'reload census', status: 'fail', why: 'pending file has no census (saved by an older tool): run case reload again' }); }
  const loadIo = { ag, sleep, now: Date.now, out: (l: string) => log(l), log: () => logFrom(0) }; // the log starts anew with this game
  const cloud = values.off ? p.off?.cloud : p.cloud;
  let byId: string | undefined;
  let lotCheck: Check | undefined;
  if (!cloud) { if (!values.off) checks.push({ name: 'clouded lot objects', status: 'skip', why: 'not compared: no lot recorded as out for this save (no --recloud-first?)' }); }
  else {
    // page-in failure, not an object loss: lotRows gives no list then, never a PASS
    const { rows: after, hollow } = await lotRows(loadIo, cloud.lot, false);
    const c: Check = hollow ? { name: 'clouded lot objects', status: 'fail', why: hollow } : lotObjectCheck(cloud.lot, cloud.objects, after, lotRecloudOut(logFrom(Math.max(0, logSize() - (1 << 24))), cloud.lot), cloud.cleared);
    lotCheck = c;
    if (!values.off) {
      checks.push(...knownDiffRow(cloud.lot, c));
      c.why += '; on this load a lost Insect, Gem, Fish or Seed is not judged (they come and go in play)';
      if (cloud.ash && after) checks.push(ashCheck(cloud.ash, after));
    }
    if (!c.why.startsWith('not compared')) byId = `lot ${cloud.lot} ${c.status}`;
  }
  if (values.off && p.off.objects) {
    const { rows: after, hollow } = await lotRows(loadIo, p.cloud.lot, true);
    checks.push(...hollow ? [{ name: 'clouded lot objects (OFF load)', status: 'fail' as const, why: hollow }] : loadedLotChecks('OFF load', p.cloud.lot, p.off.objects, after, p.cloud.ash ?? []));
  }
  checks.push(...carryLotFail(p, !!values.off, lotCheck), clearOrderCheck(logFrom(0)));
  checks.push(...await reloadSwitches(p.set, ag, side.toUpperCase(), sleep, (n, r) => log(`tunable after load, raw ${n}: ${JSON.stringify(r)}`)));
  writeFileSync(PENDING, JSON.stringify(p, null, 1)); // now: a game that dies in the 60 s play keeps the fail
  const before = await counters();
  log('running 60 s at speed 3');
  await ag('autopilot', { enabled: true, speed: 'ultra', dialogs: !strict });
  await sleep(60000);
  const t = (await ag('time')).result;
  await ag('autopilot', { enabled: false }); await pause();
  if (strict) { const r = await answerListed({ ag, log }); checks.push({ name: 'only listed dialogs', status: r.bad ? 'fail' : 'pass', why: r.bad || 'no unknown dialog open' }); }
  checks.push({ name: 'sim clock runs', status: t?.minutes_total ? 'pass' : 'fail', why: t ? `day ${t.day_number} ${t.clock}` : 'time: no answer' });
  // files since the save, minus those the other load already counted (both loads come after the save)
  const errs = await settledList(() => readdirSync(USER_DIR).filter(f => /^ScriptError_.*\.xml$/i.test(f) && statSync(join(USER_DIR, f)).mtimeMs > p.t && !(p[other]?.files ?? []).includes(f)).sort());
  checks.push({ name: `ScriptError files (${side.toUpperCase()})`, status: 'info', why: errs.length ? errs.join(', ') : `none since the save at ${new Date(p.t).toISOString().slice(11, 19)}` });
  await alive.check();
  checks.push({ name: 'game alive', status: (await ag('game_state')).ok ? 'pass' : 'fail', why: 'agent answers' });
  p[side] = { ...p[side], save: target, byId, expected: at.expected.households, households: now.households, files: errs, ...reloadErrors(errs.map(f => readFileSync(join(USER_DIR, f), 'utf8'))) };
  writeFileSync(PENDING, JSON.stringify(p, null, 1));
  checks.unshift({ name: 'lots by id', status: 'info', why: lotsById(p) });
  log(lotsById(p));
  const done = !!p[other]?.sigs;
  if (done) checks.push(...compareReload(p.on, p.off));
  else if (p[other]?.save) printReload(p[other].save, values.off ? '' : ' --off');
  record({ id: 'reload', desc: `reload check of ${target}` }, { fixes: {}, saves: [], checks, pending: reloadPending(done, checks) }, null, before, await counters());
  process.exit(writeMd(`${new Date().toISOString().slice(0, 16)} ${world} reload check of ${target} (${side.toUpperCase()}), build ${build}`) ? 1 : 0);
}

let want = values.cases ? values.cases.split(',').map(s => s.trim()) : CASES.filter(c => !c.optIn || values.travel).map(c => c.id);
if (values.travel && !want.includes('travel')) want.push('travel');
const unknown = want.filter(id => !CASES.some(c => c.id === id));
if (unknown.length) { console.error(`unknown cases: ${unknown.join(', ')} (--list)`); process.exit(2); }
if (want.some(id => id === 'identical' || id === 'per-fix') && !want.includes('control')) want = ['control', ...want]; // learns the unstable types
want = CASES.map(c => c.id).filter(id => want.includes(id)); // fixed order: control first, travel last

await probeReady();
const SCRIPT_ON = values['script-on']!.split(',').filter(Boolean);
const scriptOn = async (when: string, set: boolean) => {
  if (!SCRIPT_ON.length) return;
  const off = scriptNotOn(SCRIPT_ON, (await ag('patches', set ? Object.fromEntries(SCRIPT_ON.map(n => [n, true])) : undefined)).result);
  log(`script switches ${when}: ${off.length ? `NOT ON: ${off.join(', ')}` : `${SCRIPT_ON.join(', ')} on`}`);
  if (off.length) process.exit(1);
};
await scriptOn('at start', true);
const SET = values.set!.split(',').filter(Boolean);
const rawLog = (when: string) => (n: string, r: any) => log(`tunable ${when}, raw ${n}: ${JSON.stringify(r)}`);
const logSwitches = async (when: string): Promise<string> => SET.includes('kCloudedOtherSims') ? switchesOn(ag, when, sleep, rawLog(when)) : '';
let restoreHold: (() => Promise<boolean>) | undefined;
if (SET.length) {
  const t = await setTunables(ag, SET);
  log(`tunables at start: ${tunablesLine(SET, t)}`);
  if (t.off.length || t.unread.length) process.exit(1); // not read back = not known on: no case runs
  await logSwitches('after set');
}
const ap0 = (await ag('autopilot')).result, speed0 = (await ag('time')).result?.speed, fix0 = await counters();
if (SHIPPED) log(`release mode (--fixes shipped): save fixes as shipped, not switched: fastreftable ${fix0.fastreftable}, cachedreflection ${fix0.cachedreflection}, footprint mode ${fix0.footprintMode}, compress mode ${fix0.native?.compressMode ?? '-'}, flush mode ${fix0.native?.flushMode ?? '-'}; switched: ${FIXES.join(', ')}; routegate: no runtime switch (on in both sides)`);
log(`${world}, save ${st.result.save_name}, build ${build}; fixes ${values.fixes}; available: ${FIXES.map(f => `${f} ${ready[f] ? 'yes' : 'NO'}`).join(', ')}; speed ${speed0}`);
for (const [f, why] of Object.entries(notReady)) if (why) log(`${f} not available: ${why}`);
log(`cases: ${want.join(', ')}`);
// a killed earlier run (queue timeout) can leave Sims with autonomy off in this game: take back what the agent tracked
await restoreAutonomy(true);
await until('sim_gone_load watch over', 120, async () => simWatchOver((await ag('sim_gone_load')).result));
const freeIo = () => ({ ag, sleep, now: Date.now, out: (l: string) => log(l), log: () => logFrom(Math.max(0, logSize() - (1 << 24))) });
let placed: Placed | undefined;
// page the placed lot in (a save or load may leave it out), then take its census
async function censusPlaced(p: Placed): Promise<PlacedCensus> {
  const path = 'Ts3Fixes.Fixes.CloudedBornCheck';
  await ag('reflect_call', { path, args: [`recloud-in:${p.lot}`] });
  await until('placed lot paged in', 180, async () => String((await ag('reflect_call', { path: 'Ts3Fixes.Fixes.RcIsOut', args: [BigInt(p.lot).toString()] }))?.result).toLowerCase() === 'false');
  return placedCensus(ag, p);
}
// no throw on an empty lot here: after a load that is a lost object, not a hollow run
async function censusAfter(before: PlacedCensus): Promise<Census> {
  const lot = '0x' + BigInt(before.lot).toString(16).toUpperCase().padStart(16, '0');
  await ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [`recloud-in:${lot}`] });
  await until('placed lot paged in', 180, async () => String((await ag('reflect_call', { path: 'Ts3Fixes.Fixes.RcIsOut', args: [before.lot] }))?.result).toLowerCase() === 'false');
  return takeCensus(ag, before.lot);
}
async function cloudPlaced(p: Placed): Promise<string> {
  await ag('set_speed', { speed: 'normal' });
  return cloudLot(freeIo(), p.lot);
}
// the lots of placed Sims: every save must hold them out, beside the --recloud-first lot that beforeSave puts out
const cloudedLots: string[] = [];
// camera {world, keepClear} keeps 250 m only: set a pose CAM_FAR_M away, clear of every lot, and judge the read-back
async function cameraOffLots(lots: string[]): Promise<void> {
  for (const hex of lots) {
    if (lotCentres.has(hex)) continue;
    // lot_objects, never camera {lot}: jumping onto a lot that is out pages it in
    const r = await ag('lot_objects', { lot: String(BigInt(hex)), samples: 0 }), c = (r.result as any)?.lot?.centre as V3 | undefined;
    if (!c) throw new Error(`hollow repro: camera: no centre of lot ${hex}: ${r.error}`);
    lotCentres.set(hex, c);
  }
  const centres = lots.map(h => lotCentres.get(h)!);
  for (const p of centres.flatMap(farPoses)) {
    const r = await ag('camera', { pos: p.pos, target: p.target });
    // the game may keep another target than the one set: judge the read-back
    if (r.ok && centres.every(c => clearOfLot(c, (r.result as any).pos, (r.result as any).target))) return;
  }
  throw new Error(`hollow repro: camera: no kept pose ${CAM_CLEAR_M} m from lots ${lots.join(', ')}`);
}
// before a save: camera off the lots (and off the picked one), queued page-ins done, each lot that is back re-clouded (recloudBack)
async function ensureClouded(picked?: string): Promise<void> {
  if (!cloudedLots.length) return;
  await cameraOffLots([...cloudedLots, ...(picked ? [picked] : [])]);
  await recloudBack(ag, cloudedLots, async hex => {
    const v = await cloudLot(freeIo(), hex);
    log(v);
    if (!v.startsWith('cloud-lot: PASS')) throw new Error(v);
  }, sleep);
}
// autopilot clears dialogs (a modal blocks save_game) but must not hold a speed
await ag('autopilot', { enabled: true, speed: 'none', dialogs: !strict });
const lotCentres = new Map<string, V3>();
// false = the camera is not proven outside the ring
async function cameraOffLot(lot: string): Promise<boolean> {
  let c = lotCentres.get(lot);
  if (!c) { // read, not jumped to: a jump onto the clouded lot pages it in while the clock runs
    const on = await ag('lot_objects', { lot: String(BigInt(lot)), samples: 0 }), at = (on.result as any)?.lot?.centre;
    if (!on.ok || !at) { log(`camera away from lots: ${on.error ?? 'no lot centre'}`); return false; }
    lotCentres.set(lot, c = at as V3);
  }
  let clear = false;
  for (const p of farPoses(c)) {
    const r = await ag('camera', { pos: p.pos, target: p.target });
    // the game may keep another target than the one set: judge the read-back
    if (r.ok && (clear = clearOfLot(c, (r.result as any).pos, (r.result as any).target))) break;
  }
  if (!clear) log(`camera away from lots: no kept pose ${CAM_CLEAR_M} m from lot ${lot}`);
  for (let i = 0; i < 60; i++) {
    if (!pageInPending(String((await ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedBornCheck', args: [`recloud-instate:${lot}`] })).result))) break;
    await sleep(1000);
  }
  return clear;
}
async function putOut(budgetS?: number, lots?: Record<string, LotObj[]>, first?: string, pos?: Map<string, PosMap>): Promise<string> {
  const reread = lots && (async (lot: string) => {
    if (pos && !pos.has(lot)) pos.set(lot, await readPos(ag, lots[lot] ?? []));
    const now = (await ag('list_objects', { lot: String(BigInt(lot)), limit: 100000, include_sims: false })).result ?? [];
    if (now.length) lots[lot] = now.map((o: any) => ({ id: String(o.id), type: String(o.type) }));
  });
  await ag('set_speed', { speed: 'normal' }); // the visits that refuse it end and their Sims route away only while the clock runs
  const io = { ag, sleep, now: Date.now, out: (l: string) => log(l), log: () => logFrom(Math.max(0, logSize() - (1 << 24))) };
  const picked = /^recloud-first: PASS .*?recloud out lot=(0x[0-9A-F]{16}) /;
  let v = await recloudFirst(io, budgetS, lots && comparable(lots), reread, first, LOT);
  log(v);
  const lot = picked.exec(v)?.[1];
  if (lot) { // camera off the picked lot, then the same lot out again if it came back in
    v = !await cameraOffLot(lot) ? `FAIL: hollow repro: recloud-first: camera not proven ${CAM_CLEAR_M} m from lot ${lot}` : await recloudFirst(io, budgetS, undefined, reread, undefined, lot);
    log(v);
  }
  cloudOut = picked.exec(v)?.[1];
  return v;
}
// --save-held: the extra loads of the pending reload, all starting from the ON save
const heldFields = (lots: Record<string, LotObj[]>, load: string) => values['save-held']
  ? { lots, extra: ['held', 'held-check', ...(values['double-save'] ? ['second-check'] : [])], held: { load, second: !!values['double-save'] } } : {};
const beforeSave = async (save: string, lots?: Record<string, LotObj[]>, notCovered?: Check[]) => { if (values['recloud-first']) await reCloud(save, () => putOut(save === 'travel-home' ? RECLOUD_HOME_S : undefined, lots), notCovered); };
let seededAsh: string[] = [];
if (values['refuse-first']) {
  const from = logSize();
  deadline = Date.now() + 1_800_000; // seed retries (720 s), the hold (600 s), the refusing save
  let refuseName = '';
  const p = await refuseFirst({ ag, sleep, now: Date.now, out: l => log(l), log: () => logFrom(from) }, async () => { const r = await save('refuse'); refuseName = r.name; return r.ok; });
  deadline = Infinity;
  log(p.v);
  let ok = p.v.startsWith('refuse-first: PASS');
  // the save that cancelled the clouding is loaded and compared by id with the lot as it is now
  if (ok) {
    await pause();
    const rows = async (): Promise<LotObj[]> => ((await ag('list_objects', { lot: String(BigInt(p.lot)), limit: 100000, include_sims: false })).result ?? []).map((o: any) => ({ id: String(o.id), type: String(o.type) }));
    const before = await rows();
    const m = await menuReload(ag, 'load_save', { file: `${refuseName}.sims3`, reload: true }, { sleep, now: Date.now, log });
    if (m.why) throw new Error(`refuse save load: ${m.why}`);
    const loadAt = logSize();
    const r = await ag('load_save', m.args);
    if (!r.ok && !/still pending|no reply/.test(String(r.error))) throw new Error(`refuse save load: ${r.error}`);
    await until('refuse save load', 600, async () => (await ag('game_state')).result?.sub_state === 'LiveModeState' && !!(await ag('time')).result?.household, 1000);
    await pause(); // spawns that move can leave the lot before it is listed
    await dialogs(); await pause();
    const wrong = wrongSave((await ag('game_state')).result, refuseName);
    const now = wrong ? {} : await lotRows({ ag, sleep, now: Date.now, out: l => log(l), log: () => logFrom(loadAt) }, p.lot, true);
    const bad = wrong || now.hollow ? [{ name: 'loaded the refusing save', why: wrong || now.hollow! }] : loadedLotChecks('refuse save load', p.lot, before, now.rows, p.ash).filter(c => c.status === 'fail');
    for (const c of bad) p.v = c.why.startsWith('hollow repro: ') ? `FAIL: hollow repro: refuse-first: ${c.name}: ${c.why.slice(14)}` : `FAIL: refuse-first: ${c.name}: ${c.why}`;
    ok = !bad.length;
    log(ok ? `refuse-first: ${refuseName} loaded, lot ${p.lot} equal by id` : p.v);
  }
  record({ id: 'refuse-first', desc: 'a refused clouding keeps the seeded objects' }, ok ? { fixes: {}, saves: [], checks: [{ name: 'seeded objects', status: 'pass', why: p.v }] } : null, ok ? null : p.v, null, null);
  if (ok) { LOT = p.lot; seededAsh = p.ash; } else want = [];
} else if (values['recloud-first'] && !values['trip-reload']) { // with --refuse-first the first re-cloud is the reload case's own: an earlier one would take the AshPile
  const v = await putOut();
  // no case runs: the job is hollow, a FAIL row (writeMd exit 1), never a PASS; the restore block below still runs (--script-on off, autopilot, speed)
  if (!v.startsWith('recloud-first: PASS')) { record({ id: 'recloud-first', desc: 'a lot out before the first case' }, null, v, null, null); want = []; }
  else if (SET.includes('kCloudedOtherSims')) {
    const hold = await holdWithoutTourist(ag, log);
    restoreHold = hold.restore;
    const no = (id: string, desc: string, why: string) => { record({ id, desc }, null, why, null, null); want = []; };
    // one time limit for all placements: a held Sim is placed again on another lot (os_role picks the Sim itself)
    const end = Date.now() + (HARNESS_QUIET_S + 180) * 1000, tried = [/lot=(0x[0-9A-F]{16})/.exec(v)?.[1] ?? []].flat(), skip: string[] = [];
    let quietS = HARNESS_QUIET_S, left = '';
    while (want.length && !left) {
      // mark first: the Sim may be asked, or leave, while placeOther still runs
      const mark = logSize(), p = hold.fail ? `FAIL: hollow repro: other-place: ${hold.fail}` : await placeOther(ag, tried, skip, log);
      log(p);
      const [, sim, lot] = / id=(0x[0-9A-Fa-f]+) on lot=(0x[0-9A-F]{16})$/.exec(p) ?? [];
      const off = await logSwitches('after placeOther');
      if (off || !sim) { no('other-place', 'a non-household Sim on a far unseen lot', off || p); break; }
      const l = await otherLeft({ now: Date.now, sleep, log: () => logFrom(mark) }, { sim, lot }, Math.max(0, (end - Date.now()) / 1000 - quietS), quietS, 60);
      log(l);
      if (l.startsWith('other-left: HELD') && Date.now() < end) { tried.push(lot); quietS = 0; continue; }
      const off2 = await logSwitches('after otherLeft');
      if (off2 || !l.startsWith('other-left: PASS')) { no('other-left', 'the placed Sim left before the first case', off2 || l); break; }
      left = l;
      placed = { sim, lot };
      try {
        await censusPlaced(placed);
        const c = await cloudPlaced(placed);
        log(c);
        if (!c.startsWith('cloud-lot: PASS')) no('cloud-lot', 'the placed lot is clouded', c);
        else cloudedLots.push(lot);
      } catch (e) { no('cloud-lot', 'the placed lot is clouded', (e as Error).message); }
    }
  }
}
const alive = watchGame(() => { record({ id: 'run', desc: 'game alive' }, null, 'game died', null, null); writeMd(`${new Date().toISOString().slice(0, 16)} ${world}, build ${build} (game died)`); });
const started = new Date().toISOString().slice(0, 16);

// sim_gone_load drops its delegates on household Sims 60 s after world load: a save before and one after differ, so no case starts before it is done
{ const armed = async () => (await ag('sim_gone_load')).result;
  if ((await armed())?.sim_gone_load_armed) await until('sim_gone_load probe to finish (no save before it does)', 180, async () => probeDone(await armed()), 5000); }
for (const id of want) {
  const c = CASES.find(x => x.id === id)!;
  if ((id === 'identical' || id === 'per-fix') && !unstable) { record(c, null, 'control did not produce a baseline', null, null); continue; }
  log(`== ${c.id}: ${c.desc}`);
  const off = await logSwitches(`before ${c.id}`);
  if (off) { record(c, null, off, null, null); continue; }
  deadline = Date.now() + (c.timeoutS ?? Number(values['case-timeout'])) * 1000;
  const before = await counters();
  let r: Result | null = null, err: string | null = null;
  try { r = await c.run(); } catch (e) { err = String(e); }
  deadline = Infinity;
  record(c, r, err, before, await counters());
  if (err && /case timeout/.test(err)) { log('case timed out: stopping, game state unknown'); break; }
  if (newGameBad) break;
}
// a dialog no step polled, or a throw a case swallowed: the job still fails and names the title
if (strict) {
  await newGameDialogs().catch(() => {});
  if (newGameBad) record({ id: 'dialog', desc: 'only listed dialogs' }, null, newGameBad, null, null);
}

const retries = rcFailCheck(logFrom(0));
if (retries) record({ id: 'page-in-retries', desc: 'every rc-fail page-in succeeded before its save' }, { checks: [retries], saves: [] } as unknown as Result, null, null, null);

if (restoreHold && !await restoreHold()) record({ id: 'hold-restore', desc: 'the hold list is as found' }, null, 'the hold list was not restored', null, null);
await scriptOn('at the end', false);
if (SET.length) {
  const t = await tunablesRead(ag, SET, sleep, rawLog('at end'));
  log(`tunables at end: ${tunablesLine(SET, t)}`);
  if (t.off.length) record({ id: 'tunables-end', desc: 'switches still on at the end' }, null, `not on at the end: ${t.off.join(', ')}`, null, null);
  // unknown is no PASS: its own row, so a failed read is not read as a switch-off
  if (t.unread.length) record({ id: 'tunables-end-read', desc: 'switches read back at the end' }, null, `not read at the end (agent call failed, state unknown): ${t.unread.join(', ')}`, null, null);
}
// leave the game as found: fixes, build mode, speed, autopilot
try {
  if (/Build|Buy/.test((await ag('game_state')).result?.sub_state ?? '')) await ag('build_mode', { on: false });
  if (ready.fastreftable && typeof fix0.fastreftable === 'boolean') await ag('patches', { fastreftable: fix0.fastreftable });
  if (ready.cachedreflection && typeof fix0.cachedreflection === 'boolean') await ag('patches', { cachedreflection: fix0.cachedreflection });
  if (ready.footprint && fix0.footprintMode != null) await nx(`name=ts3native_footprintMode&value=${fix0.footprintMode}`);
  if (ready.compress && fix0.native) await nx(`name=ts3native_counters&offset=0x150&value=${fix0.native.compressMode}`);
  if (ready.flush && fix0.native) await nx(`name=ts3native_counters&offset=0x180&value=${fix0.native.flushMode}`);
  if (ready.routeasync) await get('native?routeasync=1').catch(() => null); // ready = on at start
  if (ready.discourage) await nx('name=ts3native_counters&offset=0x1074&value=1');
  await restoreAutonomy(true);
  if (ap0) await ag('autopilot', { enabled: ap0.enabled, speed: ap0.speed, dialogs: !strict && ap0.dialogs });
  const sp: Record<string, string> = { Normal: 'normal', Double: 'fast', Triple: 'ultra' };
  await ag('set_speed', { speed: sp[speed0] ?? 'pause' });
} catch (e) { log(`restore: ${e}`); }
await alive.check();
process.exit(writeMd(`${started} UTC ${world}, start save ${st.result.save_name}, build ${build}`) ? 1 : 0);

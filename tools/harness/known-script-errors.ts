// Known EA script errors (known-script-errors.json): matches a ScriptError_*.xml / ErrorTrap report by exception type +
// the top stack frames in order (+ optional `message` regex on the exception message). Only all-EA stacks can match: one
// frame from ts3fixes, ts3agent, NRaas or any other mod and the error is never known, except a ts3fixes hook pair (unhook):
// a Ts3Fixes.Fixes+*Hook*:<method> frame whose callee is EA's original body renamed <x>Orig (ts3fixes Patch) is dropped and
// that body counts as EA's <method>; a frame of the same hook class right above a folded one (a hook body calling its own
// helper, e.g. BuRouteHook:DoRoute -> AlwRoute -> RouteOrig) folds too; a hook frame without such a callee (a throw in our
// own code) still never matches. Callers report matches as 'known EA error <id> (ignored)' and count them.
// Triage for the queue job summary (triage, triageLines): mod report dumps (known-script-errors.json "dumps": a mod's own
// status / log text written as a ScriptError file, matched by its first line, never counted as a script error) and
// "Attempting to yield in a non-yielding context!" errors grouped by their top 3 frames, each group marked for a Ts3Fixes
// frame on the stack and paired with a "yieldrefuse:" line of the job's ts3native.log ([YieldRefuseDiag], docs/537 §40).
// Its output holds type and method names, counts and that log line only: never the xml's other text (Sim and user names).
//   node tools/harness/known-script-errors.ts <ScriptError.xml>... [--log <ts3native.log>]   per file: the known id, 'dump <id>' or 'unknown'; then the triage lines
//   node tools/harness/known-script-errors.ts --self-check
import { readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export type KnownError = { id: string; exception: string; frames: string[]; message?: string; why: string; first_seen: string; evidence: string[] };
const LIST = join(dirname(fileURLToPath(import.meta.url)), 'known-script-errors.json');
export const loadKnown = (path = LIST): KnownError[] => JSON.parse(readFileSync(path, 'utf8')).errors;

// EA game script namespaces (Sims3GameplaySystems/Objects, SimIFace, UI, ScriptCore, mscorlib)
const EA = /^(Sims3\.Gameplay|Sims3\.SimIFace|Sims3\.UI|ScriptCore|System)\./;

// '#0: 0x0003b callvirt   in Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony:CleanUp () ()'
export function parseScriptError(xml: string): { exception: string; message: string; frames: string[] } {
  const ex = xml.match(/^\s*([\w.]+(?:Exception|Error))\s*:[ \t]*(.*)$/m);
  const frames = [...xml.matchAll(/^#\d+:\s*0x[0-9a-f]+\s+(?:\S+\s+)?in\s+([^\s(]+)/gim)].map(m => m[1]);
  return { exception: ex?.[1] ?? '', message: (ex?.[2] ?? '').trim(), frames };
}

// NRaas ErrorTrap/Overwatch correction + dereferencing report: info lines only, no exception and no stack frame (not a script exception)
const DEREF: KnownError = { id: 'errortrap-deref-report', exception: '', frames: [], why: 'ErrorTrap correction/dereferencing report, no exception and no stack', first_seen: '2026-11-15', evidence: ['probe-out/script-errors-1115'] };

// a ts3fixes hook class frame, e.g. 'Ts3Fixes.Fixes+VclSubHook0:Run'
const HOOK = /^Ts3Fixes\.Fixes\+(\w*Hook\w*):(\w+)$/;
export function unhook(frames: string[]): string[] {
  const out: string[] = [];
  let folded = '';  // hook class of the frame just folded into out's last frame
  for (const f of frames) {
    const h = f.match(HOOK), prev = out[out.length - 1];
    if (h && prev && EA.test(prev) && (/Orig$/.test(prev) || h[1] === folded)) { out[out.length - 1] = prev.replace(/:\w+$/, ':' + h[2]); folded = h[1]; }
    else { out.push(f); folded = ''; }
  }
  return out;
}

export function matchKnown(xml: string, known: KnownError[] = loadKnown()): KnownError | undefined {
  const { exception, message, frames } = parseScriptError(xml);
  if (!exception && !frames.length && /^-- Dereferencing --\s*$/m.test(xml) && /^Potential Object Found:/m.test(xml)) return DEREF;
  const is = (f: string, want: string) => f === want || f.endsWith('.' + want);
  const fs = unhook(frames);
  return known.find(k => {
    return fs.length > 0 && fs.every(f => EA.test(f)) && k.exception === exception && (!k.message || new RegExp(k.message).test(message))
      && k.frames.length <= fs.length && k.frames.every((w, i) => is(fs[i], w));
  });
}

export type Dump = { id: string; head: string; why: string; first_seen: string; evidence: string[] };
export const loadDumps = (path = LIST): Dump[] => JSON.parse(readFileSync(path, 'utf8')).dumps ?? [];
// a mod report dump: the first text line (xml tags aside) matches a dump head, and the file has no exception line and no stack frame
export function matchDump(xml: string, dumps: Dump[] = loadDumps()): Dump | undefined {
  if (/^\s*#\d+:\s*0x[0-9a-f]+/im.test(xml) || parseScriptError(xml).exception) return undefined;
  const first = xml.split(/\r?\n/).map(l => l.replace(/^(\s*<[^>]*>)+/, '').trim()).find(Boolean) ?? '';
  return dumps.find(d => new RegExp(d.head).test(first));
}

export const YIELD_MSG = 'Attempting to yield in a non-yielding context!';
export type YieldGroup = { top: string[]; n: number; hook: boolean; refuse: string };
// 'Sims3.Gameplay.Services.Sims3.Gameplay.Services.Services:Simulate' -> 'Services:Simulate' (identifier characters only)
const shortFrame = (f: string) => f.replace(/[^\w.+:<>\[\],`]/g, '').replace(/^.*\.(?=[^.:]*:)/, '');
const methodTail = (s: string) => s.split(/[^\w]+/).filter(Boolean).slice(-2).join(':');
export function triage(xmls: string[], nativeLog = '', dumps: Dump[] = loadDumps()): { dumps: Record<string, number>; yields: YieldGroup[] } {
  const d: Record<string, number> = {}, groups = new Map<string, YieldGroup>();
  for (const x of xmls) {
    const dump = matchDump(x, dumps);
    if (dump) { d[dump.id] = (d[dump.id] ?? 0) + 1; continue; }
    const p = parseScriptError(x);
    if (!p.message.includes(YIELD_MSG)) continue;
    const top = p.frames.slice(0, 3).map(shortFrame), key = top.join(' < '), g = groups.get(key) ?? { top, n: 0, hook: false, refuse: '' };
    g.n++; g.hook ||= p.frames.some(f => /^Ts3Fixes\./.test(f)); groups.set(key, g);
  }
  // yieldrefuse.cpp: "yieldrefuse: EA yield refused #n (thread t): cause ...; depth ...; in <method> ip 0x..; records: ..." (method names
  // and numbers only). Per group the first unused line whose throwing method is the group's top frame, else the first unused line.
  const lines = nativeLog.split(/\r?\n/).filter(l => /^yieldrefuse: EA yield refused #\d+ /.test(l))
    .map(l => ({ text: l.replace(/^yieldrefuse: EA yield refused /, '').replace(/; records:.*$/, '').slice(0, 240), at: methodTail(/\bin (\S+) ip /.exec(l)?.[1] ?? ''), used: false }));
  for (const g of groups.values()) {
    const want = methodTail(g.top[0] ?? ''), same = lines.find(x => !x.used && want && x.at === want), l = same ?? lines.find(x => !x.used);
    if (l) { l.used = true; g.refuse = `${l.text} (${same ? 'same method' : 'next unused line'})`; }
  }
  return { dumps: d, yields: [...groups.values()] };
}
export function triageLines(t: ReturnType<typeof triage>): string[] {
  const out: string[] = [], dn = Object.values(t.dumps).reduce((a, b) => a + b, 0);
  if (dn) out.push(`${dn} mod report dump(s) written as ScriptError files: not exceptions, not counted (${Object.entries(t.dumps).map(([k, n]) => `${k} ${n}`).join(', ')})`);
  for (const g of t.yields) out.push(`yield in a non-yielding context x${g.n} at ${g.top.join(' < ') || '(no stack)'}; Ts3Fixes frame on the stack: ${g.hook ? 'yes' : 'no'}; yieldrefuse ${g.refuse || 'line: none in ts3native.log'}`);
  return out;
}

// only when run directly: save-matrix.ts imports this module
const argv = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url) ? process.argv.slice(2) : [];
if (argv[0] === '--self-check') {
  const assert = (await import('node:assert')).strict;
  const known = loadKnown();
  assert.ok(known.every(k => k.id && k.exception && k.frames.length && k.why && k.first_seen && k.evidence.length), 'every entry has id, exception, frames, why, first_seen, evidence');
  assert.equal(new Set(known.map(k => k.id)).size, known.length, 'unique ids');
  const fr = (n: string, op = 'callvirt') => `#X: 0x0003b ${op}   in ${n} () ()`;
  const wed = [
    'Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony:CleanUp',
    'Sims3.Gameplay.Autonomy.Sims3.Gameplay.Autonomy.Situation:Exit',
    'Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony+RouteToWeddingArch:OnRouteFailed',
    'Sims3.Gameplay.ActorSystems.Sims3.Gameplay.ActorSystems.InteractionQueue:DeQueue',
    'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:Simulate',
    'ScriptCore.ScriptCore.ScriptProxy:Simulate',
  ];
  const xml = (ex: string, frames: string[]) => `<NRaas.ErrorTrap>\n<Content>\n Lot Name: Sparkling Sands\n\n${ex}: A null value was found where an object instance was required.\n${frames.map((f, i) => fr(f, i === 1 ? '' : 'callvirt').replace('X', String(i))).join('\n')}\n\nLoaded Assemblies:\n Ts3Fixes\n NRaasErrorTrap: Version 100\n</Content>\n</NRaas.ErrorTrap>`;
  const nre = 'System.NullReferenceException';
  assert.deepEqual(parseScriptError(xml(nre, wed)).frames, wed);
  assert.equal(matchKnown(xml(nre, wed), known)?.id, 'ea-wedding-cleanup-nre', 'EA-only wedding stack is known');
  assert.equal(matchKnown(xml(nre, [...wed.slice(0, 4), 'Ts3Fixes.Ts3Fixes.Hooks:Run', ...wed.slice(4)]), known), undefined, 'a ts3fixes frame never matches');
  assert.equal(matchKnown(xml(nre, [...wed, 'NRaas.NRaas.ErrorTrap:Wrap']), known), undefined, 'an NRaas frame never matches');
  assert.equal(matchKnown(xml('System.InvalidCastException', wed), known), undefined, 'other exception type is not known');
  assert.equal(matchKnown(xml(nre, [wed[1], wed[0], ...wed.slice(2)]), known), undefined, 'frame order matters');
  // real 2026-11-16 13:44 stack (weddingarchkeep on): EA's body renamed OnRouteFailedOrig under the pass-through hook frame
  const hookWed = [wed[0], wed[1], wed[2] + 'Orig', 'Ts3Fixes.Fixes+WeddingArchKeepHook:OnRouteFailed', ...wed.slice(3)];
  assert.equal(matchKnown(xml(nre, hookWed), known)?.id, 'ea-wedding-cleanup-nre', 'stack through the WeddingArchKeepHook pass-through is known');
  assert.equal(matchKnown(xml(nre, hookWed.map(f => f.replace('WeddingArchKeepHook', 'WeddingArchKeep'))), known), undefined, 'a non-hook Ts3Fixes frame above an Orig body never matches');
  assert.equal(matchKnown(xml(nre, hookWed.map(f => f.replace('Ts3Fixes.Fixes+', 'Ts3Agent.Fixes+'))), known), undefined, 'a hook-named frame outside Ts3Fixes never matches');
  // weddingcleanup on and EA's body still throws: CleanUpOrig under the WeddingCleanupHook pass-through frame (no catch in the hook)
  const cleanWed = [wed[0] + 'Orig', 'Ts3Fixes.Fixes+WeddingCleanupHook:CleanUp', ...hookWed.slice(1)];
  assert.equal(matchKnown(xml(nre, cleanWed), known)?.id, 'ea-wedding-cleanup-nre', 'stack through both wedding pass-through hooks is known');
  assert.equal(matchKnown(xml(nre, [wed[0] + 'Orig', 'Ts3Fixes.Fixes+WeddingCleanupHook:WcuThrowLog', ...hookWed.slice(1)]), known), undefined, 'a throw from inside our hook body never matches');
  assert.equal(matchKnown(xml(nre, hookWed.filter(f => !f.includes('Ts3Fixes'))).replace('System.NullReferenceException', 'System.InvalidCastException'), known), undefined, 'hook stack, other exception is not known');
  assert.equal(matchKnown('<Content>Destroyed Object Found: Glass</Content>', known), undefined, 'no stack, not known');
  // household book carry error: real frames (probe-out 2026-10-11 all EA; 2026-11-12 through BookHandQueueHook)
  const ae = 'System.ApplicationException';
  const book = "Lala Angelista: Interaction Sims3.Gameplay.Objects.Bookshelf_ReadSomething left an object in the Sim's hand with no carry state machine: Sims3.Gameplay.Objects.BookGeneral";
  const plate = "Lala Angelista: Interaction Sims3.Gameplay.Objects.Plumbing.Sink+WashDishes left an object in the Sim's hand with no carry state machine: Sims3.Gameplay.Objects.CookingObjects.Plate";
  const iq = 'Sims3.Gameplay.ActorSystems.Sims3.Gameplay.ActorSystems.InteractionQueue:';
  const tail = [iq + 'ProcessOneInteraction', 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:DoInteraction', 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const eaBook = [iq + 'OnError', iq + 'PutDownCarriedObjects', ...tail];
  const hookBook = [iq + 'OnError', iq + 'PdcoOrig', 'Ts3Fixes.Fixes+BookHandQueueHook:PutDownCarriedObjects', ...tail];
  const bx = (msg: string, frames: string[]) => xml(ae, frames).replace(`${ae}: A null value was found where an object instance was required.`, `${ae}: ${msg}`);
  assert.equal(parseScriptError(bx(book, eaBook)).message, book, 'message parsed');
  assert.equal(matchKnown(bx(book, eaBook), known)?.id, 'ea-book-carry-no-statemachine', 'all-EA book carry stack is known');
  assert.equal(matchKnown(bx(book, hookBook), known)?.id, 'ea-book-carry-no-statemachine', 'stack through the BookHandQueueHook pass-through is known');
  assert.equal(matchKnown(bx(plate, eaBook), known), undefined, 'same stack, Plate (not BookGeneral) is not known');
  assert.equal(matchKnown(bx(book, [...hookBook, 'NRaas.NRaas.ErrorTrap:Wrap']), known), undefined, 'a mod frame never matches, hook pair or not');
  assert.equal(matchKnown(xml(nre, [...wed.slice(0, 4), 'Ts3Fixes.Fixes+BookHandQueueHook:PutDownCarriedObjects', ...wed.slice(4)]), known), undefined, 'a hook frame whose callee is not an Orig body never matches');
  // follower vehicle NRE: real frames (probe-out 2026-10-16 all EA via the LynMods visit; 2026-11-16 through VclSubHook0; 2026-11-11 through GoHomeHook)
  const A = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.', lyn = 'Sims3.Gameplay.Objects.LynMods.StudentUnionLibrary.Sims3.Gameplay.Objects.LynMods.StudentUnionLibrary.VisitCommunityLotLabLecture:';
  const veh = [A + 'Sim:GetOwnedAndUsableVehicle', A + 'Sim:GetOwnedAndUsableVehicle', A + 'SimRoutingComponent:CanBePreferredLeader', A + 'SimRoutingComponent:GetProperLeader', A + 'SimRoutingComponent:CreateGoHereWithInteractionInstance', A + 'SimRoutingComponent:DoRouteWithFollowers', A + 'Sim:DoRouteWithFollowers'];
  const run = ['Sims3.Gameplay.Interactions.Sims3.Gameplay.Interactions.InteractionInstance:RunInteractionWithoutCleanup', ...tail];
  assert.equal(matchKnown(xml(nre, [...veh, lyn + 'Run', ...run]), known)?.id, 'ea-follower-vehicle-nre', 'all-EA follower vehicle NRE is known');
  assert.equal(matchKnown(xml(nre, [...veh, lyn + 'RunOrig', 'Ts3Fixes.Fixes+VclSubHook0:Run', ...run]), known)?.id, 'ea-follower-vehicle-nre', 'through the VclSubHook0 pass-through is known');
  assert.equal(matchKnown(xml(nre, [...veh, 'Sims3.Gameplay.Core.Sims3.Gameplay.Core.GoHome:RunOrig', 'Ts3Fixes.Fixes+GoHomeHook:Run', ...run]), known)?.id, 'ea-follower-vehicle-nre', 'through the GoHomeHook pass-through is known');
  // boat GetOutOntoLand SacsErrorException (from b1ad06dab; real frames: EA-only probe-out 2026-10-17..11-10; through BoatGetOutDiagHook 2026-11-15)
  const sacs = 'Sims3.SimIFace.SacsErrorException';
  const smc = 'Sims3.SimIFace.Sims3.SimIFace.StateMachineClient:RequestState', boat = 'Sims3.Gameplay.Objects.Vehicles.Sims3.Gameplay.Objects.Vehicles.Boat:';
  const eaBoat = [smc, smc, boat + 'GetOutOntoLand', boat + 'GetOut', boat + 'GetOut', boat + 'GetOut', ...tail];
  const hookBoat = [smc, smc, boat + 'GetOutOntoLand', boat + 'GetOutOrig', 'Ts3Fixes.Fixes+BoatGetOutDiagHook:GetOut', boat + 'GetOut', boat + 'GetOut', ...tail];
  const sx = (frames: string[]) => xml(nre, frames).replace(`${nre}: A null value was found where an object instance was required.`, `${sacs}: `);
  assert.equal(matchKnown(sx(eaBoat), known)?.id, 'ea-boat-getout-onto-land-sacs', 'all-EA boat SACS stack is known');
  assert.equal(matchKnown(sx(hookBoat), known)?.id, 'ea-boat-getout-onto-land-sacs', 'boat SACS stack through BoatGetOutDiagHook is known');
  assert.equal(matchKnown(xml(nre, hookBoat), known), undefined, 'boat stack with an NRE (the guard case) is not known');
  assert.equal(matchKnown(sx([smc, smc, boat + 'GetOutIntoWater', ...tail]), known), undefined, 'other boat frame is not known');
  // the same boat SACS on a route through BuRouteHook (real 2026-12-01 frames): DoRoute calls its helper AlwRoute, which calls RouteOrig
  const src = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.SimRoutingComponent:';
  const buRoute = [src + 'RouteOrig', 'Ts3Fixes.Fixes+BuRouteHook:AlwRoute', 'Ts3Fixes.Fixes+BuRouteHook:DoRoute', 'Sims3.Gameplay.Abstracts.Sims3.Gameplay.Abstracts.GameObject:DoRoute', ...tail];
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute]), known)?.id, 'ea-boat-getout-onto-land-sacs', 'a hook body and its helper of one class (BuRouteHook DoRoute over AlwRoute) fold');
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute.map(f => f.replace('BuRouteHook:DoRoute', 'BuRouteHelper:DoRoute'))]), known), undefined, 'a non-hook ts3fixes frame above a folded helper never matches');
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute.map(f => f.replace('BuRouteHook:DoRoute', 'SflRouteHook:DoRoute'))]), known), undefined, 'a hook frame of another class above a folded helper never matches');
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute.slice(1)]), known), undefined, 'a hook helper with no Orig callee never matches');
  // boat GetOutIntoWater SacsErrorException (real frames: EA-only probe-out 2026-10-19..11-09; through BoatGetOutDiagHook 2026-11-17)
  const water = [smc, smc, boat + 'DoSpecificBoatStateMachineBehaviorOnGetOutIntoWater', boat + 'GetOutIntoWater'];
  assert.equal(matchKnown(sx([...water, boat + 'GetOut', boat + 'GetOut', 'Sims3.Gameplay.Objects.Vehicles.Boat+GetOutOfBoat:Run', ...tail]), known)?.id, 'ea-boat-getout-into-water-sacs', 'all-EA boat water SACS stack is known');
  assert.equal(matchKnown(sx([...water, boat + 'GetOutOrig', 'Ts3Fixes.Fixes+BoatGetOutDiagHook:GetOut', boat + 'GetOut', 'Sims3.Gameplay.Objects.Vehicles.Boat+GetOutOfBoat:Run', ...tail]), known)?.id, 'ea-boat-getout-into-water-sacs', 'boat water SACS through BoatGetOutDiagHook is known');
  assert.equal(matchKnown(xml(nre, [...water, boat + 'GetOut', ...tail]), known), undefined, 'boat water stack with an NRE is not known');
  assert.equal(matchKnown(xml(nre, [veh[0], ...veh.slice(2), lyn + 'Run', ...run]), known), undefined, 'GetOwnedAndUsableVehicle not from CanBePreferredLeader is not known');
  // ErrorTrap deref report (real 2026-11-15 shape): known; with a stack it is judged by the stack
  const deref = '<NRaas.ErrorTrap>\n<Content>\n\n-- Correction Logs --\n\nDestroyed Object Found: Sims3.Gameplay.Objects.CookingObjects.PlateServing\n\n\n-- Dereferencing --\n\nPotential Object Found: Sims3.Gameplay.Core.SocialJigOnePerson (ID=0x1, W=False, I=False)\n  Reference Continue: Sims3.Gameplay.Roles.RolePaparazzi+FollowCelebrity mJig\n    UNHANDLED Reference: Sims3.SimIFace.World+FindGoodLocationParams PlacementCheckFunc\n\nLoaded Assemblies:\n System\n</Content>\n</NRaas.ErrorTrap>';
  assert.equal(matchKnown(deref, known)?.id, 'errortrap-deref-report', 'deref report is known');
  const hdr = '<Content>\n-- Dereferencing --\nPotential Object Found: X';
  assert.equal(matchKnown(xml(nre, [...wed, 'NRaas.NRaas.ErrorTrap:Wrap']).replace('<Content>', hdr), known), undefined, 'real mod exception is not rescued by deref text');
  assert.equal(matchKnown(xml('System.InvalidCastException', wed).replace('<Content>', hdr), known), undefined, 'real unknown exception is not rescued by deref text');
  assert.equal(matchKnown('<Content>\n-- Dereferencing --\nno object</Content>', known), undefined, 'header without Potential Object is not known');
  // world-quit teardown race of an in-session reload (real 2026-11-30 frames and messages)
  const msg = (x: string, m: string) => x.replace('A null value was found where an object instance was required.', m);
  const sim = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:';
  const simTail = [sim + 'DoInteraction', sim + 'Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const nse = 'System.NotSupportedException', yieldMsg = 'Attempting to yield in a non-yielding context!';
  const exitSlot = ['Sims3.Gameplay.Abstracts.Sims3.Gameplay.Abstracts.GameObject:FindAvailableExitSlot',
    'Sims3.Gameplay.Objects.Seating.Sims3.Gameplay.Objects.Seating.ChairBarStool:StateMachineStandAndExit',
    'Sims3.Gameplay.InteractionsShared.Sims3.Gameplay.InteractionsShared.Stand:Run',
    'Sims3.Gameplay.Interactions.Sims3.Gameplay.Interactions.InteractionInstance:RunInteractionWithoutCleanup',
    'Sims3.Gameplay.ActorSystems.Sims3.Gameplay.ActorSystems.InteractionQueue:ProcessOneInteraction', ...simTail];
  assert.equal(matchKnown(msg(xml(nse, exitSlot), yieldMsg), known)?.id, 'ea-worldquit-exitslot-yield', 'all-EA bar stool exit-slot yield at world quit is known');
  assert.equal(matchKnown(msg(xml(nse, exitSlot), 'Specified method is not supported.'), known), undefined, 'another NotSupportedException message is not known');
  const loopMsg = 'Attempt to call LoopIdle from another thread: 0x0000000000000000 != 0x48ee0034e9d68570 (no sync target)';
  const idle = [sim + 'IdleOrig', 'Ts3Fixes.Fixes+LoopIdleBridgeHook:IdleOrig', 'Ts3Fixes.Fixes+NpIdleHook:IdleOrig',
    'Ts3Fixes.Fixes+QwIdleHook:IdleOrig', 'Ts3Fixes.Fixes+RwIdleHook:LoopIdle', ...simTail];
  assert.equal(matchKnown(msg(xml(ae, idle), loopMsg), known)?.id, 'ea-worldquit-loopidle-no-task', 'the four stacked idle hooks fold into EA LoopIdle');
  assert.equal(matchKnown(msg(xml(ae, [sim + 'LoopIdle', ...simTail]), loopMsg), known)?.id, 'ea-worldquit-loopidle-no-task', 'all-EA LoopIdle stack is known');
  assert.equal(matchKnown(msg(xml(ae, idle), loopMsg.replace('0x0000000000000000', '0x48ee0034e9d68571')), known), undefined, 'a real cross-thread call (a task id, not 0) is not known');
  assert.equal(matchKnown(msg(xml(ae, idle.map(f => f.replace('NpIdleHook:', 'NpIdle:'))), loopMsg), known), undefined, 'a non-hook ts3fixes frame in the idle chain never matches');
  // mod report dumps: the first lines the mods' report writers produce (their format strings), with and without an xml wrapper
  const dumps = loadDumps();
  assert.ok(dumps.length >= 1 && dumps.every(x => x.id && x.head && x.why && x.first_seen && x.evidence.length) && new Set(dumps.map(x => x.id)).size === dumps.length, 'every dump has id, head, why, first_seen, evidence');
  const status = '===== WishVariety status =====\nWishVariety 3.04: ledger connected, log on\nhousehold: Some Player Sim, wishes 3\n===== end of status =====\n';
  const wishLog = '<?xml version="1.0" encoding="utf-8"?>\n<ScriptError>\n<Content>===== WishVariety wish log (periodic) ===== engine 3.04\n-- last 2 events --\n12:01 Some Player Sim wish shown\n===== end of wish log =====\n</Content></ScriptError>';
  assert.equal(matchDump(status, dumps)?.id, 'wishvariety-dump'); assert.equal(matchDump(wishLog, dumps)?.id, 'wishvariety-dump', 'behind xml tags');
  // LagScope's reports are LagScope_<kind>_*.xml files (its OpenReport: the game's export-file call), not ScriptError files: not listed
  assert.equal(matchDump('===== LagScope 2.64 quit report =====\nframes 100\n', dumps), undefined);
  assert.equal(matchDump('===== OtherMod status =====\n', dumps), undefined, 'a mod that is not listed still counts');
  assert.equal(matchDump('note\n' + status, dumps), undefined, 'the head must be the first text line');
  assert.equal(matchDump(status + fr('Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:Simulate').replace('X', '0') + '\n', dumps), undefined, 'a stack frame: a real error, never a dump');
  assert.equal(matchDump(status + 'System.NullReferenceException: x\n', dumps), undefined, 'an exception line: never a dump');
  assert.equal(matchDump(xml(nre, wed), dumps), undefined); assert.equal(matchKnown(status, known), undefined, 'a dump is not a known EA error either');
  assert.equal(matchDump(status, []), undefined, 'mutation: without the allowlist the same file is not excused');
  // yield triage: the 2026-11-29 shape (Services.Simulate sim_sleep from ScriptProxy.Simulate, docs/537 §40) and the bar stool stack above
  const svc = ['Sims3.Gameplay.Services.Sims3.Gameplay.Services.Services:Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const yx = (frames: string[]) => msg(xml(nse, frames), yieldMsg);
  const refuse = (n: number, m: string) => `yieldrefuse: EA yield refused #${n} (thread 4242): cause state+0x148 clear (not a yieldable state); depth (state+0x140) 1, state+0x148 0; in ${m} ip 0x37; records: [0] fin=0 ${m} [1] fin=0 ScriptCore.ScriptProxy:Simulate`;
  const log = ['ts3native 0.36.309-m1203 x', refuse(1, 'Sims3.Gameplay.Abstracts.GameObject:FindAvailableExitSlot'), 'gcsize: gc=1', refuse(2, 'Sims3.Gameplay.Services.Services:Simulate')].join('\r\n');
  const hooked = [exitSlot[0], exitSlot[1] + 'Orig', 'Ts3Fixes.Fixes+BarStoolHook:StateMachineStandAndExit', ...exitSlot.slice(2)];
  const tri = triage([yx(svc), status, yx(svc), yx(hooked), xml(nre, wed), wishLog], log, dumps);
  assert.deepEqual(tri.dumps, { 'wishvariety-dump': 2 });
  assert.deepEqual(tri.yields.map(g => [g.top.join(' < '), g.n, g.hook]), [['Services:Simulate < ScriptProxy:Simulate', 2, false], ['GameObject:FindAvailableExitSlot < ChairBarStool:StateMachineStandAndExitOrig < Fixes+BarStoolHook:StateMachineStandAndExit', 1, true]]);
  assert.match(tri.yields[0].refuse, /^#2 \(thread 4242\): cause state\+0x148 clear .* in Sims3\.Gameplay\.Services\.Services:Simulate ip 0x37 \(same method\)$/, 'paired by the throwing method, records cut');
  assert.match(tri.yields[1].refuse, /^#1 .*FindAvailableExitSlot ip 0x37 \(same method\)$/);
  const lines = triageLines(tri);
  assert.equal(lines.length, 3); assert.match(lines[0], /^2 mod report dump\(s\) .* not counted \(wishvariety-dump 2\)$/);
  assert.match(lines[1], /^yield in a non-yielding context x2 at Services:Simulate < ScriptProxy:Simulate; Ts3Fixes frame on the stack: no; yieldrefuse #2 /); assert.match(lines[2], /x1 at GameObject:FindAvailableExitSlot .* Ts3Fixes frame on the stack: yes; /);
  assert.ok(!lines.join('\n').includes('Some Player Sim') && !lines.join('\n').includes('Sparkling Sands'), 'no name or lot from the xml reaches the summary');
  const noLog = triage([yx(svc), yx(hooked)], refuse(7, 'Other.Type:Method'), dumps);
  assert.match(noLog.yields[0].refuse, /^#7 .* \(next unused line\)$/); assert.equal(noLog.yields[1].refuse, '', 'one log line pairs once');
  assert.match(triageLines(noLog)[1], /yieldrefuse line: none in ts3native\.log$/);
  assert.deepEqual(triage([xml(nre, wed)], log, dumps), { dumps: {}, yields: [] }, 'another exception is not grouped');
  console.log('known-script-errors self-check: PASS');
} else if (argv.length) {
  const known = loadKnown(), li = argv.indexOf('--log'), logFile = li >= 0 ? argv[li + 1] : undefined, files = argv.filter((a, i) => a !== '--log' && (li < 0 || i !== li + 1));
  const xmls = files.map(f => readFileSync(f, 'utf8'));
  files.forEach((f, i) => { const dump = matchDump(xmls[i]); console.log(`${f}: ${dump ? 'dump ' + dump.id : matchKnown(xmls[i], known)?.id ?? 'unknown'}`); });
  for (const l of triageLines(triage(xmls, logFile ? readFileSync(logFile, 'utf8') : ''))) console.log(l);
}

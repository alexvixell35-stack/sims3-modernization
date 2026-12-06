// Known EA script errors (known-script-errors.json): matches a ScriptError_*.xml / ErrorTrap report by exception type +
// the top stack frames in order (+ optional `message` regex on the exception message). Only all-EA stacks can match: one
// frame from ts3fixes, ts3agent, NRaas or any other mod and the error is never known, except a ts3fixes hook pair (unhook):
// a Ts3Fixes.Fixes+*Hook*:<method> frame whose callee is EA's original body renamed <x>Orig (ts3fixes Patch) is dropped and
// that body counts as EA's <method>; a frame of the same hook class right above a folded one (a hook body calling its own
// helper, e.g. BuRouteHook:DoRoute -> AlwRoute -> RouteOrig) folds too; a hook frame without such a callee (a throw in our
// own code) still never matches. Callers report matches as 'known EA error <id> (ignored)' and count them.
//   node tools/harness/known-script-errors.ts <ScriptError.xml>...   print the known id (or 'unknown') per file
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

// WishVariety, a player mod, writes its status and wish logs as ScriptError_*.xml: a `===== WishVariety ... =====` first line,
// no exception and no stack frame (not a script exception)
const WISHVARIETY: KnownError = { id: 'wishvariety-report', exception: '', frames: [], why: 'WishVariety status or wish log written as a ScriptError file, no exception and no stack', first_seen: '2026-12-06', evidence: ['rewind-multi-1206 bp-rewind-multi: a ===== WishVariety status ===== file at the first load'] };

export function matchKnown(xml: string, known: KnownError[] = loadKnown()): KnownError | undefined {
  const { exception, message, frames } = parseScriptError(xml);
  if (!exception && !frames.length && /^-- Dereferencing --\s*$/m.test(xml) && /^Potential Object Found:/m.test(xml)) return DEREF;
  if (!exception && !frames.length && /^===== WishVariety [^\n=]+=====/.test(xml)) return WISHVARIETY;
  const is = (f: string, want: string) => f === want || f.endsWith('.' + want);
  const fs = unhook(frames);
  return known.find(k => {
    return fs.length > 0 && fs.every(f => EA.test(f)) && k.exception === exception && (!k.message || new RegExp(k.message).test(message))
      && k.frames.length <= fs.length && k.frames.every((w, i) => is(fs[i], w));
  });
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
  assert.equal(matchKnown('===== WishVariety status =====\nversion engine v3.07\n-- CURRENT WISH FEEDS --\n', known)?.id, 'wishvariety-report', 'a WishVariety status file is a report');
  assert.equal(matchKnown('===== WishVariety wish log (periodic) ===== engine v3.07\nsim day 14, 12:13\n', known)?.id, 'wishvariety-report', 'a WishVariety wish log is a report');
  assert.equal(matchKnown(`===== WishVariety status =====\n${xml(nre, wed)}`, known)?.id, 'ea-wedding-cleanup-nre', 'an exception in the same file is still judged as one');
  assert.equal(matchKnown(`===== WishVariety status =====\n${xml(nre, ['WishVariety.Engine:Sweep'])}`, known), undefined, 'a WishVariety stack is never a report');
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
  // the world lot's Simulate at a main_menu world quit (real 2026-12-06 frames)
  const lotSim = ['Sims3.Gameplay.Core.Sims3.Gameplay.Core.Lot:Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  assert.equal(matchKnown(msg(xml(nse, lotSim), yieldMsg), known)?.id, 'ea-worldquit-lot-simulate-yield', 'world lot Simulate yield at world quit is known');
  assert.equal(matchKnown(msg(xml(nse, ['Sims3.Gameplay.Core.Sims3.Gameplay.Core.Lot:DoSomething', ...lotSim]), yieldMsg), known), undefined, 'a deeper lot frame on top is not this race');
  console.log('known-script-errors self-check: PASS');
} else if (argv.length) {
  const known = loadKnown();
  for (const f of argv) console.log(`${f}: ${matchKnown(readFileSync(f, 'utf8'), known)?.id ?? 'unknown'}`);
}

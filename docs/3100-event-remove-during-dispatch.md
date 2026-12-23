# 3100. Event listeners removed or dropped during a dispatch (evremoveskip, evthrowkeep, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/EvRemove.cs`, check `Fixes.EvRemoveCheck
run|result|keepresult` (`EvRemoveChecks.cs`).

| switch | tuning | default | counters |
|---|---|---|---|
| `evremoveskip` | `kEvRemoveSkip` | ON: EA bug fix, exact for every listener that was not removed | 32200-32204 (32205-32207 spare) |
| `evthrowkeep` | `kEvThrowKeep` | off: risk, see below | 32208-32211 (32212-32215 spare) |

## What EA's code does

- [verified, decompiled `EventTracker.ProcessEvent`] a dispatch pushes the listener list of (event id, actor key) on
  `mActiveList` and walks it by index up to the count it had at the start. Then the same for the global list (key 0).
- [verified, `EventTracker.RemoveListener(List, EventListener)`] a removal from a list that is on `mActiveList` is only
  queued in `mRemoveList`; the queue is applied after the walk. The walk never reads the queue. So when listener 1's
  callback removes listener 2 of the same event and key (its owner was cancelled, completed or disposed by what
  listener 1 did), listener 2 is still called for this event, on an owner that was just torn down.
- [verified, the walk's `catch (Exception)`] a listener whose `DoesEventApply` or `ProcessEvent` throws is removed, for
  the rest of the session, with no log line. Listeners that are added once at world start (career job feeds, story
  progression notices, reward and trait listeners) are then dead until the next load.

[inferred] Which owners hit the first case in play is not measured: a wish node removed when a sibling completes, and
opportunity or situation listeners after `RemoveAllListeners`, are the candidates. Counter 32202 measures it.

## evremoveskip

Two method-body swaps, `EventTracker.RemoveListener(EventListener)` and `RemoveListener(List, EventListener)`. Nothing
is added to the per-event path: no hook on `ProcessEvent`, `SendEvent` or `DoesEventApply`.

When a listener is removed from a list that is being walked and it is in that list, its place is given to one shared
no-op listener (the "tomb", whose `DoesEventApply` answers false), and EA's body queues the tomb's removal in place of
the listener's. The list keeps its length and order, so EA's walk runs unchanged; after the walk EA's own queue takes
the tomb out (one tomb per queued pair).

- Same as EA: every listener that was not removed (same calls, same order); a removal outside a walk; a removal of a
  listener that is not in the list yet (its add is still queued) or no longer (a second removal); a remove followed by
  a re-add in the same dispatch (the listener ends registered once, at the end of the list).
- Different by design: the removed listener is not called again in this dispatch (also not by a nested send of the same
  event), and `ContainsListener` answers false for it at once instead of after the walk.
- The public overload's hook only counts its call depth, which tells a removal by other code from the walk's own.
- The tomb lives in the list only until the outermost walk of that list ends. `EventTracker` is not saved.

## evthrowkeep (off)

The walk's catch reaches the hook with a listener that has no `CompletionEvent`, outside the public `RemoveListener`.
With the switch on the hook refuses that removal for the listener's first two throws (EA's "Keep" answer) and writes
one line `evthrowkeep: listener <type.method> on <event id> threw (n of 3), kept` (40 lines at most per session); the
third throw removes it as EA does at the first. The count is per listener object and total, not "in a row": the hook
cannot see a call that did not throw.

Risk, the reason it is off: a callback that throws half way has already done part of its work and now does it up to
three times; a listener whose owner is gone throws three times instead of once. It needs a census of which listeners
throw in normal play (counter 32208 counts them while the switch is off) before it goes on. The switch is read at run
time once the hooks are armed, which they are whenever `evremoveskip` (on) or this switch is on at load.

Overlap: `wishfeedbackkeep` (docs/623 §2) and `hudselectkeep` catch the throw inside their own callbacks, so those
listeners never reach the walk's catch; the three switches do not interact. `dnpdisposelistener` / `seasondup`
(`ListenerFixes.cs`) swap `EventTracker.AddListener`, `eventcost` swaps `ProcessEvent`: different methods. The orphan
listener sweeps (docs/654 and `DeadSimHolders.cs`, `SeasonListenerLeak.cs`, `PerfJobMissedListener.cs`) read
`mListeners` and remove through the public `RemoveListener`; a tomb they meet is an `EventListener` with no owner and
event id `kEventNone`, and none of them selects on that.

## Counters

| slot | meaning |
|---|---|
| 32200 | evremoveskip would: a listener removed by other code during a walk, runtime switch off (upper bound: it is still called only if the walk had not passed it) |
| 32201 | the same with the switch on: place given to the tomb |
| 32202 | calls EA would have made to a removed listener (the walk reached a tomb) |
| 32203 | errors |
| 32204 | removals by the walk itself (callback answered Remove, or threw) tombed |
| 32208 | evthrowkeep would: a listener dropped after a throw, switch off |
| 32209 | kept after a throw |
| 32210 | dropped at the third throw |
| 32211 | errors |

## Forced repros

Agent step `evremove_force` (`ForceEvRemoveHandlers.cs`), public `EventTracker` calls only, on `kTextureCompositorUsed`
(no sender, listener, wish primitive or data row in the game).

- `evremoveskip-force`, queue `tools/harness/queues/force-evremoveskip-1222.json`: listeners A, B, C; A's callback removes
  B; one send. Off: `verdict: BROKEN` (B called once, would 32200 +1). On: `verdict: FIXED` (B not called, C called once,
  32201 +1, 32202 +1).
- `evthrowkeep-force`, queue `tools/harness/queues/force-evthrowkeep-1222.json`: one listener that always throws, three
  sends. Off: registered after the sends 0,0,0 (would 32208 +1). On: 1,1,0 (32209 +2, 32210 +1).

Not covered: a real owner (wish node, opportunity) on either path.

## Not built from the same leads (events leads C1, C4, C5)

- Target index for `kEventObjectDisposed` listeners (C1): every exact design needs either a rewrite of the whole
  `ProcessEvent` body (walk, queued adds and removes, wish drain, life events) or moving targeted listeners to another
  bucket, which changes the call order against untargeted listeners and collides with `RemoveSimReferences`. The saving
  is one virtual call per targeted listener per disposal; reading `EventTracker`'s private state by reflection per
  event costs more than that. Not a minimal patch, so not built.
- Loop details (C4): the id re-test sits inside EA's walk, `Remove(list[0])` finds index 0 at once, and
  `RunTestHarnessFunctions` already returns on its first line. No hook can make these cheaper than they are.
- Empty per-id dictionaries after `RemoveSimReferences` (C5): bounded by the number of event ids; the cost is one
  failed lookup for an event of such an id. Not worth a swap on the Sim-destroy path.

## Larger worlds

The hooks run per listener removal, not per event or per Sim; nothing scales with the world.

## Install order of the hooks (2026-12-23)

Both `EventTracker.RemoveListener` overloads used to be hooked from `ApplyTuned`. In the logged load `Patch` refused them as "already
compiled": something calls them before that point (who does was not looked for; EA's start-up runs before our `ApplyTuned`). So neither
switch did anything. The hooks now go in from `Apply`, always, and pass every removal on to EA until `ApplyEvRemove` arms them; `AddListener`
is hooked from there too and was accepted in all 267 logged loads. Not run in game since this change; the applied log must say
`EventTracker.RemoveListener: ok` twice, and the check line `hooked True`.

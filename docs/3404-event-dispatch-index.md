# 3404. Event dispatch tests every listener in the list (evindex)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `evindex` (tuning `kEvIndex`), default ON. Counters 34040-34044 (block 34040-34049). Code: `mods/ts3fixes/src/EvIndex.cs`. Lead: events C1 (perf).

## 1. Cause [verified, decompiled]

`EventTracker.ProcessEvent` walks two lists: the listener list for the event's actor key, then the global list (key 0). It calls the virtual `DoesEventApply` on every listener in them.

The base test is `e.Id == mEventId && (mTargetObject == null || e.TargetObject == mTargetObject)`. Only `ChallengeListener` overrides it. A listener's target is set only in its constructor.

`GameObject.Dispose` sends `kEventObjectDisposed` with no actor, so all object-disposed listeners sit in one global list. Most of them have a target: active-career jobs, academic careers, opportunities with a target object, parked cars, wedding arches, makeovers and TV data discs. Each one can match only its own object, yet every disposal tests all of them, and a lot unload disposes about 10^4 objects. Other ids with many targeted listeners behave the same way.

## 2. Fix

A swap of the private `ProcessEvent`, installed only when the switch is on at load. When the event's actor list or global list has at least 12 listeners, the hook walks the event itself. Smaller cases run the stub, which is EA's body (or the `eventcost` diagnostics hook).

Per list, the hook keeps an index. The index is rebuilt when the list's `List._version` or `Count` changes. It records:

- the positions of base-test listeners with a target, keyed by that target;
- the positions of all other listeners (no target, an overriding `DoesEventApply`).

The walk visits the event target's positions plus the "other" positions, merged in list order. So the listeners called, and their order, are EA's. Each listener is read from the list when its position is reached, so a listener that `evremoveskip` replaced in place is seen as it is now. `DoesEventApply` is still called on every visited listener.

The rest of the walk is EA's:

- the list is pushed on `mActiveList` during its walk;
- `Remove` and throws go through EA's private `RemoveListener(List, EventListener)`, bound as a delegate, so `evremoveskip` and `evthrowkeep` see the same calls;
- queued adds and removals are flushed, empty lists are cleaned up;
- then come the wish-manager drain, `LifeEventManager.SendLifeEvent` and the dynamic-challenge harness call.

The only difference from EA: listeners whose target is another object are no longer asked `DoesEventApply`, a question they would answer false. Performance beyond EA's own result is allowed, per the user's rule of 2026-12-22.

The index table is capped at 4096 lists; it is cleared past that, because lists the tracker drops are not seen.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34040 | would: dispatches the index would take, runtime switch off |
| 34041 | indexed dispatches |
| 34042 | errors before the walk (EA's body then ran) |
| 34043 | listener tests skipped |
| 34044 | index rebuilds |

## 4. Repro

`evindex-force` (queue `force-evindex-1222`), agent step `evindex_force`. The step adds 35 listeners of its own on an id nothing listens to: 30 with Sim B as target, 2 with Sim A, and 3 without a target, one of which answers Remove. It then sends the event to A twice.

Both arms must call `u0 a0 u1 a1 u2`, then `u0 a0 a1 u2`.

- Off arm: EA's full walk, `verdict: BROKEN`.
- On arm: indexed walk with 60 tests skipped, `verdict: FIXED`.
- Different calls in either arm: `verdict: WRONG`.

Timing on a lot unload still has to be measured in game.

## 5. Overlap and stacking

- `eventcost` (docs/545 §5, diagnostics, off by default) swaps the same method. `evindex` is applied later, so it is the outer hook. With both on, `eventcost` times only the dispatches `evindex` passes on.
- `evremoveskip` and `evthrowkeep` swap `RemoveListener` and still run, because the hook calls that method.
- NRaas and simler90 were not checked.

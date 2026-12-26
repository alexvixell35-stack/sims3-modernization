# 2903. Wish node life: promised retest, killed nodes, complete-before-timeout (2026-12-22)

Status: built from decompiled code, NOT RUN in game. Branch `fix/wishnodelife`. Code: `mods/ts3fixes/src/WishNodeLife.cs`,
forced repros `WishNodeLifeChecks.cs`. Counters 30460-30467 (docs/registry.md). Leads B7, B9, B10, B11 of the 12-22 deep wish
research. Lines below are the decompiled `Sims3.Gameplay.DreamsAndPromises` files (M = DreamsAndPromisesManager.cs,
A = ActiveDreamNode.cs).

## 1. Switches

| Switch | Default | Hook | What |
|---|---|---|---|
| `wishpromisedretest` | ON (restores EA intent) | `DreamsAndPromisesManager.RetestNode` | promised wish not dropped at the 2 h retest while its Sim subject is only not contactable |
| `wishkillremove` | ON (restores EA intent, stability) | `ActiveDreamNode.Update` | killed, unpromised, non-root node with SatisfyTime 0 times out |
| `wishcompletefirst` | ON (restores EA intent) | `ActiveDreamNode.Update` (same hook) | a complete node is not timed out in the same Update |

Each hook is swapped in `ApplyTuned` only when one of its switches is on at load; the switches are read again at run time
(off = EA's answer plus a "would" count). All Sims (EA-intent restorations: no skip for speed, no fake, no save change).

## 2. wishpromisedretest (B7)

Evidence: `RetestVisibleNodes` (M 1012) runs every `kHoursBetweenRetestingVisibleNodes` (2 h) in the home world and calls
`RetestNode` for promise slots 1-4 (M 1016-1019). `RetestNode` (M 1029) puts a `kThrowAway` / `kNotSupported` answer of
`node.Test()` on the timeout list; `Update` then calls `RemoveActiveNode` (M 875), whose `BreakPromise` empties the slot.
`RunCheckFunction` (A 1663) answers `kThrowAway` when `!simDescription.IsContactable` (A 1720). EA clears `Contactable` for
passing states and sets it back: elevator ride (ElevatorDoors 963/1108), frozen solid (BuffFrozenSolid 183/271), time machine
(TimeMachine 190/262, 508/633), ServoBot pedestal. A retest that lands in one of those moments removes a promised wish about a
living Sim, with only the UI's broken-promise effect.

Fix: before EA's `RetestNode`, a node in a promise slot (i >= 1) whose subject passes every test `RunCheckFunction` makes up to and
around the Contactable test (install, owner created, availability flags, subject type, subject found, not the owner, species, id
set, not dead for good, not a mummy service Sim) and fails only `IsContactable` is not retested in this pass. The next retest runs
EA's test unchanged. A gone subject (SimDescription not found, dead without `IsValidAfterSubjectDeath`) keeps EA's path.

Overlap: docs/623 §3 `wishsubjectgone` hooks `ObjectDestroyedDelegate` (subject destroyed or dead): different method and case,
no shared state. `ltwretest` (LtwFix.cs) hooks `RetestVisibleNodes` and still calls EA's body, which calls this hook.

Limit: a living subject that stays non-contactable for good keeps the promised wish until the player cancels it (the player's own
dismissal is untouched). No shipped code path makes a contactable living Sim permanently non-contactable while it can be a wish
subject except service roles that are never contactable from creation (their wishes are thrown away at creation).

Counters: 30460 kept (on), 30461 would (off: EA's timeout list got it), 30462 errors.

## 3. wishkillremove (B9)

Evidence: `KillNode` (A 730) sets `WasKilled` and `mTimeActive = SatisfyTime`. `Update` (A 793) returns `TimedOut` only when
`mTimeActive > SatisfyTime && !IsRootNode && !IsPromised && SatisfyTime != 0`. For SatisfyTime 0 (the large majority of wish
nodes in the shipped trees) the killed node is never timed out: it stays in `mActiveNodes` with its event listener. Callers:
`ChildTakenBySocialWorkerCallback` (M 583) and the LTW branch of `TryAddLifetimeWish` (M 2883, child/teen LTW trees once the LTW is
chosen); both call `KillNode` + `CancelDream` only. `WasKilled` only stops `ScoreChildren` (M 1406).

Fix: after EA's `Update`, a killed, unpromised, non-root node with SatisfyTime 0 that EA answered NoNews returns `TimedOut`, which
is what `KillNode` does for every other node. Roots and promised nodes stay as EA has them (EA's timeout skips both; killed
promised nodes of the social-worker case are docs/623's `ChildTakenHook`). Killed roots that keep a listener: lead, not built.

Counters: 30463 removed (on), 30464 would (off).

## 4. wishcompletefirst (B11)

Evidence: `Update` (A 801-808) tests the timeout before `IsComplete`. `RunFeedbackFunction` (A 1781) completes a node and calls
`SetToUpdate(false)`; when a full update is already pending, the next manager `Update` is the full one (M 828), which only asks
`node.Update`. A node completed in time whose time runs out by that Update is `TimedOut` -> `RemoveActiveNode` instead of EA's
completion path (children scored, `RemoveCompletedNode`, repeat reset or sleep). The node stays in `mCompletedNodes`; a later
`PartialUpdate` replays it on a removed node, and for a repeatable node with no repeat time `Reset(true)` adds a listener to a node
no longer in `mActiveNodes`.

Fix: a node EA timed out that is complete and not killed returns `Completed`. Killed nodes keep the timeout (KillNode's intent).

Counters: 30465 completed first (on), 30466 would (off), 30467 Update hook errors (shared with §3).

## 5. Skipped

- B10 flag part (`wishbreakflag`): proof failed. `RemoveActiveNode` calls `BreakPromise` for a fulfilled promised node and sets
  `WasPromisedAndBroken` (A 1645). Its only readers are the `PromiseParent` guards (M 859, 966):
  `!PromiseParent.WasPromisedAndBroken && !PromiseParent.IsComplete`. After removal the parent's listener is null, so `IsComplete`
  reads false; the misnamed flag is what keeps EA's evident rule (no scoring under a parent that is done). Clearing it would let
  promise-link children of a fulfilled wish score their children, against the `!IsComplete` test. The slot of a fulfilled wish is
  emptied by `OnCompletion` itself (A 840), not by `BreakPromise`, so nothing else depends on it.
- `wishbreakquiet` (no UI event for nodes that hold no slot): not built. `FireBreakPromise` costs one delegate call and a loop
  over 4 slot buttons (SimDisplay.OnBreakPromise; `FireVerifyUI` runs only with `-verifyDnPUI`), only for the active Sim's
  manager and only per removed node. No measurable saving on a path that is not hot; exactness would rest on the UI button tags.

## 6. Efficiency

No efficiency change: `ActiveDreamNode.Update` is a few float operations per node; `RetestNode` runs every 2 h per promised slot.
The work these fixes remove (killed nodes listening forever) is itself the saving of §3.

## 7. Forced repros (queue `tools/harness/queues/force-wishnodelife-1222.json`)

`WishNodeLifeCheck(op)` builds its own listener-less nodes (`CreateNodeForPotentialStartTesting`) for the selected Sim and calls
EA's method once; counter deltas of that call give the verdict.
- `wishpromisedretest-force`: promised Sim-subject wish (one EA's Test keeps while the NPC is contactable) in slot 1 of a test
  manager (EA's private ctor: no listeners, not active); the NPC's `Contactable` is cleared for the call, then EA's `RetestNode`.
  Off: on the timeout list (BROKEN). On: kept (FIXED).
- `wishkillremove-force`: SatisfyTime-0 node, EA's `KillNode`, EA's `Update(1)`. Off NoNews (BROKEN), on TimedOut (FIXED);
  control unkilled NoNews.
- `wishcompletefirst-force`: SatisfyTime>0 node, time past it, `SetDebugComplete`, EA's `Update(0)`. Off TimedOut (BROKEN), on
  Completed (FIXED); control not complete TimedOut.
- `WishNodeLifeCheck("run")`: pure rows of `WnlAwayRule` / `WnlUpdateRule`. `"result"` writes the counter line to ts3native.log.

## 8. Pre-mortem

- Mono inlines `RetestNode` into `RetestVisibleNodes`: the swap would not run. The forced repro calls `RetestNode` directly, so a
  game run proves the hook, not the inline; the counters 30460/30461 in natural play show whether the path is reached.
- A subject non-contactable for days keeps a promised wish the player cannot fulfil: the player can still cancel it.
- `LifeEventManager.LifeEventActiveNode` derives from ActiveDreamNode without overriding `Update`: it goes through the hook too;
  life-event nodes are not killed by the two callers and are not complete-and-timed-out by design, so the rules do not fire.

# 12530. Saving while a Sim waits inside a hook: six hooks (2026-12-26)

Status: toy oven confirmed at the save in game, grab a serving not shown to be a loss of ours, the others NOT RUN in game.

## What was wrong

The game cannot write an object of our classes in a waiting frame. A Sim whose hook held one at the moment of a save lost its
whole action at load. These six were on the list of open findings (`tools/selftest/waitinglocals/known-offenders.txt`) and
their wrapped game code really waits [verified, decompiled]:

| Hook | Action | Where it waits | Held | Now |
|---|---|---|---|---|
| FwOvenHook.Hook | child bakes in the toy oven | walk, wait loop | FwEntry | SaveHold number (as the shower and DJ hooks) |
| FwPingHook.Hook | ping pong | walk, play loop, wait for the partner | FwEntry | SaveHold number |
| FwTattooHook.Hook | giving a tattoo | walk, wait loop | FwEntry | SaveHold number |
| MbRunHook.RunHook | making a bed from the other side | walk, animation | MbCase | SaveHold number |
| OjsServeHook.GrabHook | grab a serving | walk | OjsServe | SaveHold number |
| EskSkipHook.SkipHook | elevator skip behind a fade | our own fade-out | EskArm, CpElev | plain values |

A hook only held an object when its switch acted on that run; other runs were saved correctly before.

## After a load

- The number is unknown, so the end step does nothing and the game's own result stands. Nothing throws.
- Bed: the swapped "made" flags are not put back when a run ends early after a load. The bed then has one unmade half as
  before, on the side the Sim stood at.
- Toy oven, ping pong, tattoo: the resumed action is no longer watched, so the game's own wait applies.
- Elevator: place, direction and exit are in the frame, so the Sim finishes the skip.

The v0.3.7 bodies are kept as `_v037` (docs/1021), with one allow line per held type, as for the `_v035` bodies.

## Left out, with the reason

- BuRouteHook.RouteSnap: only the frozen RouteUse_v034 and RouteUse_v035 call it; the live RouteUse is already safe.
- BEgHook.PlayHook: started from alarms and object placement, not a Sim's action; the game body has no wait of its own.
- WildflowerTaskHook.GrowHook: an hourly alarm callback whose game body does not wait.
- HcOnPerformHook.PerformHook: runs on another mod's reset task, not a Sim's action. Whether that task is saved is not checked.
- RheEnterHook.EnterHook: really waits (every rabbit hole entry walks inside it) and holds a compiler closure even when there is
  no callback. Still open: with a callback the hook must know whether the game ran it, and that needs another way than a closure.

## In-game proof

Repro `savewait-saveload`: test Sims are saved inside the serving hook, the toy oven hook and, where the town has a rabbit hole they
can reach, the rabbit hole entry hook (docs/12531). The verdict is the game's own report at the save: how many tasks of ours it could
not write (savefail counters). What the Sims do after the load is printed as information only. The comparison is the same entry on the
released v0.3.7 package. Bed, ping pong, tattoo and elevator are not covered by it.

Two runs with an earlier form of the test (26 December):

| Build | Toy oven | Grab a serving |
|---|---|---|
| v0.3.7 | reported: 1 task of ours not written, FwOvenHook | not reported, action gone after the load |
| this fix | not reported | not reported, action gone after the load |

- Toy oven: the fix is confirmed at the save. After the load the child had the same action in both builds, and it ended without a result.
- **Grab a serving: no loss caused by our hook was shown.** The game reports a task it fails to write. A task that is not asleep it
  saves without a stack and without a report (TaskStateCollection.WriteTask, NotSleeping) [verified, decompiled]. A walking Sim whose
  action is gone in both builds without a report fits that second case; then the action is lost in the plain game too
  [not verified: the test now prints each Sim's stack before the save]. The same question is open for the rabbit hole walk.

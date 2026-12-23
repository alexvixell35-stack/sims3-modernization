# 12239: two Sims at a lift hold each other up while every plan succeeds (`standwaitmutual`)

2026-12-23, branch `fix/liftwait1223`. From one log and the decompiled C#. Built, default ON. **No forced verdict yet** (section 4). Counters 114890-114893,
`StandWaitMutual.cs`, `StandWaitMutualCore.cs`, repro `standwaitmutual-force`, queue `force-standwaitmutual-1223`.

## 1. What the log shows

A family trip from a flat upstairs, with `standwaitfix` on:

- The leader walks to the lift and stops 0.9 m from the door's hall end. A second member of the family stands 0.5 m from him with a route of
  her own through the same lift.
- The leader's route is replanned 13 times in 20 sim-minutes, each time `Succeeded`, blocker none. Then the route ends as failed and the trip
  is cancelled for all four.
- The second Sim's route is planned once more and then not replanned in that time. She counts as routing and does not move.

## 2. Which wait it is

**The leader [verified].** 20 sim-minutes and one replan per cycle is `ObstacleEncounteredRouteInterruptAction`, the wait of docs/686 §2.
There the plan failed; here it succeeds and another branch of `StandAndWaitCycleHandler` runs: replan, `CollectObstacles` on the new plan,
push the pushable Sims, wait again. `CollectObstacles` counts a Sim that is routing as pushable only while its current route action is one of
the two obstacle waits. Any other Sim with a route is expected to walk off by itself, and is not pushed.

**The second Sim [inferred].** Routing, standing and not replanning fits `PortalComponent.AcquireLaneRouteAction`, the wait for a lane. The
log has no line that names her route action. A lift door has one lane, a lane is held until the holder's route actions end, and an interrupted
walk does not give it back. If the leader held the lane, she waited for him and he for her.

**Why no fix of ours acted.** `standwaitfix` resets itself when the plan succeeds. `clipwait` (after the grace), `simpass` and
`nearportalclip` (docs/2012, #1077) would each have ended the wait, and all three are off by default.

## 3. Fix

At the end of a wait cycle that the game, `standwaitfix`, `simpass` and `clipwait` all want to go on, when the plan has succeeded:

- at least one Sim on the plan stands in a walk of its own: it waits for a lane, is in an obstacle wait it has not left, or has a route and
  has not moved since the last cycle;
- only Sims and pets are on the plan;
- then the game's own ignore-obstacles timer starts (`kClipWaitMinutes`, 3 sim-minutes) and the wait ends with the game's own "continue and
  follow the path": at once within `kClipPortalNear` (1.5 m) of a portal, elsewhere after `kClipGraceMinutes` (2.5 sim-minutes).

The game's behaviour stays when a Sim stands at the route's end (0.6 m), when the walker's own partner is in the way, when an object is in the
way, and for toddlers who walk. A Sim who stands without a route is the game's to push. No teleport, no new goal; lanes, lines, the stair queue
and the order itself are not touched. The rule holds for household Sims and others alike, as `standwaitfix` does (docs/1024).

**Our own number:** "has not moved" means less than 0.1 m between two cycles (about 1.6 sim-minutes). The grace, the 1.5 m and the 3 minutes
are the existing settings of docs/686, also our own.

**Hook.** None new: the call sits in `ClwObstacleCycle`, which the released `CycleHook` calls already, so no released hook body changes.

**Works with.** `simpass` and `clipwait` come first in the same cycle. `nearportalclip` acts at the obstacle event and before `clipwait`, so with
it on this rule sees only what it left.

## 4. Repro

`standwaitmutual-force` (Bridgeport save): two adults of the household at a free lift door, one 0.9 m in front of it, the other 2.5-4 m
behind. The state is made by the test: the walker (the one behind) gets the door's lane through EA's `LockRoutingLane` before anybody is ordered. The other
is sent to the other floor and has to wait for that lane, in front of the door. When he stands in the game's lane wait, the walker gets the same order.
From there the game's own code runs. In a normal walk EA takes the lane later. The rule's counters count for the whole town, so the test takes only what they gain while the walker is in the obstacle wait.

- off: BROKEN when the walker stood 8 sim-minutes at one spot (our own limit; EA's wait is 20) and would went up.
- on: FIXED when he reached the door or the lift and fixed went up.
- `NO CASE`: the lane was not taken or the two never met. No result for the fix.
- `KEPT`: the rule saw the wait and left it to the game (for example, a Sim at the route's end). A gap in the rule at lifts, if it comes up.

First run, 2026-12-23: NO CASE in the off arm, the on arm did not run. The game ran fast and the test looked once a second: the walker was at the door
before the test took the lane. Second run, 2026-12-23, both ordered in the same tick and watched every tick: no verdict again. The other stood 0.9 m from the door and took the lane first.
Both times the test was at fault; the rule is unchanged. The set-up above has not run yet.

The same load's log has the rule at work in ordinary play, switch on, outside the test: two townies near a portal, one on a visit to a bar and one on the way to a
meal in a restaurant, walked on after 2.1 and 2.4 sim-minutes; in both cases the one Sim in the way stood in a walk of its own. So the case comes up in a normal game. The
log does not show what the game would have done without the rule.

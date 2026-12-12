# 703: taking a child out of a crib: the walk's stand-and-wait replans "no destination" until its timeout

2026-12-09, branch `post/cribreplan-1209`. Isla Paradiso Collins soak logs (runs s2690 / s2691, job `portallock-ip`) +
decompiled C#. Built, default off, **NOT RUN** (built from code, not yet run in game). Switches `cribwait`, `cribwaithh`;
counters 8700-8706 (8707-8709 spare); `CribWait.cs`, `CribWaitCore.cs`; self-test `tools/selftest/cribwait`.

## 1. What the logs show [measured]

- The goal 927.4,58.0,1208.0 is the Collins `CribCheap` (second floor, room 4). `routefail` lines with that goal:
  s2690 32 (26 `Replan sync FailedBecauseNoDestinationSpecified`), s2691 99 (62 + 5 `NoPathToDestination`, blocker a Sim).
  Every one is a `Replan`, never the first plan. Four Sims (Christopher, Rosemarie, Omar, Cristobel), 4-8 replans per
  route, the interaction "none": a posture transition.
- `standwait:` / `linewait:` lines name the transition: `transition Hold target CribCheap for GiveBottle / Tickle /
  Snuggle / ChangeDiaper / FeedOnFloor target Sim`.
- Some failing replans start on the floor below (934.3,55.0,1203.6; `standwait` 13 cycles, 21.3 sim-min, end timeout):
  the destination itself is gone, not the waiter's own spot. The only Sim the standwait line finds within 0.6 m of the
  destination is the child in the crib (`near: Sam Collins` / `Alex Collins`), and standwaitfix "pushed" it every
  cycle (`pushed 13 in 13 cycles`) to no effect.

## 2. EA's code [verified, decompiled]

- `Crib.Hold` (Sims3GameplayObjects `Crib.cs`) is the transition that takes the crib's child into the carry posture:
  `Run` = `RouteToSlot(Target, Target.GetRoutingSlotForContainedSim())` (baby: `RoutingSlot_1`, toddler: `RoutingSlot_0`),
  no in-use check; the child sits in `InCribPosture` (`Container` = the crib, `AllowsRouting` false).
- When the walk meets an obstacle, `ObstacleEncounteredRouteInterruptAction.PerformAction` sets
  `RouteOption.BlockedByPeople` on the interrupted route and runs the stand-and-wait; its cycle handler replans every
  cycle and, when that replan fails, answers "keep waiting" (docs/686 §2). With people on, the child in the crib is a
  person at the crib's routing slot: no destination is left.
- The sibling `DestinationObstructedRouteInterruptAction.StandAndWaitCycleHandler` has EA's own case for this: when its
  replan fails and the obstruction is a baby, it ends the wait. The obstacle action has no such case, so the wait runs
  to `kDefaultStandAndWaitDuration` and the transition (and the interaction it serves) fails.
- EA ignores another Sim on a live route with `Route.AddObjectToIgnoreForRoute` (`ElevatorInterior`, 567-568).

Not the cause: the crib's other side (EA has one routing slot per age, no alternative), the crib against a wall (the
first plan works from everywhere), a second Sim already at the slot (that case is the 5 `NoPath ... blocker Sim` lines,
left to EA and standwaitfix).

## 3. Fix (`cribwait`, `cribwaithh`)

In a blocked cycle of the obstacle wait (StandWait.cs `SwfCycle`, the existing cycle hook; no new swap), once per wait:
when the replan failed with no destination (or no path with a held child as the blocker) and the route's destination
object (`Route.DestObj`) holds a baby / toddler whose posture sits in it and does not route, the route ignores those
children and replans, people still on. If that plan works, the wait ends with EA's own exit after a good replan
(`ContinueAndFollowPath`, as the sibling action does); else the wait goes on as before. With `cribwait` on, a held child is
never pushed by standwaitfix. Covers the high chair the same way (any destination object with a held child).

Movement rules: nothing teleports, the crib stays an obstacle (nobody clips into it), other Sims stay obstacles, the
goal is EA's slot (a player's order is not redirected). Scope: `cribwait` NPCs (nanny, babysitter, visitors), `cribwaithh`
household and selected Sims. Off: counts only (`would`). The standwait line gets a `cribwait:` part (`standwaitlog`).

Counters: 8700 waits with a held child at the destination, 8701 walked on, 8702 plan without them still failed,
8703 would (off), 8704 exempt (household without `cribwaithh`), 8705 pushes of a held child skipped, 8706 errors.

### 3.1 Crib race (same switches)

[measured] s2690 / s2691 also have 5 `NoPath` replans with another Sim as blocker: two Sims start `Crib.Hold` on one crib.
[verified, decompiled] The first takes the child (`ChildUtils.CarryChild`, `Target.RemoveFromUseList(child)`); the second
waits on the first at the routing slot, then `Hold.Run` exits at the slot because `Crib.Child` is null.
EA's in-use test of `PutCarriedChildInCrib` (`RouteToSlotAndCheckInUse`; autonomous `target.InUse`) cannot be copied to
`Hold`: a child in the crib is itself on the crib's use list (`PutCarriedChildInCrib` adds it; `Crib.Child` reads the use
list), so `InUse` is true whenever there is a child to take, and `Hold`'s `StandardEntry(addToUseList: false)` never lists
the Sim taking it. The test would end every Hold and still not see the other parent.

Fix: in a blocked cycle, when the waiter's running or head interaction is `Crib.Hold` on the route's destination crib and
that crib's `Child` is null, the wait ends at once (route failed, `Terminate` + `CancelledByScript`, the stand-and-wait's
own exit for a cancelled waiter), so `Hold` returns false as EA's would at the slot. Checked every blocked cycle (the child
can leave mid-wait). No teleport, no other goal; a player's order ends where EA ends it, without the wait. A Sim walking to
an empty crib to put a child in it is not a `Hold` and keeps EA's wait.

Counters: 8780 walks to an emptied crib (once per wait), 8781 walks ended, 8782 would (off), 8783 exempt (household
without `cribwaithh`). The `cribwait:` part of the standwait line says `crib emptied by another Sim`.

## 4. Checks

- `node tools/selftest/cribwait/run.ts` (CribWaitCore rules, 18 cases), build, refs-resolve (0 unresolved).
- [inferred, to confirm in game] that the native planner drops an ignored Sim's footprint from a `BlockedByPeople`
  replan (EA relies on it in `ElevatorInterior`); 8702 rising with 8701 flat would say no.

## 5. Proof plan (not run)

The Collins soak of s2690 / s2691 (Isla Paradiso, `portallock-ip` steps, `standwaitlog` + `routefaillog`), one arm with
`cribwait` + `cribwaithh` on: must 8701 >= 1, `standwait: .* cribwait: .* walked on`, and fewer `Replan .*
NoDestinationSpecified, .* goal 927.4,58.0,1208.0` lines than the off arm (s2691: 62). Crib race (§3.1): 8780 >= 1 with
8781 = 8780 in the on arm (`cribwait: .*crib emptied by another Sim, walk ended`), and fewer `NoPath .* blocker Sim`
replans to the crib than the off arm (5). Forced repro
`cribwait-force` (queue `cribwait-force-1210`, not run): a new household with a toddler on a vacant lot, an EA crib,
EA's Put in Crib, then both adults ordered to Pick Up the child, arms off / on; `CribWaitCheck` gates the child in
the crib before each arm and reads the counters.

## 6. Port to the 12-11 combo (fix/leadsC-1211)

- post/cribreplan-1209 was never merged into test/combo-1211 or upstream; its five cribwait commits are cherry-picked
  onto test/combo-1211 (conflicts only in shared lists: switch names, kCounterSlots, registry, selftest list, the
  standwait end line, where `CrwEnd` now follows the combo's `SwnEnd`). standwaitdead (docs/686 §7b) already leaves this
  case alone ("kept (baby or toddler target, cribwait's case)"), so the two do not overlap. Slots kept (8700-8706,
  8780-8783; free in the combo, `kCounterSlots` now 9550).
- The selftest gained 11 hand mutants of `CribWaitCore` (all killed).
- Forced repro `cribwait-force` (gate fixed in cf4dba52a after s2850's empty menu, not re-run): spool job
  `cribwait1211` held for the runner. Status: built from code, not yet run in game.

## 7. Forced repro dropped; soak evidence (2026-12-12)

- `cribwait-force` was removed from repros.json and its queue `cribwait-force-1210` deleted; `cribwait` / `cribwaithh` are
  EXEMPT in fix-repro-check (judged by soaks). Four loads never formed the case:
  - cribwait1211 VOID: both adults died on the houseless lot (the Grim Reaper came, the social worker came for Tod), so Bo was gone;
  - cribwait1212: no case; at the harness's fast speed the adults' needs fell below -50 and Hold never ran;
  - cribwait1213 / 1213b VOID at the case gate (9x5 room, Ada placed 6 m from the crib, Bo standing on her line, then walking
    head-on): Ada's Hold was one 6.0 m plan around Bo, no replan, and she took Tod. The case needs a walk interrupted
    by an obstacle near the slot (§1: always a Replan), which none of these set-ups produced.
- The case is natural on Isla Paradiso (Collins household, `CribCheap` on the second floor, goal 927.4,58.0,1208.0).
  Soak logs 12-10..12-12, read from the ts3native-full.log of each phase:
  - All logs: 14 standwait lines `dead no destination: N cycles, kept (baby or toddler target,
    cribwait's case)` (3-12 dead cycles each); 6 of them in the combo-1211 soaks, whose packages have no cribwait
    (combo1211-all-ip 3, combo1211-npc-ip 1, combo1211f-all-ip 1, combo1211g-npc-ip 1).
  - Off (would only): 7 `1 held in CribCheap, would plan without them` (s2791 3, rlr1210on 2, s2846 1, s2847 1) and 3 `crib emptied by another Sim, would end the walk` (s2802, s2859, s2860); 1 `exempt (household)`
    (hbnodest1212-ip-run1).
  - On (s2801 soak1210m-on-ip, cribwait + cribwaithh on): counters 8700 cases 4, 8702 still_failed 4, 8701 walked_on 0,
    8705 push_skipped 13, errors 0; its 4 lines read `plan without them failed FailedBecauseNoDestinationSpecified`
    (3 Crib.Hold, 1 PickUpChild with the child held in a Sim). No `walked on at cycle` or `walk ended at cycle` line in
    any log.
- Status: the bug is confirmed by soaks; the fix is NOT proven. In every on-arm case the replan without the children
  still had no destination, so ignoring the child does not free the slot as §3 assumed. Lead: find what else makes the
  destination empty (the routing slot's own in-use or footprint state, or the transition's slot owner) before another A/B.

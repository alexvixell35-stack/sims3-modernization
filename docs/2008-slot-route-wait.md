# 2008: a walk to an object slot stands and waits "no destination" while a Sim stands on the slot (`slotwait` / `slotwaithh`)

2026-12-12. Soak logs (Isla Paradiso, a household with a baby and a toddler, 12-10..12-12) + decompiled C#. Built, default
off. Switches `slotwait` (NPC waiters), `slotwaithh` (household and selected waiters); counters 9670-9675;
`SlotWait.cs`, `SlotWaitCore.cs`; self-test `tools/selftest/slotwait`. Ported from the fork (`fix/cribslot-1212`; there it
was docs/703 §8, after a first fix, `cribwait`, that blamed the child in the crib and is not part of this PR).

## 1. What the logs show [measured]

- Walks to one crib: 3,968 `Replan sync FailedBecauseNoDestinationSpecified blocker None` from four Sims of the household,
  never a first plan. 31 of them are `PutCarriedChildInCrib` to the **empty** crib, so the child in the crib is not what
  empties the destination (a plan with the child ignored also failed 4 of 4).
- The `NoPathToDestination` replans of the same walks do name a blocker: a household Sim standing on one of the crib's two
  routing slots (`RoutingSlot_1` baby / `RoutingSlot_0` toddler, ~1.08 m from the crib's centre) about 390 times by
  position, a `SocialJigTwoPerson` placed on the slot 88 times, the crib itself 12.
- Of 66 standwait lines of walks to the crib: 18 ended `pass` (8 with a Sim seen on the slot: standwaitfix's people-free
  pass walked the waiter onto that Sim), 11 `timeout`, 10 `yield`, 12 `other`, 5 `replan ok after push`. Crib waits pushed
  0 Sims when the blocker was the slot occupant.

## 2. Code [verified, decompiled]

- `Crib.Hold.Run` routes with `RouteToSlot(Target, GetRoutingSlotForContainedSim())`; `PutCarriedChildInCrib` with
  `RouteToSlotAndCheckInUse(Target, GetRoutingSlot(child))`. One slot per age, no alternative slot, no slot reservation.
  The only thing that empties the slot list is a footprint on the slot point.
- `RouteToSlot` -> `Route.PlanToSlot` -> one `SlotArrayDestination`. With `BlockedByPeople` (set by
  `ObstacleEncounteredRouteInterruptAction.PerformAction`) a Sim's footprint on that point removes it:
  `FailedBecauseNoDestinationSpecified`, blocker None.
- `ObstacleEncounteredRouteInterruptAction` collects obstacles only after a good replan, so it never sees the occupant.
  EA's sibling `DestinationObstructedRouteInterruptAction` pushes Sims within 0.6 m of `GetDestPoint` (the route's end)
  every cycle.
- Ours: standwaitfix (`StandWait.cs`, `SwfBlockers`) scans 0.6 m around `Route.GetApproximateOriginalDestination()`,
  which for a slot route is the object's centre, 1.08 m from the slot. The occupant is neither named, pushed nor counted
  "at the destination", so the people-free pass is allowed to walk into it. Same shape in ClipWait (a failed plan falls
  back to the approximate destination).

## 3. Fix

- When the obstacle wait begins, the end point of the plan being followed is kept (`GetDestPoint`). In each blocked
  cycle, when it lies more than 0.6 m from the approximate destination, the Sims within 0.6 m of it count as at the
  destination: standwaitfix pushes them with EA's own push (EA keeps a Sim in a conversation or in an interaction that
  takes no push) and makes no people-free pass into them, so no walk ends on a Sim.
- The shared helper `SlwRouteEnd` gives ClipWait the same end point, only with the switch on for the waiter (off: exactly
  as before). Nothing teleports or clips, the goal stays EA's slot, and a player's order is not redirected. The pushed
  Sims keep standwaitfix's scope (`standwaitfixhh`).
- Scope: `slotwait` covers NPC waiters; `slotwaithh` covers household and selected waiters and works without the base
  switch. A waiter out of scope is counted as exempt.
- Off: compare mode. The standwait line gets `slotwait: end X m from the goal, on it at cycle N: <who (what they do)>`
  in both arms; it names the occupant.
- Counters: 9670 waits with a Sim on the planned end (once per wait), 9671 of them to a crib, 9672 counted at the
  destination (on), 9673 would (off), 9674 exempt (household without `slotwaithh`), 9675 errors.
- Follow-up when #1027 (`standwaitdead`) is in: its clip check ("no Sim on the goal") has the same shape; on the fork it
  reads `SlwRouteEnd` too, only with `slotwait` (hh) on for the waiter. That hunk is left out here because
  `StandWaitDead.cs` is not on main yet.

## 4. Proof plan

No forced repro (EXEMPT in fix-repro-check): a Sim placed on the slot before the walk gives EA's destination-obstructed
wait, not this one, and forced crib set-ups never produced an obstacle replan. Judged by soaks with `standwaitlog` +
`routefaillog` and standwaitfix + standwaitfixhh on:
- off arm: `slotwait: .* would count at the destination` lines naming the occupant, 9673 >= 1;
- on arm (`--on kSlotWait,kSlotWaitHh`): 9672 >= 1, 9675 = 0; crib-walk standwait lines with `pushed` > 0 where the
  occupant was pushable; no crib-walk wait ending `pass` with a Sim on the slot; fewer crib-walk `timeout` ends and fewer
  `NoDestinationSpecified` replans to the crib per sim-hour than the off arm.

## Forced repro and counters (2026-12-21)

Repro `slotwait-force`, queue `tools/harness/queues/force-pr1071-1221.json` (package built with `--on kSlotWait`).
`SlotWaitCheck "force setup|trigger|read"` plans an NPC's route with EA's `Route.PlanToSlot`, sets a second NPC on the
plan's end, begins a fresh wait state (`SlwBegin`) and runs the blocker scan (`SlwBlockers`) once. Off: the Sim on the slot
is not seen (would 9673). On: it counts as at the destination (fixed 9672). `SlotWaitCheck "result"` logs one line with
would / fixed / errors (9675). Built from code, not yet run in game.

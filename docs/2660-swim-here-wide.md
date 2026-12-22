# 2660. Swim Here into a pool: one wider try inside the same pool (swimherewide, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `swimherewide` (tuning `kSwimHereWide`), default ON (water / swim rule of
2026-12-22: improvements here ship on, each behind its own switch). Source `mods/ts3fixes/src/SwimHereWide.cs`, check
`Fixes.SwimHereWideCheck run|result` (`SwimHereWideChecks.cs`). Lead B3 of the water / boats sweep of 2026-12-22.

## What EA does

- [verified, decompiled `Sims3.Gameplay.Pools.SwimHere.RouteActorToDestination`] The pool branch (destination type not
  `OnSeaWater`) builds one route with SwimHere's own route options and one radial goal: the clicked point, radius 0-1 m,
  spacing 0.15, nearest first. A Daredevil may swap in a diving-board route to the same goal.
- [verified] When that plan fails and the point is in a pool, a Sim on land walks to a free outside slot of the pool and
  every Sim plays the route failure; the interaction returns false. There is no second try.
- [verified] The ocean branch of the same method already retries: first `min(distance - 1, 10)` m, then 20 m.
- [inferred from the generator, docs/177, and the route result types] a swimmer, a lounging Sim or the pool's own ladder or
  board within 1 m of the click obstructs every goal point of the ring (result `FailedBecauseDestinationPointsAreAllObstructed`,
  `FailedDestinationBlockedBySim`, or no goal generated, `FailedBecauseNoDestinationSpecified`), although the pool is free a
  little further away.

## Fix

A swap of `SwimHere.RouteActorToDestination` (method-body swap with an original stub; `SwimHere` is internal, so the target
type is looked up by name). The ocean branch runs EA's own body unchanged. The pool branch is a copy of EA's pool branch
(hydrophobic balloon, Daredevil diving-board choice, MP3 off, ghost drop-in, on-fire exit) with one change in the failure
branch:

- When EA's plan failed on the goal side (result types 10, 15, 17) and the point is in a pool, plan once more with the same
  options (SwimHere's `SetSpecialRouteOptions`, called virtually) and a ring of 1 to 4 m around the same point, spacing
  0.5 m, nearest first.
- The plan is taken only when its goal lies in the same pool (`Pool.GetPoolNearestPoint` of the plan's end is the clicked
  pool). Otherwise, and for no-path or other failures, EA's failure path runs unchanged (edge walk, route failure).
- The player's order is kept: same pool, nearest free spot to the click, never another pool, never a teleport. It applies
  to every Sim, household included: an EA-plausible improvement (the ocean branch of the same method widens the same way),
  not a teleport, fake or save change (CLAUDE.md, docs/1024).
- Cost: one extra plan only after a goal-side failure; the 1-4 m ring at 0.5 m spacing has about 200 goal points, close to
  EA's own 0-1 m ring at 0.15 m (docs/177: every point is validated).
- Hook only when the switch is on at load; flipped off at runtime the copy runs EA's path and counts `would`.
- Unbounded worlds: work is per click, on the clicked pool only; nothing tied to world size.

## Overlap

- `dogswimslots` (EpBatch4Logic.cs) swaps `DoggySwimHere.RouteActorToDestination`, a different method; the dog version has
  the same 1 m ring and failure (sibling, not built here: see below).
- `poolnolane` / `poolfailmemo` (GetInPool / DoggyGetInPool `Definition.Test`), `poolshare` (pool ladder lanes) and
  `safespotpool` (SafeSpot placement) do not touch SwimHere. A SwimHere that enters the pool through a ladder lane still
  gets poolshare's lane sharing.
- Snorkel Here and Lounge Here are SwimHere definitions too and get the same retry in pools; the Snorkeling, PoolLadder,
  DivingBoard, WaterSlide, hot tub and mermaid types are not touched.

## Siblings (not built)

- `DoggySwimHere.RouteActorToDestination` (Pets): same 1 m ring; on failure the dog runs to an outside slot and fails. It is
  swapped already by `dogswimslots`; a wider retry belongs in that hook body behind its own switch.

## Lead B6 (pool plan reuse): skipped

- `GetInPool.Run` plans `PlanToSlot(Inside slots, AGS offset)` and then `RouteToPoint(slot position)`: the second plan's
  goal is a bare point (no AGS portal offset, no slot facing, `OffsetDestinationForLongAnimals` as left by the first), so the
  first route is not the same route [verified, decompiled `Route.PlanToSlot`, `RoutingComponent.RouteToPoint`]. The Daredevil
  case already reuses its plan (`DoRoute(route2)`).
- `Pool.RouteToEdge` uses `PlanToSlot` only to pick the slot, then plans to a point 0.5 m off that slot; it already stops at
  the first slot whose second plan succeeds. Neither part is provably equivalent, so both stay on EA's path.

## Counters

| Slot | Meaning |
|------|---------|
| 28760 | wider plan taken (fixed) |
| 28761 | would: goal-side failure seen with the runtime switch off |
| 28762 | wider plan found no spot in the clicked pool (EA's failure kept) |
| 28763 | errors (EA's failure path kept) |
| 28764-28769 | spare |

## Proof status

Forced repro `swimherewide-force`, queue `tools/harness/queues/force-swimherewide-1222.json`. The agent step
`swimherewide_force` blocks a 2.6 m square around a point of a real pool with EA's own impassable discourage footprint (the
pattern `LotManager` uses to hold a Sim's spot), checks with plans only that EA's 1 m ring fails on the goal side while the
1-4 m ring reaches the same pool, then queues EA's SwimHere on an NPC at the pool edge, off then on. Off must show `would`
28761, on `fixed` 28760, errors 28763 at 0; `SwimHereWideCheck result` logs that line. Built from code, not yet run in game.

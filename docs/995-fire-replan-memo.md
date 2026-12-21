# 995. `firereplanmemo` / `firereplanmemohh`: ReactToFire planning again to a fire behind a locked door

2026-12-04. Sources: the run logs (`routefail job:` lines), decompiled Sims3GameplaySystems (`FireSource.ReactToFire`,
`SimRoutingComponent.DoRoute`, `FireManager`). Built, default off, not yet run in game. Counters 6790-6796 (inside the
docs/994 block 6760-6799). Branch `post/repick-1204`. Lead from docs/994 §4 (`repick-roomchanged-replan`).

## Problem

[verified, decompiled] `FireSource.ReactToFire.Run`:
1. creates a route and registers `RoomReplan` on `RouteCallbackConditions.RoomChanged`;
2. calls `PlanToNearestFire(route)`.

`PlanToNearestFire` takes the nearest `Fire` on the FireSource's lot (else a Sim on fire). It runs
`PlanToPointRadialRange` 1.5-3 m into the fire's room, and on failure a second `PlanToPointRadialRange` 0-3 m.
`RoomReplan` calls the same method.

When the fire's room is behind a door locked to the Sim:
- both plans fail: first 10 (NoDestinationSpecified), then 18 (DestinationPortalLocked);
- `SimRoutingComponent.DoRoute` on a failed plan only plays the route-fail behaviour, adds `ExitReason.RouteFailed` and
  returns false;
- `DoHumanReactions` then skips the reaction, `Run` returns false, and `FireManager` / `FireSource` push ReactToFire
  again (`FireManager` line ~346, `FireSource` line ~881).

For an emergency fire (`EmergencyFireType != None`), the Sim turns to face the fire without the route. The plans are made
and never used.

[measured, run logs] There are 3,833 ReactToFire plans with result 18 or 10, mostly household Sims.
- One Sim in one run made up to 308 plans over 164 routes.
- Plans per route id: 285 routes had 1 plan, 1,770 had 2, and 1 had 4.
- So the repeats are new Runs, each paying both plans. The RoomChanged replan adds almost nothing: a failed route never
  moves the Sim, so its room does not change.

Each plan costs 5-22 ms on the sim thread (job lines), during an emergency.

## Fix

A swap of `ReactToFire.PlanToNearestFire(Route)`, which covers both callers: Run start and `RoomReplan`.

**Recording.** After a real plan, the Sim gets a row if the route's final result is `FailedBecauseDestinationPortalLocked`
and the target is a `Fire`. Any other result drops the row. A row holds:
- the FireSource;
- the nearest fire;
- the Sim's lot and room;
- the door / fire generation;
- EA's `RoutePlanResult`.

**Reuse.** On the next call, the hook takes EA's own nearest-Fire pick (`GlobalFunctions.GetClosestObject` over the lot's
`Fire` objects). `FireReplanMemoCore.Decide` allows a reuse only while all of these hold:
- the same FireSource and the same nearest fire;
- the Sim is in the same lot and room;
- the generation is unchanged;
- the last result was a locked door;
- fewer than `kMaxSkips` (8) reuses in a row;
- less than 10 sim-minutes since the planned failure.

A reuse sets `Route.PlanResult` to that saved failed result and returns the fire, without planning. Otherwise EA's body
plans.

**What stays EA's.** The lock is never bypassed and the Sim never stops reacting. The route fails as it does after a
planned failure: same `DoRoute` path, exit reason and route-fail behaviour. The reaction branches run unchanged, and the
emergency in-place reaction never used the route.

**Generation.** `DoorGen.cs`'s hooks now bump a managed counter `sDgLocalGen` whether or not the `doorgen` switch is on.
These hooks cover:
- door lock type and owners, owner lists;
- per-lot portal handlers (privacy situations);
- `FireManager.RegisterFire` / `UnregisterFire` (fire spread and fire out), and the OnFire / Torched buffs;
- household, role, service and gender / age changes;
- greeted lots, resort VIP rooms;
- the IgnoreDoorLocks flag. This one is now read with doorgen off too, only for calls that touch that bit.

Inputs no hook sees are bounded by the 8-reuse and 10-minute ceilings. The memo is cleared at build/buy exit and world
quit, and capped at 256 Sims.

**Scope.** `firereplanmemo` covers NPCs. `firereplanmemohh` covers household, selected and unknown-scope Sims. For both,
the result is the one EA would plan while nothing changed.

## Counters

| slot | meaning |
|---|---|
| 6790 | plans reused (no plan made) |
| 6791 | real plans with the switch on |
| 6792 | locked rows recorded |
| 6793 | rows dropped (a plan that did not fail locked) |
| 6794 | would reuse (the Sim's scope switch off; rows are recorded with both switches off too) |
| 6795 | errors |
| 6796 | real plans forced by the reuse ceiling or the age |

Agent read-back: `firereplanmemo_*`.
Self-check: `node tools/selftest/repickmemo/run.ts` (FireReplanMemoCore cases).
New swap row in `docs/data/swap-stack-audit.csv` (no path to a yield).

Proof status: built from code + log evidence. Compiles (Roslyn), self-check passes. Not yet run in game.
Forced repro (2026-12-21): `firereplanmemo-force` in queue `tools/harness/queues/force-pr926-1221.json` (agent step
`firereplanmemo_force`). It locks every door of the home lot, finds a room whose plan fails PortalLocked, adds a fire there
and calls PlanToNearestFire twice: NPC off / on, household with firereplanmemohh off / on. The memo row is now kept with both
switches off too, so `would` [6794] counts in normal play. `Fixes.RepickMemoCheck result` logs `firereplanmemo result`
(would 6794, fixed 6790, errors 6795). Built from code, not yet run in game.

Test plan (planned, runs s1982-s1983): a household lot with a fire started in a room whose door is locked to the
household, OFF then ON.
- `routefail job:` ReactToFire lines should drop by about 8 of 9.
- 6790 > 0.
- The Sims still react: panic at the door, firefighter arrival.
- Unlocking the door during the fire gives a real plan at once (generation moved).

# 894. routeufoskip: SetRouteOptions' UFO vehicle search skipped when no CarUFO exists (2026-12-11)

Status: **built from code, default off, NOT RUN in game.** Branch `fix/routeufo-1211`, switches `routeufoskip`,
`routeufoskiphh` (tunings `kRouteUfoSkip`, `kRouteUfoSkipHh`), counters 6982-6987, selftest `tools/selftest/routeufoskip`.
Ranking that picked it: the non-routing sim-thread cost table of 12-11 (eff-rank-1211, row "parked vehicle query").

## 1. Cost [measured, stall-watch hitch attribution, 301 fork logs 12-05..12-11]

`ScriptCore.Queries.Query_GetObjectsOnLot < SpatialCacheHook.GetObjects < Queries.GetObjects <
Sim.GetMostExpensiveUsableParkedVehicle < Sim.GetOwnedAndUsableVehicle < SimRoutingComponent.SetRouteOptions`:
12 hitches, 5.9 s, p95 702 ms (3 runs, all route-heavy Isla Paradiso soaks). The largest single EA caller of a lot object
query that is reached from every route plan. `spatialcache` (docs/20) only dedups within one tick.

## 2. EA code [verified, decompiled]

- `SimRoutingComponent.SetRouteOptions(Route, uint)`, under `GameUtils.IsInstalled(EP8)`:
  `OwnerSim.GetOwnedAndUsableVehicle(OwnerSim.LotHome, bAddPending:false, bAllowBikes:false, bIgnoreCanDrive:false,
  bAllowUFO:true)`, used only as `is CarUFO` -> `EnableUFOPlanning`. It runs before every route plan of every Sim.
- `GetOwnedAndUsableVehicle(...)` walks: current-interaction vehicle, firefighter car, reserved vehicle, career car, the
  ScamArtist limo (`CreateObjectOutOfWorld("CarLimo")`, a new object per call), preferred vehicle, the Sim's inventory
  (`Inventory.FindAll`), then `GetMostExpensiveUsableParkedVehicle(lot)` (`Queries.GetObjects<ParkingSpace>(lot)`), the
  home lot again, the career car. Every branch returns an existing object or null; none can be a CarUFO unless a CarUFO
  object exists.

## 3. Fix

`ApplyRouteUfoSkip` (from ApplyTuned, only when a switch is on at load) swaps `Sim.GetOwnedAndUsableVehicle(Lot, bool x4)`
and `CarUFO.OnStartup`. `RouteOptionsHook.SetRouteOptionsHook` (RouteFixes.cs) keeps a depth count around EA's
SetRouteOptions only when the swaps are in. The vehicle hook answers null without EA's search when, all of:
inside SetRouteOptions, the exact argument shape `(LotHome, false, false, false, true)`, not on a worker thread, and "no
CarUFO in the world". Otherwise EA's body. Household and selected Sims (and unknown scope) keep EA's call unless
`routeufoskiphh`.

"No CarUFO": one `Queries.CountObjects<CarUFO>()` (world walk, ~3 ms, docs/960 §0) trusted for one sim-hour; any
`CarUFO.OnStartup` (new or loaded UFO) turns the answer into "may exist" at once until the next count. Pure decisions in
`RouteUfoSkipCore.cs`.

Counters: [6982] skipped, [6983] EA kept (a UFO exists), [6984] household exempt, [6985] world counts, [6986] CarUFO
startups, [6987] errors.

## 4. Static review (where results differ from EA)

- Route options: identical. A skipped call returns null; EA's would have returned a non-UFO vehicle or null, and
  SetRouteOptions only tests `is CarUFO`.
- Side effects EA's skipped call had: `bAddPending` is false, so no PendingUse; the only object-creating branch is the
  ScamArtist fortune teller limo (`CreateObjectOutOfWorld("CarLimo")`, DestroyOnRelease, never used by SetRouteOptions):
  with the fix that throwaway limo is no longer made per route plan. **Differs from EA, an improvement** (one less object
  created and leaked per plan for that career level; user rule 12-11: improvements may differ).
- Other callers of `GetOwnedAndUsableVehicle` (14 sites): unchanged (depth flag + argument shape). The follower-leader call
  in SetRouteOptions' sibling (line ~3465, `newLeader.GetOwnedAndUsableVehicle(OwnerSim.LotHome, ...)`) is not inside
  SetRouteOptions, and its lot is not the caller's own home in general.
- Inventory UFOs: `Queries.CountObjects<T>()` counts objects in inventories too [inferred: EA finds a Sim's imaginary doll,
  usually in the Sim's inventory, with the same world query, `ImaginaryDoll.GetImaginaryDollForSim`].
- Load order: the hook can go in after loaded UFOs started; the first count after load sees them.

## 5. Pre-mortem

- *A UFO appears and planning ignores it for up to an hour.* Only if it is created without `CarUFO.OnStartup` running
  (none known); the hourly recount bounds it. The hh switch is separate so household UFO owners keep EA until proven.
- *Depth count leaks* (exception inside SetRouteOptions): try/finally. A worker-thread SetRouteOptions is neither counted
  nor answered.
- *Hollow A/B*: the off arm must show the hitch family. Judge by counter 6982 > 0, 6987 == 0, and
  `Query_GetObjectsOnLot < ... GetMostExpensiveUsableParkedVehicle` stall samples off vs on.
- *Gain small*: one lot walk per plan (~0.5-3 ms); worth it only in route-heavy play. Measured claim waits for the soak.

## 6. Proof plan

Held Isla Paradiso soak A/B `routeufo1211on` / `routeufo1211off` (spool-hold), proof package built with
`build-fixes.ts --on kRouteUfoSkip`. must: `routeufoskip_skipped` > 0, errors 0.

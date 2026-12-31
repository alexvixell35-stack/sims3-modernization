# rd-owncar fix, handoff (2026-12-24)

Cause (mod fault). `RoutePlan` marked a Sim in a vehicle blind when the vehicle's component was not routing. In own car and taxi the Sim's own route carries the whole drive (EA 1.69 IL: `GetInVehicleRouteAction.PerformAction`, Sims3GameplaySystems.il ~1775938-1775991; `IsRouting` ~820201). A household driver therefore held every lot (`held=blind-vehicle`). In-game proof for the whole drive is missing.

Repro fault on top: step 14 of `route-dest-owncar-sv` asks `recloud-auto:now` once, 10 s after the refusals, inside their 30 s cooldown, so the round is empty and silent.

Done: `RoutePlan` fix (driven carpool and service vehicles keep the old rule), selftest rows. The preload-ring caller (`CloudedHousehold.cs`) keeps the old rule.

Next:
1. `tools/harness/repros.json`: `"waitS": 31` on the step before the second `recloud-auto:now` in route-dest-owncar-sv, -pagein-sv, -taxi-sv.
2. docs/51 ledger row (RE verdict above) and docs/416 line.
3. Build and register a `rd-owncar-fix-1224-ea169` fixes package (`--no-repin`); rule review.
4. Queue with rd-owncar, rd-owncar-pagein, rd-taxi only (18-20 min each); `queue.ts --dry-run`, `test-audit.ts --at start`. Mod changed, so a gate slot is needed.

Unchecked: carpool, boats, passengers in another Sim's car.

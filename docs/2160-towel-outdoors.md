# 2160: autonomous beach towel only where the player could put one (`toweloutdoors`)

Date 2026-12-22. Status: built from code, offline checks pass, NOT RUN in game. Switch `toweloutdoors` (tuning `kTowelOutdoors`), **default ON** (owner rule 2026-12-22 for water and beach fixes: smooth behaviour fixes there may ship on). Counters 28696-28699 (block 28696-28703).

## 1. Cause [verified, decompiled `BeachTowelPosture`]

- The player's "Relax on Towel" is `BeachTowelPosture.EnterBeachTowel` on a terrain click. Its `Definition.Test(ref parameters, ...)` checks the clicked point: `Terrain.GoHere.SharedGoHereTests` (no room of a closed venue), the hit type (no building, pool wall, road or water), not a world lot, `GlobalFunctions.IsPointOnHill` (the "NotOnSlope" tooltip), `Route.IsPointRoutable`, `World.HasPool`, and `World.GetRoomId(..., LightBlocking) == 0`. All of these sit inside `if (!parameters.Autonomous)`.
- Autonomy reaches the same interaction through `BeachTowelPosture.AutonomousEnterBeachTowel`. Its `Definition.Test(Sim, Sim, bool, ref ...)` only asks for a resort (checked in, or a selectable Sim on a controllable lot) or `Lot.MetaAutonomyType.BeachVenue`, a Sim not already on a towel, and fewer `BeachTowel` objects on the lot than `kNumBeachTowelsToDisallowAutonomy`. No position test.
- Its `Run` pushes `EnterBeachTowel` with `Hit = LotTerrain` at `Actor.Position`, autonomous, so none of the placement tests run. `CreateAndRouteToTowel` then starts `FindGoodLocationNearby(SameLot | Outdoors, Routable | LocatorMustBeOnGrassDirtOrSand)` from the Sim's feet and has no other fallback.
- Effect: a Sim standing in the resort lobby, a changing room, a pool or on a dune takes the autonomous offer, and the towel lands on the first outdoor spot the search finds from there. Harness logs (`fglnonescan ... BeachTowel`, 11 lines): towels put 2.6 - 12.8 m from the Sim, in doorways and on paths [verified, logs].

## 2. Fix

`TowelOutdoors.cs` swaps `AutonomousEnterBeachTowel+Definition.Test` (whole method, stub `TestOrig`, installed from `ApplyTuned` only when `kTowelOutdoors` is True at load). After EA's own answer:

- EA's false, or a non-autonomous call: EA's answer.
- EA's true and autonomous: EA's own player test is asked for the Sim's position (`Fixes.ToPlayerTest`: `EnterBeachTowel.Singleton.Test` with a `LotTerrain` hit at the Sim's feet, `Autonomous` false). When it refuses for a placement reason (`GenericFail` or `Gen_BadTerrainType`, the codes of the tests listed above), the offer is refused; any other code (tuning, availability) keeps EA's true.

The Sim takes the offer again later from open sand, where the towel lands at its feet as EA's search intends. No EA method body is copied; no tuning value changes.

Not touched: player orders (a click runs `EnterBeachTowel`'s own test as before), the towel search itself, resorts' check-in rules. All Sims, household included (docs/1024: no teleport, fake or save change).

Differs from EA: autonomy offers the towel less often on lots where Sims stand indoors or in pools; it never routes to a spot EA would have refused for a click.

## 3. Counters and checks

| Slot | Meaning |
|---|---|
| 28696 | refused (switch on) |
| 28697 | would refuse (switch off at runtime, hook installed) |
| 28698 | errors |
| 28699 | EA's true kept (the spot passes EA's player test) |

`Fixes.TowelOutdoorsCheck run|result` (`TowelOutdoorsChecks.cs`): `run` checks the decision rows; `result` logs one line `toweloutdoors result (switch on|off): would 28697=<n>, fixed 28696=<n>, kept 28699=<n>, errors 28698=<n>`. Agent dump keys `toweloutdoors_refused/_would/_errors/_kept`.

## 4. Forced repro

`tools/harness/repros.json` `toweloutdoors-force`, queue `tools/harness/queues/force-toweloutdoors-1222.json` (Baseline-IP-Spring, default package). Agent step `toweloutdoors_force` (`ForceTowelOutdoorsHandlers.cs`):

- `setup`: scans every beach venue of the world for a spot EA's player test refuses for a placement reason (a room first) and a control spot it passes; queues EA's Teleport Me Here onto the refused spot (resorts are skipped: they need a check-in).
- `trigger`: gate (the Sim must be on that lot, else the job fails before any verdict); in one call the Sim is set down on the refused spot and EA's autonomous `Definition.Test` is called through a bind-ok delegate, then on the control spot.
- `read`: off arm `verdict: BROKEN` (EA's true kept, would 28697 up); on arm `verdict: FIXED` (refused 28696 up and the control spot kept, 28699 up); errors 0.

## 5. Unbounded worlds

Per call work: one EA placement test at one point. No world-size constants, no caches.

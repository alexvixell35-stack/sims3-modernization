# 4700. Career limos leaked by the Seasons UFO test (careerlimo, careerlimosweep)

2026-12-22. Built from code; offline checks pass; no off/on arm run in game yet (see "With simler90's core mod").

## Bug [verified, decompiled 1.67]
- `SimRoutingComponent.SetRouteOptions` runs for every route a Sim creates: `CreateRoute`, `CreateRoute(flags)`, `CreateRouteAsAdult`. That covers route plans and every `IsPointRoutable` test in interaction Tests.
- With Seasons (EP8) it calls `OwnerSim.GetOwnedAndUsableVehicle(LotHome, false, false, false, true)` only to test `is CarUFO`. It drops the answer.
- For a Sim with no usable car of its own, that method ends in `Sim.GetCareerCar`. This builds a new car:
  - `Political`, `Business` or `Criminal` `GetCareerCar` at `kLevelForLimo` builds a `CarLimo`.
  - `Music` builds a pink or blue limo, or the rock tour bus.
  - A retired career does the same.
  - Each car is made with `CreateObjectOutOfWorld` and has `DestroyOnRelease` set.
- Two earlier branches of the same method behave the same way:
  - `PerformanceCareer.GetCareerCar`, at `kLevelForALimoRide`;
  - the FortuneTeller ScamArtist limo.
- Nobody releases these cars, so one car leaks per route.
- `UpdateRoutingOptionsFromLeader` and `Sim.MakeSimGoHome` (7 args) drop the car in the same way.
- EA's load cleanup for such cars is never called:
  - `CarpoolWithDriver` (so `CarLimo` and `HoverCarLimo`) implements `IDeletedIfOutOfWorldOnLoad`;
  - `LotManager.CleanupObjectsNotOnLot` deletes those cars when they are out of the world;
  - but `CleanupObjectsNotOnLot` has no caller (docs/09).
- So the leaked cars also stay in saves. There is a community report of "tens of thousands of career limos" (docs/09).

## Fix
- **careerlimo** (ON):
  - While EA's `SetRouteOptions` runs for a Sim, `Sim.GetCareerCar` answers null for that Sim. The probe rides `RouteOptionsHook` in RouteFixes.cs.
  - `GetCareerCar` is the last branch, and a career car is never a `CarUFO`. So the UFO test gets the same answer, and no car is built.
  - A performer car is still built, because skipping that earlier branch would change which branch answers. When `SetRouteOptions` returns, it is destroyed if it is still out of the world, has no driver and is not the Sim's reserved vehicle. This is the same thing EA's other callers do with an unused `DestroyOnRelease` answer.
  - The hooks go in only when the switch is on at load.
- **careerlimosweep** (ON):
  - Once per sim-hour (`VlHourly`, VehicleLeaks.cs), every `CarLimo` and `HoverCarLimo` is checked.
  - A limo is an orphan when all of these hold: out of the world, not in an inventory, no parent, no driver, `UseCount` 0, interactions on, `DestroyOnRelease` set, and it is no Sim's reserved vehicle.
  - An orphan seen in two passes in a row is destroyed.
  - At most 500 are destroyed per pass. When a pass is full, another pass runs 5 sim-minutes later.
  - This is EA's own `IDeletedIfOutOfWorldOnLoad` rule, made stricter. It also clears the limos already in a loaded save within the first two passes.

The game stays the same: a limo that drives, is parked, is used or is reserved is never touched. No tuning value is read or changed, and no route or player order is involved.

## Coordination with limoleak (docs/984 s6, post/rworld-1204)
- `limoleak` destroys the scam-artist limo noted at the three drop sites. `careerlimo` is a separate switch and works together with it.
- Inside `SetRouteOptions`, `careerlimo` makes `GetCareerCar` answer null, so `limoleak` simply sees no career car there.
- Career limos dropped at the leader and go-home sites are not covered by `careerlimo`. `careerlimosweep` collects them, and the scam limos as well.
- Both branches edit `RouteOptionsHook.SetRouteOptionsHook`: `limoleak` adds `LimoEnter`/`LimoExit` and this fix adds `ClEnter`/`ClLeave`. Merging means keeping both brackets around `SetRouteOptionsOrig`.

## Counters 41800-41808
| slot | meaning |
|---|---|
| 41800 | career cars not built (careerlimo on) |
| 41801 | career cars built and dropped in SetRouteOptions (switch off, would) |
| 41802 | errors |
| 41803 | performer cars destroyed after SetRouteOptions |
| 41804 | SetRouteOptions probes that reached GetCareerCar |
| 41805 | orphan limos destroyed (careerlimosweep) |
| 41806 | orphan limos the sweep would destroy (switch off) |
| 41807 | orphan limos first seen (marked) |
| 41808 | sweep passes |

## Proof
- Forced repro `careerlimo-force`, queue `tools/harness/queues/force-careerlimo-1222.json`.
- The agent step `careerlimo_force` makes an NPC with no job Political at the limo level, using EA's own `AcquireOccupation` and `PromoteSim`. It throws when EA's answer for that Sim is not a throwaway limo. Then it runs 20 × `CreateRoute`.
- `CareerLimoCheck("sweep")` runs two passes.
- Off arm: 20 new out-of-world limos, would 41801 ≥ 20, and the sweep shows would 41806.
- On arm: no new limo, fixed 41800 ≥ 20, and the sweep shows fixed 41805 (it destroys the off arm's limos).
- Before the arms, `careerlimo_force` with `n` 0 asks `Sim.GetCareerCar` outside the UFO test, switch off and then on. Both must answer the career's own limo (`verdict: KEPT`).
- No off/on arm run in game yet.

## With simler90's core mod
- The first load (2026-12-22, Bridgeport) gave no arm: `GetOwnedAndUsableVehicle` answered null for each limo-level NPC, while `Political.GetCareerCar` answered `CarLimo`.
- Cause [verified, decompiled UPDATE242]: that install has simler90's Gameplay Core Mod. Its `GetOwnedAndUsableVehicle` asks the performer, scam-artist and `Sim.GetCareerCar` branches only with `bAddPending` true. The UFO test passes false, so the method answers null before it reaches our hook.
- EA's own body has no such test: with no other vehicle it always ends in `Sim.GetCareerCar`.
- The hook was not involved. Outside `SetRouteOptions` it returns the original body's answer as is, and a real ride (`bAddPending` true) still gets its limo.
- With that mod there is no leak from the UFO test, and `careerlimo` has nothing to do. `careerlimosweep` still clears limos leaked before the mod was installed.
- The off/on arms need an install without that mod.

## Siblings
- `UpdateRoutingOptionsFromLeader` and `MakeSimGoHome` (7 args) drop career cars too (see above).
- `LearnToDriveSkill` asks with `bAllowUFO` false and hands the answer on; it is not a leak.
- `GoHereWithSituation.ShouldCarBeUsed` and `GetProperLeader` / `CanBePreferredLeader` destroy their `DestroyOnRelease` answers.

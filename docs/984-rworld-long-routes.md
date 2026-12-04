# 984. Long and off-lot routes: land-connectivity memo, the no-bikes vehicle pick, leads

2026-12-04, branch `post/rworld-1204`. Run logs (stall-watch script stacks and `routefail job:` rows of ~2,100 native logs
since 2026-11-10, 261 of them since 2026-11-27) + decompiled C# (EA 1.67, simler90 core 242, NRaas source) + semgrep.
Built, default off, **not yet run in game**. Prior work this does not repeat: docs/513, 514, 544 (vehicle leaks), 677
(`nearestlotlazy`), 689/800 (`jobyieldroad`, the off-screen road search), 693 (`cartrip`), 804 (trip arrivals), 851
(`boattaximemo`), 855 (`unseentraffic`), 886 (`followveh`), 890 (`carpoollog`), 910 (`taxiwarm`, PR #908).

## 1. What the logs say

| Signal | Count | Read |
|---|---|---|
| sim-thread stalls with leaf `World_ArePointsConnectedByLand` | 240 rows in 117 runs (150-548 ms; 189 before 11-27, 51 after) | §2 |
| of them with a whole stack | `StreetParking.ParkingIsOnSamePieceOfLand < Lot.HasValidStreetParking < CarNpcManager.InitCarForLotRoute` 16, `SimRoutingComponent.EnterHouseboatThroughGangway` 26, `StrayPets` 4; the rest are cut to the leaf | §2 |
| stalls with leaf `World_FindPlaceOnRoadOffScreen` | 2,669 rows (logs without their -full copies), 2,667 of them 11-20 to 11-27, 2 since 12-01 | fixed by `jobyieldroad` (docs/689, 800) |
| vehicle-frame stalls since 11-27 | 13 rows, none repeated (Bicycle.GetOut pose 1.5 s once, `Car.Startup`, carpool scheduling) | no lead |
| `routefail job` GoToLot result 18 (`FailedBecauseDestinationPortalLocked`) | 6,753 rows, 5.9 ms mean | NPC visits to a lot behind locked doors (player locks: never bypassed); lead §5.3 |
| `routefail job` VisitLot / GoToLot / VisitCommunityLot / GoToVirtualHome / GoHome result 10 (`NoDestinationSpecified`) | 3,749 rows, 3.5 ms mean, spread over many Sims | lead §5.2 |
| `routefail job` GoHome result 16 (`NoPathToDestination`) | 1,024 rows, 19.7 ms mean, max 1,058 ms | mostly stranded Sims (every route of the same Sim fails at 0 ms: island without a boat), see docs/183 §8, 851, 853 |
| script errors with a vehicle or lot-route frame since 11-15 | 0 of 44 | stable |

The off-lot routing cost that is left in the logs is the land-connectivity query; vehicle code is stable.

## 2. `landmemo` / `landmemoverify` (LandMemo.cs, counters 6620-6629)

[verified, decompiled] `World.ArePointsConnectedByLand` (native: two closest-waypoint searches, `ClosestWaypoints_Find` in
the stall stack scans, and an island compare) has no cache. Its repeated asks are fixed pairs:
`Lot.HasValidStreetParking` asks the lot position against each of up to ten street parking spots on every NPC car sent to a
lot (`CarNpcManager.InitCarForLotRoute`) and for every lot that `LotManager.GetNearestLot(requireStreetParking)` tests
(`nearestlotlazy` stops at the first good lot, but on island worlds most nearer lots fail and are tested on every call);
`CarpoolManager.CheckIfSimShouldSkipCarpool` asks lot against lot. Lot positions and parking spots do not move in live mode.

Switch on: the bool answer is kept per exact pair of points (order kept) for `kLandMemoMinutes` (240) sim-minutes. Live mode
and the sim thread only; a point on a houseboat lot is never kept (the lot moves with the boat). Cleared at build/buy exit
(`LotManager.ExitingBuildBuyMode`), on any call outside live mode (edit town, CAS), when the Seasons pond freeze state
changes, at world quit, and when 1,024 rows are full. Result-identical as long as the terrain stands [inferred: the native
query reads only the static routing graph; `landmemoverify` runs EA's call on every hit and counts a difference in
[6626]]. Not household-gated: the answer is EA's answer.

Check `LandMemoCheck run`: up to eight lots with street parking ask `HasValidStreetParking` twice (the second pass must be
memo hits with the same answers), then every kept row is compared with EA's call. Spool job `s1920-landmemo` (off/on ABBA,
dropped, not run). Siblings: §4.

## 3. `vehpick` / `vehpickhh` (VehPick.cs, counters 6630-6634) - walking vs driving choice

[verified, decompiled EA 1.67] `Sim.GetOwnedAndUsableVehicle(Lot, bool bAddPending, bool bAllowBikes, bool, bool)`: the
preferred-vehicle branch applies the bike rule to the wrong variable,
`... CanUseVehicleRightNow(preferredVehicle, ...) && (bAllowBikes || (!(reservedVehicle is Bicycle) && !(reservedVehicle is MagicBroom)))`.
With no reserved vehicle that clause is always true, so a Sim whose preferred vehicle is a bike or a broom gets it although
the caller asked for no bikes. The no-bike callers: `Sim.GetVehicle` while carrying a child (CarryingChild posture), inside a
`GoHereWithSituation` (a trip with followers: `DoRouteWithFollowers` clears `AllowBikes`) and on the travel sit-in-car
interactions; `GoHereWithSituation.ShouldCarBeUsed` (a bike answer means "no car", so the group walks behind the cyclist
instead of sharing a car or taxi); `SetGoHereWithRouteOptions`, `GetInUFORouteAction`, the learn-to-drive pick. Every
other branch of the method honours `bAllowBikes`.

Fix: for a no-bikes ask whose Sim prefers a Bicycle or MagicBroom that is not its current interaction's selected vehicle
(EA returns that one first, on purpose), the preferred vehicle is cleared for this one call and put back in a `finally`
(`SetPreferredVehicle` only stores an object id). EA's method then runs its next branches unchanged (motorcycle, inventory,
parked cars, career car). Never on the autonomy worker. NPCs with `vehpick`; household and selectable Sims need `vehpickhh`
too (a visible change: a household group trip or a parent carrying a toddler takes the car or a taxi as EA meant). Player
orders keep their target; only the vehicle EA itself meant to exclude is skipped.

simler90's core mod (242) already tests the right variable; with it installed the fix changes nothing. Check
`VehPickCheck run`: the active Sim's preferred vehicle is set to an ownable bike on its home lot, the no-bikes ask must not
answer it (switch-off answer reported as EA's), preferred vehicle restored. Spool job `s1921-vehpick` (dropped, not run).

## 4. Siblings (tools/static/rworld-siblings.semgrep.yml)

Run over the decompiled Sims3GameplaySystems / Objects / StoreObjects, `mods/` and the NRaas source
(`semgrep --no-git-ignore --max-target-bytes 0`; the default 1 MB cap skips `Sim.cs`):

- `type-rule-on-other-variable` (vehpick shape): EA `Sim.cs` GetOwnedAndUsableVehicle (fixed here); NRaas `SimEx.cs:169`
  (a copy of EA's method with the same bug; NRaas uses it only for the UFO test in its SetRouteOptions, where bikes do not
  matter: lead, not an NRaas PR). No other hit.
- `land-query-in-loop` (landmemo shape): EA `StreetParking.ParkingIsOnSamePieceOfLand` and `LotManager.GetNearestLot` (both
  covered by the memo, which sits under them); our own `LandMemoCheck` and two ts3agent repro handlers (test code).
- `owned-vehicle-answer-not-released` (§5.1): EA `SimRoutingComponent.SetRouteOptions` (EP8 UFO test),
  `SetGoHereWithRouteOptions`, `Sim.MakeSimGoHome` (`as IOwnableVehicle`).

## 5. Leads (not built)

1. **Scam-artist limo leak.** `GetOwnedAndUsableVehicle` builds a new out-of-world `CarLimo` (DestroyOnRelease) on every
   call for a FortuneTeller ScamArtist at level >= `kLevelNeededForLimoRide` (8). Three callers (§4) only test the
   answer's type and never destroy it: one leaked car object per route plan of that Sim with Seasons installed. simler90's
   core mod skips the branch for `bAddPending` false, which covers all three. A safe fix outside the core mod needs a
   caller-side destroy (a reuse cache is unsafe: `HasBeenDestroyed` turns true only a frame after `Destroy`).
2. **VisitLot / GoToLot result 10.** `VisitLot.Run` calls `Lot.RouteToMailbox(..., doRoute: false)`, which returns an
   unplanned route when the lot has no mailbox and a failed one when the mailbox plan fails; the route is still handed to
   `DoRouteWithFollowers` before the `PlanToLotEx` fallback. The 3,749 result-10 rows are cheap (3.5 ms) but each one is a
   route job round trip before the real plan; also `PlanToLotCore` for a lot with no entry points.
3. **GoToLot to a locked lot.** 6,753 result-18 rows (NPC visits whose every entry door is locked, rooms 0>0); up to 47 per
   Sim in one run. Player locks are never bypassed; a per Sim and lot failure memo for autonomous visits would stop the
   repeats (see `autonomyfailcooldown`, docs/577).
4. `UnchartedIslandMarker.IsUnchartedIsland` counts objects on the lot on every call (inside `GetNearestLot`'s test, the
   `Query_CountObjectsOnLot` stall leaf in docs/677).

## 6. Switches, counters, proof

| Switch | Default | Counters | Proof status |
|---|---|---|---|
| `landmemo` | off | 6620-6629 | built from code + 240 stall rows, not yet run in game; spool job s1920 dropped |
| `landmemoverify` | off | 6626 | diagnostic |
| `vehpick` | off | 6630-6634 | built from code (decompiled EA), not yet run in game; spool job s1921 dropped |
| `vehpickhh` | off | 6631 | household variant, same status |

Offline: `tools/selftest/rworld` (RworldCore: memo freshness, scope, size; hide rule). Spare slots 6635-6659.

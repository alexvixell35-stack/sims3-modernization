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

### 3.1 Learn to Drive throws on a bike "car" (2026-12-21, decompiled, built, NOT RUN)

[verified, decompiled `LearnToDriveSkill`] `TryGetCarForLearnToDrive` asks `GetOwnedAndUsableVehicle` with `bAllowBikes: false` for the teen, then the adult. With the preferred-branch bug above, a Sim whose preferred vehicle is a bike, scooter, motorcycle or broom gets it as the lesson's "car". Later `LearnToDrive.ResetCarTuning` does `((Car)mCarTuningChangedVehicle).UpdateCarSoundSpec()`, which throws an InvalidCastException (a script error), and the adult cannot ride along.

Learn to Drive is a household activity, so vehpick alone does not reach it. Fix: `VpLtdHook` wraps `TryGetCarForLearnToDrive`; inside it the `vehpickhh` gate is lifted (an EA crash fix), and `vehpick` still decides. Counters 13380 (household learn-to-drive picks whose preferred bike was hidden; also counted in 6630) and 13381 (errors), 13382-13389 spare.

Forced repro plan: set a household teen's preferred vehicle to an owned bike, keep a car on the lot, start Learn to Drive with an adult. vehpick off: the lesson picks the bike and the lesson end throws InvalidCastException. vehpick on (vehpickhh off): the car is picked, no exception, counter 13380 counts.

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

## 5. Leads (the first four are built in §6)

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

## 6. The §5 leads, built (RworldLeads.cs, counters 6635-6659)

Built 2026-12-04 on the same branch, default off, **not yet run in game**. Own approach from EA's code; nothing taken
from simler90's core mod (which skips the limo branch for one kind of caller; here the three dropping callers destroy it).

- **`limoleak`** (6635-6638). The three sites that drop the scam-artist limo (`SetRouteOptions` through our existing
  `RouteOptionsHook`, `UpdateRoutingOptionsFromLeader`, `Sim.MakeSimGoHome` with 7 arguments) run inside a scope. While
  a scope is open, `VehPickHook` notes each fresh out-of-world `CarLimo` it answers for a ScamArtist at the limo level
  (EA's own branch condition). When the site returns, a noted limo for the same Sim that is still out of the world, has no
  driver and is not the Sim's reserved vehicle is destroyed, as EA's other callers (`ShouldCarBeUsed`,
  `GetProperLeader`, `CanBePreferredLeader`, the subway pick) do. Sites can yield, so a limo noted for another Sim is left
  to its own caller. Nothing visible changes (the car was never placed), so there is no household variant.
  [inferred: without the core mod, one car object per route plan of such a Sim; no Sim like that in our test saves.]
- **`mailroute` / `mailroutehh`** (6640-6643). `Lot.RouteToMailbox(..., ref r, doRoute: false)` hands back an
  unplanned route (no mailbox) or a failed one; `VisitLot.Run` and the Door visit code run it when it is merely non-null.
  `SimRoutingComponent.DoRoute` on it runs the route-fail behaviour and adds `ExitReason.RouteFailed` before their own
  `PlanToLotEx` fallback (VisitLot removes that exit reason, the Door code keeps it [inferred: it can end the fallback
  route]). Fix: with `doRoute` false and a plan that did not succeed, `r` comes back null; all five doRoute-false callers
  handle null (VisitLot, Door, WelcomeWagonSituation, AskToStayOverDescendantHome; their bool answer is unchanged).
  NPCs with `mailroute`, household and selectable Sims also with `mailroutehh`.
- **`lockvisit` / `lockvisithh`** (6645-6650). In the existing `GoToLotHook`: an autonomous `GoToLot` below
  user-directed priority that fails while every door of the target lot is locked to the Sim (EA's
  `CommonDoor.IsAllowedThrough`, at least one door, Sim not on the lot) records (Sim, lot); the same trip is refused at
  once (Run returns false, as EA's failure) for `kLockVisitMinutes` (120) sim-minutes while every door stays locked. A
  door unlock or the ttl drops the row. Player locks are never bypassed; a player order (not autonomous, or
  user-directed) is never refused or recorded; household Sims only with `lockvisithh`. 512 Sims at most (full: cleared).
- **`islandmemo` / `islandmemoverify`** (6652-6657). `UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker` (a
  `Lot.CountObjects` per call, inside every lot `GetNearestLot` tests) is kept per lot. Cleared when an
  `UnchartedIslandMarker` starts up or is destroyed (object add / remove, lot placement and streaming), at build/buy exit,
  on any call outside live mode and at world quit. Sim thread only. The verify switch counts a kept answer that differs.

Check `RworldLeadsCheck run`: every lot asked twice (island hits, same answer as EA's count) and a mailbox route of a
lot without a mailbox with `doRoute` false (null = fixed). limoleak and lockvisit are counted in natural play. Spool
job `s1922-rworldleads` (off/on, dropped, not run). Offline: `tools/selftest/rworld` (LimoDrop, MailDrop, LockScope,
LockAll, LockRefuse).

Siblings (two more rules in `tools/static/rworld-siblings.semgrep.yml`):
- `unplanned-route-out-param-run`: VisitLot.cs:194 and Door.cs:833 (both fixed by `mailroute`); the other two hits are
  the fallback routes, which are planned (false positives of the rule).
- `per-call-object-count-predicate`: `UnchartedIslandMarker` (fixed), `TombRoomManager.CreateOrRemove...` (has side
  effects, not hot) and `Trashcan.IsTrashCanOnLot` (2 callers, not in any stall): leads.
- New lead: `AskToStayOverDescendantHome` plans the mailbox route with `doRoute` false, then tests
  `Actor.LotCurrent != Target`, which is always true before the route runs, so the planned mailbox route is never used
  and a second plan to the lot follows (one wasted plan per such visit).

## 7. Switches, counters, proof

| Switch | Default | Counters | Proof status |
|---|---|---|---|
| `landmemo` | off | 6620-6629 | built from code + 240 stall rows, not yet run in game; spool job s1920 dropped |
| `landmemoverify` | off | 6626 | diagnostic |
| `vehpick` | off | 6630-6634 | built from code (decompiled EA); forced run r84 (2026-12-26) had simler90's core loaded, so EA's own method was not tested; needs a load without that mod |
| `vehpickhh` | off | 6631 | household variant, same status |
| `limoleak` | off | 6635-6638 | built from code (decompiled EA), not yet run in game; no test Sim; counted in natural play |
| `mailroute` / `mailroutehh` | off | 6640-6643 | built from code + 3,749 result-10 rows, not yet run in game; spool job s1922 dropped |
| `lockvisit` / `lockvisithh` | off | 6645-6650 | built from code + 6,753 result-18 rows, not yet run in game; counted in natural play |
| `islandmemo` | off | 6652-6657 | built from code (docs/677 stall leaf), not yet run in game; spool job s1922 dropped |
| `islandmemoverify` | off | 6656 | diagnostic |

Offline: `tools/selftest/rworld` (RworldCore). Spare slots 6639, 6644, 6651, 6658-6659.

### 7.1 Forced repros (2026-12-21)
Queue `tools/harness/queues/force-pr922-1221.json` runs one job per repro: `landmemo-force`, `islandmemo-force`, `mailroute-force`, `lockvisit-force`, `limoleak-force`, `vehpick-force` (repros.json). Each job turns the switch (and its hh variant) off, then on, at runtime. Every hook installs at load, so the default package is used.
Each arm calls the fix's `<Sw>Check` force step and then its `result` line, `<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n`, written to the log. New would counters: landmemo 26220, islandmemo 26221. The other fixes already had would counters (6632, 6637, 6642, 6648).
lockvisit passes EA's failed GoToLot result to the hook instead of replaying the route. limoleak gives an NPC EA's ScamArtist career at level 8 (needs Supernatural, Baseline-BP-Spring). The verify switches stay exempt because they are diagnostics.
Built from code, not yet run in game.

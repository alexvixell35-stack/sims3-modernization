# Clouded lots and world / calendar mutations (lane A: seasons, holidays, festivals, venue swaps) (2026-12-09)

Branch `feature/clouded-mutation-catchup-seasons-1209` on dev `merge/clouded-cost-1208` @ `59dc10d06` (the brief named
`736211c29`, which is not on the dev remote; `59dc10d06` is the branch tip after 1208m). Temporary doc name (the merger
assigns the number). Static study + two fixes built (section "Built"), no game run (testing focus: exact page-in / page-out).

Sister lane B (object-local time: alarms, decay, growth, spawners, deliveries) is not duplicated here. Overlap noted per row.

## What catch-up already does (read in our code, [verified])

- Born page-in (`CbFinish`, CloudedBorn.cs): EA post-load step (`EnsureLotObjects`, caches, venue recount `CbVenueReplay`), census
  check, then `CbDayReplay` (G6 daily cleanup object loop when a 3:00 passed since `CbBornSince`, flag-pole wind state, G7 bar
  venue open / close lights and ambience), then `CxCatchUp` (lot AlarmManager replay in virtual time, allow list), time statues,
  spawner sweep.
- World-start replay `CbWorldStartReplay` (CloudedReplay.cs) runs per page-in check row; its last step `CbSpecialReplay`
  (CloudedSpecial.cs) calls `SeasonalLotMarker.UpdateSeason(false)` on the lot's markers (needs `kCloudedFestivals`).
- Re-cloud page-in: `CbFinish` returns at `RcIsOut(id)` into `RcFinish`, which runs `CxRecloud` from `RcLot.OutT` (memory only).
  **It does not run `CbDayReplay`**: no cleanup replay, no flag-pole state, no bar-venue open / close state on a re-clouded lot.
- Wildflower spring pick: `CbWildflowerPick` (ScriptHotSpots.cs `WildflowerTaskHook.GrowHook`) pages a *born* pick in before EA's
  placement. Whether a *re-clouded* pick is in `CbIndex` is not checked [inferred: no].
- Festival lots: `kCloudedFestivals` lifts the `SeasonalLotMarker` pin; a born festival lot pages in at once (`SpecialDue`).
  Re-cloud of a festival lot has happened (CloudedRecloud.cs comment: 12-06 d1 Plaza Park festival, 20 effects), so M1-M5 are live
  for re-cloud whenever the festival switch / re-cloud runs.
- Weather stone: `CloudedWeatherStone.cs` (docs/370 §63).

## Mutation table (EA paths relative to game-copy/decompiled/Sims3GameplaySystems; "Obj" = Sims3GameplayObjects)

Ranked by likelihood x visibility. V = read in decompiled code, I = inferred. Static RE by a sub-agent; M1 / M5 chain re-read
by hand (Lot.cs:7820-7917) [V].

| id | trigger | site | what changes | how EA finds objects | paged-out lot sees | player-visible if missed | V/I | covered? | fix direction |
|---|---|---|---|---|---|---|---|---|---|
| M1 | daily 3:00 global alarm (LotManager.cs:523), not the season event | `CleanUpLotsAndInventories` :600 -> `Lot.MagicallyCleanUp` :7729 (marker kick :7824) or `MagicallyChangeSeason` :7854 -> `ChangeSeason` :7864 -> `SeasonalLotMarker.UpdateSeason` :1037 -> `SetSeason` :809 | festival set of the old season hidden, new set shown, blockers moved, `World.LotSnowUpdate`, impostor rebuild | `lot.GetObjects<SeasonalLotMarker>` | skipped (no marker) | summer booths in winter until the next 3:00 after page-in (up to ~24 h) | V | yes: `CbSpecialReplay` UpdateSeason(false) on born and re-cloud page-in (needs `kCloudedFestivals`) | keep; also verify the page file keeps the out-of-world season items and remaps the marker's `mSeasonalItems` guids (I, see M17) |
| M2 | same kick | `SeasonalLotMarker.IsKickNeeded` :1079-1133 | "festival started" notification + sound, `kFestivalStarted` event, `UpdatePreferredVenuesForSim` for every Sim | via the marker | lost | no notification; wishes / opportunities miss the event | V | no | at page-in, if a season boundary was crossed since t0, call EA's `IsKickNeeded()` (public) once; its notification fires late (acceptable) or send only the event |
| M3 | marker-owned daily lot alarms | `SeasonalLotMarker.UpdateAlarms` :333-356, `StartSearchLights` :358 (private) | festival searchlights on / off | `LightGameObject.TurnOn/OffAllSearchLights(lot)` | alarms die with the destroyed marker [I] | UpdateSeason re-adds the alarms (:1075) but lights stay off until the next opening hour: dark festival | V | no | after UpdateSeason at page-in: inside opening hours and season set != Construction -> `TurnOnAllSearchLights(lot)`, else off (same shape as `CbBarReplay`) |
| M4 | any read | `Lot.Name` :1378-1395; `GetMetaAutonomyVenueType` festival case ~:3410 | record values computed from the marker | `GetObjects<SeasonalLotMarker>` | name = raw name, venue = ConstructionFestival | wrong map name; egg hunt (M5) and SpringDanceFloor (Obj SpringDanceFloor.cs:64) gate on it | V | partly (born festival lots page in at once) | re-cloud: refuse festival lots in `RecloudDecide`, or answer the reads from a page-out cache |
| M5 | `ChangeSeason` :7906-7917, then a daily alarm | `EggHuntController` ctor :47-50, `RefreshEggs`, `PlaceEgg` | controller on the Lot record; EasterEgg objects placed by position | lot bounds only | EA can place eggs on a paged-out lot (outside the page file) [V for the path, I that it fires while out]; no marker -> no hunt starts | stray / doubled eggs, or no hunt | V/I | no | pre-hook `RefreshEggs`: skip (defer) while the lot is out; page-in runs `ChangeSeason`'s egg step for a SpringFestival venue |
| M6 | `kSeasonTransition` -> Winter | `Wildflower.OnSeasonChanged` :388-402; lifespan alarm :291 | uncollected flowers fade | `Queries.GetObjects<Wildflower>()` (global) | missed; the object's alarm goes with it (lane B overlap) | wildflowers in snow after a re-cloud page-in | V | no | at page-in in Winter: EA's private `OnBaseLifespanEnded` per flower (reflection), or `FadeOut(false, true)` |
| M7 | `kSeasonTransition` -> Spring, hourly alarm | Wildflower :404-440, `OnGrowWildflowersOnLot` :446 | one flower placed on a random community lot | `GetAllCommunityLots` + `PlaceObjectOnLot` | object created on a clouded lot (re-cloud case) [V path] | overlaps with page-file objects | V | born: yes (`CbWildflowerPick`); re-cloud: no [I] | extend the pick to `RcIsOut` lots (page in first) |
| M8 | `kSeasonTransition` | LeafPile listener :1390, handler :1562 | pile turns rotten (material + stink) | per-object listener | listener gone with the object | fresh pile a season later | V | no | at page-in, if a boundary was crossed since t0, call the private handler by reflection |
| M9 | Seasons update | `SeasonsManager.DropLeaves` :2344-2368 | `World.DropLeavesFromTrees` / `DecayLeaves(lotId)`; record `NextLeavesUpdateTime` (Lot.cs:1822) | `LotManager.AllLots`, native per lot | native call still runs; leaves with no tree objects unknown | thin leaf cover for a while | I | catches up on later updates | none |
| M10 | global weather; marker swap | `WeatherControl.SetTerrainCoverAmounts` :2855; `World.LotSnowUpdate` (SeasonalLotMarker.cs:1009) | snow on terrain / objects | engine | engine-driven | snow mismatch on a swapped festival set | I | partly (UpdateSeason calls LotSnowUpdate on a swap) | `World.LotSnowUpdate(lotId)` at page-in if cheap |
| M11 | pond freeze (global) | SeasonsManager.cs:2762-2830 -> `PondManager.OnPondStateChanged` :529 | pond interactions | `GetObjects<LotPond>()` | skipped | none: `LotPond` reads the state live (:187-191) | V | self-heals | none |
| M12 | hourly freeze / melt event (SeasonsManager.cs:3548) | Snowman.cs:1617/1634; Obj Igloo.cs:427/439 | melt progress, then destroy + puddle | per-object listener | missed | whole snowman in summer for a few hours | V | partly (melt resumes) | call the melt handler for the missed hours (capped) at page-in; lane B overlap (object-local time) |
| M13 | `kSeasonTransition` | FacePaintingBooth.cs:495/536, `UpdateParts` :545 (private); `OnCreation` :501 reads the season | seasonal face-paint list | per-object listener | missed | last season's patterns | I (does page-in run OnCreation?) | unknown | call `UpdateParts` by reflection at page-in (idempotent) |
| M14 | OnStartup | `Vehicle.OnStartupFogSnow` :1585 | frost / snow on parked cars | per object | n/a | none | V | self-heals | none |
| M15 | daily plant alarm + OnStartup | `Plant.UpdateSeasonalState` :3683 | dormant / leafless state | per object | n/a | none | V | self-heals (lane B overlap: growth) | none |
| M16 | daily 3:00 | `Lot.MagicallyCleanUp` :7729-7822 | clean, repair, throw away; puddles, burnt tiles | `FindAllObjectsToClean`; tiles engine | objects skipped | re-cloud page-in brings back the page-out mess | V | born: yes (`CbCleanupReplay`); **re-cloud: no** (RcFinish skips `CbDayReplay`) [V] | run `CbDayReplay` from `RcFinish` with t0 = `OutT` (cleanup, flags, bar lights) |
| M17 | `PostLoadLot` (LotManager.cs:913-922), LotType setter :1537, `SetLotType` :3557 | `Lot.EnsureLotObjects` :6368, marker branch :6442-6445 | a festival lot with no marker gets a new one | lot type | a paged-out festival lot can get a new empty marker; page-in then adds the page-file one [I] | `GetObjects<SeasonalLotMarker>()[0]` may pick the empty one: no festival set | I | unknown (docs/370 H9 "ENSURE: destroy unused before page-in"; check it covers re-cloud) | verify the H9 ensure dedupe on the re-cloud path |
| M18 | player action (not calendar) | `EditTownModel.ChangeLotType` :1914/:1928 -> `ChangeLotTypeHelper` :2015; `RealEstateManager.ConvertToResort` :798, purchase :872; `PlaceRequiredEPVenues` InWorldSubState.cs:632 (new game) | LotType / sub type on the record; invalid objects deleted; ResortManager added | `lot.GetObjects` | record changes; invalid objects are not deleted and come back at page-in [V] | objects not allowed for the new type | V | `PlaceRequiredEPVenues`: B4 `CbEpVenueHook` (other agent owns the ST BigPark item; read only) | pre-hook the Edit Town / resort conversion: page the lot in first |

Out of scope [V]: holiday house lights (residential lots with a household, native per-lot color), HolidayManager (buffs and
global alarms, no lot objects), NPC seasonal parties (residential), SeasonalGnome (active household's mailbox), grocery fireworks
(rabbit hole, pinned).

Time skips [V]: `SeasonsManager.Update` :2933 fires one `GoToNextSeason` per update from the old end time, so each crossed season
fires on consecutive ticks. A fix keyed on "boundaries crossed since t0" needs our own memory log of `kSeasonTransition` times
(memory only, nothing in the save); born lots are world-file state, so only re-cloud (t0 = `OutT`, same session) needs it.
Save / reload: `SeasonalLotMarker.PostWorldLoad` :1172 updates every loaded marker; save-complete (§67) pages every out lot in
before a save.

## Counts

18 mutation sites found. Covered today: 3 self-heal (M11, M14, M15), 1 replayed by our page-in (M1), 2 covered for born lots only
(M7, M16), 4 catch up through EA timers / engine (M9, M10, M12 partly). Need a page-in replay or guard: M2, M3, M4 (re-cloud),
M5, M6, M8, M13, M16 (re-cloud), M7 (re-cloud), M17 (verify), M18 (Edit Town / resort). 1 unknown (M13).

## Proposed next steps (when the lane is unparked)

1. `RcFinish` -> `CbDayReplay(lot, id)` with t0 = `OutT` (M16 re-cloud, bar lights, flags). Smallest change, biggest win.
2. Festival page-in step after `CbSpecialReplay`: searchlights by opening hours (M3), `IsKickNeeded` once if a boundary was crossed
   (M2), egg-hunt controller as `ChangeSeason` (M5); `RefreshEggs` pre-hook skipping out lots.
3. Season boundary log (memory) + page-in season step: Wildflower winter fade (M6), LeafPile rot (M8), FacePaintingBooth parts (M13).
4. Re-cloud wildflower pick (M7), M17 dedupe check, M18 Edit Town / resort pre-hook.
Each behind its own default-off switch under cloudedcatchup; household / unknown scope exits as `CxRun`. Ledger entries to add
(docs/51): marker GetObjects includes out-of-world items; page file remaps `mSeasonalItems`; EnsureLotObjects duplicate marker;
marker alarms die with the marker.

## Built (2026-12-09, static + selftest, NOT RUN)

Switch `kCloudedSeasonReplay` (default off, needs cloudedborn; `CloudedSeasonReplay.cs`):
- **M16 re-cloud day replay**: `RcFinish`, after `CxRecloud`, calls `CbSeasonRecloud(lot, id, OutT)` -> `CbDayReplay(lot, id, OutT,
  "recloud")`: the 3:00 cleanup object loop (when a 3:00 passed since the page-out, EA's own branch test and active-job exit),
  flag-pole wind state, bar-venue open / close state. Line `cloudedborn: day-replay lot=0x... cleanup=... flags=... bar=...
  path=recloud`; household / unknown scope: `... skipped household|unknown-scope path=recloud`. Born path unchanged
  (`CbDayReplay(lot, id)` = t0 from `CbBornSince`).
- **M3 festival searchlights**: `CbSpecialReplay` step "festival lights" after `UpdateSeason(false)`: EA's private
  `StartSearchLights` / `StopSearchLights` on the lot's marker, chosen by the hours EA's `UpdateAlarms` uses (constants or venue
  tuning) through `CloudedCore.InOpenHours` (wraps midnight; close hour = off). Line `cloudedborn: festival-lights lot=0x...
  start|stop open=.. close=..`. Runs only when `kCloudedFestivals` pages a festival lot (born or re-cloud).
- Selftest `tools/selftest/cloudedcensus`: InOpenHours cases, wiring and default-off checks, CbSpecialReplay 5 isolated steps.
- Build `ts3fixes.seasonreplay-1209` (Steam refs, all switches at their defaults).

Coverage after this branch: 18 sites found; covered 3 self-heal + M1 + M3 + M16 (born and re-cloud) + M7 born = 7 fully,
M9 / M10 / M12 by EA timers (partial); open: M2, M4 (re-cloud), M5, M6, M7 (re-cloud), M8, M13, M17 (verify), M18.

Queues: none written (coordinator 12-09: no game runs now). When unparked: one Steam SV correctness job (cloudedborn +
kCloudedCatchUp + kCloudedSeasonReplay + kCloudedFestivals; `recloud-kind:venue`, clock past 3:00, `recloud-in`; require the
`path=recloud` day-replay line, `scriptErrorsMax: 0`, household untouched) and an EA store-world copy; a festival job needs a
world with a festival lot (none in the shipped world files, docs/370 §70.3).

## Built, round 2 (2026-12-09, rebased on `736211c29`, static + selftest, NOT RUN; docs/370 §161)

| id | now | how |
|---|---|---|
| M1 | covered | born: page-in UpdateSeason; re-cloud: festival lots refused (M4) |
| M2 | covered (switch) | born: missed 3:00 kick replayed by EA's `IsKickNeeded` before `UpdateSeason`; re-cloud: M4 |
| M3 | covered (switch) | round 1; re-cloud: M4 |
| M4 | covered (always on) | `recloud refused lot=..: festival` (marker or `kEP8_Festival` sub type); pickers and the sweep skip it |
| M5 | covered (switch) | kick replay runs `ChangeSeason`'s egg step (no Sim part); `RefreshEggs` pages its lot in first |
| M6 | covered (switch) | page-in after a logged Winter transition: EA's `OnBaseLifespanEnded` per flower |
| M7 | covered | `CbWildflowerPick` already sees re-clouded rows (`CbIndex` = native rows) [verified, V-732-8] |
| M8 | covered (switch) | page-in after any logged transition: EA's `OnSeasonTransitioned`, listener removed as EA's Remove does |
| M9 | self-heals [inferred, I-732-9] | Lot record `NextLeavesUpdateTime` keeps running |
| M10 | covered (switch) | `World.LotSnowUpdate` at page-in |
| M11, M14, M15 | self-heal | unchanged |
| M12 | covered (switch) | each logged freeze / melt event after t0 through EA's handler, in order |
| M13 | covered (switch, random-equal) | `UpdateParts(current season)` once after a logged transition |
| M16 | covered (switch) | round 1 |
| M17 | covered [inferred, I-732-11] | born: H9 ensure; re-cloud: M4; type change: M18; save: save-complete pages in |
| M18 | covered (always on, exactness) | pre-hook on `EditTownModel.ChangeLotTypeHelper` pages the lot in first |

Counts: 18 found; 18 covered or self-healing (2 always on, 9 behind `kCloudedSeasonReplay`, 3 already covered, 4 self-heal).
Known gaps: the event log is per session (a born lot listed from a save manifest misses the previous session's events; world-file
lots rarely hold these classes); I-732-7 (kick after two season changes in one born stay); M13 draws once instead of once per season.


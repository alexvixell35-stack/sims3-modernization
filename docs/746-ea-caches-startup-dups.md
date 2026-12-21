# 746. EA cake scan, duplicate saved alarms and broadcasters, null active Sim (log leads 1209)

Built 2026-12-09 from code (ilspycmd decompile, stall-watch lines of the 2026-12-07 soaks, the player's Overwatch log,
`GameplayData.package` ITUN read). Not run in game. All switches default off. No EA value changed.

Six leads were checked; three became fixes, two were dropped, one went to docs/719 (§6).

## 1. Dropped: boat footprint inserts (Isla Paradiso, 15 stalls, 2.8 s)

[verified, decompiled] The stalls are `RouteManager_AddPrivateFootprint` inside `DynamicSimFootprint.set_Enabled`, called
from `BoatRoutingComponent.OnStartup` (a boat entering the world) and `RoutingComponent.UpdateDynamicFootprint(owner, true)`
at the end of each boat route. `set_Enabled(true)` already returns when the footprint is on (EA's own skip-if-unchanged),
and the route start (`UpdateDynamicFootprint(owner, false)`) removed it, so every insert is a real change: a new boat, or a
boat that may have moved. No repeat to cache. The time is the native call waiting on the route lock (lock918) held by the
route worker, which is a native lead (try-lock / defer under the worker), not a managed cache. Deferring the insert in
managed code would let other Sims plan through the boat: not EA's result.

## 2. Dropped: Sim.RunIdleLogic -> IsOkToIdleAtCurrentLocation (1.5 s)

[verified, decompiled] `RunIdleLogic` runs once per idle (an alarm set by `QueueIdleLogic` when the queue empties, 5
sim-min for humans), not in a loop. The answer (`RouteIsOkToIdleFlags`: TooCloseToSim, InDoorWay, InSocialFootprint,
InFire, InPuddle, ...) depends on other Sims, fires and puddles around the Sim, which move while the Sim stands still, so
"same position, same portal version" is not the same answer. Nothing to reuse exactly.

## 3. agingscan: Household.IsSomeActiveSimAging without the world scan

[verified, decompiled] `IsSomeActiveSimAging` runs `Queries.GetObjects<ICake>()` (every cake in the world) and asks each
`IsSomeSimCurrentlyAgingUp`. `InWorldSubState.IsEditTownValid` calls it from interaction tests (move-in socials,
`TravelUtil`, phone / computer moves, `NPCAskToMoveIn`). Stall watch 0312: 178 and 289 ms in `Query_GetObjects` from this
getter.

`Cake.mbSimCurrentlyAgingUp` is set true only in the `Run` of the two birthday-cake interactions, each followed on the next
line (no yield between) by `Gameflow.DisableSave(this, ...)`; their `Cleanup` sets it false before `EnableSave(this)`;
`DoReset` sets it false. So while `Gameflow.mSaveGameLocks` is empty, no cake is flagged by a running interaction.

Fix (`EaCaches.cs`, `agingscan`): with no save lock held the getter answers false without the scan; with any lock held,
EA's scan. A flag left true with no interaction (a forced save mid-ceremony) is caught by running EA's scan once per world
with no lock held; if that scan finds a flagged cake, EA's scan stays for the whole world. Not Sim behaviour, so no hh
variant. Counters 8720-8724.

## 4. startdup: saved alarms and broadcasters added again at each load

[verified, decompiled] On a load a game object runs `OnLoad` then `OnStartup` (docs/544). `AlarmManager.Read` restores
every alarm with `AlarmType < NeverPersisted` (`DeleteOnReset` is saved too), and `Lot.mSavedData.mReactions` (the lot's
reaction broadcasters) is saved with the lot. These `OnStartup` bodies add theirs again with no check, so each save+load
cycle adds one more copy:

| Site | What doubles |
|---|---|
| `Stadium.OnStartupRabbitHole` | up to 11 `DeleteOnReset` day alarms (concert roll, sandwich boards, search lights, `ResetScore` / `StopScore` game simulation). Player's Overwatch log: 11 `Removed Duplicate Alarm ... (Stadium)` lines. Without Overwatch, games and concerts are simulated once per copy. |
| `SolarPanel.OnStartup` | the two `AlwaysPersisted` sunrise / sunset alarms |
| `Pool.OnStartup` (and `BuildableFountain`, a `Pool`) | an unstored `EnterPoolArea` broadcaster (Overwatch `Duplicate Enter Broadcaster` Pool / BuildableFountain x4) |
| `FireSource.OnStartup` | `mReactToFire` is `[Persistable(false)]`: null after a load, so a second fire broadcaster is made while the saved one stays on the lot (Overwatch `Duplicate Enter Broadcaster: FireSource`) |
| `FridgeReward.OnStartup` | same shape as FireSource (`mBroadcaster` not saved) [sibling sweep] |
| `ChocolateFountain.OnStartup`, `PlaypenClassic.OnStartup` | the field is saved but overwritten with a new broadcaster; the saved one stays on the lot, unreferenced [sibling sweep] |

The sweep rules: `tools/static/startup-alarm-sweep.py` (persisted alarm adds in `OnStartup*` / `OnLoad*`; the other
"assigned" rows keep a handle and test it first) and a broadcaster pass of the same shape (the three siblings above).

Fix (`EaCaches.cs`, `startdup`, runtime only, no save edit): around EA's body the owner's alarms (`mGameObjectIndex`, global
and lot alarm managers) and lot broadcasters (`BroadcastingObject == owner`) are listed before and after.
- An alarm EA just added whose callback (method and target) an older alarm of the owner already has: the older one is
  removed (`RemoveAlarm`), so EA's fresh alarm keeps EA's timing for today (the season's sunrise for solar panels).
- A broadcaster EA just added with the same pulse radius, callbacks and interaction as an older one of the owner: the new
  one is disposed (it has considered no Sim yet, so no exit callback runs) and the object's field (`mReactToFire`,
  `mBroadcaster`, ...) points at the one that stays.
Objects created in play have nothing older and are untouched. Duplicates already in a save from earlier loads stay (that
would be a save cleanup; Overwatch does it). Object-level, no Sim targeted: no hh variant. Counters 8725-8728.

## 5. activeactornull: world alarms with no active Sim

[verified, decompiled] `Urnstone` (the last selectable Sim dies: `SelectNextSim` finds none) and the social worker's game
over call `PlumbBob.ForceSelectActor(null)` while live mode still runs, so world alarms fire with no active Sim until the
household-selection flow. Sweep (`tools/static/activeactor-sweep.py`): 362 dereferences of `Sim.ActiveActor.X` /
`PlumbBob.SelectedActor.X`, 132 with no null test in the method. Most are UI (`HudModel`, `PieMenu`), interaction
`Run` / `Test` (an actor exists), tutorial callbacks or already guarded (`elvisgnomeguard` covers `MagicGnomeElvis`,
docs/587). Guarded here, each only in the exact null case:

| Site | Null answer |
|---|---|
| `LunarCycleManager.PossiblySpawnZombie` (repeating alarm all full-moon night) | no spawn (it spawns at the selected Sim's lot) |
| `GrimReaperSituation.ShouldDoDeathEvent` | EA's first two terms; the third (dead Sim on the selected Sim's home lot) cannot hold |
| `FishTank.OnShouldFeedAutonomously` (alarm on every tank) | tank off the active lot: EA's own `FeedAllFish(false)` branch (a null home is never the tank's lot); on the active lot EA's body never reads the Sim |
| `StoryProgression.Notifications.PlaceNotificationCall` | no call (no household to ring) |

Listed, not guarded: `LunarCycleManager.TriggerLunarEvents` (moonrise alarm) reads `SelectedActor` for the full-moon TNS in the
middle of its body (zombies, lunacy buffs and the zombie alarm come after it); a guard would copy the body. Counters 8730-8734.

No run log on hand shows a NullReferenceException at these sites (the window is short): this is a stability guard
from code.

### 5b. Reach filter (2026-12-10)

`tools/static/activeactor-reach-sweep.py` keeps the unchecked rows whose method is reached (direct calls, depth <= 4, managed
call graph) from an alarm, one-shot or `Simulator.AddObject` callback, UI and mode-state roots dropped. Read by hand:

| Site | Verdict |
|---|---|
| `ProSports.GetWorkersForGameDayPickup` / `GetWorkersForGameDayTakeHome` (game-day carpool rider callbacks) | guarded: null active -> no riders (counter 8735) |
| `Lot.MagicallyCleanUp` (maid `TimeToFinish`, travel, lot clean-ups): an owned book off its shelf reads `ActiveActor.LotHome` / `.Household` | lead: the read sits mid-loop; a guard would copy the body |
| `PaperBoySituation.StartDelivery.Init`: spawn point from `ActiveActor.LotHome.Corners[0]` | lead: mid-body, the paper boy is placed before the read can be answered |
| `FieldTripSituation.TriggerCarpoolHome`: `SelectedActor.LotHome` as the bus drop-off | lead: a household with a child on the trip always has a selectable Sim (only the social-worker game over reaches it) |
| `DrillHole.TriggerConvictEscape`, `Annex.LaunchInvitationDialogOneShotFunction` | lead: rare alarms; EA's retry branch needs the private alarm field |
| `LotManager.OnActiveLotChanged` (`ActiveActor.ObjectId` with an active household) | lead: needs a camera lot change in the null window |
| tutorial `*TutorialCallback`, Passport, online gifting, `Commands`, `Urnstone.CreateGrave` (debug root) | out of scope (tutorial / online / debug) |

## 6. WatchAndReactFromSeat (docs/719 §2 lead)

Settled on `post/npcloopexit-1209`, docs/719 §2: reachable (the ITUN's `Sitting` + `IsTarget` precondition cannot hold with
the ring receiver as target, so the seated guest is stood up before `Run`); guarded under `posturecastguard`.

## 7. Tests

Offline: `node tools/selftest/eacaches/run.ts` (rules in `EaCachesCore.cs`), build, swap-stack-audit, fix-repro-check
(each switch has a forced repro now), registry check.

Forced repros (2026-12-21, built from code, not yet run in game): `agingscan-force`, `startdup-force` and
`activeactornull-force` in `tools/harness/repros.json`, queue `tools/harness/queues/force-pr1029-1221.json` (one job each,
Baseline-SV-Spring; agingscan pins a package built with `--on kAgingScan`). The agent steps `agingscan_force`,
`startdup_force` and `activeactornull_force` (ForceEaCachesHandlers.cs) make the case: two reads of the aging getter with no
save lock; an out-of-world FireSource whose `mReactToFire` is nulled before `OnStartup` runs again; EA's zombie, death-event
and notification-call methods run with no selected Sim. Each arm checks `EaCachesCheck(sw, "result")`, which logs
`<sw> result (switch on|off): would ..., fixed ..., errors ...`. The new "would" counters (switch off, EA's path ran) are
27290 agingscan, 27291 startdup, 27292 activeactornull.

In game, nothing run. Proof jobs (package built with `build-fixes.ts --on <switch>`, hooks install at load):
- startdup (Deck, spool job, no timing): a world with a stadium, a solar panel, a pool and a reward fridge. Load, save,
  load, save, load with `startdup` off, then the same with it on. Must: on arm `startdup_alarms_removed >= 11` per stadium
  and `startdup_broadcasters_disposed >= 1` per pool after the second load; off arm the alarm count per stadium grows by 11
  per load (`AlarmManager` census). A live fire before the save covers FireSource (`startdup_field_repointed`).
- activeactornull: needs a harness step that ends the household (none today). Case: the only household Sim dies on a
  full-moon night; on arm must `activeactornull_zombie > 0` and no script error from `PossiblySpawnZombie`; the off arm
  shows the NullReferenceException.
- agingscan (timing, Windows PC rewind A/B): queue shape as `tools/harness/queues/rewind-paired-1207b.json` (work/harness-1207)
  with `fixesPackage` = this branch's build, `"rewind": "auto"`, `repeat: { "n": 6, "ab": "agingscan" }`, save Baseline-BP
  (move-in socials and travel tests run), 20 min per arm at speed 3. agingscan is read through `ShortcutOn`, so one package
  built with `--on agingscan` flips per arm (`profile.fixesOn/Off`). Must: `agingscan_no_scan > 0` on the on arm and
  stall-watch ms with `Household.get_IsSomeActiveSimAging` in the caller line lower on than off; `agingscan_stale == 0`.

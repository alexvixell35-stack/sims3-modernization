For Duet: Reads 3+4 follow-up (reply to 7835904047)

Static reads only: no game run, no build, no switch changed. Sources: decompiled Steam 1.67 script assemblies (local only, never committed) and the XML tuning resources (type `0x0333406C`) in the Steam 1.67 `GameplayData.package` (local copy). EA data is summarized in our own words, not copied. 1.67 vs 1.69: none of the classes below is among the 14 methods that differ (docs/235 §2) [verified via docs/235]; `GameplayData.package` itself was not diffed against 1.69 [open, low risk].

## 1. EP3 `Traffic` table: actual rows

**Where it lives.** Not in the EP3 `FullBuild_p06.package` (none of its 368 XML resources holds it) but in the base-game `Game\Bin\Gameplay\GameplayData.package`, XML instance `0x8AA58F5CE8BC8BF4` = FNV-64 of `Traffic`, the key `XmlDbData.ReadData("Traffic")` builds (`XmlDbData.cs:537-546`) [verified].

**One class only.** The `EP3` sheet has a template row plus 9 data rows, and only the first data row names a class: `Sims3.Gameplay.Interfaces.IGenerateCarTraffic`. `Parse` carries the last non-empty class name into later rows (`TrafficManager.cs:142-163`), so all 9 rows belong to that interface. The first `<EP3>` element (all fields empty) becomes the table's `DefaultRow` and is not in `Rows` (`XmlDbData.cs:455-462`) [verified].

**Who implements `IGenerateCarTraffic`:** the abstract `RabbitHole` base (`Sims3.Gameplay.Abstracts/RabbitHole.cs:40`), so every rabbit hole in every pack, plus 37 shell classes: the EP3 high-rise shells (29 `ShellBldng*` files), `BuildingHero`, the EP6 private and rotary club shells, the EP9 library and student union, the EP11 future bar, gallery and servobot emporium [verified by grep of the decompiled tree]. That the native `Queries.CountObjects(Type, lotId)` matches by interface (counts subclasses) is [inferred: the table names only an interface, so EA must rely on it].

**Cars per traffic object, by hour and CPU tier** (min-max; tier from `DeviceConfig.GetProcessorLevel()`: Max = High/Uber, Mid = Medium, Min = anything else; `TrafficManager.cs:120-139`) [verified]:

| Hours | Min tier | Mid tier | Max tier |
|---|---|---|---|
| 0-3 | 0-1 | 0-1 | 0-1 |
| 3-5 | 0 (no spawning) | 0 | 0 |
| 5-7 | 0-1 | 0-1 | 0-1 |
| 7-10 (morning peak) | 1-3 | 2-5 | 4-6 |
| 10-14 | 1-2 | 1-4 | 2-5 |
| 14-17 | 1-2 | 1-4 | 2-5 |
| 17-20 (evening peak) | 1-3 | 2-5 | 4-6 |
| 20-22 | 1-2 | 1-4 | 2-4 |
| 22-24 | 0-1 | 0-1 | 0-1 |

- Window test: `SimClock.IsTimeBetweenTimes(start, end)` is inclusive at both ends (`SimClock.cs:272-287`) and `GetCarRange` returns the first matching row in order (`TrafficManager.cs:167-180`), so an exact boundary hour (3.0, 7.0, ...) takes the earlier row [verified].
- The 3-5 row has max 0, so the whole class is skipped then (`Math.Max(min,max) <= 0`, `TrafficManager.cs:42-45`) [verified].

**How the count is drawn (correction to Read 3).** Per pass, N is drawn once per class, not per lot: `RandomUtil.GetInt(min, max)` = `min + floor((max-min+1) * rand)`, uniform and inclusive of both ends (`TrafficManager.cs:46`, `RandomUtil.cs:46-49`) [verified]. It then walks every lot, adds that lot's traffic-object count to a running total T, and spawns at most one car per lot while the live car count for the class (`sGeneratedCarCount`, all lots together) is below N x T (`TrafficManager.cs:47-69`) [verified]. Consequences [verified from the same lines]:
- The live count is world-wide, but T grows lot by lot, so in a pass the lots walked first are the ones that get cars until the cap is met; lot order is `LotManager.AllLots` order.
- One car per lot per pass at most, with a 100-tick sleep after each placed car (`kAfterSpawnWaitTime` 100-100, unchanged by tuning) [verified].
- A 0-1 row gives N = 0 half the time, which blocks spawning for that whole pass.
- Rough world cap: N x (number of rabbit holes and traffic shells), e.g. a city with 20 such objects at a Max-tier 8 am allows 80-120 driverless cars [inferred arithmetic; live cars are also limited by `DriveAroundFor` lifetime and the per-pass one-per-lot rule].

**Tuning overrides (correction to Read 3).** The `TrafficManager` tuning XML in `GameplayData.package` (instance `0x9D114E8D94F628F9`) sets `kTrafficCheckTime` to 0.1-0.5 sim hours (code default 0.5-1); `kCarWaitingTimeRange` 5-10 min, `kCarDriveAroundTimeRange` 0.5-1 h and `kAfterSpawnWaitTime` 100-100 ticks match the code defaults [verified]. So a spawn pass runs every 6-30 sim minutes, not every 30-60.

**Init wiring confirmed** in the same package: `ParseTrafficTuning` (instance `0x11643901F5C1C1C2`), `StartSimulating` (`0xEEBB2EC650BBCBE`) and `Startup`/`Shutdown` (`0x705D6810DDD8A493`), each with `productversions="EP3"` [verified].

## 2. School bus on the road at save: resumes, restarts or is destroyed?

Answer: **it does not resume.** The driver's run is reset on the first queue step after load; the bus and driver are not destroyed then, they stay idle until the next pickup of the same schedule destroys them, unless a generic NPC-car release gets there first [verified for the reset and for what destroys them; the idle gap and the generic release are inferred].

Trace:
1. The interaction queue persists both the pending list and the running stack: `InteractionQueue` is `[Persistable]` and `mInteractionList` / `mRunningInteractions` carry no `[Persistable(false)]` (`InteractionQueue.cs:22,68,70`) [verified]. A driver mid-run has `DoCarpoolPickupAndDropoff` on the running stack (pushed in `InteractionInstance.cs:1913`) [verified].
2. On load `Sim` fixup calls `InteractionQueue.OnLoadFixup` (`Sim.cs:52096`): it drops entries whose object pair is invalid post-load and calls each one's `OnLoadFixup`; the carpool one re-adds the get-in interaction to the bus (`CarpoolManager.cs:112-120`). Only a failed fixup resets the Sim (`InteractionQueue.cs:199-244`) [verified].
3. The C# `Run()` coroutine of the interaction is not saved, so nothing continues it. When the Sim's loop next calls `ProcessOneInteraction` (`Sim.cs:56193`), a non-empty running stack triggers `OnReset()` (`InteractionQueue.cs:523-533`), which stops every interaction, calls `Cleanup()` on each and clears the queue (`InteractionQueue.cs:1226-1262`) [verified]. So the run is neither resumed nor restarted.
4. `DoCarpoolPickupAndDropoff.Cleanup` calls `CarpoolData.Cleanup` and removes the honk alarm (`CarpoolManager.cs:122-128`). With car and driver both set, `CarpoolData.Cleanup` only sets the car's on-dispose delegate to `DestroyCarpoolReferences`; it does not destroy anything (`CarpoolManager.cs:620-630`) [verified].
5. What removes them: the next `DoPickup` of that `CarpoolData` destroys any old car and driver before making new ones (`CarpoolManager.cs:670-708`, Read 4) [verified]; the daily alarm is rebuilt in `PersistPostLoad` (`CarpoolManager.cs:569-585`) [verified]. Before that, `CarNpcWithNpcDriver.ShouldRelease` is true for an empty bus with a pool driver and `Release` queues `ReleaseNpcCar` (drive off and destroy) on the driver (`CarNpcWithNpcDriver.cs:31-68`) [verified code]; which generic vehicle path calls `ShouldRelease` for this car class after load was not found in time [open].
6. Riders seated in the bus: their own queues go through the same `OnReset` [inferred from step 3: same code for every Sim]. Whether they are left seated in an idle bus, or the seat or route reset ejects them, needs one live save/load [open]. Household riders who missed the ride are still covered by `School.StartSchool` only through the arrival delegate, which the reset run never calls; the regular go-to-school alarm path is not used for Sims with a `PickUpCarpool` (`School.cs:1311-1362`) [inferred: a child mid-ride at save may miss that school day].
7. An out-of-world bus is destroyed on load (`IDeletedIfOutOfWorldOnLoad`, `LotManager.cs:2676`) [verified, Read 4].

## 3. Other open or inferred points from Reads 3+4

- **School XML names `CarBusSchool`:** settled. The `Careers` XML in `GameplayData.package` (instance `0x6E9ADCDAEB2CE302`) has two rows with `CarpoolType` `CarBusSchool` and coworker title `Classmate` (the grade-school and high-school rows) [verified for the two rows; that they are those two schools is inferred from the title].
- **`kExtraMinutesToWait` is 45 sim minutes in play, not 15:** code default 15 (`CarpoolManager.cs:895`), tuning XML (instance `0x478CF2DD43176674`) sets 45; `kMaxCarpoolRouteWaitInMinutes` 360 in both [verified]. Read 4's "up to 15 sim min more for boarders" should read 45.
- **`kTrafficCheckTime`:** 0.1-0.5 h in play (section 1), not 0.5-1 [verified].
- **Downtown world type for custom worlds:** stays [inferred]; the world type is stored in world data, not script, and was not read.
- **"A route given to `LiteDriver` would be fought":** stays [inferred design point], unchanged.
- **`DriveToWorldLotPositionInServiceCar` behaviour:** not read; not needed for these answers.

Proposed docs/51 ledger entries (to add on a docs branch; not written here): I-1218-T1 traffic table lives in base `GameplayData`, one interface class, numbers above [verified]; I-1218-T2 `kTrafficCheckTime` 0.1-0.5 h, `kExtraMinutesToWait` 45 [verified]; I-1218-B1 bus mid-run at save is reset by `ProcessOneInteraction` -> `OnReset`, car and driver kept until next pickup or release [verified reset, inferred gap]; I-1218-Q1 `CountObjects` matches by interface [inferred].

## Live checks still worth doing
- Save and load with the bus between home and school: does the bus sit idle, drive off (release path), or vanish; where do seated children end up; do they reach school that day.
- Same with the empty bus right after arrival at the home lot (riders not yet boarded).
- In a Late Night city at 8 am on a High-tier CPU: count driverless taxis against N x (rabbit holes + traffic shells).
- Confirm `CountObjects(typeof(IGenerateCarTraffic), lot)` is non-zero on a rabbit-hole lot (one log line).
- Diff the `Traffic`, `TrafficManager` and `CarpoolManager` tuning XML in 1.69 `GameplayData.package`.

🤖 Assisted with AI together with @rodneypantonial

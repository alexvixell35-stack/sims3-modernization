For Duet: Reads 3 and 4 (reply to 7835764038)

Static reads only: no game run, no build, no switch changed. Source: the decompiled Steam 1.67 script assemblies (local only, never committed); file:line below are in that tree (`Sims3GameplaySystems/...`, `SimIFace/...`). **1.67 vs 1.69:** per docs/235 §2 the 1.69 managed layer is 1.67 recompiled, with 14 differing methods (constructors of ActiveCareer, Sim, CASLogic, TravelUtil and a few UI types), and none of them is in TrafficManager, CarNpcWithNoDriver, CarpoolManager, CarpoolWithDriver, School or Occupation. So everything below holds on both versions [verified via docs/235 token-normalized IL diff; not re-diffed for this read].

## Read 3: ambient driverless taxis (F6)

**What decides which worlds get them: world type, plus the EP3 pack.**
- `TrafficManager.StartSimulating` starts the traffic task only when Late Night (EP3) is installed and `GameUtils.IsDowntownWorld()` is true, i.e. `GetCurrentWorldType() == WorldType.Downtown` (`TrafficManager.cs:224-230`, `SimIFace/Sims3.SimIFace/GameUtils.cs:77-80,110-117`) [verified]. No named list of worlds and no per-world tuning flag. Any world saved with the Downtown world type qualifies, custom ones included [inferred from the check; the world-type field of other worlds not read]. The debug override `CheatOverrideCurrentWorld` also changes the answer (`GameUtils.cs:112-115`) [verified].
- `StartSimulating` and `ParseTrafficTuning` are called from EA's initializer XML (PostWorld and Gameplay initializers, gated on productversions EP3) [verified in the initializer XML copies in our local reference trees; no C# caller].
- So "city worlds only" from the design is right in practice, but the test is the world type, not a list [verified].
- Off switch: static `TrafficManager.Enabled` (public), set by the debug cheat `traffic on/off` (`Commands.cs:237,2218-2236`); when off, the task only runs the food-truck update and sleeps (`TrafficManager.cs:21-26`) [verified].

**Spawn.** `TrafficManager.UpdateTrafficTask.Simulate` (`TrafficManager.cs:15-99`), a non-persisted script task, one per world [verified]:
- Every 0.5-1 sim hours (`kTrafficCheckTime`) it walks the tuning table and every lot. For each tuned class it counts objects of that class on each lot (`Queries.CountObjects`) [verified].
- If a car is allowed (cap below), it makes a `CarTaxiLightweight` out of world (class `LightweightTaxi`, a `CarNpcWithNoDriver`), asks the lot's `StreetParking.GetParkingSpotForCar` for a spot, then `World.FindPlaceOnRoadOffScreen` within 100 m of that spot, places the car there and calls `DriveAroundFor(0.5-1 h)` (`kCarDriveAroundTimeRange`). No off-screen road point found: the car is destroyed at once. The parking spot is freed either way, then the task sleeps `kAfterSpawnWaitTime` (100 ticks) (`TrafficManager.cs:69-87`) [verified].
- So cars appear off screen near a lot that owns the tuned objects; there is no on-screen spawn in EA's path [verified].

**Route.** `CarNpcWithNoDriver.LiteDriver` (private script task, one per car, started in `OnStartup`, `CarNpcWithNoDriver.cs:21-73,106-110`) [verified]:
- Once, it lists every commercial lot except the car's current one. Then, until the drive-off flag is set: pick a random lot from that list, take a street parking spot there, and if it is more than 10 m away plan a car route to it and drive; free the spot; wait 5-10 sim minutes (`kCarWaitingTimeRange`) and repeat.
- The route is the car router's plan to a random commercial lot's street spot. No road, stretch or waypoint input [verified].

**Removal.**
- `DriveAroundFor` sets an `AlwaysPersisted` alarm; when it fires it only sets the drive-off flag. The loop ends, `DriveOffscreenAndRelease` asks `CarNpcManager.DriveAwayInNpcCar` to drive it off, then releases with fade-out and destroys (`CarNpcWithNoDriver.cs:135-154`) [verified].
- Also destroyed when the car is found out of the world inside the loop, and in the task's `finally` on reset or exception (`:36-39,66-72`) [verified]. `Dispose` lowers the per-class count (`:119-128`) [verified].
- Save: the car object, its class name and the alarm persist; the task does not. On load `OnLoad` raises the count again and `OnStartup` starts a fresh `LiteDriver` (docs/544 traffic-car row, docs/544-vehicle-leak-sources.md:85-88) [verified there].

**Can script ask for one on a named stretch of road?** No such API [verified: `TrafficManager` and `CarNpcWithNoDriver` have no public spawn or route call besides `DriveAroundFor`].
- What script can do with public members: raise the rate (`kTrafficCheckTime`, `kAfterSpawnWaitTime` are public static tunables), switch `Enabled`, or make the car itself: `GlobalFunctions.CreateObjectOutOfWorld("CarTaxiLightweight", ProductVersion.EP3)`, set `GeneratingClassName` (counts it), `PlaceAt` a road point of your choice, `DriveAroundFor(...)` [verified that these members are public; the sequence is the one `TrafficManager.cs:69-80` uses].
- Placement is all you control: from there its own `LiteDriver` picks random commercial lots, and it would fight any route you give it, so "drive along stretch X" needs either a different car type or a replacement for `LiteDriver` (a private nested class) [inferred].
- `CarNpcManager.DriveToWorldLotPositionInServiceCar` (`CarNpcManager.cs:511`) drives a car to a world point but needs a driver Sim; that is the NPC-car path, not the driverless one [verified signature; behaviour not read for this answer].

**The cap and what sets it.** There is no global cap [verified]. Per tuned object class (`TrafficManager.cs:42-69`):
- The table is XML resource `Traffic`, sheet `EP3`, rows keyed by `ObjectInterfaceName` (an object class) with `StartTime`, `EndTime` and min/max car counts per spec: `MaxSpec_*` for processor level High or Uber, `MidSpec_*` for Medium, `MinSpec_*` otherwise, read once via `DeviceConfig.GetProcessorLevel()` (`TrafficManager.cs:120-165`) [verified].
- Per pass, per class: draw N in [min, max] for the row whose time window holds now (`GetCarRange`, `:167-180`); keep a running total of that class's objects over the lots walked so far; spawn only while the live cars made for that class are fewer than N times that running total (`:54-69`). Live counts are `sGeneratedCarCount` by class name, raised on spawn and on load, lowered on dispose [verified].
- So the cap is "cars per tuned object" x "objects in the world", scaled by the CPU spec tier and time of day. Which classes and numbers the EP3 table holds: not read (it is in EP3 package data, not script) [open].

Repo notes that already say this: docs/331-far-object-model.md:266-272 (traffic model), docs/143-unseen-agent-throttle.md:68-70,230 (LiteDriver, the dropped car-route shortcut), docs/348:81,89, docs/855 (unseen traffic spot shortcut, `LiteDriver` spot ask).

## Read 4: the school bus (F9)

**How EA makes the bus and driver.**
- Scheduling: `Occupation.ScheduleCarpool` (`Occupation.cs:3971-3997`) runs only for a Sim that is **selectable**, has a home lot, `AllowScheduleCarpool()` (for a career: the level's `HasCarpool`, `Career.cs:5012-5019`) and a carpool end lot (the school rabbit hole's lot, `Career.cs:2122`). It registers two scheduled carpools with `CarpoolManager.ScheduleCarpool`: home to school and school to home. Car type is `CurLevel.CarpoolType` (`Career.cs:2072-2082`), `CarBusSchool` for school [verified for the call; that the school XML names `CarBusSchool` is inferred from the bus branches keyed on it]. It is called on startup and when the owner becomes selectable (`Career.cs:2180-2185,2221-2228`) [verified].
- `CarpoolManager.CarpoolData` (persisted) holds start and end lot ids, pick-up and drop-off times, car type and the rider and arrival delegates; its constructor sets a daily `NeverPersisted` alarm at pick-up time minus travel time that calls `PickupSims` (`CarpoolManager.cs:488-526`). Identical schedules are shared with a ref count (`AddScheduledCarpool`, `:960-973`) [verified].
- `PickupSims` -> `DoPickup` (a `OneShotFunction`, `:670-708`): asks the rider delegate; **no riders = no bus**, it returns before making anything (`:691`). Otherwise it destroys any old car and driver, then `CreateCarAndDriver` -> `CreateCarpoolCarWithDriver`: car object by type (the `CarBusSchool` product key, `HoverCarBusSchool` in the future world, `:1047-1070,1176`), driver from `NpcDriversManager.CreateNpcDriverWithYieldingRetry(Taxi)` (`CarpoolWithDriver.cs:59-62`), motives frozen and autonomy off. It queues `DoCarpoolPickupAndDropoff` on the driver, high priority, must-run [verified].
- Riders for school: `School.GetChildrenForBus` (`School.cs:1743`) returns only children and teens of the **active household** with a school that is allowed to attend; none on a snow day [verified].
- The drive: `DoCarpoolPickupAndDropoff.Run` (`CarpoolManager.cs:135-343`). It drives the bus from off screen to the start lot within the travel time and honks. It recomputes the riders; if none are left it calls `DriveOffscreenAndRelease` and ends (`:168-171`). Otherwise it adds the get-in interaction and pushes it on the riders. It waits until drop-off time, then up to `kExtraMinutesToWait` (15 sim min) more for boarders, then sends non-boarders on with the arrival delegate (`School.StartSchool`, which queues `GoToSchoolInRabbitHole`). With passengers it drives to the school lot, and teleports the car there if that route fails (`:308-319`). At school the riders are released into their school interaction [verified]. Riders wait in `CarpoolManager.WaitForCarpool`, capped at `kMaxCarpoolRouteWaitInMinutes` (360) (`:985-1009`) [verified].
- Removal: the bus is a `CarpoolWithDriver` (`CarNpcWithNpcDriver` + `IDeletedIfOutOfWorldOnLoad`). The interaction's `Cleanup` calls `CarpoolData.Cleanup`, which sets the car's on-dispose delegate to `DestroyCarpoolReferences` -> `NullCarAndDriver`, so car and driver are destroyed when the car is released (`:122-128,620-660`) [verified]. Whether the full-bus branch releases the car after unloading at school is in the NPC-car release path (docs/544-vehicle-leak-sources.md:84-96: no leak found) [verified there, not re-read].

**Can a bus go to school empty?** Not through EA's path [verified]:
- `DoPickup` makes nothing with zero riders (`:691`).
- `Run` drives off screen instead of to school if the rider list is empty at arrival (`:168-171`) or no one is aboard after the wait (`:308-309`).
- An empty bus run would need our own code: create the car and driver as `CreateCarpoolCarWithDriver` does (private, so through reflection or an equivalent), then drive it with `CarNpcManager.DriveToLotInCar(car, driver, schoolLot, ...)` (`CarNpcManager.cs:502`, public) and end with `DriveOffscreenAndRelease` plus destroying car and driver, as `NullCarAndDriver` does [inferred design; calls verified as present and public except the private create].
- A one-shot path exists too: `CarpoolData.CreateOneShotCarpool` (public static, `:601-606`), used by School for the "visit a friend" bus (`School.cs:1967-1970`). Its rider delegate is ours, but an empty rider list still means no bus (same `DoPickup`) [verified].

**How NPC children get to school today.** Without a bus [verified]:
- `School.RegularWorkDayTwoHourBeforeStartAlarmHandler` (`School.cs:1311-1362`): when the child has no `PickUpCarpool`, which is every NPC child since scheduling needs `IsSelectable`, it sets an `AlwaysPersisted` alarm at start time minus `AverageTimeToReachWork`. That alarm (`RegularWorkDayGoToWorkHandle`, `Career.cs:2872`) pushes the go-to-school interaction, and the child travels by its normal route (walk, or the NPC car / taxi path) [verified for the alarm; the push matches docs/574 §9].
- Nothing else sends them: `GoToSchoolInRabbitHole` advertises no commodity (docs/574-wa-skills-careers-households.md:127-129, verified there in GameplayData).
- Our repo touches this path: the v0.3.0-0.3.4 `gotoworkstale` bug skipped that push for every school and was fixed for v0.3.5 (docs/574:120-133; ledger I-574-5 in docs/51-inference-ledger.md:7182). docs/939-kids-routines.md:13-15 has the measured household-bus numbers (97.8 % of home pickups reach school).
- The design's assumption holds [verified].

**A bus on the road at save.**
- Persisted: the `CarpoolData` (car and driver references; `CarpoolManager` and `CarpoolData` are `[Persistable]`), the car and driver objects, and the driver's `DoCarpoolPickupAndDropoff` in its queue. Its `OnLoadFixup` re-adds the get-in interaction to the car (`CarpoolManager.cs:20,35,112-120`) [verified].
- Not persisted: the daily alarm (`mGoToLotAlarm` is `[Persistable(false)]`, rebuilt in `PersistPostLoad`, `:569-585`) [verified].
- On load, `LotManager`'s post-load pass destroys a carpool car found out of the world (`IDeletedIfOutOfWorldOnLoad`, `LotManager.cs:2676`) [verified].
- That an in-world bus resumes its run from the reloaded interaction, rather than being reset, is EA's generic interaction-queue persistence [inferred; not traced through the load]. Riders in the bus are restored seated, and `WaitForCarpool`'s 360-minute cap bounds a stuck ride [verified cap; restore inferred].
- docs/1018-save-stack-map.md:36-38 records the related 1.69 finding that a released NPC driver's description goes back to the pool (`NpcDriversManager.ReleaseNpcDriver`, docs/514) [verified there].

**Open:** the EP3 `Traffic` table rows (which classes, how many cars per spec); whether an in-world bus resumes mid-route after load (needs one live save/load, out of scope here).

🤖 Assisted with AI together with @rodneypantonial

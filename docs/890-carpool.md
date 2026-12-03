# 890. carpool: where NPC Sim.GetVehicle time goes, and why a car / taxi pool is not worth it

Status: 2026-12-03. Measured in game (s900-s905, Sunset Valley route storm). Built: `carpoollog` (default off, timing
only, behaviour unchanged). A taxi pool (`carpool` / `carpoolhh`) was built, measured (s902-s904) and **dropped**: the
code is not in the branch (§4). Lead from docs/693 §6.

## 1. Why

docs/693 §6 (cartriplog, s670a/c) timed `Sim.GetVehicle` for NPC get-ins at 3.0-3.4 ms per call, about 10 ms per second
of the sim thread in a 30-minute route storm, and assumed EA spawns a car object for each NPC trip and destroys it after
[inferred]. Before pooling cars, this measures where the time really goes.

## 2. How an NPC gets its car [verified, decompiled 1.67]

- `GetInVehicleRouteAction.PerformAction` -> `Sim.GetVehicle(lot at the route start, false)`.
- `GetVehicle`: the interaction's vehicle, else `GetOwnedAndUsableVehicle` (reserved, preferred, inventory, parked on the
  start lot or the home lot). None found: an NPC that can drive gets `GetNpcVehicle`: 5 % `CarNpcManager.CreateNpcCar(Taxi)`
  (a taxi model the NPC drives itself), 1 % limo, else a generated `CarOwnable` (`CreateObjectOutOfWorld("CarUsed1"...)`,
  `GeneratedOwnableForNpc`). An NPC that cannot drive gets `Vehicle.CreateTaxi` =
  `CreateNpcCarWithDriver(Taxi)`: the car plus a pool driver (`NpcDriversManager.CreateNpcDriver`). Children get a
  `ChildTaxiBicycle`.
- After the trip a generated `CarOwnable` is **not** destroyed: `CarOwnable.Park` puts it in a parking space (community
  lot) or the driver's inventory, where the next `GetOwnedAndUsableVehicle` can find it. A driven taxi with a pool driver
  is released through `ReleaseNpcCar` -> `DriveOffscreenAndRelease`: EA drives it off screen, pushes the driver's
  description back on its pool (`ReleaseNpcDriver`), destroys the driver Sim and the car.
- `CreateNpcDriver` reuses only the top description of its pool (LIFO) and only when that one has no Sim; otherwise it
  builds a new description (`Service.CreateSimDescription` + uniform outfit).

## 3. Measurement (carpoollog) [measured]

Setup: s870-style runner (asi ci-46415907803 + its ini, ts3fixes of this branch, new game from the world file, Sunset
Valley, `route_storm` seed 156, 40 routes / 30 s, 21 min), `CarPoolCheck result` every 3 min. Times are sim-thread wall
time of each call (route-source watch, µs).

| | s900 | s901 | s902 log arm |
|---|---:|---:|---:|
| NPC `GetVehicle` calls | 1,072 | 1,100 | 1,446 |
| total | 3.2 s (2.5 ms/s) | 5.5 s (4.3 ms/s) | 6.1 s (4.9 ms/s) |
| calls that made something | 296 (2.8 s) | 353 (5.1 s) | 389 (5.6 s) |
| found an existing car | 776 (0.4 s, ~0.5 ms each) | 747 (0.36 s) | 1,057 (0.47 s) |
| taxi with driver: calls x ms | 114 x 15.2 | 165 x 24.6 | 163 x 27.7 |
| of it EA's driver pick, description reused | - | 155 x 13.0 ms | 171 x 13.6 ms |
| of it driver pick, pool empty: new description | - | 5 x 558 ms | 5 x 570 ms |
| generated `CarOwnable` made | ~170 x 2.5 ms | ~180 x 2.5 ms | ~205 x 2.5 ms |
| NPCs with more than one generated car | 45 of 67 | 41 of 72 | 45 of 70 |
| `ChildTaxiBicycle` | 103 x 2.6 ms | 82 x 2.5 ms | 115 x 2.5 ms |
| owned-car search (inside the calls above) | 0.27 s | 0.29 s | 0.34 s |
| NPC car park (get-out side) | 474 x 0.8 ms | 462 x 0.7 ms | 682 x 0.7 ms |

Split of the cost (s902 log arm, 6.1 s):

- **Taxi rides: ~75 %.** Per ride ~2 ms is the car object; ~13 ms is the pool driver's Sim instantiated from its pooled
  description (`SimDescription.Instantiate`); ~0.55 s per ride when EA's description pool is empty and it builds a new
  driver (5-6 per run: a new game starts with an empty pool, which grows to the number of taxis on the road at once and
  is saved with `CarNpcManager`; a loaded save starts with it filled).
- Car object creation ("spawn"), all kinds: 0.6-0.7 s per run, **~2 ms per car** (generated cars, taxi bodies, bikes).
  The first car of a model costs no more than later ones (model load is not the cost).
- Fetching an existing car: ~0.2 ms; EA's owned-car search 0.2-0.3 ms per call.
- Destroy: a driven taxi's end (drive-off, driver and car destroyed) runs in the driver's own interaction and was not
  split; the NPC car park costs ~0.7 ms. Routing is not part of `GetVehicle` (the car route is planned afterwards).

So EA does not spawn and destroy a car per NPC trip: generated NPC cars are kept (parked or in the inventory) and reused
when the NPC starts from the lot where its car is. A new generated car is made when the NPC's car is elsewhere (45 of ~70
NPCs got more than one in 21 min). Only taxis (and child bikes) are built per ride and destroyed after it.

Upper bound of what pooling can save in this storm: car objects ~0.7 s per 21 min (~0.5 ms/s); taxi drivers kept alive
~2 s (~1.6 ms/s); together ~0.2 % of the sim thread. docs/693's 10 ms/s storm (s670, another setup with ~5x the car legs)
scales the same split up.

## 4. Taxi pool, built and dropped (s902-s904) [measured]

Design: at the end of `DriveOffscreenAndRelease`, after EA's drive-off, keep the `Taxi` out of the world with its pool
driver seated (the state `CreateNpcCarWithDriver` returns) instead of destroying both; the next
`CreateNpcCarWithDriver(Taxi)` inside a `GetVehicle` hands it out (NPC passengers: `carpool`; household / selected:
`carpoolhh`), and EA's get-in places it (`PlaceVehicleAt`: `AddToWorld` + fade-in, as for a new car). Same model, and
the same driver look (EA's LIFO pool would re-instantiate the same description). At most 4 kept, 30 sim-min idle, all
of them ended EA's way before a save.

| run | arm | GetVehicle ms | taxi rides made | kept | handed out again (ms each) | retired idle | dropped invalid | errors |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| s902 | log (off) | 6,106 | 163 x 27.7 ms | - | - | - | - | 0 |
| s902 | pool (on) | 6,092 | 98 x 32.7 ms | 192 | 20 (0.65) | 76 | 96 | 0 |
| s903 | pool (on) | 4,622 | 90 x 28.8 ms | 174 | 19 (0.56) | 66 | 89 | 0 |
| s904 | pool (on, 12 min) | 3,642 | - | 131 | 12 (0.44) | 53 | 66 | 0 |

Route fails per minute (storm-table): off arms 15.4-20.0, pool arms 13.7-26.8 (noise band). Hitches: none logged in
any arm.

Why it was dropped:

- A reused taxi costs 0.5 ms instead of ~28 ms, but only 12-20 of ~110 taxi rides found one: the GetVehicle total did
  not move (6.1 s vs 6.1 s in s902).
- Half of the kept taxis became invalid while kept (s904 reasons): `car gone` 25 (NRaas Overwatch `CleanupVehicles`
  hourly tows vehicles whose driver is not on the car's lot, out-of-world taxis included), `not a pool driver` 29 (the
  driver left `NpcDriversManager.mNpcDrivers`; NRaas ErrorTrap's `DerefNpcDriversManager` removes such keys), `car in
  the world` 12 (a kept car back in the world: a taxi standing on a road, which a camera could see vanish later). A
  driver that left `mNpcDrivers` also never returns its description to EA's pool, so EA builds new ones (0.55 s each;
  "top busy" picks appeared only in pool arms).
- Making it robust means fighting two NRaas cleanups and keeping live Sims out of the world, for at most ~1.6 ms/s in a
  storm. Not worth the risk to immersion (taxis appearing or vanishing) and to saves.

Generated-car reuse (hand an NPC its own parked car instead of a new one) was not built: ~2.5 ms per car, ~0.4 ms/s in
the storm, and it would move or hide parked cars.

## 5. Built: carpoollog

`CarPool.cs` (timing only), switch `carpoollog` (`kCarPoolLog`, off), counters 5200-5205 (5200-5209 reserved by hand
2026-12-02, branch `post/carpool-1202`; 5206-5209 spare): NPC `GetVehicle` calls (5200) / µs (5201) / calls that made a
car (5202) / their µs (5203) / µs in creation (5204) / errors (5205). Per-kind rows (model, taxi with driver, driver pick
by pool state, owned-car search, NPC car park) in `CarPoolCheck result`. Hooks: rides VehicleLeaks' `Sim.GetVehicle`,
JobYieldRoad's `CreateObjectOutOfWorld(string, ProductVersion)` and NpcDriverPool's `CreateNpcDriver` swaps; swaps
`CarNpcManager.CreateNpcCar`, `CreateNpcCarWithDriver`, `Sim.GetOwnedAndUsableVehicle`, `CarOwnable.Park` (each calls
EA's original once, unchanged). With the switch off each hook costs one switch read.

Final build check (s905, 12-min storm, the branch's package): arm def (carpoollog off) / arm log (on): route fails 14.0 /
15.1 per min, plans 538 / 549 per min, no hitches logged, `CarPoolCheck` errors 0, every hook "ok" in the patch list;
the log arm reproduced the split (661 calls, 73 taxi rides with driver at ~31 ms, 5 empty-pool driver builds at ~0.57 s).
Nested `GetVehicle` calls add their car creation to the outer call (creation can exceed the call total by a few %).

Side finding [inferred, decompiled]: EA's `DriveOffscreenAndRelease` reads `Driver.ObjectId` after destroying the car
and does not test `Driver` for null; if the driver was taken out of the car during the drive-off (a reset), that throws
a NullReferenceException at the end of `ReleaseNpcCar`. Not seen in these runs; not fixed.

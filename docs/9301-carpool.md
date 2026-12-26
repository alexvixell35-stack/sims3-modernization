# 9301. School bus and carpool (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CarpoolRides.cs`, checks in `CarpoolRidesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ridehomeveh` | on | 80030 / 80031 / 80032 | only a Sim who can really drive home himself is left off the bus or carpool home |
| `teenjobcarpool` | on | 80033 / 80034 / 80035 | the carpool to a part-time job dresses a teen for work and never calls in sick at school |
| `schoolbusskip` | on | 80036 / 80037 / 80038 | a student who would skip the school bus does not end the ride for everybody |

80039-80059 are spare.

## ridehomeveh

- Cause: PickUpYoungsters and GetWorkersForTakeHome take the first ownable vehicle of the inventory as proof that the Sim drives himself, and never ask whether he can use it; a stroller counts too.
- When: A teen without a licence, or a parent with a stroller, stands in front of school or work when the bus has gone: his order to drive home fails its test and nothing else sends him. The other way round, a Sim whose car is parked outside is taken home by the carpool and his car follows by itself.
- Fix: after EA's method the list is corrected. A Sim counts as a driver only when EA's own `CanUseVehicleRightNow` passes for a vehicle he carries or for the one he came in and that stands parked on this lot. He then gets EA's Go Home order with that vehicle, once a day, so that an order the player cancels is not given again. Everybody else goes back on the list, through EA's own steps for after-school activities and friends. Somebody who is already getting in is left alone.

## teenjobcarpool

- Cause: GetInCarpool asks only whether the Sim has a school, not which ride this is.
- When: A teen goes to a part-time job by carpool: he changes for school. If he feels germy and the ride is cancelled, a sick day at school is taken for him.
- Fix: only the school bus is the ride to school. For any other carpool EA's lines for a Sim without a school run, and a cancelled ride no longer takes a sick day at school. Prom keeps its own outfit.

## schoolbusskip

- Cause: DoCarpoolPickupAndDropoff.Run reads Occupation of a rider who should skip the ride, also for the school bus; a student has none.
- When: A teen sits on a horse at home when the school bus comes, or the street parking of the lot is on another piece of land: the ride of the driver ends in a script error and nobody of the family gets to school. With a part-time job he is sent to work in place of school.
- Fix: a student does not skip the school bus. He gets off his horse at the bus and gets in; EA has the place to dismount and, where no road leads to the bus, the jump to it built into this order. Riders of a job carpool keep EA's way to work on horseback.

## Overlap

- `recitalbus` (#1440) hooks the same `School.PickUpYoungsters` and changes the branch for after-school activities. This one runs on its result; both can be on. With `recitalbus` on, a child with a recital who also carries a vehicle he cannot drive still waits for the activity.
- `carpoolbusydefer`, `carpoolskipmemo`, `carpoolgoingwork` deal with other parts of the ride.
- docs/data/mod-method-diff.csv lists none of these methods for simler90's core mod: a player with that mod sees the same.

## Looked at and left alone

- A waiting carpool makes its list of riders anew on every tick (`LoopUpdate`): two short lists and a pass over one family, for at most a sim-hour a day and vehicle. From the code this is some microseconds a tick; keeping the state between ticks needs reads by reflection that cost about as much. Not worth a switch.
- The morning lists do not look at vehicles. The other inventory searches for a vehicle test each one.
- The school bus shows three riders at most (EA's seats); more of a family ride unseen.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Runs

r22-w6 (2026-12-22, Bridgeport): `ridehomeveh` BROKEN, then FIXED. `teenjobcarpool` did not start: the test asked for the job without a place of work. It now takes a
part-time job that the town has. `schoolbusskip`: the driver never took the order of the test. The step now sends EA's own school bus (a one-shot carpool of
`CarpoolManager`) for one student, and takes the street parking of the lot away while the driver asks for his riders. The off arm therefore shows EA's script
error itself. Both steps run at 17:00 and make a teen in a family of the town when no student is around.

r22-gc1 (2026-12-22): `schoolbusskip` off arm BROKEN with EA's script error; on arm the fix acted (fixed 1) and the student got in, but the test's own answer to "he has got in"
sent him out again before the step looked. It now remembers that he got in. `teenjobcarpool` ended in a NullReferenceException in the trigger. The step took the road at the
place where the teen was at that moment [inferred cause: he had no lot any more]; it now keeps the lot from the set-up, and any such error says where it came from.

r22-tr1 (2026-12-22): `schoolbusskip` BROKEN, then FIXED. `teenjobcarpool` BROKEN; its on arm did not run, because the test build lacked #1338. The missing street parking of the bus step
lasted until the end of the step and made EA's traffic throw (NullReferenceException in `LiteDriver.Simulate`); it is back in the next tick now.

# 9300. Seats for a group in one car (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CarSeats.cs`, checks in `CarSeatsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How EA does it:

- `Sim.GetVehicle` asks `GetOwnedAndUsableVehicle`: the car the player picked, the vehicle the Sim is out with, his preferred one, then the dearest usable one in the inventory, on the lot, at home. Riders are never counted.
- `GoHereWithSituation.GoToPointState.PreCarRouteCallback` puts every rider into the leader's car. `Car.FindFreePassengerSlot` answers `Slot.None` when it is full, and `SittingInVehicle.Idle` then hides the Sim.
- When the leader rides a bike or motorcycle, the same method gives every rider an order of his own to the end of the trip. `groupcarsecond` uses this very order for the riders without a seat.

One seat: sports car, Expensive 1, Used 1, two-door pickup, the High Society and Rockabilly cars. No seat: the racing cars and the Twizy. Three: all others, taxis and limousines (the caller sits in one of them).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `groupcarseats` | on | 80000 / 80001 / 80002 | the leader of a group takes the household car that seats the most of them |
| `groupcarsecond` | on | 80003 / 80004 / 80005 | riders without a seat take a second household car, or a taxi together, in place of riding unseen |
| `vehrespecttrip` | on | 80006 / 80007 / 80008 | a car another member drove to this lot is taken only when no other car will do |

80009-80029 are spare.

## groupcarseats

- Cause: GetBroomOrMostExpensiveUsableVehicle takes the dearest car and never asks how many ride along; boats are asked (CanAllSimsUseBoat).
- When: A family with a sports car and a sedan goes out together: the sports car is taken and the riders without a seat are not to be seen.
- Fix: the hook on `Sim.GetVehicle` looks at the household cars in the inventory and on the lot. The one that seats the most of the group is taken; between equal ones a car nobody else counts on, then the dearest, as EA. EA's pick stands when no other car seats more. A car at home does not leave the driveway for more seats while the group is elsewhere. Carried toddlers and pets do not count.

## groupcarsecond

- Cause: AddToVehiclePassenger gives a rider without a seat Slot.None, and SittingInVehicle.Idle then hides him.
- When: The group is larger than any car of the household, or the player picked a small one.
- Fix: the seats are given out once, when the first rider comes to the leader's car. Children keep their seats as long as somebody older can go. Of the others, the one who can bring the household car with the most seats drives it; without one he calls a taxi. Up to as many as fit ride with him, and his car waits for them as the leader's does. A child nobody can take uses the street bike EA gives a child alone. Everybody stays in the group: the leader waits at the end as EA has it. The trip always takes place: a rider is sent on only when a plan shows that he can get to the goal by himself, a rider who waits for the second car goes on his own after 10 sim-minutes without a sign of it, and after any error, or without a way of his own, he gets into the leader's car as EA has it, seat or no seat. The order of a rider in the second car lasts until he gets out, so he does not take up the next meeting point of the group in a moving car. Only groups with a Sim of the player; trips to another world keep EA's way.

## vehrespecttrip

- Cause: the search over the parking spaces of the lot takes every household car, also one that is the reserved vehicle of a member who is still there.
- When: Dad drives to the park and his daughter comes by bus: she leaves first in his car, and he goes home by taxi.
- Fix: EA's order (inventory, this lot, home) is gone through again without the cars that a member who is still on the lot came in. If no other car is usable, EA's pick stands: never a taxi in its place. A driver who is part of the group does not count.

## Overlap

- simler90's core mod replaces `GetOwnedAndUsableVehicle`. The hook is on `Sim.GetVehicle`, which it does not replace: whatever that mod picks is looked at in the same way, and a vehicle it hands out without EA's "about to be used" mark is left alone. A player with that mod sees the same seats rule.
- `vehrespectowner` (open PR) keeps other members' preferred cars free inside `GetBroomOrMostExpensiveUsableVehicle`. It works one level below; both can be on. Here a preferred car only breaks a tie.
- `vehpick`, `broompickusable`, `subwaycarry`: other methods of the same family.
- `getinrelax` (`Vehicle.PrePutIn`) helps riders reach the second car too.

## Looked at and left alone

- B5, a car in the driveway that jumps to a Sim across town: not built. EA's rule saves a taxi for every Sim who is out without a car, and fewer taxis are wanted.
- A leader on a bike or motorcycle: every rider already travels on his own (EA). Nobody is left behind or hidden. They do not share a taxi.
- Groups of residents only, police cars and the social worker's car: a rider without a seat still rides unseen.
- A pet without a seat rides as EA has it; people get their seats first.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`grouptrip-force` (agent step `grouptrip_force`, queue `000-grouptrip-1222`) is the whole trip: four household Sims, a sports car and no other vehicle, the order "Visit
With" on a community lot as a player gives it on the map. The test makes the scene and watches. ts3native.log gets a line per Sim every 3 sim-minutes: vehicle, seat, riding
unseen, place. Off arm: somebody rides without a seat. On arm: nobody does and all four arrive, with all of them near, with one off the home lot (as far as EA's
picker allows, kMaxDistanceForGoHereWith, 40 m in the shipped XML), and with one in the middle of another order.

## Runs

r22-w6 (2026-12-22, Bridgeport): `vehrespecttrip` BROKEN, then FIXED. `groupcarseats` BROKEN, then the fix took a car with three passenger seats that the family had
already (CarNormal1), and the verdict knew only the two test cars: a wrong rule of the test, it counts seats now. `groupcarsecond` did not start, because the
selected Sim was not standing; the step brings him outside now and waits.

r22-gc1 (2026-12-22, Bridgeport), `grouptrip-force`: off arm BROKEN (four in the sports car, two unseen, all arrive). On arm: nobody left. Not the fix and not something
the off arm left behind: the step itself brought the leader home with the spot search of `repro_ready` (`RrSpot`), without naming the Sim, so that no plan was tested; the search asked EA for a spot on any floor, and the leader was put at 471/1525 at a height of 28.1, 3 m above the
ground (25.1). Every plan of `VisitCommunityLotWith` failed with FailedBecauseNoDestinationSpecified before a group was made, so none of the hooks ran (would 0, fixed
0, errors 0), and she stood there for 36 minutes. The search now takes floor 0 and the height of the ground, and the step makes sure the leader has a way to the lot
before it gives the order. Every arm now starts from the same checked state (up and at home, no group, no trip, no vehicle out, a new car) and says so in one line.
`grouptrip-onfirst-force` runs the on arm first. While a trip is watched, ts3fixes writes each decision ("carseats: ..."): the plan of the seats, who is sent
on, who sits in the second car, who falls back to EA's way. `groupcarsecond-force` stopped because the riders' orders read their goal from the leader's order, which the
test had not made.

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
| `groupfollowback` | on | 80009 / 80010 / 80011 | a rider who loses the trip on the way is told to come after the group |

80012-80029 are spare.

## groupcarseats

- Cause: GetBroomOrMostExpensiveUsableVehicle takes the dearest car and never asks how many ride along; boats are asked (CanAllSimsUseBoat).
- When: A family with a sports car and a sedan goes out together: the sports car is taken and the riders without a seat are not to be seen.
- Fix: the hook on `Sim.GetVehicle` looks at the household cars in the inventory and on the lot. The one that seats the most of the group is taken; between equal ones a car nobody else counts on, then the dearest, as EA. EA's pick stands when no other car seats more. A car at home does not leave the driveway for more seats while the group is elsewhere. Carried toddlers and pets do not count.

## groupcarsecond

- Cause: AddToVehiclePassenger gives a rider without a seat Slot.None, and SittingInVehicle.Idle then hides him.
- When: The group is larger than any car of the household, or the player picked a small one.
- Fix: the seats are given out once, when the first rider comes to the leader's car. Children keep their seats as long as somebody older can go. Of the others, the one who can bring the household car with the most seats drives it; without one he calls a taxi. As many as fit ride with him.
  - The second car waits at the curb for its riders, and only a car that waits is boarded.
  - Its driver plans his way by car only. The subway and the hover train split a trip, and the riders would be left at the station.
  - His order to get in lasts until he is at the goal. The leader is told at once that he counts as seated, and drives off.
  - EA gives every follower the order to get in twice. The second one is left out while the leader stands at the curb, else he waits there until the second car has arrived.
  - A rider whom the car sets down before the goal goes on from there by himself. While somebody is still on the way, EA's one-hour limit for the trip starts again.
  - A rider waits 10 sim-minutes without a sign of the second car, then goes by himself. After an error, or when no plan leads to the goal, he takes EA's way into the leader's car, seat or no seat.
  - Only groups with a Sim of the player; trips to another world keep EA's way.

## vehrespecttrip

- Cause: the search over the parking spaces of the lot takes every household car, also one that is the reserved vehicle of a member who is still there.
- When: Dad drives to the park and his daughter comes by bus: she leaves first in his car, and he goes home by taxi.
- Fix: EA's order (inventory, this lot, home) is gone through again without the cars that a member who is still on the lot came in. If no other car is usable, EA's pick stands: never a taxi in its place. A driver who is part of the group does not count.

## groupfollowback

- Cause: a follower whose order ends (fright, a need, a failed way) is taken out of `GoHereWithSituation` for good.
- When: a coward is frightened on the way to the car (r22-tr1): he runs, and then reads a book at home while the others are out.
- Fix: every 5 sim-minutes he is looked after as long as the group is on its way or the leader is at the goal. When he has nothing ordered since (see below), does not sleep and is not in a building, he gets EA's own order to visit the lot (or to go home, when that is the goal), at most three times. Not after a cancel by the player, not for pets, toddlers or residents.
- Whose cancel it was (corrected 2026-12-23): the first version took the exit reason `UserCanceled` for the player's cancel, but EA's own `CancelAllInteractions` (lightning, a meteor, an answered phone) leaves the same reason, so a rider EA had interrupted that way stayed behind. Now `PlayerClick.cs` (a file shared with other fixes) notes which orders were clicked away in the queue on screen, and the fix asks for the rider's order to go along and for what he does now. The order to go along is not an autonomous one, so switching free will off does not end it.
- The order to come after the group can be clicked away too: he is then left alone. Before, he got it again up to two more times.
- The player clicks the trip itself away (the leader's order) (added 2026-12-23): EA then drops the riders one by one while the trip still counts as running. When the leader had already arrived, those riders were told to come after him, against the player. They are left alone now, also a rider who had lost the trip before that click. At a world change the list of lost riders and its alarm number are dropped: in the next save that number can belong to one of EA's alarms, which the fix would have ended. From the code, not run in game.
- A newer order of the player counts (repaired): a rider who got another order after the one for the trip (go to bed, read at home) was sent to the group as soon as that order was done. He is left alone now. An order older than the trip, somebody else's talk with him and EA's own reactions (a fright, a meteor) only make him wait. Those have the level of a player's order too, but not the mark the pie menu gives a player's order. The buttons for home, work and school give orders without that mark, so these are known by kind: the way home, to work or to another place. The same order from EA (time for work, sent to another lot) then counts as well, and he is left alone. He is looked at every sim-minute for this, so that a short order is not missed; he is still told to come every 5 at most. (1 Jan 2027, proven in game, run solo-1762r)
- No repro lets EA or the player cancel a rider; the `lost` trips frighten him, which leaves another reason. Built from code, not run in game.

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

The whole trip has one repro per question (agent step `grouptrip_force`, queue `000-grouptrip-1222`): four household Sims, a sports car and no other vehicle, the order "Visit With" on a
community lot as a player gives it on the map. The test makes the scene and watches. ts3native.log gets a line per Sim every 3 sim-minutes: vehicle, seat, riding unseen, place.

| Repro | Scene | Good |
|---|---|---|
| `grouptrip-near-force` | all four at home: the main proof | off BROKEN (somebody rides unseen), on FIXED (nobody does, all four arrive) |
| `grouptrip-far-force` | the last one off the home lot, as far as EA's picker allows (kMaxDistanceForGoHereWith, 40 m in the shipped XML) | the same |
| `grouptrip-busy-force` | the last one in the middle of another order | the same |
| `groupfollowback-force` | the rule alone, one command (`GroupfollowbackCheck newer`): a lost rider without another order, after an older one, after one like a fright, after one like a meteor, after a newer order of the player, after the home button (only when he is not at home) | off BROKEN (never told), on FIXED (told in the first four, left alone after the player's order and after the home button) |
| `grouptrip-lost-force` | a fright takes one out of the group on the way to the car | off BROKEN (he stays behind), on FIXED |
| `grouptrip-eacancel-force` | EA's own CancelAllInteractions ends his orders there | the same |
| `grouptrip-click-force` | the player clicks the leader's trip away (HudModel.CancelInteraction) when he is there and somebody is not; switches on only | LEFT ALONE: nobody is told to come after |
| `grouptrip-save-force` | saved with three of them in vehicles, loaded again; switches on only, alone and last | SETTLED: all four in the world, on foot, no order of the trip left |

Both arms take the same four and, while the menu offers it, the same lot ("same four and lot as the arm before" in the line). Whoever is up, at home and on the ground floor waits there for
the others; nobody has work or school that day. A setup that fails says for each who is missing why. A trip that ends before anybody got into a vehicle reads `verdict: NO CASE`.
The old order "on arm first" is gone: the on arm that did not leave (r22-gc1) was the spot search of the test, not something the off arm had left behind.
None of these has run in game in this form. A rider lost before the player's click has no repro.

## Runs

r22-w6 (2026-12-22, Bridgeport): `vehrespecttrip` BROKEN, then FIXED. `groupcarseats` BROKEN, then the fix took a car with three passenger seats that the family had
already (CarNormal1), and the verdict knew only the two test cars: a wrong rule of the test, it counts seats now. `groupcarsecond` did not start, because the
selected Sim was not standing; the step brings him outside now and waits.

r43-old19 (2026-12-25), `groupcarseats-force`: off arm BROKEN (sports car, one passenger seat for two riders). On arm: a sedan with three seats, but would 0 / fixed 0, so EA had
picked it itself and the fix had nothing to do: no verdict. Likely, not proven: the leader used the sports car, or set out, between the step that made the cars and the one that asked.
The test makes the cars and asks in one command now (SIMULATED: parked cars are marked as taken for the call), stops when EA's own choice is not the sports car, and names both cars. Not run in this form.

r22-gc1 (2026-12-22, Bridgeport), `grouptrip-force`: off arm BROKEN (four in the sports car, two unseen, all arrive). On arm: nobody left. Not the fix and not something
the off arm left behind: the step itself brought the leader home with the spot search of `repro_ready` (`RrSpot`), without naming the Sim, so that no plan was tested; the search asked EA for a spot on any floor, and the leader was put at 471/1525 at a height of 28.1, 3 m above the
ground (25.1). Every plan of `VisitCommunityLotWith` failed with FailedBecauseNoDestinationSpecified before a group was made, so none of the hooks ran (would 0, fixed
0, errors 0), and she stood there for 36 minutes. The search now takes floor 0 and the height of the ground, and the step makes sure the leader has a way to the lot
before it gives the order. Every arm now starts from the same checked state (up and at home, no group, no trip, no vehicle out, a new car) and says so in one line.
`grouptrip-onfirst-force` runs the on arm first. While a trip is watched, ts3fixes writes each decision ("carseats: ..."): the plan of the seats, who is sent
on, who sits in the second car, who falls back to EA's way. `groupcarsecond-force` stopped because the riders' orders read their goal from the leader's order, which the
test had not made.

r22-tr1 (2026-12-22, Bridgeport): off arm BROKEN (two unseen). On arm: near and far with all four there and nobody unseen in one trip each, but
- near, on arm first: three of four. Apollo Bloom, a coward, was frightened by somebody on the way out (`CowardTraitRunAway` at t+33) and was out of the group before the car was
  boarded. This is EA's own rule and led to `groupfollowback`.
- busy: three of four, one unseen. The taxi of the second party took EA's quickest way, by car to a subway station, by subway, and by a second taxi. The rider was set down at the
  station [verified in the log of the near arm: 573/1580], and got into the driver's next taxi while that was driving; that taxi was gone later ("Taxi #0") [inferred, ts3native had stopped the per-Sim lines at 400], and she stood at 267/151
  without a way to anywhere.
- In every on arm the leader stood at the curb until the second party had arrived (near: t+17 to t+94), because of the second order to get in.
All three are repaired above. `groupcarsecond-force` is gone: it built a group by hand whose riders did not take their orders, and `grouptrip-force` shows the switch in a real trip.

r22-tr2 (2026-12-23, Bridgeport), both `grouptrip` repros: off arm BROKEN (near and lost, one unseen in each). On arm: nine of ten trips FIXED, errors 0: near four times, far three times, busy
and lost once each. One far trip read 0 of 4.
- The leader never reached a car: no question for a vehicle was asked before the trip was over ("EA picks" is missing), so neither the choice of the car nor the taxi took part [verified in the log].
- She and a rider stood 0.5 m apart in front of the lift on the upper floor of the flat (496.0/34.1/1551.4 and 1551.9), he just out of it and to go down again, from t+23 to t+43. Her route was
  planned again 13 times, each time with success, and then failed; EA's `VisitCommunityLotWith` ends the whole trip with it [verified in the log]. 20 sim-minutes and one plan per cycle are EA's
  stand-and-wait (docs/686) [inferred: the log did not name the route action]. `standwaitfix` was on and acts only on plans that fail.
- The off arm had no such meeting in its two trips, so the log does not show the same end with the switches off.
- The repro now keeps the lift out of it (see Repros), and a Sim who stands on his route for 3 sim-minutes gets a line with EA's route action, the plan and who is near. Not run in game since.

r22-rt3b (2026-12-23, Bridgeport), `grouptrip-onfirst-force`: near three times FIXED with the switches on, no off arm. The setup of "far" then waited 182 s in vain. Each Sim was free to go while the
others were still being brought, and free will took the leader upstairs and outside in turns, so the four were never ready together [verified in the log for the leader's place]. They wait now.

Save (2026-12-26): the driver of the second car waits with the game's own lists of the plan, and the hook on a lost rider holds nothing of ours while EA's method waits, so a save made meanwhile can write both.

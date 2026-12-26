# 2068. Boat riders lose their walk style when it changes on the way

Status: `riderstyle` (`RiderStyle.cs`, tunable `kRiderStyle`), on by default. EA-003 of issue #2099. Tested in game on 2026-12-26 (§4).

## 1. What is wrong

A boat takes its riders along as "slave" objects of its route: the passengers of a rowboat, the driver and the waterskier of a speedboat. The
engine gets one style for each, as four numbers in a row (style, age, gender, species). [decompiled]

- When the route starts, `SteeringAdaptor.RouteStart` writes rider `j` from place `j * 4` on, as the engine reads it (`0x753C50`, 16 bytes a rider).
- When the style changes on the way, `BoatSteeringAdaptor.ForceUpdateWalkStyle` and `SimSteeringAdaptor.ForceUpdateWalkStyle` write rider `j`
  from place `j` on. Each rider overwrites three of the four numbers of the one before.

With two riders the engine then gets: first rider = own style, the second's style as age, the second's age as gender, the second's gender as species;
second rider = a species as style and nothing else. With one rider (a stroller, a walked dog, a lone driver) the places are the same and nothing is wrong.

## 2. When it happens

- Waterskiing: `WaterskiingRouteSegmentCompleteCallback` picks a new style for the skier (terrible to fast) on the way, about every 60 m. Riders:
  the driver and the skier. So the change that the feature is about never arrives as it was meant.
- A rowboat with passengers that changes to its slow style, and the helm of a houseboat that does the same.

What it looks like in the game was not watched. [inferred]

## 3. The fix

EA's methods run as they are. While one runs, its call to `Route.UpdateRouteAnimationSpec` gets the numbers written again from the same list of
styles, at `j * 4`. Three methods are hooked; none of them sleeps, and nothing is saved.

EA-003 also says that the count of object ids is not passed on. No case with more styles than ids was found in the scripts, so that part is left alone.

## 4. In game

Repro `rider-style-force` (agent step `rider_style`): a route with two riders is made but not started, and its style is changed as EA does, once with a
Sim and once with a rowboat in front. The step compares the numbers that the engine got with the styles of the riders.

Run on 2026-12-26, town Icopolis, one game load: PASS. [measured] Style, age, gender, species of rider 1 | rider 2, the right number in brackets
where the engine got a wrong one; the Sim and the rowboat gave the same:

- off: `FB25FFBC,FB25FFBC(20),20(1000),2000(100) | 100(FB25FFBC),0(20),0(2000),0(100)`
- on: `FB25FFBC,20,1000,100 | FB25FFBC,20,2000,100`

A real boat trip with a skier was not played.

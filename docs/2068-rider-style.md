# 2068. Boat riders lose their walk style when it changes on the way

Status: `riderstyle` (`RiderStyle.cs`, tunable `kRiderStyle`), on by default. EA-003 and EA-004 of issue #2099. Tested in game on 2026-12-26 and -28 (§4).

## 1. What is wrong

A boat takes its riders along as "slave" objects of its route: the passengers of a rowboat, the driver and the waterskier of a speedboat. The
engine gets one style for each, as four numbers in a row (style, age, gender, species). [decompiled]

- When the route starts, `SteeringAdaptor.RouteStart` writes rider `j` from place `j * 4` on, as the engine reads it (`0x753C50`, 16 bytes a rider).
- When the style changes on the way, `BoatSteeringAdaptor.ForceUpdateWalkStyle` and `SimSteeringAdaptor.ForceUpdateWalkStyle` write rider `j`
  from place `j` on. Each rider overwrites three of the four numbers of the one before.

With two riders the engine then gets: first rider = own style, the second's style as age, the second's age as gender, the second's gender as species;
second rider = a species as style and nothing else. With one rider (a stroller, a walked dog, a lone driver) the places are the same and nothing is wrong.

**An object that is gone (EA-004).** `CreateSlaveRouteAnimationSpecs` leaves out the style of an object that no longer exists, but its id stays in
the list of ids. [decompiled]

- One of two gone: the engine takes the number of styles as the number of objects and gives the first styles to the first ids, also when it is
  the first one that is gone.
- The only one gone: the list of styles is empty. `Route_SetAnimationSpecs` (`0x7529B0`) frees its old list, does not take the new count when that
  is 0 (`0x752A32`) and keeps the old one (route `+0x1E0`). The copy loop at `0x752B32` then reads the list that is not there: a crash. [disassembled]

## 2. When it happens

- Waterskiing: `WaterskiingRouteSegmentCompleteCallback` picks a new style for the skier (terrible to fast) on the way, about every 60 m. Riders:
  the driver and the skier. So the change that the feature is about never arrives as it was meant.
- A rowboat with passengers that changes to its slow style, and the helm of a houseboat that does the same.

- EA-004: a Sim with a stroller, a dog on a walk, a horse or a rider, or a boat with a skier, when the object with it is deleted on the way and the
  style changes after that (the next part of the route, a portal, the skier's next grade). The number of styles on a route comes from its start only.

What it looks like in the game was not watched. [inferred]

## 3. The fix

EA's methods run as they are. While one runs, its call to `Route.UpdateRouteAnimationSpec` gets the numbers written again from the same list of
styles, at `j * 4`. Three methods are hooked; none of them sleeps, and nothing is saved.

For EA-004 the id of a gone object keeps its place and gets the style of the leader. The engine looks up each id, puts 0 for a gone one
(`0x95582C`) and skips a 0 where it uses the list (`0x839CE3`, `0x83A1F4`). [disassembled] So styles and ids always have the same length, and the
count never falls to 0 on the way. The routine in the engine is not changed: these two methods are its only callers from the scripts with a list that
can shrink.

EA-003 also says that the count of object ids is not passed on. With as many styles as ids that no longer matters.

## 4. In game

Repro `rider-style-force` (agent step `rider_style`): a route with two riders is made but not started, and its style is changed as EA does, once with a
Sim and once with a rowboat in front. The step compares the numbers that the engine got with the styles of the riders.

Run on 2026-12-26, town Icopolis, one game load: PASS. [measured] Style, age, gender, species of rider 1 | rider 2, the right number in brackets
where the engine got a wrong one; the Sim and the rowboat gave the same:

- off: `FB25FFBC,FB25FFBC(20),20(1000),2000(100) | 100(FB25FFBC),0(20),0(2000),0(100)`
- on: `FB25FFBC,20,1000,100 | FB25FFBC,20,2000,100`

Run on 2026-12-28, Bridgeport, one game load, with a rider whose id no object has: PASS. [measured]

- off: one of two gone, 1 style for 2 ids; the only one gone, 0 styles for 1 id. The engine did not crash here, because each part of the test uses a
  new route, whose old count is 0.
- on: 2 styles for 2 ids and 1 style for 1 id, all numbers right.

A real boat trip with a skier was not played, and the crash itself was not provoked.

# 2082: Sims keep doorways and bathrooms free

2026-12-26, `mods/ts3fixes/src/SocialJigDoor.cs`, `QuietSpot.cs`. Two switches, both default on, also for the household.

## What was found

[verified, decompiled] A Sim who plays an instrument, sketches, uses a laptop on the spot or performs asks the game for the first
free spot around it: `BandInstrument.MoveJigToGoodSpot`, `Sim.UseLaptopHere.Run` and `PerformanceCareer.CareerRouteToPerformanceJig`
through `GlobalFunctions.FindGoodLocationNearby`, `SketchBook.PracticeSketching.RunCommon` through `World.FindGoodLocation`, which asks
for a spot in the same room first. Two-Sim socials take their spot the same way. The search knows walls and objects. It does not ask
what the room is for, nor whether somebody still gets through:

- A Sim who takes out the sketchbook in the bathroom stays there, and with it the privacy of the room, for as long as it draws.
- A Sim or a pillow fight (2.1 x 2.3 m) in front of the only door closes the room. Others give up on their way or wait.

Two side finds. `PracticeSketching` hands `SocialJigOnePerson.PlaceJig` a direction where it wants a point to face, so the Sim sits
turned towards the corner of the world. And `Sim.UseLaptopHereSolo` queues a Sim's own pick with autonomous priority but with the
"autonomous" flag off, so the flag alone does not tell whether the player ordered it.

## What the switches do

| Switch | For | Rule |
|---|---|---|
| `jigdoor` | two-Sim socials whose place is at least 1.5 m wide and long, indoors | 1 m from doors, arches, gates and gaps in a wall, else 0.5 m, in the same room |
| `quietspot` | instruments, sketching, laptop on the spot, street performers | the same distance; and a Sim who chose it alone leaves a bathroom |

The game's spot is taken first. Only when it breaks the rule, the game searches once more with a check that refuses such spots. No
better spot = the game's spot. A bathroom is a room with a toilet, shower or tub and without a bed, fridge or stove. The way out goes
to the nearest room that is no bathroom, within 15 m, else outdoors on the same lot. What the player ordered stays in its room and is
only moved off the doorway. Instruments that are played where they stand (piano, drums, a guitar on its stand) are not touched.

The room is read where the Sim will stand (the jig's slot): the laptop jig's own position is the laptop, 0.85 m in front of the Sim, and
can lie on the other side of a doorway. Rooms have two numberings: doors and gaps are asked with `eRoomDefinition.LightBlocking`, the
toilets, beds and so on with the default one, which `GameObject.RoomId` uses. The same number is another room there.

Counters: 2100 spots looked at, 2101 moved out of a bathroom, 2119 moved off a doorway, 2174 no better spot. Log lines `quietspot:` and
`jigdoor:`, at most 20 a minute.

## Test

In game (Icopolis, household lots and town):

- `QuietSpotCheck`, 12 lots: at 25 bathroom toilets every spot is in another room; at 189 doors the game's spot is in the doorway 75 to 80 times, 69 to 71 of them moved, the others have no better spot; none worse; slowest search 32 ms.
- One Sim beside a toilet, as its own pick: laptop four times, sketching twice, guitar twice. All eight end in the next room, 1.0 to 3.1 m from the doorway. Ordered by the player: both stay in the room of the game's spot (the laptop: the bathroom) and move off the doorway.
- `jigdoor` in ten free-play runs: 725 pillow fights moved off a doorway, 139 without another spot in the room.

`Ts3Fixes.Fixes.QuietSpotCheck` (reflect_call) asks for a spot at every toilet and every door of the first lots and compares both
answers; `QuietSpotPush` puts the selected Sim beside a toilet and gives it one of the actions; `QuietSpotWhere` tells where it ended.

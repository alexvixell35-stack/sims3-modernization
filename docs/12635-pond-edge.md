# 12635. The place at the edge of a pond on a lot (`[PondEdge]`, 2026-12-31)

Status: **proven in game (2026-12-31).** Native only (`ts3native.asi`), default on. Origin: a read of the engine's shore code for wrong answers.

## The mistake [verified disassembly, Steam 1.67]

`World.FindPlacesOnShoreline` (`0x78C440` -> `0xC75920`) gives the places where a Sim can stand to fish, drink or skate. It looks in 12
directions, nearest to the Sim first. Per direction:

1. it finds the edge of the water, `esp+80h` / `esp+90h`;
2. for a pond **on a lot** it steps back from the edge by the shore distance (`0x1079ED4`, 1.75 m for people, less for pets) to a point P
   (`0xC762BA..0xC762F2`, `esp+0E0h` / `esp+34h`) and asks the router about P (`0x640E00`, `0x635080`);
3. if P can be used, `0xC76496` takes **P** as the working point;
4. the common end (`0xC7651A..0xC76569`) adds the shore distance to the working point again and hands that out.

So the place handed out is two steps from the edge (3.5 m), and it is not the one that was tested: it can lie behind a fence or in a
wall. On the other ways to the common end (the sea, ponds of the world) the working point is the water point, and one step is right.

`Route.CreateRouteToNaturalWaterBody` sends the Sim to exactly these places. `World.IsSimNearShoreline` (`0xC73980`) accepts one step
from the edge, so a Sim who has arrived counts as "not at the shore", and the next action at the same spot plans a route again.

## The fix

`native/ts3native/pondedge.cpp`: the 42 bytes at `0xC76496` take the edge as the working point instead of P. The place handed out is
then P, the tested one. Same length, in place, no detour. The bytes hold no address, so they are searched between two mapped functions
(`0xC6D9E8` and `0xC7BF70`); they must be there exactly once, else nothing is installed. That covers the EA 1.69 and retail builds
without new address rows.

`[PondEdge] Enabled`: 1 on (default), 0 the game's behaviour.

Two more slips in the same function are described here and not changed: the sea test for a clicked point on a lot gets lot coordinates
where it expects world ones (`0xC75BE2`, `0xC76F9F`; only lots with sea inside the border), and once the list is full every further
place replaces the last one (`0xC764C5`; only drinking asks for as few as 6 of 12).

## Tests

- `pondedge-test.h` (`TestPondEdge`): the old and the new bytes run on a stand-in stack frame; the search with none, one, a cut-off
  and two places.
- In game: the distance from each place handed out to the nearest water of the same pond, off and on.

## Result (2026-12-31, runs ar-ef0 off, ar-ef4 on)

| 144 places at 9 ponds, distance to the water of the same pond | Off | On |
|---|---|---|
| Average | 1.99 m | 1.24 m |
| Farthest | 4.75 m | 3.25 m |
| More than 2.5 m away | 51 | 2 |

Not tested: a Sim walking there and fishing.

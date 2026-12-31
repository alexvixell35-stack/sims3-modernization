# 12646. Object lists for the scripts, with the next objects fetched ahead (`[QueryLot]`, 2026-12-31)

Status: **compared and timed in game (2026-12-31), default on.** Native only (`ts3native.asi`). All runs were without Apex Radiance. Effect
on the frame rate: not measured.

## What costs time [verified disassembly, Steam 1.67]

Scripts ask the engine for the objects on a lot or for all objects of a class (`Queries.GetObjects` / `CountObjects`:
`IC_Query_GetObjectsOnLot 0x749D30`, `IC_Query_CountObjectsOnLot 0x749BC0`, host `0xD798F0`). Three loops of this chain read one far object
after the other, and each read waits for the one before.

| Loop | What it reads |
|---|---|
| `0x7499B0` | the lot's own objects, then **every** object of the world lot to see on which lot it stands |
| id loop in `0xD798F0` | one lookup `0xD726F0` in the script object map per id |
| `0xD79800` | every script object of the map, tested against one class |

## What changes

`native/ts3native/querylot.cpp` retargets five calls (`0x749C09`, `0x749D7B`, `0xD79990`, `0xD79A61`, `0xD79A75`), all or none:

- Lot list: the same reads, 16 objects at a time, the next 16 fetched ahead.
- Id loop: the lookups of the ids that follow are fetched ahead, then the game's own lookup runs.
- Class walk: nodes and objects are fetched ahead, and the class answer is remembered per object type for the length of one walk.

Same entries in the same order. Nothing is kept between calls, so nothing can get out of date. The game's functions stay whole. An oddity of
the game's room test for objects of the world lot is kept as it is.

`[QueryLot] Enabled`: 1 on (default), 0 the game's behaviour, 2 the game answers and ours is compared, 3 on and off in turns of 60 s with
cycles in the log.

## Tests

- `querylot-test.h` (`TestQueryLot`): random lots and maps, ours against plain ports of the game's loops; the compare mode must see a wrong list.
- In game, below.

## Result (2026-12-31, Isla Paradiso, one run each, build with other modules, without Apex)

Compared (ar-ef1, `Enabled=2`): 108,052 lot lists and 7,710 class walks, 0 different.

In turns of 60 s (ar-ef2, `Enabled=3`, five turns each, averages over all calls):

| | Off | On |
|---|---|---|
| Lot lists timed | 48,614 | 57,134 |
| Cycles a lot list | 99,509 | 64,893 (35 % less) |
| Class walks timed | 2,650 | 5,114 |
| Cycles a class walk | 3,482,470 | 2,134,860 (39 % less) |

The turns do not hold the same calls, because the town goes on in between. In both runs the scripted scene of the test did not start; the
numbers come from the town running by itself. The id loop has no timer of its own and is not compared separately: the game's lookup still
gives the answer.

Not measured: the share of these lists in a frame, a run with Apex.

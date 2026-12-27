# 2091. Lots, roofs, pools, custom objects and stored Sims: ten faults of EA's code

Status: `[WorldFixes]` (`worldfix.cpp`), ten keys, all on by default. EA-071, EA-096, EA-121, EA-128, EA-130, EA-132, EA-198, EA-201, EA-220 and EA-221 of
issue #2099. Steam 1.67 only.

Each fault, and each patched function, was run with the real machine code of TS3W.exe 1.67.2 in an emulator (§2). What was seen in game: §3.

## 1. The faults

| key | entry | address | what is wrong | the fix |
|---|---|---|---|---|
| `LotEdgeWalls` | EA-071 | `0xC43270` | The walls in a rectangle: every tile at x = width or y = depth is left out. A wall on the far edge of the lot is stored only there: the wall grid has width + 1 and depth + 1 tiles (`0xC45CA0`, `0xC45D10`). The rooms of an object's footprint (`0x62C370`), the placement check (`0xB3ECE0`) and the nearest wall (`0xCFFB90`) miss it. | both compares let the extra row and column through (`0xC433A0`, `0xC433AC`: `jge` to `jg`) |
| `BasementFloorSplit` | EA-096 | `0xB51090` | Adding a floor clears the rows for the new levels in the bits that say which way a floor tile is split at a diagonal wall. The rows count from the lowest level, the clear counts from level 0. With a basement of two levels it wipes the top two floors that exist. The new rows are 0 already (`0xB509F0`). | the clear is jumped over (`0xB51117`) |
| `TurnedLotFloors` | EA-128 | `0xA8D960` | The floor flags of a lot that is placed turned: one byte for a tile, two bits for each of its four quarters. The tiles move, the bits in them do not turn: the mask of the four turned bits is always `0xFF`. The low four bits are what `World.HasSolidFloor` reads (`0xA8E400`), so half and quarter floor tiles have their floor on the wrong side. | the one call (`0xA9A02A`) gets a copy with the bits turned as the sisters `0xA94910` and `0xA97360` do it: quarter i comes from quarter (rotation + i) & 3 |
| `CurvedPoolTile` | EA-220 | `0xA562C0` | Tests the four quarters of a floor tile against a curved pool. The quarter is picked from the whole mask, not from the bit of the loop: for a full tile the quarter at the x side is tested four times and the others never. | the one call (`0xA56459`) goes to `CptTile`, which tests the quarter of each bit |
| `ClassNameLoop` | EA-221 | `0xD707A0` | Does a script class name begin with "Sims"? For any other name the function calls itself with the same name, without end: a stack overflow. | the answer is no (`0xD707C2`: `je` to `jmp`); the caller then makes the object without a script |

| `OutfitSecondList` | EA-130 | `0x9CC9E0` | Stores the texture recipes of an outfit when a Sim is stored outside a save. Two lists of the outfit (`+0x14`, `+0x38`) are copied, but both loops walk over the first: it is stored twice, the second never. | the second loop reads the second list, also when the first is empty (four bytes from `0x9CCABF` to `0x9CCAE8`) |
| `LightCellGone` | EA-121 | `0x6A0430` | Marks the cells of the light grid that hold something which blocks light. Both loops read the cell (`0x6A9760`) and test afterwards that there is one. `0x6A3500` tests first. | the test comes first, in place (`0x6A04B9`, `0x6A05CB`) |
| `StairsGroupGone` | EA-132 | `0xB26F40` | Shows or hides a modular staircase. The render group that was looked up is used without the test for "not found" that the sister `0xB26BB0` makes. | the test, in a stub at `0xB26F98`; such a group is passed over |
| `RoofEmptyRow` | EA-198 | `0xB904C0` | Joins two rows of roof points. With an empty row its count - 1 wraps and the loop reads without end. | the test, in a stub at `0xB904DC`; an empty row has nothing to join |
| `CeilingRoomGone` | EA-201 | `0xA4F790` | Brings the ceiling of a room its light map. The room record (`0xADBCC0`) is null for a number outside the list and is used without a test. | the test, in a stub at `0xA4F7B7`; nothing is done for such a room |

All sites are compared with the original code first; a site with other code is left alone and logged as `SKIP world fix`.
Saves: `TurnedLotFloors` and `BasementFloorSplit` keep data right that the game would have stored wrong. Nothing new is stored, and lots that were
placed or changed before stay as they are. `OutfitSecondList` changes what is written for a Sim outside the save (Sim bin, trip): the entries of the second list are
added, in the format EA uses for the first.

## 2. Emulator

| case | EA's code | with the fix |
|---|---|---|
| walls of an 8 x 6 lot with walls all round, asked for the whole lot | 13 walls, none on the far edges | 27 walls, 14 on the far edges |
| two floors added on a lot with levels -2 to 1, all split bits set | bits of levels 0 and 1 gone | all kept, new levels 0 |
| the same without a basement | all kept | all kept |
| the flag byte `0x11` (quarter 0) of a lot turned by 1 | `0x11` | `0x88` (quarter 3) |
| a full tile of which only the corners at x + 1 are in the pool | not in the pool, the points asked are (5, 7), (5, 8), (5.5, 7.5) | in the pool |
| class name `MyMod.Objects.Chair` | 81919 calls, then the stack is full | no, after one call |
| an outfit with lists A (2 entries) and B (3) | stored: A0 A1 A0 A1 | stored: A0 A1 B0 B1 B2 |
| the same with an empty list A, and with an empty list B | nothing; A0 A1 A0 A1 | B0 B1; A0 A1 |
| a light grid cell that is missing (both loops) | reads address `0x7C`: crash | passed over; a cell that is there is asked as before |
| a staircase whose render group is gone | reads address `0x1F`: crash | passed over; a group that is there gives the same value |
| rows of 0 and 3 roof points | 120000 calls and still running | nothing joined; rows of 3 and 3 give the same two pieces |
| the ceiling light of a room that is not in the list | the light map is asked of address 0: crash | left at once; a room that is there goes on as before |

`selftest` (`worldfix-test.h`): the byte patches on the original code and on other code, the three stubs with the good and the faulty case, the
quarters of a full tile, all 256 flag bytes with all four rotations, and the switch off.

Not taken from #2099: EA-065 (`0x98DD75` measures the first cache file twice and never the second). The right push would let a second file that does not exist
yet count as full, because `0x4DBC60` answers -1 for a missing file: the game could then ask for a new cache each time (inferred).

## 3. In game

Bridgeport, 2026-12-27, the switch turned on and off within one run:

| key | seen |
|---|---|
| `ClassNameLoop` | An object asked for with the class name `MyMod.Objects.NoSuchChair`: without the fix the game closes with `0xC0000005`. With it the game goes on; the script side answers with an error message, as for any class that does not exist. A class name that begins with `Sims3` gives the same object as before. |
| `CurvedPoolTile` | Every tile of all 27 lots with a pool, on all levels: 5340 pool tiles with the fix off, on and off again, the same tiles each time. No curved pool of this town has a tile that EA's code gets wrong, and no other tile changes. |
| `TurnedLotFloors` | A household lot moved in Edit Town was placed turned by 180 degrees and went through the fix. It had no floor cut by a diagonal wall, so nothing had to turn. |
| `LotEdgeWalls`, `BasementFloorSplit` | Patched and running; the faulty case itself was only run in the emulator (§2). |

A normal play run of 26 minutes in Bridgeport (full household, trips to other lots) with all ten on: no crash and no new
script error. The other keys (`OutfitSecondList`, `LightCellGone`, `StairsGroupGone`, `RoofEmptyRow`, `CeilingRoomGone`) were
patched in that run or in the later loads of this build; their faulty case did not come up.


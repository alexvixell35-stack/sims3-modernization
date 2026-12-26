# 2072. A lot with a basement is said to have no foundation

Status: `[FoundLevel]` (`foundlevel.cpp`), on by default. EA-102 of issue #2099. Steam 1.67 only. Tested in game on 2026-12-26 (§3).

## 1. What is wrong

`World.DoesFoundationExistOnLot` (`0x7865E0`, then `0xAB81C0`) looks for a foundation tile in the first width x depth blocks of the lot's floor
tiles. Those tiles are stored from the lowest level of the lot up: the place of a level is the level minus `lot+0x17C` (`0xAB7F3B`). So with a
basement the search reads the deepest basement, and the answer is no. [disassembly]

The scripts use the answer for the floor to show: 1 with a foundation, else 0. They ask after a move, a change of household, a visit and in edit
town (`PlayFlowModel`, `EditTownModel`, `LotManager`, `Household`, `GhostHunter`). A house on a foundation is then shown without its ground floor.
[decompiled]

## 2. The fix

Both calls of the block search `0xAB57A0` (`0xAB827F`, `0xAB835A`) start at the blocks of level 0 and end after them. A lot without a basement
takes the same path as before.

`selftest` (`foundlevel-test.h`): the blocks searched with no, two and too many basement levels, and with the switch off.

## 3. In game

Bridgeport, 82 lots, 26 of them with a basement, the same question with the fix on, off and on again:

| | on | off | on |
|---|---|---|---|
| lots with a basement that have a foundation | 14 | 0 | 14 |
| front door on level 1, but "no foundation" | 0 of 3 | 3 of 3 | 0 of 3 |

The 56 lots without a basement gave the same answers in all three. Then 25 minutes of play without a script error or a crash. The view after a
move was not watched.

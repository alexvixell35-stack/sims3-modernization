# Function names, lane 6: handoff (2026-12-24)

Branch `feature/fn-names-lane6-1224`, base 76b491f60a. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 6 of `docs/data/fn-lanes-new.csv` (60 functions), names in `docs/data/fn-names-new-lane6.csv`. Local work files are in `game-copy/names2/b6-1`, `b6-2` and so on (ignored).

## Split of the lane (2026-12-24)
This worktree keeps groups 1 to 16. Groups 17 to 23 (0xB0FD20 to 0x4B1A50, 21 rows in the lane file) go to another worker, with its own worktree and `docs/data/fn-names-new-lane6b.csv`. No row of groups 17 to 23 was read or proposed here.

## Way of working
- Batches of 5 in group order. Per batch: `prop0.txt` frozen with `prop0.sha`, blind input made by `b44/bl.py`, a fresh blind namer, a fresh judge who writes `judge.txt` (`ADDRESS|PROVEN or UNPROVEN|corrected action or "as proposed"|reason`).
- `python b6-1/addrow.py N` (local) writes the rows of batch N into the lane CSV and stops on a double name.
- `bl.py` works on this machine: no name of ours is left in the blind inputs, only names of C library calls [verified: read].

## Batches
| Batch | Rows | Proven | Unproven |
|---|---|---|---|
| 6-1 | 0x9A4140, 0x9A50A0, 0x9A3D10, 0x9A3AA0, 0x9A3E80 | 5 | 0 |
| 6-2 | 0x9A4310, 0x9A51D0, 0x9A3870, 0x9A3F50, 0x9A3BD0 | 5 | 0 |
| 6-3 | 0x9A4540, 0x81F320, 0x852520, 0x9B58B0, 0x9B3790 | 4 | 1 |
| 6-4 | 0x9C1F70, 0xA56780, 0xA568B0, 0xA56490, 0x5AC770 | 5 | 0 |
| 6-5 | 0x5AC670, 0x5ACB80, 0xA90D30, 0xA90EE0, 0xA8EDF0 | 5 | 0 |
| 6-6 | 0xA8F130, 0xA8F200, 0xA91C10, 0x9CD200, 0x66FA00 | 5 | 0 |
| 6-7 | 0xBEA040, 0xBEA250, 0x8118C0, 0x98AED0, 0x6287C0 | 5 | 0 |
| 6-8 | 0x6B0650, 0x6CB8B0, 0x6CBAB0, 0xA4A3A0 | 4 | 0 |

- 6-1: the blind namer had the compare of 0x9A3AA0 reversed, and the words "sorts after" in the proposal were wrong too. The judge settled it from the body, and the CSV has the corrected sentence. The frozen proposal was not changed.
- 6-2: namer and judge agree on all five. "Sorts last" in the proposal of 0x9A4310 was ambiguous; the CSV says that the smaller child moves up, so the smallest entry is on top [verified: disassembly].
- 6-3: 0x9B58B0 is unproven. The proposal had the copy direction reversed: the function reads the key and value pairs of the records and adds them to the map in the argument (0x9AE190 adds a missing key) [verified: disassembly]. A right name for a new round: `KeyRecordVector_AddPairsToMap`.
- 6-3: 0x852520 holds, with a corrected action. The proposal had lead in and lead out the wrong way round: 0x850E20 is one step up (event code 9 adds 1 to the index at 0x248), 0x851280 is one step down (code 10 takes 1 off) [verified: disassembly].
- 6-4: namer and judge agree on all five.
- 6-5: 0xA8EDF0: the blind namer called one argument unused; the judge settled from the raw pushes that all four are used [verified: disassembly].
- 6-6: 0xA8F200: the blind namer read 4 byte elements; the judge settled one byte elements from the body (the iterator steps by 1). 0x9CD200: the word release was wrong, the content object is deleted through its virtual function at vtable offset 8 [verified: disassembly]. The CSV has the corrected text.
- 6-7: namer and judge agree on all five. 0x98AED0: the proposal missed that a map entry with an empty vector writes nothing; the CSV has the corrected text [verified: disassembly].
- 6-8: namer and judge agree on all four.

## Uses in our code
Batches 6-1 to 6-8 compared with `native/ts3native` [verified: read]: no hook or call uses any of these 39 functions. The only hits are the call site tables `vcallsites2.h` and `vcallsites5.h` (0x81F353, the virtual destructor call in 0x81F320), which fits the body.

## Inferred area words (for docs/51 at the merge)
- `Priority` in the names of 6-1 and 6-2 (the int at offset 0 of the 0x14 byte entry; larger first).
- `Walk` and `Step` in `AnimatedSimBody_AdvanceWalkStep` (0x852520): no string or callee name supports `Walk`, it may be any gait. `AnimatedSimBody` is verified (tag in 0x850120). A safer name: `AnimatedSimBody_StartNextLocomotionPiece`.
- `CurvedPool` in 0xA56490: only from the caller name. The point list, the rectangle and the approximate overlap test in 0xA56190 are verified.
- `Footprint` in 0x6287C0: only from the name we gave 0x6281A0.
- `TravelSim` in 0x9CD200: from its only caller, the script call `DownloadContent_SaveTravelSim` (0x999400, verified in the script binding table).
- `LightObjectManagerMap` in 0x6B0650: from the caller chain 0x6B0E10, 0x6B1430 (map at this + 4), 0x6B1850 (slot 1 of `Renderer_LightObjectManager`).
- `MaterialShaderBindingCache` in 0x6CB8B0 and 0x6CBAB0: allocation tag of the block that 0x6CBD00 constructs (`Renderer/MaterialShaderBindingCache`) and the allocator name it sets.
- `ElevToTilePartMap` in 0xA4A3A0: allocator name set in 0xA4ACA0 (`Lot/CeilingManager/SetupMessageDataForOutsideRoom/elevToTilePartMap`).

## Possible EA bugs
- 0xA56190 (called by 0xA56490) tests only the listed points and the corners of the clipped rectangle, so a long thin footprint across the middle of the shape could be missed [inferred, not tested in game].
- 0xA8EDF0 (save code) cuts key indexes to 16 bits, so they would wrap above 65,535 keys [inferred, not tested in game].
- 0x8118C0 checks only the final cell index against width * height, not the column, so a point past the left or right edge of the routing grid could land in a cell of a neighbouring row [inferred, not tested in game].
- 0x9CD200 returns on a failed open without releasing the content object that it stored at 0xF0; the next call overwrites that pointer, so the object could leak [inferred, other cleanup code was not searched].
- 0xA4A3A0 and the insert 0xA4A790 pick the bucket from the float key times 8, but the lookup 0xA4A4E0 accepts keys less than 0.05 apart and searches one bucket only. Two nearly equal heights on both sides of a rounding step get two entries instead of one [inferred from the disassembly, not tested in game].

## Next
Nothing left in this worktree: groups 1 to 16 are done, 39 rows, 38 proven and 1 unproven (0x9B58B0). Groups 17 to 23 follow as lane 6b. Ready to merge.

Local helpers in `game-copy/names2` (ignored): `source env.sh` gives `L ADDR..` (listing plus callers) and `R ADDR LEN` (raw listing with pushes); `judge6.md` is the judge brief for lane 6 (give it the batch number); `k.py ADDR..` prints a constant as float and string.
Local helper: `bash game-copy/names2/b6-1/push.sh "MESSAGE"` commits the two lane files, pushes and prints the job state.

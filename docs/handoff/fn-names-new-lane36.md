# Function names, lane 36: handoff (2026-12-24)

Branch `feature/fn-names-lane36-1224`, worktree `.claude/worktrees/fn-names-lane36-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 36 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 203, save/load 90, resource loading 5, renderer 2. Names go only to `docs/data/fn-names-new-lane36.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

300 of these functions have a direct link (call, neighbour, same table) to a function of lanes 11 to 22. Before you start, look up the names those lanes gave by then, and do not name their functions.

## Open draft
No draft is open. `l36g49` (0xA71850 and 0xA71920) is judged (2 rows accepted).

For the next draft: a folder without `callers.txt` needs a note here. Name in this place what the judge must keep closed (the folder `w`, the folders and csv rows of neighbours, the State part and facts of those folders; `ix.py`, `cx.py`, `b30/sq.py` and `sym.py` print names of neighbours).

The next draft goes on at 0xA719C0 (170 instructions) in a new folder, `l36g50`. 0x9D3370 (2243 instructions, calls itself) is left open for a batch of its own. Left out as library template instances or compiler made copies: 0xA6DEB0, 0xA6DF50 (`l36g46`), 0xA6C490, 0xA6D300, 0xA6D800, 0xA6D870 (`l36g43`), 0xA6B370, 0xA6B9E0 (`l36g41`), 0xA69D40, 0xA6A720, 0xA6AA10 (`l36g40`), 0xA692E0, 0xA69330 (`l36g36`), 0xA68900 (`l36g34`), 0xA68520, 0xA68590 (`l36g33`), 0xA67D30, 0xA682D0 (`l36g32`), 0xA671D0, 0xA67240, 0xA672A0, 0xA676E0 (`l36g31`), 0xA661F0, 0xA663F0 (`l36g30`), 0xA60700 (`l36g21`), 0xA5E580 (`l36g17`), 0xA5D540 (`l36g16`), 0xA52B10, 0xA52B50, 0xA52F40 (`l36g11`), 0xA4BE40, 0xA4BF60, 0xA4C070, 0xA4D060, 0xA4D150, 0xA4D5B0, 0xA4D610, 0xA4F460 (`l36g8`), 0xA4B900 (`l36g7`), 0x9D0BE0, 0x9D1960, 0x9D2740 (`l36g5`), 0x9CB260 and 0x9CF3B0 (`l36g4`), 0x9C85D0, 0x9CA530, 0x9CA550, 0x9CA580 (`l36g3`).

A fresh agent judges a draft in this order, in `game-copy/names2`:
1. Read only `<folder>/blind/in0.txt`. Write `<folder>/blind/out0.txt` before you open anything else in the folder. This is the exact format that `addlane.py` reads, no other file is needed for it:
   - One line per row of Part 2, UTF-8, no header line and no comment lines (empty lines are skipped).
   - Four fields with three `|` between them: `ADDR|NAME|CONFIDENCE|ACTION`. No `|` inside a field, no line break inside a row.
   - ADDR is hex, with or without 0x. NAME is one word like `Class_VerbNoun`. CONFIDENCE is `high`, `medium` or `low`. ACTION is one line of plain text.
   - Example with made up content: `0x00401000|Example_DoThing|medium|cdecl (a, b), answers 1 when a is larger than b.`
2. `sha256sum -c <folder>/prop0.sha`, then open `prop0.txt` and judge on the action. Check each class word from what the callers pass in ecx (`callers.txt`, `cx.py`).
3. Only then open the sealed notes and test their points.
4. Go on with steps 8 and 9 of "Steps for one batch". Corrected text goes to `<folder>/judged/`; the frozen file is not edited.

## State
239/300 names accepted (2026-12-25), in `docs/data/fn-names-new-lane36.csv`: 24 of batch 36-1 (folder `l36g1`), 12 of batch 36-2 (folder `l36g2`, 0x9B5C80 to 0x9B9E10) 11 of its part 2 (folder `l36g2b`), 8 in folder `l36g2c` (the last two of batch 36-2, the first six of batch 36-3), 12 in folder `l36g3` (batch 36-3, 0x9C7670 to 0x9CAA90), 11 in folder `l36g4` (rest of batch 36-3 and the start of 36-4, 0x9CAE60 to 0x9CF2C0), 8 in folder `l36g5` (batch 36-4, 0x9CFE90 to 0x9D2D20), 8 in folder `l36g6` (0x9D5C80 to 0xA47270), 10 in folder `l36g7` (0xA47510 to 0xA4B980), 9 in folder `l36g8` (0xA4C450 to 0xA4F660), 6 in folder `l36g9` (0xA4F6A0 to 0xA507F0), 6 in folder `l36g10` (0xA50A80 to 0xA517B0), 6 in folder `l36g11` (0xA52110 to 0xA54200), 5 in folder `l36g12` (0xA54730 to 0xA56C20), 4 in folder `l36g13` (0xA59960 to 0xA5BA40), 4 in folder `l36g14` (0xA5BAA0 to 0xA5BCA0), 4 in folder `l36g15` (0xA5C040 to 0xA5C8B0), 4 in folder `l36g16` (0xA5D0A0 to 0xA5E420), 4 in folder `l36g17` (0xA5E690 to 0xA5E960), and 4 in folder `l36g18` (0xA5E9E0 to 0xA5F7D0), 3 in folder `l36g19` (0xA5F820 to 0xA5F8C0), 3 in folder `l36g20` (0xA5FA10 to 0xA5FC10), 3 in folder `l36g21` (0xA5FDB0 to 0xA60AF0), 3 in folder `l36g22` (0xA60B30 to 0xA60BB0), the others in the folders `l36g23` to `l36g49` (up to 0xA71920, see the folder texts below). Row 0x9AEB70 of batch 36-1 is not read. `addlane.py` ran twice for each up to `l36g7`, the second run changed nothing; it ran once for `l36g8`, `l36g9`, `l36g10`, `l36g11`, `l36g12`, `l36g13`, `l36g14` and `l36g15` and added exactly 9, 6, 6, 6, 5, 4, 4 and 4 rows; twice for `l36g16`, `l36g17` and `l36g18`, which added 4 each, and for `l36g19`, `l36g20`, `l36g21`, `l36g22` and `l36g23`, which added 3 each. None of the first 47 names is used for another address on any local `fn-names` ref, its dev copy as last fetched, or master [verified by script].

Folder `l36g17`: all three frozen hashes were right (in0 `4698901d...`, prop0 `9ebd0c8f...`, notes `67b47d24...`). A fresh agent wrote `out0.txt` (`38a3de6b...`) before it opened the draft; it had read callers and callees in the exe, the facts of `l36g15` and the names of this lane near these rows by then. No row is library code. All 4 rows were accepted, no name changed; the text of one row was corrected in `l36g17/judged/`:
- 0xA5E690: same action (own reading RebuildBuffers).
- 0xA5E710: same action (own reading UpdateIfDirty).
- 0xA5E8B0: same name and action. The pool at 0x234 does not serve the tree: it serves the tables of wall pieces in the tree nodes (tag mWallSegmentPieceMap, set in 0xA5EB00); the tree nodes go back to the heap (0xA5E750) [verified: disassembly].
- 0xA5E960: same action (own reading RemoveWall). RemoveWallSide stays, it fits the tag AddWallSide of the counterpart.
- 0xA5E580 stays left out: it frees one node of a library tree with the table in it, does not read ecx, and 0xA5E750 holds the same code inline [verified: disassembly].
None of the 4 names is on another `fn-names` ref or master, and no judged list there names one of the 4 addresses [verified by script, 2026-12-25].

Folder `l36g16`: all three frozen hashes were right (in0 `bdb83881...`, prop0 `7860f0e5...`, notes `f43c6567...`). A fresh agent wrote `out0.txt` (`8b288de1...`) before it opened the draft; it had read callers and callees in the exe and the State part of this file by then. No row is library code. All 4 rows were accepted, no name changed; the text of one row was corrected in `l36g16/judged/`:
- 0xA5D0A0: the own reading called it CountGroupVerticesAndIndices, same action. The text called the vector at 0x30 of a piece vertices; it holds 4 bytes per vertex for the second stream (0xA5CC20) [verified: disassembly]. New: a subset should hold one piece only, because 0xA5E9E0 uses one key for the tree and the table [inferred].
- 0xA5D1A0: same action (own reading CountAllGroups). The tag SideSubsets on the tree is set in the constructor 0xA5EB00 [verified: disassembly].
- 0xA5D840: same action (own reading AddDrawBatch). The order of the six arguments is right: 4 is the part count, 5 the vertex total, 6 the index total. The type 3 that 0xA5CA90 passes to 0x60F180 is entry 3 of the table at 0xFE7784, which is 4, a triangle list [verified: exe data].
- 0xA5E420: same action (own reading UpdateBounds, which left out the parts). The draft name stays.
None of the 4 names is on master or in this branch before the commit [searched with `git grep`, 2026-12-25]; the search on all other `fn-names` refs is the one of the draft.

Folder `l36g15`: all three frozen hashes were right (in0 `1b31d9dc...`, prop0 `8f06e060...`, notes `3bef8c98...`). A fresh agent wrote `out0.txt` (`c763788b...`) from `in0.txt` alone, before it opened the draft or looked at the exe; it had read the State part of this file with the names of `l36g14` by then. No row is library code. All 4 rows were accepted, no name changed; the text of one row was corrected in `l36g15/judged/`:
- 0xA5C040: both readings gave the same name. The box is -size to +size and -0.5 to 0.5 in height [verified: exe data].
- 0xA5C420: the own reading called it CreateResources. Init stays, because the function also registers the message listener.
- 0xA5C590: the own reading had the wrong class (CurvedPoolPreview). The destructor 0xA5E8B0 and the constructor 0xA5EB00 (vtable 0x10605F8, tags LotRenderer/CurvedWallGeometry) show CurvedWallGeometry. The text said that 0xC53C70 cleans one level; it cleans one of the seven entries (0x128 bytes each) of a level. That 0x220 is the wall render manager was [inferred] and is now [verified: disassembly] (0xAEA680, 0xC4C320, 0xC4DB40).
- 0xA5C8B0: the own reading named no class. The only caller 0xA5CE20 passes its own this pointer in ecx, so the class holds. The factor is 1/256 and the smallest length 0.1 [verified: exe data].
None of the 4 names is used on a local or fetched `fn-names` ref or master [searched with `git grep`, 2026-12-25].

Folder `l36g14`: all three frozen hashes were right (in0 `f0cfa99b...`, prop0 `c5ec95c6...`, notes `dcd6b829...`). A fresh agent wrote `out0.txt` (`e3fa5277...`) before it opened the draft; it had read callers and callees in the exe by then. No row is library code. All 4 rows were accepted, one name changed (in `l36g14/judged/`):
- 0xA5BAA0: `CurvedPoolPreview_UpdatePlacement` became `CurvedPoolPreview_SetVisibleAndTransform`. The function stores the visible byte and, when it is set, the matrix; the old verb left out the first half. The text now says that the only sender never sends the byte as 0 [verified: disassembly].
- 0xA5BBA0: the own reading called it Remove. RemoveFromScene stays: the object at 8 of the renderer is the scene (`Scene_ctor` 0x6E4530 in the older lists).
- 0xA5BBD0, 0xA5BCA0: same action in both readings.
None of the 4 names is used on a local or fetched `fn-names` ref or master [searched with `git grep`, 2026-12-25].

Folder `l36g13`: all three frozen hashes were right (in0 `f7a21622...`, prop0 `5ebb7b40...`, notes `b7f7f5c2...`). A fresh agent wrote `out0.txt` (`60a8eef9...`) before it opened the draft; it had read callers and callees in the exe by then, and the first line of the l36g12 facts. All 4 rows were accepted, no name changed; the text of two rows was corrected in `l36g13/judged/`:
- 0xA59960, 0xA5AE10: 0xA57D80 does fill the wall set at 0x54 of the record. It has two loops, one over each size (0xC and 0x10 of the record), and each step puts one wall edge into the set with 0xA57780 [verified: disassembly]. The draft had this as [inferred].
- 0xA59960: the own reading called it Load. ReadPools stays, because lane 27 has 0xA5A3A0 as `CurvedPoolManager_Load`. 0xA5A3A0 does turn and move the corner with 0xCB32B0 and adds twice the lot rotation to the direction (modulo 8); 0xA59960 has neither step [verified: disassembly].
- The field order of the writer 0xA56980 is that of the reader [verified: disassembly].
None of the 4 names is used on a local or fetched `fn-names` ref or master [searched with `git grep`, 2026-12-25].

Folder `l36g12`: all three frozen hashes were right (in0 `8b96dd2d...`, prop0 `912008b7...`, notes `41786f95...`). A fresh agent wrote `out0.txt` (`86fd0c41...`) before it opened the draft or the exe; it had read parts of this file by then. All 5 rows were accepted, no name changed; the text of one row was corrected in `l36g12/judged/`:
- 0xA54730: 0xCD63F0 and 0xCD71B0 belong to the curved pool tool (UserToolCurvedPool, constructor 0xCD6B40, vtable 0x107ED68), not to the sledgehammer tool. The sledgehammer tool has its own three calls, in 0xD13400, 0xD149E0 and 0xD14BC0. 0xCA96B0 also gets the answer of 0xAD0770 (fountain tile or not), which only picks the error number [verified: disassembly].
- The own reading had the action right in all 5 rows, but took the objects for stairs in four of them. The code shows curved pools: the callers take ecx from lot + 0x2C4, and 0xA56C20 leads to the errors 0xFE and 0x103 of the table 0x1182F60 [verified: disassembly and exe data].
- 0xA56C20: with every direction (0, 2, 4, 6) the two refused sides are the two away from the corner of the pool [verified: disassembly].
None of the 5 names is used on a local or fetched `fn-names` ref or master [verified by `git grep`, 2026-12-25].

Folder `l36g11`: all three frozen hashes were right (in0 `07b44dec...`, prop0 `feaab6f6...`, notes `1eb521e1...`). A fresh agent wrote `out0.txt` (`0cc5017f...`) before it opened the draft or the exe; it had read the facts about 0xA517B0 and 0xA52110 (class ColumnLODCreator, slot 6) in this file by then. All 6 rows were accepted, no name changed; the text of one row was corrected in `l36g11/judged/`:
- 0xA53020: the number and the height at 0x60 and 0x64 belong to the last list only, not to all entries of the node; the object at 0x25C is the LotRenderer_StiltedFoundationRenderManager (0xC216B0 walks the same table at 0x38 that its destructor 0xC20E30 clears) [verified: disassembly].
- The own reading was wrong or loose in two points where the draft is right: objects are left out in 0xA53020 by level and place, not because they are hidden; 0xA534A0 looks for a pool or fountain below the tiles of the two far sides, not for blocked edges [verified: disassembly].
- Constants looked up: 0xF98964 is 0, 0x10600E8 and 0x10600E4 are half pi and pi, so both forms of 0xA54200 go from (0, b) to (a, 0) [verified: exe data].
- Slots: 0xADFB40 calls slots 4 and 5, 0xADE580 calls slot 6 [verified: disassembly]. The caller of slot 3 was not read. Not checked again: that the camera is a parallel one.
None of the 6 names is used on a `fn-names` ref or master [verified by `git grep`, 2026-12-25].

Folder `l36g10`: all three frozen hashes were right (in0 `05b5c6f0...`, prop0 `b36eb4ae...`, notes `0c693c8c...`). A fresh agent wrote `out0.txt` (`3e78ed57...`) from `in0.txt` alone, before it opened the draft or the exe. All 6 rows were accepted, one name changed; the corrected text is in `l36g10/judged/`:
- 0xA517B0: `FenceLODInstanceKey_Less` is now `ColumnLODTypeKey_Less`. The map belongs to the ColumnLODCreator: 0xADF5B0 makes that object under the tag Lot/LODCreationManager/ColumnLODCreator with the constructor 0xA52C10 (vtable 0x1060000), which names the map mColumnTypes. The FenceLODCreator text in the tags of this map is misleading; the fence class has the constructor 0xA673C0 and the vtable 0x1060CC4 [verified: disassembly]. That the last three keys are materials stays [inferred].
- 0xA50B70: the own reading called the vertex colour white; it is black with alpha, as in the draft [verified: disassembly]. Added: the answers of both locks and of the index buffer creation are not tested.
- 0xA51190, 0xA51610: wording only. The order of the five colours in the draft is right (0xA51020 and 0xA51340 compared) [verified: disassembly].
- 0xA50A80, 0xA51290: nothing changed.
None of the 6 names is used on a `fn-names` ref or master [verified by `git grep`, 2026-12-25].

Folder `l36g9`: all three frozen hashes were right (in0 `6b4a131c...`, prop0 `031fdb8a...`, notes `07eb5fb1...`). A fresh agent wrote `out0.txt` (`66328b3b...`) before it opened the draft; it had also read callers, callees and names of other lanes by then. All 6 rows were accepted, one name changed; the corrected text is in `l36g9/judged/`:
- 0xA4FD70: `CeilingRenderManager_UpdateHiddenLevels` is now `CeilingRenderManager_SetUndersideLevels`. The list is the one at 0x34 of the floor manager; message 0x97AC12E carries it (0xA96040, lane 11: levels whose floor has underside patterns). The four cases of the draft are right [verified: disassembly, 0xA4FDC0 to 0xA4FFBA].
- 0xA4FCD0: the object at 0x18 of the lot renderer holds the floor manager at 0x290 and the ceiling manager at 0x2B0, by the memory tags Lot/FloorManager (0xAC9B4B) and Lot/CeilingManager (0xAC9D59) [verified: disassembly].
- 0xA4F710: kind 1 is floors (lane 24, 0xC8EB10), so the last fallback of a ceiling is the default floor pattern. Kind 3 as ceilings is [inferred].
- 0xA50000: exteriorceiling and ceiling are hashed texts given to the model builder.
None of the 6 names is used on a `fn-names` ref or master [verified by `git grep`, 2026-12-25].

Folder `l36g8`: all three frozen hashes were right (in0 `5a8f61d2...`, prop0 `85d41a2e...`, notes `5e86d5d1...`). A fresh agent wrote `out0.txt` (`7fbd7cec...`) before it opened the draft; it had also read callers and callees in the exe by then. All 9 rows were accepted, no name changed; the text of five rows was corrected in `l36g8/judged/`:
- 0xA4DC50: the third argument is the node pool, not a vector of room parts; the part goes to the vector at the start of the room info. The triangle area of small holes uses the points before the reduction [verified: disassembly].
- 0xA4D980: parts of a tile are not joined. The search compares byte 3 too (0xA4C030), so the "or" of the bits never changes anything [verified: disassembly].
- 0xA4F230: the mode comes only from message 0x487C406; 0x4877C07 is handled elsewhere in 0xC7DA10 [verified: disassembly]. The word view mode is that of lane 24 (`WallRenderManager_SetViewMode`, 0xC4B280).
- 0xA4F660: 0xA508C0 starts the stopwatch, 0xA4B300 (slot 1 of the ceiling manager vtable 0x105F61C) takes message 0x487B4AF and compares the lot id [verified: disassembly].
- 0xA4C450: the two edge directions are made one long before they are added [verified: disassembly].
- Class words: the object of 0xA4F230, 0xA4F2C0 and 0xA4F660 is the CeilingRenderManager, same offsets as its vfunc01 0xA508C0 [verified]. 0xA4C450, 0xA4D980, 0xA4DC50, 0xA4EA70 and 0xA4EE10 work on a small helper object (0xA4B330: vtable 0x107396C, lot renderer at 4) [verified]; their class word comes from the memory tags [inferred]. If the merge wants one word for the helper, change all five together.
- The blind reader had the 0xADC110 test of 0xA4EE10 the wrong way round: it applies to rooms other than 0, as the draft said [verified: disassembly, 0xA4EF40].

Folder `l36g7`: all three frozen hashes were right (in0 `e4f8db81...`, prop0 `5688ed80...`, notes `5459696e...`). A fresh agent wrote `out0.txt` (`1063939f...`) before it opened the draft; it had also read callers and callees in the exe by then. All 10 rows were accepted; two names and the text of three more rows were corrected in `l36g7/judged/`:
- 0xA48880: `DiagonalRoof_ctor`, small letter as in the other lists.
- 0xA4ACA0: `CeilingManager_SetupMessageDataForOutsideRoom`, not `_AddOutsideCeilingTiles`: a memory tag in the body has these words [verified]. The word underside for the level set is gone from the text, 0xA4A600 only looks a level up in a sorted set.
- 0xA47650: the place in the cell does not fit the cell size, see the facts below.
- 0xA47510: the slot is at offset 0x4.
- 0xA4A9E0: a part of level -1 also counts when 0xA8FB20 says so for level 0 [verified: disassembly]. The second reader had the bool the wrong way round: with it set, a part counts only when the tile above IS in a room, as the draft said [verified: disassembly, 0xA4AC23 on].
- Class word DiagonalRoof: from lane 27 (`DiagonalRoof_SetCorners`, slot 0x18 of the same table); the base class here is BaseRoofType. A derived constructor (0xBFAED0) has the tag Lot/RoofTypes/DiagonalHalfHipped [verified]. LotElevationGrid (0xA4B950) stays [inferred], its class was not found.

None of the 10 names (any case) and none of the 10 addresses with another judged name is on any of the 87 `fn-names` refs or master; the ranking and class lists hold the addresses [verified by script `l36g7/w/dupj.py`, 2026-12-25]. The second run of `addlane.py` changed nothing.

Folder `l36g6`: all three frozen hashes were right (in0 `ef84ea7e...`, prop0 `cba9d696...`, notes `8f441375...`). A fresh agent wrote `out0.txt` (`eb2e7ecc...`) before it opened the draft; it had also read callers and callees in the exe by then. All 8 rows were accepted, no name changed; the text of four rows was corrected in `l36g6/judged/`:
- 0x9D5C80: it goes on to the first featuredItem over elements with other names; only after that one it stops at another name [verified: disassembly].
- 0xA45050: that new bytes are 0 is now verified in the fill helper. 0x405410 passes the address of a zero byte, 0xB708E0 fills exactly the new bytes with it, both with and without a new buffer, and keeps the old ones. The lot renderer (0xAEA951) uses the function too and clears all bytes after it [verified: disassembly]. The class word BitGrid stays ours.
- 0xA45A00: 0xB99F70 (tag Lot/RoofManager/CreatingNewRoof) calls slot 0x24 at 0xB9A80B [verified: disassembly]; the word slope stays [inferred].
- 0xA47270: the diagonal is given by the sum of the two cell numbers. Corners and weights of all four triangles were checked and fit [verified: disassembly].
- For the merge: lane 27 calls 0xA45980, slot 0x18 of the same table, `Roof_SetCorners`; lane 25 and this lane use BaseRoofType.

None of the 8 names (any case) and none of the 8 addresses with another judged name is on any `fn-names` ref or master; the ranking lists and `auto-names.csv` can hold the addresses [verified by script `l36g6/w/dupj.py`, 2026-12-25]. The second run of `addlane.py` changed nothing.

Folder `l36g5`: both frozen hashes were right (prop0 `2fcad404...`, notes `806bb5c9...`). A fresh agent wrote `out0.txt` (`60018cf5...`) before it opened the draft; it had also read callers and callees in the exe by then. All 8 rows were accepted; one name got a small letter, the text of four rows was corrected in `l36g5/judged/`:
- Class word of 0x9CFE90, 0x9D0D00 and 0x9D15A0: kept. The constructor 0x9D08C0 (vtable 0x1051020, base SIGS/ByteBuffer) makes the object that 0x98E7B0 loads, merges with 0x9D13C0 and writes, so it is the class of lane 14 [verified: disassembly]. The game's own word in the memory tags is XMLSpreadSheet (XMLSpreadSheetDataInfo, XMLSpreadSheetNode). If the merge wants that word, change all five names together: these three, 0x9CF2C0 and 0x9D13C0.
- 0x9D0D00: the element names come from 0x9CF440 by resource type. 0x3C is Version, not an id; 0x4C is the name, such as BuffName, not the content [verified: disassembly].
- 0x9D1710: that 0xA0 is the room category is now verified: 0x9D3370 passes roomcategory as first value of 0xC9B5C0, which stores it there.
- 0x9D25A0: `StoreItemBuildBuyTags_ctor`, small letter as in the other lists.
- 0x9D2D20: 0x9F26E0 is a text search, so the moodlet names may stand anywhere in the tag name [verified: disassembly].

None of the 8 names (any case) is used on any of the 87 `fn-names` refs or master, and none of the 8 addresses has another name there; the ranking lists and the tag guesses in `auto-names.csv` hold some of the addresses [verified by script `l36g5/w/dup2.py`, 2026-12-25; it takes seconds, `dup.py` ran out of time]. The second run of `addlane.py` changed nothing.

Folder `l36g4`: both frozen hashes were right (prop0 `60835b1f...`, notes `4bc8f34e...`). A fresh agent wrote `out0.txt` before it opened the draft (`in0.txt` is `c2e9476e...`). All 11 rows were accepted, two names changed; the corrected text is in `l36g4/judged/`:
- 0x9CC040: `SimStorageManager_BeginSaveCustomSim`, not `_BeginSaveDownloadedSim`: the only caller is the script call SaveCustomSim (0x999380) [verified].
- 0x9CD9E0: `ResourceStream_CopyWithRemappedKeys`, not `RemapKeys_CopyStreamWithKeyTable`: RemapKeys is only the word of a memory tag; it works on a stream, like `PresetStream_RemapKeysInPlace` [verified].
- 0x9CF2C0: name kept, that the numbers are versions is now marked [inferred]. The class word is that of 0x9D13C0 in lane 14.
- 0x9CAE60: slot 0x40 of the packed file vtable 0xFB2600 is 0x4A85A0, PackedFile_DeleteRecord [verified].

None of the 11 names is in `docs/data` or `tools/ghidra/symbols` on any of the 87 `fn-names` refs or master (a known name was found by the same search) [verified by script, 2026-12-25]. The second run of `addlane.py` changed nothing.

Folder `l36g3`: both frozen hashes were right (prop0 `68c9c9f9...`, notes `9e542552...`). A fresh agent wrote `out0.txt` before it opened the draft. All 12 rows were accepted, no name changed; the text of two rows was corrected in `l36g3/judged/`:
- 0x9C9710: with the default config an unprotected package gets its thumbnails written out and also deleted, and its manifest is always written again; the draft said "or" [verified: disassembly; the defaults are from the drafter].
- 0x9CAA90: the direction is now verified. 0x7D8870 lists the keys of its second argument, the opened package, and hands them on with the first, the database at 0x108.

None of the 12 names is in a name list on any of the 87 local `fn-names` refs or master [verified by script, 2026-12-25].

Folder `l36g2c`: both frozen hashes were right (prop0 `ba05ab92...`, notes `3b88aa97...`). A fresh agent wrote `out0.txt` before it opened the draft. All 8 rows were accepted, two names changed; the corrected text is in `l36g2c/judged/`:
- 0x9BA120: `ManifestMetaData_ParsePropertyStream`, not `_ReadPropertyStream`: a memory tag in the body has the word ParseMetaDataPropertyStream [verified].
- 0x9C6120: `Sims3PackFile_WriteChallengeElements`, not `_WriteStoreXml`: 0x9C7A20 calls it only for pack types 0xC4FB4F1 and 0xC4FB4F9, whose root is Sims3ChallengePackage [verified: disassembly].
- 0x9C3D30: name kept. 0x104F34C is slot 0 of a vtable that 0x9C1B10 stores [verified]; the class word stays [inferred] from the tag. The text said six source objects, the code has seven [verified].

None of the 8 names is in a name list on any of the 86 local `fn-names` refs or master, for any address [verified by script, 2026-12-25]. The second run of `addlane.py` changed nothing.

Batch 36-2 part 2: both frozen hashes were right. A fresh agent wrote `out0.txt` before it opened the draft. All 11 rows were accepted, three names changed; the corrected text is in `l36g2b/judged/`:
- 0x9B9E90: `Manifest_AddPackageSourceKey`, not `Manifest_AddPackageDependency`. The second value is a resource key, not a package id: 0x9AEB70 takes its type from offset 8, 0x983E2A puts a type there [verified: disassembly].
- 0x9C4DF0: `SimExportCallbackHandler_ExportToPackage`, not `_OnThumbnailsDone`. It is in the interface at 0x10; the notifier gets the one at 0xC, slot 0 of which is 0x9C5250 [verified: constructor 0x9C4C80].
- 0x9C18D0: `PatternListUtils_RemapKeysInStream`, class word from the tags.

Batch 36-2 part 1: the frozen draft (sha256 `f7337e6562e7bfe8560eac945aede6ad06e3e04de40d5928d76f7c312c18e424`) was right before judging. A fresh agent wrote `out0.txt` before it opened the draft. All 12 draft names were kept, none rejected. The csv was made with `addlane.py 36 l36g2/judged`; two points of the text were changed there:
- 0x9B8250 also returns 1, with nothing written, when the writer does not open or the root element does not begin; the draft said 0 [verified: disassembly].
- 0x9B5E60 and 0x9B5EC0: the class word is now verified. The metadata reader 0x9BBDE0 and the copy 0x9BE840 use the same vector at 0x1CC [verified: disassembly].

Where the blind reader had other class words, the code showed the draft right: 0x9B5F20, 0x9B5F70 and 0x9B6050 work on the handler list (0x9888D0 passes the member at 0x7C, 0x9B5F70 hands it on to 0x9B51C0), not on the whole manifest; the 0x34 byte elements are package entries, not keys.

Batch 36-1:

The frozen draft (sha256 `21b60898d621c5f95d87b0d16c459a75f6b6b3eaf1a8079a358c3ed4087bce83`) was right before judging and is not edited. The corrected text is in `l36g1/judged/prop0.txt`; the csv was made with `addlane.py 36 l36g1/judged`.

One fresh agent was reader and judge: it read all 24 bodies in `in0.txt` before it opened the draft, but wrote `out0.txt` down after that. So `evidence_2` ("blind second namer") is that reading, not a third agent.

Five names were changed by the judge (the action of the draft was right, the class word was wrong). A second reader confirmed all five from the callers on 2026-12-25 [verified: disassembly]; nothing was changed:
- 0x9B16E0 and 0x9B1710: `InventoryStorageManager_`, not ContentManager. Both callers (0x99044D, 0x98CC90) pass the object at 0x660, made by 0x9B1D60 [verified].
- 0x9B1890: `InventoryStorageManager_ReadLeadingOffset`, not ContentResource. 0xAD6670 calls it on the same object [verified].
- 0x9B3FD0 and 0x9B4990: `ManifestMetaData_`, not Manifest. The offsets are those of the constructor 0x9B4D30, a part of the manifest at 0x150 [verified].

Folder `l36g18`: all three frozen hashes were right (in0 `5d1ee094...`, prop0 `b6269570...`, notes `8423f106...`). A fresh agent wrote `out0.txt` (`591945c4...`) and `leads0.txt` (`e1139e69...`) before it opened the draft; it had read callers and callees in the exe, the managed callers of the script calls, and the names and facts of this lane for 0xA5C590 to 0xA5E960 by then. It saw no proposed name early. No row is library code. All 4 rows were accepted, no name changed; one text got an addition in `l36g18/judged/`:
- 0xA5E9E0: same action (own reading SetWallSidePiece).
- 0xA5F690: same action (own reading CompositeTextureForKey). The own reading called the dword at 8 of the key the instance; the draft is right, it is the type: 0xA60FC0 tests the dwords at 0 and 4 as the instance [verified: disassembly].
- 0xA5F740: same action (own reading CompositeDiffuseAndSpecular). Added: the jobs have mask 1, the main thread.
- 0xA5F7D0: same name and action.

Folder `l36g19`: all three frozen hashes were right (in0 `da26bea7...`, prop0 `c4de0e23...`, notes `5d68236b...`). A fresh agent wrote `out0.txt` (`b7840cea...`) and `leads0.txt` (`976b8e69...`) before it opened the draft; it had read callers and callees in the exe and the managed callers of the script calls by then. It saw no proposed name of these rows early, but `ix.py` showed it the judged name of the neighbour 0xA5F7D0, so its own names follow that pattern and are not fully independent. No row is library code. All 3 rows were accepted, no name changed; two texts got an addition in `l36g19/judged/`:
- 0xA5F820: same action (own reading SetSourceModularRailing). Added: the missing null test in 0xAFFA40.
- 0xA5F870: same name and action.
- 0xA5F8C0: same name and action. Added: the object at 0xFC is a UserToolUndoableStairsDesignMode.
None of the 3 names is in a `fn-names` list or symbol file on any `fn-names` ref or master [verified by script, 2026-12-25].

Folder `l36g20`: all three frozen hashes were right (in0 `39434f41...`, prop0 `a2817831...`, notes `b687f76d...`). A fresh agent wrote `out0.txt` (`60a0c7aa...`) and `leads0.txt` (`1e95f6d2...`) before it opened the draft; it had read the callers in the exe with its own script and the enum eDesignModeType by then, and saw no proposed or judged name. No row is library code. All 3 rows were accepted, no name changed (own names: the same with `::`); two texts got an addition in `l36g20/judged/`:
- 0xA5FA10: same action. Added: 0xB12360 has no test for a loaded lot, the floor setter 0xA5FA80 has one.
- 0xA5FBA0: same name and action.
- 0xA5FC10: same action. Added: the script comes here only after 0xA63420 found a foundation at the same point.
None of the 3 names is in a `fn-names` list or symbol file on any other `fn-names` ref or master [verified by script, 2026-12-25].

Folder `l36g21`: all four frozen hashes were right (in0 `30750d13...`, prop0 `620171b5...`, notes `d9d19df3...`, skipped `2ce3e09e...`). A fresh agent wrote `out0.txt` (`f55ed3cd...`) from `in0.txt` alone, before it opened the draft or looked at the exe. No row is library code. All 3 rows were accepted, no name and no text changed:
- 0xA5FDB0: same action (own reading ApplyFloorAt). SetFloorValues stays, it is the allocation tag.
- 0xA60730: same action (own reading PickTargetByKind). The object holds the place whose design is swapped; SetSource stays, it is the word of the script call. The order of the jump table 0xA607B4 is that of the text [verified: exe data], and the types are those of `eDesignModeType.cs` [verified: decompiled C#].
- 0xA60AF0: same action (own reading OnRequestDone, which did not know the maker of the job). The word floor holds: 0xA61AE0 stores 0xA60D00 in the job at 0xA62443, in the branch for the byte at 0x41 [verified: disassembly].
- 0xA60700 stays left out: step of a library hash table iterator, not in the blind input.
None of the 3 names is in a `fn-names` list on any other `fn-names` ref or master [searched with `git grep`, 2026-12-25].

Folder `l36g22`: all three frozen hashes were right (in0 `e22b26d2...`, prop0 `84604a91...`, notes `fcbd5eaa...`). A fresh agent wrote `out0.txt` (`d9c71d5a...`) from `in0.txt` alone, before it opened the draft or looked at the exe. No row is library code. All 3 rows were accepted, no name changed; the text of one row was corrected in `l36g22/judged/`:
- 0xA60B30, 0xA60B70: same action (own reading OnLoadDone_PrepareTextures, with the sizes). The words wall and floor edge hold: 0xA61AE0 stores 0xA60CD0 at 0xA620DB in the branch for the byte at 0x40, and 0xA60D30 at 0xA6278B in the branch for the byte at 0x47 [verified: disassembly].
- 0xA60BB0: the own reading (SetTargetObjectByKey) had the component stored at 0x1C. Read again: 0xA60BED puts the object in the stack slot that 0xA60C26 hands to 0x873360, so the object is stored and the component is only a test, as in the draft [verified: disassembly]. Text corrected: the dwords at 8 and 0xC are the object id, because the lookup 0x939100 compares them with it [verified: disassembly]. The mask as that of the model component stays [inferred], from docs/45.
None of the 3 names is in a name list, symbol file or handoff on any other `fn-names` ref or master, and no list there names one of the 3 addresses [verified by script, 97 refs, 2026-12-25].

Folder `l36g23`: all three frozen hashes were right (in0 `41e94b67...`, prop0 `d6a7718a...`, notes `721f07ba...`). A fresh agent wrote `out0.txt` (`6b56999a...`) from `in0.txt` alone, before it opened the draft or looked at the exe. No row is library code. All 3 rows were accepted, no name changed; the text of one row was corrected in `l36g23/judged/`:
- 0xA60D60: same action (own reading LoadExistingCompositorFromMemory). SetNewPattern stays, the only caller 0x785F00 is that script call [verified: script binding table].
- 0xA60FC0: same name and action.
- 0xA613C0: same action (own reading StartMaterialSwap, which did not know that 0x6DB6E0 makes a clone). The two hashes are the FNV-1 hashes of diffusemap and specularmap [verified: computed]. Text corrected: no EA script reads the flag at 0x94 for an object.
None of the 3 names is in a name list or symbol file on any other `fn-names` ref or master as the name of a function [verified by script, 90 refs, 2026-12-25].

Folder `l36g24`: all three frozen hashes were right (in0 `a68b011f...`, prop0 `18b39cf2...`, notes `fa61d00d...`). A fresh agent wrote `out0.txt` (`62972a1c...`) before it opened the draft; it read the exe with its own disassembler and the setters, jobs and script callers. The row was accepted, the blind name was the same word for word:
- 0xA61AE0 `DesignModeSwap_StartMaterialBuild`: the only caller 0x785FD0 (call 0x78601E) is the entry for World_DesignModeSwap_StartMaterialBuildImpl in the script table (0x1162B98); the text goes to 0xC8 and into a resource whose fields are tagged CAS/DesignModePresetResource (0x5BF292); job functions set at 0xA61D3B, 0xA620DB, 0xA62443, 0xA6278B. One text correction in `l36g24/judged/`: byte 0x41 stands for floor or ceiling, byte 0x42 tells which (0xA60743, 0xA60793, 0xA5FB7C). The blind text said "cancel" for 0x59A500; it waits, the draft was right.

Folder `l36g26` (0xA62DD0 to 0xA631B0, 3 rows, included in the 182): all three frozen hashes were right (in0 `00af4efc...`, prop0 `2a85830e...`, notes `b57c7f4d...`). A fresh agent wrote `out0.txt` (`3f6bfeaa...`) before it opened the draft; it read the exe with its own disassembler, callers and callees, memory tags and the managed enum eDesignModeType. No row is library code. All 3 rows were accepted, no name changed; the text of one row got an addition in `l36g26/judged/`:
- 0xA62DD0: same action (own reading DesignMode_GetHalfWallTopPresetXml). Deciding: 0xA62EAA, 0xA62EB6 (0xB4C620, tables 0xA0 and 0x9C, tags HalfWallTopLayer 0xB48ADF and HalfWallTopPatternInfoMap 0xB48EBA), 0xA62EC7; caller 0xA6384D, asked at 0xD08EF0 after the style test 0xD08E63 [verified: disassembly].
- 0xA62EE0: same action (own reading DesignMode_GetObjectPresetXml). Deciding: 0xA62F0C, 0xA62F53, 0xA62F70, 0xA63029, 0xA63041 [verified: disassembly]. Added: the write slot of the component writes the preset at 0x48.
- 0xA631B0: same action (own reading DesignMode_FindWallPresetAtPoint). Deciding: jump table 0xA63EB8 (slot of type 3, wall), 0xA631EB, 0xA6320C, 0xA63212, 0xA63244, 0xA63250, 0xA63277 [verified: disassembly]. Open: that the order of the ends from 0xB12360 gives the side at the point is still [inferred].
None of the 3 names is in a `fn-names` list on any `fn-names` ref or master, and no list there names one of the 3 addresses [searched with `git grep`, 90 refs, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g25` (0xA62B70 to 0xA62CC0, 3 rows, included in the 179): all three frozen hashes were right (in0 `4dde0f12...`, prop0 `ad70b076...`, notes `ffc9ae0f...`). A fresh agent wrote `out0.txt` (`8cb49581...`) before it opened the draft; it read the exe with its own disassembler, the callers and callees, and names of merged lists, no name of these rows. No row is library code. All 3 rows were accepted, no name changed; the text of one row got an addition in `l36g25/judged/`:
- 0xA62B70: same action (own reading DesignMode_GetFloorTilePresetXml). Deciding: 0xA62B96 (0x290, tag Lot/FloorManager, 0xAC9B27 and 0xAC9B4B), 0xA62BA7, 0xA62BB8.
- 0xA62BD0: same action (own reading DesignMode_GetWallSidePresetXml). Deciding: 0xA62C75, 0xA62C7E, 0xA62C8A, 0xA62C91 (the frozen `out0.txt` gives the first two as 0xA62C78 and 0xA62C81, wrong). Added: the second way reads the layer with the tag Lot/PartitionManager/PlatformWallLayer (0xB48AAA, 0xB48AC8, 0xB4B5B6).
- 0xA62CC0: same action (own reading DesignMode_GetFencePresetXml). Deciding: 0xA62D9A and 0xA62DA6; the word fence comes from the test 0xC5BD30 before the call 0xD0908D, which looks for the catalog type 0x0418FE2A (0xC5BD5C).
- For the next draft: 0xA62DD0 uses 0xB4C620, which reads the layer at 0xA0 with the tag Lot/PartitionManager/HalfWallTopLayer (0xB48ADF, 0xB48AF9) [verified: disassembly].
None of the 3 names is in a `fn-names` list on any `fn-names` ref or master [searched with `git grep`, 90 refs, 2026-12-25].

Folder `l36g27` (0xA632C0 to 0xA65600, 3 rows, included in the 185): all three frozen hashes were right (in0 `067d1ccc...`, prop0 `b78cd5f0...`, notes `2529415a...`). A fresh agent wrote `out0.txt` (`0a8a2cb1...`) before it opened the draft; it read the exe with its own disassembler, callers and callees, tags and the managed enum eDesignModeType. Not fully blind: before that it had printed the first two rows of `l36g26/blind/out0.txt` (0xA62DD0, 0xA62EE0) while looking up the format, and headings of this file; no text about the 3 rows was seen. No row is library code. All 3 rows were accepted, no name changed; the text of one row was corrected in `l36g27/judged/`:
- 0xA632C0: same action (own reading DesignMode_GetFencePresetAtPoint). Deciding: jump table 0xA63EB8 (slot of type 4, fence), 0xA632F8, 0xA6334C, 0xA63375, 0xA6339E, 0xA633F0 [verified: disassembly]. That 0xC5BD00 is the test for a half wall style stays [inferred].
- 0xA63420: same action (own reading DesignMode_GetStiltedFoundationPresetAtPoint). Deciding: jump table 0xA63EB8 (slot of type 9), 0xA6345D, 0xA634B5 (tag Lot/StiltedFoundation/StiltPartitionData in 0xC20020), 0xA634C6, 0xA634FE [verified: disassembly].
- 0xA65600: same action (own reading CheckWallAgainstBuildingRestrictions). Deciding: 0xA65611, 0xA65643, 0xA6568A, 0xA656C9, 0xA656D4; callers 0xD47DAE and 0xD48389 pass the bytes from the style [verified: disassembly]. ForStyle stays: it tells the row from 0xA65720 and both bytes describe the style, also where the design tool passes constants. Text corrected: a side without a room is not enough, a side must also have its room in the set at 0x1B4 (0xB0C376 to 0xB0C398, tests 0xB0C478 to 0xB0C4CC). Added: the script call that sets the switch, and the name table 0x1182F60 for the kinds.
- For the merge: in 0xB0C3C0 the third argument is used (0xB0C460, one direction only), the fourth goes to 0xB0C330 (0xB0C42D) and the fifth is read at 0xB0C478 [verified: disassembly]. The sealed notes say that the text of lane 18 looks shifted by one; that text was not compared.
None of the 3 names is in a `fn-names` list on any `fn-names` ref or master, and no list there names one of the 3 addresses [searched with `git grep`, 91 refs, 2026-12-25]. `addlane.py` ran again after the last text correction, the row count stayed 185.

Folder `l36g43` (0xA6C5D0, 0xA6D980, 2 rows, included in the 227): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`57c3b1c1...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the two addresses and the folder; no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6C5D0: same action (own reading FenceManager_RemoveFenceEdge). Corrected in `prop0.txt`: that message 0x876E2ED carries new design keys is now verified (0xB4D2E0), not inferred.
- 0xA6D980: same action (own reading FenceManager_OnTerrainVertexHeightChanged). Corrected in `prop0.txt`: 0xA6D040 goes over 8 neighbour corners, diagonals too, not over four edges [verified: exe data at 0x1060DC8 and 0x1060DE8].

Folder `l36g42` (0xA6C060, 0xA6C360, 2 rows, included in the 225): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`28404368...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the two addresses, the folder, and a hint that the `l36g41` text on the tables could be wrong; no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6C060: same action (own reading FenceManager_RemovePostAt).
- 0xA6C360: same action (own reading FenceManager_SetSegmentInstanceFlag, with highlight as a guess). SetRailHighlight stays: the message 0x5C94E18 is made by 0xCDCD50, which holds the tag SetHighlightStateForFencesMsgData, and 0xD3C970 and 0xD07F40 send it [verified: disassembly, exe data].
Neither name is on another `fn-names` ref or master [searched with `git grep`, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g41` (0xA6B830, 0xA6BDD0, 2 rows, included in the 223): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`0cdc6374...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the two addresses and the folder, no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6B830: same action (own reading FenceRenderer_HasFenceOnEdge). HasRail stays: posts are in the same table, but only edge keys have bit 31 set, so the search does not find a post (corrected in `l36g42`; the first text said that posts have their own table). One sentence on 0xA71270 was added in `prop0.txt`.
- 0xA6BDD0: same action (own reading FenceRenderer_RemoveFenceOnEdge). RemoveRail stays, it fits the tag AddRailSceneModel of the counterpart.
Neither name is on another `fn-names` ref or master [searched with `git grep`, 90 refs, 2026-12-25]. Those refs have an unverified placeholder for 0xA6BDD0, `LotRenderer_FenceRenderManager_RailLevels__h18`; the new name replaces it at the merge. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g40` (0xA69AB0, 0xA6AB30, 0xA6ACE0, 3 rows, included in the 221): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`9547187c...`) before it opened the draft, from `blind/` and the exe only; no draft name was seen. No row is library code. All 3 were accepted:
- 0xA69AB0: same action, name unchanged (own reading GetPostWorldPosAndDir).
- 0xA6AB30: name changed from SetRenderFlag800000 to SetDrawDistanceClass. The draft had not read the reader of the bit; 0x6FCC50 picks the draw distance by it [verified: disassembly].
- 0xA6ACE0: same action, name unchanged (own reading UpdateLevelVisibility).

Folder `l36g39` (0xA69790, 1 row, included in the 218): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`56a15949...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`. No draft name was seen. The row is not library code. It was accepted, the name did not change; the text was corrected in `prop0.txt` (the frozen text is in `prop0-frozen.txt`):
- 0xA69790: same action (own reading FenceLayer_ComputeEdgeWorldStartAndDir, medium), apart from the height part of the second vector. The draft said that it is 0 and that the direction is flat. The code copies the full difference to another register (0xA69A1E) before it sets y to 0 in the copy for the length (0xA69A26), and scales the full difference (0xA69A9F), so the slope is kept [verified: disassembly].
The name is not on another local `fn-names` ref or master [verified by git grep, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g38` (0xA695A0 to 0xA696F0, 3 rows, included in the 217): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`4119486d...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`, plus an inline read of the message table and the constant 0.5 in the exe. Not blind: the title of the last commit, with the three addresses, was in its start text; no draft name was seen. No row is library code. All 3 rows were accepted, no name changed; the text of all three was added to in `prop0.txt` (the frozen text is in `prop0-frozen.txt`):
- 0xA695A0: same action (own reading LotFenceRenderer_Init). Added: the byte at 0xE is a lock on the wall view mode, set at 0xAE21DC and cleared at 0xAE2191 and 0xAE62B9 [verified: disassembly]. The notes had found no writer besides the constructor, because they searched the class only.
- 0xA69680: same name and action, apart from the class word (own reading LotFenceRenderer_SetActiveLot). Added: the wall manager acts the same way.
- 0xA696F0: same action (own reading LotFenceRenderer_GetRoomIdAtSegmentMidpoint). GetRailRoomId stays. Added: how the number is found, and -1 outside the grid.
The class word holds: the constructor 0xA6E770 has the tag LotRenderer/FenceRenderManager. None of the 3 names and none of the 3 addresses as a list row is in `docs/data` on the 91 local and fetched `fn-names` and master refs before the commit [searched with `git grep`, 2026-12-25; `docs/handoff` was not searched]. `addlane.py` ran twice and added 3 rows; the second run changed nothing.

Folder `l36g37` (0xA69470 to 0xA694F0, 3 rows, included in the 214): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`6fbbe5ed...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`, plus two inline searches with the functions of `find.py`. No draft name was seen. No row is library code. All 3 rows were accepted, no name changed; the text of one row was corrected in `prop0.txt` (the frozen text is in `prop0-frozen.txt`):
- 0xA69470: same action (own reading WallBatchModelRef_Ctor). The class word Fence holds: the caller 0xA6C6F0 makes the object with the tag LotRenderer/FenceRenderManager/AddRailSceneModel [verified: exe data].
- 0xA694B0: same action (own reading Lot_IsTileInBounds, wrong class). LotRenderer holds: 0xAEAD44 to 0xAEAD4D passes the lot renderer to 0xA83480, which stores it at 4 [verified: disassembly].
- 0xA694F0: same action (own reading TileEdge_PackDirectedKey). The first tile is in the high half. The text said that the callers take the map of the level first; most make the key first and then look it up in that map [verified: disassembly].
None of the 3 names is on a local or fetched `fn-names` ref or master before the commit [searched with `git grep` in `docs/data` and `docs/handoff`, 2026-12-25]. `addlane.py` ran twice and added 3 rows; the second run changed nothing.

Folder `l36g36` (0xA68D20 and 0xA691F0, 2 rows, included in the 214): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`4db3e44a...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`. No draft name was seen. No row is library code. Both rows were accepted, no name changed; the text of both rows was corrected in `l36g36/prop0.txt` (frozen copy: `prop0-frozen.txt`):
- 0xA68D20: same action (own reading PointPostTable_Load). Deciding: 0xA68D56 to 0xA68D7A (type, open for reading), 0xA68DE0 to 0xA68E50 (level, x, y), 0xA68E53 with 0xA68E8A, 0xA68E9D and 0xA68EE5 (versions). Added: the failure stays in the good flag of the stream object, so the caller 0xB536D0 does pass it on at its end (0xB53CDD) [verified: disassembly].
- 0xA691F0: same action (own reading TileEdge_SwapEndpoints). Corrected: "under the cursor" is taken out of the text for 0xCCFEB0, it was not proven. The limit at 0xF98964 is 0.0 [verified: exe data].
The class words were not proven again: FencePostLayer rests on the pointer at 0x8C of the partition manager (0xB53B33) [verified: disassembly] and the tag from `l36g33`; TilePair follows 0xA55520 and stays [inferred]. The left out rows 0xA692E0 and 0xA69330 were not read by the judge. Neither name is on another local or fetched `fn-names` ref or master [exact search with `git grep`, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g35` (0xA68AA0 to 0xA68C90, 3 rows, included in the 214): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`15402e43...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`. No draft name was seen; the brief had named the three addresses, this file and the next start address. No row is library code. The actions agreed in all 3 rows. All 3 rows were accepted, no name changed, one text was corrected in `l36g35/prop0.txt` (frozen copy: `prop0-frozen.txt`):
- 0xA68AA0: same action (own reading PostMap_SetMaterials). The draft called the triple the second argument of 0xB4D2E0 and 0xB4F750; it is the first stack argument of both, the edge is the second (pushes at 0xD1F29D and 0xD1F2AE, reads at 0xB4D2F8 and 0xB4D38D) [verified: disassembly].
- 0xA68BF0: same action (own reading PostMap_AddWithMaterials). Text unchanged.
- 0xA68C90: same action (own reading PostMap_AddWithMaterialId). Text unchanged.
The class word was not checked again: it rests on the tag found for 0xA68710 (folder `l36g33`) and on the pointer at 0x8C that all callers pass [verified: disassembly]. None of the 3 names is on another local or fetched `fn-names` ref or master [every distinct file version in `docs/data`, `docs/handoff` and `tools/ghidra` on 95 refs, 2026-12-25; `l36g35/w/refgrep.py` must run in the worktree root, in `game-copy/names2` it finds no files]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g34` (0xA68830 to 0xA68A20, 3 rows, included in the 214): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`038efe4d...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`. No draft name was seen; the brief had named the three addresses, this file and the next start address. No row is library code. The actions agreed in all 3 rows. All 3 rows were accepted, no name changed, two texts were corrected in `l36g34/prop0.txt` (frozen copy: `prop0-frozen.txt`):
- 0xA68830: same action (own reading FencePostMap_GetPatternsOrDefault). The draft left out that key id 0 gives the default triple inside the key map (at 0x40), not the global one (0xA68190) [verified: disassembly]. How long the answer holds is now more exact: adding a triple does not move the nodes (0xA68090, 0xA67E70) [verified: disassembly].
- 0xA68880: same action (own reading FencePostMap_TryGetPost). Added that id 0 counts as known, so the answer is then 1 with the default triple (0xA68190), and that 0xB48690 calls it only when its caller wants the triple [verified: disassembly].
- 0xA68A20: same action (own reading PatternSetTable_AddRef). Text unchanged.
None of the 3 names is on another local or fetched `fn-names` ref or master [every distinct file version in `docs/data`, `docs/handoff` and `tools/ghidra` on 95 refs, `l36g34/w/refgrep.py`, 2026-12-25]; one Ghidra list has a placeholder for 0xA68880, marked unverified. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g33` (0xA686A0 to 0xA68760, 3 rows, included in the 214): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`e1091e1e...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`. No draft name was seen; the brief had named the three addresses and this file. No row is library code. The actions agreed in all 3 rows; the class word did not (own reading WallPointPostMap). FencePostLayer is right: 0xB48CD0 allocates the object with the tag Lot/PartitionManager/FencePostLayer (0x106CBA4) and stores it at 0x8C [verified: disassembly and exe data]. All 3 rows were accepted, no name changed, one text was corrected in `l36g33/prop0.txt` (frozen copy: `prop0-frozen.txt`):
- 0xA686A0: same action. The message after a removal is sent only when the byte at 0x74 of the object at 0xC of the partition manager is set (0xB4AD50, 0xB4ADA0) [verified: disassembly]; the draft left that out. The open point about key id 0 is answered in the facts below.
- 0xA68710: same action (own reading Contains).
- 0xA68760: same action (own reading GetPoints). The two callers 0xA705C0 and 0xA71460 do belong to the fence renderer (tag LotRenderer/FenceRenderManager/postArray in both) [verified: exe data].
None of the 3 names is on another local or fetched `fn-names` ref or master [searched with `git grep` in `docs/data`, `docs/handoff` and `tools/ghidra`, 2026-12-25].

Folder `l36g32` (0xA67B50 to 0xA684C0, 3 rows, included in the 200): `sums.txt` and all seven files in it had the right hashes. A fresh agent wrote `out0.txt` (`ba804a88...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py`, `blind/find.py` and two short scripts of its own that print hex only. No draft name was seen; the brief had named the three addresses and this file. No row is library code. The actions agreed in all 3 rows. All 3 rows were accepted, one name and three texts were corrected in `l36g32/prop0.txt` (frozen copy: `prop0-frozen.txt`):
- 0xA67B50: same action (own reading FencePostMap_ShutdownFreePatternTable). The class word is right: tag Lot/PartitionManager/FencePostLayer (0x106CBA4) at the allocation in 0xB48CD0. Corrected: 0xA67A50 is now read, it allocates 0x88 bytes, runs the constructor 0xB16170 and stores the object at 0x18 [verified: disassembly].
- 0xA67FE0: same action (own reading FencePostMap_Clear). Added: the default key at 0x40 stays too, and the vector at 0x74 is the list of keys that may not be deleted [verified: disassembly and exe data].
- 0xA684C0: same action (own reading PatternTable_ReleasePattern). Name changed from FencePostResourceKeyMap_ReleaseKey to ModelResourceKeyMap_ReleaseKey: the constructor 0xB16170 tags the parts Lot/ModelResourceKeyMap/Map, InverseMap and NonDeletablekeys (0x106AC58, 0x106AC34, 0x106AC08) [verified: exe data]. FencePostResourceKeyMap is only the tag of the one allocation in 0xA67A50. Deciding: the jumps 0xA684EA and 0xA68501 both skip the write of the byte at 0x70 [verified: disassembly].
- 0xA67D30 and 0xA682D0 stay left out: find in a range and erase from a vector [verified: disassembly].
None of the 3 names is in `docs` or `tools/ghidra` of any `fn-names` ref, master or main, and no name list there names one of the 3 addresses [searched all 97 refs by script, 2026-12-25]. Lane 26 uses the same class word: 0xB16110 is ModelResourceKeyMap_AddNonDeletableKey and 0xB16170 is ModelResourceKeyMap_ctor. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g31` (0xA66490 to 0xA677A0, 3 rows, included in the 197): `sums.txt` and all seven files in it had the right hashes. A fresh agent wrote `out0.txt` (`3a961191...`) before it opened the draft; before that it used only `blind/in0.txt`, `blind/plain.py` and `blind/find.py`. No draft name was seen. No row is library code. The actions agreed in all 3 rows, the class word in none: the blind reader took the class for WallLODCreator, from the camera tag LotRenderer/WallLODCreator/WallRenderCamera in `in0.txt`. Fence is right: the vtable 0x1060CC4 holds the three functions in slots 6, 5 and 3 and is written by the constructor 0xA673C0, whose only call (0xADF888) follows an allocation with the tag Lot/LODCreationManager/FenceLODCreator (0x1068610) [verified: disassembly and exe data]. All 3 rows were accepted, no name and no text changed:
- 0xA66490: same action (own reading WallLODCreator_BuildWallQuadMesh). The order of the corners in the four triangles was followed again: 0 1 2, 0 2 3, then 0 2 1, 0 3 2 with the opposite normal. 0xADE7C7 calls slot 6 [verified: disassembly].
- 0xA66910: same action (own reading WallLODCreator_RenderPatternsToAtlas). Deciding: the constants 4.5, 5.5, 5, 1/3 and 0.1, the default entry 0 (0xA66CEE), the call of slot 5 at 0xADFD8B [verified: disassembly and exe data]. That the camera is a parallel one stays [inferred].
- 0xA677A0: same action (own reading WallLODCreator_CollectWallsByPattern). The blind reader took the byte at 0x50 of an entry for a flag of an outside wall; 0xA6B830 answers whether one of the two directions of the edge is in the hash map of the fence render manager, as the draft says: the search is [verified: disassembly], the meaning of the map stays [inferred]. Slot 3 is called at 0xADFE91, 0xADFEAF and 0xADFECD [verified: disassembly].
- 0xA671D0, 0xA67240, 0xA672A0 and 0xA676E0 stay left out. 0xA67240 (append of an element of 0x60 bytes) and 0xA676E0 (find or insert in the map) were read again [verified: disassembly]; the other two were not.
None of the 3 names is in `docs` or `tools/ghidra` of any `fn-names` ref or master, and no name list there names one of the 3 addresses [searched with `git grep`, 91 refs, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g30` (0xA66110 to 0xA66460, 3 rows, included in the 194): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`6c109f02...`) before it opened the draft; before that it used only `blind/plain.py` and `blind/find.py`. No draft name was seen. No row is library code. All 3 rows were accepted, no name and no text changed:
- 0xA66110: same action (own reading CheckObjectOutsideEditableRooms, which did not see that the object is a roof). Roof is right: the roof constructor 0xBFAED0 takes the manager from 0x2AC of the lot, and the caller goes on with the tag UserTool/UserToolSledgeHammer/InitSelectedItemSet/roofIDs (0xD17B9E). Kind 7 is OutsideOfCurrentLotEditZone. Deciding: 0xA66159, 0xA6616B, 0xA66176, 0xA66199 [verified: disassembly and exe data].
- 0xA66320: same action (own reading TileEdge_SetFromGraphEdge). The start is the point at 8 of the edge, the end comes from 0xC37520 [verified: disassembly]. The class word stays [inferred]. That the second graph of 0xB49500 (0x68) holds the fences was not checked again.
- 0xA66460: same name apart from the class word, same action. Three calls (0xB08776, 0xC4913A, 0xC493B1) [verified: disassembly].
- 0xA661F0 and 0xA663F0 stay left out as library vector templates, as the draft says; both bodies only copy elements of 0x60 bytes [verified: disassembly].
None of the 3 names is in the name lists, `tools/ghidra/symbols` or the handoffs of any `fn-names` ref or master [searched with `git grep`, 91 refs, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g29` (0xA65EB0 to 0xA66010, 3 rows, included in the 191): `sums.txt` and all five files in it had the right hashes. A fresh agent wrote `out0.txt` (`85310610...`) before it opened the draft; before that it read bodies with `blind/plain.py` and hex only lists of callers and field writers made by its own scripts. No draft name was seen; the only text seen was a stray string note in `in0.txt` at 0x9357AA, which has no link to the rows. No row is library code. All 3 rows were accepted, no name changed; the text of one row was corrected in `l36g29/prop0.txt` (frozen copy: `prop0-frozen.txt`):
- 0xA65EB0: same action (own reading LotEditLimit_AnyTileBlocked). Corrected: the vector at 0xD0 of the placement record is now read. 0xB463F0 fills it (call 0xB465C6 to 0xAD27B0) with the tile parts that meet a footprint polygon of the object [verified: disassembly].
- 0xA65F60: same action (own reading LotEditLimit_IsObjectBlockedOnLot). Deciding: 0xA65F94, 0xA65FEA; in 0xD08310 (0xD089FA) and 0xD08BA0 (0xD08D22) a refused object is dropped as the target [verified: disassembly].
- 0xA66010: same action (own reading LotEditLimit_IsObjectBlockedOnOwnLot). Deciding: 0xA6602D to 0xA6603E, and 0xA66051 with 0 as the lot. Kinds 0x4A, 0x4B and 0x63 are right in the name table 0x1182F60 [verified: exe data].
None of the 3 names is in `docs/data` or `tools/ghidra` of any `fn-names` ref or master, and no name list there names one of the 3 addresses [searched with `git grep`, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g28` (0xA658D0 to 0xA65E50, 3 rows, included in the 188): all three frozen hashes were right (in0 `12b15621...`, prop0 `d4bb5c32...`, notes `8b42d078...`). A fresh agent wrote `out0.txt` (`060374be...`) before it opened the draft; it read the exe with its own disassembler, without names. Fully blind. No row is library code. All 3 rows were accepted, no name changed; the text of two rows was added to in `l36g28/judged/`:
- 0xA658D0: same action (own reading BuildRestrict_CheckObjectPlacement). Deciding: 0xA658E1, 0xA658FB, 0xA6591A, 0xA6596B, 0xA659B7, 0xA659C2, 0xA659D5 to 0xA659EE (yes gives kind 7, no gives 8); caller 0xB434D3 for the order of the arguments [verified: disassembly].
- 0xA65B20: same action (own reading BuildRestrict_CheckTileNoBuildingLot, which did not see the removal). Deciding: 0xA65B4E, 0xA65B75, 0xA65B92, 0xA65B9B, 0xA65BB8. Removal: 0xCB2070 adds kind 0x9A, FloorPatternRemovalBlockedByFloorFeature (call 0xCB2181), and kind 0x95, FloorPatternRequiredByObject; the sledge hammer calls it at 0xD17854 [verified: disassembly and exe data]. Added: the meaning of bit 0x10 (0xC05442 to 0xC05450) and that placing (0xCB1512) uses the test without kind 5.
- 0xA65E50: action the same, but the blind reader took the record for a wall (BuildRestrict_CheckWallById). Stairs is right: 0xCB89B0 uses the tag UserTool/ModularStairs (0xCB89F2) for this lookup and 0xB19730 and 0xB19831 carry Lot/ModularStairs/Manager [verified: disassembly]. Added: what an odd direction gives.
None of the 3 names is in the docs of any `fn-names` ref or master, and no name list there names one of the 3 addresses [searched with `git grep`, 89 refs, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g44` (0xA6D9E0, 0xA6DB40, 2 rows, included in the 229): `sums.txt` and all files in it had the right hashes. A fresh agent wrote `out0.txt` (`58d01f0b...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the two addresses and the folder; no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6D9E0: same action (own reading FenceRender_AddSegment). Corrected in `prop0.txt`: 0xA71460 takes edges that pass 0xC5BD30 or 0xC5BD00, and stores the style first, as 0xA6E8D0 does.
- 0xA6DB40: same action (own reading FenceRender_ReplacePost). Corrected in `prop0.txt`: 0xD1F2D0 sends message 0xB12F8CC1 too; 0xB4D150 sends it also for an unchanged post; the two points of 0x4641D83 are the ends of one edge, now verified (0xB4A010).
- Csv row 0xA6C060 (`l36g42`) corrected: the key at 0x11EB8C0 is the empty key, not the default one.
No `fn-names` list on any `fn-names` ref or master has one of the 2 names or addresses; the symbol file there has only a placeholder for 0xA6D9E0 [searched with `git grep`, 91 refs, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g45` (0xA6DBA0, 0xA6DD10, 2 rows, included in the 231): all files had the right hashes. A fresh agent wrote `out0.txt` (`62bf5089...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the two addresses and the folder; no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6DBA0: same action (own reading FenceManager_UpdateSegmentRoomAndFlag). Corrected in `prop0.txt`: the 6 bytes are two grid points, not tiles; 0xA705C0 does not take all edges of the lot, it leaves out edges below level 0 and edges in some rooms; the new rail gets the direction of the caller.
- 0xA6DD10: same action (own reading FenceManager_UpdatePostRoomAndFlag). Corrected in `prop0.txt`: 0xA705C0 takes the points from 0xB48680 with the same two tests; the new post gets the room of its own point, not the number of the caller.
No `fn-names` list on any `fn-names` ref or master has one of the 2 names or addresses; the symbol file there has only a placeholder for each address [searched with `git grep`, 91 refs, 2026-12-25]. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g46` (0xA6E8D0, 0xA6E960, 2 rows, included in the 233): all files had the right hashes. A fresh agent wrote `out0.txt` (`b0d574f2...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the two addresses and the folder; no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6E8D0: same action (own reading FenceModelManager_SetEdgeFence). Corrected in `prop0.txt`: the 6 bytes are two grid points, not tiles; no rail is added when the edge has one; 0xA6C5D0 works only for a style that passes 0xC5BD30.
- 0xA6E960: same action (own reading FenceModelManager_ClearAllModels).
- 0xA6DEB0 and 0xA6DF50 stay left out: push at the front and pop at the back of the deque of level records, ecx is the deque and not the manager, one caller 0xA71270 [verified: disassembly].
No `fn-names-*.csv` on any `fn-names` ref or master has one of the 2 names or addresses [searched with `git grep`, 97 refs, 2026-12-25]. The symbol files were not searched. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g47` (0xA6EA00, 0xA71680, 2 rows, included in the 237): all files had the right hashes. A fresh agent wrote `out0.txt` (`637a9d5f...`) before it opened the draft, from `blind/` and the exe only. Not blind: the task text gave the folder; no draft name was seen. No row is library code. Both were accepted, no name changed:
- 0xA6EA00: same action (own reading FenceManager_ApplyLotMessage). Corrected in `prop0.txt`: when the handler runs the list, and that the three senders of 0x876E2ED send the style that the edge has already.
- 0xA71680: same action (own reading FenceBatchMesh_SetAlpha). The class word of the draft holds: the constructor 0xA72340 has the tags `Scratch/FenceSnowRenderer`, which the blind listing leaves out.
No `docs/data/fn-names*.csv` on any `fn-names` ref or master has one of the 2 names or addresses [searched with `git grep`, 91 refs, 2026-12-25]. The symbol files and other docs were not searched. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g48` (0xA716F0, 0xA71770, 2 rows, included in the 239): all files had the right hashes. A fresh agent wrote `blind/out0.txt` (`a2163e37...`) before it opened the draft, with only the files and scripts in `blind/`. Not blind: the task text gave the folder; no draft name was seen. The write of `out0.txt` went out in one message with a last look-up by the blind scripts, not alone as the task asked; nothing closed was open. No row is library code. Both were accepted, no name or text changed:
- 0xA716F0: same action (own reading LevelMeshNode_AddToLevelScene). The class word stays inferred: two snow classes share the function.
- 0xA71770: same action (own reading ArePointsCollinear2D). The word FenceSnow comes from the only caller chain.
No `docs/data/fn-names*.csv` on any `fn-names` ref or master has one of the 2 names or addresses [searched with `git grep`, 91 refs, 2026-12-25]. The symbol files and other docs were not searched. `addlane.py` ran twice, the second run changed nothing.

Folder `l36g49` (0xA71850, 0xA71920, 2 rows, included in the 239): all files had the right hashes. A fresh agent wrote `blind/out0.txt` (`93ae18a7...`), alone in its message, before it opened the draft. Not blind: the task text gave the folder and the next start address, and the session start showed the last five commit titles of the main checkout; no draft name was seen. Before the freeze it also read four float constants of the exe by a one-line script that loads `blind/find.py`; no name was printed. No row is library code. Both were accepted, no name changed (`verdict.txt` `6751fca0...`):
- 0xA71850: same action (own reading NudgeCollinearPointsInPolygonRange). In the text, outer outline and holes went from inferred to supported by the tags in 0xA75BB0.
- 0xA71920: same action (own reading DetachMeshFromSceneAndReleaseBuffers). The class word SnowRenderer stays inferred: two snow classes share the function.
No `docs/data/fn-names*.csv` on any `fn-names` ref or master has one of the 2 names or addresses as its own row [searched with `git grep`, 2026-12-25, remote refs as last fetched]. The symbol files and other docs were not searched. `addlane.py` ran twice, the second run changed nothing.

## Checks of the list
None of the 300 addresses is in another lane, in a name list on any `fn-names` ref or master, or in a frozen draft of another worktree, and all are function starts [verified by script: `ovall.py`, `claims.py`, `start.py`]. Drafts that exist only on the Lenovo are not visible from here.

## Next step
1. Draft on from 0xA719C0 in a new folder (`l36g50`), with its own `blind/judge-steps.txt`, `blind/plain.py` and `blind/find.py` (copy them from `l36g49`, change the folder name). 0x9D3370 (2243 instructions) is left open for a batch of its own, and 0x9AEB70 (969 instructions, 20 call sites, calls itself) is another one.
2. Before a batch: `python game-copy/names2/l36g1/w/sym.py ADDR..` in the worktree root shows names on all refs. Other helpers in `l36g1/w` run in `game-copy/names2`: `show.sh N` (listings and callers of batch N), `ptrs.py` (text behind a pointer), `refs.py` (places that hold a dword), `pl.py`, `q.py`, `raw.py`, `scan.py`, `slots.py`. `doc1.py` and `nm.py` there are leftovers, do not run them.
3. Take 10 to 15 rows per agent. For the class word, look at what the callers pass in ecx; that was the only kind of error in this batch.
4. `sym.py` searches addresses on all refs in under 30 seconds. `addlane.py` compares names in this worktree only: search new names on the other refs before the commit.
5. Start the ACTION field without "[verified: disassembly]": `addlane.py` puts it there (the rows of 36-1 and 36-2 part 1 have it twice).

## Facts from folder l36g1 (judged)
- Game version: four dwords; the fourth is build times 1000 plus three more digits. 0x9B0070 and 0x9B00D0 compare only the build and say yes when one side is all zero [verified].
- Open, not shown to be an EA bug: 0x9B01D0 converts a fourth part of exactly 5 characters to v + 100*(v/10000) - 10*(v/10) + 10*(v/100), so 12345 becomes 1335 and 00002 stays 2 [verified: arithmetic of the listing]. The wanted format is not known. A wrong build number for content with such a version is possible [inferred]; no such content is known.
- No bug: 0x9AFE20 needs a new key list of the same length. Both callers (0x9A7A80, 0x9ACBD0) load the list with 0x9AFCD0 and change keys in place, so the length stays [verified].
- No bug in practice: 0x9B1920 never ends when every id of its range is used, but its only range is 1 to 2^64 - 1 (0x9B1D60) [verified].
- 0x9B15A0: all eleven calls were read; all remove handlers [verified].
- Use: 0x9AFE20 save (world export and install), 0x9B1890 and 0x9B1920 stored inventories, the rest is manifests and versions of downloaded content. No link to stutter, routing or clouding seen.

## Facts from folder l36g2 (judged)
Possible EA bugs. None has a proven effect for a player:
- 0x9B5F70 returns 1 with the handler list unchanged when the XML cannot be read (0x4B5070 gives 0) [verified: disassembly]; 0x9888D0 takes 1 as good. A damaged index entry of installed content would be kept without handlers [inferred]. Needs a damaged cache.
- 0x9B8250 returns 1 when the writer 0x7DA230 does not open or the root element does not begin, and 0x9B95A0 passes that on [verified: disassembly]. A package without a manifest would count as written [inferred]. No case where the open fails is known.
- 0x9B8D10 leaves the last random instance, which is in use, after 5000 tries, without an error [verified: disassembly]. Practically never.
- 0x9B95A0 does not use the results of its last two stream and record calls [verified: disassembly]. A failed last write would not be reported [inferred].
- Use: install and export of downloaded content. No link to stutter, routing or clouding seen.

## Facts from folder l36g2b (judged)
Possible EA bugs. None has a proven effect for a player:
- 0x9C2F50 does not compare the package index in `objkey` and `reskey` with the length of the package list and reads outside it [verified: disassembly]. A crash is possible [inferred]; needs a damaged or hand made package.
- 0x9C12C0: a last key without a closing quote makes it append the whole text again, from one byte before its start [verified: arithmetic of the listing]. Needs a malformed pattern list.
- 0x9C52E0 with an empty outfit list returns 1 but makes no notifier, and 0x9C4DF0 returns 0 without one [verified: disassembly]. An export that fails or never ends is possible [inferred]; needs a Sim without outfit keys.
- 0x9C4DF0 skips an outfit key that does not load, and the export can still return 1 [verified: disassembly]. An exported Sim could lack an outfit without an error [inferred]; needs a missing or damaged outfit.
- 0x9C0460 does not write back a changed text of another length and gives no error; a failed read of the count gives 1 [verified: disassembly]. Old keys could stay in installed content [inferred].
- 0x9C5890 does not use the result of the file open [verified: disassembly]. A file that cannot be read would get a checksum of no data [inferred].
- Not judged, from the drafter: 0x9C35B0 does not remove a product preset that 0x9C2F50 cannot load.
- Use: install, export and packing of downloaded content. No link to stutter, routing or clouding seen.

## Facts from folder l36g2c (judged)
Possible EA bugs. None has a proven effect for a player:
- 0x9C7230 takes the first child of EPFlags and ContentType without the test for an empty list that the other elements have, so an empty element makes it read the allocator field of the list as a text node [verified: disassembly, layout from 0x4B4670]. A crash is possible [inferred]; needs a damaged or hand made pack. The writer 0x9C7670 always writes both: EPFlags as hex, ContentType at least as "unknown" (0x99AE70) [verified].
- 0x9C80D0 does not use the result of 0x4DB8A0 for the header, and 0x9C5960 ignores every write result and returns 1 [verified: disassembly]. With a full disk a cut off .Sims3Pack could count as written [inferred]; this is the only one of the list that a player could meet with good files.
- 0x9BA120 does not use the result of the trait array read 0x7D5210 and does not clear the array [verified: disassembly]. A trait count without the array would give undefined trait ids [inferred]; needs a damaged package.
- 0x9C3D30 can add property f398ef35 to the id list without setting its byte at 0x69, which the constructor 0x9B4D30 makes 0 [verified: disassembly]. A wrong flag in the export is possible [inferred]; the meaning of the flag is not known.
- 0x9C3D30 changes the manifest before steps that can fail and does not undo it [verified: disassembly]. What the caller does after 0 was not read.
- Use: install, export and upload of packs. No link to stutter, routing or clouding seen.

## Facts from folder l36g3 (judged)
EA bugs. The first can be reached with good files; its effect in the game was not tested:
- 0x9C9710, from 0x9CA0C9: after it changed the added package it stores the metadata in the FIRST entry of the pack and reads size and CRC again for that entry [verified: disassembly]. The added entry keeps the Length and Crc read before the change. For the first package this is harmless, it is the first entry. 0x99F8B0 adds further packages in two loops (0x99FCA6, 0x99FDF4) [verified].
  - Effect: 0x9C7A20 writes the old Length and uses it for the offsets of all later files, 0x9C80D0 then copies the changed file, and 0x9C6760 extracts by Length [verified]. If the size changed, that package is cut off or too long and later files start at a wrong place [inferred]. The first entry also gets the metatags of the last changed package [verified].
  - How a player gets there: export or share something as a .Sims3Pack while the game packs at least one more package with it, such as a lot that uses installed custom content which is still in DCBackup [inferred: path 0x998BA0, 0x9AF7C0, 0x99F8B0; the flag at 0x99F943 was not followed to the menu]. An export without such content is not affected.
  - Not known: how often the size really changes. Check: export such a lot, compare Length in the manifest with the real sizes.
- Same place: the dependency file is the one in the folder at 0x110 of the content manager (DCBackup, 0x990394), not a copy, and it is opened for writing [verified: the path is passed on unchanged]. So an export changes the backup of installed content and can delete its thumbnails [inferred: that the open succeeds]. Same steps as above.
- 0x9C9710: with an id that is already in the pack and the last argument 0 it returns 0 but leaves the added entry in the list; the loop at 0x99FCA6 passes 0 and does not test the result [verified: disassembly]. Needs two packages with the same id in one export; no normal case known. The loop at 0x99FDF4 passes 0 for the last argument too.
- 0x9C9710: a package that does not open counts as a plain file with result 1 [verified: disassembly]. Perhaps on purpose. Needs a damaged package.
- 0x9C8CC0: AssetVersion, MinReqVersion, ArchiveVersion and Dependency take the first child without the test for an empty list [verified: disassembly]. A crash is possible [inferred]; needs a damaged or hand made pack. For ArchiveVersion the text goes only to an empty stub (0x5BFB90).
- 0x9C8CC0: LocalizedNames gets a copy of "no" as "no-NO", LocalizedDescriptions does not [verified: disassembly]. A missing Norwegian description is possible [inferred]; how the reader looks it up was not read.
- 0x9CAA90: when 0x9CA3E0 fails after it made the database or read the file, neither is freed in these two functions [verified: disassembly]. A small leak for each damaged or locked file.
- Use: install, export and upload of packs, stored Sims. No link to stutter, routing or clouding seen.

## Facts from folder l36g4 (judged)
EA bugs. None was tested in the game:
- 0x9CBB30 stops at the first .sim file that does not open; the files after it are not opened or registered, and 0x9CC2D0 ignores the result [verified: disassembly]. One damaged file in SavedSims can hide the stored Sims listed after it [inferred]. It runs when the value at 0xD8 of the content manager is not 1 (0x990485) [verified]; that the normal game has another value there is [inferred].
- 0x9CCBD0: each picture sets the result again, so the last one alone decides [verified: 0x9CCFE1 to 0x9CD052]. A last entry without image data gives 0 though the Sim was written, and 0x9CD310 then deletes the new .sim file in mode 1 [verified]. A good last picture hides a failed main record [verified]. How a player gets an empty last picture is not known; saving a Sim to the bin is the path [inferred].
- 0x9CCBD0 ignores the results of the outfit save, the copy of other resources and 0x9CC9E0, and skips an outfit that does not load [verified: disassembly]. A stored Sim could lack parts without an error [inferred].
- 0x9CC390: when the copy fails, the new .sim file is closed but not deleted, unlike after a failed open [verified: disassembly]. A half file could stay in SavedSims [inferred]; with the first point it could hide others.
- 0x9CD9E0: a body shorter than its size field leaks the buffer (0x9CDAEE); only the low 16 bits of the key count are used [verified: disassembly]. Needs a damaged resource.
- 0x9CC040 uses a null pointer when the notifier cannot be allocated (0x9CC20D) [verified: disassembly]. Only when memory is out.
- Not judged: what 0x99F3F0 does with a null target (0x9CC390 with a mode other than 1; the constructor 0x9CAB40 sets mode 1). 0x9AEB70 not read.
- Use: storage, install and export of Sims. No link to stutter, routing or clouding seen.

## Facts from folder l36g5 (judged)
EA bugs. None was tested in the game:
- 0x9D0D00 never ends when a row start tag has no end tag after it: the search from 0x9D0E36 leaves the saved position at the start tag, and 0x9D135E goes on from there [verified: disassembly]. New, not in the draft. A cut off or damaged spreadsheet in installed content could freeze the game while it merges content (0x98E7B0) [inferred].
- Refuted: "rows without an id get the same id". The value at 0x6C is the Version of the header, given to rows without one [verified: 0x9CF440]. This is the normal default.
- 0x9CFE90 does not use the result of the write, and 0x98E7B0 does not get one [verified: disassembly]. A failed write of merged content would not be reported [inferred].
- 0x9D1C90, 0x9D2030 and 0x9D2D20 go on with a null stream after a failed allocation [verified: disassembly]. Only when memory is out.
- 0x9D2030 returns 1 for a text without any of its tags [verified: disassembly]. A world shown with zeros is possible [inferred].
- 0x9D1710 returns 2 when no room bit was counted [verified: disassembly]. Such a set could be listed under the first room [inferred].
- Use: merge of installed content sheets (buffs, skills, traits, wishes) and featured store items. No link to stutter, routing or clouding seen.

## Facts from folder l36g6 (judged)
EA bugs, both small. None was tested in the game:
- 0x9D5C80 goes on without a stream when its allocation of 0x2C bytes fails and reads through the null pointer at 0x9D5E98 [verified: disassembly]. A crash only when memory is out.
- 0x9D5C80 leaves out the store items after an element with another name between two featuredItem elements, without an error [verified: disassembly]. Featured items could be missing in the main menu [inferred]; needs such a list from the server, none is known.
- Not judged: whether 0x9D3370 always moves the reader on. If it does not, the loop at 0x9D5E00 would not end. Look at this with that function.
- Use: main menu store items; roofs and balconies in build mode. No link to stutter, routing or clouding seen.

## Facts from folder l36g7 (judged)
Possible EA bugs. None was tested in the game, and for none is a trigger in play shown:
- 0xA47650, height at a point of a diagonal roof: the cell number comes from the turned position times 4 (cells of 0.25), but the place in the cell is taken modulo 0.5 and used in triangles with a side of 0.5 [verified: disassembly and constants]. An emulated run of the function over a flat slope (`l36g7/w/emu.py`, one step per cell) gave 0.44 at column 0.88 and 1.54 at column 1.08: up to half a cell step wrong, with a jump at each cell border [verified: emulation]. 0xA47270, the straight roof, uses 0.5 for both. What a player would see is [inferred]: things placed by the roof height slightly too high or low on diagonal roofs. Open: who calls slot 0x2C.
- 0xA4B980, repair of a ceiling outline that cuts itself: one pass, and both callers (0xA4C450, 0xA4DC50) ignore the result, so the outline can still cut itself [verified: disassembly]. Wrong ceiling triangles are [inferred]; no such outline is known.
- Use: roofs and ceilings in build mode and the ceiling LOD of lots. No link to stutter, routing or clouding seen.

## Facts from folder l36g8 (judged)
Possible EA bugs. None was tested in the game:
- 0xA4DC50 (0xA4E01A to 0xA4E07B): below level -1 a hole that has three points after the reduction is dropped when a triangle area is under 1. The area is taken from the first three points BEFORE the reduction, neighbours on the tile part border, so it is at most 0.5 and the hole is always dropped, however large [verified: disassembly and arithmetic]. In the second basement level and lower a ceiling could cover a large triangular hole [inferred].
- 0xA4EA70 uses the elevation grid at 0x230 without a test for null, 0xA4EE10 tests it (0xA4F02B) [verified: disassembly]. No case with parts and no grid is known.
- 0xA4C450: two edges in exactly opposite directions give a sum of 0 and points that are not numbers [verified: arithmetic]. No such outline is known.
- Open: whether a second clockwise way in one piece can happen; it would replace the outline.
- Use: ceilings in build mode and the ceiling LOD of lots. No link to stutter, routing or clouding seen.

## Facts from folder l36g9 (judged)
Possible EA bugs. None was tested in the game:
- 0xA4FD70, new list of underside levels: it takes the ceilings below a level away when the level is in the old and the new list, and asks for a rebuild when a level is in neither [verified: disassembly]. A level that is only in one of the lists does nothing. The test looks turned round for the old list [inferred]. Mostly hidden: as long as one level of the lot is in neither list, all ceilings are made new. Only when every level is in one of the lists could an old ceiling stay, or a needed one be missing, until the next rebuild [inferred].
- 0xA4F6A0 uses the reference at 0x58 without a test for null [verified: disassembly]. Whether a failed load leaves 0 there was not looked up.
- Use: ceilings in build mode. Each such rebuild makes all ceilings of the lot new; no link to stutter in play, routing or clouding shown.

## Facts from folder l36g10 (judged)
Possible EA bugs. None was tested in the game:
- 0xA50B70 does not test the answer of the index buffer creation (0x616DF0, call at 0xA50D82) or of the two locks (0x619E80, 0x616BB0). A lock that fails gives 0, and the code then writes vertices or indices from address 0 on, a crash [verified: disassembly]. Only when Direct3D cannot make or lock a buffer during world load, for example with no memory left [inferred].
- 0xA50AB0 (not in this lane) returns 1 without a test of the answer of the vertex format creation (0x61A010) [verified: disassembly].
- 0xA51190 uses the object at 0x74 of the world manager without a test for null [verified: disassembly]. Whether it can be null there was not looked up.
- Use: world load (0xC622D0) and drawing of the clouds in the sky. No link to stutter in play, routing or the clouding work shown.
- 0xA52110 (next row) is slot 6 of the ColumnLODCreator vtable 0x1060000.

## Facts from folder l36g11 (judged)
Possible EA bugs. None was tested in the game:
- 0xA53020 (0xA5333C to 0xA53358) stores the number of the tallest column inside one list of 0xC216B0, and starts again for each list. 0xA522A0 (0xA523F7) uses it as index into the vector of the node, which grows over all lists with the same key [verified: disassembly]. The render manager keeps one list per id number (0xD2B610 compares only that number), and the height is not in the LOD key, so two lists with the same look and different heights can meet in one node [inferred; no such lot shown]. Then the picture is taken of a column of the first list, which can have another height. The index stays inside the vector, so no crash. Effect: at most a wrong looking column under a stilted foundation in the far lot model [inferred].
- 0xA522A0: when the camera cannot be allocated the code goes on with a null pointer (0xA528BD to 0xA52389), a crash [verified: disassembly]. Only with no memory left [inferred].
- 0xA534A0 writes the height output before the answer is known; not a bug, the caller 0xCD60D0 uses it only after a yes.
- Use: columns in the far lot model (lot LOD creation), curved pools and fountains in build mode. No link to stutter in play, routing or the clouding work shown.

## Facts from folder l36g12 (judged)
- Possible EA bugs: none found in these five bodies.
- 0xA54730 has no case for the odd directions 1, 3 and 5; it would go on with a rectangle that is not set. Not a bug as long as the direction is always even [inferred].
- The word Helper in the name of 0xA54730 comes from the tag of 0xA534A0; this body has no tag [inferred].
- Not judged: 0xCADDC0 was read only in part; that it is the test for the removal of a floor tile stays [inferred].
- Use: build mode (curved pools and fountains). No link to stutter in play, routing, save or the clouding work shown.

## Facts from folder l36g13 (judged)
Possible EA bugs. None was tested in the game:
- 0xA5AE10 and 0xA5B7E0: when the message pool gives nothing (0xAE00A0 returns 0), both go on with a null message and write to it (first write at 0xA5B623 and 0xA5B861), a crash [verified: disassembly]. Only with no memory left [inferred].
- 0xA5AE10 does not test whether 0xA597C0 put the pool in. With an id that is already there the old record stays, but the floor cut and the messages are made for the new one [verified: disassembly]. No caller shown that reaches this: trigger not known.
- 0xD1CDB0 (undo and redo) tests the answer of 0xA5AE10 against 0, but a failure is -1, so a pool that was not put back counts as done [verified: disassembly]. -1 needs a corner outside the lot, which a stored pool should not have [inferred]: trigger not known.
- 0xA59960 tests neither the reads inside the pool loop nor the direction. An odd direction or one above 6 leaves the rectangle unset or as it was for the pool before [verified: disassembly]. Only with a damaged save [inferred].
- Use: load of a lot, build mode with undo. No link to stutter in play, routing or the clouding work shown.

## Facts from folder l36g14 (judged)
Possible EA bugs. None was tested in the game:
- 0xCD52B0 (only sender of message 0xA3B07D0) works out that the corner is outside the lot and puts 0 in the visible byte, but then jumps over the send (0xCD535F to 0xCD5766). So the preview is never hidden through this message [verified: disassembly]. With the cursor this branch is not the one that counts: the pick 0xCED9C0 refuses a hit on another lot or none, because the byte at 0x37 is 0 for this tool (set in 0xCED920, no write to it in 0xCD5000 to 0xCD8000 by a scan of the listing), and calls slot 0x6C, which is an empty function for the curved pool tool (0xC0FD60) [verified: disassembly]. No other path that sends the remove message 0xA3B07CF when the cursor leaves the lot was found in the tool; the senders are cancel, end of the tool, change of pattern or mode, and after a placement [verified: the calls; inferred: what each stands for]. Effect: the outline stays at its last place on the lot while the cursor is outside it [inferred]. Player action: build mode, curved pool tool, move the cursor off the lot [inferred]. Cosmetic only.
- 0xCD52B0: when the message pool gives nothing (0xCD5354) it goes on with a null message and writes to it (0xCD535C), a crash [verified: disassembly]. 0xCD5220 and 0xCD5C10 have the same fault. Only with no memory left [inferred].
- 0xA5BCA0 does not test the answer of the lock 0x616BB0, which gives 0 on failure, and writes through it (from 0xA5BD60), a crash [verified: disassembly]. It runs once, at the set-up of the world renderer (0xC7D430). Only when the lock of a new buffer fails [inferred]: trigger not known.
- Not a bug: 0xC7D430 ignores the answer of 0xA5C420. After a failure the message handler is not registered, so nothing is filled or drawn [verified: disassembly].
- Use: build mode (curved pools). No link to stutter in play, routing, save or the clouding work shown.

## Facts from folder l36g15 (judged)
Possible EA bugs. None was tested in the game:
- 0xA5C040 and 0xA5C2C0 do not test the answer of the lock 0x619E80, which gives 0 on failure; 0x7CF610 then writes to address 0, a crash [verified: disassembly]. The offset and size are 0, so the range test cannot fail, and without a buffer 0xA5C420 stops before it registers the listener, so 0xA5C040 is not reached. The buffer is made in the managed pool (0x61A1C0 with usage 0), so a lost device does not take it away [verified: disassembly; the pool rule is that of Direct3D 9]. What is left is a lock that the device refuses: trigger not known. Reached in build mode by the curved pool tool (0xCD5220), and by 0xA5C2C0 once at the set-up of the world renderer.
- 0xA5C040 sets the byte at 0x28C before it loads the two outline materials and does not use the answers of 0x722F50. After a failed load 0xA5BFB0 finds no object and draws nothing, and this preview object does not try again [verified: disassembly]. The player would see no outline for the curved pool tool, for the good or the bad colour or both [inferred]. Cosmetic, trigger not known.
- 0xA5C8B0 adds every point to the box twice (the two shuffles in between give the same point again). Same result, wasted work only, when a curved wall is built again (0xA5E690) [verified: disassembly].
- Not a bug: the fourth value of the box in 0xA5C8B0 comes from stack memory that was never set; the three axis tests do not read it [verified: disassembly].
- Not a bug: 0xA5C590 leaves 0x224, 0x228, 0x22C and 0x230 as they are. In all three callers the object goes away after it: 0xA5E8B0 is the destructor, 0xC53C70 releases it at its end, and 0xC56A30 jumps to 0xC55650, which calls 0xC53C70 [verified: disassembly]. That nothing else still holds the object then was not checked.
- Use: build mode (curved pools) and the drawing of curved walls. No link to stutter in play, routing, save or the clouding work shown.

## Facts from folder l36g16 (judged)
Possible EA bugs, both outside the 4 rows. None was tested in the game:
- 0xA5C840 does not look at the answers of its three buffer creates, and 0xA5CF40 does not test the answers of the two locks (0x619E80, 0x616BB0); 0xA5D010 does test its lock. Real, a crash on address 0 when a create fails [verified: disassembly]. Index buffer: 0xA5CD00 writes to the start index times 2, without an exception handler. First vertex buffer: the copy 0x6157A0 catches the fault and answers 0, but 0xA5CF40 then calls the unlock 0x616C10, which reads through the missing buffer pointer and crashes too. The draft notes named only the index buffer. The second vertex buffer is safe. When a lock is refused for an existing buffer, only the index copy crashes. Trigger: Direct3D has no memory for the buffer while a curved wall is built again (0xA5E710 from 0xC51C30, or the device listener 0xA5E740) [inferred]; no known case. The first vertex buffer is in the managed pool, the second in the default pool (0x61A1C0, flag 1) [verified: disassembly].
- 0xA5E690 clears the bytes at 0x2D0 and 0x2D1 also after a failed create, so there is no new try before the next change or device event. Real [verified: disassembly], but in the paths above the game crashes first; it matters only for the second vertex buffer.
- 0xA5CD00 adds the running vertex count of a subset in 16 bits: more than 65535 vertices in one subset would wrap [verified: disassembly]. The base vertex starts again for each subset, so it is not reachable in practice [inferred].
- Not a bug: 0xA5CE20 gives a box of zeros for a subset without pieces, which would stretch the box of the object to the origin, but 0xA5E960 takes a subset out of the tree when its last piece goes [verified: disassembly].
- Use: the drawing of curved walls, built again when a wall changes. No link to stutter in play, routing, save or the clouding work shown.

## Facts from folder l36g17 (judged)
Possible EA bugs. None was tested in the game:
- 0xA5E960 tests neither of its two lookups. For a key that is not in the tree it goes on with the end node 0x248 and reads a table at 0x264: the bucket pointer is then the pointer at 0x268 and the bucket count is the vtable address of the vertex buffer at 0x26C, so it reads wild memory, most likely a crash. The missing test is real [verified: disassembly]; 0xA5E0A0 does make the test for the tree. Trigger: none known, and probably not reachable [inferred]. The only caller 0xC4F300 stops when the key is not in its table at 0xE8. 0xC50070 puts the key in that table and then always calls 0xA5EC50, whose only return comes after the insert 0xA5E9E0. The tree loses entries only through 0xA5E960 and the destructor, and 0xC53C70, which shuts the object down, empties the table at 0xE8 as well [verified: disassembly]. Not checked: other code that writes the table at 0xE8 or the object pointer at 4 of the entry.
- 0xA5E690 clears 0x2D0 and 0x2D1 also after a failed create: already under `l36g16`, nothing new.
- 0xA5E710 with only 0x2D1 set fills the index buffer again too, though 0xA5E0A0 changes vertices only [verified: disassembly]. Real but harmless: wasted work, right result. Trigger: 0xC4F3C0 with new light values for a curved wall [inferred].
- Not a bug: after the last wall side is gone 0xA5E690 makes no buffers, and 0xA5CF40 and 0xA5D010 return at once when there are no draw records [verified: disassembly].
- Use: the drawing of curved walls. No link to save, routing or the clouding work shown.

## Facts from folder l36g18 (judged)
Possible EA bugs. None was tested in the game:
- 0xA5F740 sets the done dword 0x94 to 1 also when a texture failed; 0xA60AF0, 0xA60B30 and 0xA60B70 drop its answer and answer 1. 0xA5F690 also answers 1 when the resource does not load. Real [verified: disassembly]: a failure is never reported, and the script goes on to ApplyToObject. Setting 0x94 is needed, though: the script waits for it without a time limit (CASCompositorController.cs:1486), so without it a failure would hang that task. The effect (old or empty texture) is [inferred]. No trigger known.
- 0xA5F740 skips the specular texture when the diffuse one fails [verified: disassembly]. Part of the same point, no trigger known.
- 0xA5F7D0 does not clear the flags of other source types (0x40 to 0x47), and 0xA60C60 tests them in a fixed order [verified: disassembly]. Needs two sources of different types on one swap object. CASCompositorController.cs:1455 to 1479 does use one object again for a new source; whether the type can change before the Dispose was open here; it cannot, see the facts of `l36g19`.
- Not a bug: 0xA5F690 uses the material compositor from a job, but the job mask is 1 (0x20 of the handle), the main thread [verified: disassembly, docs/36].
- Not a bug: the two dwords of a new node in 0xA5E9E0 come from unset stack, but 0xA5D0A0 sets them before 0xA5E3A0 reads them [verified: disassembly].
- Use: 0xA5E9E0 is for the drawing of curved walls, the others for Create-a-Style on build parts. The textures are finished on the main thread, so a slow one can give a short hitch in Create-a-Style [inferred]. No link to save, routing or the clouding work shown.

## Facts from folder l36g19 (judged)
Possible EA bugs. None was tested in the game:
- 0xAFFA40 calls 0xB17F00 on the modular stairs object of the lot (0x2B4) without a null test, and 0xB17F00 reads 0x20 of it at once, so null crashes [verified: disassembly]. The lot constructor 0xAC19F0 and the unload (0xABF7A0, called by 0xAC01E0) leave 0x2B4 null, and 0xC68990 does not test that the lot it finds is loaded [verified: disassembly]. No trigger known: the script asks for type 6 only after a pick of a railing, which needs a loaded lot. A lot that unloads between the pick or the material build and ApplyToObject (0xA60A20 looks it up again) would do it; not shown to happen [inferred]. The call at 0x77E1A2 (UIManager_GetPickInfo) is made only when bit 0x40000000 of a value is set [verified: disassembly]; its meaning was not read.
- 0xAFFA40 does not test the world manager 0x11ECBC4 for null, 0xAFFBB0 does; 0xC688A0 reads 0x1CC of it at once [verified: disassembly]. No trigger known: a script needs a world to have a swap handle [inferred].
- 0xA60000, 0xA60300, 0xA60400, 0xA60500 and 0xA60600 read 0x28 of the global 0x11ED780 without a null test, 0xA5FCD0 and 0xA5F8C0 do test it [verified: disassembly]. No trigger known.
- 0xA5F8C0 stores the new value before it tests for the undo list; without a list the changes are never handed over, because a second call with 0 returns at once [verified: disassembly]. No trigger in EA scripts: the only managed caller (Complate.cs:1821) passes true [verified: decompiled C#]. A script mod could pass false.
- Not a bug in EA scripts: the setters 0xA5F7D0, 0xA5F820 and 0xA5F870 do not clear the flags of other types, but one swap object only gets one type. CASCompositorController sets mCurrentDesignModeType only in the two constructors (lines 1382 and 1394), and the swap is a private field of the same object (line 1342) [verified: decompiled C#]. This also closes the open point of `l36g18`. A script mod that uses one swap for two types would still get the first flag in the order 0x40, 0x41, 0x43, 0x44, 0x46, 0x47, 0x45.
- Not a bug: 0xA5F870 takes any point on a lot, with or without a floor edge. The script asks for type 7 only after a pick of a floor edge (CompositorUtil.cs:884), and 0xA90740 gives a default record for an unknown key [verified].
- Not a bug: stairs (0xA60400) and railings (0xA60500) share the slot 0xFC, but make the same class (0xD2AED0) [verified: disassembly].
- Use: Create-a-Style on build parts and the undo list of build mode. No link to save, routing, stutter or clouding seen.

## Facts from folder l36g20 (judged)
Possible EA bugs. None was tested in the game:
- 0xB12360 and 0xB0EB30 do not test that the lot is loaded. The unload 0xABF7A0 sets 0x298 of the lot to null (0xABFA0C); 0xB0EB30 hands 0x298 to 0xB49430, which reads 0x64 of it at once, so null crashes. The level lookup 0xAB78B0 does not stop it: when 0x290 is null too, it answers the lowest level of the lot, which passes the range test of 0xB0EB30 [verified: disassembly]. 0xA5FA80 does test the loaded byte (0xAB2910); 0xA60000 and 0xA601C0 test 0x298 only after 0xB12360 has run [verified: disassembly]. No trigger known: the script calls come after a pick of a wall. An unload between the pick, the material build (0xA61AE0) or the apply (0xA60870, 0xA608D0) would do it; not shown to happen [inferred].
- 0xB12360 does not test the world manager 0x11ECBC4 for null, 0xA5FA80 does [verified: disassembly]. No trigger known: a script needs a world to have a swap handle [inferred].
- Not a bug in EA scripts: 0xA5FA10 takes a fence edge and 0xA5FBA0 a wall edge, but the type comes from the mouse pick (0x77D770), which uses the same 0xB12360, and CompositorUtil.cs:863 to 877 turns the pick type into the design type [verified].
- Not a bug in EA scripts: 0xA5FC10 looks at the edge and 0xA60930 at the foundation (0xC20020). The script asks for a preset first (CASCompositorController.cs:3206, BBCompositorManager.cs:145); 0xA63420 answers 0 without a foundation at the point, 0x7951A0 then gives the script null, and CompositorUtil.cs:856 answers false [verified]. This closes the open point of the draft. If the foundation goes away later, the apply only does nothing [verified: disassembly].
- Use: Create-a-Style on walls, fences and stilted foundations. No link to save, routing, stutter or clouding seen.

## Facts from folder l36g21 (judged)
Possible EA bugs. None was tested in the game:
- 0xA5FDB0 drops the answers of 0xCB2450 and 0xCB22B0 and submits the new undo object in every case. The submit 0xD39720 looks only at the state (0x10 of the object: 2 after a commit without error, 4 after one with error, set in 0xD1AD30), not at whether anything was changed. 0xCB2450 does have ways out that lay nothing (0xCB24CD) [verified: disassembly]. An undo step that does nothing would be the effect [inferred]. No trigger known: 0xAFF7D0 tests the tile first; 0xD1B2E0 and 0xD39430 (merge with the last step) were not read to the end.
- 0xA5FDB0 reads 0x28 of the global 0x11ED780 without a null test; 0xA5FCD0 tests the global and the value [verified: disassembly]. Same point as in the facts of `l36g19`. No trigger known.
- 0xA60AF0 drops the answer of 0xA5F740 and answers 1 [verified: disassembly]. Known point, see the facts of `l36g18`.
- Open question, not a finding: every apply adds one use of three keys to the maps at 0x2D4 of the lot (0xAD4250, 0xAD4390) [verified: disassembly]. Whether something counts down was not found; 0xAD4680 and 0xAD4AB0 were not read.
- Managed, open: the Shift option (fill the area) is stored on each drop (CASCompositorController.cs:3086), but `FinalizePresetTask` (:1455 to 1458) passes it on only when it makes the swap object [verified: decompiled C#]. A second drop with another Shift state on the same compositor object would keep the old option [inferred]. A new pick makes a new object (:3200 to 3225), so whether two drops can hit the same one was not checked.
- Use: Create-a-Style on floors and ceilings, with undo. No link to save, routing, stutter or clouding seen.

## Facts from folder l36g22 (judged)
Possible EA bugs. None was tested in the game:
- 0xA60B30 and 0xA60B70 drop the answer of 0xA5F740 and answer 1 [verified: disassembly]. Known point, see the facts of `l36g18`. No trigger known.
- Managed: `BunkBedContainer.cs` lines 529, 533, 550 and 557 call ApplyToObject on the answer of `Complate.SetupDesignSwap` without a null test. That function answers null when the object has no design preset, or its preset cannot be read (Complate.cs:1826 to 1840); most other callers use `?.` [verified: decompiled C#]. The effect would be a script error while a bunk bed gets its design or is cloned in build and buy mode; in the clone (540 to 560) the copies made so far would stay behind [inferred]. No trigger known: it needs a bunk without a preset.
- Not a bug: the job keeps a plain pointer to the swap object, but the destructor 0xA61190 takes the handle at 0x18 out and waits for the job (0x59A500) unless its state is 6 or 7 [verified: disassembly, 0xA612AF to 0xA612DF].
- Not a bug in EA scripts: 0xA60BB0 leaves the old object in place when the lookup fails. Complate.cs:1833 and Helm.cs:1438 use a new swap object each time, and in CASCompositorController.cs `mObject` is set only in the constructor (line 822) [verified: decompiled C#]. This closes the open point of the draft.
- Not a bug: `Complate.SetupDesignSwap` and Helm.cs do not dispose a swap object they drop, but the class has a finalizer that releases the handle (DesignModeSwap.cs) [verified: decompiled C#].
- The call of 0x4AFD20 at the start of 0xA60BB0 is dead, its answer is not used [verified: disassembly].
- Use: Create-a-Style on objects, walls and floor edges, and designs copied by scripts. No link to save, routing, stutter or clouding seen.

## Facts from folder l36g23 (judged)
Possible EA bugs. None was tested in the game:
- Refuted for EA scripts: an endless wait when 0xA613C0 leaves without a write to 0x94 (0xA6141B, 0xA61458, 0xA6149E, 0xA61646), or when its store at 0xA6170C wipes a 1 set by the listener 0xA5F9F0. The code paths are real [verified: disassembly], but 0xA613C0 runs only for a source object at 0x1C, set by 0xA60BB0 alone. CASCompositorController.cs has two classes: the one for objects (:884 to 915) sets the source object and never waits, the one that waits (:1486) sets only build parts (:1479) and never an object [verified: decompiled C#]. A script mod that waits on `IsMaterialBuilt` for an object could hang [inferred].
- Refuted for EA scripts: 0xA5F9F0 sets 0x94 to 1 on every state change, also to a state other than 3 [verified: disassembly]. The only attach call (0x6DEA20) is in 0xA613C0, so this is the object case again, where nobody reads the flag.
- Confirmed, only out of memory: 0xA616DA drops the answer of 0x6DB6E0. When that fails, 0x20 stays null and 0x6DEA20 reads address 0x2C, a crash. It fails only when an allocation answers null (0x6DB190, 0x6DACA0) [verified: disassembly]; no such crash was seen [trigger inferred].
- Open, new: the map at 0x54 has no lock. 0xA613C0 walks it in a job, while 0xA60EC0 (ClearOldCompositors) and 0xA60FC0 free entries without a wait for the job at 0x18; only 0xA61AE0 and the destructor wait [verified: disassembly]. The object class keeps one swap object and does not wait for the job (:880 to 916) [verified: decompiled C#]. A second design change on the same object while the job of the first still runs could read freed memory [inferred]. Which threads take the job (mask at 0x28) was not checked.
- 0xA60D60 at 0xA60DBA reads address 0 when the entry is null or does not answer 0x3420F34 [verified: disassembly]. Trigger refuted for the known maker: 0xA61770 stores an object with vtable 0xFE68F4, whose slot 0xC (0x5FE580) does answer it [verified: disassembly]; a failed allocation there crashes earlier.
- 0xA60FC0 drops the old entry before it reads the new data, and the scripts ignore the answer (Complate.cs:1788, 1800, 1806) [verified]. No trigger known: the data comes from ExportData of the same scripts. The endless wait does not follow, see the first point.
- The call of 0xB319C0 at the start of 0xA613C0 is dead, its answer is not used [verified: disassembly].
- Use: Create-a-Style on objects. No link to save, routing, stutter or clouding seen.

## Facts from folder l36g24 (judged)
Possible EA bugs. None was tested in the game:
- Still suspected: the object job (0xA613C0) can walk the map at 0x54 while a script changes it (0xA60EC0, 0xA60FC0; open point of `l36g23`). The job has mask 1 (0xA61D30) [verified: disassembly], so the main thread takes it, but docs/36 lists the main and the sim thread as two job threads when they differ. "Mask 1, so no race" holds only if the script calls run on the main thread, which was not shown. Trigger: a second design change on the same object before the first job ends; effect: a read of freed memory, a crash or a wrong texture [inferred].
- Confirmed in the code, no trigger known: when 0xA61AE0 answers 0, `Complate.SetupDesignSwap` disposes the swap (Complate.cs:1814 to 1818), but CASCompositorController.cs:908 and :1484 keep the object, and :880 and :1455 make a new one only for null [verified: decompiled C#]. Further design changes then do nothing until the pick ends [inferred].
- Still suspected: 0xA8 and 0xB8 are never cleared by 0xA61AE0 or 0xA60EC0, and 0xA60C60 tests only 0xB0 [verified: disassembly]. Trigger: a second design on the same swap without a diffuse or specular map; effect: the old texture key is used [inferred]. No EA preset that does it is known.
- Still suspected: no call of slot 0x5C with 0 for the preset resource at 0xE8 in 0xA61AE0, 0xA60EC0 or the destructor 0xA61190 [verified: disassembly for these three]. That slot 0x5C with 0 removes a resource, and a small growth of memory per design change, are inferred; other places were not searched.
- Order confirmed, effect suspected: the keys, the vector at 0x98 and (not for objects) the resource at 0xE8 change before the wait for the old job (0xA61CF5, 0xA62095, 0xA62401, 0xA62745) [verified: disassembly]. A job of the previous design that still runs could use the new keys. Same thread question as the first point.
- Confirmed in the code, no trigger known: the wall branch uses 0x298 of the lot without a null test (0xA61DA1), after 0xB12360, where 0xB0EB30 already reads it (0xB0EBAF) and would crash first [verified: disassembly]. Known point of `l36g20`: needs a lot that unloads between pick and build.
- Found by the blind reading, refuted for EA scripts: the endless wait on 0x94 after an early way out of 0xA613C0 (see `l36g23`). The wall, floor and floor edge jobs always set it (0xA5F7AD).
- Use: Create-a-Style. No link to save, routing, stutter or clouding seen.

## Facts from folder l36g25 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, trigger only suspected: 0xA62B96, 0xA62C75 and 0xA62D70 use 0x290 or 0x298 of the lot without a null test (first read of the null object: 0xB49430, 0xB49450). 0xB0C3C0 does test 0x298 (0xB0C3E3) [verified: disassembly]. 0xD08310 picks (0xD083A2) and asks (0xD083F8, 0xD08597, 0xD0863C) in one call with the same lot (0xC of the tool), so an unload between two frames is not enough; it needs an unload on another thread, or a pick that hits a lot without managers. Effect: a crash while the design tool points at a wall, fence or floor [inferred]. Same kind of point as in `l36g20` and `l36g24`.
- Cost confirmed, effect suspected: 0xA63670, 0xA63700 and 0xA63790 want a yes or no, but 0xA62AE0 gets the resource and 0x5BF4C0 writes the whole preset as XML when the resource holds a compositor at 0x28 (else it copies the text at 0x2C); the text is then freed [verified: disassembly]. That slot 0xC (0xD08310) runs on every mouse move, so that hovering in Create-a-Style stutters, is still [inferred]: the caller of the slot was not found.
- Not a bug: 0xA62CC0 always reads the first side of the edge. 0xD08BA0 also turns the fence edge into the stored order first (0xD09046) [verified: disassembly], so a fence has one design.
- Use: Create-a-Style picking. Possible small stutter, see above; no link to save, routing or clouding seen.

## Facts from folder l36g26 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect only suspected: a yes or no question changes the object. 0xA63AF0 asks 0xA62EE0, which gives a model component without a preset a new preset object (0x60 = 96 bytes plus the text, 0x94A41B, 0x94A434) with a new key (0x94A452). The write slot 0x94B1E0 writes that key and goes on to the object (0x94B3BF to 0x94B3F3) [verified: disassembly]. Trigger: the design tool pointing at a placed object that was never designed and has a default XML. Effect: a file read on the first touch, memory kept, and probably a larger save [inferred: that the slot runs for the save, and the size, were not checked].
- Confirmed in the code: when the XML is missing or empty nothing is stored, so the search repeats at every question (0xA62F74, 0xA62F98) [verified: disassembly]. Cost not measured.
- Confirmed gap, trigger only suspected: 0xA62EE0 tests neither the buffer of 0x4E69D0 (0xA62FCD to 0xA62FD8), nor the stream (0xA62F89), nor the count that was read (0xA62FD6) [verified: disassembly]. Full memory or a short read would crash or hand on garbage [inferred]. Whether 0x4E69D0 can answer 0 was not settled.
- Confirmed gap, trigger only suspected: 0xA62DD0 and 0xA631B0 use 0x298 of the lot without a null test (first read 0xB49450, for 0xA631B0 already in 0xB0EB30). Both 0xA631B0 (0xA63287, 0xA63299) and 0xA62AE0 (0xA62B14, 0xA62B2E) test the loaded pointer for null and then read through it to release it [verified: disassembly]; that needs a load that says yes without a resource, no way to it is known.
- No effect: CompositorUtil.cs:848 and :858 test Length >= 0, true for every text [verified: decompiled C#]; 0x7951A0 answers null for an empty text (0x795249, 0x795279) [verified: disassembly].
- Use: Create-a-Style picking; possible small stutter and save growth, see above.

## Facts from folder l36g27 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed gap, trigger only suspected: 0xA632C0 (0xA633E6 to 0xA63403) and 0xA63420 (0xA63508 to 0xA63510) read through a null pointer when the resource manager says yes without a resource [verified: disassembly]. Effect: a crash in Create-a-Style [inferred]; no way to such an answer is known. Same gap as 0xA631B0.
- Confirmed in the code, trigger and effect only suspected: 0xA63420 does not use the level from 0xADD800, and 0xC20020 takes the nearest entry of the box without a test of the distance (0xC20176 to 0xC20189) [verified: disassembly]. A point near a foundation, or on another level, could give that foundation's design as the start design [inferred].
- Confirmed in the code, trigger only suspected: 0xA632C0 does not test that the edge has a fence, so a plain wall would give the design of one fixed side [verified: disassembly]. Whether the script can ask type 4 at a plain wall was not checked.
- Confirmed in the code, effect only suspected: 0xAD94A0 also writes each entry into a map by place (0xAD95C8, 0xAD95CF), so kind 7 after kind 4 on the same edge replaces it there [verified: disassembly]. The player might see the other error text [inferred]. Kind 4 added twice does no harm: the same place is not nearer (0xAD955C).
- No bug found: 0xA632C0 has no null test for 0x298 of the lot; the notes say 0xB0EB30 reads it earlier (0xB0EBAF, not read again).
- Use: Create-a-Style picking and build limits in residential buildings; no link to saves, stutter or routing seen.

## Facts from folder l36g28 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, trigger only suspected: for stairs with an odd direction the jump table of 0xA65BF0 (0xA65E2C) goes to 0xA65DAB and both corners stay at -1, -1, level 0. That tile is outside the room grid, 0xC05430 answers 0 (0xC054BB), 0xAD21DF jumps to 0xAD2270 and 0xAD21A0 gives area 1. A limited lot has 2 in 0x410 (0xAB5634) and 0xAB23B0 tests area AND 0x410, so such stairs are always refused there, not never as this note said before [verified: disassembly, corrected 2026-12-25 with `l36g30`]. A player could then not change such stairs in the own flat either [inferred]. No writer of an odd direction was found or looked for in full; 0xB16480 also handles only even ones.
- Confirmed in the code, effect only suspected: in 0xA658D0 kind 7 or 8 comes after kind 4 at the same position and replaces it in the map by place of 0xAD94A0 (0xAD95C9, 0xAD95D0) [verified: disassembly]. The player might see the other error text [inferred]. Same pattern as 0xA65600.
- No bug, looks intended: 0xA65B20 refuses every floor removal without bit 0x10 while the limit is active in a building, also in the own flat [verified: disassembly]; the text of kind 5 says the same. Placing a floor is not stopped by kind 5 (0xCB1512).
- For the merge: the last argument of 0xB0C2D0 picks room layer 2 or 0 when a position is given (0xB0BF82 to 0xB0BF96), it means stored room only without a position [verified: disassembly]. 0xA65BF0 serves the record of the stairs manager (0xA65E96), so a name with railing for it (lane 18) may be too narrow; its callers 0xCBB9C6 and 0xCF6AFB were not read.
- Use: build limits in residential buildings; no link to saves, stutter or routing seen.

## Facts from folder l36g29 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect only suspected: 0xB46800 calls 0xB463F0 once for each footprint area of the object, and each call empties the vector at 0xD0 before it fills it (0xAD27B0). 0xB46B20 runs 0xB424B0 after that, so 0xA65EB0 sees only the tiles of the last area [verified: disassembly]. An object with several areas could then stand partly outside the own flat [inferred]. Whether a product with bit 0x20000 at 0xD0 has more than one area is not known.
- Confirmed in the code, no trigger seen: 0xA66010 reads field 0x30 of the object without a null test, 0xA65F60 tests the object. The only caller 0xCCD350 uses the object before the call [verified: disassembly].
- Not new: 0xA65F60 inherits the point of 0xA658D0 (`l36g28`), kind 7 or 8 may replace kind 4.
- Open: when the owner at 0x30 does not give the interface 0x90566B0E, 0xA66010 passes 0 as the lot and answers 0 [verified: disassembly]. Whether this happens for an object in a slot of another object was not read.
- Use: build limits in residential buildings; no link to saves, stutter or routing seen.

## Facts from folder l36g30 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect only suspected: 0xA66110 tests one tile only, that of the first corner given to 0xA45980 (0x10 of the roof) [verified: disassembly]. A roof over two areas would then be allowed or refused by that corner alone [inferred]. Whether another place stops it was not read.
- 0xA66320 and 0xA66460: nothing seen.
- The wall graph edge is one of four parts of 0x10 bytes in one record, picked by the low two bits of its first byte; 0xC37520 takes the point at 8 of the part two further on [verified: disassembly].
- Use: build limits in residential buildings (0xA66110), wall patterns (the key); no link to saves, stutter or routing seen.

## Facts from folder l36g31 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect only suspected: 0xA677A0 asks for the ground height once per edge, at the start (0xA678FE), and uses it for both ends; 0xA66490 takes the points as they are [verified: disassembly]. On sloping ground the far picture of a fence would be level and stand too high or too low at its end [inferred]. Whether a later step corrects it, or the ground of the far model is level there, was not read.
- Confirmed in the code, effect only suspected: when no entry of a fence kind has the byte at 0x50 set, 0xA66910 takes its picture at entry 0 (0xA66CEE) [verified: disassembly]. The picture would then be empty [inferred]; it probably does not happen.
- 0xA66490: nothing seen.
- Slots of the fence class (vtable 0x1060CC4): 1 is 0xA663B0, 3 is 0xA677A0, 5 is 0xA66910, 6 is 0xA66490 [verified: exe data].
- Use: far lot models (their textures and mesh); no link to saves or routing seen.

## Facts from folder l36g32 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect only suspected: 0xA684C0 leaves a key triple with the use count 0 in both maps. The save path (0xA67B80 calls 0xB15EF0) writes every node without a test of the count, and 0xB16220 reads them all back [verified: disassembly]. The list of fence post keys of a lot in a save can then only grow [inferred]. The byte at 0x70 is probably meant for a cleanup of unused keys [inferred]; no reader of it was found in a search of byte reads at offset 0x70 from 0xA60000 to 0xD40000. That search does not see block copies or other ways to form the address, and only the hits near this class were opened. Posts hold the id in 16 bits and 0xA681E0 gives ids without an upper limit [verified: disassembly]; that a lot reaches 65536 keys is unlikely [inferred].
- Not a bug as far as seen: 0xA67FE0 leaves the vector at 0x74 and the byte at 0x70 as they are [verified: disassembly]. The vector holds the default key from the constructor, so keeping it looks intended [inferred].
- 0xA67B50: nothing seen.
- Class layout: a post is 0x28 bytes (two position floats, level, own resource key at 0x10, key id at 0x20); the key map holds triple to id and count at 0, id to triple at 0x20 [verified: disassembly].
- Use: fence posts of a lot, written to and read from the lot data (0xA67B80, 0xA68D20); no link to stutter or routing seen.

## Facts from folder l36g33 (judged)
Possible EA bugs. None was tested in the game:
- Waste, not a wrong result: 0xB4A840 (writes the partition data of a lot) fills a list of all post positions with 0xA68760, never reads it and frees it at the end; the answer is not used either [verified: disassembly]. That it is a leftover is [inferred].
- Confirmed in the code, no effect known: 0xA686A0 can take a use from the wrong key. The readers 0xA68D20 and 0xA68F60 give a post of data version 1 or 2 the key id 0 and add no use for it; 0xA68190 answers the default key for id 0, and 0xA684C0 then lowers the count of that key if it is in the map; 0xA68A20 can put it there with an id of its own [verified: disassembly]. The count only decides about the byte at 0x70, and the default key is in the vector that blocks that byte (facts of `l36g32`), so this looks harmless [inferred]. Whether real lots still have such old data was not checked.
- Not a bug as far as seen: positions are compared as exact floats (0xA68320) [verified: disassembly]. The callers that build a position from an edge use whole numbers [verified: disassembly in 0xB4AE70 and 0xB4AF10], so no miss is expected [inferred].
- Use: fence posts of a lot, for removal, tests and drawing; no link to stutter or routing seen.

## Facts from folder l36g34 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect not expected: the ids from 0xA68A20 have no upper limit, a post keeps 16 bits (see facts of `l36g32`) [verified: disassembly]. A lot with 65536 different triples is unlikely [inferred].
- Waste: for each new triple 0xA681E0 looks for a free id from 1 up, one map lookup per id in use, so n different triples cost about n*n/2 lookups [verified: disassembly]. Triples with the count 0 stay in the maps and are saved (facts of `l36g32`), so n can grow over time; that n is small on real lots is [inferred].
- Confirmed in the code, no harm seen: 0xA68880 writes the key of the post before it answers 0 for an unknown id. 0xB4B400 and 0xB4D150 do not read the key after a 0. 0xB48690 ignores the answer; its 5 callers that pass a triple address (0xB098F0, 0xD33B50, 0xD46A60, 0xD489E0, 0xA71460) fill it with the default first, the other 7 call sites pass 0 [verified: disassembly].
- Possible only: for a post with an unknown id 0xB4B400 does not remove the old post before the add, and 0xB4D150 never replaces its keys [verified: disassembly]. No way to such a post was looked for; a damaged save could be one [inferred].
- Global default triple 0x11EB960: 0xF8C790 fills it with three copies of the key at 0x11EB8D0, which is zero in the exe file [verified: disassembly and exe data]. No direct store to 0x11EB8D0 to 0x11EB8DC was found [byte search for the usual mov forms]; a store through a pointer is not ruled out.
- Use: keys of fence posts for messages, replacement and loading; no link to stutter or routing seen.

## Facts from folder l36g35 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, effect not expected: for data version 3 the readers 0xA68D20 and 0xA68F60 add a use of the triple (0xA68A20) before 0xA68C90 and ignore its answer. A second post at the same position would leave a use without a post [verified: disassembly]. A saved list holds each position once, so no case is expected [inferred].
- Possible only: neither 0xA68C90 nor the two readers test the key id from the data [verified: disassembly]. A damaged save could so make a post with an unknown id [inferred], the open way in the facts of `l36g34`; effects are listed there.
- Confirmed in the code, no harm seen: 0xA68BF0 and 0xA68C90 copy 6 bytes that were never set to 0x22 to 0x27 of the post; the save writer 0xA67B80 writes only the 16 bits at 0x20 of that part [verified: disassembly].
- Confirmed in the code, looks harmless: 0xA68AA0 releases the old triple before it adds the new one. With the same triple and one use the count goes 1, 0, 1, and 0xA684C0 sets the byte at 0x70 of the key map unless the triple is in the vector at 0x74 [verified: disassembly]. A triple with the count 0 stays in the maps, so the pointer and the id stay good (facts of `l36g32`).
- Confirmed in the code, looks harmless: on a post with id 0, 0xA68AA0 can lower the use of the default triple, as 0xA686A0 does (facts of `l36g33`) [verified: disassembly].
- 0xA68AA0 and 0xA68BF0 cut the id to 16 bits (facts of `l36g32`) [verified: disassembly].
- For the merge: lane 27 has 0xA68F60 as LotStyleMap_Load. It fills the fence post layer (ecx from 0x8C of the partition manager at 0xB52805) [verified: disassembly], so the class word there does not fit FencePostLayer; the text of that row was not read to the end.
- Use: placing, repainting and loading the fence posts of a lot; no link to stutter or routing seen.

## Facts from folder l36g36 (judged)
Possible EA bugs. None was tested in the game:
- Confirmed in the code, needs a damaged save: 0xA68D20 ignores the answer of the key map reader 0xB16220. A missing key resource does not clear the good flag of the stream object, because 0x7D8310 only answers 0 (0x7D8290 does clear it). The posts then load with key ids that the emptied map does not have [verified: disassembly]. Effect as in the facts of `l36g34` [inferred]. A read error inside the key resource does clear the flag; 0x7D8290 then refuses the post resource and the load fails as a whole [verified: disassembly].
- Not a silent failure, against the first suspicion of the draft: 0xB536D0 ignores the answer of 0xA68D20, but a failure clears the flag at 0x14 of the stream object (0x7D77C0, 0x7D8290), and 0xB536D0 returns that flag (0xB53CDD). On 0, 0xACA060 destroys the partition manager, sets 0x298 of the lot to 0 and returns. When that was the source at 0x3A8 of the lot, 0xACBC90 reads the lot again from a second source, which 0xC6DFC0 makes from 0x70 of the lot. When that fails too, 0xACF170 answers 0 [verified: disassembly]. So a save with half of the posts is not expected from this path [inferred]. What the two sources hold was not read; if the second is an older state of the lot, a later save could keep that older state [inferred].
- Confirmed in the code, needs a damaged save: no read is tested before its value is used. When the read of the number of posts fails, its stack slot can still hold argument 2, the pointer to the key table, and that is used as the number for 0xA57670 and the loop [verified: disassembly]. A very long loop or a failed allocation is [inferred].
- 0xA691F0: nothing seen.
- Use: loading the fence posts of a lot, and edge direction; no link to stutter or routing seen.

## Facts from folder l36g37 (judged)
Possible EA bugs. None was tested in the game:
- For the judge of the next rows, not in these three: 0xA69790 gets the floor level object with 0xAA2430 (0xA69936), which can answer 0, and passes it as this to 0xA9E980 (0xA6996E, 0xA699B0), which reads 0x100 of it at once. The floor manager at 0x230 of the lot renderer is not tested either; 0xAA2C30 and 0xA82B90 do test [verified: disassembly]. No way to reach it with a missing level is known: 0xAE7A60 stores the new level range and updates the fence manager (0xA71270) before the floor manager (0xAA5970), but 0xA71270 does not call 0xA69790 directly [verified: disassembly]; its deeper callees were not read.
- Looks harmless: a negative y or x of the second tile in 0xA694F0 can fill the high half of the key with ones [verified: disassembly]. With tiles inside the lot this does not happen. Where such tiles come from was not looked for.
- 0xA69470, 0xA694B0: nothing seen. The highest level at 0x6C is a real level, not a count: 0xAE7A60 and 0xAEA440 store the count at 0x70 as highest - lowest + 1 [verified: disassembly], so the test with "up to and with" is right.
- Use: finding and making the rails of fences, and the floor feature lookup; no link to stutter or routing seen.

## Facts from folder l36g38 (judged)
Possible EA bugs: none found in these three rows.
- The open question of the draft (a lot that is no longer active keeps the walls down byte at 0xF) is not a mismatch between fences and walls: 0xC4DAB0 hides the current level of the walls for the same mode, also without a look at the active flag [verified: disassembly]. Whether such a lot shows its current level cut on screen was not followed.
- Between 0xA69240 and 0xA72000 no read of the active flag at 0x10 of the manager was found besides the compare in 0xA69680; the other byte reads at 0x10 looked at belong to other objects [inferred].
- 0xA695A0 always answers 1, so the failure path of its caller at 0xAEABCE is never taken [verified: disassembly].
- Use: wall view mode and room of a fence rail; no link to stutter or routing seen.

## Facts from folder l36g39 (judged)
- Both side tests and the added 0.1875 use the level of the first end [verified: disassembly].
- 0x6F80C0 finds the rail entry by its key and overwrites both vectors when x, y or z of one differs [verified: disassembly].
- Two equal ends would give a not-a-number direction; no caller with equal ends is known [inferred].
- Use: placing fence rails; no link to stutter or routing seen.

Possible EA bug, not tested in the game: the height offset of raised fences is lost on a floor height update.
- 0xC94550 answers 1.0 when the dword at 0xE0 and the byte at 0x151 of the fence pattern object are both not 0, else 0. 0xA6D9E0 (rails) and 0xA6DA80 (posts) pass it on, and 0xA6C6F0 (0xA6CB4A to 0xA6CB77) and 0xA6CBE0 (after 0xA6CF92) add it to the start height before they store the new model with 0x6F9AF0 [verified: disassembly].
- The update path 0xAA5270 (0xAA57FA), 0xA6D980, 0xA6D040 goes to 0xA6BF60 (rails) and 0xA6C1F0 (posts). Both call the same position function (0xA69790, 0xA69AB0) and give the result to 0x6F80C0 without that offset [verified: disassembly].
- Effect for the player [inferred]: such a fence, probably one that stands on a half wall, sinks by 1.0 until its models are made again. Not read: whether a rebuild always follows this update, what the byte at 0x151 means, and which edits start the update.

## Open point from l36g39: missing floor level object
0xA69790 uses the answer of 0xAA2430 without a test. No path was found where it is 0 and used; not a confirmed bug, and not ruled out for all paths:
- Level ranges agree after each change: 0xAE7A60 stores the new range of the lot renderer (0x68, 0x6C), then 0xAA5970 fits the floor renderers and stores the same range. In between, 0xC5B000 and 0xA71270 do not reach 0xA69790 by direct calls [verified by script on direct calls: `l36g39/w/reach.py`]. Virtual calls are not covered by that script.
- 0xAA35A0 and 0xAA3650 put a new object in the first pointer of each level they add, and 0xAA2430 with 1 returns that pointer [verified: disassembly]. It is 0 only when the allocation fails; 0xAA1710 is then called on 0 first [verified: disassembly].
- Load order: the step table at 0xAEB280 has the floor step (entry 3, 0xAEA974) before the fence step (entry 7, 0xAEAB95). The floor step makes the renderers for the whole range before the fence step adds rails (0xA71460, 0xA6D9E0, 0xA6C6F0, 0xA69790) [verified: disassembly].
- 0xA9E980 is called only for a level inside the range of the lot renderer, so a rail on a level outside it does not use the 0 [verified: disassembly].
- Unload order: 0xAE4980 clears the fence manager (0x248, at 0xAE4A95) before the floor manager (0x230, at 0xAE4B09) [verified: disassembly].
- Not read: a level added while the lot loads, and the second route to a rail, 0xA705C0 (0xA6DBA0) and 0xA6EA00 (0xA6E8D0, 0xA6E920).

## Facts from folder l36g40 (judged)
- Bits 12 to 30 of the dword at 0x44 of a scene model hold its draw distance class. 0x6FCC50 turns the class into a distance and stores the square at 0x48 of the model [verified: disassembly].
- 0xA6AB30 gives fence models the class 0x800000 or no class. The change of the byte at 0x430 of the object at 0x18 of the lot renderer triggers it (0xAE20AB to 0xAE20C9) [verified: disassembly]. That this byte is the map view state is [inferred].
- The height offset lead of `l36g39` holds in the code for posts too: 0xA6CBE0 adds its argument at ebp+0x18 to y, 0xA6C1F0 passes the point of 0xA69AB0 on unchanged [verified: disassembly]. The effect in the game stays [inferred]; not read: whether the models are always made again after it.
- Corrected: the float that 0xA6D040 passes to 0xA6C1F0 is argument 2 of 0xA6D980, from 0xAA57FA. It is not a result of 0xADD600, which returns no float. 0xA6C1F0 never reads it [verified: disassembly].
- 0xA69AB0 uses the answer of 0xAA2430 without a test, as 0xA69790 does (see the open point above). No path with 0 is known: undetermined, not a confirmed bug.
- Use: placing and showing fences; no link to stutter or routing seen.
- `blind/plain.py` removes names and strings, but not strings of the form {L'...'}. Fixed in the copy in `l36g41`.

## Facts from folder l36g41 (judged)
- An edge is stored in one direction only. 0xA6B830 and 0xA6BDD0 search both; 0xA6BDD0 removes the instance under the key that was found (0xA6BEB1 to 0xA6BEF0) [verified: disassembly].
- Rails with the same model key share one scene model per level; 0xA6BDD0 takes it out of the scene with its last rail (0xA6BEFC to 0xA6BF26) [verified: disassembly].
- Level number not tested: true for 0xA6B830 and 0xA6BDD0, while 0xA6C1F0 tests it (0xA6C24A) [verified: disassembly]. 0xA71270, called from 0xAE7A60 only, fits the records and the lowest level at 0x28 to the range of the lot renderer [verified: disassembly]. An edge outside that range would read a wrong record. No path that gets there is known: undetermined, not a confirmed bug.
- Lead for that point: while the counter at 0x78 is above 0, 0xA6F6B0 keeps messages in the list at 0x7C, and 0xA6F4A0 runs them later [verified: disassembly]. A level range that shrinks in between would make a kept message too old [inferred]. Not read: whether that order can happen.
- Null scene model at 0xA6BEEE: refuted as a bug for rails. 0xA6C6F0 already reads the new model (0xA6C974) before it stores it (0xA6CAD1), so a null would fail there first [verified: disassembly].
- Use: edits of a fence; no link to stutter or routing seen.

## Facts from folder l36g42 (judged)
- Layout of a level record (0x44 bytes): the hash map at 0 goes from a model key to a shared scene model, the hash map at 0x20 goes from a place key to a model key. Rails and posts use the same two maps. A rail key has bit 31 set (0xA694F0), a post key is 100*x + y without it (0xA6C060, 0xA6CBE0) [verified: disassembly].
- 0xA6C060 takes the shared model out of the scene with its last post, then calls 0xB2BA60 on the object at 0x254 of the lot renderer. That call comes only when a post was found [verified: disassembly].
- 0x6F8170 stores the highlight byte at 0x50 of the instance; the instance code hands it on as 1.0 or 0.0 (0x6F8670, 0x6F8EB0) [verified: disassembly]. How it looks on screen is not checked.
- Level number not tested in 0xA6C060 and 0xA6C360 [verified: disassembly]. Same point as in `l36g41`: a wrong level would read a wrong record and could crash [inferred]. No path is known: undetermined, not a confirmed bug.
- Null scene model at 0xA6C152: refuted as a bug. 0xA6CBE0 reads the new model (0xA6CDE4) before it stores it (0xA6CF28), and 0xA6C6F0 does the same for rails. The only other caller of the insert 0xA6BA80 is 0xA6BC90, which copies nodes of another map [verified: disassembly].
- 0x6F9AF0 sets the highlight byte of a new instance to 0 (0x6F9B4B) [verified: disassembly]. A rail that is removed and made again while highlighted would lose the highlight until the next message [inferred]. Cosmetic; whether a tool does this in that order is not read: undetermined.
- Use: edits of a fence and highlight messages; no link to stutter or routing seen.

## Facts from folder l36g43 (judged)
- The map at 0x2C of the fence manager goes from an edge (6 bytes) to its style key (16 bytes). Its lookup 0xA6B0F0 has two callers: the insert 0xA6C490 and 0xA6C5D0 [verified: script on direct calls]. 0xA6E960 clears it. No code that uses a stored style was found in 0xA6A000 to 0xA71700 [searched by script on the offset; a use in another form is not ruled out].
- Two entries for one edge (0xA6E8D0 does not look for the swapped edge): the missing test is there [verified: disassembly], but no sender that causes it is shown, and the stored style seems to be read by nobody. Refuted as a bug a player can see [inferred]; at most 24 bytes or so stay until the manager is cleared.
- Message 0x876E2ED with a style that is no fence: 0xA6C5D0 does nothing and 0xA6E8D0 still runs [verified: disassembly]. All three senders (0xB4D2E0, 0xB4F750, 0xD1F2D0) take the style from the wall graph for that edge, and 0xA6EA00 goes on only when a rail exists. So it needs a rail left over from an earlier fence; no path to that is known: undetermined, not a confirmed bug. Effect if it happens: the fence keeps its old design [inferred].
- Height offset lead of `l36g39`: the offset is missing on the path from 0xA6D980 [verified again: disassembly]. The effect (a raised fence sinks by 1.0 after a floor height update) stays [inferred]: undetermined, because the byte at 0x151 and a later rebuild are not read. 0xA94AB0 and 0xA97940 send the message 0x114765F7 [verified: disassembly].
- 0xA6D980 skips levels below 0, so rails in a basement are not refreshed by it [verified: disassembly]. No effect is known.
- Use: edits of walls, fences and floor heights; no link to stutter or routing seen.

## Facts from folder l36g44 (judged)
- 0x11EB8C0 holds 16 zero bytes in the exe. No instruction with its direct address writes to it; 0xD488CE and 0xD48942 only pass it to the compare 0x54DD80 [verified: script and disassembly]. A write through a pointer is not ruled out. The default fence key is at 0x11ED220, 0xF8E620 fills it with type 0x418FE2A [verified: disassembly].
- 0xC5BD00 answers 1 when the dword at 0xE0 of the style entry is not 0. 0xA6D9E0 and 0xA6DA80 pass on the same test [verified: disassembly].
- Bug lead, no null test: 0xA6D9E0 and 0xA6DA80 use the answer of 0xC8E800, which is 0 when the style and the default entry are both missing [verified: disassembly]. A crash would follow [inferred], but no way to lose the default entry is shown: undetermined.
- Bug lead, empty rail model key: 0xA6DA80 leaves out a post with an empty model key, 0xA6D9E0 has no such test, and 0xC92530 accepts a fence with an empty key at 0xA8 or 0xB8 [verified: disassembly]. The rail would be missing from the picture [inferred]. The packages were not searched for such a fence: undetermined.
- Use: loading a lot and edits of fences; no link to stutter or routing seen.

## Facts from folder l36g45 (judged)
- Record of 0x60 bytes for a rail or post (0xA69240): room number at 0, 0 for a rail or 1 for a post at 4, a byte at 8, the flag at 9, model key at 0x10, style key at 0x20, design keys at 0x30 [verified: disassembly]. The third argument of both rows gets the style key.
- 0xB4EAD0 makes message 0x53844C0: one entry of 8 bytes per fence edge (list at 0x10) and one of 16 bytes for each of its two end posts (list at 0x20). It sends it only when the first list is not empty [verified: disassembly].
- Bug lead, flag lost: message 0x53844C0 always gives flag 0 (0xA6EA5B, 0xA6EA8A), so a rail or post with flag 1 is made again without the flag, also when its room is the same [verified: disassembly]. 0xA705C0 can set it again, but only when 0xAA3340 finds the dword at 0x130 of its object not 0; whether this always follows the message is not shown. Player effect: undetermined.
- Bug lead, two ways to the room of a post: 0xB4EAD0 gives both end posts the room at the middle of the edge, 0xA6CBE0 stores the room at the post point (0xB499D0) [verified: disassembly]. Where the two differ, the post is made again on every such message [inferred]. Rails do not have this: 0xA696F0 uses the middle of the edge too [verified: disassembly]. How often it happens, and any player effect: undetermined.
- Bug lead, level: neither row tests the level number before it reads the level record [verified: disassembly]. 0xA705C0 leaves out levels below 0; no path with a wrong level is known: undetermined.
- Bug lead, swapped edge: 0xA6DBA0 finds the rail under the swapped key too and makes it again in the direction of the caller; 0xA69790 takes place and direction of the model from the order of the two points [verified: disassembly]. Whether a caller has the other order is not shown: undetermined.
- Use: room changes and the update in 0xA705C0; no link to routing seen.

## Facts from folder l36g46 (judged)
- Bug lead, new style with an old rail: 0xA6E8D0 stores the style first, then 0xA6C6F0 stops when a rail for the edge is there in either direction (0xA6C7C7, 0xA6C7F1). Message 0xB12E899D removes no rail before (0xA6ED08 to 0xA6ED35) [verified: disassembly]. The mechanism holds. The three senders are called through 0xC5C500 from 0xD2C710 and 0xD2DC30 (0xB4F390 and 0xB53CF0 also from 0xB54B60). Whether one runs for an edge that still has a rail depends on the placement test 0xD49550, which is not read: undetermined, player effect undetermined.
- Answer of 0xA6E8D0 always 1: verified, and both call sites ignore it. No effect.
- Two entries for one edge: the missing test for the swapped edge is verified, no sender that causes it is shown (see `l36g43`): undetermined.
- 0xA6E960 with no level records: refuted for the path in the draft. 0xA695A0 has one way out and it answers 1, so 0xAEA680 always goes on to 0xA71460, which makes the level records first when the deque is empty (0xA7148B) [verified: disassembly].
- 0xA6A620 leaves out levels below 0: verified. The only place in 0xA69000 to 0xA72000 that stores a new object at 0x40 of a level record is 0xA71126 in 0xA705C0 [verified: script on writes], and that function leaves out levels below 0 too (`l36g45`). Probably no bug [inferred].
- Use: build mode edits of fences and take down of a lot renderer; no link to routing seen.

## Facts from folder l36g47 (judged)
- Bug lead 1, rail left behind: message 0x512E9251 and 0xA6C5D0 take only a style that passes 0xC5BD30, 0xB12E899D also adds a rail for one that passes only 0xC5BD00 [verified: disassembly]. 0x57F85C2, which removes without a style test, has one sender, 0xB0D460, and that leaves out styles that pass 0xC5BD00 [verified: disassembly]. Whether a style can pass 0xC5BD00 and fail 0xC5BD30 is not shown; 0xC479B0 asks for the one and not the other, so the two overlap [inferred]. Undetermined, player effect undetermined.
- Bug lead 2, message 0x876E2ED for such a style: 0xA6C5D0 removes nothing, its answer is ignored, and 0xA6C6F0 stops at the old rail [verified: disassembly]. Only the design would stay old, the style does not change. Same open condition as lead 1: undetermined.
- Bug lead 3, stale style after 0x876E2ED without a rail: refuted for the three senders. 0xB4D6C9, 0xB4F958 and 0xD1F3C3 put the present style of the edge at 0x48 (0xC463E0, 0xB49500), so there is no new style to lose [verified: disassembly].
- Bug lead 4, snow on level 0: 0xA71680 leaves out levels up to 0, 0xA6AE10 leaves out only the first record [verified: disassembly]. 0xA71460 sets the first level (0x28) from 0x68 of the lot renderer (0xA71493), the lowest level by the test in 0xA694B0. So on a lot with a level below 0 the fences of level 0 get the fade and their snow does not [inferred]. Not seen in the game: player effect undetermined.
- Use: build mode edits of fences, lot fade; no link to routing or saving seen.

## Facts from folder l36g48 (judged)
- Snow scene objects: fence snow (constructor 0xA72340) and floor edge snow (constructor 0xA78F20) keep the level at 0x284 and the lot renderer at 0x28C. Slot 0 of the vtable 0x1068EF8 at 8 of the lot renderer is 0xAE71F0, which answers the entry of a level [verified: disassembly]. That the entry is the scene node of the level is inferred.
- Bug lead 1, limit without scale: 0xA71770 compares the cross product itself with 0.001, so a right angle between two steps of 0.03 counts as straight, and 0xA71850 moves the point by 0.002 times the step [verified: disassembly and arithmetic]. No caller tests the step length first [verified: 0xA71850, and 0xA75BB0 where it fills the list, 0xA76A44 to 0xA76B71]. The move is too small to see [inferred]. Player effect undetermined, none expected.
- Bug lead 2, move too small: for three points exactly in line with equal steps the move gets the product over 0.001 only when the step is above about 0.71 [verified: arithmetic]. Whether shorter steps in line occur, and whether they hurt the triangle step 0xB5CF10, was not checked: undetermined. The part about equal points is refuted: 0xB5CF10 looks each point up among the earlier ones (0xB58F90) and adds a random 0 to 0.01 to both parts of a repeated one (0xB5CFF3 to 0xB5D01D) [verified: disassembly and exe data 0x10357B0].
- Bug lead 3, lot renderer not tested for null at 0x28C: refuted. Both makers read the lot renderer before they store it: 0xA9D010 for the floor edge snow, 0xA705C0 for the fence snow [verified: disassembly].
- Use: snow on fences and floor edges when a lot is drawn; no link to routing or saving seen. Nothing was tested in the game.

## Facts from folder l36g49 (judged)
- Fence snow outline: 0xA75BB0 passes each closed outline to 0xA71850, which moves a point in line with the two before it by 0.002 times the last step, sideways. Then 0xB5CF10 makes the triangles. The vertices come from a second list with the unmoved points [verified: disassembly].
- Bug lead 1, move too small for short steps (from `l36g48`): the arithmetic stands, but the move cannot bend the snow. The moved list at [esp+48] is only read by 0xB5CF10 and then freed (0xA76F80) [verified: disassembly]. Whether 0xB5CF10 makes a poor or missing triangle from points still in line was not checked. Undetermined, no player effect shown.
- Bug lead 2, shader values at 0x25C and 0x260 never given back: refuted. 0x79B790 only looks up an entry of the shader library and answers it without adding a reference, so nothing is owed [verified: disassembly].
- Bug lead 3, double release in the destructors: refuted. 0xA71920 sets 0x250, 0x254 and 0x258 to 0, and 0xA72410 and 0xA79000 test them [verified: disassembly].
- Bug lead 4, fence snow lost after 0xA6A620: not shown. 0xAA3340 calls 0xA705C0 again when its flag at 0x130 is set and byte 0x15C is on [verified: disassembly]. That the job of 0xAA65B0 always sets the flag was not checked.
- Bug lead 5, missing null test in 0xD697A0: confirmed in the code, latent. For message 0xE616228 it reads 0x364 of the answer of 0xC62D40 at 0xD697DC with no test, and 0xC62D40 answers 0 for an unknown lot id or a lot whose slot 0x40 does not answer 1. The sender 0x789560 does not test the id either, while the job 0xAA6160 does test the same lookup [verified: disassembly]. The only two calls in the game scripts (EventLotMarker.cs:763, SeasonalLotMarker.cs:1009) pass the id of a lot object they already use [verified: decompiled code], so EA code is not expected to reach it [inferred]. An access violation is what a 0 would give; no in-game effect was shown.
- Use: snow on fences and floor edges when a lot is drawn, and when snow starts or ends; no link to routing or saving seen. Nothing was tested in the game.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane36-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Make the worktree (done 2026-12-25, kept for reference)
In the main checkout, Git Bash. Needs the branch `feature/fn-names-lanes23-38-1224` (local, or fetched from dev) and only reads the lane 23 worktree.
```
N=36; W=.claude/worktrees/fn-names-lane$N-1224
timeout 300 git worktree add -b feature/fn-names-lane$N-1224 $W feature/fn-names-lanes23-38-1224
mkdir -p $W/game-copy/names2
(cd .claude/worktrees/fn-names-lane23-1224/game-copy/names2 && tar -cf - --exclude='l23g*' --exclude=__pycache__ .) | tar -xf - -C $W/game-copy/names2
sed -i "s/fn-names-lane23-1224/fn-names-lane$N-1224/g" $W/game-copy/names2/*.py
```

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==36' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 36-1, folder `l36g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l36g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l36g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l36g1/prop0.txt > l36g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l36g1/prop0.txt l36g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l36g1/blind/out0.txt`.
7. Check `sha256sum -c l36g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l36g1/approved.txt`, one per line, then run `python addlane.py 36 l36g1`. Run it twice: the second run must change nothing.
9. In this file: state, disagreements, use (save, load, stutter, routing, clouding, memory, crash) and possible EA bugs. Commit the csv and this file only.

A row without agreement stays out of the csv and is listed here as open.

## Do not run
- `mk.py`: it overwrites grades in the shared lists. The old `add*.py` (not `addlane.py`), `gen*.py` and `doc*.py` write to shared lists or docs too.
- `run25.sh`, `tools/ghidra/names/count.py`, rows in docs/51 and the line in `docs/index.md`: for the merge only. `run25.sh` resets `docs/data` to HEAD.
- `lanes_new.py --more`: the lists are fixed.

## Limits
- Do not name functions outside your own list, also not callees: note them here.
- Addresses are those of the Steam exe 1.67; the EA exe 1.69 has others.
- `game-copy/names2` is a real copy (no junctions or links); the paths in all scripts point to this worktree. Never delete the worktree: the frozen proposals exist only there. Old text inputs are missing, so old batch scripts can fail.
- The exe and `facts2.tsv` in the main checkout are shared, read only. No decompiled code in git.

# Function names, lane 37: handoff (2026-12-24)

Branch `feature/fn-names-lane37-1224`, worktree `.claude/worktrees/fn-names-lane37-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 37 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 297, renderer 3. Names go only to `docs/data/fn-names-new-lane37.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

300 of these functions have a direct link (call, neighbour, same table) to a function of lanes 11 to 22. Before you start, look up the names those lanes gave by then, and do not name their functions.

## State
**Lane 37 is done (2026-12-25): 275 names and 25 skips, 300 of 300 rows.** Every row of the lane list has a name in the csv or a skip here. batch 37-1 is closed (folder `l37g1` gave 17, folder `l37g2` 8); batch 37-2 is closed (folders `l37g3` and `l37g4`, 12 each, and 0xA88250 from `l37g5`); batch 37-3 is closed with 24 (11 from `l37g5`, 12 from `l37g6`, 0xA8F930 from `l37g7`), 0xA8CF60 is skipped; batch 37-4 is closed with 21 (9 from `l37g7`, 12 from `l37g8`), 0xA90190, 0xA903C0, 0xA92680 and 0xA926E0 are skipped as templates; batch 37-5 is closed with 25 (rows 1 to 8 from `l37g9`, 9 to 16 from `l37g10`, 17 to 24 from `l37g11`, 0xA98330 from `l37g12`); batch 37-6 is closed with 25 (rows 1 to 5 from `l37g12`, 6 to 13 from `l37g13`, 14 to 21 from `l37g14`, 22 to 25 from `l37g15`); batch 37-7 is closed with 24 (rows 1 to 4 from `l37g15`, rows 5, 6 and 8 to 11 from `l37g16`, rows 12 to 19 from `l37g17`, rows 20 to 25 from `l37g18`; row 7, 0xAA03B0, is skipped as a template); batch 37-8 is closed with 23 (rows 1 to 6 from `l37g19`, rows 7 to 15 from `l37g20`, rows 16, 17, 19 to 22 and 24 from `l37g21`, row 25 from `l37g22`; rows 18, 0xAAAF70, and 23, 0xAAB610, are skipped as templates); batch 37-9 is closed with 25 (rows 1 to 8 from `l37g22`, rows 9 to 16 from `l37g23`, rows 17 to 24 from `l37g24`, row 25 from `l37g25`); batch 37-10 has 20 (rows 1 to 4 and 9 to 11 from `l37g25`, rows 12 to 17 from `l37g26`, rows 18 to 22 from `l37g27`, and rows 23 and 24 from `l37g28`; rows 5 to 8, 0xAB26B0, 0xAB26F0, 0xAB2780 and 0xAB27C0, are skipped as templates); batch 37-11 is closed with 21 (rows 4, 5, 7 and 8 from `l37g28`, rows 9 to 14 from `l37g29`, rows 15 to 20 from `l37g30`, rows 21 to 24 from `l37g31`, row 25 from `l37g32`); batch 37-12 is closed with 17 (rows 1 to 3 from `l37g32`, rows 4 to 7 and 10 from `l37g33`, rows 11 to 14 from `l37g34`, rows 15 and 18 to 20 from `l37g35`, row 25 from `l37g36`; rows 8, 9, 16, 17 and 21 to 24, 0xABB9B0, 0xABBCF0, 0xABD360, 0xABD500, 0xABFCA0, 0xABFCE0, 0xABFE80 and 0xABFF90, are skipped as templates). Each folder was judged by a fresh agent that wrote its own verdicts (`judge-verdicts.txt`) before it opened the draft; a separate second reader saw only the blind input (`blind/out0.txt`).

Folder `l37g36` (0xAC0090, 0xABFCA0, 0xABFCE0, 0xABFE80, 0xABFF90) is judged and added: 1 name, 4 skips. The judge wrote and hashed its own reading of all five (`blind/out0.txt`, 16cd57ce, same text in `out0.txt`) before it opened the draft; there was no separate second reader (the csv column says "blind second namer", that is the judge). `blind/in0.txt` held only 0xAC0090, so the judge read the other four with `b30/sq.py`. The name of the draft holds; the judge had Rect_AppendCornersAndGetBounds for the same action, and Polygon2D fits Polygon2D_GetBounds (0x7CDFC0, lane 16). No fact changed; only the mark at the start of the text was removed from `prop0.txt` (6a3cef03, the draft is `prop0-frozen.txt`, 15754bc0), because `addlane.py` writes it itself. `addlane.py` ran twice with the same result; `dup.py` and `near.py` not run.
- Skipped as templates, bodies and callers read [verified]; that they are EASTL source is [inferred]: 0xABFCA0 is a constructor of a byte vector (count, value, allocator), 0xABFCE0 adds a 16 byte entry at the end of a vector, 0xABFE80 takes storage for a vector of 8 byte entries and copies a range into it (only caller the vector assignment 0xAC1700), 0xABFF90 fills raw memory with copies of one vector (only caller the vector insert 0xACC670).
- The five skips of folder `l37g28` that no judge had read are read now and hold [verified]: 0xAB5AD0 removes the first entry of a deque of counted pointers, 0xAB5B60 fills and 0xAB5BF0 copies 16 byte entries into raw memory, 0xAB5C90 copies a range of a deque of counted pointers, 0xAB5F70 frees the storage of a vector of 8 byte entries with a pool.
- The four skips of folder `l37g25` that no judge had read hold too [verified]: 0xAB26B0 compares two ranges of 8 byte entries, 0xAB26F0 copies a range of a deque of 12 byte entries into raw memory, 0xAB2780 copies a range of 16 byte entries backward, 0xAB27C0 copies a range of a deque of counted pointers backward.

Folder `l37g35` (0xABD1C0, 0xABD720, 0xABDBD0, 0xABE150) is judged and added, 4 of 4, all game code. The judge wrote its own verdicts from the disassembly (`judge-verdicts.txt`, 23c8bfd7) before it opened the draft; there was no separate second reader, so `blind/out0.txt` holds the reading of the judge. Three names were the same in both; for 0xABD720 the judge had Lot_GetDisplayBoundsWithRoofs and kept the name of the draft, the action is the same. Corrected in the texts (`prop0-frozen.txt` c769f878 is the draft, `prop0.txt` b6b6f73d the corrected file): 0xABE150, list 0x204 (argument 1) also holds the lots under the object at 0xB0, the draft had it the other way round; 0xABD1C0, the roof search goes on down to the first level with a roof; 0xABD720, the directions of 0xAB2F00 and 0xAB2E30 are verified; 0xABDBD0 and 0xABD1C0 name 0xAC7F40 and 0xAB93F0 by address only. Skipped as library templates: 0xABD360 is a vector constructor (count, allocator) for 16 byte entries, filled with -1; 0xABD500 is a deque copy constructor for 12 byte entries. `dup.py` and `near.py` not run.

Folder `l37g34`: 4 accepted, 0 rejected, 1 name and 2 texts changed: 0xABBF40, 0xABC880, 0xABCAA0, 0xABD0F0. The judge wrote and hashed its own verdicts (`jw/verdict0.txt`, 1fcefb21) before it opened the draft; `out0.txt` is that text. No outside second reader. None is library code.
- Name changed, 0xABD0F0: Lot_SetCameraAboveGround is now Lot_SetContentsShown. The old name rested on an [inferred] meaning and did not fit the sender 0xAE4E80, which always gives 1; the function shows or hides the objects, fades the flagged ones and tells the lot renderer.
- Text changed, 0xABBF40: the option test 0xC88D80 is product bit 0x8000 (EP8, Seasons, ProductVersion.cs), and 0x320 is set by 0xACD140 when the greenhouse part at 0x31C comes or goes in build mode [verified].
- The judge's own names differ in words (Lot_OnExitBuildBuy, Lot_SetPositionAndYaw, Lot_SetInteriorShown). 0xABBF40 also runs outside build mode (0xAC3680, 0xABCA60); the name holds for its message and for clearing 0x3A5, the text names the others.
- Sums after judging: `prop0.txt` 9318e94d; the draft stays in `prop0-frozen.txt` (13bfa928). The new name was searched in 86 refs, not found. `dup.py` and `near.py` not run.

Folder `l37g33`: 5 accepted, 0 rejected, no name and 4 texts changed: 0xABAC80, 0xABB390, 0xABB7D0, 0xABB830, 0xABBF00 (plus 2 skipped, below). The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (cf371b8e, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (0d32da52), changed one in `prop0.txt` (8f030d8e). No name changed, so the double check of the drafter still holds; the judge did not repeat it. `dup.py` and `near.py` not run; `addlane.py` was run once.
- Changed text, 0xABAC80: 0xABE150 also calls it when the box of the new place holds the other box, with the arguments swapped (0xABE597 to 0xABE5C0) [verified]; the draft said it does not.
- Changed text, 0xABB390: bit 1 at 0xA8 of the catalog record is "stays after evict" (0x785C61, World_StaysAfterEvict, reads the same bit) [verified].
- Changed text, 0xABB7D0: below level -1 0xACFF90 always answers 1 [verified].
- Changed text, 0xABBF00: 0xA48B40 is a call, not a jump [verified]; that 0xABAAD0 drops the impostor resources is [inferred].
- Skipped as templates: 0xABB9B0 writes one 16 byte value to all entries of one level of a flat 3D array, 0xABBCF0 takes the storage of a list of 8 byte entries (pool up to 0x20 bytes, else the heap) and sets begin, end and capacity. The bodies have nothing of the game in them [verified]; that they are library code is [inferred].
- The judge's own verdicts have the same actions; names differ in words (Quad2D_OverlapsQuad, Lot_CalcBuiltLotWorth, ObjectLayer_LevelHasOtherList).

Folder `l37g32`: 4 accepted, 0 rejected, no name and 2 texts changed: 0xAB9010, 0xAB9230, 0xABA470, 0xABAC40. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (7afb6834, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (3f4e426f), changed one in `prop0.txt` (d7367dd6). No name changed, so the double check of the drafter still holds; the judge did not repeat it. `dup.py` and `near.py` not run; `addlane.py` was run once.
- Changed text, 0xABA470: bit 0x4000000 at 0x98 of the catalog record marks a shell object: 0xB061C0 tests the same bit, and 0xACD140 stores such an object at 0x2E8 [verified]. That the number at 0xE8 is the count of its levels is [inferred].
- Changed text, 0xAB9230: the wall drag tool calls 0xABD060 too (0xD3C520, called from its slot 23 0xD3C750) [verified].
- The judge's own verdicts have the same actions; names differ in words (Lot_GetRoughGroundNormal, Lot_GetFloorWorldHeight, Lot_GetObjectTileBounds).

Folder `l37g31`: 4 accepted, 0 rejected, no name and no text changed: 0xAB8660, 0xAB8960, 0xAB8A20, 0xAB8C40. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (f1852965, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Draft in `prop0.txt` and `prop0-frozen.txt` (7795712b, the same file). The judge's own verdicts have the same four names and the same actions. No name changed, so the double check of the drafter still holds; the judge did not repeat it. `dup.py` and `near.py` not run; `addlane.py` was run once.

Folder `l37g30`: 6 accepted, 0 rejected, no name and 2 texts changed: 0xAB7A80, 0xAB7C50, 0xAB7D00, 0xAB7DC0, 0xAB7E50, 0xAB7FB0. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (a477bb3f, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (5dedfcfb), changed one in `prop0.txt` (969f261a). No name changed, so the double check of the drafter still holds; the judge did not repeat it. `dup.py` and `near.py` not run; `addlane.py` was run once.
- Changed text, 0xAB7A80: its caller 0x8081C0 does not test the level. Its third argument picks this function or the plain floor height (0x80821D); 0x809930 passes 0 at 0x809D93 and 0x80A0D0 and 1 at 0x80A118 and 0x80A15E [verified].
- Changed text, 0xAB7FB0: the kinds fit the managed UI enum DeckType: 0xD16010 maps its modes to 1 to 9, and 3 is the pool in Lot_IsPointInPool. That it is the same enum is [inferred].
- The judge's own verdicts have the same actions; names differ in words (Lot_TileHasFloorFeatures for 0xAB7D00, Lot_GetTilePartsOfDeckKind for 0xAB7FB0).

Folder `l37g29`: 6 accepted, 0 rejected, 1 name and 2 texts changed: 0xAB69F0, 0xAB6B20, 0xAB7270, 0xAB7320, 0xAB73A0, 0xAB74C0. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (f6d6bd68, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (562a937f), changed one in `prop0.txt` (f96c2f2b). `dup.py` and `near.py` not run; `addlane.py` was run once.
- Changed name, 0xAB69F0: Lot_SendHasPublicRooms became Lot_SendHasShellOrPublicRooms: 0xAFFD80 answers 1 for a shell object at 0x2E8 alone too [verified]. The changed name is not in the name files of the 88 refs (exact, with a control that was found).
- Changed text, 0xAB74C0: the floor test is also left out for level 1 when the point is on level 1 itself, but only on the lot of subtype 0x50 (0x6243D0, jump at 0xAB780C) [verified].
- The judge's own verdicts have the same actions; names differ in words (Lot_SendIsApartmentChanged, Lot_OnTerrainHeightChanged, Lot_LocalPointToTerrain, Lot_GetNearestLevelAtPoint).
- Older row in other branches, for the merge: 0xAB69F0 has an empty name in three refs; it took back Lot_PostLotSizeMessage as unproven. The row here rests on the code of 0xAFFD80 and of the listener 0xC340E0 [verified].

Folder `l37g28`: 6 accepted, 0 rejected, no name and 3 texts changed: 0xAB58E0, 0xAB59F0, 0xAB5DB0, 0xAB5F00, 0xAB5FC0, 0xAB6730. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (c1b536d5, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (45aade65), changed one in `prop0.txt` (69bc15af). No name changed, so the double check of the drafter still holds; the judge did not repeat it. `dup.py` and `near.py` not run; `addlane.py` was run once. Skipped by the drafter as library templates, not read by the judge: 0xAB5AD0, 0xAB5B60, 0xAB5BF0, 0xAB5C90 and 0xAB5F70.
- Changed text, 0xAB58E0: its only caller passes the level itself, see the bug below.
- Changed text, 0xAB5FC0: the correction for the middle of the footprint is made only when 0xAFD690 answers 0 (angle an even number of steps of 45 degrees) and 0xB016A0 answers 0 [verified].
- Changed text, 0xAB6730: 0x436FEE4C is the managed lot export type (kLotExportResourceID, 1131408972) [verified].
- Difference, 0xAB5FC0: the judge's own verdict had that angle test the wrong way round (odd steps). The jumps at 0xAB629E and 0xAB62B4 skip the correction when the answer is not 0 [verified, read again].
- The other verdicts have the same actions; names differ in words (TileByteGrid_LevelHasOtherValue, Lot_OnEnterBuildBuyMode, Lot_GetTileWallObjectCount, Lot_SaveThumbnailToDb).
- Older row in other branches, for the merge: 0xAB5F00 has an empty name in two refs; it took back the same name, Lot_GetTileObjectCount, as unproven. The row here rests on the code: 0xAC3720 looks up each entry as an object id [verified].

Folder `l37g27`: 5 accepted, 0 rejected, 1 name and 5 texts changed: 0xAB4C60, 0xAB5530, 0xAB55F0, 0xAB56F0, 0xAB5740. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (b2c10c15, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (6fa9ad21), changed one in `prop0.txt` (e18c287d). The five names and addresses were searched in the name files of 87 refs, naming branches and master (exact, with a control that was found): no name belongs to another function. `dup.py` and `near.py` not run; `addlane.py` was run once.
- Changed name, 0xAB5740: TileBlockGrid_GetTile became TileGrid_GetTileRecord, the class word of the accepted rows 0xA941E0, 0xA942C0, 0xA96740 and 0xA96800. It is a member of the game's own grid (4 by 4 blocks with a shared value), not library code, so it is not skipped like 0xAB26B0. Its text had the fields 0x20 and 0x24 written like constants.
- Changed text, 0xAB4C60: larger on each side is right only for a footprint that is not turned, see the bugs below.
- Changed text, 0xAB55F0: the list at 0x120 of the partition manager is the public rooms (tag of 0xB51E30) [verified], so mode 2 leaves only the rooms that are not public. This settles the open question about the hidden rooms in the facts of folder l37g25.
- Changed text, 0xAB56F0: 0xACB2C0 takes the land worth off only for a lot without a shell object and public rooms, and not below 0 [verified].
- Changed text, 0xAB5530: small, the words for the room marker stay [inferred].
- The judge's own verdicts have the same actions; names differ in words (QuadXZ_ExpandOutward, Lot_GetBuildableShell, Lot_UpdateBuildAreaLimit, Lot_GetLandWorth, TileGrid_GetTileRecord16).
- Older rows in other branches, for the merge: `fn-names-regrade-lots.csv` (`feature/fn-names-regrade-lots-1224` and `feature/fn-names-chain-lots-1224`) has 0xAB56F0 and 0xAB5740 with an empty name; it took back Lot_GetEmptyLotWorth and LotTileGrid_GetCell because no own string or game test proved them. The rows here rest on the code: 0xAB56F0 is what the script call World_GetEmptyLotWorth jumps to (0x788221), and it reads LotWorthPerUnitLandArea [verified].

Folder `l37g26`: 6 accepted, 0 rejected, no name and 3 texts changed: 0xAB2C50, 0xAB3110, 0xAB31E0, 0xAB32B0, 0xAB3330, 0xAB4680. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (7b07a6a4, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (a7bed6a7), changed one in `prop0.txt` (d6d7b691). The six names and addresses were searched again in the name files of the naming branches and master (exact, with a control that was found): no name belongs to another function. `dup.py` and `near.py` not run; `addlane.py` was run once.
- Changed text, 0xAB31E0: the sorted list at 0xA8 of the partition manager is SunnyRooms (0xB50B10 writes that tag at 0xB4, behind the three pointers, as for the other lists) [verified]. That the function hides the inside of a lot is [inferred].
- Changed text, 0xAB3110: that 0x271 says that the view is above the ground of the lot is [inferred].
- Changed text, 0xAB3330: marks the lot as changed is [inferred].
- The judge's own verdicts have the same actions; two names differ in words (Lot_FadeDetailObjects, Lot_SetObjectDetailVisible). The word detail was wrong: the distance test in 0xABDBD0 only asks if the view moved since the last test (0x280) [verified].
- Older rows in other branches, for the merge: `fn-names-regrade-lots.csv` (`feature/fn-names-regrade-lots-1224`) has 0xAB32B0 and 0xAB3330 with an empty name; it took back Lot_SetRef70IfEmpty and Lot_SetBuildBuyEnabled because no own string or game test proved them. The rows here rest on the code: 0xACBF50 stores a DatabasePackedFile at 0x70, and the only caller of 0xAB3330 is the script call for the build and buy flag [verified].
- Note for the merge, 0xC89F20 (lane 9, Object_UpdateHiddenFlagForLot): bit 0x20 set means shown, not hidden; 0x95FC50 reports shown only when all of 0x39 are set [verified; that the report means shown is inferred].

Folder `l37g25`: 8 accepted, 0 rejected, no name and 3 texts changed: 0xAB21B0, 0xAB2370, 0xAB23B0, 0xAB2420, 0xAB2450, 0xAB2970, 0xAB2A00, 0xAB2B80. The judge read the blind input, its own listings and the code round the callers and wrote its verdicts to `out0.txt` (16cd357c, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (84cb7128), changed one in `prop0.txt` (8b0b32f9). No name changed, so the double check of the drafter still holds. `dup.py` and `near.py` not run; `addlane.py` was run once, not twice. The four skipped templates were not read by the judge.
- Changed text, 0xAB21B0: 0, 8, 0x10 and 0x18 are the places of the points in the input; the output is at 0, 4, 8 and 0xC [verified].
- Changed text, 0xAB2A00: the database is the one at 0x84 of the world manager (0xC605C0); the word memory was not shown. 0x364 has no zero test and the answer of 0xAE0560 is not used [verified].
- Changed text, 0xAB2B80: the answer is 1 also when 0xA94AB0 refuses the corner [verified].
- Difference, 0xAB2450: the judge's own verdict was wrong. It said that the search starts at the level of the point (Lot_HasRoofAtOrAbovePoint). The draft is right: 0xAB247B writes the lowest level 0x17C over the copied level [verified, read again]. 0xB96380 answers 0 for a level below 0 (0xB964D6) [verified].
- The other verdicts have the same actions; names differ in words (Quad2D_GetBounds, Lot_IsAreaRestricted, Lot_IsAreaKindAllowed, Lot_HasRoofAtPoint for 0xAB2420, Lot_RebuildHolidayLightsModel, Lot_SetTerrainHeight).

Folder `l37g24`: 8 accepted, 0 rejected, 1 name and 2 texts changed: 0xAB05F0, 0xAB1900, 0xAB1950, 0xAB19A0, 0xAB19F0, 0xAB1CF0, 0xAB1EB0, 0xAB1F90. The judge read the blind input and its own listings and wrote its verdicts to `out0.txt` (236a7bfb, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder (the csv column says "blind second namer", that is the judge). Frozen draft in `prop0-frozen.txt` (da04cfd4), changed one in `prop0.txt` (77200acd). `dup.py` and `near.py` not run.
- Changed name, 0xAB1CF0: `Lot_RegisterMessageHandlers`, was `Lot_OnLoaded`: Lot_Load calls it (0xACF848) right after the floor manager is loaded and then goes on with other load steps, so it is not the last step [verified]. The changed name has no double in the name files of 87 refs (exact `git grep -w` with a control). Its purpose text is changed too.
- Changed text, 0xAB05F0: after 0 the backup is deleted, 9 and 0xA leave before both the restore and the delete, and the answer of the commit is not used [verified].
- The judge's own verdicts have the same actions; names differ in words (vertex for corner, Lot_TilePartHasPondEdge for 0xAB19F0, Lot_ResetRouting for 0xAB1EB0, Lot_Init for 0xAB1CF0).

Folder `l37g23`: 8 accepted, 0 rejected, no name and 3 texts changed: 0xAAD2A0, 0xAAD5B0, 0xAAEAC0, 0xAAEC10, 0xAAED80, 0xAAF0F0, 0xAAF160, 0xAAF2E0. The judge read the blind input and its own listings and wrote its verdicts to `out0.txt` (b8ed901e, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder. Frozen draft in `prop0-frozen.txt` (c737caf2), changed one in `prop0.txt` (f14204f4). The draft notes have the double check over 88 refs; the judge searched only HEAD and master (with a control). `dup.py` and `near.py` not run.
- Changed text, 0xAAD2A0: the parts of the key, and what the first byte and the number are (byte order, version).
- Changed text, 0xAAEAC0: the dot is the last one; 0x83AEC0 searches from the end [verified].
- Changed text, 0xAAF2E0: the thumbnail use is shown, 0xD57B90 lists the keys of the database for the thumbnail manager [verified].
- The judge's own verdicts have the same actions; two names differ in words (SimStorage_SetFolderForCurrentGame for 0xAAEAC0, OpenSaveWorldDb for 0xAAF2E0).

Folder `l37g22`: 9 accepted, 0 rejected, 1 name and 2 texts changed: 0xAAB790, 0xAAB9E0, 0xAABA10, 0xAABA40, 0xAABEE0, 0xAABFF0, 0xAAC6B0, 0xAACCE0, 0xAACD80. The judge read the blind input and the listings and wrote its own verdicts to `out0.txt` (6e4039e2, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder. Frozen draft in `prop0-frozen.txt` (ad490506), changed one in `prop0.txt` (64a6c3d6). `dup.py` and `near.py` not run.
- Changed name, 0xAABFF0: `DataPackage_RestoreBackupAndClose`, was `DataPackage_CloseAndRestoreBackup`: the restore runs before the close, and that order is the fault. The changed name has no double (exact `git grep -w` over the naming refs and master, with a control). Its text now has the share mode.
- Changed text, 0xAAC6B0: the name of the text file, and what a failed read gives.
- Difference, 0xAABFF0: the judge wrote "missing resource" as a reason for the restore. The draft is right: when 0x7D8290 does not find the resource, 0xAADBEC and 0xAAE29C jump over the restore; it runs when the first read or the hash check fails.

Folder `l37g21`: 7 accepted, 0 rejected, 2 names and 3 texts changed: 0xAA99A0, 0xAAA360, 0xAAB070, 0xAAB3F0, 0xAAB490, 0xAAB530, 0xAAB650. The judge read the blind input and the listings and wrote its own verdicts to `out0.txt` (a2dae43c, same file in `blind/`) before it opened the draft; there was no separate second reader for this folder. Frozen draft in `prop0-frozen.txt` (fee725e0), changed one in `prop0.txt` (d5259c56). The two changed names have no double in the name files of 88 refs (one `git grep -w` with a control that was found). `dup.py` and `near.py` not run.
- Changed name, 0xAAB3F0: `GetUserDataFolder`, without the class word: no this, only the one caller is in the class.
- Changed name, 0xAAB650: `WorldManager_GetDatabase80`, was `LoadSaveManager_GetWorldDatabase80`: its only argument is the world manager and it reads nothing else.
- Difference, 0xAAB070: the judge took the bytes at 0x2D0 for leaves left on the trees. The draft is right: leaves on the ground (own tag DecreaseDensity, managed World_DecayLeavesImpl next to World_DropLeavesFromTreesImpl); the link of message 0x29DF1A51 to that script call is [inferred].
- Changed text only: 0xAA99A0 (the children are not saved after the early errors).

Folder `l37g20`: 9 accepted, 0 rejected, 5 names and 6 texts changed: 0xAA8A40, 0xAA9050, 0xAA9120, 0xAA91D0, 0xAA9370, 0xAA95C0, 0xAA9780, 0xAA9830, 0xAA9920. The judge wrote its verdicts (`judge-verdicts.txt`, dc6f003d) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of 87 refs (86 naming branch refs and master), for the drafted and the changed names and the addresses: one `git grep -w` over all refs with `-- 'docs/data/fn-names*'` ends in about a second and found only the positive control. `dup.py` and `near.py` not run.
- Changed names: FindLotById, WriteLotList, RemoveLot, RemoveLotById and RemoveAllLots are now LotLayer_FindChildById, LotLayer_WriteChildList, LotLayer_RemoveChild, LotLayer_RemoveChildById and LotLayer_RemoveAllChildren. A child can also be a layer: the reader 0xAAA190 gives the stored kind to 0xC64420, which makes a lot for 1 and a layer for 2 [verified].
- Changed text, 0xAA95C0: 0xC6FE10 is called with a key filter that holds only the world metadata type 0x6CE4804, not all resources of the old file [verified: 0xC6FEF8 on]; that the filter selects what is copied is [inferred].
- Changed text, 0xAA9050: 0xC71BB0 always gives 1, so the result is the answer of slot 0x24 [verified].
- The judge's own verdicts have the same actions (its class word was LayerObjMgr). The second reader agrees on the actions of all 9, but calls the children layers.
- The frozen draft is `l37g20/prop0-frozen.txt` (af25299b, the sum in `prop0.sha`); the corrected `prop0.txt` is 7a32ebe8.

Folder `l37g19`: 6 accepted, 0 rejected, no name and 2 texts changed: 0xAA5080, 0xAA5270, 0xAA6160, 0xAA63A0, 0xAA7AE0, 0xAA7C50. The judge wrote its verdicts (`judge-verdicts.txt`, 77c9a1a0) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 88 refs (exact names and addresses, git grep with a positive control; `dup.py` and `near.py` not run).
- Changed text, 0xAA6160: 0xABF130 does not add tile parts to the sets, it only looks them up (0xA4C750) and gives each exterior object a mark through 0x960E70 that says if all its tile parts are covered [verified; the body of 0x960E70 was not read].
- Changed text, 0xAA7C50: the second pass has eight cases (two straight and two diagonal lines, two sides each), not four; a diagonal with only its first half set is not made longer (0xAA8053 on) [verified].
- The judge's own verdicts have the same actions; its names differ in words only. The second reader agrees on the actions of all 6, with weak names. Its doubt about the key in 0xAA7AE0 is no fault: the lookup uses the opposite side on purpose.
- The frozen draft is `l37g19/prop0-frozen.txt` (97bfd2d9, the sum in `prop0.sha`); the corrected `prop0.txt` is 538c4731.

Folder `l37g18`: 6 accepted, 0 rejected, no name and 2 texts changed: 0xAA2870, 0xAA2B30, 0xAA2C30, 0xAA3850, 0xAA38D0, 0xAA3950. The judge wrote its verdicts (`judge-verdicts.txt`, 66a477ba) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 88 refs (naming branches, local and remote-tracking, and master; exact names and addresses, git grep with a positive control; `dup.py` and `near.py` not run).
- Changed text, 0xAA3950: byte 0x3D6 of the lot renderer is a copy of the houseboat byte 0x4BC of the lot (0xAE59BE) [verified]; the draft left the meaning open.
- Changed text, 0xAA2C30: the draft said that 0x698060 takes a random point; what is read shows only a point, so the word is gone.
- The judge's own verdicts have the same actions; its names differ in words only (SetTilePattern for 0xAA3950, which is the name of 0xAA0780).
- The second reader agrees on the actions of all 6, with weak names for 0xAA2C30 and 0xAA3950. For 0xAA3950 it had the compare 0xA8C810 the wrong way round: it answers 1 when the records differ, so 0xAA0780 gets the record when it is not the empty one [verified].
- The frozen draft is `l37g18/prop0-frozen.txt` (b6902210, the sum in `prop0.sha`); the corrected `prop0.txt` is 09204978.

Folder `l37g17`: 8 accepted, 0 rejected, 2 names and 3 texts changed: 0xAA1AC0, 0xAA21C0, 0xAA2220, 0xAA2260, 0xAA2330, 0xAA23B0, 0xAA2520, 0xAA2790. The judge wrote its verdicts (`judge-verdicts.txt`, 785acc87) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 86 naming branch refs and master (exact names and addresses, git grep with a positive control; `dup.py` and `near.py` not run).
- Changed names: 0xAA2330 is now UpdateCoveredTilesForSnow (was UpdateSnowTileFlags), 0xAA23B0 is UpdateCoveredTilesForWet (was UpdateWetTileFlags). The memory tags of the two job starters call the tile sets TilePartsCoveredByObjectFootprints (0x1063BC8, in 0xAA65B0) and TilePartsOccludedFromAbove (0x1063C30, in 0xAA6650) [verified], so the bit marks covered tiles, not tiles with snow. The word Wet, and what the shader does with the bit, are [inferred].
- Changed text, 0xAA1AC0: 0xAA4070 is a caller too; 0xAA1710 sets byte 8 and fills 0x104 (floors), 0x108 (exteriorfloors), 0x138 (CausticMap) and 0x13C (EP10_diveLotCaustics) [verified, byte 8 was inferred].
- 0xAA2220: the judge's own verdict and the second reader had the test the wrong way round. The draft is right: 0xA9DD10 skips specs with kind 1 (jump at 0xA9DD49) and clears the others [verified].
- The second reader agrees on the actions of the other 7, with weak names.
- The frozen draft is `l37g17/prop0-frozen.txt` (d8bf7549, the sum in `prop0.sha`); the corrected `prop0.txt` is 34874093.

Folder `l37g16`: 6 accepted, 0 rejected, 1 name and 2 texts changed: 0xA9FF20, 0xAA0180, 0xAA0400, 0xAA06F0, 0xAA0780, 0xAA0B10. The judge wrote its verdicts (`judge-verdicts.txt`, 8f47332f) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 86 naming branch refs, local and remote-tracking (exact names and addresses, git grep with a positive control; `dup.py` and `near.py` not run).
- Changed name: 0xAA0180 is now UpdateMustRemoveEdgeCounts (was CountHiddenOutlineEdges). The constructor 0xAA1DE0 makes the map at 0x70 with the tag LotRenderer/FloorRenderer/MustRemoveThicknessGeomEdges, and the set at 0x50 with ThicknessGeomEdges [verified].
- Changed text, 0xAA0180: 0xAA0780 also lowers the counts when the old pattern was empty, or when all four sides of a tile without a subset were counted (0xA9F080) [verified]. Bit 0 of byte 0xA3 comes from byte 0x85 of the quarter message (0xAA5305, through 0xAA3950) [verified], the pool answer in the sender 0xA9B660; that every sender means the pool is [inferred].
- Changed text, 0xAA0B10: 0xAA1300 passes bit 1 of byte 0xA2 to 0xA9D0D0 (0xAA1622 to 0xAA1634), which picks the shader value at 0x1182B60 from it [verified]. The name of that value and the look on screen are open.
- The second reader agrees on the actions of all 6, with weak class words (TileMesh). It also saw the missing geometry test in 0xAA0B10.
- The frozen draft is `l37g16/prop0-frozen.txt` (f6850ac6, the sum in `prop0.sha`); the corrected `prop0.txt` is af04a6f6.

Folder `l37g15`: 8 accepted, 0 rejected, 2 names and 3 texts changed: 0xA9E900, 0xA9E980, 0xA9EA10, 0xA9EBB0, 0xA9EEA0, 0xA9EEF0, 0xA9F020, 0xA9FCC0. The judge wrote its verdicts (`judge-verdicts.txt`, 310af0ec) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the naming branch heads (exact names and addresses, git grep; `dup.py` and `near.py` not run).
- Changed names: 0xA9E980 is now HasPlatformOffsetAt (was GetSpecFlag7At), its text too; 0xA9EA10 is HasPlatformOffsetAroundPoint (was HasSpecFlag7AroundPoint). 0xAA1300 passes bit 7 of byte 0xA2 to 0xA9D0D0 (0xAA1611 to 0xAA1634), which writes the shader value PlatformOffsetFactor from it (0xA9D23C, 0xA9D24F) [verified].
- Changed text, 0xA9EBB0: the draft had the opacity test the wrong way round. It draws nothing when 0x11C is below 0.3 (0xA9EBCB) [verified].
- Changed text, 0xA9FCC0: 0xA9FA50 clears byte 0x90 and makes the two edge models again [verified, was inferred]. Changed text, 0xA9E900: 0xAA1300 takes exteriorfloors for a room in the map at 0x98 [verified].
- The second reader agrees on the actions of all 8. It saw four edges in 0xA9FCC0 (the loop runs three times) and one tile in 0xA9EA10 (four tiles round a point).
- The frozen draft is `l37g15/prop0-frozen.txt` (7c2804e4, the sum in `prop0.sha`); the corrected `prop0.txt` is 5b4811cb.

Folder `l37g14`: 8 accepted, 0 rejected, no name and 4 texts changed: 0xA9DC70, 0xA9DDF0, 0xA9E580, 0xA9E640, 0xA9E700, 0xA9E7A0, 0xA9E7E0, 0xA9E830. The judge wrote its verdicts (`judge-verdicts.txt`, 8ade3cc8) before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the naming branch heads (`l37g13/dbl.py`).
- Changed texts: 0xA9DDF0 (0x0C and 0x54 are not copied; the resource references stay 0 without the service at 0x11D3C84), 0xA9E640 (output not written on a miss), 0xA9E7A0 (the word preset is [inferred]), 0xA9E7E0 (packed colour is now verified: 0x6A61A0 splits the value into four bytes and scales and weighs them).
- The judge's own verdicts differed from the draft in two places: 0xA9E7E0 as a material (0x6A61A0 shows a colour), 0xA9E7A0 as a side pattern (name kept, word marked).
- The second reader agrees on the actions; its reading of 0xA9DC70 as a job and of 0xA9E7A0 as a matrix comes from the missing context (the class of 0x1063558 is a fixup; 0xA9E030 uses the record as resource keys).
- The frozen draft is `l37g14/prop0-frozen.txt` (d7ccb878, the sum in `prop0.sha`); the corrected `prop0.txt` is 2ca1cba5.

Folder `l37g13`: 8 accepted, 0 rejected, no name and 1 text changed: 0xA9C680, 0xA9C770, 0xA9CCC0, 0xA9CF10, 0xA9CF90, 0xA9D5E0, 0xA9D990, 0xA9DA40. The judge wrote its verdicts (`judge-verdicts.txt`, 8ab7bdeb) before it opened the draft; the second reader saw only the blind input.
- Changed text, 0xA9D5E0: the reference at 0x80 is released and cleared only when its two low bits are 0, and with an empty key the floats and the flag keep their old values [verified].
- The second reader agrees on the action of all 8, with weak names (Material for the spec). It also found the overlap in 0xA9C770 and the unset bits in 0xA9DA40.
- The judge had the words at 0x50 and 0xA0 swapped. 0xAA3950 passes 0 with the default record and FFFE with a record made from a key as the word for 0xA0, and 0xAA0780 looks up the word for 0x50 in the maps at 0x98 and 0xB8 of the lot renderer [verified]. So pattern index at 0xA0 and room at 0x50 fit; the two words stay [inferred].
- Callers read in full: 0xAA0780, 0xAA0B10, 0xAA0D00, 0xAA06F0, 0xAA02A0, 0xA9D3C0; the others only round the call.
- The frozen draft is `l37g13/prop0-frozen.txt` (9e822211, the sum in `prop0.sha`); the corrected `prop0.txt` is 76c8cbe2.
- Use: draw calls, weak, not measured. Nothing for save, routing or clouding.

Folder `l37g12`: 6 accepted, 0 rejected, no name and 2 texts changed: 0xA98330, 0xA99EC0, 0xA9A6E0, 0xA9B660, 0xA9BAE0, 0xA9BC30. The judge wrote its verdicts (`judge-verdicts.txt`, 0452bc2e) before it opened the draft; the second reader saw only the blind input.
- Changed text, 0xA9B660: the second message needs a level above the lowest one that is not 0 (0xA9B8A5 to 0xA9B8B8), so basement levels count too; the draft said above 0. The text now also says that byte 0x87 stays 0 and that the area mask goes to the first message [verified].
- Changed text, 0xA9BAE0: 0xABCB80 gets (tile, 8, 0, FFFF) and clears bit 8 of the tile in the floor feature layer (lot 0x29C) [verified]; the draft left it open.
- The second reader agrees on the action of all 6. It did not see that 0xA99EC0 copies with a transform (0xA8D960 is not in its input), and it found the basement case of 0xA9B660. The wrong register at 0xA9B99C is not in `blind/out0.txt`: it was found by the judge (`judge-verdicts.txt`, row 0xA9B660), not by the second reader.
- Callers were read only round the call, except the bodies of 0xA9BEC0 and 0xA9C120 (cutout set and removed). The purposes in 0xA98330 and 0xA9BC30 that rest on 0xB1ABA0, 0xD238E0 and 0xD228F0 stay [inferred].
- The frozen draft is `l37g12/prop0-frozen.txt` (1667afa7, the sum in `prop0.sha`); the corrected `prop0.txt` is 0584d91d.
- Use: load (0xA99EC0, 0xA9A6E0), cost not measured. Stutter, weak: 0xA9B660 sends up to two messages at once per tile of a cutout [inferred]. Nothing for save, routing or clouding.

Folder `l37g11`: 8 accepted, 0 rejected, no name and 3 texts changed: 0xA962B0, 0xA965E0, 0xA96740, 0xA96800, 0xA975C0, 0xA97940, 0xA98130, 0xA98240. The judge wrote its verdicts (`judge-verdicts.txt`) before it opened the draft; the second reader saw only the blind input.
- Changed text, 0xA975C0: argument 2 is a table that turns resource keys into 16 bit numbers (0x7D7230, used by 0xAA67B0 and 0xA8EDF0), not a group. The groups are constants in the code [verified].
- Changed text, 0xA97940: the quarter message goes out when the high flag, the pattern index or the pattern record differs; the draft said the low flag [verified].
- Changed text, 0xA962B0: when the resource cannot be opened the result is byte 0x14 of the context, which can be 1 with an empty list [verified].
- The second reader agrees on the action of all 8. Its class word PagedByteGrid for 0xA96740 and 0xA96800 is its own; the names follow TileGrid of 0xA941E0.
- The callers were read only round the call, except 0xACEF70 and 0xA97360.
- The frozen draft is `l37g11/prop0-frozen.txt` (d739831e, the sum in `prop0.sha`); the corrected `prop0.txt` is 80d4391b.
- Use: save (0xA975C0 is the whole floor save of a lot, cost not measured), load (0xA962B0, 0xA965E0). Stutter, weak: 0xA97940 sends up to four messages per tile of a queued level at once, not measured [inferred]. Nothing for routing or clouding.

Folder `l37g10`: 8 accepted, 0 rejected, no name and 1 text changed: 0xA93C80, 0xA941E0, 0xA942C0, 0xA94AB0, 0xA94D30, 0xA95060, 0xA954C0, 0xA96040. The judge wrote its verdicts (`judge-verdicts.txt`) before it opened the draft; the second reader saw only the blind input. The drafter checked for doubles (`l37g10/dbl.py`); the names are unchanged since.
- Changed text, 0xA954C0: the draft had the argument reversed. Argument 0 goes on for every lot (jump at 0xA955B2); argument 1 goes on only for lots of subtype 0x50 or with byte 0x4B0 and without byte 0x4BC [verified]. Both callers of 0xAB2970 pass 1 (0xAC7ECC, 0xACB06D), so the path for 0 does not run [verified, callers by direct call].
- The second reader agrees on the action of all 8, also on the direction of the argument of 0xA954C0. For 0xA94AB0 it put the point before the height; the height is argument 1 and the point argument 2 (0xA94AB4, 0xA94B12) [verified].
- The frozen draft is `l37g10/prop0-frozen.txt` (296f7aa6, the sum in `prop0.sha`); the corrected `prop0.txt` is 1db4fdfb.
- Use: save, weak: 0xA93C80 does a hash lookup for each quarter of each tile when the pattern map is marked, not measured [inferred]. Memory, small: 0xA942C0, see below. Nothing for routing or clouding.

Folder `l37g9`: 8 accepted, 0 rejected, no name and 1 text changed: 0xA92C90, 0xA92DE0, 0xA931F0, 0xA93260, 0xA934B0, 0xA93590, 0xA93630, 0xA93B00. The judge wrote its verdicts before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 65 naming branch heads (`l37g9/dbl.py`).
- Changed text, 0xA93630: the room id of the message is now in the row (see the bug below) [verified].
- 0xA92DE0: the second reader took the 64 bit argument for a pattern id. It goes to 0x939560, the object search, and then to 0xAD37A0 as the object to leave out [verified].
- 0xA93B00: the judge's own verdict said that level 0 is not added to the physics world. Wrong: both branches meet at 0xA93BE1 [verified].
- The second reader agrees on the action of the other rows, with less detail for 0xA92C90 and 0xA93260 (their tables were not in its input).
- The frozen draft is `l37g9/prop0-frozen.txt` (b9af63ff, the sum in `prop0.sha`); the corrected `prop0.txt` is 599da675.
- Use: stutter, weak: 0xA95220 sends one message per quarter of every tile of the lot through 0xA93630, not measured [inferred]. Nothing for save, load, routing, clouding.

Folder `l37g8`: 12 accepted, 0 rejected, no name and 5 texts changed: 0xA913A0, 0xA91410, 0xA914A0, 0xA914C0, 0xA91520, 0xA916C0, 0xA91920, 0xA91DC0, 0xA92280, 0xA925E0, 0xA92880, 0xA92BD0 (one more, 0xA92280, got a single word). The judge wrote its verdicts before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the naming branch heads, local and remote-tracking (`l37g8/dbl.py`).
- Changed text, 0xA916C0: it does not take the first result of each kind. The loop goes on until it has one of both, so a later one of the same kind replaces the earlier (0xA917F0 to 0xA91855) [verified]. The judge's own verdict had this wrong too.
- Changed text, 0xA91920: the classes of 0xAD21A0 are settled. 0xAD2150 searches the vector at 0x120 of the partition manager, which 0xB51E30 fills (tag UpdatePublicRoomListImpl): 1 = public room, 2 = the rest, 3 = lot value 0x410 is 3 [verified].
- Changed text, 0xA925E0: 0xA924A0 opens a resource by key (type 0x92E36EA, group 0x2E32F3), not a chunk of the stream [verified].
- Changed text, 0xA914A0: quarters with different patterns give the empty record [verified; that index FFFF is never in use is inferred].
- Changed text, 0xA91DC0: the vector has the tag Lot/FloorResourceKeyMap/NonDeletablekeys (0xAA6A10) [verified].
- The second reader agrees on the action of the other rows; it gave no name for 0xA925E0 and low confidence for 0xA916C0 and 0xA92280, whose helper bodies it did not see.
- The frozen draft is `l37g8/prop0-frozen.txt` (b5a72df4, the sum in `prop0.sha`); the corrected `prop0.txt` is cfd71ef5.
- Use: save (0xA913A0 and 0xA92BD0 lead to the recount 0xA93C80 at the start of 0xA975C0, cost not measured). Nothing for stutter, routing, clouding.

Folder `l37g7`: 10 accepted, 0 rejected, no name and 7 texts changed: 0xA8F930, 0xA8F9B0, 0xA8FA80, 0xA8FC70, 0xA8FD20, 0xA8FF20, 0xA90440, 0xA90590, 0xA90850, 0xA90A50. The judge wrote its verdicts before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 65 naming branch heads (`l37g7/dbl.py`).
- Changed text, 0xA8FA80: the draft had the two arguments swapped. The tile is the first, the output the second (0xA8FA81, 0xA8FA88; caller 0xD11C10) [verified]. The second reader had it right.
- Changed text, 0xA90590: 0xA8FB20 passes all = 1 to 0xA8EBF0, so only a tile with pattern and low flag in all four quarters counts as floor [verified].
- Changed text, 0xA8F930: 0xACEB20 calls it each time, not only for a new floor manager [verified].
- Changed text, 0xA8FC70: a quarter that does not touch the corner counts too [verified].
- Changed text, 0xA8FF20: the [inferred] marks of the sealed notes are now in the row (third dword = type, may load resources during a save).
- Changed text, 0xA90A50: the filter is written out [verified]; that all these objects are trees stays [inferred].
- Changed text, 0xA8FD20: one count per tile quarter is now [verified], 0xA99460 adds size x * size z * levels * 4; the float at 0x58 as price stays [inferred].
- 0xA8F9B0: the judge first had a more general name (other cutout); the tag ShortIdToObjIdMap of the map at 0x1BC settles that the 64 bit id is an object [verified]. The second reader took it for a pattern id, it did not see the tag.
- The second reader agrees on the action of the other rows.
- The frozen draft is `l37g7/prop0-frozen.txt` (ff15eaf5, the sum in `prop0.sha`); the corrected `prop0.txt` is d58d545a.
- Use: load (0xA8F930), save (0xA8FF20, at the end of 0xA975C0, cost not measured). Stutter, weak: 0xA90440 starts at 1 each time [verified], not measured. Nothing for routing, clouding, memory.

Folder `l37g6`: 12 accepted, 0 rejected, no name and 3 texts changed: 0xA8E810, 0xA8E890, 0xA8E8D0, 0xA8E9B0, 0xA8EA20, 0xA8EAB0, 0xA8EB40, 0xA8EBF0, 0xA8ED20, 0xA8EF90, 0xA8F770, 0xA8F7C0. The judge wrote its verdicts before it opened the draft; the second reader ran after that and saw only the blind input. No doubles in the name files of the 65 naming branch heads (`l37g6/dbl.py`).
- Changed text, 0xA8EAB0: 0xA90850 looks the word up in the map at 0xD8 and copies the 0x40 byte pattern record; this was marked [inferred] and is now read [verified].
- Changed text, 0xA8F7C0: the branch that sets byte 0x115 never runs, see the bugs below [verified].
- Changed text, 0xA8ED20: only the place of the [inferred] mark. What the high flag means stays [inferred].
- 0xA8EF90: byte 0x4BC of the lot is the houseboat byte, read by the native World_IsHouseboatLot (0x788880) [verified].
- The second reader agrees on the action of all 12. For 0xA8F7C0 it did not see that the branch for byte 0x115 cannot run. Its class words (CellGrid, LayerManager) are guesses; the tags in 0xACF520 and 0xA9BA20 give FloorManager and buildable shell [verified].
- The frozen draft is `l37g6/prop0-frozen.txt` (f6ed8e7c, the sum in `prop0.sha`); the corrected `prop0.txt` is adb860be.
- Use: stutter, weak: 0xA8ED20 calls the long 0xAD37A0 four times per tile of a level; not measured [inferred]. Load: 0xA8F7C0. Nothing for save, routing, clouding.

Folder `l37g5`: 12 accepted, 0 rejected, 1 name and 3 more texts changed: 0xA88250, 0xA89F80, 0xA8C610, 0xA8C6B0, 0xA8CA70, 0xA8CC50, 0xA8CCE0, 0xA8D600, 0xA8E2E0, 0xA8E3C0, 0xA8E460, 0xA8E4C0. The judge wrote its verdicts before it opened the draft; the second reader saw only the blind input. No doubles in the name files of the 65 naming branch heads (`l37g5/dbl.py`, run again after the change; the drafter's copy still read folder `l37g4`).
- Changed name, 0xA8C6B0: now ..FreeUndersidePatternLayers (was ..FreeSecondPatternLayers). 0xA99EC0 fills 0x48 and 0x4C from content tagged floorPatternUndersideContents and floorUndersidePatternRotationContents [verified]. The same tags settle the underside in 0xA8E2E0.
- Changed text, 0xA8D600: an inner point below 0 gets settings 0x4C + 0x34 when 0xAD0D10 says yes; the draft said no (jump at 0xA8D77D) [verified]. The second reader had it right.
- Changed text, 0xA89F80: 0xA88110 and 0xA88190 were read [verified]; only the counting by 0xA88B20 stays [inferred].
- 0xA8E3C0: the second reader guessed that it clears the level, without the body of 0xA8CD90. That body only compares and writes nothing [verified].
- The second reader agrees on the action of the other rows. Its class words (Terrain.., BoxShape) are guesses; the FloorManager and ElevationLayer tags and the vtable 0xFEFD10 of 0x683120 decide [verified].
- The frozen draft is `l37g5/prop0-frozen.txt` (c8e65169, the sum in `prop0.sha`).
- Use: stutter, weak: 0xA89F80 rebuilds the whole mesh of a floor level for any change; not measured [inferred]. Nothing for save, routing, clouding.

Folder `l37g4`: 12 accepted, 0 rejected, no name or text changed: 0xA855B0, 0xA85680, 0xA856D0, 0xA85720, 0xA85770, 0xA858D0, 0xA86410, 0xA86600, 0xA86760, 0xA87080, 0xA87720, 0xA880C0. The judge wrote its verdicts first; the second reader ran after that and saw only the blind input. No doubles in the name files of the 65 naming branch heads (`l37g4/dbl.py`).
- 0xA87720: the second reader said that the diagonal byte counts when the light map values are equal. The code does the reverse: all equal gives always the first split, see the bugs below [verified].
- 0xA880C0: the second reader had the same action with low confidence and did not know the value; 0xA862E0 packs it as a height into the array at 0x258 [verified].
- The second reader agrees on the action of the other 10. Its class word LotTerrain is a guess; the constructor 0xA88790 and its strings give FloorGeometry [verified].
- Corrected row of folder `l37g3`: 0xA85450 is now FloorGeometry_WriteCenterVertexNormal (was ..Color). Its dword is the mean of four values of the array at 0x25C; 0xA88250 fills that from height differences made unit length, 0xA86540 unpacks it to a vector [verified]. `l37g3/prop0.txt` has the correction, the frozen draft is `l37g3/prop0-frozen.txt`.
- Use: stutter, weak: one lock and unlock of the vertex buffer per tile part at each rebuild of a floor level (0xA86760, 0xA87080, 0xA87720); cost not measured [inferred]. Nothing for save, routing, clouding.

Folder `l37g3`: 12 accepted, 0 rejected, no name or text changed: 0xA84500, 0xA84B90, 0xA84BE0, 0xA84C80, 0xA84D40, 0xA84DD0, 0xA84E20, 0xA850E0, 0xA85130, 0xA85180, 0xA85450, 0xA854C0. The judge wrote its verdicts first; the second reader ran after that and saw only the blind input. No doubles in the name files of the 65 naming branch heads (`l37g3/dbl.py`).
- 0xA84B90: the second reader swapped rotation and corner. The sum hides the order; the callers 0xA86760 and 0xA87080 pass the constants 0 to 3 as argument 4, so that is the corner [verified].
- 0xA850E0: the second reader saw one yes/no answer. The code returns 1 for FFFF0000 and FF for 0000FFFF, and 0xA87720 shifts the byte into the top of the colour, so the two differ [verified].
- 0xA85450, 0xA854C0: the second reader put the height as argument 4. It is argument 5 and argument 8 [verified from the raw listing].
- 0xA84BE0, 0xA85180: the second reader had the same action with low confidence and no meaning; grid and opaque come from the callers and 0xA89580.
- Use: memory (0xA84500, see the bugs below). Nothing for save, routing, clouding.

Folder `l37g2`: 8 accepted, 0 rejected: 0xA78800, 0xA80020, 0xA80F10, 0xA80F70, 0xA815C0, 0xA816E0, 0xA82D40, 0xA83020. No name was changed.
- Changed text, 0xA80020: the draft and the second reader both said that only the set quarters of a partly covered tile get a triangle. The code always adds all four; a set quarter gets the inverted key and is raised by 0.1875 (no jump past a quarter between 0xA80124 and 0xA808F3) [verified].
- Changed text, 0xA83020: the draft gave the float of the message as the new height; the function does not read it, so it is marked [inferred].
- The frozen draft is `prop0-frozen.txt` (36f2bd38, the sum in `prop0.sha`); the corrected `prop0.txt` is 7a4a5657.
- 0xA78800: the second reader gave no name (`unproven`) but the same action. The draw slot 0xA79080 supports the word opacity: it draws nothing when the float at 0x294 is about 0, writes the float to a shader constant, and the byte at 0x298 picks one of two shader sets [verified].
- 0xA82D40: the second reader said one layer; the code fills from the first to the last layer, both included [verified].
- Use: 0xA816E0 rebuilds the whole mesh of one level at once, with 0xA80020 per tile: a possible stutter source, not measured [inferred]. Nothing for save, routing, clouding or crashes.

Folder `l37g1`:
- Accepted: 0xA78650, 0xA78720, 0xA78780, 0xA79210, 0xA79870, 0xA79AC0, 0xA7AAB0, 0xA7E210, 0xA7E460, 0xA7E6A0, 0xA7EA60, 0xA7EB50, 0xA7EC90, 0xA7EF40, 0xA7F310, 0xA7FB60, 0xA7FE90. The second reader agrees on the action of all 17.
- 0xA78800 was rejected here for its class word and accepted in `l37g2`.
- Difference in the purpose only: the second reader guessed a sort key for 0xA7E210; the caller 0xA816E0 uses it as a lookup key [verified]. It also guessed room and level for the first two arguments of 0xA7FB60; 0xA7FE90 and 0xA8FBE0 show x and z.
- Use: stutter (0xA7F310, 0xA7FE90, mesh of 0xA79AC0 and 0xA7AAB0), memory (0xA7E460); nothing for save, routing, clouding or crashes.

## Next step
1. Nothing is left to draft or judge. Do not run `addlane.py` again for any folder. Left for the merge: the check for double names against the lanes that are not in this worktree, the notes marked "for the merge" in the State part (older rows with an empty name for 0xAB69F0, 0xAB5F00, 0xAB56F0, 0xAB5740, 0xAB32B0 and 0xAB3330, and the wrong word Hidden in the lane 9 name of 0xC89F20), and the steps under "Do not run" that only the merge does.

## Working folder
`game-copy/names2` is a real copy from lane 34 without its batch folders; the script paths point to this worktree. Helpers in `l37g1/w`, run in `game-copy/names2`: `show.sh N` (listings and callers of batch N), `pl.py ADDR..` (full plain listing with all pushes), `q.py b|k|v ADDR..`, `slots.py OFFSET VTABLE..`. `sym.py` and `claims.py` run in the worktree root.

## Facts and possible EA bugs from folder l37g36 (checked by the judge)
- No EA bug found. 0xAC0090 does not empty the point list first, but the list is empty at all four callers (0xAC8416, 0xAC9377, 0xAC9585, 0xB44BEE) [verified].
- The point list of 0xAC9230 has the tag "bounds", the lists of 0xAC8310, 0xAC9460 and 0xB44B00 the tag polyVertsTile [verified].

## Facts and possible EA bugs from folder l37g35 (checked by the judge)
- No confirmed EA bug. 0xABDBD0: 0x7CED40 can return 0 (0x7CED5F) and 0xABDBFB reads 0x60 of the result without a test [verified]; that this can crash without a camera is [inferred], no trigger known.
- 0xABDBD0: on a lot with a shell object the camera place at 0x280 is never stored (only 0xABDDA1 and the constructor write it in 0xAB0000 to 0xAD0000) [verified]. It stays at -100 for each part, so the shell test runs on every message instead of only after a move [inferred]. A cost, not a wrong result; not measured. The message comes only when the sender 0xAE4E80 can set 0x3C8, so one is waiting at most.
- 0xABE150: reads 0xB4 of the world manager (0xC) without a null test [verified], no trigger known. The entries of its lot list are not null (0xC66700 tests them) [verified].
- Not checked: which way the vector at 0x50 of the camera points, the meaning of the row from 0x961400, slot 0x40 of a roof, the meaning of 0xC4 of the world manager (other world functions add it to 0xC0 in the same way).

## Facts and possible EA bugs from folder l37g34 (checked by the judge)
- No confirmed EA bug. Weak point, 0xABC880: the loop at 0xABC920 reads 0x2C of each object in the list 0x14 to 0x18 without a null test [verified]; 0xAB4FD0 and 0xAB2870 test entries of the same list for null [verified]. That a null entry can exist, and would crash a lot export, is [inferred]; no trigger known.
- 0xABD0F0: with no message from the pool (0xAE00A0 gives 0) the code writes at 8 of null (0xABD1B0 jumps back to 0xABD15F) [verified]; same pattern as other senders, no trigger known.
- 0xABC880: a failed position read (-1) for the offset field is not tested, only the later seek [verified]; that the seek then fails and the export answers 0 is [inferred].
- Not checked: that 0xAC6D90 tests 0x328 and 0x334, that Lot_Load does the steps of 0xABCAA0 itself, 0x6829C0, the meaning of the component bit 0x11E90F8, who reads 0x270.

## Facts and possible EA bugs from folder l37g33 (checked by the judge)
- EA BUG, 0xABB390 with 0xACBD60 (World_GetUnfurnishedLotWorth): the worth of objects that stay after an evict is lost for lots with a shell object or public rooms. 0xABB390 adds it to 0x330 (0xABB4ED, cleared at 0xABB45A), but 0xACBD60 answers 0x420 + 0x350 + 0x34C for these lots (0xACBDD9 to 0xACBDE7) and reads 0x330 only for the other lots, where 0xAC6D90 fills it [verified]. In the code from 0xA40000 to 0xB70000 the only write to 0x34C of a lot is the 0 of the constructor (0xAC1C6C) [verified by a search of direct offsets; a write through a pointer or a copy of the whole lot is not excluded]. That 0x34C was meant at both places in 0xABB390 is [inferred].
- Who reads the wrong number: Bin.cs:193 (household saved to the bin with packed furniture: its funds get this number, then at least 20000), MovingWorldsModel.cs:101 (test for the lowest funds to move) and the unfurnished value text in build and buy mode (BuildController.cs:3589, BuyController.cs:1334) [verified: read, not run]. NOT hit: Lot.GetUnfurnishedCost (Lot.cs:3727) counts in managed code from Cost, so buying, moving within a town and evicting do not use it; GetLotWorth is right too.
- What the player would see [inferred, not run]: on such a lot the unfurnished value is too low by the price of these objects in the private part, and a household put in the bin with packed furniture gets that much less money. Trigger known from the code, no game run.
- 0xABAC80 with an edge of length 0: the values become NaN and the answer is 0, no overlap [verified from the compare flags]; its caller always gives real corners of a lot at the new place, no trigger known.
- Not checked: the meaning of the float 0x11CDDA8, readers of 0x340 and 0x344, which objects have the evict bit.

## Facts and possible EA bugs from folder l37g32 (checked by the judge)
- Lead, 0xAB9010: on a tile that is not level the vector is always (0.5, 0.7071, 0.5), whatever way the ground slopes [verified]. That light or tilt is wrong for the users that copy the whole vector (0x95C267, 0x95D3E3, 0xB60B3A) is [inferred]; a simplification on purpose is as likely. No visible effect shown.
- Lead, 0xABA470: a footprint polygon adds its level to the raw level of the object, not to the one where 7FFFFFFF was made 0 (0xABA819 reads what 0xC89590 gave) [verified]. An object with level 7FFFFFFF and a polygon with offset 0 would be listed on all levels from 0 up to the highest [verified arithmetic]; that such an object gets here is not shown, no trigger known.
- 0xAB9230 with the byte 0x358 set ignores point and level [verified]. The tools that set it also clear it (slot 24, some in slot 2) [verified: the writes]; no stuck height shown.
- Use: 0xABA470 fills the object lists of the tiles when an object is added (0xACD140); nothing for save, load, stutter or crashes shown.

## Facts and possible EA bugs from folder l37g31 (checked by the judge)
- No EA bug shown. Lead, 0xAB8660: it puts height 0 through the inverse of a full 3D transform [verified]. If a houseboat is shown tilted, x and z are off for a point at another height, and 0xC68A40 could pick the wrong lot at the edge of a boat [inferred]; that the transform tilts at all is not shown.
- 0xAB8C40 walks all objects of the object service to find the Sims of one lot, once per call [verified]. That this costs a visible hitch is [inferred], not measured.
- 0xAB8C40 skips the shell object and model flag 0x20000000 in its own list; the callback 0xAB8BB0 for the Sims does not test the flag [verified]. No effect shown.
- Use: 0xAB8C40 is a possible stutter lead (above); nothing for save, load or crashes shown.

## Facts and possible EA bugs from folder l37g30 (checked by the judge)
- No EA bug shown. Lead, 0xAB7A80: on a lot of subtype 0x50 or with the byte 0x4B0 the larger of terrain and sea height replaces the floor height (0xAB7B5C to 0xAB7B94) [verified], so a floor above the water does not count in the slope test. If that is wrong or on purpose is not known.
- 0xAB7E50 ignores the flags of the script call; the managed side asks only for Puddle, so no effect [verified].
- The flag layer 0x29C holds FloorFeatureFlags (1 puddle, 2 burnt, 4 rain puddle, 8 leaves), the layer 0x2A0 the puddle mask of each tile [verified].
- 0xAB7C50 tests the puddle mask also when only another flag hit [verified]. The drafter found no effect, because the mask is FFFF for a tile without a puddle (not checked by the judge).
- Use: 0xAB7A80 is under the lot footprint 0x809930 of the routing; nothing for save, load, stutter or crashes shown.

## Facts and possible EA bugs from folder l37g29 (checked by the judge)
- EA bug in the code, 0xAB69F0, 0xAB6B20 and 0xAB7320: when the message pool 0xAE00A0 answers 0 they set the message pointer to 0 and then write through it (0xAB6A2A, 0xAB6CC5, 0xAB736B) [verified]. A crash there when memory is out is [inferred]; no trigger shown.
- Open: with the floor test 0xAB74C0 asks 0xAD0A50 about the level under the answer, while 0xAB78B0 passes its level plus 1, so it asks about the level of the answer itself [verified]. If one of the two is wrong is not known; 0xAD0A50 was not read to the end.
- 0x420C89B, the message of 0xAB7320, stands nowhere else in the exe [verified], so perhaps nobody listens [inferred].
- Use: 0xAB74C0 is under Route_PlanFromPoint through 0xADD7A0 (draft, not checked by the judge); nothing for save, load, stutter or crashes shown.

## Facts and possible EA bugs from folder l37g28 (checked by the judge)
- EA bug in the code, 0xABC730 (is a level of the lot empty): at 0xABC7F6 it asks 0xAB58E0 about the deck and foundation grid 0x2A4 with the level itself, but that grid counts from the lowest level 0x17C: 0xAC53C0 subtracts it before each use, and 0xABC730 itself passes the subtracted number for the grid 0x2D0 [verified]. On a lot with a basement the test reads a level that is too low by the number of basement levels. 0xACF080 drops empty levels from the top with this answer, called by 0xACF170 (load) and 0xACF0C0 [verified], so a top level with only a deck or foundation can be dropped, or an empty one kept; the effect in the game is [inferred], not seen. Lots without a basement are not hit.
- 0xAB5FC0 can answer 0 (resource, version or key lists not read), but 0xACE4A0 does not test it and answers 1 [verified]: a lot would be placed without its objects and without an error [inferred].
- 0xAB5FC0 sets bit 0x10 on parents too and clears it only for the ids of the list [verified]; whether a parent outside the list exists is not known.
- Use: 0xAB6730 is part of the lot save slot; nothing for stutter or crashes shown.

## Facts and possible EA bugs from folder l37g27 (checked by the judge)
- EA bug in the code, 0xAB4C60: each point moves in x only by the x part of the unit edge 0 to 3 and in the other direction only by that part of the unit edge 0 to 1. The body run in an emulator with a margin of 2: right at 0 and 180 degrees, 1.73 at 30, 1.41 at 45, no move at all at 90 degrees [verified]. 0xD40950 turns its corners with the matrix at 0x100 before the call, so turned input reaches it [verified]. The margin is 0.5 in 0xD40950 and 0xC692F0, so an overlap test of a turned lot misses up to half a unit; the effect in the game is [inferred], not seen.
- 0xAB5530 leaves the rectangle and the marker as they were when there is no shell object, and 0xAEA680 does not use the answer [verified]. Harmless if the readers test the id first [inferred].
- Use: none for save, load, stutter or crashes shown.

## Facts and possible EA bugs from folder l37g26 (checked by the judge)
- No EA bug found. 0xA48CC0 keeps the database pointer from 0x70 over the unload without a reference of its own; it calls the unload with 0, so 0xC71A90 does not take the database out of the manager, it only drops the reference of the lot [verified]. That the manager still holds one is [inferred], so this stays a question.
- 0xAB3110 asks each object for the component of 0x11ECF08 and does not use the answer [verified]; a small waste on each change of 0x271.
- Use: none for save, load or stutter shown. 0xAB3110 and 0xAB8C40 walk all objects of a lot when 0x271 changes [verified].

## Facts and possible EA bugs from folder l37g25 (checked by the judge)
- 0xAB2A00, holiday lights of a lot: with the enable byte set the object at 0x364 is used without a zero test (0xAB2A68); 0xAE0560 adds 0x370 and 0xADAD20 reads 0x2C of that, so a missing object faults at address 0x39C when there is a database [verified]. The sister 0xAB2A90 tests 0x364 first [verified]. No trigger shown: that a lot can have a roof manager and no renderer at that time is [inferred].
- 0xAB2A00: slot 0x38 is called for the old model before the new one is made, and the answer of 0xAE0560 is dropped [verified]; no lights model after a failure is [inferred], as is that the slot deletes.
- 0xAB2B80: x and z are tested as 32 bit numbers against 0 and the lot size, then cut to a byte (0x105 becomes 5) [verified]. A changed corner inside the lot for a place outside it is [inferred]; the script caller cuts to a byte for its own test too (0x7897D0) [verified]. No trigger shown.
- 0xAB2370 and 0xAB23B0: the modes 201, 202 and 204 come from BuildBuyModel.cs (137, 343, 897), 200 from LiveModeState.cs (125) and EditTownState.cs (45), through UserToolGeneric [verified]. In 0xAD21A0 area 1 is a tile outside or in a room of the set at 0x120 of 0x298, area 2 a tile in another room [verified]; that these are the hidden rooms of an apartment lot is [inferred].

## Facts and possible EA bugs from folder l37g24 (checked by the judge)
- **0xAB05F0, PassportData.package, failed commit is reported as good.** Slot 0x1C of the package (0x4A8D20, the commit 0x4A8500, which gives the answer of 0x4A7910) is called at 0xAB0A9F and its answer is dropped; the status stays 0, the .backup is deleted (0xAB0B16) and the script gets 0 [verified]. A full disk or a locked file as trigger is [inferred, no trigger shown].
- **0xAB05F0, exits 9 (0xAB0961) and 0xA (0xAB0A50)** leave without the close through slot 8, and without moving the .backup back or deleting it [verified]. The destructor 0x4A8440 calls the close 0x4A6AE0, which commits when the package is still open [verified], so after a write error 0xA the package with the bad record is probably still written [inferred: that this release is the last one, and what the file then holds]. The next save copies the main file over the .backup before it checks the main file [verified]. No trigger shown.
- 0xAB05F0: the backup mark is set (0xAB08B5) before CopyFileW, and the answer of the copy is not tested [verified]; small effect [inferred].
- 0x742BB0 (caller): empty text, no script host and no manager give 0, the same as a good save [verified].
- 0xAB19F0 has no test of the lot size, unlike 0xAB1900; it also reads x + 1 and z + 1 [verified]. A read outside the grid needs a tile outside the lot; no such caller shown [inferred].
- 0xAB1CF0 overwrites the handler fields without taking off older handlers [verified]; no second call shown.

## Facts and possible EA bugs from folder l37g23 (checked by the judge)
- Half done repair, proven in the code, no trigger shown: 0xAAED80 renames the save folder to name.badN (0xAAEE84) and then moves name.sims3.legacy to the save name (0xAAEF31). When the second move fails it returns 0 and does not rename the folder back [verified]. 0xAAB6A0 then finds no folder and answers 0 (0xAAB6E3), so the repair does not run again [verified]. The data stays on the disk under two other names; that the save is missing from the list, which asks for *.sims3, is [inferred].
- Failed metadata write is silent: slot 8 of the packed file (0x4A6AE0) drops the answer of the commit and returns 1; 0xAAB9E0 and the script call give nothing back [verified]. A full disk as trigger is [inferred].
- Name cut at a dot: 0xAAEAC0 cuts the string of 0xAAE860 (file name of the world, then _0x and the world id) at its last dot [verified]. The dot is meant for NotSet.sims3 [inferred]. A world with a dot in its file name loses the end of the name and the id, so two such worlds with the same start would share one ExportDB file [inferred, no trigger shown].
- 0xAAEC10, 0xAAF0F0, 0xAAF160 and 0xAAF2E0 drop the answer of 0xAAE950 (4 no folder, 5 to 7 bad name) and go on [verified]; effect not known.
- 0xAAF0F0 reads the metadata from the CurrentGame folder when byte 0x1C of the manager is set; 0xAAF2E0, called next by the same script call, always uses the Saves folder [verified]. Whether the call ever runs while the byte is set was not checked.
- 0xAAD2A0 releases the package without slot 8 when the key is missing or its first read fails (0xAAD405) [verified]; read only, probably harmless [inferred].
- Out of memory only: 0xAAD2A0, 0xAAD5B0, 0xAAF160 and 0xAAF2E0 use the new package without a zero test [verified].

## Facts and possible EA bugs from folder l37g1 (the two bugs checked by the judge)
- Cutout key without the resource key, proven in the code, effect in the game not seen: 0xA7E210 only tests whether the 16-byte resource key is empty; its value is not in the 64 bit key. 0xA816E0 looks up only this 64 bit key (0xA81A59 to 0xA81A97) and on a hit takes the index of the entry found; the resource key is stored only for a new entry [verified]. Two floor patterns with different cutouts but the same placement values would then share the first one, so puddles, burnt spots or leaves could be cut out with the wrong shape on one of them [inferred]. Judge: one lookup map serves the whole mesh of a lot level, and the cutout is fetched for each tile (0xA90780), so two different cutouts can meet in one mesh [verified]. Not checked: whether two real floor patterns have equal placement values, so the wrong picture stays [inferred].
- Also in 0xA7E210: the 16 bit value starts at bit 17, so its top bit falls on bit 32, the lowest bit of the angle [verified]. More keys can be equal by accident [inferred].
- Seam in the floor edge snow, proven in the code, effect not seen: 0xA7AAB0 closes the ring with a copy of the first column, then copies the smoothed first normal over the last one (0xA7AD7F to 0xA7AD8F), but not the smoothed first side vector, so the last side vector stays the raw one [verified, read again by the judge]. A small break in the light on the snow at one corner is possible [inferred].
- Vertex of the floor edge snow: 0x3C bytes, vector at 0x264; indices at 0x274, bounds at 0x210 and 0x220 [verified].
- Floor feature geometry: tile bits 0x214, map of fades 0x22C, alpha maps 0x224 (64 x 64) and 0x228 (256 x 256), textures 0x290 and 0x294, cutout records 0x278, lot 0x29C, level 0x2A0, dirty byte 0x210 [verified].
- Use: 0xA7F310 locks and rewrites the whole texture on each update in which a fade runs, a possible small stutter source; not measured [inferred].

## Facts and possible EA bugs from folder l37g2
- Reversed quarter triangles, proven in the code, effect in the game not seen: for a tile only partly covered by floor kind 5, 0xA80020 adds each quarter as corner 1, corner 2, centre when 0xAA2810 answers 1, and as centre, corner 2, corner 1 when not (tests at 0xA802C4, 0xA8049D, 0xA80680, 0xA80868). The positions are the same, so the triangles face the other way. The path for whole tiles keeps one direction for both answers, that of answer 0 [verified by the judge from the listing]. 0xAA2810 compares the height sums of the two diagonals of the tile, so flat floor always gives 0 [verified]. A player could hit it only with a puddle, burnt spot or leaves on an uneven, partly covered tile; those quarters would then be missing if the material hides back faces [inferred]. The cull state was not read.
- 0xA80020 and 0xA7F870 find vertices by the 32 bit hash alone and never compare the position [verified]. Two corners with the same hash would be joined; no real case is known [inferred].
- The cutout key bug of folder l37g1 is in the caller 0xA816E0; it is the same bug, not a new one.
- Mesh part of 0x64 bytes: vertices 0, indices 0x10, hash map 0x20, bounds 0x40, cutout index 0x60 (from 1, 0 = none), room 0x62 [verified].
- The four offsets of the tiles round a corner (0x1069DC0, 0x1069DD0): (-1,-1), (0,-1), (0,0), (-1,0) [verified].

## Facts and possible EA bugs from folder l37g3
- Lost floor feature geometry, missing release proven in the code: when the level range gets smaller, 0xA84500 drops entries at the front (0xA846E0), at the back (0xA84740) or all of them (0xA84783) and never releases the puddle, burnt tile and leaves geometry in them. The teardown 0xA829B0 calls slots 0x84 and 4 on each of them; 0xAE5DA0, called by the same 0xAE7A60, does release its own objects of dropped levels [verified by the judge]. A leak of up to three objects per dropped level, when a player removes the top floor or the basement of a lot, is [inferred]: not checked is whether the senders 0xACE4A0 and 0xACEF70 ever shrink the range, and whether something else shuts the objects down first.
- Early return of 0xA84500, proven in the code: when one object cannot be made, the levels above keep empty entries and the next call with the same range returns at once (0xA84565). The teardown 0xA829B0 calls the first two objects of an entry without a zero test (0xA82A70, 0xA82A85), so it would crash [verified by the judge]. A player hits it only with almost no memory left, or when slot 0x80 fails; when that slot fails was not read [inferred].
- 0xA84C80 and 0xA854C0 keep 8 bits of height + 128, so heights below -128 or from +128 wrap [verified]. No player case known [inferred].
- Tile grid at 0x264 of the floor geometry: width 0x10, height 0x14, each at most 64; record of 0x28 bytes: byte 0 holds four 2 bit rotations, from 8 on four 64 bit ids, FFFFFFFFFFFFFFF8 at the start [verified].
- Vertex sizes of the floor geometry are read through 0x304, 0x308, 0x30C and 0x310; the RenderMasks object is at 0x300 [verified].

## Facts and possible EA bugs from folder l37g4
Corners of a tile: 0 (x, z), 1 (x, z+1), 2 (x+1, z+1), 3 (x+1, z). Quarters: 1 between corners 3 and 0, 2 between 2 and 3, 4 between 1 and 2, 8 between 0 and 1 [verified].
- Wrong fold of an uneven whole tile, proven in the code, effect in the game not seen: 0xA87720 gets the fold as argument 5 (0xA89F80: 1 when corners 0 and 2 together are higher than 1 and 3). For the vertex kind without a normal it ignores the argument when all four quarters have the same light map middle (0xA879F3 to 0xA87A4F) or when there is no light map (0xA87B22), and always folds along 1-3. The vertex kind with a normal, half tiles and quarter tiles do follow the heights [verified by the judge]. A player could see dents, or things that sink into a floor on uneven ground; that such a tile is ever uneven, and which fold the walking height uses, was not read [inferred].
- Diagonal wall on an uneven tile, proven in the code, effect not seen: when quarters 1 and 8 have the same middle and 2 and 4 another one (a wall along 1-3), the same function takes the fold from argument 5 and not from the wall. With argument 5 = 1 the triangles cross the wall line [verified by the judge]. Light of one room on the floor of the other is [inferred]. The two cases look swapped: the one without a wall should follow the argument [inferred].
- Normals not cleared: 0xA862E0 fills the new height array 0x258 with zero, but not the normal array 0x25C (0xA86351), and tests neither allocation for zero [verified]. Wrong light at a point that was never set is [inferred]; whether every point is set first was not read. A height word that was never set reads as -128 [verified].
- 0xA87080 with a mask other than 1, 2, 4 or 8 leaves the vertex buffer locked [verified]. No player case: 0xA84EB0 splits opposite quarters and sets of three before, 0xA89F80 splits the pairs [verified].
- 0xA86760 looks up the light map also for the vertex kind with a normal and does not use the result [verified]; a small waste.

## Facts and possible EA bugs from folder l37g5
- Ground level rule skipped on a lot with a basement, proven in the code, effect in the game not seen: 0xA8D600 compares its level index, which counts from 0, with settings 0x24 (0xA8D725). 0xA99190 stores that same value as the lowest level of the lot (0x10) and negates it to get the index of level 0. They are equal only when the lowest level is 0. With a basement (negative) the rule of settings byte 0x50 (heights 1 lower, inner points below 0 set to 0x4C + 0x34) never runs [verified by the judge]. 0xAC7420 reads both values from the saved lot [verified]. A player could then get a wrong ground height after such a lot is loaded or placed [inferred]; which saved lots have byte 0x50 set, and whether one can have a basement too, was not read.
- No zero test in 0xA8CC50: the physics world from 0x686A90 goes unchecked to 0x687130; 0xA93B00 does test it [verified]. A crash needs a change of the lot box without a physics world; no player case known [inferred].
- Box of a draw part: 0xA89F80 widens it only with the heights of corner 0 and corner 2 (+ 0.01) of a tile, not of corners 1 and 3 [verified]. On an uneven floor the box can be too small, so a part could vanish at the edge of the view [inferred]; 0xA87720, 0xA86760 and 0xA87080 were not read again for a box of their own.
- 0xA88250 at a point next to the last column (x = width - 1) already steps back, while z steps back only at the last row [verified]; a tiny difference in light, no bug worth a fix.

## Facts and possible EA bugs from folder l37g6
- Floor and flag tested on different quarters, proven in the code, effect in the game not seen: 0xA8EBF0 with all = 0 and flags on tests the pattern words in one loop (0xA8EC73) and the low flags in a second one (0xA8ECD0). Floor in one asked quarter and a set flag in another give yes, although no quarter has both; 0xA8EB40 tests both on the same quarter [verified by the judge]. 0xAD37A0 reaches it through 0xA8FA60 with the last argument 1 (0xAD3950) [verified]. That a half floored tile at a stair opening then counts as floor for a player is [inferred].
- Dead branch, harmless: 0xA8F7C0 sets byte 0x115 only for a version of 4 or less with byte 0x114 = 0, but 0xA8F8EF has just set 0x114 for each version of 9 or less [verified]. No other place between 0xA8C000 and 0xA9E000 sets 0x115 to 1 [verified by a scan of direct writes]; the rest of the exe was not searched. With 0x114 set 0xA952C0 works out the flags of all levels, which covers the lost case [verified].
- 0xA8F9B0 reads the layer at 0xD0 before its zero test; see folder l37g7.
- Low flags (bits 0 to 3 of the layer at 0x28): 0xA99EC0 sets them (0F) on level 1 to the highest level (0xA99F1D to 0xA99F6B) and, when the lowest level is below 0, on that lowest level only (0xA99F75 to 0xA99F8E), before it copies the stored flags in [verified; corrected with `l37g12`, the old line said the levels 0 and below].

## Facts and possible EA bugs from folder l37g7
- Zero test too late, proven in the code: 0xA8F9B0 loads the layer at 0xD0 (0xA8F9C1) and reads its size (0xA8F9C7) before it tests the pointer (0xA8F9CC) [verified by the judge]. A missing layer crashes there. 0xA99460 makes the layer when it is missing, 0xA920C0 deletes it [verified]; no player case known [inferred].
- 0xA8F9B0 does not test for a level below the lowest one [verified]. The caller 0xA92280 tests it before [verified]; 0xA96040 and 0xCB1CE0 were not read in full for this.
- Out of memory only: 0xA8F930 calls 0xC6DA00 on a null pointer after a failed allocation (0xA8F97D, 0xA8F993) [verified].
- Half floored tiles, proven in the code, effect in the game not seen: 0xA90590 skips a tile with floor in only some quarters, also when the point lies on a floored quarter, and takes the floor below [verified]. A height one level too low next to a diagonal wall is [inferred]; what the callers of 0xAB9230 do with the height was not read.
- Pattern map (object at 0xD8): map by pattern at 0 (index at node 0x40, use count at 0x44, next 0x48), map by index at 0x20 (record at node 8, next 0x48), default record at 0x40 [verified].
- Counter 0x12C holds back the tree work: 0xA8C710 raises it, 0xA90820 lowers it and runs 0xA8FDD0 at 0 [verified].

## Facts and possible EA bugs from folder l37g8 (checked by the judge)
- One byte cutout number, proven in the code, effect in the game not seen: 0xA91520 takes the next number from the counter byte at 0x20 (starts at 1, 0xA946C0) without a limit, and 0xA9BEC0 does not test the answer [verified]. With 255 floor cutouts in use on one lot the next one gets 0, which stands for no cutout, and later ones reuse 1, 2.. and overwrite the entry at 0x1BC [verified]. A missing or wrong hole in the floor is [inferred]; no player case known.
- One use too many, proven in the code: 0xA98900 counts a use for the rebuilt record (0xA98A52) and one more per tile quarter (0xA98AF1) and never gives the first back [verified]. The unused pattern stays until the recount 0xA93C80 (0xA8F470 sets all counts to 0) [verified]. A little memory after a compositor rebuild [inferred].
- Count not given back, proven in the code: 0xA916C0 passes a flagged result to 0xAB2340 (0xAD4250 makes an entry or adds 1) and then returns 0 when there is none without the flag (0xA91857) [verified]. Whether such a preset exists is not known; the effect, a texture kept too long, is [inferred].
- No zero test of the map at 0xD8 in 0xA92BD0 (0xA92C02), while 0xA91B30 and 0xA91920 have one [verified]. Whether a caller can meet a missing map is not known, so a crash is [inferred].

## Facts and possible EA bugs from folder l37g9 (checked by the judge)
- Wrong room for a split tile, proven in the code, effect in the game not seen: 0xA93630 gives 0xC05430 the whole tile with all asked quarters (0xA93876), and that returns the room of the lowest set quarter. So all quarters of a tile get the room of one quarter. 0xA92DE0 (0xA93067) and the underside path (0xA9384F to 0xA93874) pass the single quarter [verified]. The listener 0xAA5270 reads the room at message 0x5E (0xAA52E4, 0xAA533A) [verified]. On a tile with a diagonal wall one half of the floor could then be lit or hidden with the room on the other side of the wall after 0xA95220 [inferred].
- Out of memory only: 0xA93B00 goes on with a null shape (0xA93B5D); 0xA92DE0, 0xA93630 and 0xA92C90 write to a null message [verified].
- Byte 0x128 of the floor manager: 1 from the constructor 0xA946A0; 0xCB2450 and 0xCE4070 clear it during their work, set it again and flush [verified, scan of direct writes].

## Facts and possible EA bugs from folder l37g10 (checked by the judge)
- Wrong pattern number, proven in the code, effect in the game not seen: 0xA96040 keeps the map node pointer and the number of the pattern at 0x50 in the same stack slot. When that pattern is missing from the map (0xA9609D) or has use count 0 (0xA960A3) the slot keeps the pointer, and its low word is compared as a pattern number (0xA9614B) [verified]. If it equals a pattern in use, a level can count as empty and lose its underside patterns, the ceiling side of a floor [inferred, very rare: pattern numbers are small].
- No zero test in 0xA94AB0: for level 0 the object at 0x294 of the lot goes unchecked to 0xAEC5E0 (0xA94CDC), which reads it at once; 0xA954C0 and 0xAB2B80 test the same field [verified]. Whether a lot can get there without the object was not checked, so a crash is [inferred].
- Waste: 0xA96040 (0xA96137) and 0xA96420 (0xA9653A) only compare but read through 0xA942C0, which splits a shared block into 0x80 bytes each time [verified]. A little memory per lot, not measured [inferred].
- 0xA954C0 on a lot of subtype 0x50: the height is the greater of ground + 0.1 and sea + (level - 1) storeys, so two levels get the same height where the ground is far enough above the sea [verified]. Only old lots (version below 0x3D) while loading; no player case known [inferred].
- Out of memory only: 0xA94AB0 and 0xA96040 write to a null message [verified].
- 0xA8F9B0 (folder l37g7): 0xA96040 tests for a level below the lowest one before the call (0xA960D8) [verified].

## Facts and possible EA bugs from folder l37g11 (checked by the judge)
- Band one tile too wide on one side, proven in the code, effect in the game not seen: 0xA965E0 tests x with jl (0xA966B2) and z with jle (0xA966C0). With border 2 three rows change at source z = 0 and two at the other three sides [verified]. 0xCB3210 turns the tile afterwards, so the wide side depends on how the lot is turned. One more row at the lot edge without the ground pattern is [inferred].
- Message without a receiver is lost, proven in the code: 0xAB4BC0 returns without sending when byte 0xC9 of the lot is set, 0x364 is 0 or there is no message server, and does not release the 0x60 byte message that 0xA97940 gave it (0xA97A60) [verified]. That this happens with a filled level list, and so a small memory loss, is [inferred].
- Message read after the send: 0xA97940 makes the start message with reference count 0, sends it and then reads it again (0xA97C09 to 0xA97C19, 0xA97ECC); 0xACEF70 holds a reference of its own over its send [verified]. A read of freed memory needs a server that frees the message inside the send; that slot (0x1C) was not found: 0x60C5A0 at the same offset of vtable 0xFE6F08 takes two arguments, not four. So the bug is [inferred].
- Count not checked: 0xA962B0 allocates and clears count dwords before it tests byte 0x14, and has no upper limit [verified]. The count shares the slot of argument 2, so after a failed read it can be the low half of the instance. Only a damaged save [inferred]: a very large allocation or a crash while loading.
- No zero test of the map at 0xD8 in 0xA975C0: it is tested at 0xA975D6, but 0xAA67B0 gets it untested later [verified]. A lot without the map would crash in the save; no such case known [inferred].
- Byte masks of the rotation: 3, C, 30, C0 at 0x1183554, shifts 0, 2, 4, 6 at 0x1183558 [verified]. 0xA98240 does not limit the rotation, a value above 3 would change the next quarter [verified]; no such caller known.
- Out of memory only: 0xA97940 writes to null messages [verified].

## Facts and possible EA bugs from folder l37g12 (checked by the judge)
- Wrong message gets the area mask, proven in the code, effect in the game not seen: 0xA9B660 works out the mask for the underside message with the tile of the first message (0xA9B992) and stores it in the first message (0xA9B99C, ebp instead of esi), which was already sent. The constructor 0xA8CA10 does not set byte 0x86 and 0xAE00A0 does not clear the block, so byte 0x86 of the underside message is whatever the pool block held; 0xAA5270 reads it for 0x934A19E (from 0xAA5677) [verified]. A ceiling round a cutout shown or hidden wrongly is [inferred].
- Byte 0x85 of that second message is right: the draft notes said it gets argument 6, but the slot of argument 6 holds the pool answer by then (0xA9B86E, 0xA9B875), the same value as in the first message. Byte 0x87 (argument 6) is not copied and stays 0 [verified]; if that is meant is not known.
- Low flags of middle basement levels: with two or more basement levels 0xA99EC0 does not set the flags of the levels between the lowest and 0, nor of level 0 [verified]. An opening in the floor where the stored lot does not reach is [inferred].
- Half made underside after a failed read: 0xA9A6E0 drops only the object it could not read (0x48 or 0x4C) and keeps the level list 0x34, and 0x48 when 0x4C fails; 0xA99EC0 resets the list and frees both. 0xA9B660 tests only 0x48 and then reads 0x4C (0xA9B93F, 0xA9B95A) [verified]. A crash after a damaged save is [inferred].
- No zero test of lot 0x298 in 0xA9BC30 before it writes byte 0x1F4 [verified]; a lot without it is [inferred].
- Waste: 0xA98330 calls 0xAD08B0 twice with the same arguments [verified]. Out of memory only: the three senders write to a null message [verified].

## Facts and possible EA bugs from folder l37g13 (checked by the judge)
- Unset bits in the id, proven in the code, effect in the game not seen: 0xA9DA40 keeps bits 0 and 1 of byte 0xA3 (mask F3 at 0xA9DB11; the default constructor 0xA9D990 uses F0) and then makes the id, so old stack bytes go to id bits 59 and 60. Both callers build the spec on the stack without clearing it. 0xAA0780 makes the id again with bits 0 and 2 set only when one of three arguments is set (0xAA08F5 to 0xAA090C); bit 1 is set only with a cutout [verified]. Equal floor quarters in several subsets, so more draw calls, is [inferred].
- Id made before the flags, in the caller 0xAA0B10: bits 0 and 2 of byte 0xA3 are copied from the old spec (0xAA0C79 to 0xAA0C96) after the last call of 0xA9C770 (0xAA0C74), then 0xAA06F0 stores the spec under the old id. 0xAA0D00 does make the id again after a change of bit 2 (0xAA0E0D, 0xAA0F35). The compare 0xA9C6F0 does not test byte 0xA3, but 0xA9D3C0 makes a new id inside the stored spec, so its id can differ from its place in the map [verified]. A flagged quarter that shares a subset with quarters without the flag is [inferred].
- Overlap in 0xA9C770: the place takes bits 34 to 48 and the angle starts at bit 48, both ORed [verified]. A collision needs a place value of 32 or more [inferred].
- Id not unique: the place is x * 512 + z * 8 and the cutout key gives only one bit [verified]. 0xA9C6F0 compares the cutout key but not the five floats, so two cutouts with the same key and the same id share the first place, and another key overwrites the stored spec (0xA9D3C0) [verified]. A wrong cutout on screen is [inferred, rare].
- No zero test of the geometry at 0x100 in 0xA9CCC0; 0xA9CF10 and 0xA9CF90 have one, and 0xA880C0 reads it at once [verified]. A crash is [inferred], no case known.

## Facts and possible EA bugs from folder l37g14 (checked by the judge)
- No lower limit: 0xA9E580 and 0xA9E640 compare x and z signed only with the size at 0x1C and 0x20 (0xA9E591, 0xA9E59E, 0xA9E651, 0xA9E65E); 0xA85130 and 0xA84DD0 have no test either, so x = -1 reads the tile before, and with z = 0 memory before the array [verified]. 0xBEE340 (water drips of roofs, from 0xBEE570) makes the tile from a position without a limit; that a point outside the lot gets there is [inferred].
- No limit at all in 0xA9E700 and its caller 0xAA2C70 [verified]; whether a caller goes outside is not checked.
- 0xA9DC70 sets the highlight only on the object at 0x94; 0xA9E030 handles 0x94 and 0x98 [verified]. What 0x98 is was not checked, so a missing highlight in the game is [inferred].
- A quarter mask without exactly one of the bits 1, 2, 4, 8 gives index -1 (0xAFEF60) and a read before the entry [verified]; no such caller known.
- Open: the meaning of bit 6 of byte 0xA2 (0xA9E640).
- Use: stutter, weak: 0xA9E7E0 can start a pattern load from a floor edit [inferred]. Nothing for save, routing, clouding.

## Facts and possible EA bugs from folder l37g15 (checked by the judge)
- Zero test without effect, not in this group: 0xA9D0D0 tests the light manager at 0x23C (0xA9D0E6), then reads through it at 0xA9D140 when argument 2 is 0. 0xA9EEF0 does the same work with a test (0xA9EFA9) [verified]. A lot without a light manager at that moment, so a crash, is [inferred].
- No range test: 0xA9E980 and its caller 0xAA2790 do not test x and z against the lot size; 0xA9EA10 does [verified]. A point outside the lot getting there is [inferred].
- Open: what state 0x54 of the object at 0x11ECE58 is (C9, CA and CC give 0 in 0xC7CC50).
- Use: draw calls, weak: 0xA9EEA0 [inferred]. Nothing for save, routing, clouding.

## Facts and possible EA bugs from folder l37g16 (checked by the judge)
- Outline of the ground floor not taken back, proven in the code, effect in the game not seen: on level 0, 0xAA0780 does nothing to the outline when a visible quarter gets a pattern that 0xA9C680 calls not visible (0xAA0A46 jumps to 0xAA0A62); on other levels it takes the quarter out (0xAA0A36) [verified]. When the quarter becomes visible again 0xA9FF20 runs a second time and can put edges in with the other direction [verified for the code; the order of calls is inferred]. A stray or missing side of the ground floor is [inferred].
- Count raised twice: 0xAA0580 calls 0xAA0180 with add = 1 without a test of the old bit 0 of byte 0xA3 (0xAA0624 to 0xAA0634), while 0xAA0780 tests it [verified]. Edges that stay hidden, so a missing floor side near a pool, are [inferred].
- Id made before the flags in 0xAA0B10: read again, see folder l37g13 [verified].
- No zero test of the geometry at 0x100 in 0xAA0B10 (up to the call at 0xAA0B62); 0xAA0780 has one, and 0xA85130 reads through it at once [verified]. A crash is [inferred], no case known.
- Out of memory only: 0xAA0400 does not test the answer of 0x6CB1E0, and 0x6CAC30 then reads through a null pointer (from 0xAA0512) [verified].
- Use: stutter, weak: 0xAA0780 makes several map changes per quarter, 0xAA0400 makes a material in the fixup; not measured [inferred]. Nothing for save, routing, clouding.

## Facts and possible EA bugs from folder l37g17 (checked by the judge)
- One bit for two states, proven in the code, effect in the game not seen: 0xAA2330 (byte 0x15C, snow) and 0xAA23B0 (byte 0x15D) both write bit 2 of byte 0xA3 through 0xAA0D00. With 0 that clears the bit on all tiles of the level (0xAA0E85 on), and 0xAA3340 runs 0xAA23B0 last. 0xD6E350 compares the two states with their own weather values and can start the second job with 0 (0xD6F6BD) without a look at byte 0x15C [verified]. Covered floor then loses its mark while snow still lies, so snow could show under a roof or an object [inferred]; that both states exist together in play was not read.
- One tile set for two jobs, proven in the code: both jobs (0xAA6160, 0xAA63A0) store their set at 0x434 of the lot (0xACCBC0), and 0xAA3340 copies that one store for each of them (0xACCC10). 0xAEA680 starts both one after the other at the end of a load (0xAEB175, 0xAEB194) [verified]. If both finish before the next update, the set of the later job is used twice and the other is lost [inferred: the order was not measured].
- 0xAA2790 looks up the platform flag also for a point outside the lot, where 0xAA2520 already gave 0; 0xAF9770 cuts x and z to one byte. 0xAE1950 tests its point first [verified]. A wrong read by the other callers is [inferred].
- 0xAA2520: all four triangle formulas and both border cases read, no fault found [verified].
- Use: stutter, weak: 0xAA2260 builds the edge snow of all levels of a lot in one update, and 0xAA2330 or 0xAA23B0 with 0 goes through every tile quarter of every level; not measured [inferred]. Load: 0xAA21C0. Nothing for save, routing, clouding.

## Facts and possible EA bugs from folder l37g18 (checked by the judge)
- Layer number compared with levels, proven in the code, effect in the game not seen: 0xAA2870 tests 0 minus the lowest level (the layer number of level 0) against the lowest and highest level of the lot (0xAA28C1 to 0xAA28C9) [verified]. When a lot has more levels below ground than its highest level number (say 2 basement levels and highest level 1) the answer is always room 0 [verified arithmetic]. Pond water in a room could then get the wrong subset [inferred]; that such lots exist in play was not checked.
- One point too many: 0xAA2870 lets x and z equal to the lot size pass (0xAA28A7, 0xAA28B8). 0xAFCB60 makes the water grid size + 1 (0x224, 0x228) and 0xAFC590 asks for each water point of it (0xAFC705, 0xAFC8FF); 0xAA2160 has no range test [verified]. A wrong room for water at the lot border, or a read past the array, is [inferred]; the size of the room grid was not read.
- 0xAA3850 and 0xAA38D0 read the covered tile sets at 0xFC without a lock, while 0xAA3340 holds 0x110 or 0x138 when it copies a new set there [verified]. A race needs a second thread; the threads were not checked [inferred].
- Waste: 0xA82B90 calls 0xAA2C30 twice with the same tile and does not use the second answer (0xA82BAD, 0xA82BC5) [verified].
- Use: stutter, weak: 0xAA2B30 marks the floor meshes of all levels for a rebuild when the build grid changes (byte 0x260 of the geometry), 0xAA3950 runs per tile quarter; not measured [inferred]. Nothing for save, routing, clouding.

## Facts and possible EA bugs from folder l37g19 (checked by the judge)
- Floor sides missing on one lot border, proven in the code, effect in the game not seen: 0xAF91C0 gives the right edge of a tile as x + 1, and the grid of 0xAA7C50 has size + 1 columns, so bits are set in column x = size. The second pass stops at x < size (0xAA81B5), while z goes up to and including the highest row (0xAA81C5) [verified]. A raised floor in the last tile column would then have no side face in the far view [inferred].
- Missing zero test: 0xAA5270, message 0x41F88AC, gives the first renderer of a level to 0xA9D000 without a test (0xAA5388), which reads [ecx + 0x100]; the second renderer has a test (0xAA539F). 0xAA2430 can return 0 [verified]. A crash needs a level without a first renderer [inferred], no case known.
- 0xAA5080: no test of tile and layer; the underside of the lowest level gives layer -1 (0xAA50B1 to 0xAA50B8) [verified]. That such a message is sent is [inferred].
- 0xAA5270, message 0x114765F7: x and z are tested only against the upper limit (0xAA56ED on) [verified]; no sender with a negative value known.
- 0xAA6160, 0xAA63A0: for a state other than 4 they return without freeing the data (0xAA6168) [verified]; a leak of the 16 byte block is [inferred], the job states were not read. When the message block cannot be allocated they write to address 8 (0xAA638D, 0xAA65AA) [verified].
- With the on byte 0 both jobs still store a vector of empty sets [verified]. The call of 0xABF130 is then not waste: it takes the marks of the objects away.
- Use: stutter, weak: 0xAA5CB0 plays back all queued floor messages in one call; the two jobs go over all levels of a lot; not measured [inferred]. Load, weak: 0xAA7C50. Nothing for save, routing, clouding.

## Facts and possible EA bugs from folder l37g20 (checked by the judge)
- Save of a layer reports success after a failed write: 0xAA95C0 returns only the answer of slot 0x28 (0xAA967C, 0xAA9694), or 1 without objects. The answers of 0x7D6710, 0xC6FE10, 0xC6E8D0, 0xC6EFA0 and 0xC6ED40 are dropped, and the good byte 0x14 of the writer is not looked at before the return at 0xAA976E. The save of a lot (0xACB8A0) does take that byte into its result (0xACBB3E) [verified; judge found it before unsealing, the drafter too]. A layer without key table, names, tuning data or metadata would count as saved after a write error such as a full disk [inferred].
- 0xAA95C0: when the child list cannot be written it returns (0xAA9621) without the second call of the save listeners [verified, found by both]. 0xACB8A0 has the same early return (0xACB927) [verified]. Effect [inferred], listeners not read.
- 0xAA9920 does not clear dword 0x10 (parent) of a removed child, 0xAA9780 and 0xAA9830 do [verified, found by both]. 0xAAA080 calls slot 0x54 through that parent when a child is added again, so a freed layer would then be used [inferred], no case known.
- 0xAA9050 does not use the answers of 0xC72170, 0x7D71C0 and 0xC71740: a layer with damaged tuning data, key table or names loads as good [verified, found by both].
- 0xAA8A40: a segment of length 0 gives a normal that is not a number (0xAA8B72) [verified arithmetic, found by both]; such a segment in play is [inferred].
- 0xAABC50 and 0xAABCA0 set the good byte 0x14 to 1 (0xAABC98, 0xAABCE8) also when it was 0 [verified, drafter]; in the targets it is not read after that.
- Use: save, weak (first item); load: 0xAA9050. Nothing for stutter, routing, clouding.

## Facts and possible EA bugs from folder l37g21 (checked by the judge)
- 0xAA99A0, layer save: the answer of the commit of the new .temp database (slot 0x1C, 0xAA9EDC) is dropped, and only the answer of 0xAA95C0 and 0xC6FE10 decides at 0xAA9F14 whether the .temp file replaces the old one [verified]. The slot is 0x4A8D20, which calls 0x4A8500 with 1; that one returns the answer of 0x4A7910 (0x4A8514, 0x4A8597), so a failed commit can be reported and is ignored here [verified, callee read after unsealing]. What makes 0x4A7910 fail is not read, so a damaged layer file in place of the good one stays [inferred]. 0x7CD050 deletes the .bak after a good swap (0x7CD141) [verified]. Found by the drafter, not by the judge before unsealing. 0x4A8500 itself also drops the answer of slot 0x24 (0x4A8525) [verified].
- 0xAA99A0: when the write fails the .temp file stays and nothing is logged by this function; only a failed swap logs and deletes it [verified, seen by the judge while reading].
- 0xAA99A0: an empty path, a read-only file or a failed 0xC6FC50 returns before 0xC6DD80, so the children are not saved either [verified, found by the judge before unsealing].
- 0xAA99A0: the answer of the second 0xC6FC50 (0xAA9DC1, world metadata) and the failures of opening the file again are not reported [verified, drafter; listing read by the judge].
- 0xAAB490: an empty name would remove the whole Saves folder [verified in the native code, found by both], but SimIFace GameUtils.cs:303 always adds .sims3 [verified], so no managed caller through that wrapper reaches it.
- 0xAAB530 (rename, 0xEC12E0): no fault found. The old name is the source, the new one the target, and an existing file is refused [verified].
- Use: save (first three items). Nothing for stutter, routing, clouding.

## Facts and possible EA bugs from folder l37g22 (checked by the judge)
- **0xAABFF0, restore of ChallengeData.package and PassportData.package, EA bug: the restore cannot work and it deletes the only backup.** It copies the backup over the package (0xAAC00B), drops the answer and deletes the backup (0xAAC021) [verified]. The database on that package is closed only after that (0xAAC035, 0xAAC03E) [verified]. The callers open it with slot 0x18 (1, 3, 0) just before 0xAADB63 and 0xAAE213; 0x4A76E0 passes access 1 and share 1 to the stream (0x4A7827, slot 0x4C of 0xFB8300 = 0x4DB4C0), which calls CreateFileW with GENERIC_READ and FILE_SHARE_READ [verified]. So the write open inside CopyFileW must fail with a sharing violation each time [inferred: documented Windows rule, not run]. Result: a damaged file stays and the good backup is gone. Found by both, the share mode by the judge before unsealing. Fix idea: close the database first, delete the backup only after a good copy.
- The restore runs when the first read or the hash check fails. When the resource is not there (0xAADBEC, 0xAAE29C) or the package does not open (0xAADB65, 0xAAE215) nothing is restored and the backup stays [verified]. The string .backup is also used at 0xAB0238 and 0xAB0808; whether the backups of these two files are made there is not read.
- 0xAAC6B0: the answers of FileStream_Open (0xAAC93B) and of the line reader 0x4DD970 (0xAAC94D) are not used [verified, drafter]. The draft notes said a wrong or random name could come out; that does not hold: 0x4DD970 writes a 0 at the start of the buffer when its first read fails (0x4DD9F6) [verified, read by the judge before unsealing]. So the name is empty, and no error is given; that the read on a stream that did not open fails is [inferred, slot 0x30 = 0x4DB850 not read].
- 0xAAC6B0: with a name in the argument and none at 0x420, path 0x840 stays the bare save folder, and 0x1480 too when there is no old file [verified]. Probably on purpose for a new save [inferred].
- 0xAACD80 checks the length of the name only (0xF2), not of the whole path; 0x4ED810 returns 1 whatever 0x4ECE50 answers, and that one gives 0 when 0x104 characters are not enough [verified]. If a long Documents path makes this happen in a real save is not checked.
- Use: save (0xAAC6B0, 0xAACD80), load (0xAAB790, 0xAABEE0). Nothing for stutter, routing, clouding.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane37-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Make the worktree (done 2026-12-25 with lane 34 as the source of the copy; kept for reference)
In the main checkout, Git Bash. Needs the branch `feature/fn-names-lanes23-38-1224` (local, or fetched from dev) and only reads the lane 23 worktree.
```
N=37; W=.claude/worktrees/fn-names-lane$N-1224
timeout 300 git worktree add -b feature/fn-names-lane$N-1224 $W feature/fn-names-lanes23-38-1224
mkdir -p $W/game-copy/names2
(cd .claude/worktrees/fn-names-lane23-1224/game-copy/names2 && tar -cf - --exclude='l23g*' --exclude=__pycache__ .) | tar -xf - -C $W/game-copy/names2
sed -i "s/fn-names-lane23-1224/fn-names-lane$N-1224/g" $W/game-copy/names2/*.py
```

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==37' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 37-1, folder `l37g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l37g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l37g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l37g1/prop0.txt > l37g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l37g1/prop0.txt l37g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l37g1/blind/out0.txt`.
7. Check `sha256sum -c l37g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l37g1/approved.txt`, one per line, then run `python addlane.py 37 l37g1`. Run it twice: the second run must change nothing.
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

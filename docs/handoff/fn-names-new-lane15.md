# Function names, lane 15: handoff (2026-12-24)

Branch `feature/fn-names-lane15-1224`, worktree `.claude/worktrees/fn-names-lane15-1224`. The base is `merge/fn-names-lanes-1224` (6c18ec9929, names of lanes 1 to 4) plus the lane lists of the Lenovo (2f6ed37968). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 15 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 200, routing 29, save/load 22, base 14, renderer 9, animation 9. Names go only to `docs/data/fn-names-new-lane15.csv`.
Group 1 has 278 functions that hang together through shared callers; the batches cut it by address.

## State
| Batch | Functions | State |
|---|---|---|
| 15-1 | 25 | closed: 25 judged and added, 0x628D10 with batch 15-6 |
| 15-2 | 25 | closed: 25 judged and added |
| 15-3 | 25 | closed: 25 judged and added |
| 15-4 | 25 | closed: 25 judged and added |
| 15-5 | 25 | closed: 25 judged and added |
| 15-6 | 25, and 0x628D10 of 15-1 | closed: 26 judged and added |
| 15-7 | 25 | closed: 25 judged and added |
| 15-8 | 25 | closed: 25 judged and added |
| 15-9 | 25 | closed: 25 judged and added |
| 15-10 | 25 | closed: 25 judged and added |
| 15-11 | 25 | closed: 25 judged and added |
| 15-12 | 25 | closed: 25 judged and added; the lane is used up, 300 of 300 |

## Lane used up: 300 of 300
All 12 batches are closed. Nothing is left to name in this lane; the next step is the merge of the branch (see "Do not run" for what only the merge does).

Open points, not worked on:
- 0xCC9E30: the sort order is not consistent. Who fills the list, and can it pass 28 items? Details under 15-11.
- 0xCBC9F0: can a caller pass a null lot? Details under 15-11.
- 0x56CE20 (batch 15-1, `AnimController_1FD8_WriteBody`): its vtable 0xFC1FD8 is that of RandomClipController, set in the constructor 0x56D560, which `Animation_StartRandomClipController` calls [verified: disassembly]. The name in the csv is not wrong, but a better one is possible.

## Batch 15-12: result
- The blind reader agreed on the action of 24. Low confidence for 0x959640, 0xD61710 and 0xD619C0. For 0x959640 its guess (corner of a box) does not hold: 0x9594F0 gives a rotation and a position, and 0x959640 copies the position at 0x10.
- 0xD1D8A0 differs in one point and the blind reader was right: the level is that of corner a (second argument), not corner b. Text corrected.
- 0xC5FD00: the blind reader calls it a test, because it did not see 0x4DCFF0. That function makes a folder that is missing (0x4DCD40), so the proposal holds.
- Corrected after the freeze (`prop0-frozen.txt` has the old texts, `fix.py` the changes; so `prop0.sha` fits only the frozen file). The first four were marked [inferred] before and are now [verified: disassembly and strings]:
  - 0x56C970 was `RandomClipController_Save`, which was WRONG. It is `RootMotionController_Save`: 0x849D40 makes the object under the memory name `Animation/RootMotionController`, and its constructor 0x56CAA0 sets the vtable 0xFC1E80. The RandomClipController strings behind that table belong to the next class, with the vtable 0xFC1FD8.
  - 0x94DB30: the owner is the component registered with the name `Physics` (record 0x117B9F0, mask 0x11E8FC8). The code at 0x94DE96 gets that component and calls 0x94DB30 on it. Name unchanged.
  - 0xD42F80: 0xCF0040 makes the object under the memory name `UserTool/UserToolWorldLotOperations`; constructor 0xD41F10, vtable 0x1087D70. Name unchanged.
  - 0x7FCF90 was `SacsUpdateQueue_ForgetDriver`, now `SacsManager_ForgetDriver`: 0x7FD2D0 makes the global 0x11D8D40 under the memory name `SACS/SacsManager`; the vectors at 0x1C and 0x2C are `SACS/ActiveDriverList` and `SACS/ActiveDriverListCopy` (0x7FD020). That the entries wait for an update stays [inferred].
  - 0x93B2C0 got its address in the name: lane 2 already uses `EastlVector4_DoInsertValue` for 0xC060F0.
- Use: save (0x56C970, 0xC5FD00), animation (0x573E80, 0x7FCF90), routing (0x62A340, 0x829300), physics (0x94DB30), lot thumbnails (0xD61710, 0xD619C0), build tools (0xD1D8A0, 0xD42F80), drawing (0x4B3DE0, 0x6EB0C0, 0x93F3D0).
- No new EA bug. One suspicion of the blind reader was dropped: 0x4B3DE0 with a count of 0 reads the entry before the list, but the only two paths to it (0x507810 and 0x507FA0, through 0x4B3E50) pass the constants 4 and 3 [verified: disassembly].

### Batch 15-12: notes from before the judging
Settled for 15-12 [verified: disassembly and strings unless marked]:
- 0xD1D8A0: the memory of the undo record is named `World/UserToolUndoableDeckFoundation/Changes` (0xD1D6D0). The fourth argument is a byte: does the tile one level down have a style of kind 3 or 6 (0xAD06B0).
- 0x573E80: `Animation/RenderState`, made by 0x574100.
- 0xAB5CF0: the console command `setImportedTerrainOffset`; the float at 0x1182E84 is that offset.
- 0xD61710 and 0xD619C0: 0x180 of the lot is its highest level, 0x17C the lowest, 0x184 the count (0xACEEE0). That the two groups per level are two views of it is [inferred].
- 0x6EB0C0: 0xC113C0 fills the vector at 0x504 through 0x6F21F0 and takes out through 0x6EEEF0.
- 0x94DB30: the mask at 0x11E9138 is the `Steering` component (0x933FB0, record 0x117BB2C).

### Batch 15-11: notes from before the judging
Settled while the proposals were written [verified: disassembly unless marked]:
- 0xC9D780 serves both ways. 0xC9F1A0 (dig out) sets the third argument, and 0xC9D450 then only refuses tile kind 3. 0xC9DCB0 passes 0 with both corners one level down, and 0xC9D450 then tests objects, stairs and tile kinds. That 0xC9DCB0 is the test for taking a basement away is [inferred].
- 0xC9D8E0: 0xCB0860 is also the test of the script call `World_LotSetTerrainHeight`. The fourth argument is a pointer to its flags, the last one the error list.
- 0xC9FB50: 0xB32950 is true while the state of the object designer is 1, the same that `World_ObjectDesigner_IsProcessing` returns.
- 0xC9FC60: the masks at 0x107C018 are 1, 2, 4, 8, 0x10 and 0x20.
- 0xCA7C50: 0xCAECA0 passes a style id, 0xCAEF90 passes -1.
- 0xCBC9F0: 0xF8E5C0 makes the key at 0x11ED200 from the text `FlatRoofFloor`.
- 0xCB62D0: it goes on only for a lot WITH a basement (the draft said without), for stairs from level 0 to -1. 0xB02EA0 is true when level 1 is not 3.0 above level 0.
- 0xCB5810: the box is that of an object, the caller 0xCB8C30 gives error 0x11 with it.
- 0xCC9E30: by the float at 0x10, then 0x14. Items with the same three numbers go by 0x14 alone.
- 0xCBFF90: the smaller child moves up, so the smallest number comes first.

Look at these when judging: 0xA8FA40 (0xCB5A50, only its header was read); slots 0x17C and 0x20 in 0xC9FB50; what the tile kinds of 0xAD02F0 and 0xAD0260 are (0xCB2070, 0xCB62D0); the tools behind the deque of 0xCBFF90 and the items of 0xCC9E30.

Remarks, not in the bug list: 0xC9DEB0 does not look at the results of 0xC9DA20; 0xC9EE70 looks only at the first error, so a 0x79 in front hides others [inferred: whether two can come together was not read]. No new EA bugs so far.

## Batch 15-11: result
- The blind reader agreed on the action of 24. Low confidence for 0xC9FB50, 0xC9FC60, 0xCB5E50 and 0xCB62D0; these four were read again and hold. 0xCBFF90 differs: the blind text calls the key a float, the listing turns a whole number into a float and multiplies it by 0.25, so the smallest number does come first, as proposed.
- Four texts were corrected after the freeze (`prop0-frozen.txt` has the old ones), names unchanged, all seen again in the listing:
  - 0xC9FC60: only the first room entry is ever used.
  - 0xCB2070: the tests 0xAD02F0 and 0xAD0260 look for a style of kind 1 or 2 (0x88 of the style, 0xAFFCC0) in the grid at 0x2A4 of the lot, not for pools. 0xA65B20 can also give error 5.
  - 0xCB62D0: the tests of level and basement come before the test of the tile kind.
  - 0xD11990: the byte says that the value at 0x50 is 0x11, not below it.
- Use: basements (0xC9D780 to 0xC9EE70), blueprints (0xC9FB50 to 0xCA0330), decks and foundations (0xCA76B0, 0xCA7C50), taking floors away (0xCB2070, 0xCBC9F0, 0xD11C10), modular stairs (0xCB5810 to 0xCB62D0), sorts and error lists (0xCBC680, 0xCBFF90 to 0xCC9E30), sledgehammer (0xD11990).

The suspicions of the blind reader, code [verified: disassembly], effect [inferred], nothing was run:

25. 0xCB2070 gives false without an error entry for a floor part above level 0 that has a deck or foundation style itself, when the tile below has none of kind 1 or 2. Effect: the sledgehammer (0xD177A0, the only direct caller seen that passes a list of its own) can refuse such a floor without a reason.
26. 0xCB62D0 gives true without an error entry when the start tile on level 0 has a style of kind 2 and the lot has a basement. 0xCB9C80 then ends its test at 0xCB9D36. Effect: modular stairs can be refused without a reason.
27. Failed allocations used without a test: 0xC9DEB0 and 0xCA0330 read a table at address 0, 0xCA76B0, 0xCBC9F0 and 0xD11990 write to address 8. The message pool (0xAE00A0) does return 0 when it cannot grow. Effect: a crash, only when the address space is used up; most likely it would stop somewhere else soon after.

Dropped or without a known effect:
- 0xC9D780 and 0xCA7C50, corners: 0xC9D780 sorts x and y but not the levels, 0xCA7C50 sorts nothing; a wrong order gives an empty range. The tools make the order right first: 0xCD10D0 (basement) and 0xCDACD0 (deck) sort the corners of the straight box and give both the same level [verified: disassembly]. The callers for blueprints and 0xD30E40, 0xD32E10, 0xD35BF0 and 0xD36180 were not read. Dropped for the two tools.
- 0xCB2070, tile outside the lot: with a list it does go on, but 0xAB7C50, 0xAB7ED0 and 0xAC8310 test the borders themselves. 0xC05430, behind 0xA65B20 and 0xA657D0, was not read. No harm seen.
- 0xCBC9F0, null lot: it tests the lot only for the first message and then reads it. That a caller (0xD09C10, 0xD1B6C0, 0xD1BC10) can pass null was not seen.
- 0xC9FC60: the loop never reaches a second entry. An effect needs an object with more than one wall line, where the first one is the wrong one; not seen.
- 0xCC9E30: the order is not consistent when two items have the same three numbers but another float at 0x10; the loops have no end test, so that could read past the items. The sort uses it only for more than 28 items. The code that fills the list (at 0x30 of the object of 0xCCB590, try 0xCCA4F0 and 0xCCA860) was not read, so this one stays open [inferred].

## Batch 15-10: result
- The blind reader agreed on the action of all 25, no low confidence. Medium for 0xC44220, 0xC47310, 0xC51C30, 0xC5BBC0, 0xC5BD00, 0xC5BD30, 0xC5BE80, 0xC5C740, 0xC9D190 and 0xC9D310, where it did not see the callees.
- Changed after the freeze (`prop0-frozen.txt` has the old lines):
  - 0xC5BE80 has a new name, `WallStyle_IsPoolOrFountainWall`. 0xF8E3E0 makes the key at 0x11ED160 from the text `Pool`, 0xF8E410 the one at 0x11ED170 from `Fountain` [verified: disassembly]. The blind reader did not see these texts; its action (equal to one of two fixed keys) is the same.
  - 0xC9D190, text only: 0xCB13C0 tests if a floor may be placed (it holds the text `World/UserMayPlaceFloorPattern`) [verified: string]. 0xCB2070 is the test for taking a floor away [inferred: its callers are the sledgehammer, the roof tools and the tests of basements, decks and stairs].
  - 0xC5BD00, text only: the value at 0xE0 is most likely the wall part of a half wall [inferred]. The wall pictures (0xC52AA0) take such a style as a wall too, and the wall is thicker only with this value and the byte at 0x151 (0xC5C130) [verified: disassembly]. The code that fills 0xE0 from the catalog was not read, so the name keeps the neutral words.
- 0xC654F0: the blind text says the last message goes out also when the mode is the same. The listing leaves at once in that case (0xC65501 to 0xC656F2), as proposed.
- 0xC5C740: the blind reader took it for a change of a value; it only reads the room id.
- Not read: what 0xC64AC0 calls, and that 0xD39660 empties undo lists stays [inferred].
- Remarks not followed up, not in the bug list: 0xC654F0 and 0xC9D0F0 write to address 8 or higher after a failed allocation; 0xC44220, 0xC44900 and 0xC44FD0 take the last entry off a vector also when the record is not found in it, whether that can happen was not read; 0xC44570 has no test for 32,768 full blocks or more; 0xC9D190 answers true without a test when the level of the first corner is above that of the second.
- Use: walls and rooms of a lot in the build tools and routing (0xC42E10 to 0xC473A0), wall pictures (0xC51C30), wall kinds (0xC5BBC0 to 0xC5BE80), build tools and basements (0xC654F0 to 0xC9D310).
- New possible EA bugs: 23, in the list below. No others.

## Batch 15-9: result
- The blind reader agreed on the action of all 25. Low confidence for 0xB98CE0 (it could not see that 0xB97BD0 removes the roof) and 0xC3AF70 (it could not see what is counted); medium for 0xB9BE60, 0xBF0890, 0xC08680, 0xC09990 and 0xC3BBE0.
- Two texts were corrected after the freeze (`prop0-frozen.txt` has the old ones), names unchanged. Both found by the blind reader and seen again in the listing: 0xC08440 with the byte set adds a room below level 0 only when its first tile belongs to the basement, without the byte it adds all (we had it the wrong way round); 0xC08680 leaves out id 0.
- Not read for the first 16: slot 0x20 of a roof (0xB9BE60), the second argument of 0xB981D0 (0xB98CE0), the vector at 0x54 of the room manager (0xC09990).
- Open in the last 9: what the entries of the object at 0x2E4 of the lot are (0xC0F310, resource 0xF56F7E8); why 0xC3BBE0 runs (its test in 0xC51C30 compares 0x35C with 0x38C, not followed up).
- Remarks not followed up: 0xC3B3D0 goes on with a null block after a failed allocation; 0xC09990 uses one old room id per entry, but only the last new id for the vector at 0x54; 0xC0F310 does not write the value at 0x81C of an entry. The found byte of 0xB9B5C0 is flaw 22, dropped below.
- Use: roofs (0xB98CE0 to 0xBF0890), rooms of a lot at load and after wall changes (0xC07410 to 0xC09990), wall meshes (0xC3AD50 to 0xC3BBE0), wall graph (0xC429B0, 0xC42BD0).

Possible EA bugs (code [verified: disassembly], effect [inferred]):

23. 0xC43270 (walls in a rectangle, batch 15-10) misses walls on the far edges of a lot. A wall on such an edge belongs to the tile at x = width or z = depth: the wall grid is made one row and one column larger for that (0xC45CA0), and 0xC43460 does look at x+1 and z+1 up to the size of the grid. 0xC43270 skips every tile at or beyond the size of the lot (0x174, 0x178), so it never gives these walls. Callers: 0x62C370 (string `Routing/GetWallSegmentPolysAndBounds/wallLocators`), 0xB3ECE0 and 0xCFFB90. Effect: routing may not see a wall that stands exactly on the far edge of the lot. Whether the game lets a player build there, and whether routing gets these walls another way, was not read. Not run.
24. 0xC09130 reads the rooms of an old lot (version below 0x12) row by row into a buffer of 0x400 bytes on the stack, 16 bytes per tile, without a test of the length. That is room for 64 tiles. Effect: none for lots up to 64 by 64; only a damaged file or a deeper lot would write past the buffer. Found by the blind reader, seen again in the listing. Where the size comes from (0xC07F70) was not read.

Flaw 22, dropped (no effect for a player) [verified: disassembly]: 0xB9B5C0 with the byte set counts a roof as found before the last test (0xB97540). Of the 10 call sites (9 through 0xB9BDB0, 1 in 0xB9BDD0) only 0xC5C829 sets the byte. It runs only after 0xB97F80 found a roof on that level that passes 0xB97540. 0xB97540 (0xC04450) can be true only for the roof types 1, 2, 3, 6, 0xA, 0xB, 0xC, 0xE, 0x12, 0x13, 0x14, 0x17, 0x18 and 0x19, the same list that 0xB974B0 (0xC04400) lets through. So a fitting roof is always there and the wrong case cannot happen.

## Batch 15-8: result
- The blind reader agreed on the action of all 25. Low confidence for 0xB6F7B0 (it could not tell what is tested); medium for 0xB16B40, 0xB19D90, 0xB28A50, 0xB2BA60, 0xB53EE0, 0xB540A0, 0xB552B0, 0xB6F550 and 0xB96380.
- It found bugs 19 (for 0xB1D2F0) and 20 by itself, and bug 21 below.
- One text was corrected after the freeze (`prop0-frozen.txt` has the old one), name unchanged: 0xB2BA60 does not make the model again. 0xB2B890 fills the list at 0xA0 through 0xB26340, with the same key, and returns without making the model; 0xB2BA60, called from 0xA6C060, makes it later [verified: disassembly]. What the object at 0x248 of the lot must report first was not read.
- Still open: what slot 0x50 of a roof tests (0xB96380); the second argument of 0xB28A50 (we say level of detail, the blind reader says level, both inferred); the order of the key parts in 0xB6F550.
- Remarks not followed up: 0xB18150 has no safe path for a direction above 6; 0xB971F0 does not release the old value of the out reference; 0xB53EE0 and 0xB540A0 do not fill in the lot id of their message.
Use: modular stairs of a lot (0xB16B40 to 0xB1E7B0, manager at 0x2B4 of the lot) and their pictures (0xB28A50, 0xB2BA60), room lists of the partition manager (0xB4E960 to 0xB552B0, at 0x298 of the lot; 0xB552B0 runs at load), rain puddles (0xB6F550 save, 0xB6F7B0), roofs (0xB96380, 0xB971F0).

Possible EA bugs (code [verified: disassembly], effect [inferred]):

19. 0xB1D2F0 and 0xB4EAD0 make a message first and post it only when it holds something. When it is empty they return without a release, so the block stays used. Effect: a leak of about 32 bytes (48 for 0xB4EAD0) for each change of walls on a lot without modular stairs; small. That the pool never takes it back by itself was not read.
20. 0xB53EE0 and 0xB540A0 hand their message to 0xAB4BC0 without a reference of their own. 0xAB4BC0 drops it when the byte at 0xC9 of the lot is set or 0x364 is 0, so the message and its room list leak then. The other lists (0xB542C0, 0xB54470, 0xB54590) hold and release a reference. How often a lot is in that state was not read.
21. 0xB6F7B0 sets its done byte at 0x38 before it tests the product flag, the world and the lot, and only 0xB6FA70, called when the lot makes the object, clears it. Found by the blind reader, seen again in the listing. Callers read afterwards:
    - The first tests cannot change later, so they do no harm: bit 0x8000 is a product flag (the object is made only with it), the lot is set when the object is made, the lot type and the byte at 0x4BC (set by the houseboat call 0x792CA0) belong to the lot [verified: disassembly for the reads, "cannot change" inferred].
    - The real risk is the rain map of the weather object. 0xD6DEF0 asks 0xD6DE30, which returns 0 while the map size at 0xB08 and 0xB0C is 0. 0xD6E350 (weather update) makes the map and then sends the message 0xE81545F, on which each lot calls 0xB6F7B0 (0xAC7F40). The other caller is the snow job of the lot floors (0xAA63A0 through 0xAB1BB0 and 0xB6FE00), which tests only the product flag, not the map [verified: disassembly].
    - If that job runs before the map is made, the set stays empty, the byte is set and the message does nothing. Effect: no rain puddles on that lot until it is loaded again [inferred].
    - Open: whether the job can run before the map is made (it is started from 0xAEA680 and 0xD6E350), and the limit at 0x108A234 that a value of 0 must fail. Not run.

## Batch 15-7: result
- The blind reader agreed on the action of all 25. Low confidence for 0xAFDB60, 0xAFDDE0, 0xAFF530 and 0xB046C0 (it could not tell what the tests are for); medium for 0xAF8830, 0xAF8B40, 0xAF9C50, 0xAF9CE0, 0xB0AA60, 0xB0C3C0, 0xB0D010 and 0xB16700.
- One text was corrected after the freeze (`prop0-frozen.txt` has the old one), name unchanged: 0xAFD780 keeps the sign, so a negative angle stays negative. Found by the blind reader, seen again in the listing.
- Remarks not followed up, callers not read: 0xAF7F40 starts the cursor at the first point, not at the lowest one; 0xB0AA60 accepts x or y equal to the size of the lot; 0xB046C0 has a path without a null test. The map at 0x1B4 behind 0xB0C3C0 stays open.
Frozen in `l15g7/prop0.txt` (`prop0.sha`). The words `thunk_floor` left in that input are the C library, not a name of ours.
Use: loops over tiles and tile quarters (0xAF7F40 to 0xAF8B40), points and snapping in the build tools (0xAF9050 to 0xAF9CE0, 0xAFD6C0, 0xAFD780), outdoor test for scripts and routing (0xB046C0), wall, stairs and basement checks (0xAFF530, 0xB0C3C0, 0xB0D010, 0xB16700).
Look at these when judging: what the map at 0x1B4 of the room manager holds (0xB0C3C0, also the open point behind 0xA65720; its writer was not found); the side numbers of 0xAFDB60; which side 0xB16700 leaves out; the case where 0xB046C0 stops early.

Possible flaw (code [verified: disassembly], effect [inferred]):

18. 0xB06410: its own string says "closest elevator", but it takes the first one found in the 3 by 3 tiles, lowest x, then lowest y, floor below before floor above. Effect: with two elevators side by side a new one can line up with the wrong one. Not run.

## Batch 15-6: result
- The blind reader agreed on the action of all 26, no text was changed. Low confidence for 0x628D10 and 0xADDB20 (it could not tell what they are for); medium for 0xAD89A0, 0xAD8B60, 0xADD6A0, 0xAEC650, 0xAECB20 and 0xAF1790. The purpose of 0x628D10 stays [inferred].
- It found by itself that 0xAECB20 never clears the bit and that 0xAF07C0 leaves out the last row and column (bug 16).
- 0xAD8B60: it called the test of the second tree at 0x10 of the node, not 0x20, a possible bug. More likely 0x10 is the key of that tree and holds the kind; the code that inserts was not read for this [inferred].
- Not followed up: 0xADD8C0 has no test for a picture narrower or lower than 2 pixels; 0xAF1190 goes on with a null map after a failed allocation; 0xAF1790 trusts the byte at 0x14 of its context after a failed read.
Use: error list of the build tools (0xAD89A0, 0xAD8B60), far pictures of lots (0xADD8C0 to 0xADDB20), ground paints of a lot, loading of old saves and pond water (0xAEC3D0 to 0xAF1F20), routing graph at the lot edge (0x628D10), shore corners for the routing of the lot floor (0xAEDC50).
Look at these when judging: the use of the vector in 0xADDB20; the order of x and y in 0xAECB20; what the two object flags (0xB02A00, 0xB02A30) stand for; the purpose of 0x628D10, taken from its one caller, 0x63B710, which was read only in part.

Possible EA bugs (code [verified: disassembly], effect [inferred]):

16. 0xAF07C0 and 0xAECB20 fill the same bit map by different rules: after loading a bit is set when the water is at most 0.25 below the ground, while editing only when it is above the ground, and there the bit is never cleared. 0xAF07C0 also leaves out the last row and column of corners, though it makes the map one larger than the lot each way. Effect: the edge of a pond can differ a bit before and after a reload. The readers of the bits were not read.
17. 0xAEDC50: the loop over the corners stops one short of the last row and column, while the test of the neighbours includes them. So a corner on the far edge of a beach lot never enters the shore list as the dry one. Effect on routing not read.

## Batch 15-5: result
- The blind reader agreed on the action of all 25. No low confidence; medium for 0xAA3E00, 0xAB22B0, 0xABDB40, 0xABDF30 and 0xAD7EE0.
- One text was corrected after the freeze (`prop0-frozen.txt` has the old one), name unchanged: 0xAA4D10 takes the pointer to the value first, then x, y and level. Found by the blind reader and seen again at the call 0xAA522D.
- 0xABDB40: "open to the sky" is settled [verified: disassembly and strings]. 0xAA6160 and 0xAA63A0, jobs for the snow on floors, build one set per level and hand them to 0xACCBC0. 0xAC0D90 (string `Lot/GetExteriorTilesUnderRoofAndFloors`) puts in the outdoor tile parts that have a roof or a floor above them, 0xABF130 (string `Lot/MarkExteriorObjectUnderRoof`) works on parts under objects. So "not in the set" means nothing above. The candidates named below are wrong: 0xAAD5B0, 0xAAEC10 and 0xAAED80 only use a stack offset of the same number.
- Remarks of the blind reader that were not followed up: 0xAA3E00 goes on with a null object when the level is not found; 0xAA4D10 has no test for 32,768 full blocks or more; 0xABDF30 does not test that it takes off more groups than there are; the constructors 0xAD75A0, 0xAD77E0, 0xAD78C0 and 0xAD7940 test the lot for null for the id but use it anyway. Callers were not read for these, so they are not in the bug list.
Use: floors of a lot (0xA984D0 to 0xAA5150), lot changes (0xAB22B0, 0xABDF30), puddles and leaves (0xABDB40, 0xAC09E0, 0xAC0B10), error records of the build tools (0xAD7550 to 0xAD8790).
Look at these when judging: the flag at 0xC8 in 0xAB22B0; "open to the sky" for 0xABDB40 is taken from its callers 0xB04810 and 0xB6FE00, the code that fills the sets at 0x434 was not read (candidates 0xAAD5B0, 0xAAEC10, 0xAAED80, 0xB5D4B0 to 0xB5DB70); the byte at 0x5A of the message in 0xAA3E00, whose use was not seen; what 0xAB7D00 and 0xABCB80 do with the list in 0xAC0B10.

Possible EA bug (code [verified: disassembly], effect [inferred]):

15. 0xA984D0: with the mask it looks for the first marked corner, but starts the lowest and the highest value with the first height of the array, marked or not (0xA985C4 reads the start of the array). Without a basement that corner is on level 0 and always marked, so nothing goes wrong. With a basement the height of corner 0 of the lowest level always counts. Effect: the bounding box of such a lot can be a bit too large; not measured.

## Batch 15-4: result
- The blind reader agreed on the action of all 25. Low confidence only for 0xA65720: same action, but it could not tell what the tests mean; ours stays marked [inferred] there.
- One text was corrected after the freeze (`prop0-frozen.txt` has the old one), name unchanged: 0xA96420 marks three corners of a tile, not four (bug 14), found by the blind reader and seen again in the listing.
- 0xA8FBE0: the blind text for level 0 with the byte at 0x4BC set is wrong (it says true outside the border); the listing gives false at 0xA8FC46, as proposed.
- Remarks of the blind reader that do not matter now: null texts in 0x9C8630 (its one caller, 0x895210, always passes valid ones); a level below the lowest one is not refused in 0xA90780, callers not read.
Use: Sims3Pack export and upload (0x9C6070 to 0x9C8AD0), floors of a lot (0xA8CD30 to 0xA96420), ceiling mesh (0xA4BCD0 to 0xA4C880), wall placement (0xA65720). Open: the 2 bit value of 0xA8E340, the room test 0xB0C3C0 behind 0xA65720. 0xA908B0 has one caller, 0x628D10 (open row of 15-1): read that one again with it and 0xAEC3D0.

Possible EA bugs (code [verified: disassembly], effect [inferred]):

11. 0xA96420: it only reads the floor grid, but uses 0xA942C0, the access for writing, which unpacks a shared block of 4 by 4 tiles into 16 full cells of 8 bytes. One run unpacks every shared block it visits on all levels but 0. The only caller seen of the packing test 0xA8CE90 is 0xA96F50, so the memory stays used until that runs. Effect: some extra memory per lot, 128 bytes per block; not measured.
12. 0x9C6070: an index that is too high gives a null entry, which is then read at 0x24, a crash. The one caller, 0x896310, counts its index up to a number it is given; whether that can be too high was not read.
13. 0x9C80D0: the results of writing the header and the manifest are not looked at. Together with bug 8 a full disk can give a cut Sims3Pack that is reported as good.
14. 0xA96420: a tile marks its own corner, the one at x+1 and the one at x+1, y+1. The one at y+1 is marked only in the last column. So a floor area on a level other than 0 misses the corner at its lowest x and highest y. Effect: when just that corner is the highest or lowest one, the stored height range of the lot is a bit wrong. Found by the blind reader.

## Batch 15-3: result
- The blind reader agreed on the action of all 25, no low confidence. It found bugs 6, 8 and 9 by itself.
- Two texts were made more exact after the freeze (`prop0-frozen.txt` has the old ones), names unchanged: 0x954CF0 clears the byte at 0x90 only when the hand over worked; 0x9B2690 also stops at an empty line. Both read again in the listing.
Use: save (0x954050, purpose inferred), routing and locomotion (0x85CB90, 0x85CC20, 0x954CF0, 0x955C30), Sims3Pack install and export (0x9A7EB0 to 0x9C5F20). Open: the meaning of the float per object in 0x85CC20.

Possible EA bugs, numbers go on from the list below (code [verified: disassembly], effect [inferred]):

6. 0x9C1000: the loop keeps the old start and end of the key vector, but adds PNG keys to that same vector. When it has to grow, 0x6D3810 moves the data and the loop goes on in the old block. Whether that block is freed was not read to the end of 0x6D3810. Effect if so: a preview picture left out of a list, rarely a crash.
7. 0x9C5E30: the file of the stream at 0x120 is deleted before the stream is closed. If it was opened without delete sharing, Windows refuses and the temporary file stays on the disk. The open call was not read. 0x9C80D0 does it in the right order.
8. 0x9C5960: the result of a write is ignored, and a read that gives nothing while bytes are left loops without end. With a full disk an export can report success with a cut file.
9. 0x9C0300: when the source gives fewer bytes than its size, the new memory stream is not released, a small leak.
10. 0x9B2690: an empty line in the work list of the launcher ends the reading, and the file is deleted all the same, so the entries after it are lost without a message. Whether the launcher ever writes an empty line was not checked. Found by the blind reader.

## Bug 4 (0x83B590): can a mod reach it?
Yes by the code, in the locomotion XML that 0x844F40 reads at start (first `LocomotionConfig.xml`) [verified: disassembly for the checks, crash inferred, not run].
- `Clip` elements: safe. The code before 0x845BEF skips names of 64 characters or more.
- `name` and `classifiers` of a move controller (0x84564B, 0x84569B through 0x9B1FE0): no length check. 256 characters or more overflow the buffer. A missing attribute gives a null text, which 0x9B1FE0 reads without a test.
- Clip attributes such as `start`, `cycle`, `stop` (0x8402A0, 0x840080, 0x8401B9): no length check, limit 63 characters. It is reached only when the name is not known yet and a clip resource with the hash of that name exists, so the mod must ship such a clip too.
- An ordinary clip or animation mod does not touch this XML. Only a mod that replaces the locomotion XML can reach it; no such mod was looked for.
- The callers 0x7474A0 and 0x87BBB0 and the others of 0x83B590 were not checked. 0x9B2610 is safe: its lines are 255 bytes at most.

## Batch 15-2: result
- The blind reader agreed on the action of all 25. Low confidence only for 0x83B080: what the record stands for is open.
- Three texts were corrected after the freeze (`prop0-frozen.txt` has the old ones), names unchanged: 0x816AA0 stops at the first room without a portal, found by the blind reader and seen again in the listing; 0x815E00 and 0x85B190 no longer name colours whose byte order was not read.
- Use: routing (0x83AC20, 0x85B000 to 0x85B430; the sort and heap helpers serve one sort, 0x83DD70), memory (0x7CCE20, 0x7CCEA0), crash (0x83B590, bug 4).

## Batch 15-1: result
- The blind reader agreed on the action of all 24. Weak points on its side: 0x59FD70 and 0x69EFC0 (low confidence, purpose guessed), the shape of 0x6C9270 not seen. For 0x59FD70 it put the 16 byte id second; the call in 0x9C0D70 passes input stream, output stream, id, as proposed [verified: disassembly].
- 0x628D10 was read but not proposed: it only makes sense with 0xA908B0 and 0xAEC3D0, both in this lane. Read the three together.
- Use: save and load (0x4DD510 to 0x4DDF50, 0x4AE0F0, 0x565830, 0x5658C0, 0x56CE20), memory (0x4DEA80 to 0x4DF120); the debug lines have no use for a player.

Possible EA bugs (code [verified: disassembly], effect [inferred]):
1. 0x6C8530: the loop goes two points on per pair, but the "start point is inside" flag it takes over is the one of the END point of the pair before. Right for connected lines, wrong for separate ones: a line whose start is in view and whose end is not can vanish. Debug drawing only, players do not see it.
2. 0x59FD70: when 0x99E570 returns false the new entry array is not freed, a leak. That happens only without the text service, because the all-0 id is refused before. The result of the allocation is not tested, so a failed one writes near address 0.
3. 0x56CE20: the entry count is cut to 16 bits while all entries are written. Matters only above 65,535 entries; not checked whether that can happen (unlikely).
4. 0x83B590 (append to a 16 bit string with a fixed buffer): when the text does not fit, it goes on with a null buffer and copies to address 0 [verified: disassembly], so the game crashes [inferred]. Known limits: 64 characters with the 0 in 0x83D9D0 (clip names of locomotion, callers 0x840080 and 0x844F40, the reader of the MoveController XML), 256 in 0x7474A0 and 0x87BBB0. A player would need a mod with such a long name or a very long path; whether the callers check the length first was not read.
5. 0x816AA0: the walk over the rooms ends at the first room without a portal, so portals of later rooms are not drawn [verified: disassembly]. Debug drawing only, players do not see it.

## Batches
12 batches of 25 (the last one has 25). The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==15' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 15-1, folder `l15g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l15g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l15g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l15g1/prop0.txt > l15g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l15g1/prop0.txt l15g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l15g1/blind/out0.txt`.
7. Check `sha256sum -c l15g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l15g1/approved.txt`, one per line, then run `python addlane.py 15 l15g1`. Run it twice: the second run must change nothing.
9. In this file: state, disagreements, use (save, load, stutter, routing, clouding, memory, crash) and possible EA bugs. Commit the csv and this file only.

A row without agreement stays out of the csv and is listed here as open.

## Do not run
- `mk.py`: it overwrites grades in the shared lists. The old `add*.py` (not `addlane.py`), `gen*.py` and `doc*.py` write to shared lists or docs too.
- `run25.sh`, `tools/ghidra/names/count.py`, rows in docs/51 and the line in `docs/index.md`: for the merge only. `run25.sh` resets `docs/data` to HEAD.
- `lanes_new.py --more`: the lists are fixed.

## Limits
- Do not name functions outside your own list, also not callees: note them here.
- Addresses are those of the Steam exe 1.67; the EA exe 1.69 has others.
- `game-copy/names2` is a real copy; the paths in all scripts point to this worktree. Never delete the worktree: the frozen proposals exist only there. Old text inputs are missing, so old batch scripts can fail.
- The exe and `facts2.tsv` in the main checkout are shared, read only. No decompiled code in git.

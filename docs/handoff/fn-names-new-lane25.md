# Function names, lane 25: handoff (2026-12-24)

Branch `feature/fn-names-lane25-1224`, worktree `.claude/worktrees/fn-names-lane25-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 25 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 147, renderer 48, animation 26, objects 21. Names go only to `docs/data/fn-names-new-lane25.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

## State
| Batch | Functions | State |
|---|---|---|
| 25-1 | 25 | closed, all 25 rows in the csv |
| 25-2 | 25 | closed, all 25 rows in the csv |
| 25-3 | 25 | closed, all 25 rows in the csv |
| 25-4 | 25 | closed, all 25 rows in the csv |
| 25-5 | 25 | closed, all 25 rows in the csv |
| 25-6 | 25 | closed, all 25 rows in the csv |
| 25-7 | 25 | closed, all 25 rows in the csv |
| 25-8 | 25 | closed, all 25 rows in the csv |
| 25-9 | 25 | closed, all 25 rows in the csv |
| 25-10 | 25 | closed, all 25 rows in the csv |
| 25-11 | 25 | closed, all 25 rows in the csv |
| 25-12 | 25 | closed, all 25 rows in the csv |

Total: 300 of 300. The lane is complete; the next step is the merge, see "Merge list" below.
`addlane.py` works in this lane: the second run changed nothing.

## Batch 25-1: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; 24 proposal names stay.
- Corrected after the blind read, the frozen text is in `prop0-frozen.txt`: 0xD4C2A0 was named after invalidating only, but the callers also fetch thumbnails, so it is now ThumbnailRequest_ResolveForObject. 0xB44B00 had the test of 0xB02B30 unclear (true, so skipped, means no footprint or a part with flag 4). Smaller wording in 0x54E260 and 0x54E4F0.
- The reader gave 0x54E4F0, 0x5695F0, 0x5A9AF0, 0x6D57D0, 0x734220 and 0xD4C2A0 medium confidence; the actions are the same. Constants read from the exe: 0xF98964 is 0, 0x107A538 is 1, 0xFE3770 is 127, 0xFCC250 is 128, 0xFAA210 is -1 [verified].
- Still inferred: package in 0x734220, IK in the 0x54DD20 and 0x568BA0 to 0x569920 rows, root movement in 0x54E4F0, what 0xD4B950 does with the entries.
- Use: load: 0x4A3EA0, 0x734220. Routing: 0x7529B0. Animation: the clip track and clip controller rows. World: 0xB44B00 (placement). Renderer: the model builder rows. Script: 0x5A9AF0, 0x5A9C30, 0xD4C2A0.

### Possible EA bugs (for the later merge into fn-names-new-bugs.md)
- 0x7529B0: a call without slave arrays frees the old arrays at 0x1D8 and 0x1DC and sets them to null, but leaves the old count at 0x1E0. With an old count over 0 and a steering component on the object it then copies from address 0 (loop at 0x752B32) [verified: disassembly]. Route_UpdateRouteAnimationSpec (0x756ED0) always calls it this way; the Mult version (0x756F40) brings arrays [verified: disassembly].
  Player effect: a crash when a route that had followers gets a new walk style without them. The scripts choose the call by the slave list of the route context (SimSteeringAdaptor.ForceUpdateWalkStyle and the same code in BoatSteeringAdaptor), and that list was not seen to become empty during a route, so it is probably rare or asleep [inferred, not seen in the game].
- Script, SimSteeringAdaptor.ForceUpdateWalkStyle and BoatSteeringAdaptor: the four values of slave j are written at j, j+1, j+2, j+3 in an array of 4 values per slave, not at 4*j [verified: decompiled code]; the native side 0x753C50 reads 4 values per slave [verified: disassembly]. With two or more slaves the specs overwrite each other and the later ones are mostly 0; one slave is right.
  Player effect: Sims or objects that move along in a group of two or more followers can get the wrong walk style after a change of walk style on the way [inferred, not tried in the game].

## Batch 25-2: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; all 25 proposals stay, no correction, no disagreement.
- The three open points, read again [verified: disassembly]: 0x705520 returns level, x (from the second key byte), z (from the fourth), and 0x7055D0 takes z as the row and x as the column. 0x6F6F10 ends with distance / (far - near), at most 1, then at least 0.1 only with flag 0x2000, then 0x6FD250. 0x93EAA0 only sets bit 0 at 0x34 through 0x573320; what the bit asks for stays [inferred].
- The reader gave medium confidence to 0x569990, 0x6F5460, 0x6F6F10, 0x6FC9E0, 0x6FCB60, 0x6FD430, 0x7054F0, 0x93E9E0, 0x93EA40 and 0x93EAA0; the actions are the same.
- Use: renderer: the SceneModel, SceneObj and SceneQuadtree rows (culling, fades). Animation: 0x569990, 0x93EBE0.
- Constants read from the exe: 0xFBD498 is 5, 0xF988F0 is -0, 0x106E33C is 0.1, 0x106D6CC is 0.01, 0xFFA31C is 15000, 0xF98A58 is 2 [verified].
- `game-copy/names2/c.py ADDR..` prints a float constant of the exe; `je.py START END LO-HI..` prints the jumps into a range with the compare before them (for message numbers).

### Possible EA bug
- 0x705B70: when a scene object moves but stays in the same quadtree node, the function returns without a call of 0x7062C0. Only 0x7062C0 widens the height range of the node (0x24 and 0x28) for an object, and the frustum query 0x705CB0 builds the box it tests from that range [verified: disassembly]. An object that rises or sinks inside its node can so lie outside the tested height range.
  Checked for another way to widen the range: 0x705B70 is the only caller of 0x7062C0, and its own callers 0x6FAD70 and 0x6FCBD0 only pass the object and its box. The remove and count helpers 0x706200 and 0x7060B0 do not touch 0x24 and 0x28. So nothing on these paths widens the range [verified: disassembly]; the fault in the code is confirmed, the effect is not.
  Player effect: such an object can vanish at some camera angles when nothing else in the node reaches that height [inferred, not seen in the game]. The range never shrinks, so nodes with tall objects hide it.

## Batch 25-3: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; all 25 names stay. The reader gave 0x80B6D0 and 0xA56650 low confidence only because the callees were not in its text.
- The four open points, read again [verified: disassembly]: 0xA56650 gives 0xA9BEC0 the id, the tag, the level plus 1, the box at 0x28, the centre, the angle, the half sizes and 0 (the proposal had left out the box and had another order; corrected, frozen text in `prop0-frozen.txt`). 0xAED220 is true at the first cell where the grid at 0xC8 is higher than the terrain. 0x80B8B0 has the two cases as proposed. 0xA562C0 picks the triangle from the whole mask; the blind reader found this without a hint.
- Constants read from the exe: 0xF9A5F8 is -0.5, 0x1020800 is 0.5, 0x102082C is 0.123 [verified].
- `raw.py START-END..` in `game-copy/names2` prints the plain instructions with all pushes, for argument numbers. Start on an instruction, else the text is wrong.

### Possible EA bug
- 0xA562C0 (tile against a curved pool): the loop runs over the four bits of the part mask, but the triangle to test is picked from the whole mask (bit 8, then 4, then 2, else 1), not from the bit of the loop. With mask 0x0F the triangle of bit 8 is tested four times and the other three never [verified: disassembly, 0xA56310 to 0xA563FB]. Callers with the full mask exist: 0xB06A80, 0xC73980 and 0xCF6304 write 0x0F; masks with one bit (0xB01B50) are right [verified: disassembly].
  Player effect: 0xAD0860 and 0xAD1B90 ask if any part of a tile lies in the pool. A tile that the curved edge covers only at the two corners with the higher x is then taken as dry, so a pool check at a curved edge can depend on the side of the pool [inferred, not seen in the game].

## Batch 25-4: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; all 25 names stay. The reader was unsure of the switch tables, which were not in its text; they were read from the exe [verified].
- Four texts corrected, no name (frozen text in `prop0-frozen.txt`): 0xB48480 gives 0x10 and 0x20 back unchanged; 0xB484F0 also writes the side for other sides, without a move; 0xC100F0 turns the second vector as a direction, without the translation (found by the blind reader); 0xB024E0 moves equal ends apart.
- Use: placement: 0xB02460, 0xB024A0, 0xB02770, 0xB02970, 0xB02600. Renderer and terrain detail: the LotTerrain and StiltedFoundation rows. Load: 0xC0FCA0. World: the TileSide and PartitionManager rows.
- Notes written before the blind read:
- Check while judging: the order of the ends in 0xB024E0 (the first end is the higher one), which argument of 0xC0FCA0 is the group, the direction of the depth test in 0xC100F0 (ground more than 3 below the sea), and that 0xB02770 skips the level test in the three cases named.
- 0xAF4E50 can make a child equal to its parent when a side spans two points; 0xAF4170 stops at a small size before that, so no endless splitting was seen [inferred: the sizes at 0x11834B8 to 0x11834C4 were not read].
- `sw.py d|b ADDR COUNT` in `game-copy/names2` prints dwords or bytes of the exe, for switch tables.
- No possible EA bug found in this batch.
- The points above, read again before the blind answers were seen [verified: disassembly]: 0xB024E0 is true only when the second argument is one level above the third, and looks under the second one. On an axis where both ends are equal the points move 0.1 apart, not towards each other (0x1071F74 is -0.1). In 0xC0FCA0 the group is the sixth argument, the instance the third and fourth, the fifth the second object. 0xC100F0 adds the instance only when the sea height less 3 is above the ground. 0xB02770 skips the level test in the three cases named. The sizes at 0x11834B8 are 2, 0.01, 4 and 2, so 0xAF4170 does stop [verified: read from the exe].

## Batch 25-5: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action, none with low confidence. No proposal rejected; two names and six texts corrected (frozen text in `prop0-frozen.txt`).
- Renamed: 0xC5D010 and 0xC5D690 from WallTool_ to BuildTool_, because the callers of 0xC5D920 include the basement and deck foundation tools [verified: tag strings]. The blind reader also found that the argument order was wrong in both: the level offset is the third argument, the output vector the fourth [verified: disassembly].
- 0xC5D010, last part: two edges per step, for the sides at both z values and then for the sides at both x values. When only x or only z grows, only the two sides in that direction are listed [verified: disassembly].
- 0xB09160, end: true when an object on the tile has a wall segment entry equal to all six bytes of the edge; it then writes the 64-bit id of the object to the third argument when that is given [verified: disassembly]. The camera code looks the object up by that id.
- Room list at 0xD0 (of Lot_PartitionManager): filled by 0xB542C0 from the room partition of kind 0; the tag string there is UpdateFogOfExplorationRoomListImpl [verified: disassembly]. So the camera is also stopped at an opening when the room behind is under the fog of exploration [inferred: which rooms go into the list was not read].
- Message 0x0876E2ED covers both [verified: disassembly]: 0xB4F750 sends it after a change of the half wall top layer, 0xB4D2E0 after a change of the other wall pattern layers; 0xD1F270 chooses between the two by a byte. The receiver 0xA6EA00 goes on only for a product of style type 1 (fence, 0xA6C5D0).
- 0xB49C40: the sets at 0x18 and 0x58 are made as a pair (0xAFD650), the one at 0x98 alone (0xAFD430) [verified: disassembly]; pair is the sides and single is the top stays [inferred].
- Use: stutter and camera: 0xC5CDF0 (called by the camera update). Build mode and renderer: the other rows. No use for save, load, routing or crash work seen.
- Notes written before the blind read:
- Folder `l25g5`: `addr.txt`, `rows.txt`, `callers.txt`, `sq.txt` (bodies), `ctx1.txt` (callees), `ctx2.txt` (callers). All 25 bodies were read once. Read `sq.txt` without 0xC5D010 and 0xC5D690: these two are half of the text.
- The object in ecx of the 0xB48xxx to 0xB4Fxxx rows is Lot_PartitionManager (lot part 0x298); 0xC is the lot, byte 0x74 of the lot allows messages. 0x44 + 4 * kind: room partitions. Edge graphs: 0x54, 0x58, 0x5C (product flag bits 10, 9, 8 at 0x90), 0x60 (fence arches, products of style type 2), 0x64 (walls and fences), 0x68 (a graph whose product is the fixed key of 0xC5BFE0). Product by edge: 0x6C for 0x64, 0x90 for 0x60. 0x8C: fence posts by point (x, z, level), with a 0x30-byte pattern set. Pattern sets (0x40 bytes) of an edge: 0x9C and 0xA0 for 0x64, 0x94 and 0x98 for 0x68 [verified: disassembly].
- Which member is what, from the tag strings at the allocations in 0xB48990 and 0xB48CD0 [verified: disassembly]: 0x6C WallLayer, 0x8C FencePostLayer, 0x90 FenceArchLayer, 0x94 PlatformWallPatternInfoMap, 0x98 PlatformWallLayer, 0x9C HalfWallTopPatternInfoMap, 0xA0 HalfWallTopLayer. The six edge graphs 0x54 to 0x68 all have the tag WallGraph.
  So the half wall top is 0x9C and 0xA0, looked up with the edges of graph 0x64; it has no graph of its own. Graph 0x60 with layer 0x90 holds the fence arches, graph 0x68 with 0x94 and 0x98 the platform walls. The earlier guess that 0x60 and 0x90 are the half wall tops was wrong.
- Checked while judging, answers above: all sides of the rectangle in the last part of 0xC5D010 (from 0xC5D363, not read again), the upper and lower side in 0xC5D690, what the room list at 0xD0 in 0xC5CDF0 means, the result of 0xB09160 (its end was not read), whether message 0x0876E2ED is for fences, half walls or both, the third pattern set in 0xB49C40, and whether the level that the callers of 0xC5D920 pass fits "level offset".
- 0xB49790 has no test for a missing edge; its only caller 0xD2E8F0 checks first through 0xD45BD0 and 0xB48760, so this is no bug [verified: disassembly].
- `hs.py STR..` in `game-copy/names2` prints each string of the exe that contains the text, with the code that uses it.
- Style type of a product: 0xC5BB80 reads 0x8C; 0xC5BD30 is true for 1 (fence), 0xC5BD90 for 2.
- 0xB49390, 0xB493E0, 0xB49B50: constructors of messages (0x68, 0x58 and 0x60 bytes, table 0x107E790; ids 0x312FAF14 for the first, 0xB12F8CC1 for the third). 0xC5CDF0: camera test for a move between two points against walls; 0xC5D010 and 0xC5D690: list of the edges of a rectangle, or of a diagonal one, chosen in 0xC5D920.

### Possible EA bug
- 0xC5CCD0 (handles the post at one end after a fence arch, an edge of the 0x60 graph, is removed, from 0xC5CDC0): when the product of the post is known it goes on only for style type 2 (0xC5BD90), then calls 0xB4AD50, which removes only for style type 1 (0xC5BD30) and else returns false. For a known product the post is so never removed on this path. The sister function 0xC5C4A0 tests type 1 before the same call and is right [verified: disassembly, 0xC5CD07 to 0xC5CD27 and 0xB4AD50 to 0xB4AD9B].
  The blind reader, without a hint, read the same path (goes on only for type 2, then a call that removes only for type 1).
  Player effect: a post of a removed fence arch could stay behind [inferred: that a post can have an arch product was not shown; not seen in the game].

## Batch 25-6: notes
- The checksum of the frozen proposals was right before judging. No blind answer describes another action; all 25 names stay, none rejected. Two texts corrected (frozen text in `prop0-frozen.txt`): 0xC6E8D0 writes the dword 1 before the length; in 0xC6F1B0 the string is now verified to be the name.
- 0xC6F1B0: 0xC60DA0 goes through the layers at 0x9C of the world manager and compares this string at 0x50 with the asked name (NHoodLotLayer, NHoodPlopLayer); when none is found the callers give the same text to 0xC64420, which makes a lot or a layer and passes it to 0xC6F1B0 [verified: disassembly].
- 0x11D3C84 is the async loader [verified: disassembly]: 0x738670 makes the object with 0x728880 (tag ResourceSystem/AsyncLoader, constructor 0x728690, table 0xFFD388), starts it and gives it to 0x727290, the only place found that writes the global. This closes point 1 below.
- Low confidence of the reader: 0x7F3EC0, 0xC6E7F0 and 0xC6E8A0, only because the callees were not in its text. 0xC6E1C0 tests the position against the world bounds and sets the height of the ground; 0xC6DE80 calls TreeComponent_Create (0x95EC10) and comes from the script World_LotClusterTreesImpl [verified: disassembly]. The reader took the SACS rows for a resource cache; the actions are the same.
- Use: save: 0xC6E8D0, 0xC6FC50, 0xC6FE10, 0x949AF0. Load: 0xC604B0, 0xC6F430. Animation: the SACS and locomotion rows. Placement and routing: the footprint rows.
- Notes written before the blind read:
- Folder `l25g6`: `draft.txt` (proposals, not frozen), `sq.txt` (bodies), `ctx1.txt` and `ctx2.txt` (callees), `ctx3.txt` (callers and class code), `callers.txt`, `cx1.txt` (code around the calls).
- 0x842700 is one repeated pattern: 111 numbers with limits and a few group and switch calls after the members are set up. In the blind input this body alone is about 33 KB; give the readers the whole input split in two.
- Members used by the 0xC6xxxx rows [verified: disassembly]: object manager (base of the lot): 0xC world manager, 0x48 and 0x4C own 64-bit id, 0x50 a string, 0x60 path, 0x70 file database. World manager: 0x84 memory database, 0x88 the value the context takes with it, 0x1B4 a switch that makes the save write the metadata afresh. The filter class has the tag World/CopyKeyFilter (0xC6FB60).
- 0x7D8F00 takes (target, source, filter, ..): follows from which database is asked for the count; its body was not read for this [inferred].
- Frozen proposals: sha256 24a79573f3a58c1a91c102dc3b5fafbfbc4a9390c0f8bc10559840feabb617b7. `fix.py` made them from `draft.txt`; `pa.txt` and `pb.txt` are the two halves for the blind input, not separate proposals.
- The seven open points, read before the freeze:
  1. The object at 0x11D3C84 is taken as ResourceSystem_AsyncLoader (table 0xFFD388): slots 0x34 and 0x3C fit the calls noted in docs/539 [inferred: the store into the global was not found]. Slot 0x3C (0x728DB0) gives a request back; slot 0x40 (0x729060) raises the priority of the read and waits for its job [verified: disassembly]. Both rows work on the member at 0x44 of the SACS state machine driver, made by 0x7F5F40, whose tags are SACS/DecisionGraphExecutionContext; the maps at 0x68 and 0xAC both have the tag mPreloadList [verified: disassembly]. Both rows renamed to SACS_ExecutionContext_.
  2. 0x949B50 makes the object of vtable 0x1043B20 with the tag Objects/ModelComponentIOContext [verified: disassembly]. The guess CasPart was wrong; now ModelComponentIOContext_Save.
  3. The text at 0xFB9684 is empty, so 0xC6F1B0 skips empty texts [verified: read from the exe]. That the string at 0x50 is the name stays [inferred].
  4. The texts at 0x1166204 are snow, deep snow and rain; those at 0x1166210 are right foot, left foot, right hand and left hand [verified: read from the exe].
  5. 0x34 is the extended footprint (tag ExtendedFootprintResource), made by 0x948A40 only when the tree component has more than one tree: the polygons of 0x28 and 0x30 once per tree. 0x948BA0 and 0x948E20 fill the flags: 0x58 (FootprintFlags) from 0x28, 0x48 (DynamicFootprintFlags) from 0x2C, 0x68 (RoutingSlotsFootprintFlags) from 0x30 [verified: disassembly]. 0x948370 is renamed to CollectRoutingSlotPolygons.
  6. 0x844380 inserts into the map at 0x4C of the locomotion manager, 0x8425D0 into the one at 0x6C [verified: disassembly of 0x844F40].
  7. 0xC6E8D0 does not read its second and third arguments [verified: disassembly].

### Possible EA bug
- 0x948200 divides by the number of flags without a test for 0. The flag list has one entry per polygon of its footprint (0x948BA0, 0x948E20), and 0x948530 and 0x948370 test only that the footprint itself exists, not that it has polygons [verified: disassembly]. So a cluster of two or more trees whose footprint resource, or routing slot list, has no polygon divides by 0 there.
  Player effect: a crash when the footprint of such a tree cluster is collected, in 0x806770 or 0x80CB40 [inferred: whether a tree with an empty list exists in the game or in custom content was not checked; not seen in the game].

## Batch 25-7: notes
- The checksum of the frozen proposals was right before judging. All 25 blind answers describe the same action; none rejected. The blind reader gave low confidence to 0x80C6B0, 0x80C9F0, 0x949D40, 0xAF44E0, 0xB324D0 and 0xB33E40, mostly because the callees were not in its text; argument orders and flag bits agree.
- The reader saw one more thing: 0xB34010 adds the -1 of a failed 0x60A880 to the built-in count. 0x60A880 fails only for a kind of 8 or more, and the kinds here are 1 to 7, so this cannot happen [verified: disassembly].
- The reader also found the return value 0 in 0xB39AC0 and the null read there, without a hint.
- Texts corrected from the disassembly before the blind answers were seen (frozen text in `prop0-frozen.txt`): the seven open points below. One rename: 0xB32D70.
- The seven open points [verified: disassembly]:
  1. 0x80C6B0: 0x949DB0 gives the component + 0x60; the function reads the y of the second vector there (0x10) and adds the float at 0x24 of the component with the mask at 0x11ECF08. That this is the top and a height stays [inferred].
  2. 0xAF44E0: with the bit set 0x6FAB50 leaves the pass mask at 0x34 at 0, and the culling tests that mask (0x6E59B4). So the bit hides and the name stays.
  3. 0x94A740: 0x94AEA0 is called at 0x94BCBF between stream writes (0x4DDBD0, 0x4DDAD0), so it is the save.
  4. 0xB32D70: table 0x106B920 is written by 0xB32D30 (ObjectDesignerService_InitTextureHolder), not by the preset list. Renamed to ObjectDesignerTextureHolder_QueryInterface.
  5. 0x80C9F0: 0x80C550 is true when the sea level is above the ground. The proposal is right.
  6. Slot 0x40 of table 0xFB2600 is PackedFile_DeleteRecord (0x4A85A0), slot 0x34 PackedFile_OpenRecord (0x4A94C0), slot 0x60 reads the dword at 0x2D0 (0x4A66B0).
  7. 0xB33CA0: a missing product of 0x319E4F1D goes on to the lookup of 0x515CA4CD, then to that of 0x0418FE2A. Now in the text.
- Use: Create a Style and CAS (the ObjectDesigner rows), routing: 0x80C6B0, 0x80C9F0; renderer: the LotTerrainLOD and EdgeVertices rows; save: 0x94A740.
- New scripts in `game-copy/names2`: `sc.py HEX..` (where a dword appears), `mw.py LO-HI OFF..` (instructions that use [reg+OFF]).

### Possible EA bugs, read again
- 0x5A7BF0, leaked CAS part: **verified** in the code. The part interface goes only to a null test at 0x5A7C56 and the function returns at 0x5A7C7C without a release; the sister 0x5A7B30 releases it at 0x5A7BD2 to 0x5A7BD9. The interface lookup of the CAS part (0x5AF120, table 0xFE1AA4) adds no reference, so exactly the one of the load is lost.
  Player effect: **none found in the game**. No decompiled script calls CASUtils.PartDataRemoveDesignPreset; the CAS and catalog screens delete through ObjectDesigner.RemoveDesignPresetById (0xB39CC0), which loads no part here. Only a mod could reach it. The earlier text (a leak for each deleted design) was wrong.
- 0xB39AC0, wrong index: **verified** in the code. The return value is set to 0 at 0xB39C8E and the function returns at 0xB39C94 (0xB39C8F was the wrong address); the other path returns the index at 0xB39CA3 to 0xB39CAB. The conditions are a product at 0xA4 and a resource type at 0xC0 that is not 0; the key at 0xB8 is the preset key. 0xB391E0 (script SetPattern) sets both: walls and floors in Create a Style.
  Player effect: CASCompositorController.cs:1657 takes 0 as the index, so mSavedPresetId becomes the id of the first built-in design. Then PopulatePresetsGrid compares the design texts and puts the right id back when it finds the saved one, so the fault is mostly hidden [verified: decompiled code]. It stays wrong when that search does not reach the design; then a share right after the save (line 1694) gets the wrong id [inferred, not seen in the game]. The catalog panel uses SetObject, so the earlier text about BBCatalogPreviewPanelController is not supported.
- Null read when the load reports success without an object: the code path is **verified** at 0x5A7BA0 and 0x5A7C5E, and the same pattern is at 0xB39C9B, 0xB328F7, 0xB32EF0 (at 0xB32F81) (all test the pointer, then read through it when it is null). That the resource manager can do this is **inferred only**: its load function (slot 0xC) was not read. No player effect shown.

## Batch 25-8: notes
- The checksum of the frozen proposals was right before judging; the frozen text is in `prop0-frozen.txt`. All 25 blind answers describe the same action and all 25 names stay. Before the blind answer arrived the text of 0x7099D0, 0xD4B5B0 and 0xC8BE60 was made more exact (below).
- The reader gave 0xB099C0 low confidence, because 0xA9BEC0 and 0xC97890 are outside its input; the conditions, the turned offset and the half sizes agree. Its guess of a spatial test in 0xC8BE60 is wrong: 0x4FE350 searches the second text in the first [verified: disassembly].
- 0x709C20: argument order and byte orders read again, they agree [verified: disassembly].
- Still open: the full meaning of the product members used by 0xB099C0.
- Read before: 0x11ED034 is the build catalog (tags Lot/CTCatalog). Its lists by the tags in 0xC8E500: 8 PartitionProducts, 0x1C WallProducts, 0xC0 ObjectProducts, 0xD4 SimKeyObjectProducts, 0x1D8 StoreFeaturedItems [verified: disassembly]; 0xE8 RoofProducts follows from the order of the tags [inferred]. 0x11EB4F8 is the lot content manager.

### Read again while judging
- 0x7D8F00 takes (target, source, filter) [verified: disassembly]: 0x7D8870 and 0x7D8960 list the keys of the second argument through slot 0x30 and copy each with 0x7D7A50 or 0x7D7B30. It returns the number of copies that worked; failures go only to the optional sixth argument.
- 0xD4B5B0: 0xD59C10 sets the end state 0x19 when no entry is above 1 and slot 0x10 of the object at 0x1A8 gives 1 [verified: disassembly]. So the value is most likely a reference count [inferred].
- The text at 0x58 of a featured item has the tag mOFBID (constructor 0xC9C0A0) [verified: disassembly].

### Possible EA bugs, checked (not in the public list)
- 0x709E20, inferred: 0x70A1A0 passes no matrices exactly when the bone count at 0x60 of the mesh is 0, and then the deltas are dropped [verified: disassembly]. Whether a captured Sim has such a mesh with deltas was not found. Possible player effect: that part of a sculpture misses the body shape.
- 0xC8BE60, the match with an empty text is verified: 0x4FE350 returns the whole text for an empty search text. The item reader 0x9D3370 sets the text through 0xC9BD50 on its common path without a test for empty, so one store item without an id would match every purchased id [verified: disassembly]. Whether the store ever sent such an item is not known, so the player effect (the wrong store item marked as bought) is [inferred].
- 0xAD50F0, verified in the code: it returns true after a failed copy, and 0xAD53E0 drops the results of 0x7D8F00 and of 0xAD50F0. Player effect: a lot could arrive without some resources and without a message [inferred, not seen in the game].

## Batch 25-9: notes
- The checksum of the frozen proposals was right before judging (32a6656f6f4ac2f479b591121a549574906ea4b87882e57364eba98b587383cf, now `prop0-frozen.txt`). All 25 rows are accepted, none rejected.
- Name changed after the blind read: 0xC89620 is now LocationComponent_SetOnRoof (frozen: LocationComponent_SetFlag20AndLevel). Bit 0x20 at 0x2C means that the object stands on a roof: World_IsOnRoofImpl 0x7850C0 gets this bit from 0xB02080 [verified: disassembly]. Held by the tool was wrong.
- 0xC89270: the blind reader took the call for drawing a line (its own guess). 0x659390 calls 0x658A00 (Routing_SegmentClearOfRings), so it is the test of a straight path [verified: callers index]. The meaning of 1.0 and of the masks 0x58 and 0x7C stays open.
- 0xC8A4C0: the handler chain gets a pointer to the new flags, not to the difference as the blind reader wrote: 0xC8A4E1 stores the result of 0xC89BD0 there [verified: disassembly].
- 0x943030 (called by 0x805C20): goes through the clip players of the Animation component and calls 0x566E20 with the clip number; that lets go of the slots at 0x3C and 0x50 and of the list entry at 0x30 whose number at 0x20 is the same; it stops at the first player that had the clip [verified: disassembly]. So stopping the clips holds.
- Mask 0x409: 0xC89BD0 returns 0 outside a room (room number 0 or 0xFFFF), 8 in a room, 9 when it finds a floor above, 0x409 when 0xB0C2A0 gives the level [verified: disassembly]. The meaning of 0x400 alone is [inferred: level given by a wall or cutout].
- Lot byte 0x4BC is the houseboat mark: World_CreateHouseboatLotImpl 0x792CA0 passes 1 as last argument to 0xACEB20, which writes it there [verified: disassembly].
- Subtype 0x50 of a commercial lot is kEP10_Diving in the script enum CommercialLotSubType (entry 80, no explicit values) [verified: decompiled code]. Corrected rows: the text of 0x80B3C0, and 0x80B490, now LotFootprint_ShrinkForDivingLot (was LotFootprint_ShrinkForBoatLot, batch 25-7). It does shrink: 0xF9A5F8 is -0.5 and 0x1020800 is 0.5 [verified: read from the exe]. The row of 0x80B8B0 names the subtype only as a number and stays. No other row of the lane had the mistake.
- Still open: the owner class of 0x800400; the classes of the tables 0x1072FE8 and 0x1073240 of 0xC02920; whether the script value of 0x996710 is a byte array (slot 0x70 not read); tiles and levels in 0xC89EE0 (marked [inferred] in the row).
- Use: routing (0xC89270, 0x628790), build and buy placement (the 0xC89xxx to 0xC8Bxxx rows, 0xB105B0, 0xB10600), animation (0x800xxx, 0x805xxx), export of Sims and lots (0x9ADxxx, 0x996710), roofs (0xC02xxx).

### Possible EA bugs, checked (not in the public list)
- 0x9ADEA0, refuted for the game: it does return false when the folder ends in a separator, but all seven callers of 0x9AF7C0 make the export context with 0x5E5550, which leaves the folder empty, so 0x9AE4D0 takes the one from 0x9ADDF0: the temp folder plus the text of the key, which has no separator at its end [verified: disassembly]. No player effect.
- 0xC02920, division by count - 1 with count 1: verified in the code, a real case not found. The sizes are 2 times the extent plus 1 (0x74 and 0x78, written by 0xA485A0) or 4 times the length plus 1 (0xA45BA0, 0xA45BB0) [verified: disassembly]. So one row needs a roof with almost no extent. Whether the roof tools allow that was not read; no visible effect expected [inferred].

## Batch 25-10: notes
- The checksum of the frozen proposals was right before judging (1b8cc8cdf9b5430d8798c75f24d0ea849cb0fd4885f76879a1367ec8e7d0743e, now `prop0-frozen.txt`). None of the 25 proposed names is in the blind input.
- 24 of the 25 blind answers describe the same action. The one that differs is 0x9AA120 (low confidence): the reader guessed that it erases the list. 0x81CD10 is an insert of a range: it moves the tail and copies the new entries in, and 0x9BE840 empties a list first and then calls it with the range of another one [verified: disassembly]. The reader also saw that the argument is never read. All 25 rows are accepted, no name changed.
- 0x747440 corrected after the blind read: the value is a dword, a wide string, two dwords and a second wide string, not two equal halves [verified: disassembly].
- Three texts made more exact before the blind answers were seen (0x9A94C0, 0xC274A0, 0x9AA120), no name.
- The seven points:
  1. 0x9A94C0: the fourth argument is never read; the resource context is argument 1, the key 2, the target of missing keys 3, 5 and 6 are passed on, 7 is the out offset, 8 the out vector [verified: disassembly]. The two lists have the tags KeyList and LocalKeyList. 0x995330 gives 1 for bit 2 of 0x994EF0, 2 for bit 4, 3 for bit 8, else 0; bit 2 is set when the directory manager knows the key. What the kinds mean stays [inferred].
  2. 0xC274A0: the first mesh uses the vectors with the tags VBLow and IBLow and is made with level 1, so it is the coarse one; the second uses VBHigh and IBHigh with level 0. The saved tree is the second one, filled by the call for the fine mesh, which also gets the first tree [verified: disassembly].
  3. 0xC241A0: level 0 has 35000 and a tenth of the height samples, level 1 has 15000 and 1/42 of them [verified: disassembly of 0xC24260]. What the two numbers count stays [inferred].
  4. 0x6B9E40: who writes the pointer at 0 is still open.
  5. The slots of the script world are still named from their use only.
  6. 0xC30ED0: the region is the rectangle of the chunk (x, z, x + width, z + depth). Mask bits: 1 the layer paints the triangle, 2 it covers it fully, 4 hidden, because the mask of the upper layers has 2 or 4 there [verified: 0xC2F1A0 and 0xC2F0A0]. That bit 2 means opaque is [inferred], 0xC22EF0 was not read.
  7. 0x997170: slot 4 as release fits the other counted pointers (0x9DC510) [inferred].
- Use: save (0xC27CF0, 0xC274A0, 0xC241A0), export and import of Sims, lots and inventories (the 0x99xxxx and 0x9Axxxx rows), renderer and terrain edit (the 0xC24xxx, 0xC25xxx and 0x6B9xxx rows).

### Possible EA bugs, checked (not in the public list)
- 0x9AA120, the ids of the caller are lost: **verified** from the script to the reader. It never reads its argument and inserts its own list at 0x38 (tag mObjIdList) at its own end; a new resource has an empty list (0x9A7DB0) [verified: disassembly, 0x9AA120 to 0x9AA137].
  Writers: SaveCustomSim and SaveTravelSim (ScriptCore DownloadContent.cs:219 and :234) pass the id table that SimDescription.ExportContent fills. That function itself adds one id: the preferred vehicle (SimDescription.cs:5675), and writes only its index into the stream [verified: decompiled code]. Whether the skill and other child data add more ids was not read in full. 0x9C52E0, the handler for Sim export, calls it too (0x9C55FC); what it passes was not read.
  Reader: 0x997900 (script ImportSimDescription) copies the list from 0x38 to 0x3C of the resource back to the script [verified: disassembly]. SimDescription.cs:6160 looks the index up there; with an empty list the lookup gives the invalid id [verified: decompiled code]. The copy at SimDescription.cs:7258 is skipped for an invalid id [verified: decompiled code].
  Player effect: a Sim read back from a saved or travel Sim has no preferred vehicle (the car or bicycle marked as its own) [inferred, not seen in the game]. For the Sim bin this would hardly matter, because the id belongs to the old save; for travel a new choice made on the way could be lost. Inventories go another way (StoreInventory) and are not affected by this path [verified: decompiled code].
- 0x999200, leak: when 0x984550 or its storage at 0x664 is missing, the new export resource is not released here, and 0x999380 and 0x999400 return false at once [verified: disassembly of 0x999200 and of the code after both calls]. Player effect: a small leak for each failed save of a Sim; whether the storage can be missing in the game was not shown [inferred].

## Batch 25-11: notes
- The checksum of the frozen proposals was right before judging (89f69324c2605afb048b9c404e19ba4cb7b2774d354dce678f0373f746168384, now `prop0-frozen.txt`). None of the 25 names is in the blind input. All 25 rows are accepted, no name changed; six texts corrected (0x6BA0A0, 0xC80150, 0xC801B0, 0xD4D3A0, 0x769420, 0xBF8A30).
- One real difference: the blind reader took the second argument of 0xA94060 for count only and the third as never read. The compare at 0xA94060 comes before the push at 0xA94065, so it reads argument 3, the one at 0xA94075 argument 2: the proposal holds [verified: disassembly].
- The four points:
  1. 0x6BA0A0: the only way in is 0x6BA690 from 0x6BAB00, called by 0x6BB600 and 0x6BAFD0 with the map at 0xC of the lit object. 0x6BB600 moves the stored values towards the current light by the time step at 0x404 and marks each light seen in the byte at 0x30. So the owner is the per-object light smoothing [verified: disassembly].
  2. 0x769420: 0xAA8 holds a float, three sums and a byte. The first float and the byte are copied, only the three sums are added and cleared [verified: 0x76C440]. Who writes them was not read; times stays [inferred].
  3. 0xBF8A30: 0xBF46D0 rounds to the nearest grid point and 0xC041C0 gives 0xA, 6, 9 or 5 on the four hip lines (two sides each). 0xBF5730 gives 0xC or 3 on the ridge, but the caller uses only that it is not 0 and sets 0x10 [verified: disassembly].
  4. 0xD4D3A0: key (16 bytes), cache id, size mask, technique, 0 [verified: the script call 0x777840 and ThumbnailManager.cs:206]. The last one is never read.
- Still open: normal map and light map in 0xC80150 and 0xC801B0 are [inferred], only the member offsets are read.
- Use: renderer and lights (0x6BAxxx), ground at world load (0xC80xxx, 0xC5F8B0, 0xC63180), build mode (roofs, floors), travel (0xD4D3A0).

### Possible EA bugs (not in the public list)
- 0xBF8A30, wrong normal on some faces: **open, not a finding yet**. The function was run in an emulator on made-up roofs (`l25g11/j/roof.py`, offline). Many points inside a face gave another normal than the script expected. The script counts the band next to a hip line (rounding to the grid) and the last half cell as wrong too, and its own side order was not checked, so this proves nothing yet. Next: leave those points out, print a map for one roof, then read the point lists given to 0x7CD2E0 and 0xBF4F40.
- 0xA94060: levels added below keep the old values of the levels that were there [verified: disassembly]. Whether the caller fills them was not read. Player effect unknown [inferred].
- 0xC80550: takes a reference on the new data at 0x64 without letting go of an old one [verified: disassembly]. Only a leak when called twice on one object; its one caller is 0xC622D0, a second call was not looked for [inferred].
- 0xBF9650, 0xBFAD20, 0xBFADB0, 0xBFAE20, 0xBFAED0 read the roof manager of the lot (0x2AC) without a null check, 0xBF89B0 checks the lot [verified: disassembly]. A missing manager was not shown [inferred].
- 0xD4D3A0 returns true also when no thumbnail could be loaded [verified: disassembly]. Whether the script uses the result was not read.
- 0xA93FC0, checked, no bug: 0xA92DE0 is called with its last argument 1 and then does not add to the set at 0xF0 itself [verified: disassembly].
- Not searched in full: 0xA98900 (pattern counts), 0xC63180.

## Batch 25-12: notes
- The checksum of the frozen proposals was right before judging (30e2df11f1d247712ff0f18c4d6af7ccfe21042d1d14d93a9b59623ab6d68a52, now `prop0-frozen.txt`). None of the 25 names was in the blind input. All 25 blind answers describe the same action and all 25 rows are accepted; two names and five texts were corrected from the disassembly.
- Renamed: 0xC04140 is now RoofType_GetOverhang (frozen: RoofType_GetDefaultSlope). 0xA485A0 widens the roof rectangle by the value at 0x34 on each side and clips it to the lot; 0xCBC520 tests that the corners with this margin stay inside the lot [verified: disassembly]. So slope was wrong. The reader saw only a factor.
- Renamed: 0x9A4460 is now ExportBinPackageEntry_PopHeap (frozen: SaveNameEntry_PopHeap). The chain is 0x9A5450, 0x9A5930, 0x9A5CF0, 0x9A6050, 0x9A62C0, called by the script function DownloadContent_GetExportBinPackageNames [verified: callers index, tag string]. So it is not the save list.
- 0x6DB7B0: failed is now verified. The async loader writes 2 into the handle when no load can be made (0x729F43), when the finished load gives no object (0x729706) and at 0x72936D; a waiting request has bit 0 (0x72A007) [verified: disassembly].
- 0xB248D0: the switch table and the constants (0.25, -0.25, -0.1875) agree with the proposal [verified: read from the exe]. The reader said the fourth value is always 0, but in the two x cases it is the same as x (0xB24966, 0xB2499D) [verified: disassembly]; added to the text. No visible effect was shown.
- 0xBFAF60 and 0xBFAFF0: both tables have the same height function 0xBF50A0 in slot 0x20. With byte 0x38 set the height changes along the second side; for the diagonal roof the sides are the counts at 0xDC and 0xE0 (0xA45BA0, 0xA45BB0). So the short ridge holds for both [verified: disassembly].
- 0x81E8A0: the second argument is never read; added to the text [verified: disassembly].
- 0xC040B0: the constant at 0x10736AC is 7 [verified: read from the exe].
- Still open: skeleton in 0x6DB880 and resource provider in 0x7354B0 [inferred].
- Use: build mode (roof rows, 0xACCD00, 0xCE8980), renderer (the 0x6DBxxx rows, 0xB248D0), routing (0x811860, 0x81E8A0, 0x82CF40), load (0x72A5D0, 0x72A960, 0x735650), export bin (0x9A4460).

### Possible EA bugs (not in the public list)
- 0x6DB880 releases the old object at 0x38 before it takes a reference on the new one [verified: disassembly]. When both are the same object with one reference this uses freed memory; that such a call happens was not shown [inferred].
- 0xACCD00 stores the block number as 16 bits, and bit 0x8000 means shared [verified: disassembly]. From 32,768 own blocks on, a block would be read as shared; that a lot gets that many is unlikely [inferred].
- 0xBFAF60 and 0xBFAFF0 read the roof manager of the lot (0x2AC) without a null check, like the roof constructors of 25-11 [verified: disassembly]. A missing manager was not shown [inferred].

## Merge list
### Names in other lists to check
All names below are outside this lane, so nothing was changed.
- 0xC0FD60 (GameUtils_ResetLoadEvents), 0x620D60 (GameUtils_IsCallstackProfilingEnabled) and 0x7EAEA0 (GameUtils_AddOrConfigureLogReporter) also stand in the tables of the roof classes (0x1072C20, 0x1072C98), and 0xC0FD60 in the table of the async loader (0xFFD388) [verified: read from the exe]. The names fit only one of the users; most likely the linker merged equal bodies [inferred].
- 0x6DC5B0, 0x6DB760 and 0x6FAC70 have weak names with the prefix ObjectDesignerService, but 0x6F7B40 (SceneModel) calls them on the model at 0x210 of a scene model or on itself [verified: disassembly]. The prefix looks wrong [inferred].
- 0x4FA640 has the weak name str_Erted_8; here it is called with the seed 0x811C9DC5 as an FNV hash of a wide text [verified: the calls in 0x6DB770 and 0x735650].
- 0x6DB480 has the weak name TextureCompositor_Utils; it uses the material map of 0x6DB400 [verified: callers index].
- The row of 0x729E10 in `fn-names-lane-F.csv` and of 0x7294F0 in `fn-names-lane-G1.csv` are marked as not verified: that 2 means failed and bit 0 means waiting is now verified (0x729F43, 0x729706, 0x72A007).

### Open rows
None is missing from the csv. Open details are in the notes of 25-6 to 25-12 (lines with "Still open").

### Rows with an [inferred] part (46)
0x54DD20, 0x54E4F0, 0x568BA0, 0x569920, 0x569990, 0x6B9E40, 0x6DB880, 0x6F5460, 0x6FC9E0, 0x7052F0, 0x709940, 0x709C20, 0x734220, 0x74B750, 0x769420, 0x800400, 0x80B7E0, 0x80B8B0, 0x80C6B0, 0x93EAA0, 0x93EBE0, 0x984680, 0x9967C0, 0x996840, 0x9A94C0, 0x9AA120, 0xA8F470, 0xAED220, 0xAF4530, 0xB024E0, 0xB02770, 0xB0E4E0, 0xB49C40, 0xC0FCA0, 0xC241A0, 0xC274A0, 0xC30ED0, 0xC5CDF0, 0xC80150, 0xC801B0, 0xC89270, 0xC89EE0, 0xC8A4C0, 0xC8BB90, 0xD4B5B0, 0xD4C2A0.

### EA bug candidates
The details are in the notes of the batch. Fault in the code verified, player effect inferred: 0x7529B0 and the script ForceUpdateWalkStyle (25-1), 0x705B70 (25-2), 0xA562C0 (25-3), 0xC5CCD0 (25-5), 0x948200 (25-6), 0xB39AC0 (25-7, mostly hidden), 0xC8BE60 and 0xAD50F0 (25-8), 0x9AA120 and 0x999200 (25-10).
Weak, no player effect shown: 0x5A7BF0 (25-7, only a mod can reach it), 0x709E20 (25-8), 0xC02920 (25-9), 0xA94060, 0xC80550, 0xD4D3A0 and the missing null checks of the roof constructors (25-11 and 25-12), 0x6DB880 and 0xACCD00 (25-12).
Not a finding yet: 0xBF8A30 (25-11). Refuted: 0x9ADEA0 (25-9), 0xA93FC0 (25-11).

### Still to run at the merge
The check for double names against the lanes that are not in this worktree, `run25.sh`, `count.py`, the rows in docs/51 and the line in `docs/index.md`.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane25-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==25' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 25-1, folder `l25g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l25g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l25g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l25g1/prop0.txt > l25g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l25g1/prop0.txt l25g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l25g1/blind/out0.txt`.
7. Check `sha256sum -c l25g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l25g1/approved.txt`, one per line, then run `python addlane.py 25 l25g1`. Run it twice: the second run must change nothing.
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

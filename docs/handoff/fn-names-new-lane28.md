# Function names, lane 28: handoff (2026-12-24)

Branch `feature/fn-names-lane28-1224`, worktree `.claude/worktrees/fn-names-lane28-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 28 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 101, renderer 54, animation 38, objects 25. Names go only to `docs/data/fn-names-new-lane28.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

## State
**The lane is closed (2026-12-25): 300/300 names in the csv.** 0x571E30 counts in place of 0x571E3D. Batch 28-1 (folder `l28g1`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha 314fe3360641, kept as `prop0-frozen.txt`; the blind answer is `l28g1/blind/out0.txt`. `addlane.py 28 l28g1` run twice: no change the second time.

Batch 28-2 (folder `l28g2`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha 55c6375f0502, kept as `prop0-frozen.txt` (`prop0.sha` names `prop0.txt`, so its check fails after the corrections); the blind answer is `l28g2/blind/out0.txt`. `addlane.py 28 l28g2` run twice: no change the second time.

Batch 28-3 (folders `l28g3` and `l28g3-fix`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha 5b96bef3adff; `prop0.txt` was not changed after the freeze, so the sha check still passes. 24 rows come from `l28g3`; 0x76B890 comes from `l28g3-fix`, a copy with one inference mark added. The blind answer is `l28g3/blind/out0.txt`. `addlane.py 28 l28g3` and `addlane.py 28 l28g3-fix` run twice: no change the second time.

Batch 28-4 (folders `l28g4` and `l28g4-fix`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha 15e817bf5eeb; `prop0.txt` was not changed, so the sha check still passes. 15 rows come from `l28g4`, 10 from the corrected copy `l28g4-fix`. The blind answer is `l28g4/blind/out0.txt`. `addlane.py 28 l28g4` and `addlane.py 28 l28g4-fix` run twice: no change the second time.

Batch 28-5 (folders `l28g5` and `l28g5-fix`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha 9ac7c1a6e531; `prop0.txt` was not changed, so the sha check still passes. 20 rows come from `l28g5`, 5 from the corrected copy `l28g5-fix`. The blind answer is `l28g5/blind/out0.txt`. `addlane.py 28 l28g5` and `addlane.py 28 l28g5-fix` run twice: no change the second time.

Batch 28-6 (folders `l28g6` and `l28g6-fix`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha b4ee094b2d5a; `prop0.txt` was not changed, so the sha check still passes. 22 rows come from `l28g6`, 3 from the corrected copy `l28g6-fix`. The blind answer is `l28g6/blind/out0.txt`. `addlane.py 28 l28g6` and `addlane.py 28 l28g6-fix` run twice: no change the second time.

Batch 28-7 (folders `l28g7` and `l28g7-fix`) is closed (2026-12-25): 25 accepted, 0 rejected, no open rows. Frozen sha 492b09a142ac; `prop0.txt` was not changed, so the sha check still passes. 19 rows come from `l28g7`, 6 from the corrected copy `l28g7-fix`. The blind answer is `l28g7/blind/out0.txt`. `addlane.py 28 l28g7` and `addlane.py 28 l28g7-fix` run twice: no change the second time.

Batch 28-8, part 1 (folders `l28g8` and `l28g8-fix`) is closed (2026-12-25): 18 accepted, 0 rejected, no open rows. Frozen sha 71cdc5d10c50; `prop0.txt` was not changed, so the sha check still passes. 14 rows come from `l28g8`, 4 from the corrected copy `l28g8-fix`. The blind answer is `l28g8/blind/out0.txt`. `addlane.py 28 l28g8` and `addlane.py 28 l28g8-fix` run twice: no change the second time.

Batch 28-8, part 2 (folders `l28g8b` and `l28g8b-fix`) is closed (2026-12-25): 7 accepted, 0 rejected, no open rows. Frozen sha dd0e431be85d; `prop0.txt` was not changed, so the sha check still passes. 3 rows come from `l28g8b`, 4 from the corrected copy `l28g8b-fix`. The blind answer is `l28g8b/blind/out0.txt`. `addlane.py 28 l28g8b` and `addlane.py 28 l28g8b-fix` run twice: no change the second time.

Batch 28-9, part 1 (folder `l28g9`, first 8 rows, 0xA56B90 to 0xAB3F80) is closed (2026-12-25): 8 accepted, 0 rejected, 0 renamed. Frozen sha f25696b23a24; `prop0.txt` was not changed, so the sha check still passes. The blind answer is `l28g9/blind/out0.txt`. In it only the two bit-or signs in the text of 0xA7F800 were changed to the word or, because they broke the four fields; the raw answer is `out0-raw.txt`. `addlane.py 28 l28g9` run twice: no change the second time.

Batch 28-9, part 2 (folders `l28g9b` and `l28g9b-fix`, rows 9 to 16, 0xAB4040 to 0xB1A1E0) is closed (2026-12-25): 8 accepted, 0 rejected, 1 renamed (0xB1A1E0). Frozen sha 59b9875e05c1; `prop0.txt` was not changed, so the sha check still passes. 5 rows come from `l28g9b`, 3 from the corrected copy `l28g9b-fix`. The blind answer is `l28g9b/blind/out0.txt`. `addlane.py 28 l28g9b` and `addlane.py 28 l28g9b-fix` run twice: no change the second time.

Batch 28-9, part 3 (folders `l28g9c` and `l28g9c-fix`, the last 9 rows, 0xB3C620 to 0xB64490) is closed (2026-12-25): 9 accepted, 0 rejected, 1 renamed (0xB3C620). Frozen sha 28455cce5aee; `prop0.txt` was not changed, so the sha check still passes. 5 rows come from `l28g9c`, 4 from the corrected copy `l28g9c-fix`. The blind answer is `l28g9c/blind/out0.txt`. `addlane.py 28 l28g9c` and `addlane.py 28 l28g9c-fix` run twice: no change the second time. Batch 28-9 is closed.

Batch 28-10, part 1 (folders `l28g10` and `l28g10-fix`, first 8 rows, 0xB67E70 to 0xC63D90) is closed (2026-12-25): 8 accepted, 0 rejected, 1 renamed (0xC055D0). Frozen sha 9a748a347a50; `prop0.txt` was not changed, so the sha check still passes. 3 rows come from `l28g10`, 5 from the corrected copy `l28g10-fix`. The blind answer is `l28g10/blind/out0.txt`. `addlane.py 28 l28g10` and `addlane.py 28 l28g10-fix` run twice: no change the second time.

Batch 28-10, part 2 (folders `l28g10b` and `l28g10b-fix`, rows 9 to 16, 0xC64A10 to 0xCAB790) is closed (2026-12-25): 8 accepted, 0 rejected, 0 renamed. Frozen sha 691daeea12f8; `prop0.txt` was not changed, so the sha check still passes. 4 rows come from `l28g10b`, 4 with a better purpose text from `l28g10b-fix`. The blind answer is `l28g10b/blind/out0.txt`. `addlane.py 28 l28g10b` and `addlane.py 28 l28g10b-fix` run twice: no change the second time.

Batch 28-10, part 3 (folders `l28g10c` and `l28g10c-fix`, the last 9 rows, 0xCAB830 to 0xD6A2F0) is closed (2026-12-25): 9 accepted, 0 rejected, 2 renamed (0xCAB830, 0xCCA420). Frozen sha 924f909ad7d2; `prop0.txt` was not changed, so the sha check still passes. 5 rows come from `l28g10c`, 4 from the corrected copy `l28g10c-fix`. The blind answer is `l28g10c/blind/out0.txt`. `addlane.py 28 l28g10c` and `addlane.py 28 l28g10c-fix` run twice: no change the second time. Batch 28-10 is complete.

Batch 28-11, part 1 (folders `l28g11` and `l28g11-fix`, first 8 rows, 0xD6A5E0 to 0xC00760) is closed (2026-12-25): 8 accepted, 0 rejected, 2 renamed (0x7DBBB0, 0x62B2A0). Frozen sha f5d955f15ce0; `prop0.txt` was not changed, so the sha check still passes. 2 rows come from `l28g11`, 6 from the corrected copy `l28g11-fix`. The blind answer is `l28g11/blind/out0.txt`. `addlane.py 28 l28g11` and `addlane.py 28 l28g11-fix` run twice: no change the second time.

Batch 28-11, part 2 (folders `l28g11b` and `l28g11b-fix`, rows 9 to 16, 0xA46720 to 0x55D3B0) is closed (2026-12-25): 8 accepted, 0 rejected, 0 renamed. Frozen sha 9e7c0a65cd0b; `prop0.txt` was not changed, so the sha check still passes. 5 rows come from `l28g11b`, 3 with a better purpose text from `l28g11b-fix`. The blind answer is `l28g11b/blind/out0.txt`. `addlane.py 28 l28g11b` and `addlane.py 28 l28g11b-fix` run twice: no change the second time.

Batch 28-11, part 3 (folders `l28g11c` and `l28g11c-fix`, rows 17 to 25, 0x55D5B0 to 0x56B1B0) is closed (2026-12-25): 9 accepted, 0 rejected, 1 renamed (0x56A1D0). Frozen sha 8153dc89e164; `prop0.txt` was not changed, so the sha check still passes. 3 rows come from `l28g11c`, 6 from the corrected copy `l28g11c-fix`. The blind answer is `l28g11c/blind/out0.txt`. `addlane.py 28 l28g11c` and `addlane.py 28 l28g11c-fix` run twice: no change the second time. With this, batch 28-11 is closed.

Batch 28-12 (folder `l28g12`, the last 25 rows, 0x56B230 to 0x959B20): step 1 is done. Listings are in `l28g12/w/ADDR.txt`, callers in `l28g12/w/callers.txt`. No address is in another lane or has a name in a list on master or on any `fn-names` branch known here [verified by script, `l28g12/w/ov.py`].

0x571E3D is dropped: it is not a function start but the `push esi` inside 0x571E30, which begins 13 bytes earlier, has the same end (0x571EB4) and the only caller 0xD74BB7 [verified: raw bytes]. The replacement is 0x571E30 itself: it is in no lane and in no name list [verified by script, `l28g12/w/ov1.py`, 76 refs]. The shared list `fn-lanes-new.csv` is not changed; the local `addlane.py` takes 0x571E30 for lane 28 instead. A count over the shared list will show 0x571E3D without a name.

**Correct at the merge:** the shared `fn-lanes-new.csv` must get 0x571E30 in place of 0x571E3D.

Batch 28-12, part 1 (folders `l28g12` and `l28g12-fix`, rows 1 to 8, 0x56B230 to 0x7CF930) is closed (2026-12-25): 8 accepted, 0 rejected, 0 renamed. Frozen sha 9d07f3d3b3fe; `prop0.txt` was not changed. 5 rows come from `l28g12`, 3 with a better text from `l28g12-fix`. The blind answer is `l28g12/blind/out0.txt`. `addlane.py` run twice for both folders: no change the second time.

Batch 28-12, part 2 (folders `l28g12b` and `l28g12b-fix`, rows 9 to 16, 0x7CFA70 to 0x9C1FE0 in the order of the list) is closed (2026-12-25): 8 accepted, 0 rejected, 1 renamed (0x7CFA70). Frozen sha 5d3d6d298502; `prop0.txt` was not changed. 4 rows come from `l28g12b`, 4 from the corrected copy `l28g12b-fix`. The blind answer is `l28g12b/blind/out0.txt`. `addlane.py` run twice for both folders: no change the second time.

Batch 28-12, part 3 (folders `l28g12c` and `l28g12c-fix`, rows 17 to 25, the last 9 rows of the lane) is closed (2026-12-25): 9 accepted, 0 rejected, 1 renamed (0xB081C0). Frozen sha b86116974c5d; `prop0.txt` was not changed. 6 rows come from `l28g12c`, 3 from the corrected copy `l28g12c-fix`. The blind answer is `l28g12c/blind/out0.txt`. `addlane.py` run twice for both folders: no change the second time.

**Next step:** only the merge: `fn-lanes-new.csv` (see above), the points under "For the later merge", rows in docs/51 and the line in `docs/index.md`. `raw.py ADDR[-END]` in `names2` prints the plain code with all pushes, on one line. A plain `git push` answers "Repository not found": use the push line with the personal token under "Lessons from lanes 15 to 18".

Settled before the freeze of 28-5 [verified unless marked]; the points on 0x6A16C0, 0xBFFFA0, 0xCB04E0 and 0xB1C6B0 are replaced by "Batch 28-5, judged":
- 0xA63E00: jump table 0xA63EB8 gives types 2 floor and 8 ceiling to 0xA63060 (flag 1 and flag 0) and type 7 floor edge to 0xA63CF0. So 0xA63060 is now GetFloorOrCeilingPresetAtPoint.
- 0xA63EE0: 4 arguments (lot, catalog product, preset id, state object), counted from the raw pushes at 0xA652C0.
- 0x6C3480: 0x3DC of the world manager is the managed enum CauseEffectWorldState (1 dystopia, 2 utopia, 4 normal); 0xC675CB sets 4 at the start, World.SetVisualOverride (0x788E40) changes it.
- 0x6A1510, 0x6A16C0: the room comes from 0x6A6550, whose map is filled with the objects that 0x6A65B0 builds (LightingRoom constructor 0x6A20D0). For the caller 0x927DB0 the object is only passed on from 0x70 of its record, not followed.
- 0xBFFFA0: roof types 1 and 2, 18 and 19 of the factory 0xB99F70; the shapes stay open.
- 0xCB04E0: catalog flag bits 3 and 4 of a wall or fence at a corner; that they mean a level bottom and top is [inferred].
- 0xB1C6B0, 0xB1C7C0: map at 0x3C of the modular stairs manager, set at 0x5C of one staircase; that the entries are railings is [inferred] from the callers of 0xB1E990.
- 0xCAF200: only caller 0xCB0580, the terrain height test of a corner and its neighbours.

- No overlap [verified, 2026-12-25]: none of the 300 addresses is in another lane of `fn-lanes-new.csv` (lane 27 included), or in a name list on master or on any local or fetched `fn-names` branch (51 file versions on 69 refs).
- Work through one batch with little reading: `bash l28g1/w/show.sh N` puts every listing of batch N and the callers in `l28gN/w`. Reading all listings of 28-1 cost about 30k tokens, callers and callees as much again. Give callees a short cut (`python b30/sq.py ADDR | cut -c1-500`).
- Tools copied from lane 26 to `l28g1/w`: `rd.py START-END` (raw instructions with every push), `off.py LOW HIGH 0xOFFSET..` (uses of a field), `fnv.py HASH..` (strings with that hash), `imm.py HEX..` (where a dword stands; needs `PYTHONPATH=.`). `cst.py ADDR..` prints constants.
- To wait for the reader: `node tools/harness/waitfor.ts file PATH --timeout 9m --label X` in the background.

## Batch 28-1, corrected after the freeze
Eight rows changed (0x586880, 0x693370, 0x6933A0, 0x7395D0, 0x7DED80, 0x953620, 0x9537C0, 0xAA3650).
The blind reader agreed on the action of all rows, except the two where the frozen text was wrong (0x7DED80, 0xAA3650). It had low confidence on 0x693370, 0x7EAE70, 0x7EC7D0, 0x953660 and 0x9537C0 (it could not see the class). Corrected in `prop0.txt` from the disassembly:
- 0x7DED80: a folder that cannot be made only skips that collection (jump to the loop step 0x7DEF92); the function stops only when the package object or its first call fails.
- 0xAA3650: the argument order is (at end, level).
- 0x9537C0: renamed from LocomotionAgent to SteeringComponent: 0xB02020 gets it with the component mask at 0x11E9138 (steering), and 0x957000, called by the steering constructor, sets 0xE8.
- 0x6933A0, 0x693370: the object at 0x24C of the renderer is the frame database object (constructor 0x693240). Its message handler 0x6935E0 only reads the setting FrameDBInterpolation again; it does not store the float. The purpose is now a time stamp [inferred]; who writes 4 and 8 was not found.
- 0x586880: dword at 8 of the caller's object, not a byte count; the mirror flag turns the sign of x of the position. The rotation part is still read only roughly.
- 0x7395D0: unit 4 is 1000 per second, so milliseconds [verified: 0x4F2FE9].
- 0x953620: "index 0 is the agent itself" was taken out, the code read does not show it. The text of 0x953660 holds as frozen.
- 0x94B740 (argument order) and 0xAA3780 (plain 4-byte elements, no references, 0xA4B900) hold as frozen.
- 0x54EEF0: holds as frozen; see the bug list for the scale.

## Batch 28-2, corrected after the freeze
One name changed: 0x7D6A60 is SavedResourceKeyTable_Read, because lane 4 has ResourceKeyTable_Read at 0x99ED50. The text of five rows changed; the action of the other rows agreed with the blind reader. It had low confidence only on 0xB077B0.
- 0x56ED30: a count of 1 returns the one limited sample, not 0 [verified: 0x56EE48 leaves the sum in xmm0, 0x56EE89 returns it]. 0x56E8E0 gives a signed curvature in the ground plane: 0x7D2460 divides the cross product of first and second derivative by the squared speed to the power 1.5 [verified]. That it is a walking path stays [inferred].
- 0x7D6A60: the byte at 0x82 is read only at version 3, not from version 2 [verified: jump at 0x7D6AA6]. The blind reader saw this. 0x99BAA0 makes a random 64 bit id that no loaded resource has [verified].
- 0x574960: the floats at 0x4C are extra values, mixed between poses (0x574D90) and added with a weight (0x57CD20) [verified]; what they drive is open.
- 0x851280: 0x849540 returns the length of the root movement of the clip, not a time [verified: 0x8492B0]. What the records are is still open.
- 0x4E4B70: the old top chunk goes next to the list head at its field 0xC; the blind reader called it the end, the frozen text the front.
- 0xB077B0 holds as frozen: 0xB070B0 gives an offset of 0 or 0.2071 in x and 0.5 or -0.5 in z [verified].

## Batch 28-3, judged
The blind reader agreed on the action of all rows. It had low confidence on the names of 0x6250E0, 0x7001E0, 0x76B890 and 0x7D78A0 (it could not see the class). Read again:
- 0x7896D0: the reader gave 0x48 bytes for each entry; the frozen 0x24 is right [verified: index times 9 times 4].
- 0x76B890: 0x4EDA50 cuts the file name off, 0x4EDA80 goes up one folder at a time, and 0x4DF4A0 compares each folder with 0x7C exactly, upper and lower case included [verified]. The caller 0x76B9D0 runs 0x996000 on the data only after a true result [verified: 0x76BB06]; that it is a signature check is inferred, and now marked so.
- 0x7E2FB0: an id that is already there jumps straight to the end of the function [verified: 0x7E2FEE to 0x7E3008].
- 0x6BADE0: the start values and the two vectors hold [verified]; it also clears 0x140, 0x200 and 0x210. Direction and colour stay inferred.
- 0x848A90: the four type numbers are returned by 0x5687E0, 0x56E480, 0x56A310 and 0x56F7F0; which controller each one is stays open.
- 0x74CEE0: slots 0x10 and 0x14 as lock and unlock stay inferred.
- 0x8491E0: the body holds; 0x850120 was read only in part, so the purpose stays inferred.

## Batch 28-4, judged
The blind reader agreed on the action of all rows except the two below. It had low confidence on 0x958C90, 0x958D60, 0x9591B0, 0x96C950, 0x9833C0, 0xAD68F0 and 0xAD6950 (it could not see the class or the callee). Six names changed after the freeze, all in `l28g4-fix`:
- 0x856FF0, 0x857030, 0x8572E0: PathFollowBody is wrong, the class is RailBody [verified: allocation tag 'Locomotion/RailBody' in 0x956850, right before the constructor 0x857220]. The paths are the rail paths of trains: RouteManager_GetPositionAndOrientationForRailPathImpl (0x74E630) writes the two rail indexes through 0x9536F0 [verified].
- 0x8591F0: the base class is VehicleBody, not SimpleBody [verified: 0x85A100 stores the names 'Locomotion/VehicleBody/Cruise' and '.../Decelerate'; SimpleBody has its own constructor 0x858510].
- 0x8572E0, text: the rotation goes to 0x857170, which shifts a copy of the position by a fixed offset (1.8); slot 0x34 gets that copy, not the rotation. The blind reader said that without movement a wrong rotation is passed on: not so, 0x857170 is skipped then [verified: jump at 0x8577E7 to 0x857BCA].
- 0x9833C0: ColorInfo in place of Cas, 0x99BEC0: ExportContentType [both verified: managed enums ResourceTypes and ExportContentType]. For 0x63261F0 the meaning stays inferred. Catalog (0x9BFB10) and Modular (0x9BF8C0) hold by the same enums; the ten types of 0x9BFB10 as build and buy objects stay inferred.
- 0xAD68F0, 0xAD6950: the order target, source, old id, new id holds [verified: 0xAD6150 and 0xAD6450 open argument 2 with flag 0 and read it, argument 1 with flag 1 and write it]. Added: the rest of the bytes is copied too.
- 0x9B3F60: the blind reader said XML reader; the frozen text (writer) is right [verified: tag 'XML Writer' in 0x7DA230].
- 0x96C950: the action holds, the purpose stays inferred. 0x849210 and 0x8591F0: that the handle is a sound stays inferred.
- Outside this lane: the older inferred name ThumbnailManager_PopFrontRequest for 0xD5CB80 looks wrong. It adds a new empty request at the back (0x18 is the end iterator, 0xD5CA50 the push back) [verified for the action].

## Batch 28-5, judged
The blind reader agreed on the action of all rows. It had low confidence on 0x6A1510, 0x6FA020, 0xA491B0, 0xA49430, 0xA63060, 0xA63CF0, 0xA63EE0 and 0xCB04E0 (it could not see the class). It took argument 1 of 0xA63EE0 for a preset holder and said that its stack count was unsure; the frozen order (lot first) is right [verified: pushes in 0xA652C0]. One name and the text of five rows changed after the freeze, all in `l28g5-fix`:
- 0xBFFFA0: GableRoofType in place of BaseRoofType. 0xBF50A0 (slot 0x20 of 0x1072C20) rises evenly from two opposite sides to the middle, and 0xC01AF0 and 0xC01D00 (slot 0x20 of the other two) carry the tag 'Lot/GablePagodaRoofType/ComputeGridElevation/curveHeights' [verified].
- 0xCB04E0: bit 3 is for the bottom of a wall, bit 4 for its top [verified: 0xD476A0 checks the corner height at the wall level for bit 3, and one level up at floor height plus wall height for bit 4]. Added: an entry of the list at 0x64 (0xB48630) above level 0 counts without a look at the flags, and at level -1 bit 4 counts only for two fixed products (0xC5BE80) [verified]. What the list at 0x64 holds is open.
- 0xB1C6B0, 0xB1C7C0: the entries are railings [verified: 0xB1E990 is called only by 0xD25050, which both click slots of UserToolModularRailings use, and by the undo step 0xD24A20].
- 0x6A16C0: 0x70 of the record of 0x927DB0 is the lighting room at the point of the record. 0x6AD210 finds it with 0x6A7B10, when the height from 0x6A7CA0 is at most the y of the record and less than 3 below it [verified]. That fits a floor height; the word floor stays inferred.

## Batch 28-6, frozen (25 rows, 2026-12-25)
`draft0.txt` is the old draft of 21 rows; `w/fin.py` made `prop0.txt` from it. Changed or settled at the freeze:
- 0x5623F0: the draft was wrong. The first array is changed, the second one gives only the rotation that the axis is turned back by [verified: listing, argument 1 is loaded before the write].
- 0x5621D0: renamed from Roll to Pitch, because it is a turn about x; the word stays inferred.
- 0x5625B0: a pose step for slopes. It reads terrain heights at four points and fits a plane [verified: 0xC61200, 0x7D2240]; the species values are Human 0x100, SimWalkingDog 0x900, SimWalkingLittleDog 0xA00 and SimLeadingHorse 0xB00 of the managed CASAgeGenderFlags, 0x10000 is not in that list [verified]. Roughly read: the middle part, which bones belong to which of the two ways, and what the bytes 0x40 to 0x43 mean. That the first way is a rider is inferred.
- 0x738200: read in full. 0x7CCEF0 was read only in part, its callees not.
- 0xA54420: the draft note "1 over both sizes" was wrong: it is 1 over the number of steps [verified]. Points are at the middle of each step, so the ends of the arc are not in the list [verified].
- 0xD4BB70: the three dwords are the thumbnail packages that 0xD4C9F0 opens [verified]. The order of the three file names is inferred.
- 0x4D7020: mode 2 with exit code -1 is set by 0x58DC20 through 0x4D5ED0 [verified].
- 0xAA1230: the caller is slot 6 of the floor geometry, on its object at 0x218 [verified]; that this is the FloorRenderer class (constructor 0xAA1DE0, 0x11C and the table at 0xE0 fit) is inferred.
- 0x941C50: the class name is still a guess; the caller copies the record or tests a size of 0x1B0 at 0x7F9A2E, not followed.
- 0x95F8B0: argument 1 is the id word, argument 2 the byte, count at argument 4 (from the draft, not read again).
- 0xBF50A0: types 10 and 11 of the factory 0xB99F70 for vtables 0x10727A0 and 0x1072C98 [verified by script]; the class word Gable comes from 28-5.
- The component with mask 0x11E92A8 is VisualState (docs/45).

## Batch 28-6, judged
The blind reader agreed on the action of all rows. It had low confidence on 0x5625B0, 0x941C50, 0x95F6B0, 0x95F6E0, 0x95F780, 0x95F8B0 and 0xAA1230 (it could not see the class). One name and the text of three rows changed after the freeze, all in `l28g6-fix`:
- 0x5625B0: the calls, branches, constants and memory writes of the whole body were read, the vector arithmetic not step by step. The byte 0x40 chooses the bones: set gives b__ROOT_bind__, neck, head and two spine bones, clear gives upper arms, thighs, spine slots, neck, head and tail [verified]. The angle goes to 0x130 of the context, a second one to 0x140 [verified]. The species list has the two dog walker values too, so the text now says rides or leads; that and the class name stay inferred.
- 0x941C50: ClipControllerParams in place of AnimationPlayParams. 0x93EBE0, called only by 0x7F9500, makes an object with the tag 'Animation/ClipController' from the record [verified]. The size test at 0x7F9A2E is for the list at its start: a count and up to 26 entries of 16 bytes [verified]. The class name is still inferred, no string gives it.
- 0x95F8B0: the order id word, byte, address, count holds [verified: raw pushes].
- 0x7CCEF0 (callee of 0x738200): arguments base folder, folder of the file, out path. It splits both, and adds the folders that the second has more than the first to the out path; false only when the second has fewer [verified]. So the text of 0x738200 holds.
- 0xA54420: the reader asked if the first point should be moved too when the byte is clear. No: the fan starts at the corner point, as the frozen text says; that this is meant is inferred.
- 0x4D7020: 0x4E1270 gives a thread handle (DuplicateHandle), not an id [verified].

## Batch 28-7, read again before judging (2026-12-25)
Done without the blind answer. `prop0.txt` is not changed. Rows whose text must change in `l28g7-fix`:
- 0xBFD880: the frozen text on flag 1 is wrong. Both flags take the same low side; flag 1 does not take "the sides left out before". With byte 0x38 clear the slope runs along the columns: flag 0 gives both sloping sides and the low side chosen by 0x39, flag 1 only that low side in segments of two steps. With 0x38 set the same holds for the rows and 0x3A. The high side is never listed [verified: listing, 0xBFD976 to 0xBFD9BE and 0xBFDB5F to 0xBFDBAA].
- 0xBFD880, class: vtable 0x10729F8 is roof type 3 (constructor 0xBFAD20) and 0x1072FE8 is type 20 (constructor 0xBFB730) of the factory 0xB99F70 [verified: jump table 0xB9A874]. The heights rise from one side to the opposite one: evenly in 0xBF6040, along a curve in 0xC02920, which has the tag 'Lot/GablePagodaRoofType/ComputeGridElevation/curveHeights' [verified]. So a roof with one slope; a class name such as ShedRoofType is [inferred].
- 0xBA5760: 10 arguments: mesh builder, size, point rows, normal rows, one dword passed on, one float passed on, own direction byte, address of the direction, two choice bytes [verified: pushes at 0xBC8A38]. The frozen text has one value too many. The last normal: first choice byte gives the first normal with its sign turned, the second gives the direction, neither gives the slanted one. Its y is -max(1, |y of the first normal|), so -1 for every unit normal [verified]; a minimum was perhaps meant [inferred]. The word roof edge stays inferred.
- 0xA49B40: the middle argument is the index of the first of three texture coordinates: each triangle gets n, n+1 and n+2 in channel 0 (0x6D4B20) [verified: the caller 0xA49F60 takes it from 0x6D0B50 before it adds four coordinates with 0x6D5D60]. 0x6D4BF0 adds the three point indexes, 0x6D4A50 one index three times, the entry made by 0x6D5CD0 with (0, -1, 0) and -0.7. "Colour or side values" must go.
- 0x639010: read to the end. The second mask is 0x20000000 (an earlier note said 0x20000780, which belongs to 0x638C20) [verified: bytes 68 00 00 00 20 at 0x6398E7]. The start and end points of the second variation are moved along the line between the slot places by the constant at 0x11582D4; it returns true only when both variations were added, false when a slot is missing [verified: 0x6397A7 to 0x6399D2]. Which slot goes to which of the four points was not followed.

These hold as frozen [verified: listing, unless marked]:
- 0x638C20: lot, portal, byte is the order at 0x80D582 and 0x63AED2. That it is a door gets support from World_GetDoorRoomsImpl (0x7981F0), which uses the same lookup 0xC8EC50; still inferred.
- 0x6A36B0: the light record comes first, then x, z (pushes at 0x6A3C02); the rectangle test and the place hold. 0x6A1BC0, 0x6909A0, 0x6BE390 and 0x6C5760 hold; the class words stay inferred.
- 0x4E92D0: the library is EACallback [verified: tags 'Services/UTFFoundation/EACallback/Processor' and '.../Stopwatch' in 0x4E9000]. 0x503F70 uses the object as a timer around a socket connect. The class word stays inferred.
- 0xAFC590: the action holds. The text should add the wrong compare (see the bug list).
Not read again at that time: the other 13 rows.

## Batch 28-7, judged
The blind reader agreed on the action of all rows; no name changed. It had low confidence on 0x4E92D0, 0x618CD0, 0x6383C0, 0x6387B0, 0x638C20, 0x6909A0, 0x6A1BC0, 0x6A36B0, 0x6B3510, 0x6BC520, 0x6C5760 and 0xBA5760 (it could not see the class). The text of six rows changed, all in `l28g7-fix`: the five above and 0x93D860.
- 0x93D860: after the entry count only a wrong key index ends the load; read errors are not looked at, and it returns true. One byte after the entries is read and not used [verified: 0x93DB7A to 0x93DB83, 0x93DD02 to 0x93DD0E].
- 0xA49B40: the height is at 0x10 of the list, not of the polygon; 0x10 of a polygon holds the inner outlines [verified: 0xA49E43 to 0xA49E68, 0xA49CA1].
- 0xAFC590: the second argument is compared with a 16 bit number from the cells of the partition grid (0xAA2870, 0xAA2160), not with a level; the only caller 0xB643C0 gives 0 [verified]. That it is a room id, 0 for outside, is [inferred].
- 0x618CD0: the order target, source, flag holds, and al is 0 when the lock fails [verified: 0x618CFD to 0x618D48]. The reader had both points otherwise.
- 0x6C5760: 0x6C5400 makes the record when there is none; 0 only when the allocation fails [verified].
- 0x6383C0, 0x6387B0: the masks and the test (both points at the second place in, both at the first out) hold [verified]. Both also return false when an argument is 0 and true when the switch bit is off [verified].
- 0x6B3510, 0x6BC520, 0x6AD440: the constants were read from the exe and are as frozen [verified].
- 0x639010: the reader asked about an object that is 0. It would crash in 0x958EE0, but both callers test the object first (0x63ABD8, 0x80CB40) [verified], so no effect.
- Agreed without a further read: 0x4C5780, 0x618DB0, 0x678A60, 0x67EA50, 0x6A1EC0 and 0x93D7C0.

## Batch 28-8 part 1, frozen (18 rows, 2026-12-25)
Argument orders were checked at a caller, except for 0x718910 (same shape as 0x7188E0, its caller 0x945AE0 read in part). Points for the judge:
- 0x6C57B0: the lot order (0x90, 0x94, level 0x88) is the same as in 0x6C5760 [verified: pushes at 0x6A7F1F to 0x6A7F3C]. Slot 0xC of the nodes (0x6C7E40) puts the node in the set at 0x24 of its table [verified]. What the table at 0x90 holds was not followed; 0x6C7160 and 0x6C6AB0 were read only in part.
- 0x6C80E0: seven arguments [verified: raw pushes at 0x6C5F09 to 0x6C5F21]. The words scene node and node table are inferred.
- 0x6DDAF0: the constructor 0x6DDDE0 takes a pointer to two floats (0x1C, 0x20) and one float (0x18) [verified]. The class word is inferred, no string gives it.
- 0x6DF4E0: 0x6DEFF0 is called three times in 0x5989C0 (window input) [verified]. The class word is inferred.
- 0x6EDE00: slot 0x88 of the device is StretchRect and 0x98 GetRenderTarget, by their place in the Direct3D 9 interface. The string behind the key 0x75BD7813 was not found.
- 0x6FADC0: weak. What the material 0xBD398D6F shows is open; the message comes through 0x6FFC40, called only at 0x703F58.
- 0x7221E0, 0x722270: the letter is f when the flag is set, else m [verified: 0xFAEB8C, 0xFAEB74]. The flag is set for the value 10 in edi of 0x6FF190; what that value is was not followed. The nine floats: the caller tests a count of 9 [verified].
- No new EA bug candidate in these rows. 0x6DE1C0 gives 254 for white times white [verified], no visible effect expected [inferred].

## Batch 28-8 part 1, judged
The blind reader agreed on the action of all rows. It had low confidence on 0x6C57B0, 0x6DDAF0 and 0x6EDE00 (it could not see the class). Two names and the text of two more rows changed after the freeze, all in `l28g8-fix`:
- 0x6FADC0: SetHighlightFlag in place of SetAlternateMaterialFlag. The key 0xBD398D6F is the FNV-1 hash of the word highlight [verified: computed]. Slot 0x6C (0x6F5000) stores the key at 0x1F0 and puts a ThumbnailFixupLOD on the model when its second argument is 1 or 2 [verified]. The flag of the message 0x4A4CFE9 from 0x9607E0 is bit 1 of the VisualState flags, or 1 without that component [verified]; who sets that bit was not found.
- 0x6DDAF0: the class is ParticleJetRateFixupLOD [verified: allocation tag before the constructor 0x6DDDE0 at 0x6FF7B2 and 0xBEECE8].
- 0x7221E0: edi of 0x6FF190 is the managed enum eVisualOverrideTypes: 7 Tan, 10 FemaleTan [verified: jump table 0x6FF83C and the enum; SimTemperature.cs sends FemaleTan for female Sims].
- 0x6C80E0: argument 5 is the scene object node, argument 7 the table at 0x4C of the tree level, the flag is 1 when both light rigs exist [verified: 0x6C6550, 0x6C6090, 0x6C5EE0].
Hold as frozen:
- 0x718910: kind, first number, count [verified: raw pushes at 0x945B27 to 0x945B31].
- 0x6C57B0: 0x6C7160 adds the room and its neighbour rooms to a set at 8 of the entry, 0x6C6AB0 works on the lights of the room object [verified, the second one read roughly]. What the table at 0x90 holds is still open.
- 0x6DF4E0: x again in z and w is what the code does [verified]; the class word stays inferred.
- 0x6EDE00: the reader noted that the found texture is not tested for 0; the callee 0x6EB990 was not read again for this.
- No new EA bug candidate.

## Batch 28-8 part 2, frozen (7 rows, 2026-12-25)
Folder `l28g8b`, blind input `l28g8b/blind/in0.txt` (no draft name in it, checked). Points for the judge:
- 0x9383F0: jump table 0x938854 gives the types 0 to 4 the cases 0x938635, 0x9386A5, 0x938705, 0x938635, 0x938762, so type 3 is read like type 0 [verified]. A type above 4 is not refused, it has no value [verified].
- 0x95AD10: the vector is at 0x28 of the object of 0x95ADB0. 0x95ABA0 goes through it, finds both objects by id and puts the first in a slot of the second [verified in part: its end was not read]. The element name is inferred.
- 0x95C6C0: the word bounding box for 0x20 and 0x30 is inferred.
- 0x9E6350: the ads byte 0x11E9FF0 is 0x4C0 of the object 0x11E9B30; World_EnableInGameAdsImpl (0x787000) writes it [verified]. What 0x2E35B565 means is open; the caller 0x9E52A0 drops it [verified].
- 0x9E6730: weak. Read in full, its callees 0x9E6430, 0x9E56B0, 0x9E5460 and 0x9E53E0 only in part. Argument order at the caller 0x690893 to 0x69089D [verified]; what argument 2 is stays open. The purpose is inferred.
- 0xA443D0: order object, matrix [verified: caller 0xAE3F20].
- 0xA56B60: passes its five arguments on in the same order; 0xA56980 makes the resource key from arguments 3, 4 (id) and 5 (group), type 0xA388C4F, and uses argument 2 for a 16 bit index (0x7D7230) [verified]. The class comes from the tag at 0xAC9E8D [verified]; that 0xAC6200 is the export comes from its tag Lot/ExportDataLayers/tmp and is inferred.
- No new EA bug candidate in these rows.

## Batch 28-8 part 2, judged
The blind reader agreed on the action of all rows. It had low confidence on 0xA56B60 (it could not see the class). One name and the text of three more rows changed after the freeze, all in `l28g8b-fix`:
- 0x95AD10: TransformComponentContext_PushBackEmptyParent in place of EastlDeferredSlotAttachVector_PushBackEmpty. The vector at 0x28 has the tag 'Objects/TransformComponentContext/Parents' at 0x34 [verified: 0x957B16 to 0x957B35]. The end of 0x95ABA0 was read now: it does not empty the vector, returns 1, and an entry whose objects or slot are not found is skipped [verified].
- 0x95C6C0: the vectors at 0x20 and 0x30 are the corners of a bounding box [verified: 0x7B7D20 joins the box of the other data to them, minimum and maximum in 0x68BA30].
- 0x9E6730: argument 2 is a part of the mesh: first index at 4, point count at 0xC, triangle count at 0x10; with 0 the values come from the object (8, 0x10, 0x14 behind 0x81C8D0) [verified: 0x9E6430]. All four callees were read in full: 0x9E56B0 projects the points with one renderer matrix (0x1D8) to 0x53C and marks at 0x560 which ones are inside -1 to 1 in x and y, 0x9E5460 projects them with a second one (0x1D4) to 0x52C [verified]. The older name of 0x81C8D0, RoutingOptions_IgnoreList, is only one use of a shared getter.
- 0xA56B60: 0xAC6200 is reached only from DownloadContent_StoreLotContentsImpl, through 0xAD5E50 and 0xACBE00 [verified: callers], so it is the lot export.
Hold as frozen:
- 0x9E6730: the reader took the time written before the test for a bug. It is not: 0x484 is written, 0x480 is tested [verified: 0x9E4120, 0x9E4140]. A division by zero needs an empty entry list, but then the lookup finds nothing [inferred].
- 0x9383F0: the reader noted that the length of a text value has no upper limit, only the name has one. See the bug list.
- 0x9E6350, 0xA443D0: nothing to add.

## Batch 28-9 part 1, frozen (8 rows, 2026-12-25)
Points for the judge:
- 0xA56B90: 0x2C4 of the lot is the curved pool manager [verified: tag at 0xAC9E8D and the store after it]. The types 3 and 6 at 0x88 of the product (0xAFFCC0) as pool tiles are inferred.
- 0xA67A90: level at 8, then x, then z [verified: listing; the points are filled at the start of 0xC3E2A0].
- 0xA72240: argument order [verified: pushes at 0xA74955 to 0xA7497B and 0xA74C62 to 0xA74C87]. The size vector is argument 2 of 0xA74500; where its z comes from in 0xA75BB0 was not followed.
- 0xA7F800: order x, z, on, mask [verified: pushes at 0xA7FBD1; 0xA7F310 reads x at 4, z at 5, on at 6, mask at 8, time at 0xC of the node]. The mask is 16 parts, 4 by 4 [verified: loop 0xA7F3FF to 0xA7F480], not a room id. The class comes from the tags LotRenderer/FloorFeatureGeometry in 0xA816E0.
- 0xA832C0: weak name, a template function. Block of 0xC0 bytes [verified: 0xA82E90].
- 0xA9F9E0: weak name, a template function. The map at 0x70 has its tag at 0x8C [verified: constructor 0xAA1DE0].
- 0xAB0DE0: order old name, new name, flag 1 [verified: pushes at 0xEC137F to 0xEC1383 and the managed signature, GameUtils.cs:135]. The meaning of the flag is only that a source that is a file is copied as a file (0xAAFC50).
- 0xAB3F80: rotation times position plus translation at 0x10 [verified: listing].
- 0xAAFC50 removes an older folder at the new path before it copies: see "Copy Town" in the bug list.

## Batch 28-9 part 1, judged
The blind reader agreed on the action of all rows. It had low confidence on 0xA56B90 and 0xA7F800 (it could not see the class). Nothing was changed after the freeze.
- 0xA832C0: the reader called it a vector. The frozen deque stays: 0xA82E90 allocates a block of 0xC0 bytes [verified at the freeze].
- 0xAB0DE0: the reader could not tell copy from rename; 0xAAFC50 copies [verified: 0x4DD030, or CopyFileW through 0x4DBC30 for a file].
- 0xA72240: the reader noted that the fourth value of the direction repeats x; no effect looked for.
- Weak points that were NOT read again for lack of room, still [inferred]: tile types 3 and 6 as pool tiles (0xA56B90), the size as the one of the fence (0xA72240), the class word of 0xAB0DE0.

## Batch 28-9 part 2, frozen (8 rows, 2026-12-25)
Points for the judge:
- 0xB1A1E0: when the id is found it returns the address of its own stack record [verified: raw bytes 0xB1A23B to 0xB1A251]. See the bug list.
- 0xAB4040: order out, flag [verified: pushes at 0x96EB14, 0x96EBAE, 0x9733B9, 0x973420, 0x9776D8 and 0x9778E1, all flag 1]. The matrix part was read roughly; constants 1.4142, 0.5, 1 and 0 read from the exe.
- 0xACBD10: weak purpose. What 0x2E8 and the list at 0x120 of 0x298 are was not proven; 0xAD2FE0 gives a part of the lot the bits 1 and 2, and 0xABB390 adds up only bit 2 for its result.
- 0xAB6FE0: which value 0xA986B0 returns, and lot type 1 with subtype 0x50, were not followed.
- 0xADA570: step 5 [verified: jump table 0xADAF40].
- 0xAEF890: order list, flag [verified: pushes before 0xA8A8C8]; the empty rectangle is 0x7FFFFFFF, 0x7FFFFFFF, 0x80000000, 0x80000000 [verified: 0x11834A8].
- 0xAFB480: flag 1 [verified: push before 0xD6F98D]. What 0x248 of the renderer object is was not followed. The words pond water are inferred from the neighbour 0xAFB4C0.
- 0xAC1910: byte order x, z, level [inferred: loop limits 0x174 and 0x178 in 0xAC3370]; tree order [verified: listing].

## Batch 28-9 part 2, judged
The blind reader agreed on the action of all rows except 0xAFB480, where the frozen text was wrong. It had low confidence on 0xAB6FE0, 0xACBD10, 0xADA570 and 0xAFB480 (it could not see the class). One name and the text of three rows changed after the freeze, all in `l28g9b-fix`:
- 0xAFB480: with the flag set it refreshes only when the value differs; flag 0 always refreshes [verified: jump at 0xAFB49B to the call at 0xAFB4A5]. 0x248 of the renderer goes up by 1 when the list at 0x238 to 0x23C changes (0x6E3532, 0x6E3BC3, 0x6E3BDA) [verified]; 0xAFB110 passes that list to the shader lookup (0x6E3AF0) [verified]. That the entries are shader keywords is [inferred].
- 0xB1A1E0: ModularStairsManager_GetRailingDesign in place of GetStairsDesign. The map at 0x3C holds the railings: IsRailingHidden (0xB1E610) looks its entry up there. The stairs are in the map at 0x1C, with getter 0xB1A190 and setter 0xB1A260 [verified].
- 0xAB6FE0: 0xA986B0 returns a mean, not a minimum or maximum: sum of heights divided by count, over the tiles that 0xA96420 marks, or all; with flag 1 a height below the sea counts as the sea level (0xAB3380, 0xC61670) [verified]. Lot type 1 is Commercial (managed LotType) [verified]; subtype 0x50 was not resolved.
- 0xACBD10: holds as frozen. 0xABB390 adds up two sums by the bits of 0xAD2FE0, and 0xACBD60 (World.GetUnfurnishedLotWorth) makes the same choice [verified]. What 0x2E8 and the list at 0x120 are stays open, so the purpose stays [inferred].
- 0xAB4040: calls, branches and the exits hold [verified]; the reader read the matrix part the same way, not checked step by step.

## Batch 28-9 part 3, frozen (9 rows, 2026-12-25)
Caller lists are from the index. Points for the judge:
- 0xB3C620: the bits asked for are 0x2D, 0x19, 1 and 4 [verified: pushes at 0xB44A15 to 0xB44A6D]. Weak: that 0xC8 is eBuySubCategory. 0x2D counters and 0x19 sinks fit, bit 4 would be tomb objects, which fits badly. Look at the loader of the product at 0xC8.
- 0xB3C660: order x, z [verified: pushes at 0xB46484 to 0xB4649B]. What the test 0xC97830 means (0x100000 at 0x98, 0x4000010A at 0xD0) is open.
- 0xB3C6D0: order lot, x, z, flag [verified: pushes at 0xB473A5 to 0xB473B1, there the flag is byte 0x4BC of the lot]. The flag of the calls 0xB4802C and 0xB482A9 comes from the stack and was not traced to its source. With a lot narrower than 3 or 5 tiles the lower limit wins [verified]; no player effect known. That 0xB0E130, the caller of 0xB470C0, is reached from World.FindGoodLocation: through 0xB10A30 [verified].
- 0xB3C760: weak purpose. Order [verified: raw pushes at 0xB4455A to 0xB4456E and 0xB44686 to 0xB4469D]; arguments 5 and 7 are not read [verified]. The angle comes from 0xC899D0 and 0x14 of the record. With the flag set a squared distance up to 2.01 passes, also about 0 [verified]. That the flag is the result of 0xB01670 (not read) is [inferred]. The bits 6 and 7 at 0xD0 are open.
- 0xB5DB30: vertex buffer and declaration come from the wrapper classes 0x61A410 and 0x61A340, which use the same release functions [verified]. That the vector at 0x100 of the world manager holds ponds comes from 0xC60E70 [inferred, its body was not read here].
- 0xB5FA00: holds [verified: listing, 0xB5E3F0 and 0xB5E350].
- 0xB5FCF0: order x1, z1, x2, z2, flag [verified: raw pushes at 0x658FEA to 0x65900C and 0xC60F6C to 0xC60F9C]. The ray test (slot 0x10 of the object at 0x38 of a leaf) was not read, so the output vector at 0x10 of its record as a normal, and the reason for the skipped first hit, are open. In 0xB5FC40 the flag makes 0xB793F0 (roads, 0xB74D10) turn the answer to false [verified].
- 0xB608A0: the value is a list and two vectors, perhaps a bounding box [inferred].
- 0xB64490: the test is strict, so touching edges give false [verified].
- No new EA bug candidate in these rows.

## Batch 28-9 part 3, judged
The blind reader agreed on the action of all 9 rows. It had medium confidence on 0xB3C760, 0xB5DB30, 0xB5FA00 and 0xB5FCF0 (it could not see the class). It counted 6 arguments for 0xB3C760; the caller cleans 7 [verified: add esp,1c after 0xB4456E]. One name and the text of three more rows changed after the freeze, all in `l28g9c-fix`:
- 0xB3C620: CatalogProduct_HasBuyRoomSubCategory in place of HasBuySubCategory. The mask at 0xC8 is eBuyRoomSubCategory: BuyRoomSubCategoryFlags asks for getter 14 (UserToolUtils.cs:485), and case 14 of 0xCE99E0 (0xCE9C32) reads 0xC8 and 0xCC; the other mask, getter 13, is at 0xB8 [verified: jump table 0xCEA51C]. So bit 4 is disposal and bit 1 dishwashers, which fits counters and sinks. The bit 4 case also needs bit 0x2000 at 0xA0 of the product [verified]; its meaning is open.
- 0xD0 of the product is eBuildCategory [verified: getter 12, 0xCE9BB1]. So in 0xB3C760 bit 6 is fireplace and bit 7 chimney, and 0x4000010A in 0xC97830 is door, gate, arch and modular arch. Bit 0x100000 at 0x98 is open.
- 0xB3C760: the flag is the result of 0xB01670 [verified: 0xB4450B to 0xB4455A], which returns bit 2 of 0x2C of the object (0xC895D0) [verified]. That the bit means a diagonal is [inferred]: with it a squared distance of 2 passes.
- 0xB3C660: also asked only when the number at 0x10 of the caller's record is above 0 [verified: 0xB4646E]. It is added to the level byte of the footprint and compared with 0x17C and 0x180 of the lot [verified]; the word level is [inferred].
- 0xB5FCF0: 0x38 of a leaf is a KDTreeShape or a HeightFieldShape, set by 0xC2A840 [verified: allocation tags]. Their ray tests 0x67EDE0 and 0x684E20 put the normal at 0x10 and the fraction at 0x20 of the record [verified, the second one read in part]. The skip needs a vertical part of at most 1.2e-7 and happens once per leaf [verified]. Why it is there stays open.
- 0xB608A0: the reader noted that a failed allocation would write to address 0x40. No player effect claimed.
- No new EA bug candidate.

## Batch 28-10 part 1, frozen (8 rows, 2026-12-25)
Caller lists are from the index. No other lane of `fn-lanes-new.csv` and no name list of this worktree has one of the 25 addresses [verified: script]. Points for the judge:
- 0xB67E70: weak purpose. Who makes the object at 0x4F4 of the renderer was not found, so the mirror picture is a guess. The limit 0.5 is read from the exe (0x11839EC) [verified]. Order in the map call: key, vector, 0x10, 0x14, 1 [verified: listing].
- 0xB97660: class from RoofManager_GetAllRoofs (0xB99400), same mutex at 0xA0 [verified]; the map at 0x58 is filled at 0xB98BE5 [verified].
- 0xC055D0: order tile, out, flag [verified: pushes before 0xAA4698]. Which side of the floor the flag means was not followed.
- 0xC48B10: the deque is at 0x28 of the caller's object, argument 2 of 0xC49070 chooses the end [verified: raw listing 0xC49231 to 0xC492EA]. The code pointer 0x7C3199 from the index looks like a chance match [inferred].
- 0xC50AB0: weak class. The hashes 0x6CC0FD85 and 0xAD528A60 are DiffuseMap and specularmap (fnv.py) [verified]. The class of 0xC59FC0, which calls 0xC51C30, was not read; the lot renderer calls it from 0xAE4CB0.
- 0xC5E9E0: the factor 0x2AAAAAAB with a shift of 4 gives elements of 0x60 bytes [verified]. The class is WindowLODCreator (0xC5F6A0), but the vector tag says FenceLODCreator.
- 0xC61910: weak purpose. 0xC24F00 has the order index, pair [verified]. Where the caller 0xC622D0 gets the record (its stack 0x34) and what the third value of 0xC88B30 is were not followed; that function searches a 16 bit value in up to 16 halvings.
- 0xC63D90: the key text at 0x1184344 is World.ini [verified: raw bytes 0x1068C64]. World_Save ignores a false result [verified: 0xC6D492]; no player effect claimed.
- No new EA bug candidate in these rows.

## Batch 28-10 part 1, judged
The blind reader agreed on the action of all 8 rows. It had low confidence on 0xC63D90 and medium on 0xB67E70, 0xC055D0, 0xC50AB0 and 0xC61910 (it could not see the class or the purpose). One name and the text of four more rows changed after the freeze, all in `l28g10-fix`:
- 0xB67E70: the object at 0x4F4 of the renderer is made at 0x6F0C8F with the tag 'Renderer/mpWaterReflectionManager' and stored at 0x6F0C99 [verified]. So the reflection purpose holds.
- 0xC055D0: RoomManager_GetTileRoomIds in place of PartitionGrid_GetTileCell. It uses the same fields 0x10 and 0x14 as RoomManager_GetRoomIdAtTilePart (0xC054D0), which takes one of the four numbers as a room id [verified]. That both get the same object is [inferred] from the fields. Flag set takes the level of the tile, clear the level below [verified].
- 0xC50AB0: 0xC51C30 goes through the list at 0x1BC that 0xC5AC10 fills, in the class of the wall render manager [verified for the fields and the tag 'LotRenderer/WallRenderManager/WallGraph'].
- 0xC5E9E0: the two vectors are not a bounding box. 0xC5EDD0 (slot 5) writes them at 0xC5EFD5 and 0xC5F046 as places divided by its size arguments [verified]; texture coordinates is [inferred]. The class stays WindowLODCreator; slot 3 (0xC5F6A0) takes three kinds of objects, their meaning was not followed.
- 0xC61910: the record is filled by 0xC65E00, which reads the resource 0x90624C1B that 0xC61A90 writes [verified for the id and the offsets 0xA to 0x18; that it is the same record is inferred from the call at 0xC6D105]. 0xC88B30 searches the smallest 16 bit error limit: the first number of a pair is the limit for one block of 0x100, the second for all blocks together. The count starts at 4 and gets 1 for each split, so it counts points [verified: 0xC888F0, 0xC88590, 0xC88AB0].
- 0xB97660, 0xC48B10 and 0xC63D90 hold as frozen.
- No new EA bug candidate.

## Batch 28-10 part 2, frozen (8 rows, 2026-12-25)
Caller lists are from the index. Points for the judge:
- 0xC64A10: order thread flag, object, method, two values [verified: pushes at 0xC6B2CD to 0xC6B2D7, raw listing, record call 0xC64120]. What 0xC605F0 writes was not followed; it copies the two terrain detail limits first [verified].
- 0xC64A60: order [verified: pushes at 0xC6D4A2 to 0xC6D4AE, record call 0xC64140]. The class of the object at 0x58 of the world manager was not looked up. World_Save ignores a false result [verified]; no player effect claimed.
- 0xC71930: order key, vector [verified: pushes at 0xC72067 and 0xC72068]. The tags 'Objects/ByteVector' and 'Objects/TuningData' are in the callers [verified].
- 0xC7E050: cell size 16.0 read from the exe (0xFA3130) [verified]. The x part of the key is not cut to 16 bits, but the rebuild makes its key in the same way, and the caller tests the bounds of each lot [verified], so no bug.
- 0xC92E20: 6 of the 15 loaders were read, of the other 9 only the calls. The fixed key for 0x98 is made from the text Floor_CementBlockFloor_TileDiamond (0x107B774), the one for 0x9C from the text at 0x107B7FC [verified: 0xF8E230, 0xF8E2C0]; only the first one was read as one string. Weak: what message 0x39A445E does (0xCE6D10 registers a handler for it) and that 0x991480 comes after a download.
- 0xC95470: the map at 0x1C4 is filled with fireplace products by 0xC92A60 (tag 'Lot/CTCatalog/FireplaceProductKeyList') [verified]. The names of the six keys are open.
- 0xC9B5C0: weak purpose. Order [verified: raw listing]. The meaning of the six numbers is a guess from their widths; 0x9D1710, which reads them back through 0xC9B690, was not read.
- 0xCAB790: order vector, start, end [verified: pushes at 0xCABCD3 to 0xCABCDD]. The level is not compared; 0xD140D0 gives the same level for both corners [verified], the other two callers of 0xCABBE0 were not checked for this. No bug claimed.
- No new EA bug candidate in these rows.

## Batch 28-10 part 2, judged
The blind reader agreed on the action of all 8 rows. It had low confidence on 0xC64A10, 0xC64A60 and 0xC92E20 (it did not have the body of 0x7D98C0 and could not see the purpose). It counted 14 loaders in 0xC92E20; the listing has 15 [verified]. No name changed; four purpose texts did, in `l28g10b-fix`:
- 0xC64A10: 0xC605F0 makes a TerrainBuilder, calls 0xC27CF0 (render jobs, with a wait) and then 0xC29EC0, which clears byte 0x4C of each entry of 0x70 bytes [verified]. The strings around 0xC28000 to 0xC28600 (TerrainCompositor, CompositorReadback) belong to the same code, so it paints the terrain picture [inferred].
- 0xC92E20: 0x991480 logs S3L_NPM_InstallResponse and InstallArchivesAndSave, and calls 0xC93040 only when a result of 0x990E10 set its flag [verified]. So the second time follows an installed download. The handler of the message 0x39A445E is 0xCE8260 (vtable 0x1080518, slot 4); it calls 0xCE77F0 with 0, which was not read [verified].
- 0xC95470: 0xCE20B0 (UserToolFireplace) reads the keys at 0xA0, 0xC0, 0xD0 and 0xE0 through 0xC95410 to 0xC95440 [verified]. Which key is which part is open. 0xB04580 adds the height of one level when a part has the key at 0xC0 [verified], so that one may be the chimney [inferred].
- 0xC9B5C0: 0x9D1710 counts the bits 2 to 0x100 of the first number over the items of a collection and returns the most common one; 0x9D3370 gives that to the collection as its first number [verified]. Eight bits fit the eight rooms [inferred]. The other five stay [inferred].
- 0xC7E050: order x, z holds: 0xC7E100 passes its two values in the same order, and the second one goes to the high half of the key [verified: 0xC7E104 to 0xC7E118, 0xC7E096].
- 0xC64A60, 0xC71930 and 0xCAB790 hold as frozen.
- 0xCAB790, level not compared: no player effect found. The level is the same for both corners in 0xD140D0 and 0xD138A0, and for 0xCADB10 in its callers 0xA534A0 and 0xCDACD0 [verified]; for its third caller 0xD36180 both corners seem to come from one place [inferred, read in part]. Closed as a bug candidate.
- No new EA bug candidate.

## Batch 28-10 part 3, frozen (9 rows, 2026-12-25)
Caller lists are from the index, constants were read from the exe. Points for the judge:
- 0xCAB830: order vector, start, end [verified: pushes at 0xCABE25 to 0xCABE30]. Weak: why both ends grow by 1, and that 0xAF8BE0 walks a diagonal line (not read).
- 0xCC73A0: order width, depth [verified: pushes before 0xCC7F22, 0x174 last]. The rectangle at 0x18 to 0x24 is inferred.
- 0xCC7470: weak in its details. 0xCBFA40 adds 1 and 0xCBFAD0 takes 1 away for the parts of a tile [verified]. The three sorts (0xCC6460, 0xCC65D0, 0xCC6740) have the same shape; their compare rules were not read. 0xCC1310, 0xCC10B0 and 0xCBF7E0 were read in part.
- 0xCCA420: order [verified: pushes at 0xCCA7F4 to 0xCCA810]. The class word is a guess, no string gives it; 0xCCA860 and 0xCFD830, the callers further up, were not read.
- 0xCCAB20: the tags are in the constructor 0xAD8670, which the caller runs on the source [verified]. The trees at 0x38 and 0x54 and the floats have no known meaning.
- 0xD51A70: weak class word. Its caller has the tag UI/ThumbnailManager/String [verified]; which object holds the map was not followed (code pointers 0xD579E6 to 0xD57AC3).
- 0xD66890: holds [verified: listing of 0xD66330]. The tag of the vector was not matched to offset 8.
- 0xD6A1E0: the formula and the constants 51, 0.98, 0.02 and 0.001 [verified]. Weak purpose: only this function names 0x11EE1A0 directly, so its reader was not found.
- 0xD6A2F0: a difference of a float that is not a number counts as different [verified: cmpleps]. Record size from 0x9EC, 0xA48 and 0xAA4 [verified]. What 0xD69A30 does after a difference was not read.
- No new EA bug candidate in these rows.

## Batch 28-10 part 3, judged
The blind reader agreed on the action of all 9 rows; low confidence on 0xCCA420 and 0xD6A1E0 (purpose not visible in its input).
- 0xCAB830, renamed TileRects_AppendDiagonalRun: 0xAF8BE0 turns the two corners into half the sum and half the difference of their distances, and 0xAF82F0 takes 8 quarter tiles around each grid point from the table 0x1069EF8 [verified]. So both ends grow by 1 to get the corners of the diamonds; two corners one diamond apart give the middle point back [verified by calculation].
- 0xCC7470, sort rules [verified: 0xCBDB30, 0xCBD370, 0xCBE1F0]: free tile parts (0x14) falling, length to width ratio falling, area rising. Lane 29 gave the three sorts matching names (0xCC6460, 0xCC65D0, 0xCC6740).
- **Answer for lane 29:** 0xCC7470 does nothing with the value 2.0 that RoofManager_DoAutoRoof (0xCC7C00) passes. The first argument is never read, only the second one, the flag [verified: whole listing; the blind reader saw the same].
- 0xCCA420, renamed SlotPlacementHelper_AddCandidate: the object is at 0x1C4 of UserToolObject and is allocated with the tag World/UserToolObject/SlotPlacementHelper (0xD05DA1 to 0xD05DEE) [verified]. 0xCCB590 sorts the vector at 0x30 and takes the first record that passes 0xCC99C0 and 0xCCDD80 [verified]; the sort rule 0xCCA200 was not read.
- 0xD6A1E0, reader found: 0xD69010 is called with 0x11EE130 as its object and passes the address of 0x70, which is 0x11EE1A0, to 0x799CB0 [verified: 0xD6A1C4, 0xD690BC]. 0x799CB0 was not read, so a shader value stays [inferred].
- 0xD51A70: the class word stays [inferred]. Its caller 0xD53580 is only given as a callback to 0x4F1270 (0xD579E5, 0xD57A27) [verified]; the owner of the map was not found.
- 0xCC73A0, 0xCCAB20, 0xD66890 and 0xD6A2F0 hold as frozen.
- Overlap: none of the 9 addresses is in a name list of another fn-names branch, and no name is used there [verified, 75 refs].
- No new EA bug candidate.

## Batch 28-11 part 1, frozen (8 rows, 2026-12-25)
None of the 25 addresses of 28-11 is in another lane or in a name list of another fn-names branch or master [verified, 77 refs]. Points for the judge:
- 0xD6A5E0: order on, x, y [verified: code before 0xD6F9E4]. The test for "no change" compares the new raw values with the converted old ones, and y also with the flag [verified: listing], so it hardly ever skips. No player effect: only a few extra writes.
- 0xD6A750: order handle, name, pack number [verified: pushes at 0xD6C144 to 0xD6C151]. Slot 0x34 of the object at 0x11D3C84 was not read.
- 0xECBF20: the text of the key 0xBE0E9060 was not found (script class fits: the script component functions use it too). Default text and settings [verified: 0xECBEC0].
- 0x7DBBB0: weak class word; the vtable 0x101A9D8 from 0x7DBC80 was not read.
- 0xBFED50: that the corner height is the lowest was not checked in 0xC035C0, read only in part.
- 0x967E00: weak class word; the constructors 0x9675B0 and 0x96E280 were not read. The order forward, up comes from the arithmetic and from 0x967FC0, which passes the old 0x640 and (0, 1, 0) [verified].
- 0x62B2A0: order context, out size [verified: pushes at 0x63C878 to 0x63C87D]. The count comes from the table, not from the rounds; whether one footprint can be written twice was not followed. After one failed footprint the rest get only their id and dword [verified].
- 0xC00760: 0xC03580 (slot 0x74 of two tables) calls it with flag 0 [verified]. The byte 0x38 fits the low sides of 0xBF50A0 [verified].
- 0xD6A1E0 (28-10), better proof: 0xD6BD80 stores the index of the shader parameter PrecipitationParams at 0x80 of 0x11EE130, right after the vector at 0x70 (0x11EE1A0), as the pair 0x50 and 0x60 has for XrayCursorParams [verified for the index, the pairing is inferred].
- No new EA bug candidate with a player effect.

## Batch 28-11 part 1, judged
The blind reader agreed on the action of 6 rows. On 0xBFED50 and 0xC00760 it differed in one condition; the listing was read again and the frozen text is right in both. Low confidence on 0xD6A5E0 and 0xECBF20 (purpose not visible in its input).
- 0xBFED50: the reader said a segment is added when its mean height differs from the corner by more than 1.5e-5. It is added when it does not: 0xBFEE93 skips unless all lanes pass the "at most" compare [verified: cmpleps, movmskps, cmp eax,0xF, jne]. The corner is the lowest height: 0xA46070 fills the grid with the steps from the nearest edge, 0xA45EC0 multiplies by the slope at 0x3C [verified; a slope that is not negative is inferred].
- 0xC00760: the reader said nothing is added when the byte 0x38 and the flag are both set. Only the first pair of sides is left out then; with the flag set and 0x38 clear the second pair is left out [verified: 0xC007B0 to 0xC007B9, 0xC00A0C to 0xC00A1B].
- 0xD6A5E0: the skip test is now exact: old y against the flag, and only with on set also x and y against the raw values [verified: listing].
- 0x7DBBB0, renamed UIResource_SetTexture: the vtable 0x101A9D8 has UIResource_ReleaseD3D (0x7DBBE0) in slot 0x14 [verified]; it empties the same field 4. Slot 4 of a texture is RefCounted_AddRef [verified: vtable 0xFE94C4].
- 0x967E00: vtables 0x1045120 and 0x10453F8 belong to the objects tagged Misc/Camera/FlyCamera and Misc/Camera/DebugCamera, 0x1044EB0 to their base constructor 0x9675B0 [verified: 0x96E280]. The class word stays [inferred].
- 0x62B2A0, renamed PathPlanner_WriteFootprintSaveList: docs/re/native-symbols.md and docs/25 already use that name. No footprint is written twice: 0x62B1E0 adds to the list only when the footprint gets its first number [verified].
- 0xD6A750: slot 0x34 is the request by key (docs/539, docs/21). docs/21 takes a last value of 1 as "wait for the load" [inferred there], and this function passes 1, so "in the background" was taken out. Global 0x11D3C84 is set by 0x727290, called from ResourceSystem_Init 0x738670 and 0x737170 [verified]; the slot itself was not read.
- 0xECBF20 holds as frozen.
- New EA bug candidate: 0xC035C0, see "Possible EA bugs".

## Batch 28-11 part 2, frozen (8 rows, 2026-12-25)
Blind input checked: no draft name in it. Points for the judge:
- 0xA46720: order columns, rows, grid, flag [verified: pushes in 0xBF4900 and the stack offsets in the body]. Factors 1 and 1.19 [verified: 0x107A538, 0x105ECB8]. Weak: that the byte 0x30 of the roof means diagonal; its writer was not looked up.
- 0x727950: order job, state [verified: 0x728070]. Weak: the meaning of state 4, and that slot 0x54 of the source means "read finished". The body gives back al of 0x72A020 on success.
- 0x727950, EA bug candidate without a shown player effect: the path for another state does not lower the counters 0x74 and 0x78 that 0x7297E0 raised [verified in 0x727950; 0x72A150 has the same early path]. Between 0x727000 and 0x72AA00 only code that raises, lowers or clears them was seen [verified: operand scan]; readers elsewhere and other places that lower them were not looked for.
- 0x4B8E80, 0x4B9100: states 0 to 3 from the jump table 0x4B8F5C and the texts at 0xFB3498 to 0xFB34A4 [verified]. The class word is a guess.
- 0x55CF10: weak: the frame number comes from the key test in 0x573DA0 (entries more than 2 lower are dropped) [inferred]; the class word is a guess, 0x573E20 (the likely maker) was not read.
- 0x55D150: order context, pose [verified: listing, ebp + 8 and ebp + 0xC]. With a list that has a null first child it would call through 0; whether that can happen was not followed.
- 0x55D220: the count is written without setting the byte 0x18 when there is no room [verified].
- 0x55D3B0: weak: the meaning of the value at 0x18.
- Use [inferred]: load and stutter 0x727950, animation 0x55CF10, 0x55D150 and 0x55D220.

## Batch 28-11 part 2, judged
The blind reader agreed on the action of all 8 rows. Medium confidence on 0x55CF10, 0x727950 and 0xA46720 (class or purpose not visible in its input).
- 0xA46720: the byte 0x30 is not "diagonal"; it means that the roof reaches past its corners. 0xA485A0 widens the outline by the width at 0x34 when it is set, 0xA48900 moves the corners back by 1 and clears it [verified: listing]. The base constructor 0xA47140 stores it from its argument 6.
- 0x727950: the job manager sets state 4 at 0x599736 and calls the job with 4; 0x59A5C9 sets 7 and calls it with 7 [verified: listing]. That 7 means cancelled is [inferred]. The class that has type 0x3C4B9A4 (0x72CB70, tables around 0xFFE084 and 0xFFD79C) was not read, so slot 0x54 of the source stays open.
- 0x55D3B0: 0x54C070 hands the value at 0x18 to 0x54C770 with a number from the stream and calls slot 0x28 of the result [verified]; so a list of node makers [inferred].
- 0x4B8E80, 0x4B9100: the texts are "<", ">", "</" and "/>" [verified: 0xF98A30, 0xF98A24, 0xFB34A0, 0xFB34A4]. The class word stays ours; no class string was found.
- 0x55CF10: 0x573DA0 compares a number given by the caller and drops entries that are higher or more than 2 lower [verified: listing]. That it is a frame number stays [inferred], the class word is ours.
- 0x55D150, 0x55D220 hold as frozen.
- No new EA bug candidate with a player effect. For 0x727950 (counters 0x74 and 0x78 not lowered in another state) the readers were still not looked for.

## Batch 28-11 part 3, frozen (9 rows, 2026-12-25)
No draft name is in the blind input or in a csv of `docs/data`. Points for the judge:
- 0x55D5B0: order bone, position, rotation [verified: pushes at 0x56B67A to 0x56B684 and the fields written]. That 0x56B5F0 is behind Animation_SetBonePosition is [inferred] from the type 0x664ED68 in 0x73A220 and in slot 0x60 after 0xFC1CB0; that this type belongs to the vtable 0xFC1D18 was not checked.
- 0x55D610: same order and sizes as the writer 0x55D220 [verified]. After a failed read the old stack values go into the entry [verified]; no player effect looked for.
- 0x55D790: weak class word. 0x55D950 writes the two values to 0x10 and 0x20 of the pose [verified]; that this is the root transform is [inferred].
- 0x561B00: limits 0xB4, 0xB8, 0xBC and 0xC0 + 0xC4 [verified]; the object is the world manager [verified: 0xC8AE20 to 0xC8AE9B]. 0xC671E0 writes 0xC4 at 0xC672C4 and 0xC675F7; its meaning was not read.
- 0x56A1D0: weak: the question asked by slot 0x2C was not found, so the name only says what it does.
- 0x56A350: order base value, first, second, weight [verified: pushes at 0x83E624 to 0x83E632]. The listener is added to the second child only [verified].
- 0x56AD40: weak: the meaning of the event. The constant 0xF98964 is 0 [verified: raw bytes].
- 0x56AE20: constants 2.0 (0xF98A58), 0.5 (0xF9A5AC), 1.0 (0x107A538) and 2/7 (0xFBB874) [verified: raw bytes]. The product is entry x step, so a turn around the axis of the bone itself [verified from the shuffles, by hand]. That 0x855C11 and 0x855C24 pass the wheel bones, and the words speed and radius, are [inferred].
- 0x56B1B0: holds the row 0, 0, 0, 1 [verified]. The derived class has other functions in slots 0x50 and 0x54 (0x56B3C0, 0x56B370) that fill the list at 0x4C [verified].
- Use [inferred]: animation only; 0x561B00 also routing footprints and lot membership.
- No new EA bug candidate.

## Batch 28-11 part 3, judged
The blind reader agreed on the action of all 9 rows. Low confidence only on 0x56A1D0, medium on the others except 0x561B00 (high). No draft or final name, and none of the 9 addresses, is in a name list on master or another `fn-names` branch [verified by script: 76 refs, 54 file versions].
- 0x56A1D0, renamed from PhaseMatchedBlendController_AnyChildSlot2C to PhaseMatchedBlendController_HasRootMotion: slot 0x2C of the clip controller (vtable 0xFC1B48) is 0x5681C0, the byte 0x5FB, set by 0x569C50 from bit 1 of the clip flags [verified]. 0x583D00 joins it over all tracks, and 0x940430 evaluates the pose for the root movement only when it is set [verified: 0x583D89, 0x94070C]. That the bit means root motion is [inferred], as in docs/22.
- 0x55D790: the pose fields 0x10 and 0x20 are the root movement that 0x940430 keeps [verified in docs/22]. The class word stays ours.
- 0x561B00: 0xC4 is 2048 (0x10795A8) when 0xC88DB0 says yes, else 0 [verified: 0xC675E1 to 0xC675F7]. 0xC88DB0 tests bit 0x40000 of the mask at 0x11CDDE0 [verified]; the managed ProductVersion has EP10, Island Paradise, at that value [verified]; that the mask holds the game packs, and that the world gets an extra strip along z, are [inferred].
- 0x56AD40: the clip controller 0x568E10 sends the same kind of event (0x568620) once, at its first step, guarded by the byte 0x5F8 [verified]. That it means started stays [inferred]; no listener was read.
- 0x56AE20: 0x855C11 and 0x855C24 pass front_wheelRotate and rear_wheelRotate [verified]. Speed and radius stay [inferred].
- 0x55D610: see the EA bug list.
- 0x55D5B0, 0x56A350, 0x56B1B0 hold as frozen.

## Batch 28-12 part 1, frozen (8 rows, 2026-12-25)
No draft name is in the blind input or in a csv of `docs/data` of this worktree; other branches were not searched for these names. Points for the judge:
- 0x571E30, now AnimationManager_StopActorById: the actor is the animation component (vtables 0x104341C and 0x10433EC, 0x941CD0), slot 0x18 is 0x93E060. That runs 0x5827B0, which ends the controllers of each track (0x5676B0), and 0x93F690, which sets the bit 0x40 [verified: code]. "Stop" is our word for it. 0x9402C0 puts a component with the top bit of 0x2C set in the second list [verified].
- 0x7FF710: argument 1 is the hash set, arguments 2 to 5 go to slot 0x44 in the same order [verified: raw pushes]. Tables 0x101FD68, 0x101FED8 and 0x101FF38 [verified].
- 0x4E8CD0: argument 1 (0x11CB8A4) goes to 0x20, argument 2 (0x11CB8A8) to 0x24 [verified: raw code]. The flag at 0x29 turns on the measuring of the time per tick in 0x4E8D60 [verified]; "once a second" needs the stopwatch in milliseconds [inferred].
- 0x722810: 0x6DB480 skips a material whose hash is equal to the one at 0xC of the data [verified: 0x6DB574 to 0x6DB57F]. Arguments 3 and 4 go together to 0x691030 [verified]; their meaning was not read, and no caller of the slot was read.
- 0x66EBF0: world, routing, point, out [verified: raw pushes at 0x829578 to 0x829584]. The world is known from 0xC68990. What cell type 0x15 is stays open. "Shoreline" is [inferred], so the class word is weak.
- 0x856690, now CarBody_SetupWheelBones: tag Locomotion/CarBody of the constructor 0x8565D0 [verified]. A missing bone (-1) reads 0x30 bytes before the pose [verified]; only wrong sizes follow [inferred].
- 0x56B230: constants 1.0 (0x107A538) and 2/7 (0xFBB874) [verified: raw bytes].
- 0x7CF930: see the EA bug list. The 16 bits of 0x7CEC60 are made once per run of the game [verified].
- Use [inferred]: stutter 0x722810, script task end 0x571E30, routing or placement 0x66EBF0; new ids (also in the save) 0x7CF930.

## Batch 28-12 part 1, judged
No name or address of the 8 rows is in a name list on master or on any `fn-names` branch known here [verified by script, `l28g12/w/nmov.py`, 76 refs, 54 files]. The reader agreed on the action of all 8; these points differed:
- 0x4E8CD0: the reader had arguments 1 and 2 the other way round, because the listing hides two pushes. Argument 1 goes to 0x20 [verified: raw code].
- 0x56B230: the reader is right, the fourth value of the axis is 1.0, not 0 [verified: raw code]. Text corrected.
- 0x66EBF0: the class word holds now. The two callers use it for the flag 0x800000, tested at 0xB11078 in 0xB10AB0; the managed enum FindGoodLocationBooleans calls it FacingOcean [verified]. With two points the result looks from the given point to the shore line, not to the side of the point as the reader wrote [verified: signs worked out from the code]. What cell type 0x15 is stays open.
- 0x722810: arguments 3 and 4 were followed through 0x691030 and the caller 0x6DC150, which gives 0x54 and 0x60 of its own state [verified]. The virtual caller of the slot was not read.
- 0x571E30: the reader saw only "calls slot 0x18". That is 0x93E060, which ends the controllers of all tracks (0x5827B0), and the caller 0xD74B20 is reached from ScriptHost_StopTaskAndErase [verified]. "Stop" stays.
- 0x7CF930: the reader took the smaller of clock and last time plus 1 for a mistake. It is not a wrong id: 0x7CFAC0 sets the last time to the clock at the start, so the ids only run behind the clock [verified]. The unit of 10 ms counted from 2006 is verified too (divisor 0x186A0, year 0x7D6 at 0x7CFAC0).
- 0x7FF710 and 0x856690: same action, our class words come from the tags.

## Batch 28-12 part 2, frozen (8 rows, 2026-12-25)
Names were not compared with other branches yet: run a copy of `l28g12/w/nmov.py` before closing. Points for the judge:
- 0x7CFA70: argument order id low, id high, type, subtype [verified: raw code and the pushes at 0x637B77 and 0x64F9E2]. What type 2, subtype 0x12 is stays open; "fixed id" is our word, so the name is weak.
- 0x7CFAC0: unit 4 as milliseconds is from 28-1 [verified there].
- 0x69A460: types and jump table [verified: raw bytes of 0x69A86C], end points worked out by hand from the x87 stack; the constants 0.5 and 0.7072 are [verified: raw bytes]. That 0x14 and 0x18 are x and z is verified by use.
- 0x70B2F0: styles from the raw jump tables 0x70B87C and 0x70B898 [verified]. "Object or Sim" is [inferred]. The caller's texture group values 8, 1 and 0x4000 are not explained.
- 0x70AF40: argument order list, count, values, group [verified: pushes in 0x70B2F0].
- 0xD77600: arguments 2 to 4 [verified: raw code 0xD776DE to 0xD7772D]. That argument 2 is a script path is [inferred] from 0x7695E0, read only in part. No caller of the slot was read, 0xD75970 only in part.
- 0x9C1FE0: arguments out, in, map [verified: pushes at 0x5E6265, 0x9C06F7 and 0x9C2C93]. The case without a closing quote was not followed (position -1).
- 0x88ACA0: tags in 0x88A5B0 [verified].
- Use [inferred]: save 0x9C1FE0 (outfits), load 0xD77600, routing 0x7CFA70, light 0x69A460. No new EA bug.

## Batch 28-12 part 2, judged
No name or address of the 8 rows is in a name list on master or on any `fn-names` branch known here [verified by script, `l28g12b/w/nmov.py`, 76 refs, 54 files]; the same holds for the new name of 0x7CFA70. The reader agreed on the action of all 8. Changed or settled (`l28g12b/w/emu.py` runs copies of 0x69A460 and 0x9C1FE0 in an emulator, with library calls replaced):
- 0x7CFA70: Routing_IsTaggedKeyOfKind in place of ObjectId_IsFixedIdOfType. 0x7CFA30, called Routing_MakeTaggedKey in the lists, puts kind and type in the same bits with bit 0 set [verified: raw code]. Kind 2, type 0x12 is the pair for portal keys: pushed at 0x832B76, 0x63177E, 0x82AC4F and 0x650F0E [verified]; footprints use type 0x19 (0x831F8F, 0x832655) [verified].
- 0x69A460: all types 0 to 8 emulated with an identity matrix; end points and the longer lines are as frozen [verified]. Above 7 x and z are 0, the height is still set, and the longer lines are not numbers [verified].
- 0xD77600: argument 2 is the folder used when no switch names one; scripts.package, simcore.package and gameplay.package are added to it [verified: 0x7695E0]. The caller of the slot was still not read.
- 0x9C1FE0: see the EA bug list. When out and in are the same object, text without a key is left alone [verified].
- 0x88ACA0, 0x7CFAC0, 0x70AF40, 0x70B2F0: same action; our class words come from tags and callers.
- Use [inferred]: routing 0x7CFA70, light 0x69A460, load 0xD77600, save and downloads 0x9C1FE0.

## Batch 28-12 part 3, frozen (9 rows, 2026-12-25)
No name or address of the 9 rows is in a name list on master or on any `fn-names` branch known here [verified by script, `l28g12c/w/nmov.py`, 76 refs, 55 files]. `l28g12c/w/emu.py` runs copies of 0xB081C0, 0x93DE70, 0x959B20 and 0x9496C0 in an emulator, with callees replaced. Points for the judge:
- 0xB081C0: order lot, matrix, out position, out angle [verified: pushes at 0x79496E]. Emulated: turns of 0, 45, 90, 180, 270 and -30 degrees about y give 0, 45, 90, 180, -90 and -30; with a lot at 90 degrees the result is 90 less and can be -180; a pitch of 30 degrees also gives 30 [verified]. Slot 0x68 as the turn of the lot (0xAB18F0, float at 0x1A0) is [inferred], the table of the lot was not followed. "Placement" is our word, so the name is weak.
- 0x60F120: slot 0x1A0 is number 104 of IDirect3DDevice9, SetIndices; 0x60F0F0 (Device_SetIndices in docs/37) sets the same field [verified].
- 0x93DE70: emulated, position 0x110 and current position 0x130 give 0x1C [verified]. The class word comes from the tag in 0x593400; weak.
- 0x93DF90: order track, controller id [verified: pushes in 0x73AA50 and the managed declaration]. That a missing track is made is [verified: 0x5839E0].
- 0x945DA0: argument 2 is textureSet of the managed declaration [verified: 0x777460 pushes the last argument]. "Effect" from docs/45. What the render side does with the message was not read.
- 0x945ED0: the start value of the highest level is 0, so it is never below 0 [verified]. Level and changed footprint are [inferred]. The lists at 0x2C and 0x30 that 0x948090 also uses are not read here [verified].
- 0x949300, 0x9496C0: a colour step below the limit is not stored, so many small steps still add up and go through [verified: compared with the stored colour]. Class word from docs/45 (Lighting, 0x11E8FC0).
- 0x959B20: docs/79 already calls it Transform_SetLocalRotation; the class word here follows the other names of the lane. Limit and flags emulated [verified]. Argument order of 0x936C90 is type, owner, world transform [verified].
- Use [inferred]: stutter 0x959B20 (each turn of an object runs the chain), crash 0x60F120 (guards against a released buffer), placement 0xB081C0 and 0x945ED0. No new EA bug.

## Batch 28-12 part 3, judged
No name or address of the 9 rows is in a name list on master or on any `fn-names` branch known here, the new name of 0xB081C0 included [verified by script, `l28g12c-fix/nmov.py`, 76 refs, 55 files]. The reader agreed on the action of all 9; low confidence on 0x945DA0, medium on 0x93DF90, 0x945ED0, 0x949300 and 0x959B20 (class or purpose not visible in its input). Changed or settled:
- 0xB081C0: Lot_WorldMatrixToLocalPositionAndAngle in place of Placement_MatrixToLotPositionAndAngle. Slot 0x68 of the lot table 0x1065268 (written by the constructor 0xAC19F0) is 0xAB18F0, which returns the float at 0x1A0; Lot_WorldToLocal (0xAB88A0) turns by the same float [verified]. The caller 0xCA6880 carries the tags BlueprintHelper/RealizeBlueprints [verified].
- 0x945DA0: the receiver is the message handler 0xD5F520 of the thumbnail manager. For 0xA499C562 it finds the scene object of the owner, makes the texture (0xD5D910) and calls 0x718A90 with 4 for texture set 2 and with 5 for set 4 [verified: 0xD5F67C to 0xD5F6F1]. The frozen text could be read as if argument 2 went into the new object; it goes into the message [verified: 0x9459A0 returns the address of the pointer in the message].
- 0x945ED0: level holds. 0xB05DF0 adds the result plus 1 to the level of the object, limits it to the top level of the lot (0x180) and walks these levels [verified: 0xB06043 to 0xB06110]. 0x34 is made in 0x948A40 when the tree component (mask 0x11E9290) has more than one SpeedTree (0x95BBE0, also used by World_GetNumSpeedTreesImpl), from the areas of 0x28 and 0x30 [verified]; other writers of 0x34 were not followed.
- 0x93DE70: the class word holds as far as the tag goes: 0x5941C0, 0x594140 and 0x593400 work on the same stream object, and 0x593400 makes its chunks with the tag Services/FrameDatabase/Block [verified]. The word Stream is ours.
- 0x60F120, 0x93DF90, 0x949300, 0x9496C0, 0x959B20 hold as frozen; class words from docs/45, the managed callers and docs/37.
- No new EA bug.

## Possible EA bugs

- 0x55D610, loader of the fixed bone transforms: a failed read is not refused. A vector or bone number that cannot be read keeps old stack values, and a count that cannot be read is an old stack value too, so the loop can run very often [verified: 0x55D646, 0x55D672 to 0x55D6F6]. A damaged file or an old save does not reach it by the paths found: the stream comes from the frame data that the game writes itself in memory (0x6E3620, 0x693780, 0x6934C0, 0x9420E0, then the node slots) [verified: callers of 0x9420E0 and 0x54C5A0; the virtual calls in between only by the tables]. It needs a frame stream that ends early; the writer 0x55D220 only sets a failed byte (0x18) when it gets no new chunk [verified], so perhaps when memory runs out [inferred]. Player effect then: a wrong pose, or a crash from a very long list [inferred, not seen in the game].

- **Undo of a design change on a modular stair railing gives the default design, not the old one** (0xB1A1E0). Static reading only, not tried in the game.
  - For a railing that is in the map 0xB1A1E0 returns the address of a default record on its own stack; the entry found (design at 0x28 of the node) is never read [verified: raw listing 0xB1A23B to 0xB1A251, setter 0xB1A350].
  - The only caller 0xD2B200 copies the 0x30 bytes at once [verified: 0xD2B277 to 0xD2B294], so no crash, and stores them as the old half (at 8) of the undo entry that 0xD2AFD0 makes; the new half is at 0x38 [verified]. Later changes in the same action only replace the new half [verified].
  - Call path: World_DesignModeSwap_Apply (0x786070), 0xA60C60, 0xA60A20, 0xA60500, 0xD2B200 [verified].
  - Undo (slot 0x44, 0xD2AF90 to 0xD2AE20) hands the old half to 0xD2A9D0 and swaps the halves; after the change was applied (byte 0x74, set by 0xD2AC40) that writes it into the railing map through 0xB1A350 [verified]. Cancel (slot 0x4C, 0xD2AFA0) uses the same half [verified].
  - The default keys at 0x11EB8D0 are zero in the exe image, and no write to them was found in the code [verified for the image, a search of plain writes only]. That a zero key shows the look of the catalog is [inferred].
  - The stairs themselves are right: 0xB1A190 returns the entry found [verified].
  - Player effect [inferred]: a railing that already had its own design loses it on undo or cancel of a new change; a railing that still had the default look is not affected. Redo is right. Because the map is written, the lost design would be saved too.
  - Possible fix, not built: return the node plus 0x28 at 0xB1A243.

- **Copy Town in the main menu can delete a save** (0xAB0DE0, 0xAAFC50). Static reading only, not tried in the game. The native part looks only at the disk: a folder at the new path is removed with everything in it (0x4DCC00 with flag 1, up to 10 tries) before the copy starts, with no question [verified: listing]. It does test whether the old path equals the new one (0xAAFC61 to 0x4ED940), but the test is broken: 0x4ED840 passes empty end pointers and 0x4EC520 reads past the end. In an emulation, identical paths gave "different" in 4 of 4 runs [verified]. The menu check (MainMenu.cs:2188) compares the typed text, in lower case, with the captions of its list; a caption is the folder name without `.sims3` (MainMenuModel.cs, GetSaveFileDetails). `.sims3` is added to the typed name only when it is not there (SimIFace GameUtils.cs:325) [verified]. Ways past the check:
  1. Typed name with the ending, for example `Town.sims3`: the text is not equal to the caption `Town`, but the path is the same. The name test 0x4EE030 lets a dot inside a name through, and the box takes 23 characters (StringInputDialog.cs) [verified]. An existing other save is replaced by the copy. When it is the name of the copied save itself, the target, which is also the source, is deleted first (0xAAFD2F, with DeleteFileW and RemoveDirectoryW); 0x4DD030 then finds no source folder and returns false. The save is gone, without a `.backup` and without the recycle bin, and the menu says that the copy failed [verified in the code, not tried in the game]. A ReadOnly or locked file can stop the delete part way.
  2. More than 101 saves: the list stops after 101 (MainMenu.cs:1015), so the others are not compared [verified]. The suggested name (CreateSafeCopyName) uses the same list, so it can be the name of an unlisted save.
  3. Saves of a disabled world: 0xEC38E0 takes the names of 0xAB0C20 out of the list, for the worlds that 0x98F0C0 gives, when byte 0xD5 of the object of 0x984550 is set [verified]. That these are worlds of a pack that is switched off or missing is [inferred] from the tags disabledWorlds and disabledSaveGames.
  - Save As in the game (OptionsModel.cs:1014) cuts the ending off before its check and asks before it deletes, so way 1 does not work there; its list has no limit of 101 in the managed code, but way 3 is missing from it too, so there is no question for such a name [verified]. LiveModeState.cs:194-210 and 238-254 do not cut a typed `.sims3` off before their name check [verified].
  - Save As over such a hidden save replaces the folder (0xAB1363, 0xAB0E80, 0xAAFC50) [verified]. A `.backup` is made only when the old folder holds `<current world>.nhd` (0xAB1338, 0xAB134E) [verified], so usually there is none [inferred].
  - No way in [verified]: `.backup` or `.bad` after `.sims3` (the new path always ends with `.sims3`), a space or dot at the end (`.sims3` comes after it), upper and lower case of plain letters (both sides in lower case), replaced characters (bad ones are refused, none is replaced).
  - 0xAAF770 with filter 0 lists every `*.sims3` by name; damaged saves and saves of another version are not hidden [verified]. Only 0xEC38E0 and the limit of 101 hide saves.
  - Open: lower case under a Turkish system language, where I and i differ.
  - Possible fix, not built. Never refuse inside 0xAAFC50: the save (0xAB0F5D), the load (0xAB0F3A) and the backup (0xAB101C) need its delete.
    - Copy Town: redirect the call at 0xAB0E65 (thiscall with from, to, flag; ret 0xC). When the target exists, or its attributes cannot be read for a reason other than "not found", return 0; the menu then shows its warning that the copy failed (MainMenu.cs:2198).
    - Save As: redirect the call at 0xAB1338, so that the backup is also made when the target exists without that `.nhd`. Test it together with our hooks at 0xAB134E, 0xAB1363 and 0xAAFD8A.
    - EA 1.69 is minus 0x14C0: 0xAAE790, 0xAAF9A5 and 0xAAFE78 [inferred, check the bytes]. The rename 0xEC12E0 was not checked.

- 0xAFC590, collecting the ponds of a lot: confirmed [verified: raw listing 0xAFC85E to 0xAFC884, sizes set at 0xAFCB60].
  - The grid has lot width + 1 by lot depth + 1 points (0x224, 0x228). For a neighbour the z is compared with 0x224 and then 0x228, the x only with 0. The first compare was meant for the x [inferred].
  - On a lot deeper than wide, a neighbour with z above the lot width is never joined, so each such water point becomes a body of its own, with the smallest and largest cell the same [verified].
  - 0xB643C0 copies the cells unchanged, and 0xB63630 makes the rectangle from smallest to largest cell without a margin, so such a body has no area [verified].
  - Player effect: on a lot deeper than wide, the part of a pond that lies beyond the lot width (counted along the depth) has no water in the distant view, or the whole pond when all of it lies there [inferred from the verified code, not seen in the game].
  - The x one past the last column reads the two bit fields up to one row too far [verified]. A write outside needs a stray bit there and an equal height; no crash known [inferred].
- 0xBFD880: refuted, no effect. Flag 1 takes only the low side, and all heights along it are equal, because 0xBF6040 and 0xC02920 fill each line of that side with one value [verified].

- 0x5749F0, insert in the list of weighted entries: when the list is full the new storage is null, and 0x574620 skips only the first element and writes the second to 0x40 [verified: disassembly]. So growing a full list of two or more entries is an access violation. The size looks like 192 entries (0x3000 bytes in the constructor 0x574F50) [inferred]. Player effect: a crash when so many weighted entries meet in one pose; not known to happen [inferred].
- 0x851280 (event 10, byte 0x250) and its opposite 0x850E20 (event 9, byte 0x251), a step of a Sim that leads slaves (count at 0xC8):
  - When the slave set-up 0x849D40 fails, the byte is set although nothing is queued, and the result is false [verified]. 0x849D40 fails for example when a slave has no clip for the step [verified: exit 0x849D7E].
  - The callers do not notice: 0x852700 and 0x852520 drop the result, and 0x852520 is called without a test of its result at 0x853215 and 0x8539AB [verified].
  - The byte is cleared only by the event of the clip that was never queued, by the constructor, by 0x84EA00 (copies a stored state) and at the start of 0x851280 itself [verified for 0x250, writes in 0x848000 to 0x854000]. 0x848590 refuses a new step while it is set, and the end of the route waits for it too (0x852673, 0x8532B2, 0x85364B) [verified].
  - Player effect: the Sim and the slaves stand still in the middle of the step until the route is cancelled [inferred; no check for a watchdog outside this class].
  - When the second clip lookup fails the result is true, nothing is queued and the byte stays 0, so the next update can try again [verified for the byte, the retry is inferred].
- 0x5984E0: without input device 2 the modifier bits are lost too [verified]. No player effect known.
- 0x54CA50: the rotation mix has no sign check [verified], so opposite signs would turn a bone the wrong way [inferred].
- 0x7DED80, saving custom collections:
  - Slot 0x18 is PackedFile_Open (0x4A76E0). When it fails (file locked, read only, disk trouble [inferred]) nothing is written and the dirty byte is still cleared [verified: jump at 0x7DEF03 to 0x7DEF39, clear at 0x7DEF5D]. The results of the write (0x7DE8D0) and of slot 0x1C are not tested either [verified]. The order file has the same path (byte 0x58 at 0x7DF0E5).
  - No retry and no message in this function or its only direct caller 0x7DFC90 (slot 0x14 of vtable 0x101AFE0), which ignores the outcome [verified]. Who calls that slot was not read.
  - Player effect: a new or changed collection is gone after a restart, without a message, unless it is changed again in the same session [inferred].
- 0x7CA320, UTF-16 CSV reader: a line ends at 0xD and at 0xA, an empty line counts as a line, and 0x4F4930 gives 0 for an empty text (exit 0x4F4ED3). So a file with CR LF stops after its first row [verified: disassembly]. No player effect expected: 0x7CB3D0 only takes files with the game's own header (0x7C96A0 writes them), and the row writers 0x7C9AC0 and 0x7CA090 end lines with 0xA only [verified].
- 0x54EEF0, inverse of a bone transform: position is not divided by the scale, while the combine 0x54C8D0 does scale it [verified]. Wrong only for bones with a scale other than 1 [inferred]; no player effect known.

- 0xBFFFA0, roof edge segments: with flag 1 a segment is two grid steps long, but the height of its end is read one step from its start [verified: listing]. No effect [verified for 0x1072C20]: flag 1 takes only the two low sides, where all heights are equal (0xBF50A0). For the two pagoda shapes the height fill was read only in part, so there it is [inferred].
- 0x74CEE0: the route is returned after its slot 0x14 was called [verified], so the caller 0x8180D0 uses it without the lock, if that slot is the unlock [inferred]. Only the debug lines use it; no player effect expected [inferred].
- 0x98AE00: after the hash table at 0x60 is emptied, the code tests its count at 0x6C a second time, which is 0 by then, and so skips the part that empties the tree at 0x80 [verified: 0x98AE9C to 0x98AEA2]. The size of the tree was probably meant [inferred]. No player effect: the only caller 0x990E10 runs the destructor 0x98E300 right after, and that frees the tree [verified].
- 0x8024E0: every call appends an event filter, an equal older one is not looked for [verified]. Whether the vector at 0x130 is emptied elsewhere was not read, so growth is only a question.

- 0x956850, restoring a train (0x856FF0): the stored path number is used only when it is not above the larger of the two route numbers [verified: compare at 0x956BD1 to 0x956BDE]. A route that goes round the end of the ring has higher numbers on its way (0x857030, for example 8 to 1 of 12 passes 9, 10 and 11) [verified], so there the place is dropped and the train starts the route again [inferred]. Only when the behaviours are built again during the ride; how often that happens was not read. Small player effect [inferred].
- 0x8572E0: no test for a missing path (0x128 is 0 when the number is not in the table) before the read at 0x857341 [verified]. Needs a world without that rail path; not known to happen [inferred].

- 0x4D7020, crash handler: when a second thread (or the report itself) crashes while the report is being written, the lock at 0x38 is taken, the report is skipped, and in mode 1 or 2 the process is ended at once [verified: 0x4D7044 to 0x4D70E1 and 0x4D7117]. The game uses mode 2 with exit code -1 [verified: 0x58DC79 to 0x58DC80, 0x4D5ED0]; there the system filter is called first, then the process ends. So the first report or dump can be cut off [inferred].
- 0xBF50A0: with an even number of points across, the two middle rows get one step too much (4 points give 0, 2, 2, 0) [verified: the loop runs to half the count inclusive]. No effect for vtables 0x10727A0 and 0x1072C98: their count is 4 for each unit plus 1, always odd [verified: 0xA45BA0, 0xA45BB0]. For 0x1072C20 it is 2 x the size plus 1 (0xA48766 to 0xA487B3) [verified], so even only for a size that is not whole; whether that happens was not read. Player effect then: a ridge that is one step too high [inferred].
- 0x4F2AA0: the lock is given back before the new library is made, so two threads that ask for the same path at once each add an entry [verified]. When the allocation fails and the flag is set, a null object is used [verified: 0x4F2BAC]. No player effect known.

- 0x93D860, loader of the visual proxy resource: a file that ends early after its entry count is taken as good, with wrong or old values in the rest [verified: the only later exits with false are the key index tests]. Player effect: damaged custom content can give an object a wrong model or bounds instead of being refused [inferred, not seen in the game].
- 0x9383F0, loader of an object resource: the length of a text value (types 0 and 3) is not limited, while the name is limited to 0x100 [verified: 0x938644 to 0x938684]. Only damaged custom content can give a wrong length; the game would then ask for a very large block of memory, player effect a crash or a failed load [inferred, not seen in the game].

- 0xC035C0, heights of a half hipped roof (slot 0x20 of vtable 0x1072B08): it makes a grid twice as wide and takes one half of it. When the byte 0x39 (or 0x3A, for the other direction) is clear, which means that the end of the roof is left of (or before) its start, the half starts one point too far: half the count plus 1, not half the count [verified: 0xC036F4 to 0xC0371F]. The sister function 0xC039D0 (vtable 0x1072BA8) has the same code without the plus 1 [verified: 0xC03A8C to 0xC03AB2]. So the ridge row is left out, and the last row of heights is read from behind the end of the grid (one value for 0x39, a whole row for 0x3A) [verified by calculation: grid 2n - 1, start n, n points; count from 0xA485A0]. Player effect [inferred, not seen in the game]: a half hipped roof drawn in that direction has its ridge one step too low, and its outer edge can get wrong heights. The callers of slot 0x20, and whether the roof tool sorts the two corners first, were not read.

- **A lifeguard who surveys the beach can look the wrong way** (0x66EBF0). Static reading only, not tried in the game.
  - When a nearer shore point is found, the old nearest point becomes the second one, but the second distance (0x1C of the stack) keeps its old value [verified: 0x66ED69 to 0x66EDEA for world points, 0x66EF66 to 0x66EFDD for lot points]. A later point that is farther away than the real second one can then replace it, and the line between the two points is no longer the shore near the place.
  - When the second distance was never set (one point only, or each point nearer than the one before), the direction from the shore point to the place is used, so away from the sea. The side test then turns it around or not by a line that has nothing to do with it; with one point only that line comes from stack values that were never set [verified: 0x66F13E to 0x66F157, 0x66F1CD to 0x66F249].
  - Only user of the flag FacingOcean in the managed code: Terrain.SurveyBeach (Terrain.cs:11132 and 11182, the lifeguard job), which walks the Sim to the place and lets the Sim look in this direction [verified].
  - Player effect [inferred]: on a straight beach nothing, since any two points give the same line; on a curved shore, a bay or a small island the lifeguard can look sideways or inland. No crash, no save data.
  - Possible fix, not built: copy the old nearest distance to the second distance at both places, and use the direction to the shore when there is one point.
- 0x9C1FE0, new keys in preset text: when the last key has no closing quote, the end position is -1, and the rest that is added at the end is the whole text again, starting 2 bytes before its buffer [verified: 0x9C215E, 0x9C25C5 to 0x9C25D7, 0x53EC80, and emulated]. The function still returns true. It needs preset text that is cut off inside a key. The three callers are the outfit save (0x5E6265) and downloaded content (0x9C06F7, 0x9C2C93) [verified]; whether they can get such text was not followed. Player effect [inferred]: none with sound content; a damaged download that is already broken gets a longer broken preset. No endless loop: the next search starts from the start of the key [verified: emulated].

- 0x7CF930, id from the clock: the counter goes up to 0x100, but only its low byte is used. So the 257th id within one step of 10 ms is the same as the first, and 0x7CFC00 compares only with the last id [verified: raw code 0x7CF986 to 0x7CF9D2, 0x7CFC26 to 0x7CFC37; the unit is inferred]. Object ids are safe, 0x939680 tests them against the live objects [verified in docs/370]. The other callers were not read, so no player effect is known.

- 0x66EBF0, facing at the shore: when a nearer point is found, the old nearest one becomes the second, but the second distance at 0x1C of the stack is not set to its distance [verified: raw code 0x66ED6F to 0x66EDED; the lot part 0x66EF71 to 0x66EFE0 from the listing].
  - A later point that is farther away can then replace the second one [verified by reading], so the line between the two is a little off [inferred].
  - When no later point comes, the code takes the way for one point, and its turn around test uses a line that has nothing to do with it. With really only one point that line is read from stack memory that was never set [verified: 0x66F120 to 0x66F157 and 0x66F1E0 to 0x66F24D, listing].
  - Player effect: a Sim or object placed at the shore by the search for a good place (0x7886C0, called by 0xB10AB0 and 0xB470C0) can face the wrong way, up to half a turn [inferred]. Rare, because the nearest point must be the last one visited [inferred].

## Use
Batch 28-11 part 3 [inferred]: animation; crash 0x55D610 (only when memory runs out); routing footprints and lot membership 0x561B00.

Batch 28-11 part 1 [inferred]: save 0x62B2A0 (routing footprints of a lot).

Batch 28-1: save 0x7DED80, 0xB88560. Load 0x94B740, 0x94B490, 0x7CAD40, 0x7CB0F0. Routing 0x953620, 0x953660. Stutter 0xAA5970 (all floor renderers of a level change at once) [inferred].

Batch 28-2 [inferred]: save 0x4DC000, load 0x7D6A60, memory 0x4E4B70 and 0x4E4BC0, routing 0x851280, crash 0x5749F0.

Batch 28-3 [inferred]: script loading 0x76B890, routing 0x75D860, 0x752420, 0x81DD40 and 0x8491E0, animation 0x802150 and 0x848A90, stutter 0x7001E0 (builds an outfit model in the message handler).

Batch 28-4 [inferred]: routing 0x857030 and 0x8572E0 (trains), load 0x98AE00, 0x99BEC0 and 0x9833C0 (custom content), save 0xAD68F0 and 0xAD6950 (lot import), stutter 0x6B3AF0 (cube map levels on the processor) and 0xD5CA50.

Batch 28-5 [inferred]: load 0xB1C6B0 (saved stairs), stutter 0xA63EE0 (builds materials when a design is applied) and 0x6C2480 (each frame, cheap).

Batch 28-6 [inferred]: crash 0x4D7020 (text report and mini dump), load 0x738200 (asset folders and config files), thumbnails 0xD4BB70, 0xD4BCF0 and 0xD4BD40, animation 0x5625B0 (terrain heights for each posed animal).

Batch 28-7 [inferred]: routing 0x6383C0, 0x6387B0, 0x638C20 and 0x639010 (portal variations for animals), load 0x93D860 (custom content), stutter 0x6B3510 and 0x6AD440 (light probes), distant lots 0xA49B40 and 0xAFC590.

Batch 28-8 part 1 [inferred]: stutter 0x6C57B0 (each solved room) and 0x6EDE00 (copy of the picture for an effect), graphics settings 0x60E550, 0x60E650 and 0x6E31E0, load 0x938320.

Batch 28-8 part 2 [inferred]: load 0x9383F0 (object resources), save 0xA56B60 (lot export).

Batch 28-9 part 1 [inferred]: save 0xAB0DE0 (Copy Town), distant or changed floors 0xA7F800, 0xA832C0 and 0xA9F9E0.

Batch 28-9 part 3 [inferred]: routing 0xB5FCF0 (each pond for a straight line check), placement 0xB3C620, 0xB3C660, 0xB3C6D0 and 0xB3C760.

Batch 28-10 part 2 [inferred]: save 0xC64A10 and 0xC64A60 (steps on the main thread), load and stutter 0xC92E20 (whole catalog, also from the online part), lots 0xC7E050, load 0xC71930.

Batch 28-9 part 2 [inferred]: save 0xACBD10 (lot worth in the lot data), houseboats 0xAB4040, distant lots 0xADA570, thumbnails 0xAB6FE0, stutter 0xAEF890.

## For the later merge
- The shared `fn-lanes-new.csv` must get 0x571E30 in place of 0x571E3D (0x571E3D is inside 0x571E30).
- docs/51 entries for this lane are not written yet; they belong to the merge.
- The older name ThumbnailManager_PopFrontRequest (0xD5CB80) looks wrong, because the code adds at the back. It is not renamed in this lane.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane28-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==28' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 28-1, folder `l28g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l28g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l28g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l28g1/prop0.txt > l28g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l28g1/prop0.txt l28g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l28g1/blind/out0.txt`.
7. Check `sha256sum -c l28g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l28g1/approved.txt`, one per line, then run `python addlane.py 28 l28g1`. Run it twice: the second run must change nothing.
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

# Function names, lane 26: handoff (2026-12-24)

Branch `feature/fn-names-lane26-1224`, worktree `.claude/worktrees/fn-names-lane26-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 26 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 115, renderer 66, host 49, script boundary 21. Names go only to `docs/data/fn-names-new-lane26.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

## State
Complete: 299/300 names in the csv, all 12 batches closed (2026-12-25). No reader is open and no batch is left; the merge list below is what the merge needs.
- 0xD651E0 is not a function and is the one row without a name.
- Batch 26-12 and 0xD65090 were added from `l26g12j` (corrected copy, `fix.py` has the changes). `l26g12/prop0.txt` is still the frozen text.
- `python l26g11/w/nn.py ADDR.. LOW-HIGH` prints known names.
- `PYTHONPATH=. python l26g10/w/imm.py HEX..` (run in `game-copy/names2`) finds where a dword value stands in the exe, with the function.
- Tools in `l26g9/w`: `python l26g9/w/rd.py START-END` prints raw instructions with every push, `python l26g9/w/off.py LOW HIGH 0xOFFSET..` finds uses of a field offset, `python l26g9/w/fnv.py HASH..` looks for strings of the exe with that FNV hash.
- To wait for the reader: `node tools/harness/waitfor.ts file PATH --timeout 9m --label X` in the background; sleep loops are refused by a hook.
- The rest of the list: small functions first, and bodies above 40 KB in the blind input go into a file of their own: one reader takes about 150 KB at most (130k tokens).
- Example for a split input: `game-copy/names2/l26g5/split.py` (local). The output of `sq.py` holds our names; `split.py` takes them out before a reader gets the text.
- The blind reader is a `ts3-lean` agent on its default model: a hook refuses a higher model for it.
- Not a function: 0xD651E0. It is the target of the `jne` in the prologue of 0xD651C0 and uses its stack frame [verified: disassembly, checked twice]. It stays out of the csv.
- 0xD65090: settled, see batch 26-12.
- `python cst.py ADDR[:COUNT]..` in `game-copy/names2` prints constants as hex, float and integer.

## Disagreements in 26-1, read again
- 0x617900: the blind reader says smaller value; the compare at 0x617904 picks the larger one, the proposal holds.
- 0x6154B0: the blind reader says only the alpha half is written; 0x614150 gets the block start and 0x6143F0 the block start + 8, so both halves are written.
- 0xD73C50: the blind reader says wide string; 0x4F62C0 is Variant_Assign, the proposal holds.
- 0xD781D0: the list is the one at 0xBD8 of the script host (call at 0xD7CDC6), the same one 0xD7F6F0 appends to. The csv comment is corrected.

## Disagreements in 26-2, read again
All 25 rows agree on the action. The words that stay [inferred] are marked in the csv.
- 0x6AB1B0: the blind reader gives the argument order x1, x2, y1, y2; the code compares argument 1 with 3 and 2 with 4, and the caller 0x6ABF10 passes x1, y1, x2, y2, so the proposal holds.
- 0x69C740, 0x69CAD0: the blind reader says the geometry is queued; 0x79A300 goes on to 0x7A0A70, which binds each shader pass and calls the callback at once, so it draws.

## Disagreements in 26-3, read again
All 25 rows agree on the action. Two comments were corrected after the freeze (`prop0-frozen.txt` holds the frozen text):
- 0xB59730: the kinds it stores are 2 to 7, not 1 to 7 [verified: disassembly].
- 0xB5C7E0: only visited bytes added by the resize are 0; bytes already in the table are not cleared there [verified: disassembly; found by the blind reader].

## Batch 26-4, judged
All 25 rows agree on the action. Four purposes and two names were corrected after the freeze (`prop0-frozen.txt` holds the frozen text):
- 0x943780: 4 is the level and 8 the room [verified: the property keys 0x39FF78D1 and 0x5DBED967 are the FNV-1 hashes of "floorlevel" and "roomid"].
- 0xAA0D00: bit 4 is the snow option [verified: callers 0xAA2330 and 0xAA23B0 pass 0x15C and 0x15D, which the constructor and the two snow updates 0xAA65B0 and 0xAA6650 set; no other writer in 0xA80000 to 0xAF0000]. New name LotLevelRenderer_SetFloorTileSnowFlag.
- 0x7D3830: gives the script object [verified for a route: 0x751210 and 0x74E390]; other types were not read.
- 0x991A90: destructor of a content patch record [verified: 0x9947B0 creates it, tag SIGS/ContentPatchRecord/mFileName]. New name ContentPatchRecord_DeletingDtor.
- 0xAA0D00: the blind reader guessed cutaway; the snow callers settle it.

## Batch 26-5, judged
All 25 rows agree on the action; no row was rejected. `prop0-frozen.txt` holds the frozen text (sha starts with e17b9ee7ecc2). The blind input was split into three readers. Corrected after the freeze:
- 0xBB94A0, 0xBBECE0, 0xBCC480, 0xBE13D0: they build only the rounded ridge of the snow, from the three middle lines of the grid, not the whole layer. The names now end in BuildRidge. The three floats are not read in the two diagonal ones; the two half hipped ones also test 0x39 or 0x3A [verified: both blind readers and disassembly]. Whether the ends are read in full in every one of the eight cases of the half hipped ones was not checked.
- 0xA533A0: not a wall. 0x2C4 of the lot is the curved pool manager (tag Lot/CurvedPoolManager in 0xAC9B10 and 0xA5BA40). New name Lot_FindCurvedPoolBySegment [verified: disassembly].
- 0x991C00: content patch is now [verified]: slot 1 of its vtable goes to 0x994C40, which logs as ContentPatchUpdater::CheckWebForNewContentPatch.
- 0xD71610: the copy is now [verified]: 0x114CA08 leads to 0x4F65B0, which allocates and uses memcpy for type 6.
- 0xA53440: the blind reader guesses a quadratic root; the constants 3, 10 and 0.7854 are those of the ellipse formula, so the proposal holds [verified: constants].
- The names that other lanes give 0xA57AD0 (object on a tile) and 0xB3E5D0 are tentative; 0xA57AD0 works on the curved pool list.

## Batch 26-6, judged
All 25 rows agree on the action; no row was rejected. `prop0-frozen.txt` holds the frozen text (sha starts with abebdb0e2b3f). Mostly the main camera controller (vtable 0x1045CEC, update 0x976FC0). Corrected after the freeze:
- 0x971970: the row table starts at 0x8FC, not 0x8EC [verified: disassembly; found by the blind reader]. 0x8EC is a separate distance field.
- 0x9750C0: -100 means "keep as it is" for 0x9749C0, it is not an angle [verified: 0x9749C0 and 0x975250 compare with the constant at 0x1045C8C].
- 0x4E0870: all 256 entries at 0xFB8558 are sorted primes [verified: read and tested]. The blind reader read 100 hex as 100.
- 0x9728B0, 0x972870: houseboat [verified: 0x73E2D0 is Camera_EnableHouseboatFollow and calls 0x973340; 0x976FC0 passes the id of 0x972870 to 0x973340].
- 0x9727C0: level [verified: 0x18 of the lot component is the level, 0x7FFFFFFF is none; 0x972B70 uses it in place of the lot level at 0x39C].
Fields, counted from the 95 floats that 0x971E30 stores and the order in Sims3.Gameplay.Core/Camera.cs:1523 [verified]: 0x8DC kMainVelTransScale, 0x8E0 kMainVelZoomScale, 0x8F4 kMainTargetHeight, 0x8F8 kMainMinPosHeight, 0x960 kMainLerpFromSkyDuration, 0x90C to 0x93C the four zooms, next to them pitch, highest and lowest angle; 0x990 kMainMinZoomStopDistance, 0x994 kMainMaxZoomStopDistance, 0x99C kMainTargetToPositionHeightRatioTerrain, 0x9A0 the same for a lot. 0x8E8 is zoom 4 (map view), 0x8EC zoom 3.
Still [inferred]: loading ahead in 0x962340.

## Batch 26-7, judged
All 25 rows are in; one blind reader (Sonnet) agrees on the action of 24, and its hint on 0x97D530 showed a wrong argument order in ours. `prop0-frozen.txt` holds the frozen text (sha starts with ba120b74b9ba). Three cameras: main (0x975250 to 0x97A290), target camera (vtable 0x1045D70, 0x97AE20 to 0x97B7D0), video camera (vtable 0x1045EF0, 0x97C150 to 0x97EBB0). Corrected after the freeze:
- 0x97D530: the order is position, target, zoom, roll, time, not time, roll, zoom; 0x700 is the default time [verified: lerp slot 0x38 is 0x9640C0, which stores the two zooms at 0xB4 and 0xB8 and the time at 0x74; the caller 0x9811A0 passes -1 as time]. The blind reader also puts the time last.
- 0x975250: 0x8C0 becomes 2 with force, not without [verified: branch at 0x975380; found by the blind reader].
- 0x97AE20, 0x97AE90: slot 0x60 is 0x967FA0 in the base class, which only gives back the height of the point. The object that the glue 0x96E280 makes has vtable 0x1045238 (tag Misc/Camera/TargetCamera); there slot 0x60 is 0x96C410, the terrain height when 0x680 is set [verified: disassembly].
- 0x97B0C0: returns the angle used; the axis is view direction x up, a positive angle looks up; no lower limit [verified: disassembly].
- 0x97AF30: the added zoom is always subtracted from the x of the rotation vector, for both signs [verified: disassembly]. That it tilts the camera while zooming stays [inferred]; who sets 0x615 was not searched.
- 0x97D7B0: returns early when 0x14 and force are 0 and no lerp runs [verified: disassembly].
- 0x97EBB0: 0x630 is read by 0x97C7E0, which adds it to the position of the object at 0x6C8 [verified: disassembly].
The other points of the last handoff hold:
- 0x973670 answers false only when the point is farther outside the lot than the limit; distance is then negative and the direction points to the lot, so 0x975570 moves the point towards the lot [verified: disassembly].
- Bool order of 0x9759F0: drop pitch override, stop follow, force short lerp, adjust target [verified: body, 0x73D950 and 0x9811A0].

## Batch 26-8, judged
All 25 rows agree on the action; no row was rejected. One blind reader (Sonnet); it marks 0xC19940 low, that body was read again in full. `prop0-frozen.txt` holds the frozen text (sha starts with d1636b65926e). Corrected after the freeze:
- 0x9C4980: 0xD61C90 is the constructor of the thumbnail export notifier (tag Scratch/DownloadContent/ThumbnailExportNotifier/keys). It hands the record to 0xD61B20, which takes one 16-byte key and one dword of the vector per step and calls 0xD61920, which builds the key with 0x5E7480 [verified: disassembly]. New name ThumbnailExportRequest_ctor. The two dwords are 3 and -1 in 0x9CC040, 3 and a local value in 0x9C52E0.
- 0x810EC0: the second argument is the world: 0x8125D0 passes the same pointer to 0xC6BAB0, which tests a point against 0xB4 to 0xC0 [verified: disassembly]. New name Polygon_ClipToWorldBounds; the margin is 0.2.
- 0x9C0910: vtable 0x104F1BC belongs to two static handlers, set up in 0xF8ADB0 (0x15 and -1) and 0xF8ADF0 (0xB and 0xA); 0x9C0A40 passes 0x10 as dword A and 0xC as dword B [verified: disassembly]. What the two versions stand for stays open.
- 0xC19940: rises 0.75, starts 0.05 above the position, strip 0.35, panel 1.5, limit 0.5 [verified: constants]. Byte 0x70 belongs to the side of the cross product direction x up, 0x71 to the other side [verified: disassembly].
- 0xB72A40: works in the x and y lanes [verified: disassembly; found by the blind reader]. That the road data has z as height is [inferred].
Still open: who sets kind 3 at 0x24 and the float at 0xC (0xC47A60), and the meaning of byte 0xB0 (0xB72A40).

## Batch 26-9, judged
All 25 rows are in; no row was rejected. One blind reader; it agrees on the action of 24 and guesses "abort" for 0x6CE970, where the code holds ours. `prop0-frozen.txt` holds the frozen text (sha starts with e13e149e1e8c), `fix.py` the corrections after the freeze:
- 0x6D87A0, 0x6D9B20: the record is one entry of a material set, not a vertex element: 0x6D9EA0 fills it with a resource key, a material pointer at 0x10 and a state name hash at 0x14, next to the strings materialSetTest1 to 3 [verified: disassembly]. New names MaterialSetEntryVec_UninitializedFillN and MaterialSetEntryVec_EraseRange.
- 0x6E12A0: depth is now [verified]: both calls pass ids that 0x6E1C70 has just made with format 0x8D; 0x617BB0 gives that format the flag 0x10, the same flag that 0x617A70 sets for the D3D usage of a depth surface. It stores the render target object, not a texture.
- 0x6CE970: 0x5FE280 passes a load handle to slot 0x40 of the object at 0x11D3C84; 0x6D9EA0 starts a load with slot 0x34, calls slot 0x40 and uses the handle right after [verified: disassembly]. So slot 0x40 ends the wait for the load [inferred: slot body not read].
- 0x688800: three of the four callers of 0x6888A0 (0x9EB420, 0xAEA440, 0xB3C0D0) pass 0 for both extra values; that they are a reference count flag and a priority stays [inferred].
- 0x6AF9B0: the key is always a hash of the section name; ModelHash only picks which hash [verified: disassembly; the blind reader's wording led to it].
- 0x6AF880: the blind reader says the flag is cleared only when something was removed; the jump at 0x6AF8F2 goes to the clear, so it is always cleared [verified: disassembly].
- 0x6ACB10: who reads byte 0xDC is still open; 0x6AFF6F only sets it to 0 at the start.

## Batch 26-10, judged
All 25 rows are in; no row was rejected. One blind reader; it agrees on the action of 24, and its mask list for 0x7088B0 showed an error in ours. It guesses other class names (message handlers for 0x6E1310 and 0x6E1390, walls for the fences, light for the wind); the tags and callers hold ours. `prop0-frozen.txt` holds the frozen text (sha starts with f44175748b90), `fix.py` the corrections after the freeze:
- 0x7088B0: 37 style entries, not 25; the type masks are single bits, combinations such as 0x90 and 0xA0, or 0x100 [verified: the 37 calls of 0x706B20 and the last push before each].
- 0x7C25C0: the first argument is elapsed time, the second the wind strength to the power BranchExponent or LeafExponent. The four curves are BranchOscillationX, BranchOscillationY, LeafRocking and LeafRustling [verified: 0x7C2FA0 and the parameter names in 0x7C3EF0].
- 0xA6BF60: 0xA69790 gives the world position of the first end and the unit direction to the second end with height 0 [verified: read in full].
- 0xA6C1F0: 0xA69AB0 gives the world position of the corner and the x axis of the lot [verified: read in full]. Both helpers add 0.1875 to the height when their flag is set and the floor tile test (0xA9E980, 0xA9EA10) says yes [verified].
- 0xA69DA0, 0xA69E10: both extra values reach the method after the item pointer; the caller 0xA6EA00 passes 0 for both [verified: bodies and caller]. The bodies of 0xA6DBA0 and 0xA6DD10 were not read.

## Batch 26-11, judged
All 25 rows are in; no row was rejected. One blind reader. `prop0-frozen.txt` holds the frozen text (sha starts with a243bf8b1654), `fix.py` the corrections after the freeze:
- 0xAFEEF0: ours was wrong. Type 0 gives true when the world is not Egypt, false in Egypt [verified: branch at 0xAFEF11; found by the blind reader]. 0xC79BB0 calls it for flag 0x800 and 0xAFEF30 for 0x1000 [verified: disassembly]. These are LocatorMustBeOnGrass and LocatorMustBeOnGrassDirtOrSand in Sims3.SimIFace/FindGoodLocationBooleans.cs:20 and 21, and the types match Sims3.SimIFace/TerrainTypes.cs [verified: values; that the flag word is this enum is inferred from the match]. New names SurfaceType_IsGrass and SurfaceType_IsGrassDirtOrSand.
- 0xAF6BD0, 0xAF6CE0: 0xC65030 makes the object with the tag Terrain/InitCommon-LotTerrain and keeps it at 0x8C of the world [verified: disassembly]. New names LotTerrainGeometry_Shutdown and LotTerrainGeometry_Init; the word geometry stays [inferred].
- 0xADF430: 0xADFB40 sums width x height of all requests as the area and divides both sides by the scale for the render target [verified: disassembly]. The blind reader has width and height swapped; the code doubles the height only when it is smaller.
- 0xAC67D0: the blind reader swaps the two style tests and takes the flags for an output; the jump at 0xAC6859 goes to 0xC5C470 for a level below 0, and 0xAC3720 reads the last two arguments as bytes and picks one per tile with 0xAF9530 [verified: disassembly]. Meaning of the style bits still open.
- 0xA7E070: the blind reader guesses a texture; 0x61A9B0 is the cached vertex format service, so the proposal holds.
- 0xA7E1B0: 0x6A7400 looks the id up in the map at 0x230 and binds textures to the samplers; 0x6ACD60 is the default without an entry [verified: disassembly]. That the id is a room stays [inferred].
- 0xA89490: the caller 0xAF7130 was read; the class of the object at 0x214 is still open. 0xAFEE90: meaning of 0xE0 still open.

## Batch 26-12, judged
All 25 rows are in; no row was rejected. One blind reader; it agrees on the action of 24, and its text for 0xB4CDA0 showed that ours had the test the wrong way round. The frozen text is `l26g12/prop0.txt` (sha starts with 0879b087f2b2), the corrected one `l26g12j/prop0.txt`:
- 0xB4CDA0: ours was wrong. A wall counts only when the class of both sides shares a bit with the argument; it does not leave that class out [verified: the two tests at 0xB4CE46 and 0xB4CE62 skip on zero]. Class 1 is a tile whose room is in the list at 0x120 of the wall manager, 2 any other tile, 3 no lot or a lot with 3 at 0x410 [verified: 0xAD23A0, 0xAD21A0, 0xAD2150]. New name WallManager_SumWallValueInRoomClass. What the room list stands for was not read.
- 0xB4CC40, 0xB4CDA0: 0x58 is the price [verified: 0xB036E0 reads the same field of an object record, and 0xACBD10 and 0xACBD60 give the sums to World_GetLotWorth and World_GetUnfurnishedLotWorth].
- 0xC233E0: not a texture. 0x5C is the vector with the tag Terrain/BlendMap/UpdateCallbacks; 0xC23450 adds to it [verified: constructor 0xC226E0 and both bodies]. New name BlendMap_RemoveUpdateCallback.
- 0xC09F10: the object at 0x2D8 of the lot is the rug manager, tag Lot/RugManager [verified: 0xAC9B10 and 0xACA060 make it, 0xAC5E30 saves it with 0xC0A340]. Not the deck foundation layer. The name stays.
- 0xB4D2A0: 0xB4D150 takes the post out and adds it again when 0xB4C6F0 gives another style or model for the position [verified: disassembly].
- 0xB4DD60: 0xC99B20 gives the id of the first preset, or -1 without one; 0xA63EE0 looks up its index and builds the keys from it [verified: disassembly, the end of 0xA63EE0 not read]. The proposal holds.
- 0xB08940: the limit is 0.1875 [verified: constant at 0x106A6B4]. The class of the component from 0x749660 and that the float at 0x24 is a height stay [inferred].
- 0xB088C0: the bits hold [verified: disassembly]; what they stand for in the catalog is still open.
- 0xD65090: remove, not replace. Slot 0x38 of the resource system is 0x733E40, which goes to slot 0x40 of the database (0x4A85A0, delete record, for a package); then the entry of the resource cache is looked up (0x7324E0) and taken out (0x732A00 with 0) [verified: disassembly]. Its row from batch 26-1 is now in the csv.

## Merge list
- Names: `docs/data/fn-names-new-lane26.csv`, 299 rows. The merge checks for double names with the lanes that are not in this worktree, and runs the steps listed under "Do not run".
- No name: 0xD651E0 (not a function, a jump target inside 0xD651C0).
- Names in other lists to correct:
  - 0xA57AD0 (object on a tile): it works on the curved pool list. Tentative, a new name was not proven here.
  - 0xD65530 (named after the string mall): it removes the old lot weather resource and has 0xD651C0 write the new one [inferred: 0xD651C0 read in part].
  - 0xB3E5D0: tentative, not checked.
- Open points in rows that are in the csv: meaning of the catalog bits (0xB088C0), component class (0xB08940), room list at 0x120 (0xB4CDA0), and the points marked "still open" in the batches above.
- Open row for a bug check: 0x7C2FA0 (tree wind at the clock wrap).
- Rows whose comment still has an [inferred] part (27): 0x57A770, 0x57C8D0, 0x688800, 0x6888A0, 0x6A0890, 0x6CBDE0, 0x6CBEA0, 0x6CE970, 0x706B20, 0x7088B0, 0x7F37F0, 0x7F6BC0, 0x962340, 0x9759F0, 0x97AF30, 0xA44830, 0xA4D6B0, 0xA7E1B0, 0xA82B10, 0xA89490, 0xAF6BD0, 0xAF6CE0, 0xB088C0, 0xB08940, 0xB4CDA0, 0xD45350, 0xD65090.
- EA bug candidates, strongest first; all others are below under "Possible EA bugs":
  - 0xD707A0: endless call to itself, stack overflow [verified: code; whether a running game gets there is not shown].
  - 0x992530: endless copy loop when a part file is short; content patch download hangs [verified: code; player case not shown].
  - 0x69BCF0, 0x69C390: wrong cell range of light occluders, missing shadow [verified: code; player effect inferred].
  - 0xB9F240: wrong normal on part of the rounded snow ridge of half hipped roofs [verified: code; player effect inferred].
  - 0x7C2FA0: wind gusts stuck or trees bent wrongly for a while after the clock wrap [verified: no reset at the wrap; player effect inferred].
  - 0xB5C7E0: read behind the last trapezoid when none passes the test [verified: code; no case shown].
  - 0xB0FB60: outline of one point is read past its end [verified: code; no case shown].

## Possible EA bugs
- Batch 26-12 (new, not chased):
  - 0xB0FB60: a list of one point is not guarded; the last step reads the point after the first one [verified: no count test in the body, only the empty list is tested]. No case shown; a ceiling outline has at least three points [inferred].
- Batch 26-11, settled:
  - 0xA8D4F0: refuted for normal data. The callers 0xD26040 and 0xD26290 do not test the level and add 1 when bit 5 of the object flags at 0x2C is set, but 0xAC5C90 makes one realm more than the lot has levels, and 0xABDF30 grows and shrinks the deque with the level range [verified: disassembly]. So the top level + 1 is inside. 0xB51290 takes the level from the key of a wall edge, also without a test [verified]. Only an object or edge with a level outside its lot would read outside [inferred; no case shown].
  - 0xA7DFF0: refuted. The loops of the only caller 0xA7F310 run x and y from 0 to 0x3F with side 0x40, so there is always at least one sample [verified: disassembly].
  - 0x7C2FA0 (tree wind, batch 26-10): still open, not looked at. Needed: unit of the clock 0x11D2AB0 and a reset on load.
  - 0xA7E0F0, 0xADF5B0 (new, blind reader): no null test after an allocation; only when memory is out [inferred: blind reader only].
- Batch 26-10:
  - 0xA6D040: refuted for a normal call, one gap left. The level is not tested here, in 0xA6D980 or in 0xAA5270 [verified: disassembly], but the poster 0xA94AB0 drops a level outside the lot (0x17C to 0x180) before it posts 0x114765F7, and the fence deque is made from the levels of the lot renderer (0xA71460) and resized with them (0xAE7A60 calls 0xA71270) [verified: disassembly]. Only a floor message that is handled after its level was removed could still read outside the deque [inferred: delivery order not read]. The second poster, 0xA97940, was not read for a guard.
  - 0x7C25C0: refuted as endless growth. The tree clock 0x11D2AB0 wraps at 50000 and 0x7C2FA0 uses the difference to the last value [verified: disassembly], so at the wrap the phase drops by about what it had gained [inferred: exact only at constant strength]. Before that it grows by frequency x time; the frequencies come from a wind resource that was not read. No other write to the phase was searched.
  - 0x7C2FA0 (new, not in our list): at the wrap of the tree clock the elapsed time is about -50000 for one frame and the next gust time at 0xBC keeps its old value [verified: disassembly]. So a running gust could stay on, or gusts could stop, until the clock passes the old value, and a direction change still in progress could overshoot and bend the trees wrongly for a while [inferred]. The unit of the clock was not read; in seconds the wrap comes after about 14 hours.
  - 0xA6BF60 (new, blind reader): neither search result is tested. The only caller 0xA6D040 has tested the first one; the second, in the instance map, is not tested, where 0xA6C1F0 does test it [verified: disassembly]. No case shown.
  - 0x7F3830 (new, blind reader): no null test, where 0x7F37F0 has one [verified: disassembly]. No case shown.
- Batch 26-9:
  - 0x6E0F00: settled in part. The only caller is 0x6F8EB0 (call at 0x6F8F9D). It does check: on answer 2 it returns without drawing, so no vertices are drawn from the failed lock [verified: disassembly]. But it keeps the token at 0x334 of its object; the token is cleared only when the object changes (writes at 0x6F80A8, 0x6F8141, 0x6F8753 and others) or when more than one block is drawn [verified: writes between 0x6F7000 and 0x6FB000]. If another object then fills that place, the next draw of the first one gets answer 1 and draws foreign vertices [inferred from the verified order]. Player effect: at most wrong instanced quads for a short time after a failed D3D lock; no case shown.
  - 0x57C8D0 (new, blind reader): when the resource record has no data the pointer is 0 and the version is still read at 4 [verified: disassembly]; no case shown.
  - 0x6AF7C0 (new, blind reader): when the allocation fails a null proxy is appended and returned [inferred: blind reader only]; only when memory is out.
  - 0x6AF880: the update queue is cleaned by the probe flag at 0x2C94 before the flag of the removed proxy is cleared, so its own element stays in the queue until the next removal [verified: order in the disassembly]. The elements hold counted pointers (0x6AF480 releases them), so no stale pointer; effect not shown.
  - 0x57C8D0: the float count at 0x38 of a track mask is not checked against the record size [verified: no check in the body]. Only a damaged or badly made file could read past the end [inferred].
- Batch 26-8, settled:
  - 0x62C070, 0x62C0D0: a cost of 2^31 or more, or NaN, does land in bucket 0 [verified: disassembly], but both searches (0x63E340, 0x63EC40) drop every edge with a cost of 1e6 or more, so a sum of 2^31 needs more than 2100 edges near that limit: refuted for practical use [inferred from the verified filter]. A NaN edge cost passes that filter [verified: the compare skips only on above or equal]; whether 0x634500 can give NaN was not read, so that part stays open.
  - 0xB72790, 0xB72920: refuted. 0xB80E40 puts a null pointer first in the list and reserves count + 1, so index 0 is the placeholder for no connection [verified: disassembly].
  - 0xC47F90: refuted as a player bug. There is no guard here or in the caller 0xC48560, but the division gives infinity or NaN, and the sign bit clamp turns both into the upper limit of the rectangle, so the stored values stay finite [verified: disassembly; sign of the default NaN by the x86 rules]. A wall of size 0 shows nothing. What the wall camera in 0xC48560 does with length 0 was not checked.
  - 0xC18AC0: no guard for a vertical direction [verified: disassembly]; a stair always has a horizontal direction [inferred], so no effect expected.
  - 0x97EEA0 (new, blind reader): asin without a clamp, so a direction with y just above 1 gives NaN [verified: no clamp in the body]; no case shown.
  - 0x97F0D0 (new, blind reader): a matrix row that points straight up or down has length 0 after y is cleared, and is not guarded [verified: disassembly]; for a camera without roll only row 2 can do that, when it looks exactly straight down [inferred]; no case shown.
- Batch 26-7: none shown. The blind reader suspects three: 0x975720 frees a record that is set twice (ruled out: its only caller 0x73E6E0 passes a new record each time [inferred: read in part]); 0x97EBB0 keeps the old object when there is no object service, and uses offset 0 when the bone is missing, so the photo camera would sit at the origin of the Sim [verified: disassembly; no case shown]; 0x97B0C0 has no lower limit, so the target camera could turn past straight down [verified: no limit in the body; effect inferred, the caller 0x97B8A0 was not read for a limit].
- 0x974630 (new, batch 26-6): when position and target are the same point the direction has length 0 and the reciprocal root is not guarded, so the new position becomes NaN [inferred: blind reader and listing; whether the camera can get there is not shown].
- 0x972510 (batch 26-6): input is summed and thrown away, the answer is always true [verified: disassembly]. No player effect shown; who reads the camera flag at 0x6FD was not checked.
- 0xB9F240 (new, batch 26-5): with the last argument 0, the second triangle of each cell gets the stream 1 index of the same corner twice (pushes just before the call at about 0xB9F671), where the other branch uses three different ones [verified: disassembly; found by the blind reader]. Used for the rounded ridge of the snow on half hipped roofs when the byte at 0x38 of the roof is clear. One corner of each such triangle takes the wrong normal, so slightly wrong shading [inferred].
- 0xA73820 (batch 26-5): the blind reader expects an endless loop for 0 steps or 0 curves [inferred: not read again]. Its other suspicion, an old pointer after the vector grows, does not hold for the second vector: the pointer is loaded again at 0xA739DF [verified: disassembly].
- 0x4DA5B0 (batch 26-5): with an empty start path the length of the start path becomes 1, so one real character is cut from each path [inferred: blind reader only].
- 0xBB94A0, 0xBBECE0 (new, batch 26-5): when a side of the roof grid is below 2, the profile loop is skipped but the sampling loop still runs over the empty lists (out of bounds read) [inferred: both blind readers; not read again]. Whether a roof grid can be that small is not shown. 0xBCC480 and 0xBE13D0 may pass empty lists to 0xB9F240 in the same way [inferred].
- 0xD707A0: calls itself with the same string when the name does not begin with "Sims" and 0x984550 returns an object [verified: disassembly and bytes, call at 0xD707C5]. Nothing changes between the calls, so it ends in a stack overflow. Its only outside caller is 0xD7F6F0, reached from 0xD80B80 and 0xD80BA0 [verified]. 0x984550 returns the dword at 0x2C of the object at 0x11E94F8 - 0x30, null when that pointer is not set [verified]. Still open: when it is set in a running game, and which names 0xD80B80 and 0xD80BA0 pass.
- 0x992530: when a read from a part file returns 0 before the expected length is reached, the copy loop at 0x992791 never ends, because the rest is lowered by 0 [verified: disassembly; the blind reader found the same]. The only caller is 0x9943A0 (call at 0x99449C) [verified]. Still open: whether that caller or the reader rules it out. Content patch download only [inferred: rare].
- 0x69BCF0 (new): the cell range of a Lighting/3DRectOccluder adds the axes at 0xA0 and 0xB0 without the sizes at 0xC0 and 0xC4. 0x69AD80 stores these axes with length 1, and 0x69C740 and 0x69B1D0 do multiply by the sizes [verified: disassembly]. An occluder longer than 1 unit gets a range that is too small, so cells at its far end can miss its shadow [inferred: the caller of slot 0x1C was not found; candidate 0x6ACF23 not checked].
- 0x69C390 (new): the helper axis is chosen only when one component of the normal is strictly the largest by absolute value. On a tie, for example a normal at exactly 45 degrees, both axes become the normal itself (0x69C51A), so the cell range of the round occluder is wrong [verified: disassembly; the blind reader found the same]. Whether a lot has a round occluder with such a normal is not shown [inferred: rare; lighting only].
- 0x69CAD0: the blind reader expects invalid vertices when the centre is zero or parallel to the helper vector. Not checked.
- 0xB5C7E0 (new, batch 26-3): when no trapezoid passes the test, the search index ends behind the last one, and the code reads the neighbours at 0x18 and 0x20 there and may pass that index to 0xB59730 [verified: disassembly]. Whether a polygon can get there (for example one without area) is not shown [inferred]. The blind reader found the same. It also asks about old visited bytes at 0x80 when the object is used again; the only caller is 0xB5CF10 (call at 0xB5D20B), and whether it makes a new object each time was not checked.
- 0xEC2490 (new, batch 26-4): when the message pool gives no memory it still posts a null message [verified: disassembly; the blind reader found the same]. Whether the script message server accepts null is still not checked (planned for 2026-12-25, not done) [inferred: only when memory is out].

## Use
- 0x992530, 0x992940, 0x993970, 0x993BF0: online content patch, not save or load as the area column says. 0xD707A0, 0xD7F6F0: script proxies (load, crash). 0x6154B0, 0x6165A0: thumbnails, lot textures, weather texture (save). Batch 26-2: lightmaps (0x69B730 to 0x6AB280), shader binding cache and CAS texture compositor (0x6CB660 to 0x6CBEA0). Batch 26-3: polygon triangulation for floors, ceilings and snow edges (0xB59730 to 0xB5CC90), current lot of the renderer (0xAE38F0, 0xAE3930), column LOD (0xA51D40 to 0xA52030). Batch 26-4: object table of save and world files (0x7D37F0 to 0x7D47B0), route planner set-up while saving (0x82A810), routing polygon sets (0x62BA20, 0x62BAD0), wake-up of a script task after a rendered frame (0xEC2490), load timing (0x727470). Batch 26-8: portal path search (0x62C070, 0x62C0D0), routing footprints (0x810EC0), loading of the road network (0xB72790 to 0xB72920), low detail stairs and walls (0xC18AC0 to 0xC4A6E0), Sim export and downloaded presets (0x9C0910, 0x9C4980).

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane26-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==26' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 26-1, folder `l26g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l26g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l26g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l26g1/prop0.txt > l26g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l26g1/prop0.txt l26g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l26g1/blind/out0.txt`.
7. Check `sha256sum -c l26g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l26g1/approved.txt`, one per line, then run `python addlane.py 26 l26g1`. Run it twice: the second run must change nothing.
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

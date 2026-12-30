# Function names, lane 24: handoff (2026-12-24)

Branch `feature/fn-names-lane24-1224`, worktree `.claude/worktrees/fn-names-lane24-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 24 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: world 202, renderer 51, resource loading 10, save/load 10. Names go only to `docs/data/fn-names-new-lane24.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

## State
| Batch | Functions | State |
|---|---|---|
| 24-1 | 25 | closed: 25 in the csv |
| 24-2 | 25 | closed: 25 in the csv (0xC0C690 settled on 2026-12-25) |
| 24-3 | 25 | closed: 25 in the csv |
| 24-4 | 25 | closed: 25 in the csv |
| 24-5 | 25 | closed: 25 in the csv |
| 24-6 | 25 | closed: 25 in the csv |
| 24-7 | 25 | closed: 25 in the csv |
| 24-8 | 25 | closed: 25 in the csv |
| 24-9 | 25 | closed: 25 in the csv |
| 24-10 | 25 | closed: 25 in the csv |
| 24-11 | 25 | closed: 24 in the csv, 0x982560 is not a function |
| 24-12 | 25 | closed: 25 in the csv |

Total: 299 of 300 in the csv. The lane is finished (2026-12-25): 0x982560 of batch 24-11 is not a function and gets no row.

**Next step:** only the merge, see "For the merge step".

Read the listings in slices: a listing of 27 KB costs about 20k tokens, and its callers and callees cost about as much again. Ask for parts of a caller (`python b30/sq.py ADDR | grep -oE ".{0,200}call TARGET.{0,200}"`), not for whole callers: that was enough for batch 24-6.

## Batch 24-1 (folder `l24g1`), closed
- 24 readings agree on the action.
- 0x7D8690: the first blind reader said it writes the four values, without the callee 0x4DD700 in its input. A second one, with that callee, reads it as the proposal does. The first answer is in `l24g1/blind/out0-first.txt`.
- The blind reader had low confidence for 0x7D93A0; the action is the same.
- Use: save: 0x7D4BF0 to 0x7D59D0 (property blocks), 0x7D85E0 to 0x7D9240. Stutter: 0x79FA70, 0x79FAF0, 0x79FB20 (choice of a shader variant).

## Batch 24-2 (folder `l24g2`), closed
- 24 readings agree on the action. For 0xB60E90 the blind reader said four quadrants; the body gives one corner pair and the centre to each of the four calls, so four triangles is right [verified: disassembly].
- 0xC0C690 (1115 instructions), settled on 2026-12-25. The first blind reader had low confidence and did not see the purpose. The function was then run alone in an emulator with made-up inputs (`l24g12/emu.py`), and a second blind reader got the listing, the helper 0xC0BF00 and the raw numbers of three runs: high confidence, same action and same purpose. Its formulas fit all three runs [verified: disassembly and emulation]. Our text was made more exact after that answer (our own reading of the runs already gave the same rays, middle point, lengths and ratio); the frozen text is in `prop0-frozen.txt`, the first answer in `blind/out0-first.txt`; `prop0.sha` belongs to the frozen file.
  - The ray goes from the eye along (Lx, -Ly, Lz), the light direction mirrored at the sea. The angle 0.3 * (first value at 0x1E0) is worked out only once (guard bit at 0x11EC63C), so a later change of that value has no effect here. For a light below the horizon 0xC0BF00 uses a point 4000 away.
- The blind reader also had low confidence for 0xB60E30 and 0xC0E250; the action is the same.
- 0xB5E500: that the first argument is unused comes from the listing only; the caller was not checked.
- Use: save: 0xB5E500, 0xB62CB0. Load: 0xC0DC60, 0xC0EDB0. Stutter: 0xB62E30 (visits every water cell when a pond is made), 0xC0E670 (terrain change), 0xC0B5F0 and 0xC0C690 (every frame).

## Batch 24-3 (folder `l24g3`), closed
- 25 readings agree on the action. The blind reader had low confidence for 0xB036E0, 0xB2A080, 0xBECD30, 0xC1BF80 and 0xC1C000; the bodies of the first four were read again and the action holds.
- 0xB3F9A0: the blind reader said a third vector is set to zero. The body writes the position at 0x10 of the output and then writes zero over it, as the proposal says [verified: disassembly].
- 0xC1BF80: 0xC1C080 copies three keys from 0x18 of the same entry, so the key at 0x38 is the third of those [verified: disassembly].
- 0xB3F9A0 (389 instructions) and 0xB2A080: read for inputs, outputs and calls, not every vector step.
- 0xB036E0: that the number is a price comes only from the callers, which add it to a total.
- 0xB04190, 0xB041F0: what the ids and the kinds 3 to 6 stand for is not known.
- Use [inferred]: stutter: 0xBECD30 (all roofs of a lot at once), 0xBEC980 (one roof per call), 0xBEFBC0 (all stored roof messages at once).

## Batch 24-4 (folder `l24g4`), closed
- Two groups: foundations on stilts (0xC1C080 to 0xC1F390) and the tile spans of a room (0xC328B0 to 0xC33260). 25 readings agree on the action; the blind reader had medium confidence for 0xC1E4D0.
- Three rows were made more exact after the blind reading (the frozen text is in `prop0-frozen.txt`):
  - 0xC1E4D0: floats 3 and 4 are a second point (x, z, level 0), the place on the lot; 0xC1CBA0 turns it into a world position with 0xADD6A0. Float 5 is an angle: it goes to 0x10 of the stilt and to 0x20 of the change, and the renderer (0xC211C0) gives it to 0xAFD7C0, which takes its sine and cosine. The return value is that of 0xC1CCF0 on the update path, so it is not always true [verified: disassembly].
  - 0xC1D400: 0xAD04C0 looks up the tile at the point and the tiles its iterator gives around it, and says yes when the floor pattern of one has the kind 7, 8 or 9 in the catalogue (0xAFFCF0). That this means a deck foundation is a guess from the callers of 0xAFFCF0 [inferred].
  - 0xC1C0D0: the 64 bits are an object id: 0x77D770 stores them as the picked id with kind 2 and then calls ObjectService_FindById with them [verified: disassembly].
- 0xC32C70, 0xC32CE0: the blind reader took the two arguments of 0xC32C70 the other way round. Both calls in 0xC33330 push the row first and the span last, so (span, row) is right for both [verified: disassembly].
- Use [inferred]: load: 0xC1D400, 0xC1F390. Stutter: 0xC1C960 (visits every stilt of the lot), 0xC32B50 (visits every span of a room, only after a change).

## Batch 24-5 (folder `l24g5`), closed
- 0xC33330 and 0xC334F0 belong to the tile spans of a room; the other 23 are the light of a lot (LightingSolver) and its shadows indoors.
- 25 readings agree on the action after five corrections (the frozen text is in `prop0-frozen.txt`; `prop0.sha` belongs to that file now). The blind reader had no low confidence.
- Two errors of ours, found by the blind reader and confirmed in the body [verified: disassembly]:
  - 0x697F50: the texture coordinate is (centre + size / 2 - position) / size; the proposal had the sign the other way round.
  - 0x6A79E0: a room that is already in the table is not replaced; the entry stays as it is. The name is now AddRoom.
- Three corrections made before its answer was read [verified: disassembly]:
  - 0x698060: the picture is a shadow. World init (0xC65030) allocates the object under 'Terrain/InitCommon-InteriorShadows', calls its constructor 0x698F00 (vtable 0xFF2E70), and slot 18 of that table is 0x6986D0, the only caller. The shared list calls 0x6986D0 Renderer_BuildDrawBatches; a name with InteriorShadows would be more exact (not our list).
  - 0x6A4480: "Spill" is dropped. The argument is the room from 0x6A6550 (caller 0x6A6D10), and the number at 0x100 of the room picks the slot. New name: LightingSolver_SetCurrentRoom.
  - 0x6A2800: the last tile taken away gives the point, 1.5 above the height of the tile. The other way out gives a sum of indexes, see the EA bugs below.
- 0x6A4A40: slot 2 (0x1E0) is the only one with an edge flag (0xFF36A0), which makes its map twice as wide [verified: bytes]. What the first half stands for is not known; caller 0xADC110.
- 0x6A7300, 0x6A7550, 0x6A7610, 0x6A7700: floor, terrain, wall and object come from the callers (0xA9D890, 0xA85E40, 0xC55160, 0x6B8B30) [inferred].
- 0x6A8BA0: the first argument (budget) is not traced to the caller's caller [inferred].
- Use [inferred]: stutter: 0x6A2800 (whole room, tree nodes allocated per tile), 0x6A8BA0 (every frame), 0x6A4910 (each surface change starts new light), 0x6A7300 to 0x6A7700 (every draw).

## Batch 24-6 (folder `l24g6`), closed
- Four groups: tiles and texels of the light map (0x6A9870 to 0x6A9A50), light probes and time of the light manager (0x6B2F30 to 0x6B3100), the ceiling manager (0xA4A120 to 0xA4B0D0) and floors (0xA8A490 to 0xA9C450). 0x7F50E0 is a copy of a list in the state machines.
- 25 readings agree on the action; no low confidence. The proposals were not changed after the freeze.
- 0x6B2F30: the blind reader took the texture 0x11D0DA8 in two slots for a possible copy mistake. The slots are SpecularLightProbe and SharpSpecularLightProbe (names set in 0x6B4F70) [verified: disassembly]. Whether one texture for both is meant is not known.
- 0xA9C450: the blind reader called the result a texture coordinate. The table holds (0, -1), (-1, 0) and four diagonals of length 1, and the constant at 0xF988F0 is -0.0, so the byte at 0xC turns the sign; the caller 0xA9F160 adds the vector times a constant to the middle of an edge. So a direction is right [verified: bytes, disassembly].
- 0xA4B0D0: the level at 0x180 is not visited, while 0xA8AB30 counts it as a level of the lot. Not known whether this is meant (the top level has a roof, no ceiling) [inferred].
- 0xA9C120: the names of the tables come from the constructor 0xA946A0 (ObjIdToShortIdMap, FloorCutoutInfoMap, ShortIdToObjIdMap, AvailableIds); which offset has which name comes from the use of the keys [inferred].
- Use [inferred]: load: 0xA4A2B0, 0xA4B0D0. Stutter: 0xA4B0D0 (all rooms of a lot in one message), 0xA8A820 with 0xA8A490 (whole floor mesh of a level again after a change), 0xA8B180 with its two helpers (floors for the far view). Memory: 0xA8B180 (fewer triangles).

## Batch 24-7 (folder `l24g7`), closed
- Groups: entries of the floor material map and one floor renderer (0xA9C6F0 to 0xA9D890), the manager of all floors of a lot (0xAA24E0 to 0xAA30D0), light of a lot (0xADC110 to 0xADC6C0).
- 25 readings agree on the action; none rejected. The blind reader had no low confidence, and medium confidence for 0xA9C9C0, 0xA9CD40, 0xA9CE20, 0xA9D0D0, 0xA9D760, 0xA9D890, 0xAA2C70 and 0xADC4C0. The proposals were not changed after the freeze.
- The six weak ones, after a second look:
  - 0xA9C9C0: both readings give the same packed bits, and the constant 0xFC18 at bit 13 [verified: disassembly]. What 0xFC18 stands for is not known.
  - 0xA9CD40: action verified; what the modes 0xC9, 0xCA and 0xCC and the object at 0x98 stand for is not known.
  - 0xA9D0A0: the class is no longer a guess (the csv text says so since batch 24-8). 0xA9D010 makes the object with 0xA78F20 (floor edge snow renderer) and compares it with the pointer at 4 [verified: disassembly].
  - 0xA9D0D0: action and arguments agree. Room id as argument 1 comes from the light solver calls.
  - 0xA9D890: action verified; that this is the lot terrain stays [inferred].
  - 0xAA30D0: verified; 0xAA1AC0 releases one renderer.
- Not in the csv text: 0xA9D760 also does nothing when the keys at 0x10 are the empty ones, or when the pattern is not found (seen by the blind reader).
- Use [inferred]: stutter: 0xA9D760 (loads a material when it is first drawn), 0xA9D0D0 (every floor draw), 0xAA2A30 and 0xAA2AA0 (all floors of a lot at once). Far view: 0xAA2C70.

## Batch 24-8 (folder `l24g8`), closed
- Groups: lot renderer (0xAE2170 to 0xAE5D40), pool water (0xB676D0 to 0xB684F0), walls (0xC372E0 to 0xC39D50); 0xADC760 is a deque helper.
- 25 readings agree on the action, none rejected; no low confidence. Medium: 0xADC760, 0xAE2170, 0xAE3FD0, 0xAE5A80, 0xC372E0, 0xC37870, 0xC38530, 0xC394F0.
- Three rows were made more exact in our own second look, before the blind answer was read; two of them once more after it (the frozen text is in `prop0-frozen.txt`; `prop0.sha` belongs to that file now) [verified: disassembly]:
  - 0xC37870: the proposal was wrong about 0x228. Those six floats are the heights of the TOP of the wall, not floor heights; 0x240 holds the floor heights plus an offset, and 0x258 and 0x270 hold a factor that the proposal did not name. The second and fourth group of three corners get the top heights. The blind reader says the same. Not traced: the layout of the texture coordinates between 0xC0 and 0x1DF. That it serves straight pieces only is [inferred].
  - 0xC38530: the fourth argument is the kind of light tile (0x6A5600 gives it to LightTile_TypeToLayer), not a wall part. Only two of the four corners move. The blind reader thought 0x6A5600 may change the set number; it only reads it.
  - 0xAE3FD0: the houseboat is no longer a guess: 0xAE3CD0 allocates the objects at 0x2A0 and 0x2A4 with the tags LotRenderer/HouseboatAttachment and LotRenderer/HouseboatLotSceneObject.
- Still [inferred]: walls (0x238) and fences (0x248) in 0xAE2170; the class of 0xC372E0; the class of 0xC38490, 0xC39C80 and 0xC39D50 (from the callers only).
- Use [inferred]: stutter: 0xB67910 (every tile of every pool piece), 0xC394F0 to 0xC399E0 (all walls of a level copied again after a change). Every draw: 0xAE5D40, 0xB684F0.
- Weak spots the blind reader named, no bug shown: 0xAE2170 uses 0x248 with no null test; 0xC398C0 and 0xC399E0 add up vertex numbers in 16 bits (not checked whether 0xC3A5B0 keeps a group below 65536 vertices); 0xC37870 normalises a vector with no test for length 0.

## Batch 24-9 (folder `l24g9`), closed
- Groups: wall pieces and wall geometry (0xC3C110 to 0xC40660), entries of the wall LOD creator (0xC498B0 to 0xC49C40), wall render manager (0xC4B190 to 0xC54800).
- 25 readings agree on the action after the corrections below, none rejected; no low confidence. Medium: 0xC40190, 0xC4C1B0, 0xC4C240, 0xC52920, 0xC53140, 0xC531D0, 0xC53F80, 0xC546A0, 0xC54800. The frozen text is in `prop0-frozen.txt`; `prop0.sha` belongs to that file now.
- Changed before the blind answer was read [verified: disassembly]:
  - 0xC498B0, 0xC49B70: the class is no longer a guess. The only call path is 0xC49E70, 0xC4A070, 0xC4A540, 0xC4AE00, 0xC4B120 (slot 3 of the WallLODCreator).
  - 0xC52920: technique selection and argument order hold. The number at 0x30 is not the view mode (that is 0x28): slot 1 of the manager (0xC52AA0) stores it from the message 0x3FABF1D, which 0xADFE70 (far view picture) sends with 1, 2, 3 and 0.
  - 0xC52F80: the fourth argument goes to 0xC3DF20, which does not use it.
- Changed after the blind answer [verified: disassembly]:
  - 0xC4B190: with the special bool the room id becomes 0; the proposal had left that out.
  - 0xC544A0: the third argument is a bool for the geometry and not its last value; the last one is always 0.
  - 0xC4C1B0, 0xC4C240: 0x11D3C84 is the async loader (made by 0x728880, vtable 0xFFD388), not the resource manager.
- Blind reader wrong in two places [verified: disassembly]: in 0xC52920 the draw parameters are argument 3 and the shader id argument 2 (the push of esi is hidden in the listing; the call in 0xC53F80 agrees); 0x6C9440, called in 0xC53F80, binds shader values and releases nothing, so there is no reference out of balance.
- 0xC53F80: an entry that is not found returns true with the two outputs not written; the blind reader says the same.
- Settled: 0xC4C1B0 does not leak an old request [verified: disassembly]. The request function (slot 0x34 of the async loader, 0x729E10) tests the handle and, when it is not 0, calls 0x728760 on it before it loads: a waiting request is cancelled, a finished object released. The cancel in 0xC4C240 is only double work. Refuted as an EA bug.
- Still [inferred]: pattern and overlay as the meaning of the two keys, pending change as the first argument of 0xC40190, which array 0xC3C1A0 resizes.
- Use [inferred]: stutter: 0xC54800 (all edges of a wall set on every level in one message), 0xC53060 (through 0xC59CB0, every stored piece). Every draw: 0xC53F80, 0xC52920. Far view: 0xC498B0, 0xC49B70, 0xC49C40.

## Batch 24-10 (folder `l24g10`), closed
- Groups: wall draw and removal (0xC55160 to 0xC55410), pattern catalogue and floor price (0xC8E990 to 0xCB0FB0), text search in CAS (0x5AC510 to 0x5AC700), thumbnails made invalid (0xD60A40 to 0xD60E40), debug data of the allocator (0x4E6AC0 to 0x4E7CC0), export notifier (0xD4F730, 0xD4F7A0).
- 25 readings agree on the action, none rejected; no low confidence. Medium: 0xC55160, 0xC553C0, 0xCB0F10, 0xCB0FB0, 0xD60A40, 0xD60C00, 0xD60D60, 0xD60E40 (mostly because the purpose is not in its input).
- Five rows were made more exact in our own second look, before the blind answer was read (the frozen text is in `prop0-frozen.txt`; `prop0.sha` belongs to the new file now) [verified: disassembly]:
  - 0xC55160: the float at 0x320 is the opacity of the walls. 0xC4DA70 stores it; 0xAE0FA0 gives it the same fade value (0x328 of the lot renderer) as FloorRenderManager_SetOpacity.
  - 0xC553C0: 0xC51DE0 adds entries for the wall pieces next to the edge to the maps at 0x2A0 and 0x2C0 and both end points to the one at 0x2E0. That those maps are work for later is [inferred].
  - 0xCB0F10: the row length is 0x178 of the lot, and 0xCB2450 tests the second coordinate against the same number, so the index is right. Corrected after the blind answer: the proposal had the quarters of directions 4 and 8 the other way round; the jump table at 0xCB0F84 gives 3 for direction 4 and 2 for direction 8 [verified: bytes].
  - 0x4E6DD0: 0x538 is a counter that 0x4E7960 raises while it works through the delayed free list, not a mark for blocks without a record.
  - 0xD60C00: kind 4 goes in 0xD5CBD0 to 0xD4E300 for every stored key that a filter with the same type and instance lets through. That this deletes them is [inferred].
- Request kinds in 0xD5CBD0 [verified: disassembly]: 1 puts each key that can be loaded into the table at 0x144; 2 calls 0xD4E300 for each key, which among other things erases it from 0x144; 3 and 4 call it for the keys found through a filter. 0xD4E300 carries the shared name ThumbnailManager_StartResourceLoad, which does not seem to fit (not our list).
- 0x4E6AC0: between 0x4E0000 and 0x4EA000 the field 0x478 is only set, saved and put back, never called, and nothing there writes 0x518 by its offset [verified: byte search]. So hook and debug switch stay [inferred].
- Still open: 0xC55410: that the outer key is a group id and the inner one a subset id rests on the tag tSubsetIDSet and on the caller. 0xC8EB10: kinds other than 1 and 2 are not known.
- Use [inferred]: every draw: 0xC55160. Memory debug: the 0x4E6 and 0x4E7 functions; whether the retail game ever turns them on was not checked.
- Weak spots the blind reader named, not checked: 0x4E7CC0 may leave the table pointing to a freed record when 0x4E6BE0 fails after a new allocation (debug data only); 0x5AC510 and 0x5AC700 test a failed allocation at the wrong address, so it is written through.

## Batch 24-11 (folder `l24g11`), closed
- Four rows were made more exact in our own second look, before the blind answer was read (the frozen text is in `prop0-frozen.txt`, sha256 cff19dbf...c7775; `prop0.sha` belongs to the new file now, sha256 00f530a2...2df2cf) [verified: disassembly]:
  - 0xB71C40: "stickers" was wrong. Slot 0 of the road spline (0xB71820) stores the last two values in an entry of 8 bytes at 0x174, one for each of the two ends (slot 7 gives 2); the crossing (0xB71900) has four at 0x90. Slot 15 (0xB71B40) writes end number, id of the joined piece and the end number there. New name: RoadBase_ReadConnections.
  - 0xB75400: both calls of 0xB72FB0 give -0.05 (0xFF2B50) and all four side bits, and the signs there move each corner inwards, so the quads get smaller.
  - 0x982160: 0x49E660 puts the node at the front of the list of the global object. What the object is stays open.
  - 0x9818A0: a missing section, or a failed CameraLevel, does not count as a failed read.
- 0x982560 is not a function [verified: listing, callers, search for its address]. It has the same end (0x982692) as 0x982530, uses the stack frame made there, and only starts after the push of ebx and esi. It gets no row of its own: leave it out of `approved.txt`. The batch can add 24 rows at most.
- 0xB71CF0: the choice of the nearest three samples and the limit of four quadratic steps hold; the Newton part tests the step against the limit before each of the later steps [verified: disassembly].
- Groups: path list (0x735AF0), camera presets (0x9818A0, 0x982160), manifest of online challenges (0x9824A0 to 0x982D80), content patch (0x992E80), road curves (0xB719B0 to 0xB77770).
- Still open: the folder of WorldPresets.ini (slot 0x24 of ResourceSystem); 0xB7E2D0 as clipping comes from its helpers.
- Use [inferred]: load: 0x9818A0, 0x982160, 0xB71C40. Save: the same connections are written by 0xB71B40. Stutter: 0xB759C0 and 0xB75D10 (road change), 0xB75400 (each pair of quads). 0xB71CF0 serves every search for a road near a point.
- The other 24 readings agree on the action, none rejected; no low confidence. Medium: 0xB71CF0, 0xB75400, 0xB759C0. The blind reader also says that 0x982560 is the inside of 0x982530, and it counts four Newton steps in 0xB71CF0. Nothing was changed after its answer.
- Weak spots the blind reader named, not checked: 0xB75400 with an empty quad vector (count minus 1 wraps) and the layout of its input to the clipping; 0xB75D10 reads the first point before the test for an empty polyline; 0x992E80 uses the result of 0x984550 with no null test; 0xB71CF0 takes the absolute value of each difference in the quadratic steps, where the usual formula has signs; 0xB77690 says true for a null rectangle on either side; 0x9826A0 has no test that the start lies inside the text (its callers in 0x982E80 give 0).

## Batch 24-12 (folder `l24g12`), closed
- 25 readings agree on the action, none rejected; no low confidence. Medium: 0xB79470, 0xB7C6E0, 0xC78EE0. The frozen text is in `prop0-frozen.txt`; `prop0.sha` belongs to that file now.
- Two rows were made more exact after the blind answer [verified: disassembly]:
  - 0xB7C930: the partial sort (call at 0xB7CA32) gets the list start plus 4 pointers as its middle, so four roads are sorted, while five are looked at. The proposal said five sorted.
  - 0xC78EE0: the search near a second object starts from a world position, see the EA bugs.
- The weak rows after a second look:
  - 0xB78AE0: the caller gives a bool that is true when a colour of the weather settings, scaled by a strength, is not 0 [verified: disassembly of the caller]. That it is a rain or snow layer stays [inferred].
  - 0xB00720, 0xB007A0: kind 5 is probably a platform and kind 6 a pool: PlatformManager_UpdatePlatformObjects asks for 5 and PoolManager_UpdatePoolObjects (through 0xAD0770) for 6 [inferred]. Kinds 7 to 9 are deck foundations (0xAFFCF0). The names keep the number.
  - 0xC78EE0: the second of the three test bools is "the tile must lie outside every room" (0xC785A0 asks 0xB499D0); only the last search in rings leaves it off [verified: disassembly]. The byte 0x4BC of the lot and the other two bools stay open.
  - 0xB79470: both readings agree on every step.
- Use [inferred]: load: 0xC78EE0 (lot objects checked on a lot). Stutter: 0xB78AA0 (terrain chunk change), 0xB7C930. Build mode: 0xB79470, 0xB00720.

## For the merge step
- Count: 299 rows in `docs/data/fn-names-new-lane24.csv`.
- Without a row: 0x982560 only (not a function, it is inside 0x982530). The work list `fn-lanes-new.csv` still holds it, so a count over the list gives 299 of 300.
- docs/51: no entries were reserved or added by this lane.
- EA bug candidates: the section "Possible EA bugs" below; the public list was not edited.
- `run25.sh`, `count.py` and the line in `docs/index.md` were not run or edited here.

## Helper scripts (new, in `game-copy/names2`, not in git)
- `python cst.py ADDR:TYPE..` prints constants (f, d, 7I, s, u). `python fnv.py HASH..` looks for strings of the exe with that FNV-1 or FNV-1a hash.
- `python raw.py ADDR..` prints a listing with the register saves (to number arguments), `python refs.py HEX..` the places in the exe that hold a 4 byte value.
- `l24gN/list.txt` holds the `sq.py` listing of every batch.

## Possible EA bugs
- 0x70C500 (24-1), caller 0x6B32F0 [verified: bytes and a second blind reading]. The last instruction is `DE F1`, so the code computes +-2 pi n! / (2^n (n + 2)(n - 1) (n / 2)!). The known formula has the square of (n / 2)! and gives 0 for odd orders above 1. Order 2 is right (pi / 4). Order 3 gives 12 pi / 80 = 0.47 instead of 0. Order 0 gives 1, the formula pi. The caller asks for the orders 0 to 3, puts them in 16 floats (1, 3, 5 and 7 per band) and gives them to a shader as 4 vectors, so order 3 does reach the shader. Not checked: the shader itself, and whether the band 3 light values at 0x2B50 of the caller's object are other than 0. Effect [inferred]: at most slightly wrong ambient light.
- 0xC0E820 (24-2); the blind reader found the same division by 0x24C. An inner sea part takes its column as index modulo columns (0x248), but its row as index divided by ROWS (0x24C) instead of columns [verified: disassembly]. The constructor call in 0xC0DE20 gives width / 256 and height / 256 for the two [verified: disassembly]. On a square world this is the same. Effect [inferred]: on a world that is not square some parts of the sea lie double and others are missing. Not checked: whether any world has such a terrain.

- 0x6A2800 (24-5), caller 0x6A2E20; the blind reader saw it too. When the border tiles run out before all tiles of the room are taken, the code at 0x6A2BD4 uses the SUM of the tile indexes plus 0.5 as the point; there is no division by the number of tiles, the start of the room (0x1C, 0x24) is not added, and the height is 0 [verified: disassembly]. The point is then far outside the room. An empty room gives the sum 0, also a wrong point. Not shown: that a room can reach this path; every connected group of tiles normally has a tile with a wall. Effect [inferred]: a wrong light position for that room.

- 0x6A99B0 (24-6), caller 0x6A9DE0; the blind reader saw it first. The end check wants start + step * count to be smaller than the width and height, but the last value copied is at start + step * (count - 1) [verified: disassembly]. A run that ends exactly on the last column or row of the map is therefore not copied at all. Not shown: that a light map block ever touches that edge. Effect [inferred]: unfilled border texels, so a light or dark line at a wall.
- 0xA4A570 and 0xA4A790 (24-6), caller 0xA4ACA0. Two heights count as equal below a difference of 0.05, but the bucket comes from the height times 8, rounded [verified: disassembly]. Two such heights on both sides of a rounding border go to different buckets and are not found as equal. Effect [inferred]: two groups of outside ceiling tiles instead of one, nothing visible.

- 0xA9D0D0 (24-7); the blind reader saw it too. The code tests the lot light manager (0x23C of the lot) for null at 0xA9D0E6 and then goes on at 0xA9D127; there, without the highlight argument, it reads 4 of that pointer at 0xA9D140 with no test [verified: disassembly]. Not shown: that a floor is ever drawn while the manager is null. Effect [inferred]: a crash if it is.
- 0xA9C9C0 and its sibling 0xA9C770 (24-7; the blind reader saw the overlap in 0xA9C9C0 too). The packed key puts a number of 15 bits at bit 34 and the next one at bit 48, so both use bit 48 [verified: disassembly]. Not shown: that the first number ever gets that large. Effect [inferred]: two floor materials with the same key, so one floor drawn with the wrong overlay.
- 0xADC4C0 (24-7), found by the blind reader. When a flash has a length of 0 frames (0x48) and no frame has passed since its start, the code divides 0 by 0 [inferred: from the blind reading, not checked further]. The frame that starts a flash returns 0 before this point, so a second call in the same frame would be needed. Effect [inferred]: a wrong brightness of a strobe light for one frame, if it can happen at all.

- 0xC52F80, 0xC53060, 0xC544A0 and 0xC54800 (24-9); the blind reader saw it too. When the material id of a wall edge has no entry in the map at 0xA8, the code sets the entry pointer to null and then reads the byte 0x2A of it with no test [verified: disassembly for 0xC52F80, 0xC544A0 and 0xC54800; 0xC53060 from both readings]. Not shown: that an edge can lose its entry. Effect [inferred]: a crash (read at 0x2A) when walls are changed, if it can happen.
- 0xC3ECE0 (24-9), found by the blind reader. The reference is only added when the wall piece is not null, but 0x3C of the piece is written on both ways [verified: disassembly]. Not shown: that the map ever holds a null piece. Effect [inferred]: a crash if it does.

- 0xD60C00 (24-10), caller 0x5EE5A0 (from CASUtils_SimOutfitUncache). The compare that can never match is real [verified: disassembly, for all keys the game builds itself]. The code compares the type of the front request's first key with the mapped type from 0xD4AF90. Requests get their keys in 0xD5D910, copied by 0xD5CBD0, and those carry the plain type: 0xD4B950 and 0xD4A830 make only plain types, and none of the mapped ids is among them. A key that a script gives with its own type is taken as it is; a mapped id there would map to 0 in 0xD4AF90, so such a request could not be loaded [inferred]. So the entry in the table at 0x124 is not erased here; the sibling 0xD60A40 compares the plain type.
  - What the entry does [verified: disassembly]: the table at 0x124 holds keys of requests; 0xD5C6D0 erases the key when the front request is finished. Until then 0xD5D910 finds the key and can join a new request to the running one.
  - Effect [inferred, not tested]: when a Sim's outfit changes while its picture is being drawn, the new request can get the picture of the old outfit.
- 0xD60A40 (24-10): it compares the front request with the worked out key, but erases with the key of the caller's list, whose type can still be 0 [verified: disassembly]. Then nothing is erased. The callers 0xD60D60 and 0xD60E40 always give a type; the other callers were not checked. Effect [inferred]: as for 0xD60C00.

Batch 24-11 (second look done; "verified" is about the code, not about the effect):
- 0x9818A0, caller 0x982160: verified. The flag for a good read is set to true only once, before the loops. After one section of WorldPresets.ini with a missing or wrong CameraPosition or CameraTarget (or sky, pitch, roll, FOV value) it stays false and no later section is read; 0x982160 ignores the result. The order is all numbers 5 to 9 of one camera name, then the next name. Effect [inferred]: a world with one bad entry loses its later camera presets. Not shown: that any world has such a file.
- 0x982530, called from the script function 0x9970E0 through 0x8825B0: verified. The records are sorted without regard to case (0x4FF680), but the search compares with regard to case. Effect [inferred]: a challenge that is in the manifest is not found when the guids mix upper and lower case. No caller of the managed wrapper (SimIFace DownloadContent.cs:390) was found in the decompiled scripts [verified: search], so probably no player effect.
- 0x9826A0, caller 0x982E80: missing limit verified. All six calls give the length of the text, not the 0x200 bytes of the field, so a longer value writes over the next fields, and in the last record past the vector. The challengeUrl copy to 0xC08 has no limit either, and 0x982530 widens the guid into 0x200 characters on the stack without a limit. The text is the answer of the server to '/api/dynamicchallenges' (0x88B3E0), and no length test was seen on the way in 0x982E80. So it can be that long only when the server sends it [inferred]; the XML reader was not checked for a limit of its own.
- 0xB73620 (callee, not our list), caller 0xB759C0: verified. The limit (0x63) is tested at the entry only, not again after the first of the two calls to itself, and 0xB759C0 adds the end point with no test, so a curve can write past the heap buffer of 0x1900 bytes (100 points). Reach [inferred, from a copy of the division in `l24g11/sim.py`]: a quarter circle needs a radius of more than 1500, an S or U shape handles of about 800, and then 1 to 6 points of 0x40 bytes go past the end. Roads in a normal world are far shorter, so no player effect is expected. The overflow is small because at most one point per open call is added after the limit.
- 0xB759C0: on the straight path both points get the parameter 0; the second should have 1 as on the curved path [verified: listing]. Who reads the parameter was not checked, so no player effect is claimed.

Batch 24-12:
- 0xC78EE0, called from World_FindGoodLocationForSpecialLotObject (0x78BE50 through 0xC79700); used by the scripts in Lot.cs:6466 and 6510 (EnsureLotObjects: mailbox and similar). Verified: disassembly. The second round over the four sides (0xC7920F to 0xC79259) and the random round (0xC79330 to 0xC79480) take the side number from the start side (nearest road) plus the loop index, but the start point from the loop index alone. The first round uses the same number for both. When the start side is not 0 (only possible with byte 0x4BC of the lot at 0), point and side do not belong together.
  - Effect [inferred, not tested]: when the first round and the rings find no free place, the second round starts at a corner of the side instead of its middle, and the random round tries tiles on a line through the middle of the lot or partly outside it. The mailbox or a similar object can then stand in an odd place, or the last round finds nothing; then the script destroys an existing object whose place was bad (Lot.cs:6466). It needs a very full lot.
  - Checked again on 2026-12-25; the blind reader found the same two places. Code: verified. What the script does with the result [verified: decompiled Lot.cs]: on true it calls SetPosition and SetRotation with it, with no second test (6466 and 6510); on false it destroys the object (an old one in 6466, the new one in 6510, which then also stops making more). So a mismatch goes straight to the place of the object. A start in the corner with the low coordinate also covers only about half of the side, because fmod keeps the minus sign of the offsets (0xC78790) [verified: disassembly].
- 0xC78EE0, second fault, found on 2026-12-25: with a second object (Lot.cs:6510 gives the object placed before, for example the mailbox for the trash can) the world position of that object is passed to 0xC78790 as the start point (0xC7913C) [verified: disassembly]. 0xC78790 expects lot space, as in all other calls, and does no conversion; it folds the number into the length of the side with fmod. So the right side is searched, but from a place along it that has nothing to do with the second object. Effect [inferred, not tested]: the trash can and similar objects that the game adds itself stand on the same side as the mailbox, but not next to it.
- 0xB7C930: with more than five roads the fifth one looked at is not sure to be the fifth nearest, because only four are sorted [verified: disassembly]. Effect [inferred]: none in practice.
- 0xB79470: the difference between the old angle and the four candidates is not wrapped at a full turn [seen by the blind reader, in the listing]. Effect [inferred]: a lot can jump to a turn that is not the nearest while it is being placed.
- 0xB784D0 divides by the determinant of two lines with no test for 0 [verified: disassembly]. It is only called when the two ends lie on different sides of the edge, so parallel lines should not get here [inferred]; no player effect claimed.
- 0xB78730 rounds y up without the 0.5, but x and z to the nearest [verified: disassembly]. Effect [inferred]: at most one step of 1/scale, not visible.

## Lessons from lanes 15 to 18
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane24-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==24' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 24-1, folder `l24g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l24g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l24g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l24g1/prop0.txt > l24g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l24g1/prop0.txt l24g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l24g1/blind/out0.txt`.
7. Check `sha256sum -c l24g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l24g1/approved.txt`, one per line, then run `python addlane.py 24 l24g1`. Run it twice: the second run must change nothing.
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

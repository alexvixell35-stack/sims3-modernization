# Function names, lane 13: handoff (2026-12-24)

Branch `feature/fn-names-lane13-1224`, base 2f6ed37968. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 13 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane13.csv`. Local work files are in `game-copy/names2/b13-1`, `b13-2` and so on (ignored).

## Status
Lane done: 59 rows named, 1 unproven, 0 left. Ready for the Alienware to merge. The listing (`ix.py d`) and the blind input (`b44/bl.py`) work here and open files of this worktree only [verified: file audit].

## Lane summary
- Names: 59 of 60 rows are proven (whole body read, blind namer and judge agree on the action), in `docs/data/fn-names-new-lane13.csv`. Check again at the merge that the names are free, other lanes go on.
- Unproven: 0x745BA0, proposal `OnlineFeatures_WaitReadyAndInstallFiles`. Both readings match on the action (waits with Sleep(20) for a ready byte, then passes the text and a semicolon to 0x991480), but the name says that files are installed, which is only inferred. Next step: read 0x991480 and propose a name that claims less, for example `OnlineFeatures_WaitReadyAndSubmitFileList`, then a new blind reading.
- Possible EA bugs: 7, in the last section (0xAAB6A0, 0x69FF20, 0x823010, 0xC60DA0, 0x6D8D00, 0x7672E0, 0x4E4580). None was tested in the game; 0xC60DA0 (search for a layer by name with the test the wrong way round) matters most.
- For the merge: the area words below go to docs/51. This branch changes only the lane CSV and this file.

Local helpers in `game-copy/names2/b13-tools/` (ignored): `ref.py HEX..` finds stored 32 bit values, `dsp.py DISP` finds stores to a member offset, `wst.py ADDR..` prints the UTF-16 text behind a pointer; source `lane.sh` first (sets `$RUN`, `L ADDR..` prints listings); `uniq.py G` checks that the names of a batch are free on all naming branches after a `git fetch`; `judge.md` is the judge's task; `fin.py G` adds the batch to the CSV (`corr.txt` for corrected actions, `reject.txt` for rejected rows); `ho.py` edits this file; `push.sh "message"` commits the two lane files and pushes to dev. Tell the blind namer that its input file already exists, else it may wait for it. `who.py ADDR..` (run with `$RUN`) prints the function that contains an address, but gives the function before it when the list lacks one; `ix.py c` on the called function is right in that case. `rng.py START END` prints a raw range. `uniq.py` can take over 2 minutes: run it in the background. Give `bl.py` the larger called functions as extra arguments, it adds only small ones by itself. The judge sees only the listing, so check constants with `by.py ADDR:LEN` (hex) and keep a value the judge marks "not in the listing" when the bytes prove it.

## Batches
| Batch | Rows | Proven | Unproven |
|---|---|---|---|
| b13-1 | 0x6504D0, 0x6501E0, 0x650260, 0x6503D0, 0x650450 | 5 | 0 |
| b13-2 | 0x6971C0, 0xB1A600, 0x7492A0, 0xCEA970, 0xCE6CC0 | 5 | 0 |
| b13-3 | 0xCEA7C0, 0xA4B6D0, 0xAF5BD0, 0xAF5ED0, 0xC60DA0 | 5 | 0 |
| b13-4 | 0x758830, 0xB229A0, 0xB228E0, 0x4AFCD0, 0x4AF530 | 5 | 0 |
| b13-5 | 0x4AF5E0, 0x4AF970, 0x687690, 0xB77C50, 0xC58600 | 5 | 0 |
| b13-6 | 0x4AEC10, 0x63AF30, 0x726170, 0x825980, 0x823010 | 5 | 0 |
| b13-7 | 0x935B50, 0x9B9720, 0xA58FA0, 0xABAAD0, 0xC65B10 | 5 | 0 |
| b13-8 | 0x4A7490, 0x58A900, 0x58ABF0, 0x69FF20, 0x6D24C0 | 5 | 0 |
| b13-9 | 0x7060D0, 0x7A0B10, 0xAAB6A0, 0xAC5280, 0xB71500 | 5 | 0 |
| b13-10 | 0xB7E180, 0xC4C710, 0xD4A790, 0x7672E0, 0x6D8D00 | 5 | 0 |
| b13-11 | 0xD4DFF0, 0xC2B580, 0x4E4580, 0x61F160, 0x745BA0 | 4 | 1 |
| b13-12 | 0x829840, 0x9561D0, 0xAACC40, 0xC64230, 0xB0A1E0 | 5 | 0 |

## Area words [inferred], for docs/51 at the merge
- 0x6501E0 and 0x650260 `RoutingPair8`: called by the sort 0x6542E0, whose only caller is Routing_PlanWorldPath (0x65E0D0).
- 0x6504D0 `RoutingRecord28`: both callers are in Routing_PlanWorldPath.
- 0x6503D0 and 0x650450 `RoutingBytePoint6`: called by the sort 0x6545A0, whose only caller is 0x65CAD0, next to the routing code. That the two signed bytes are a grid position is also inferred.

- 0xB1A600 `PhysShape`: 0x682760 is PhysShape_Release in our list, not proven.
- 0x7492A0 `InGameStoreMsg`: from the allocator name SIGS/InGameStoreMsg of the default value.
- 0x6971C0 `InstanceLibrary`, `Batcher`: from the allocation tags Renderer/InstanceLibrary and Renderer/InstancingBatcher.

- 0xAF5BD0 and 0xAF5ED0 `LotTerrainLODNode`: from the allocator name World/LotTerrainLODCreator/edgePoints of the corner set.
- 0xB229A0 and 0xB228E0 `StairsManager`: same hash table as StairsManager_UpdateStairsObjects (0xB22B00), the only caller of 0xB228E0; the manager is the lot member with the allocator name Lot/ModularStairsManager. `Readd` in 0xB228E0: slot +0x3C of the lot is Lot_OnObjectRemoved (0xACE060), slot +0x30 (0xACDFC0) adds the object to the lot (docs/51, V-660-10).
- 0x758830 `PairVec`: PairVec_Resize (0x465440) calls it.
- 0x4AFCD0 and 0x4AF530 `ResourceKey`: callers sort key lists of the resource manager, for example CAS/PartSearch/KeyList.
- 0xC60DA0 `World`, `Layer`: 0xC65CF0 adds to the vector at +0x9C what 0xC64420 made with the allocator name Lot/ObjMgr - Layer; 0xC6F1B0 sets the name at +0x50.

- 0x4AF5E0 and 0x4AF970 `ResourceKey`: parts of the sort 0x4AFC60, as 0x4AF530.
- 0x687690 `AnimatedTexture`: the constructor 0x687650 sets the allocator name Renderer/AnimatedTexture/TextureVector.
- 0xB77C50 `RoadNetwork`, `Chunks`, `Dirty`: 0xB890C0 collects the elements of the same vector with the byte at +0x0C set in a list with the allocator name RoadNetwork/DirtyChunks.
- 0xC58600 `WallRenderManager`: from the allocation tag of the constructor 0xC55DA0. That the tree holds pending wall changes is inferred from its use.

- 0x4AEC10 `ResourceKeyName`: its only caller, around 0x4AED8C, builds a 16 byte resource key from the text.
- 0x63AF30 `LotRouting`: the only caller is LotRouting_UnpinLotQuadTrees (0x63C5B0). `PendingObjectChanges`: 0x639A80 moves one list into the object list and 0x635EE0 takes objects out.
- 0x726170 `ResourceChunks`: the only caller 0x6D78F0 reads a VBUF chunk; that the two values are pointer and byte size comes from there.
- 0x825980 and 0x823010 `SocialPlacement`: allocator name Routing/SocialPlacementFootprints (0x8243E0) in the same code area. `Fitting` in 0x825980 is inferred from the two test calls.

- 0x935B50 `Object`, `Components`: the only caller is ObjectSave_WriteRecord (0x939410), see docs/51 line 10079.
- 0x9B9720 `SimOutfits`: from the outfit names it searches for; the class is not found. Only caller 0x9C9E7F.
- 0xA58FA0 `CurvedPoolManager`: the object at +0x2C4 of the lot; its constructor 0xA5BA40 sets the allocator name Lot/CurvedPoolManager [verified: disassembly], and 0xACA9CB stores it there.
- 0xABAAD0 `Lot`, `Impostors`: allocator name Lot/ImpostorKeyList; 0xABBF00, used by Lot_Unload, jumps to it. Our name `ResourceCache_Add` (0x732A00) fits only its flag 1: with flag 0 it removes the entry.
- 0xC65B10 `WorldManager`: allocator name Debug/WorldManager/ResourceList. The slot that gets the list is empty in this build.

- 0x4A7490 `PackedFile`: callers PackedFile_ReadHeader, PackedFile_ReadAt and PackedFile_ReadIndex.
- 0x58A900 `String`: the sibling 0x58ABF0 gives the same looked-up value to wcstod.
- 0x69FF20 `LightingSolver`: 0x6A0F00, one of its two callers, is called by Lighting_LightingSolver_4 (0x6A88B0). That the id at +0x0C is a room is not proven.

- 0x7060D0 `SceneQuery`: 0x7064E0 and 0x7065A0 call it for each list node and collect the value at +0x34 of the accepted items; 0x7064E0 also tests against 6 planes. That the bytes at +0x66 and +0x67 of the query are view options is not proven.
- 0x7A0B10 `ShaderTechnique`, `Pass`: the only outside caller ShaderTechnique_Read (0x7A0BE0) reads each element with ShaderPass_ReadStates.
- 0xAAB6A0 `LoadSaveManager`, `CorruptedByEP1`: the script function GameUtils_IsSaveGameCorruptedByEP1 (0xEC0FA0) returns its result; allocator name World/LoadSaveManager in the caller 0xAAED80.
- 0xAC5280 `Basement`, `Rooms`: +0x2A8 has the allocator name Lot/BasementLayer and +0x298 Lot/PartitionManager [verified: bytes at 0x10657A4 and 0x106577C]. That the argument is the saved lot version is inferred: both callers compare the same value with 0x3A next.
- 0xB71500: both callers (0xB523C0, 0xB536D0) pass a test that accepts only nodes with 0x33A1435 or 0x341ACC9 at +8.

- 0xB7E180 `RoadNetwork`, `Footpath`: the constructor sets the allocator names RoadNetwork/FootpathList and RoadNetwork/FootpathIntersectionList for the vectors at +0x54 and +0x9C [verified: disassembly, 0xB7BDC0 and 0xB7BE24].
- 0xC4C710 `WallRenderManager`, `Walls`: 0xC4DB40 fills the same deque with objects with the allocator name LotRenderer/WallRenderManager/WallGeometry.
- 0xD4A790 `QuadModel`: both callers use the object at manager+0x1C8 (allocator name UI/ThumbnailManager/QuadSceneModel) when the result is 1.
- 0x7672E0 `SacsComponent`: allocator name Objects/SacsComponent/StateMachineDriver. That the first argument is the component is inferred from the lookup in the callers.
- 0x6D8D00 `VertexFormatResource`: from the call to 0x61A9B0 (allocator name Services/CachedVertexFormat). That 0x731CC0 sets a cache size is from our list, not proven.

- 0xD4DFF0 `ThumbnailManager`: 0xD503D0, which calls it, is a method of the same object and starts a load for the request at +0x100; the quad model of the thumbnail manager is at +0x1C8 of its object. The frozen proposal had the test for kind 4 the wrong way round; the blind namer read it right and the listing confirms it, so the comment in the CSV is the corrected one.
- 0xC2B580 `TerrainBlendMap`, `GroundType`: allocator name Terrain/TerrainBlendMap/blendLayerIds in the body; the caller 0xC6C26F asks for the surface type at a point.
- 0x4E4580 `HexDump`: the caller 0x4E4C20 prints the result after the text `data:`.

- 0x829840 and 0x9561D0 `RoutingComponent`: RouteManager_SetDebugIdentifier (0x758480) uses the component of the mask at 0x11E9138 and is the only caller of 0x9561D0. That 0x11E9158 is the transform component is from our list.
- 0xAACC40 `LoadSaveManager`, `LoadSaveList`: slot 1 of vtable 0x10646EC, which the constructor of the manager (0xAAE5A0) stores at +0x14; allocator name World/LoadSaveManager/LoadSaveList for the list at +0x20.
- 0xC64230 `Layer`: all five callers pass an object made by 0xAA9370, whose constructor code has the allocator name Lot/Layer/References. That 0x11ECBC4 is the world manager and that 0x78F2B0 fires a world event is from our list; what event 13 means is not known.
- 0xB0A1E0 `Lot`: the caller 0xC89500 passes the result of WorldManager_FindLotByIdTyped. That slot +0x68 of the lot gives its rotation is inferred.

## Possible EA bugs
- 0xAAB6A0 `LoadSaveManager_IsSaveCorruptedByEP1` and its caller 0xAAED80 use different file names: the check looks for the save name with the extension `legacy` (0xAAB748 to 0xAAB770), the repair moves the file with the extension `sims3.legacy` back (0xAAEEDE to 0xAAEF31, MoveFileExW) [verified: disassembly]. Both setters replace the part after the last dot (0x4EDB50, 0x4EC8D0), so for `X.sims3` that is `X.legacy` and `X.sims3.legacy`. By then the save folder is already renamed to `.bad1`. That the repair so fails when only the checked file exists is inferred (0x4EC2A0, which builds the path, was not read; not tested in the game). Low impact: only old saves from before the first expansion.
- 0x69FF20 `LightingSolver_UpdateAverageCellColor`: a cell counts when any of its 4 entries has the wanted id, but the colour always comes from entry 0 [verified: disassembly and bytes, 0x69FF8B to 0x69FF9E, table byte 0xFF34AD]. That a cell shared by two ids (for example at a diagonal wall) so adds the colour of the other one, and that this is a mistake, is inferred; not tested in the game.
- 0x823010 `SocialPlacement_MoveCenterAndFaceMembers`: an element that stands exactly on the weighted mean, for example a single one, gets a zero vector normalized with rsqrtps and refinement steps (0x823199 to 0x8231EA) without a test for zero [verified: disassembly]. That this gives NaN in its direction at +0x20, and that it happens in the game, is inferred; the five callers were not read for a guard.
- 0xC60DA0 `World_GetFirstLayerNotNamed`: the search for a layer by name has its test the wrong way round. At 0xC60DFD (`75 09`, jne) it returns the first layer whose name is different and skips a layer with the right name [verified: disassembly and bytes]. The callers 0xAFF070 (NHoodLotLayer), 0xD43360 and 0xD44670 (NHoodPlopLayer) use the result as the layer with that name and create it only when the result is 0 [verified: disassembly]. That it is a mistake, and that placed lots and houseboat lots so end up in another layer, is inferred; not tested in the game. A fix may change what is saved, so ask before building one.
- 0x6D8D00 `VertexFormatResource_Read`: the size check asks for 4 bytes per element also when the elements are 12 bytes long (0x6D8D68 to 0x6D8D71 against the loop from 0x6D8DB6) [verified: disassembly], so a damaged or wrongly made file can be read past its end. That this happens with real files is not known; low impact.
- 0x7672E0 `SacsComponent_CreateStateMachineDriver`: when the allocation fails the driver pointer is 0 and is still used (0x76737A jumps back to 0x76731E, then reads driver+8) [verified: disassembly]. A crash only when memory has run out. It runs for every state machine driver a script asks for, so it could be the crash site for far Sims or clouding too when the 4 GB are full [inferred]; not seen in a dump.
- 0x4E4580 `HexDump_FormatBytes`: with size 0, or a capacity of 5, a tab is written one byte before the char buffer and one wide char before the wide buffer (0x4E4652 to 0x4E466E); the wide buffer is filled with bytes 0x20, so its gaps hold 0x2020 instead of a space [verified: disassembly]. The only caller 0x4E4C20 passes the block size less 0x10, and there the byte before the buffer is the top byte of its saved start pointer, so with size 0 the length it returns is wrong [verified: disassembly]. That a block of exactly 0x10 bytes occurs is inferred. Low impact: text about a heap block.
- 0x745BA0 (proposal `OnlineFeatures_WaitReadyAndInstallFiles`): waits for a ready byte with Sleep(20) and no time limit [verified: disassembly]. When the byte is never set, the thread that handles the message hangs; which thread that is was not read [inferred]. Only for content sent to the running game, not for clouding or far Sims.

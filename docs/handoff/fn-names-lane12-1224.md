# Function names, lane 12: handoff (2026-12-24)

Branch `feature/fn-names-lane12-1224`, base 2f6ed37968. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 12 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane12.csv`. Local work files are in `game-copy/names2/b12-1`, `b12-2` and so on (ignored).

## Batches
| Batch | Rows | Proven | Unproven |
|---|---|---|---|
| b12-1 (groups 1 to 4) | 0x62D610, 0x6F8890, 0x8272B0, 0x6193B0, 0x6191D0 | 5 | 0 |
| b12-2 (groups 5 to 9) | 0xC91380, 0x7EB4B0, 0x948A40, 0xB3CD00, 0x62F810 | 5 | 0 |
| b12-3 (groups 10 to 13) | 0x71F190, 0x93D360, 0xAEB440, 0xAEF2B0, 0xC5B350 | 5 | 0 |
| b12-4 (groups 14 to 16) | 0xC88B30, 0xC88E10, 0xB70710, 0xB70850, 0x580BF0 | 5 | 0 |
| b12-5 (groups 17 to 20) | 0x6B1CE0, 0xC05A30, 0x6D5D60, 0xB9D620, 0xAD9670 | 5 | 0 |
| b12-6 (groups 21 to 24) | 0x46EA90, 0x6321A0, 0x668F20, 0x7D8E10, 0x7FD6E0 | 5 | 0 |
| b12-7 (groups 25 to 28) | 0x85ABA0, 0x936D70, 0x937100, 0xAA81E0, 0xC31980 | 5 | 0 |
| b12-8 (groups 29 to 33) | 0xD79800, 0xC20020, 0x5A22A0, 0x69F590, 0x6AA9D0 | 3 | 2 |
| b12-9 (groups 34 to 38) | 0x6FA950, 0x716070, 0xA7ED80, 0xAC14D0, 0xB58A60 | 5 | 0 |
| b12-10 (groups 38 to 41) | 0xB58BC0, 0xC24A90, 0xCC94A0, 0xA7E720, 0xA7E810 | 5 | 0 |
| b12-11 (groups 42 to 46) | 0x6DD6D0, 0x6CF470, 0xCA5CF0, 0x589770, 0x73CDF0 | 4 | 1 |
| b12-12 (groups 47 to 51) | 0x7FAAC0, 0x9395F0, 0x9B60C0, 0xD9AAF0, 0x93E470 | 5 | 0 |
| b12-12, new round | 0x589770, 0xC20020, 0x69F590 | 3 | 0 |

**Lane 12 is complete: 60 of 60 rows proven, 0 unproven.** The unproven counts of b12-8 and b12-11 above are from before the new round.

b12-1: frozen checksum right, blind second namer and a fresh judge agree on all five actions; the judge corrected the action texts of 0x6F8890 and 0x8272B0. No code in `native/ts3native` uses the five addresses [verified: grep].

b12-2: frozen checksum right, blind second namer and a fresh judge agree on all five actions. The judge corrected all five action texts, mostly by marking facts from callees as probable. The category numbers of 0xC91380 (jump table at 0xC9155C and 0xC91544) and the constant 5.0 of 0xB3CD00 (0xFBD498) were read in the exe. No code in `native/` or `mods/` uses the five addresses [verified: grep].

b12-3: frozen checksum right, blind second namer and a fresh judge agree on all five actions; the judge corrected the action text of 0xAEF2B0. The jump tables of 0xAEB440 (0xAEB558, 0xAEB578) were read in the exe and added as raw data to the blind input; without them the triangle sides cannot be read. No code in `native/` or `mods/` uses the five addresses [verified: grep].

b12-4: frozen checksum right, blind second namer and a fresh judge agree on all five actions; the judge corrected the action texts of 0xC88B30 and 0xC88E10. Ten helper bodies and the jump table of 0x444020 (0x444060, 0x444070) were added to the blind input. No code in `native/` or `mods/` uses the five addresses; docs/22 and docs/360 mention 0x580BF0 and 0xC88B30 [verified: grep].

b12-5: frozen checksum right, blind second namer and a fresh judge agree on all five actions, no corrections. The constants of 0xB9D620 and the jump tables of 0x6D45F0 and 0x6D0810 were read in the exe and added as raw data to the blind input. No code in `native/` or `mods/` uses the five addresses [verified: grep]. No possible EA bug seen in these five bodies.

b12-6: frozen checksum right, blind second namer and a fresh judge agree on all five actions. The judge corrected the action texts of 0x6321A0 (it returns 1 on every path; `mov al, 1` at 0x632315 read again in the exe) and 0x7D8E10. The floats 0x1071AE0 (1/255) and 0x107A538 (1.0) were read in the exe and added as raw data to the blind input. No code in `native/` or `mods/` uses the five addresses; docs/51 and docs/94 mention 0x668F20 [verified: grep].

b12-7: frozen checksum right; blind second namer and a fresh judge agree on all five actions. The judge corrected the action text of 0x936D70 (the argument is one dword, not a byte), and the words for the class values of 0x85ABA0 are marked as inferred. The jump table of 0xAF91C0 (0xAF930C) was read in the exe and added as raw data to the blind input, with eight helper bodies. No code in `native/` or `mods/` uses the five addresses; docs/25, docs/26 and docs/412 mention 0x937100 (as ScriptState_SaveSections) and docs/370 mentions 0x936D70 [verified: grep]. No possible EA bug seen in these five bodies.

b12-8: frozen checksum right; blind second namer and a fresh judge agree on all five actions. The judge rejected two names, so these rows are unproven: 0xC20020 (proposal StiltedFoundationManager_FindNearestFoundation; nothing read shows that the returned value is a foundation) and 0x69F590 (proposal LightingBake_GetPriority; no evidence for either word). Both bodies are read and their actions are in local `b12-8/prop0.txt`; a new round needs a narrower name or evidence for the words (allocation or tag of the object, class of the object at +0x154), a new blind namer and judge, and the old CSV row taken out first, because `fin.py` refuses an address that is already there. Eight constants were read in the exe and added as raw data to the blind input, with four asked helper bodies. No code in `native/` or `mods/` uses the five addresses; docs/29 mentions 0xD79800, and docs/121, docs/122 and docs/handoff/duet-read3-4c-1218.md mention 0x5A22A0 [verified: grep].

b12-9: frozen checksum right; blind second namer and a fresh judge agree on all five actions. The judge corrected the action texts of 0x716070, 0xAC14D0 and 0xB58A60. The floats 0x11838DC (1e-7) and 0xF98964 (0.0) were read in the exe and added as raw data to the blind input, with 0x56CD70 and 0xD4B150 as helpers. No code in `native/` or `mods/` uses the five addresses [verified: grep]. No possible EA bug seen in these five bodies.

b12-10: frozen checksum right; blind second namer and a fresh judge agree on all five actions. The judge corrected the action text of 0xB58BC0 (wording only). Eight helper bodies, two floats and the two hash tables of 0xC24A90 (0x1076394, 0x107639C) were added to the blind input. No code in `native/` or `mods/` uses the five addresses [verified: grep]. The name check ran against the fetched `dev` branches of the other lanes.

b12-11: frozen checksum right; blind second namer and a fresh judge agree on all five actions, no corrections. The judge rejected one name, so this row is unproven: 0x589770 (proposal CommandService_RemoveGenerator; nothing read shows the word Generator). It needs a new round with a neutral name. Eight helper bodies were added to the blind input. The slots of 0x73CDF0 were read in vtable 0xFB2600 (+0x24 0x4A9B70, +0x30 0x4A6BD0, +0x40 0x4A85A0). No code in `native/` or `mods/` uses the five addresses [verified: grep].

b12-12: frozen checksum right; a fresh blind second namer and a fresh judge agree on all eight actions. The judge corrected no action, only the evidence note of 0x9B60C0: the object is the source manifest, not the destination one. The names of the new round claim only what was read: 0x589770 CommandService_RemoveNode, 0xC20020 StiltPartition_FindNearestMappedValue, 0x69F590 LightingSolverEntry_GetScaledProduct. The two weak draft words were settled: "Transform" was dropped from 0x93E470, and "DownloadContentManifest" of 0x9B60C0 is kept because the only caller allocates that object with a Manifest tag and builds it with constructor 0x9B5330. The float constants were added as raw data to the blind input, with helper bodies. The name check found none of the names on the naming branches fetched from `dev`. No code in `native/` or `mods/` uses the eight addresses [verified: grep].

## For the merge
- Merge only `docs/data/fn-names-new-lane12.csv` (60 rows) and this file. docs/51 and the shared CSV files are not changed here.
- Run the name check again against the merged table: other lanes may have added names since.
- docs/191 lists 0xD9AAF0 as a wrapper through which the Boehm heap grows. The body and its only caller 0xE51CEF (mono_arch_create_trampoline) show that it stores trampoline code instead [verified: disassembly]. That line needs a correction.
- docs/157 calls 0x626270 the child z setter. Two of its callers (0x69F5F0, 0x69FC20) store the result of 0x69F590 with it.

## Local tools
Tools in `game-copy/names2/b12-tools/` (local): `lane.sh` (source it: sets `$PY` and `$RUN`, goes to `names2`, `L ADDR..` prints listings), `pre.sh G` (freezes the proposals, makes the blind input, prints files that already have one of the names), `by.py ADDR:LEN` (bytes in the exe, hex), `fin.py G`, `push.sh`, `strs.py LO HI` (tags of all functions in a range) and `grepb.py ADDR REGEX [CONTEXT]` (matches in a full body); run the last two with `$PY -I -B C:/ts3wt/_names2-steam-1224/scripts/ixrun.py`. `ix.py s ADDR` prints nothing for code addresses. Raw listing with the register pushes: `$PY -I -B C:/ts3wt/_names2-steam-1224/rawd5.py ADDR LEN`. Read one batch per agent: helpers and callers of ten rows filled the context of the first agent.

## Possible EA bugs
- 0x580BF0 [verified: disassembly]: the three passes that should put look-at tasks in the order of mask bits 1, 2, 4 test `mask | bit` (0x580C7A, 0x580CAD, 0x580CE0) where `mask & bit` looks meant. The test is never zero, so the first pass takes every task and the other two do nothing. Effect [inferred]: the tasks run in list order, not in body part order. Not checked: whether the list is already in that order.
- 0xC88E10 [verified: disassembly]: when the source has 64 bits per pixel and the third argument is not 0, the function closes the reader and returns 0 without the call to 0x443AB0 that frees the header block on the normal path. Effect [inferred]: a leak of that block, unless the reader's close frees it. Not checked: whether such an image exists.
- 0xC88B30 [verified: disassembly]: it returns the last tested threshold, which can be the lower bound, one step below the smallest threshold that keeps the budget. Effect [inferred]: the count can be a little above the budget. It may be intended.
- 0x8272B0 [verified: disassembly]: the position used for the second list is set to zero once and not reset for each object. An object that is null or has no position component gets the position of the object before it, and its height is lowered a second time when it has the component of bit global 0x11ECF08. Effect [inferred]: a wrong place for that object in a group social. Not checked: whether the list can hold such an object.

- 0xAEF2B0 [verified: disassembly]: the average alpha of a paint layer counts only the points where that layer has alpha above 0. A layer that covers one point strongly beats a weaker layer that covers the whole triangle. Effect [inferred]: a wrong surface type at some terrain points. It may be intended.
- 0xAEB440 [verified: disassembly]: a side other than 1, 2, 4 or 8 has no case of its own; the row range then comes from the argument pointer and an unset stack slot. Not checked: whether a caller can pass such a side.

- 0x6321A0: not a bug. When the lot is not in the table it leaves the 16 bytes at record +0x20 as they were, but it sets record +0x10 to 0, so the writer 0x662A20 writes version 2 and skips those bytes. The earlier note here that an old value can be saved is refuted [verified: disassembly, checked by the main session].
- 0x7FD6E0 [verified: disassembly]: it sign extends each char to 16 bits, so a byte of 0x80 or more becomes 0xFF80 or more. Effect [inferred]: a wrong character in a state machine name that is not plain ASCII; none is known.
- 0x6AA9D0 [verified: disassembly]: only the first record of a group is tested for the wanted key. Later records with the same two 16 bit values are added to the group without a key test, and are marked used. Effect [inferred]: a side that belongs to another key can change the two offsets of a light sample. Not checked: whether two records with different keys can hold the same pair.
- 0xC20020 [verified: disassembly]: the nearest entry is not tested against the distance 3.0; 0xC1F4D0 collects whole cells (it shifts the coordinates right by 3), so the result can be farther away than 3.0. It may be intended.
- 0xA7E720, 0xA7E810 [verified: disassembly]: the result of the buffer lock is not tested. The vertex lock 0x619E80 returns null when the Direct3D buffer is missing or its lock fails; then the copy writes to a low address. Effect [inferred]: a crash while a lot's floor geometry is built, when the lock fails. It is lot drawing, not Sim code. Not checked: whether a lock fails in practice.
- 0xC24A90 [verified: disassembly]: 0xC2A470 returns null for a chunk outside the grid and the caller reads its first two fields without a test. Effect [inferred]: a crash in the terrain blend update for a bad chunk position. Not checked: whether a caller can pass one.
- 0x589770 [verified: disassembly]: the list walk has no end test, so a generator that is not in the list gives a call on a null object. Its callers seen so far are shutdown and unregister paths. Not checked: whether it can happen.
- 0xD9AAF0 [verified: disassembly]: the result of VirtualAlloc is not tested before the copy. Effect [inferred]: a crash when the 4 GB address space is full. Every stored trampoline also has its own VirtualAlloc, so it takes at least 64 KB of address space for a few bytes of code. Not checked: how many are made in a session.

## Area words [inferred], for docs/51 at the merge
- 0xC88B30 `TerrainOptimizer`: the word of docs/360 for the object. That doc calls the budget a triangle budget; the count compared is +0x1C, which starts at 4 per tile and grows by 1 per split, and +0x18 counts the triangles [verified: 0xC888F0, 0xC88590].
- 0xB70710, 0xB70850 `RectMergeUtil`: tag World/RectMergeUtil; their only caller 0xB70EB0 loops over rows.
- 0x580BF0 `LookAtManager`: tag Animation/LookAtTaskPtr; `Manager` is only a word for the object that holds the task list.
- 0x6F8890 `SceneModelInstance`: called on their own object by Renderer_SceneModelInstance vfunc07 and its destructor.
- 0x8272B0 `SocialPlacement`: its only caller 0x827430 is called only by ScriptCore.RouteManager::PlaceGroupSocialImpl; 0x8243E0 has the string Routing/SocialPlacementFootprints.
- 0x62F810 `PathPlanner`, `Lot`: the table at +0x48 is the one PathPlanner_Reset 0x635B70 empties, and 0x62EAB0 builds its entries with the lot graph constructor 0x62AA60. What the counted pointers are is not read.
- 0x7EB4B0 `SceneMgrWindow`: called only by Renderer_SceneMgrWindow_Renderable vfunc03 on the object at its +8.
- 0x93D360 `CASPartData`: its only caller 0x5B07B0 passes a vector with allocation tag CAS/PartDataResource/TempKeyList.
- 0xAEB440, 0xAEF2B0 `Terrain`: tag Lot/Terrain/PaintAlphaSumMap; only caller of 0xAEF2B0 is World_SurfaceTypeAtPoint.
- 0xB3CD00 `Placement`: called by Placement_CheckFootprintPart when a check fails and the byte at 0x11ECBC1 is not 0.
- 0xC05A30 `RoomManager`: 0xC07000 is called on a block with tag Lot/PartitionManager/RoomManager and gives the five maps at +0x80 the tag Lot/RoomManager/RoomMarkerSeedMap.
- 0x6D5D60 `ModelBuilder`: constructor 0x6D3E30 (Renderer/ModelBuilder); the index array at +0x15C is the one 0x6D45F0 fills for usage 2, read as texture coordinates.
- 0xB9D620 `RoofRenderer`: slot +0xC of the same vtables, 0xB9E3A0, has the tag LotRenderer/BaseRoofRenderer/SetupModelBuilder. `Atlas` is a word for the 5 x 5 cells; no texture was read.
- 0xAD9670 `LotEditErrorList`: constructor 0xAD8670 has the tags World/LotEditErrorList/ErrorSet, CodeMap, PositionMap and BlockerMap. The older name of 0xAD94A0, Lot_InsertPlacementEntry, does not fit these tags.
- 0x46EA90 `DxtColorSet`: its only caller 0x470800 picks 0x46E970 for one color and 0x46EC00 for more, with the output block + 8, as a DXT color block encoder does; no string or tag was seen.
- 0x6321A0 `PathPlanner`, `PersistentLotRoutingData`: its caller 0x82C820 gets the record from 0x82C490, which allocates it with tag Routing/PersistentLotRoutingData. The two 64 bit values come from items of the vector with tag Routing/PathPlanner/mPortalList; which portals they are is not read.
- 0x668F20 `QuadLeaf`: the counterpart of QuadLeaf_AddEntry 0x667BA0 on the same fields.
- 0x7D8E10 `ResourceSystem`: the project name of 0x72F1C0 is ResourceSystem_Get (docs/41); that the maps are name maps comes from the callers, which use the result as a string.
- 0x7FD6E0 `StateMachine`: tag SACS/StateMachine/HashToString/16-bit-copy.
- 0x85ABA0 `AvoidanceAgent`, `LargeAnimalOrBoat`: its only caller 0x85C590 is called only by ObstacleAvoidance_B 0x85D980. That 0x200, 0x400 and 0x600 are horse, dog and deer, and that the low bits are ages, comes from memory of the script flags and was not read here.
- 0x936D70, 0x937100 `SaveSectionSet`: 0x937100 writes one section per handler; World_SaveLots 0xC62860 and WorldManager_LoadLots 0xC678D0 are the callers.
- 0xAA81E0 `FloorThicknessLODCreator`: its only caller 0xAA82B0 is called only by vfunc06 of Lot_LODCreationManager_FloorThicknessLODCreator.
- 0xC31980 `TerrainTexturePool`: the object is allocated with tag Terrain/TexturePool in 0xC7E5C0; the textures have tag Terrain/MediumLODRTT.
- 0xD79800 `ScriptHost`: its only caller 0xD798F0 uses ScriptHost_HandleMapLookup on the same two maps. That the list at +0xC04 holds objects to leave out is read; why they are left out is not.
- 0xC20020 `StiltPartition`: tag Lot/StiltedFoundation/StiltPartitionData of the temporary map in the body. What the returned value points to is not known.
- 0x69F590 `LightingSolver`: its caller 0x69FC20 is called in 0x6A88B0 (tag Lighting/LightingSolver/mRoomsNeedingPolling) on the values of a hash map. The meaning of the float is not known.
- 0x6AA9D0 `LightingCell`, `Edges`: the caller 0x6A3500 gets the object from Grid2D_GetCell and passes each entry on to Lighting_LightingOccluder_2.
- 0x6FA950 `SceneNode`: constructor 0x6FA880 (Renderer_Scene_SceneNode_ctor) gives the vector at +0x20 the tag Renderer/SceneNode/Objects; the values are the object indexes that 0x6E4920 reads at object +0x34.
- 0x716070 `SpeedTreeRenderer`: tag Renderer/SpeedTreeRenderer in the constructor 0x716E60.
- 0xA7ED80 `FloorFeatureGeometry`, `CutoutInfos`: tag LotRenderer/FloorFeatureGeometry/cutoutInfos of the vector in 0xA816E0. The same code could serve another vector of the same record.
- 0xAC14D0 `Lot`: it calls Lot_UpdateObjectSceneNode on its own object.
- 0xB58A60 `PolygonTriangulator`: callers are below World_TriangulatePolygon; that the code follows Seidel's triangulation comes from memory of that algorithm, no source was compared.
- 0xC24A90 `TerrainBuilder`: 0xC80550 allocates the object at +0x68 with tag Terrain/TerrainBuilder. `ColorAndBlendMaps`: the parameter hashes are FNV-1 of colormap, colormap2, blendmap and blendmap2 [verified: computed].
- 0xCC94A0 `UserToolObject`, `ErrorMap`: caller 0xCCB030 has the tag World/UserToolObject/keysToRemove; caller 0xCC99C0 passes node +0x28 to LotEditErrorList_AddErrorsFrom.
- 0xA7E720, 0xA7E810 `FloorFeatureGeometry`: their only caller 0xA816E0 has the tag LotRenderer/FloorFeatureGeometry/cutoutInfos; 0xA80F70 fills the entries and counts they use.
- 0xB58BC0 `LocateEndpoint`: the shape fits the point search of Seidel's triangulation, from memory; no source was compared.
- 0x589770 `CommandService`: the object is the sub object at +0x10 of the CommandService (0x5898A0, getter 0x589610). What the nodes are is not known.
- 0x9395F0 `ObjectService`: callers take the object from ObjectService_Get 0x938B50.
- 0x9B60C0 `DownloadContentManifest`: tags Scratch/DownloadContent/CopyPackageContents/srcManifest and srcKeyList in the only caller.
- 0xD9AAF0 `MonoTrampoline`: only caller 0xE51CEF in mono_arch_create_trampoline.
- 0x93E470 `StreamReader`: a word for the object with the stream at +8, the byte order at +0x10 and the ok byte at +0x14. The records are 12 dwords, or 4 and 3 in old versions; a matrix, or a rotation and a position, would fit, but nothing read shows it.

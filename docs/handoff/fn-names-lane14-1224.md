# Function names, lane 14: handoff (2026-12-24)

Branch `feature/fn-names-lane14-1224`, base 2f6ed37968. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 14 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane14.csv`. Local work files are in `game-copy/names2/b14-1`, `b14-2` and so on (ignored).

## Status
Done: 60 of 60 rows judged, 58 named, 2 unproven (0x6DAE30, 0x93B8F0), 0 left. Ready to merge. The listing (`ix.py d`) and the blind input (`b44/bl.py`) work here and open files of this worktree only [verified: file audit].

## Notes for the merge
- Take `docs/data/fn-names-new-lane14.csv` (60 rows, 58 with a name) and this file; the branch changes no other file.
- Before the merge, run the name check again: lanes 5, 6 and others may have added names after 2026-12-25 00:10 PHT.
- Copy the area words below to docs/51 as inferred. The two unproven rows stay without a name; the neutral names from the judge are in the list below and are not proven by a second blind reading.
- Possible EA bugs are at the end of this file. None of them is a crash risk for clouding or far Sims as far as the static reading shows.

## Working notes
- `b14-tools/dw.py ADDR:N` (local, run it with `$RUN`) prints N dwords of data, for jump tables and constant tables; give the judge those tables too.
- Use neutral names: both unproven rows (0x6DAE30, 0x93B8F0) failed only because a word in the name was a guess, the actions were agreed.

## Comparison with our own code (step 6)
- b14-12 (5 rows): no address of these rows is used in the 380 files [verified: search].
- b14-8 and b14-9 (10 rows): no start address is used in the 380 files. `castrim.cpp` and `memdiag.cpp` describe the same map layout (buckets +4, count +8, node value +0x10, next +0x18) that 0xAD3EA0 and 0xAD4590 walk.
- b14-5, b14-6 and b14-7 (15 rows): `nat.py` searched the 380 source files of `native/ts3native` for constants, as address and as offset from the image base. No row's start address is used there, so our code neither supports nor contradicts these names [verified: search]. 0x00838B90 in `ts3addr-ea169.h` is an address in the EA app build (the partner of Steam 0x00839E60), not this row. The other hits were read only as search lines; the ones checked belong to neighbouring functions, such as 0x00654110 and 0x00741230.
- `nat.py G..` in `b14-tools` does this for the next batches; hits marked `+0` are the ones that matter. It searches 0x300 bytes from the start of each row, so later hits can be other functions.
Two batches at once work well: one blind namer and one judge for both (about 30k tokens each).
`b14-tools/cx.py [-N] ADDR..` prints, for up to 5 callers of a function, the caller, its strings and N characters before the call. The `ts3-lean` agent type works for the blind namer and the judge (about 30k tokens each).
Order of work: read the bodies, freeze `prop0.txt` in `prop0.sha`, blind namer (reads only `C:/ts3wt/_blind14/bG/in.txt`, writes `out.txt` next to it; copy that to `b14-G/blind/out0.txt`), `uniq.py G`, fresh judge with `judge.md`, `corr.txt`, `fin.py G`, this file, `push.sh`.
For a large callee give `b44/bl.py` its address as an extra argument, then the blind namer sees that body.
`uniq.py` needs more than 150 seconds: a shorter `timeout` ends in an AssertionError that is not a real result.

Local helpers in `game-copy/names2/b14-tools/` (ignored): source `lane.sh` first (sets `$RUN`, `L ADDR..` prints listings); `uniq.py G` checks that the names of a batch are free on all naming branches after a `git fetch` (about 3 minutes, run it in the background); `judge.md` is the judge's task; `fin.py G` adds the batch to the CSV (`corr.txt` for corrected actions, `reject.txt` for rejected rows); `ho.py` edits this file; `push.sh "message"` commits the two lane files and pushes to dev. Tell the blind namer that its input file already exists, else it may wait for it.

## Batches
| Batch | Rows | Proven | Unproven |
|---|---|---|---|
| b14-1 | 0x620EB0, 0x5ABED0, 0x40F600, 0x663FE0, 0x7170D0 | 5 | 0 |
| b14-2 | 0x6C51C0, 0x6C4FC0, 0x6C4BE0, 0x58C4F0, 0x665950 | 5 | 0 |
| b14-3 | 0x6659D0, 0xA5B8E0, 0xB85A20, 0xC17800, 0xC713C0 | 5 | 0 |
| b14-4 | 0xC8C8B0, 0xB50770, 0xC0BFB0, 0x6DCDB0, 0x7636E0 | 5 | 0 |
| b14-5 | 0xA93950, 0xEA2B30, 0x569160, 0x94C820, 0x581840 | 5 | 0 |
| b14-6 | 0x60ED00, 0x653F80, 0x741000, 0x741060, 0x838A00 | 5 | 0 |
| b14-7 | 0x838B90, 0x9BF2B0, 0xA60AA0, 0xB05C70, 0xCAC000 | 5 | 0 |
| b14-8 | 0xA69440, 0x9D13C0, 0x68F330, 0x6A3C90, 0x6DAE30 | 4 | 1 |
| b14-9 | 0x6DEA70, 0x93B8F0, 0xABC730, 0xAD3EA0, 0xAD4590 | 4 | 1 |
| b14-10 | 0xBE8D00, 0xC4F670, 0x757460, 0x88A5B0, 0x6FD930 | 5 | 0 |
| b14-11 | 0x934800, 0xB03030, 0x5660C0, 0x627470, 0x751370 | 5 | 0 |
| b14-12 | 0x83D600, 0x988D70, 0xCEAEF0, 0x726BA0, 0xB62650 | 5 | 0 |

## Area words [inferred], for docs/51 at the merge
- 0x663FE0 `RoutingQuadTree`: the list puts it in the routing area and it uses the QuadCellPos functions; its only caller 0x6674F0 was not read.
- 0x6C4FC0, 0x6C4BE0 `LevelSetMap`: 0x6C4BE0 calls the function for 12 parts with an index from -4 to 7, which looks like the building levels; nothing in the bodies says so.
- 0x665950 `LotQuadTreeMap`: from the callers 0x666A40 and 0x666E30.
- 0x6659D0 `LotQuadTreeMap`: from the caller 0x666A40.
- 0xA5B8E0 `PoolManager`, `Pools`: from string tags at the callers 0xB6B2E5 and 0xA7AF69; the blind namer read the nodes as lots.
- 0xC17800 `TimeOfDayKeys`: the caller at 0xC17B91 reads the value timeOfDay before the call.
- 0xC8C8B0 `Catalog`: the caller at 0xCDD93D passes the singleton [0x11ED034], which docs/08 calls World/Catalog; the kind of product in the list at +0x1C4 is not known.
- 0xB50770 `LotPartition`, `Old`, `BelowGround`: the caller 0xB523C0 (string tag Lot/PartitionManager/TriangulationContents) calls it only for a version below 0x0A; the function only takes edges with a negative level. `WallPattern` is from the type number 0x515CA4CD.
- 0xC0BFB0 `Sea`: string tag Misc/Sea in the caller 0xC622D0.
- 0x6DCDB0 `SceneModelResources`: callers pass the member at +0x210 of a scene model. `FinishLoading`: that slot 16 of [0x11D3C84] waits for a pending load is taken from the loop condition only.
- 0x7636E0 `RoutingDestination`: the caller 0x763B30 uses it for all four destination classes.
- 0xEA2B30 `MonoRemoteClass`: the caller is RealProxy.InternalGetTransparentProxy; looks like mono_remote_class, but the Mono source was not compared.
- 0x569160 `ClipController`: 0x569D90, slot +0x38 of the vtable 0xFC1B48 (docs/22), calls it; `Binding` is our word for the record.
- 0x60ED00 `StateStack`: string tag Services/Device/StateStack in the caller Device_Create, and the state pop 0x60FCE0 restores the same dwords; that they are masks of changed states is a guess.
- 0x653F80 `LotEdgePortalSort`, 0x741000 and 0x741060 `ResolutionList`: from the callers LotEdgePortals_Sort and DeviceConfig_GetResolutionList.
- 0x838A00 `VoronoiSiteSort`: 0x838B90, run after the sort, has the layout of the edge list in Fortune's Voronoi program; the source was not compared.
- 0x838B90 `VoronoiEdgeList`: the same evidence as 0x838A00; the blind namer saw a list with hash slots and two end nodes, not Voronoi.
- 0xA60AA0 `UserToolWallpaper`: string tag World/UserToolWallpaper in the only caller 0xA61AE0; that the pointer is a job comes from our names of the callees.
- 0xB05C70 `Lot_HasGroundPinningObjects`: from the string tag in the body; Sim, model and footprint for the three component bits are from our notes.
- 0xCAC000 `DeckFoundation`: string tag UserTool/DeckFoundation/CanPlaceDeckFoundation in the only caller 0xCADB10. The blind namer called the second case a line; the judge and the iterator bodies 0xAF8BE0 and 0xAF88D0 show a turned rectangle (two side lengths, two counters).
- 0x94C820 `Complate`: from the name of the callee CasPreset_BuildFromComplate 0x5BFAB0.
- 0x581840 `AnimNamespaceMap`: string tag Animation/NamespaceMap; `NameHash` from the hashes that the caller 0x583050 passes.
- 0xA69440 `RenderMessageRef`: the callers are the message handlers of four render managers (fence, floor, modular stairs, stilted foundation).
- 0x9D13C0 `DownloadContentSheet`: node tag scratch/DownloadContent/XMLSpreadSheetNode in 0x9D0BE0 and the tag of the caller 0x98E7B0.
- 0x68F330 `Drawable`, `ShaderVariant`: the caller 0x696AE0 passes the result to ShaderSet_SetCurrentTechnique, 0x68FD80 passes the drawable; the blind namer (low) agreed on the action but had no area.
- 0x6A3C90 `LightingSolver`: LightProfileReporter calls at the end and the callee LightingOccluder 0x6A31D0; that the blind namer read lights too is not separate evidence.
- 0x6DEA70 `StateNotifier`: 0x6C9760, 0x6C9970 and 0x6DB190 call it on the member at +0x28 of a resource; the class name is our word.
- 0xABC730 `Lot`: 0xACF040 and 0xACF080 use it to shrink the level range of a lot. That the records at 0xB48650 and 0xB485C0 are rooms is not shown.
- 0xAD3EA0, 0xAD4590 `LotKeyUseTable`: the member at +0x2D4 of a lot, used by Lot_SaveLayers 0xAC5E30; `UseCounts` from the increments of node+0x10 in 0xAD4250 and 0xAD44A0 (found by pattern, not read in full).
- 0x93B8F0 (unproven): the action is agreed, "save fallback" is not shown. Neutral name from the judge: `ObjectKey_GetLinkedKeyForSave`.
- 0x6DAE30 (unproven): the action is agreed, only "sort key" is not shown. Neutral name from the judge: `Model_SetDrawableFlagCodes`. Reading who uses the word at +0x7C of a drawable would settle it.
- 0xBE8D00 `RoofRenderManager`: its callers 0xBEF790 and 0xBF10C0 belong to the lot renderer's roof part; `ResourceKey` from the lookup in the callee 0xB9EA90.
- 0xC4F670 `Key56`: the key size is from the callers 0xC50E80 and 0xC517D0.
- 0x6FD930 `Renderer_SceneObject`: the vtable 0xFF9D00 is also set by 0x6FD710.
- 0xB03030 `Lot`: +0x2AC and +0x2E8 are members of the lot (docs/38 and the routing docs); what the key at +0x78 names is not known, so the name keeps the offsets.
- 0x5660C0 `AnimTrack`: the only caller 0x566960 is slot +0x34 of the vtable 0xFC1AB8, whose slot +0x0C is Track_Evaluate.
- 0x627470 `LotQuadTree`: from 0x667920 and 0x667B10 (docs/94, docs/98).
- 0x83D600 `AnimationStyleDefinitionVector`: from our name of the element destructor 0x754060; the caller 0x83F2A0 is the assign function of a vector with elements of 0x7C bytes.
- 0x988D70 `DownloadContentEntry`: the only caller 0x98A490 is slot 12 of DownloadContent ContentManager; `Keys`: that the 16 bytes are a resource key is from the size and the use only.
- 0xCEAEF0 `PresetList`: string tag World/UserTools/UserToolHost/PreparePresetList in the only caller 0xCEB080; `Stable` from the merge 0xCE95C0, which takes from the second half only when the compare function is true.
- 0x726BA0 `ResourceContext`: string tag ResourceLoad/AsyncFactory/Context in the constructor 0x7263C0 and the caller 0x726DB7; docs/39 has it as the function that parses child keys.
- 0xB62650 `Pond`: string tags Pond in 0xB5E810, Misc/Pond/QuadLookup in 0xB625E0 and Misc/Pond/vertexBinSorter in 0xB62000.

## Possible EA bugs
- 0x726BA0: the size check computes 0x14 + 16 * total + 8 * count in 32 bits without an overflow test, and the chunk offsets and sizes are stored without a check against the data size [verified: disassembly]. Only a damaged resource could make it read past the data. It runs when resources load, so also for far Sims' resources, but valid files are not affected: no risk from clouding itself [inferred].
- 0xB62650: the counts of the 0x28-byte records and of the quad lists are used without testing the reader's ok byte and without an upper limit [verified: disassembly]. Only a damaged pond record matters; not related to Sims [inferred].
- 0x757460: it does not test the object from 0x7692B0 (the script host's world) for 0 before it uses it [verified: disassembly]; whether that can be 0 here is not checked. With a spec array of fewer than 4 dwords it allocates both arrays but neither stores nor frees them, a small leak [verified: disassembly]. It keeps the spec count only and does not compare it with the object count, so a shorter object array could be read past its end [inferred: the reader was not looked at]. Only the script function Route_BeginFollowingRouteAnimationSpecMult calls it.
- 0x663FE0 and its twin 0x6641B0: the stack has room for 13 cells (0 to 12), but the check before going one level down is `index < 13`, so index 13 passes and the next child cell would be written over the saved return address [verified: disassembly]. Checked on 2026-12-24 by static reading: the walk goes up to 3 virtual levels below a real leaf, so it needs a real leaf at depth 10, which means a lot side of at least 509 tiles (511 for dive lots). A 64 x 64 lot reaches index 10 at most, 2 below the last valid one, and the world has no such tree. So no risk for clouding or far Sims. The same check stands in a third copy at 0x663F92 (in 0x663E20). A damaged or hand-made lot of that size is not excluded [inferred].

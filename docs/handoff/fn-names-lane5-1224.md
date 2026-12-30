# Function names, lane 5: handoff (2026-12-24)

Method: `docs/handoff/fn-names-outward-1224.md`. Rows: `docs/data/fn-names-new-lane5.csv`, 5 per batch in the group order of `docs/data/fn-lanes-new.csv`. Working folders `game-copy/names2/b5-1`, `b5-2` and so on (ignored).

## Batches
- Batch 1 (groups 1 and 2, 5 rows): 0xAE1200, 0xAE14A0, 0xAE13F0, 0xAE1310, 0x892C30. All proven. Frozen checksum right, blind second namer and a fresh judge agree on all five actions; the judge's wording corrections are in the comments.
- `bl.py` works on this laptop: no name of ours in the blind input (only `thunk_memset`, which it keeps on purpose).
- None of the five addresses is used by code in `native/` or `mods/`.
- Batch 2 (groups 2 to 4, 5 rows): 0x99C9C0, 0x9848B0, 0x984970, 0xAED3C0, 0xAED030. All proven, same checks. Four action texts were corrected by the judge; no name changed. No code in `native/` or `mods/` uses the five addresses.
- Batch 3 (groups 5 to 8, 5 rows): 0xB1C760, 0xEC5090, 0x82D090, 0x82CED0, 0xBE91F0. All proven, same checks, no corrections. No code in `native/` or `mods/` uses the five addresses.
- Batch 4 (group 9, 5 rows): 0xD61000, 0xD61060, 0xD4B950, 0x99B2E0, 0xD4F440. All proven, same checks. The judge corrected the action of 0xD61060. No code in `native/` or `mods/` uses the five addresses.
- Batch 5 (groups 10 to 12, 5 rows): 0x718CB0, 0xA55590, 0xA55730, 0xA55670, 0xB03750. All proven, same checks. The judge corrected the actions of 0x718CB0 and 0xB03750. No code in `native/` or `mods/` uses the five addresses.
- Batch 6 (groups 12 to 15, 5 rows): 0xB035E0, 0xB49CD0, 0xB71B40, 0xC1B450, 0xC1C840. All proven, same checks. The judge corrected the actions of 0xB035E0 and 0xB71B40, and the name of 0xB49CD0 (`HashTable`, not `HashMap`: the node has no room for a value). No code in `native/` or `mods/` uses the five addresses.
- Batch 7 (group 15, 5 rows): 0xC1C3E0, 0xC1B540, 0xC1C390, 0xC1BE80, 0xC1BA50. All proven, same checks. The judge corrected the action of 0xC1BE80. No code in `native/` or `mods/` uses the five addresses.
- Batch 8 (groups 15 to 17, 5 rows): 0xC1BAB0, 0xC1B320, 0xC1B670, 0x736420, 0xA6A040. All proven, same checks. The judge corrected the action of 0x736420. No code in `native/` or `mods/` uses the five addresses.
- Batch 9 (groups 17 to 20, 5 rows): 0xA69F80, 0xA69E90, 0xB67AF0, 0x4EC6D0, 0xCE60E0. All proven, same checks, no corrections. No code in `native/` or `mods/` uses the five addresses.
- Batch 10 (group 21, 5 rows): 0xD8A180, 0xD89F20, 0xD8A130, 0xD8A470, 0xD8A200. All proven, same checks, no corrections. No code in `native/` or `mods/` uses the five addresses.
- Batch 11 (groups 21 to 24, 5 rows): 0xD8A300, 0x95B460, 0x4AA730, 0x4AA620, 0x741DD0. All proven, same checks, no corrections. 0xD8A300 got its address as a suffix after the check, because 0xC1B540 already has the name `HashMapNode14_CopyConstruct`. No code in `native/` or `mods/` uses the five addresses.
- Batch 12 (groups 25 to 28, 5 rows): 0x4B0280, 0x4B0330, 0x4E6D10, 0x66DA70, 0x7692E0. All proven, same checks, no corrections. The blind input also gave the values of the two float constants that 0x66DA70 uses. No code in `native/` or `mods/` uses the five addresses.
- Total: 60 proven, 0 unproven, 0 rows left. Lane 5 is done.

## Next
Nothing left in this lane. The merge is for the Alienware.

Helpers outside the repo, in `C:/ts3wt/_names2-steam-1224/`: `lane5.sh` (source it: sets `$RUN`, `L ADDR..` prints listings), `judge5.md` (task text of the judge), `fin5.py G` (adds batch G to the CSV; corrected actions from `corr.txt`, rejected rows from `reject.txt`). `ho5.py` replaces text in this handoff (stdin: old, a line `=>`, new; blocks split by a line `@@`), `push5.sh "message"` commits the two lane files and pushes to dev. `rawd5.py ADDR LEN` (run from `names2` with `$PY -I -B`) prints the raw listing with the register pushes, needed to number stack arguments. The judge's corrected actions go in `corr.txt` as `ADDRESS|ACTION`. The blind namer gets a copy of `in0.txt` as `C:/ts3wt/_blind5/bG/in.txt`, so that it sees no other folder.

## Possible EA bugs
- 0x99C9C0 [verified: disassembly]: when the text does not fit, the grow path has no allocation. It copies to address 0 (0x99CA24 pushes 0 as the target) and stores 0 as the string begin. Effect [inferred]: a write to address 0, so a crash, when a caller appends more than its buffer holds.
- 0x892C30 [verified: disassembly] calls it with a 16 byte stack buffer for the string of each telemetry record, and the copy is not used. A record string of 16 characters or more would take that path when the log is cleared. Not checked: how long these strings can be, and whether records are ever added.

- 0x4EC6D0 [verified: disassembly]: the path join has no size limit. Its caller 0x4A3BD0 gives it a stack buffer of 260 characters (0x208 bytes) that lies directly below the buffer of the file name it is copying. Effect [inferred]: a directory plus file name of 260 characters or more overwrites the name while it is read, and possibly the stack. Not checked: whether such long paths can reach it, and the other seven call sites.

## Area words [inferred], for docs/51 at the merge
- 0x892C30 `TelemetryLog`: 0x892CD0 works on the same object and allocates its stream with the tag `Misc/Network/Telemetry/fileStream`.
- 0xEC5090 `StateController`: its only caller 0xEC5340 is a method of Misc_GameState_StateController.
- 0x718CB0 `SwarmObject`: called by virtual functions of Renderer_SwarmObject (vtable 0xFFC0D0) on their own object. That virtual +0x40 of the effect hides it is also inferred.
- 0xB03750 `Lot`: 0xADD740 calls Lot_WorldToLocal 0xAB88A0 on the same object.
- 0xD61000 `ThumbnailExportNotifier`: same object layout as 0xD61060, which allocates with the tag `Scratch/DownloadContent/ThumbnailExportNotifier/thumbRes`.
- 0xD4B950 and 0x99B2E0 `Thumbnail`: 0xD61060 uses their results as the key of a thumbnail resource.
- 0xB1C760 `ModularStairsMap`: called by 0xB1E850, the destructor of Lot_ModularStairsManager.
- 0xB035E0 `Lot`: called by World_LotIsEmptyImpl 0x78A700.
- 0xB71B40 `WorldRoad`: slot 15 of the abstract vtable 0x106EDF0 and of the RoadBridge vtable 0x106EDA8.
- 0x736420 `ResourceSystem`: called by vfunc02 0x7391A0 and by the deleting destructor 0x737040 of Services_ResourceSystem.
- 0xC1C840 `StiltedFoundationMap`: called by 0xC1D6B0, the destructor of Lot_StiltedFoundationManager.
- 0xC1BE80 `StiltedFoundationManager`: it walks the same table (+0x1C, next at +0x78) that this destructor frees.
- 0x95B460 `Transform` and `AttachToSlot`: it ends in 0x95A360, which our docs call Transform_AttachToSlot, and the script call IC_Slots_AttachToSlotImpl reaches that function through it.
- 0x741DD0, not in the name: the object may be the table of trace helpers of the EATrace library. Only the shape of the objects points to that; no string was found.

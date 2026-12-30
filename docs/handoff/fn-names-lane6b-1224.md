# Function names, lane 6b: handoff (2026-12-24)

Branch `feature/fn-names-lane6b-1224`, base 76b491f60a. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 6 of `docs/data/fn-lanes-new.csv`, groups 17 to 23 only (21 rows, 0xB0FD20 to 0x4B1A50; group 17 has 9). Groups 1 to 16 (39 rows) stay with lane 6. Names go in `docs/data/fn-names-new-lane6b.csv`. Local work files are in `game-copy/names2/b6b-1`, `b6b-2` and so on (ignored).

## Way of working
- Batches of 5 in group order: `prop0.txt` frozen with `prop0.sha`, blind input made by `b44/bl.py`, a fresh blind namer, a fresh judge who writes `judge.txt`.
- Local helpers in `game-copy/names2` (ignored): `. ./env.sh` gives `L ADDR..` (listing plus callers) and `R ADDR LEN` (raw listing with pushes); `judge6b.md` is the judge brief (give it the batch number); `python b6b-1/addrow.py N` writes the rows of batch N into the lane CSV; `bash b6b-1/push.sh "MESSAGE"` commits the two lane files and pushes.
- Print less per call than the first agent did: two batches took it to about 112k tokens of context.

## Batches
| Batch | Rows | Proven | Unproven |
|---|---|---|---|
| 6b-1 | 0xB0FD20, 0x6296F0, 0x627FC0, 0x652500, 0x6280C0 | 5 | 0 |
| 6b-2 | 0x6576E0, 0x627F60, 0x6294A0, 0x813290, 0xB5E3F0 | 5 | 0 |
| 6b-3 | 0xB5E350, 0x576C30, 0x4D8E80, 0x59D1E0, 0x93C460 | 5 | 0 |
| 6b-4 | 0x985250, 0x985370, 0x4B16A0, 0x4B1710, 0x4B19C0, 0x4B1A50 | 6 | 0 |

All 21 rows are done: 21 proven, 0 unproven.

- 6b-1: namer and judge agree on all five actions. The judge first refused the frozen name of 0xB0FD20, `PolygonFloat2_Transform`, because the body shows no polygon, and suggested `VectorFloat2_TransformByMatrix3x3`; the same judge then passed that name. The CSV has the new name; the frozen proposal was not changed (`b6b-1/rename.txt`, read by `addrow.py`).
- 6b-2: namer and judge agree on all five actions. 0x6576E0: the CSV has the corrected sentence about the moved range (the old last element is copy constructed, not assigned).
- 6b-3: namer and judge agree on all five actions. The CSV has corrected sentences for 0xB5E350 (the untested bounds are those of the given start record; no backtracking) and 0x59D1E0 (the loaded object is also released when the load call returned false).
- 6b-4: namer and judge agree on all six actions, as proposed. `Node18` and `Node28` are the sizes passed when a node is freed [verified: disassembly].
- `Node60` in 0x6296F0 and 0x627F60 is the smallest node size that fits the next pointer at 0x5C; the allocation was not read [inferred]. The same holds for `Node20` in 0x576C30 (next pointer at 0x1C).

## Uses in our code
Batches 6b-1 and 6b-2: a search of `native/ts3native` for the 10 addresses finds no hook or call [verified: search]. docs/671 says that 0xB0FD20 transforms a polygon, which fits the body.

- Batch 6b-3: no hook or call in `native/ts3native` either [verified: search]. docs/25 lists 0x576C30 as a hash lookup, which fits. The placeholder names of 0xB5E350, 0x576C30 and 0x4D8E80 in the symbol CSV (`Pond_GeometryGenerator_Stack__h1`, `CAS_KeyListAdapter__h19`, `DeviceConfig_Init__h12`) only name a parent and do not fit the bodies.
- Batch 6b-4: no hook or call in `native/ts3native` [verified: search].

## Inferred area words (for docs/51 at the merge)
- `WorldGrid` in 0xB5E3F0: from the lane's area word (world). That the returned number is a record index is read from the caller 0xB5FA00, which passes it to 0xB5E350.
- `CellGrid` in 0x813290: from its caller 0x813450, which visits the cells around one cell, row by row.
- `World` in 0xB5E350: from the lane's area word and the caller 0xB5FA00.
- `NameGuidMap` in 0x59D1E0: from the string `ResourceLoad/NameGuidMap/KeyList`, the allocator name of its key list.
- `ContentManager` and `SuperBundle` in 0x985250 and 0x985370: from the string `Scratch/DownloadContent/ContentManager/superBundleResList`, the allocator name of their key list. What the flag byte read by 0x985370 means is not known.

## Possible EA bugs
- 0xB5E3F0 lets an index equal to the record count through (`jg` at 0xB5E4E8, not `jge`) [verified: disassembly]. The caller 0xB5FA00 passes the index on to 0xB5E350, which reads that record, so it would read one record past the end [verified: disassembly]. That the grid ever holds such an index is not known [inferred].
- 0x813290 follows the next ids without a limit, so a damaged chain that never comes back to its start would loop forever while the output grows [inferred, not seen in game].
- 0x59D1E0 copies the hash table from address 0x28 when the load call returns true but the loaded object or its interface 0x15991A1F is null, which would crash in 0x93C460 (0x59D2AC, 0x59D32C) [verified: disassembly]. That a load ever ends that way is not known [inferred].

## Next
The lane is closed. Next is the merge on the Alienware: the CSV, and the area words above for docs/51.

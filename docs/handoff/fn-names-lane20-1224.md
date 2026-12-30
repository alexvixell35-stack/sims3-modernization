# Function names, lane 20: handoff (2026-12-24)

Branch `feature/fn-names-lane20-1224`, base 83f84fa114. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 20 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane20.csv`. Local work files are in `game-copy/names2/b20-1`, `b20-2` and so on (ignored).

## Status
20 of 60 rows done: 19 proven, 1 unproven (0x66A380). Next is batch 5 (`b20-5`): 0xAE4E80, 0x7583D0, 0xA79720, 0x6F5EF0, 0x6F5C40. Its listing is made (`b20-5/l0.txt`), but there is no proposal. Listings of batches 6 to 8 are made too.

## Batches
| Batch | Rows | State |
|---|---|---|
| 1 | 0x631010, 0x983B20, 0x9839F0, 0x669D80, 0x662F00 | done, 5 proven |
| 2 | 0x669D40, 0x669FB0, 0x66A380, 0x663260, 0x84F560 | done, 4 proven, 1 unproven |
| 3 | 0x66D5A0, 0xB04DD0, 0xB04F40, 0x9C35B0, 0x7DF3D0 | done, 5 proven |
| 4 | 0x829EC0, 0x9A02CE, 0x9A0100, 0x981CD0, 0x85A280 | done, 5 proven |
| 5 | 0xAE4E80, 0x7583D0, 0xA79720, 0x6F5EF0, 0x6F5C40 | not started |
| 6 | 0x58E510, 0xB198D0, 0x776ED0, 0x776F80, 0x776B20 | not started |
| 7 | 0x7FC530, 0x4B25B0, 0x7320D0, 0x74BFB0, 0x7921E0 | not started |
| 8 | 0x791F60, 0xC12380, 0x6E1870, 0xA62AE0, 0xB68E40 | not started |
| 9 | 0x701DD0, 0xAA1FD0, 0x59A470, 0xA6DA80, 0x97F910 | not started |
| 10 | 0xAAA550, 0x854A80, 0x5A77B0, 0x76C5E0, 0x76C2A0 | not started |
| 11 | 0x782AA0, 0xB10A30, 0x6B7360, 0x706610, 0x976B10 | not started |
| 12 | 0xB388E0, 0xC2FD50, 0xEC5F90, 0x9A9030, 0x9A9070 | not started |

## Local tools
`game-copy/names2/b20-tools/` (ignored, copied from lanes 13 and 14 with the paths changed). Source `lane.sh` first: it sets `$RUN` and `L ADDR..` prints listings with callers. `cx.py -300 ADDR..` prints the code around the calls, `dw.py ADDR:N` data, `nat.py G` our uses, `uniq.py G` checks that the names are free (over 2 minutes, run it in the background after a fetch), `fin.py G` adds a batch to the CSV, `push.sh "message"` commits the two lane files and pushes to dev. `judge.md` is the judge's task. The blind namer reads only `C:/ts3wt/_blind20/bG/in.txt` and writes `out.txt` next to it. The script paths in `game-copy/names2` pointed to a folder that does not exist here; that is corrected.

## Batch 1
- All five agree on the action. 0x669D80: the blind namer said that bits 11 and up of +0x20 stay unchanged; the listing copies them from the source, so the proposal stands [verified: disassembly].
- Our code in `native/ts3native` uses none of the five start addresses.
- Use: 0x631010 decides in the lot routing code whether a lot is rebuilt before its levels are saved (caller 0x63C690).

Run the scripts through `$RUN` (`$RUN b20-tools/cx.py ..`), not `$PY`: only `$RUN` finds capstone. Give `b44/bl.py` the callees that carry the meaning of a name as extra arguments; it adds only three small ones per target by itself.

## Batch 2
- 0x66A380 is unproven. The body only forwards to 0x66A220, and that body was missing from the blind input, so the second namer could not tell the meaning and the judge rejected the name. Proposal: `QuadTreeCellPos_GetParent`. The rerun with 0x66A220 as a helper is done (`b20-2b/blind/out0.txt`, low confidence): the second namer now reads the same steps (bits 8 and 9 of +0x20 as index, half the size, one level lower, +8 goes to the output), but calls the class a mip level. It is not judged, so the row stays unproven. Next: a fresh judge on `b20-2b` (`judge.md`); when it agrees, change the existing CSV row by hand, because `fin.py` only appends.
- The judge corrected the action text of 0x663260 and 0x84F560; the CSV has the corrected text.

## Batch 3
- 0x9C35B0: the blind namer called it an import, from the tag of the callee 0x9C2F50. The judge settled it as a removal: 0xB33200 finds the preset by name and removes that entry.
- 0xB04DD0: the kind 2 and the bit 55 are kept as numbers. Caller 0x954E60 sets the field +0x94 to 2 for the type name "Car".
- Our code in `native/ts3native` uses none of the ten start addresses of batches 2 and 3.

## Batch 4
- All five hold; the blind namer gave the same names for 0x9A02CE and 0x85A280. The judge corrected the action texts of 0x9A0100, 0x9A02CE and 0x85A280; the CSV has the corrected text.
- 0x9A02CE is not a function start: the function starts at 0x9A02B0 (callers 0x9AA268, 0x9AFB74, 0x9C02A5) and the start code jumps to 0x9A02CE [verified: disassembly]. Open: whether the merge should move the row to 0x9A02B0.
- Our code in `native/ts3native` uses none of the five addresses. The names were free on all `feature/fn-names*` branches, checked with `git grep -F` over `docs/data/fn-names*.csv` (3 s; use it instead of `uniq.py`, which fails).

## Area words for docs/51 [inferred]
- 0x829EC0 `RoutingWorld`, "surface type": from the caller 0x793A30 (World_GetFloorSurfaceTypeImpl).
- 0x9A0100 `DownloadContent_ExportRecord`: from the allocation tags in the callers 0x9A0180 and 0x9AEA40.
- 0x981CD0 `CameraPresetsManager`: from the tag Misc/Camera/PresetsManager in 0x981520.
- 0x85A280 `PathFollower`: our word, from the arithmetic; virtual slot +0x20 of vtable 0x10277D8 and of three more.
- 0x631010 `Graph`: +0x8C as the built flag comes from our earlier routing docs, not from this body.
- 0x662F00 `QuadTreeCellPos`: same field layout as 0x669D80 (+4, +0x14, +0x18, +0x1C); x and z come from the order of the pairs.
- 0x669D80 `QuadTreeCellPos`: caller 0x66B090 has the tag Routing/QuadTreeCellPos/parentFootprints.

- 0x669D40, 0x669FB0, 0x66A380 `QuadCellPos`, `QuadTreeNode`: field layout of the neighbours 0x669CB0 and 0x66A040.
- 0x663260 `LotQuadTree`: from the neighbour 0x663900.
- 0x84F560 `AnimatedSimBody`: allocation tag in the body; "slaves" also from its caller 0x955550.
- 0x66D5A0 `CatalogProduct`: the record comes from the catalog lookup 0xC8EC50.

## Possible EA bugs
- None found in batches 1 and 4.
- 0x84F560, null slave object: ruled out [verified: disassembly, 2026-12-25]: after 0x939560 the code tests the result (0x84F6E5) and jumps to 0x84F72A, past the call to 0x935770.
- 0x9C35B0: small leak, the buffer is not freed when the global [0x11EBAE0] is null.

# Function names, lane 21: handoff (2026-12-24)

Branch `feature/fn-names-lane21-1224`, base 83f84fa114. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 21 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane21.csv`. Local work files are in `game-copy/names2/b21-1`, `b21-2` and so on (ignored).

## Status
20 of 60 rows done: 20 proven, 0 unproven, 40 left. Next is batch 5 (`b21-5`); of it only 0x68DEE0 was read, as a helper of 0x68DF50. `uniq.py` found no taken name for batches 2, 3 and 4. It can take over 5 minutes: wait for its result line before `fin.py` and the push.

## How to work here
- Local helpers in `game-copy/names2/b21-tools/` (ignored, copied from lane 14; described in `docs/handoff/fn-names-lane14-1224.md`): source `lane.sh` first (sets `$RUN`; `L ADDR..` prints listings), then `cx.py`, `nat.py G`, `uniq.py G`, `judge.md`, `fin.py G`, `ho.py`, `push.sh "message"`. New: `rng.py START END` lists an address range.
- `ix.py` line 3 of this worktree pointed to a missing folder; `W=R` fixes it. Lanes 19, 20 and 22 had the same line and need the same fix.
- The blind namer reads only `C:/ts3wt/_blind21/bG/in.txt` and writes `out.txt` next to it; copy that to `b21-G/blind/out0.txt`.
- Give `bl.py` every callee that a size or type in the proposal rests on, and name it in the NOTE, else the judge must reject the row.
- `uniq.py` takes several minutes: start it in the background as soon as `prop0.txt` is frozen.

## Judged again: 0x844EF0 (proven with batch 2)
The proposal was `FixedVector28List_PushBack`. The second namer agrees on the action; the judge rejected the element size because its input did not show it. The size is in 0x8445B0, called by 0x844B90: it divides byte differences by 28 (multiply by 0x92492493, shift) and scales by 7 * 4 [verified: disassembly], and 0xA8 inline bytes / 28 = 6. Judged again with 0x844B90 and 0x8445B0 as helpers: agreed.

## Area words [inferred], for docs/51 at the merge
- 0x9A7710 `Catalog`: docs/08 calls the singleton [0x11ED034] World/Catalog.
- 0x63C620 `LotRouting`, `SaveLoad`: from the callers 0x63C690 (save) and 0x63C8E0 (load); `pinned` and `success` are our words for the two flags.
- 0x664480 `Ref`: that the two virtual calls add a reference comes from the matching calls in 0x666C50.
- 0x82C490 `Lot`: the key is a lot id in both callers, 0x82C820 and 0x82CA10.

- 0x955440 `RouteComponent`, `PairedAvoidance`: from the only caller 0x756120, the script call RouteManager_InitShutdownPairedAvoidance.
- 0x9B12E0 `HouseholdMetadata` and 0x9B2F00 `LotContentMetadata`: from the allocation tags in the bodies.
- 0x624810 `Routing`: both calls are in the portal edge cost 0x634500; that the integer field is the floor level is inferred too.
- 0x68DF50 `SceneCullQuery`: from docs/48 (the query fields +0x40 and +0x65) and from its use next to 0x68DEE0 in the cull callers.
- 0x6C7550 `LightUpdateTree`: from the tag in 0x6C7160, which gets the same object. The caller 0x6C7610 clears five maps with one key; that the key is a lot id is not proven.
- 0xAAEFA0 `World`: the caller 0xAAF400 is a virtual function of World/LoadSaveManager.

## Comparison with our own code
- b21-4: no start address is used in `native/ts3native` [verified: `nat.py`]; the one hit in `stallnames.h` is the relative address of another function.
- docs/48 line 46 calls 0x68DF50 and 0x68DFF0 "frustum build". Both only fill the query object [verified: disassembly]; the frustum comes from 0x68D9E0 [inferred: name and callers]. Correct it at the merge.
- b21-3: no start address is used in `native/ts3native` [verified: `nat.py`]; the hits belong to neighbouring functions.
- b21-2: no hit in `native/ts3native` [verified: `nat.py`].
- b21-1: no start address of the five rows is used in `native/ts3native` [verified: `nat.py`]; the hits belong to neighbouring functions.

## Possible EA bugs (noted only, no fix)
- 0x664480: if the node allocation fails, the write of the next pointer goes to address 0x10 [verified: disassembly]. It sits on the insert path of the lot quad tree (0x664D20, called by 0x666C50), so it could crash routing, but only when memory is already used up. Not seen in a dump.
- 0x844EF0: the same pattern, a failed allocation leads to a write near address 0 (the value is constructed at node+0x08 first). Its caller 0x844F40 has locomotion string tags.

- 0x85D530: the same pattern again, a failed 0x20 byte allocation leads to a write at address 0 [verified: disassembly]. Only when memory is used up.
- 0x860460: the axes are not normalized again, so for a direction with y other than 0 the result is not a unit quaternion [verified: disassembly]. Whether a caller passes such a direction was not checked.

## Batches
| Batch | Rows | State |
|---|---|---|
| 1 | 0x9A7710, 0x63C620, 0x664480, 0x82C490, 0x844EF0 | 5 proven (0x844EF0 judged again with batch 2) |
| 2 | 0x844EC0, 0x9B12E0, 0x9B2F00, 0x9B1690, 0x955440 | 5 proven |
| 3 | 0x624810, 0x85D530, 0x860460, 0xAAEFA0, 0xE6F600 | 5 proven |
| 4 | 0x696B80, 0x696C90, 0xAD0CC0, 0x6C7550, 0x68DF50 | 5 proven |
| 5 | 0x68DEE0, 0x6D45F0, 0x6D4750, 0x6D6310, 0x6D66A0 | not started |
| 6 | 0x6D47F0, 0x6D44A0, 0xB0B810, 0xB3FFB0, 0x4A5140 | not started |
| 7 | 0x679460, 0x7328B0, 0x9B4AE0, 0x9B4A10, 0xB0C810 | not started |
| 8 | 0xD79E20, 0xD767E0, 0x769870, 0xAB6800, 0xAF6630 | not started |
| 9 | 0xD1F270, 0x59F020, 0x98BF90, 0xB14CD0, 0x944C60 | not started |
| 10 | 0x7F66B0, 0x6E7A70, 0xADD0E0, 0xBA1760, 0x73C330 | not started |
| 11 | 0x7F8FC0, 0xB22F60, 0x6CFBD0, 0x702A90, 0x7027E0 | not started |
| 12 | 0x79ABE0, 0xA82220, 0xB5F4A0, 0xC79810, 0xEC7140 | not started |

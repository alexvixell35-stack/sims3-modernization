# Function names outward from proven names: handoff (2026-12-24, batch 9: rest of Lua, zlib deflate and trees, libpng)

Branch `feature/fn-names-outward-1224`, from `feature/fn-names-chain-resource-1224` (b2e14c722e). The lots branch is not merged here.

Scope (Rodney, 2026-12-24, newest): "We continue even if we don't use them." Routing comes last.

## Counts
`python tools/ghidra/names/count.py <facts2.tsv> REF...` with `game-copy/ghidra-names-a/work/facts2.tsv` (local); the exe has 47,417 functions. Since batch 3 the script counts slot names and shape names apart from proven names.

| State | batch 2 (9055b9d604) | batch 3 (ad22347ae7) | batch 4 | batch 5 |
|---|---|---|---|---|
| Proven (behaviour, class, import, native, Mono) | 3,314 | 3,498 | 3,495 | 3,498 |
| Slot only (class and vtable slot, action not read) | 0 | 891 | 877 | 888 |
| Shape only (getter, setter, constant, deleting destructor, class not known) | 0 | 1,346 | 1,346 | 1,376 |
| Comment only | 4,369 | 4,420 | 4,437 | 4,437 |
| Not looked at | 39,734 | 37,262 | 37,262 | 37,218 |

| State | batch 6 | batch 7 | batch 8 | batch 9 |
|---|---|---|---|---|
| Proven | 3,498 | 3,497 | 3,674 | 3,913 |
| Slot only | 1,382 | 1,727 | 1,727 | 1,727 |
| Shape only | 1,376 | 1,377 | 1,377 | 1,377 |
| Comment only | 4,424 | 4,402 | 4,400 | 4,381 |
| Not looked at | 36,737 | 36,414 | 36,239 | 36,019 |

Proven changed by -103 tag constructors (351 to 248), +161 class destructors, +126 thunks.

## Batch 39: 8 names proposed but not added (stopped at the context limit)
- All 8 bodies were read; no name is in the lists yet, so the counts are those of batch 38 (proven 6,536, not looked at 33,207, top tier left 814).
- Half 0: 0x953690, 0x96B850, 0xAB88A0, 0xADD860. Half 1: 0xB02360, 0xB69840, 0xB745A0, 0xC88FD0. Files in `b39/` (local): `prop0.txt` and `prop1.txt`, each frozen with a `.sha`; listings `l0.txt`, `l1.txt`; uses `u0.txt`, `u1.txt`; `blind/in0.txt`, `blind/in1.txt`. The second namer of half 0 was started (answer in `blind/out0.txt`), the one of half 1 was not.
- Uses: the calls in `avoidro.cpp`, `gvhits.cpp`, `obstructro.cpp`, `rtoro.cpp` and the frustum calls in `unseen.cpp`, `unseenanim.cpp`, `unseenrm.cpp`, `unseentable.cpp` fit the bodies, no real bug found. Not checked: `steerro.cpp:507` and `replay.cpp:2477` beyond the signature, the `wastar.cpp` sites of 0xB745A0, and that the point `gvhits.cpp:180` passes on (the pointer of the original call) is always aligned to 16 bytes.
- 0xC88FD0 is called "active lot" in `steerro.cpp`, `replay.cpp` and docs/51, 63, 68, 80, 83, 182. The internal call `World_GetGlobalObjectManagerId` (0x789540) returns the id of the same pointer [verified: disassembly], so it is the global object manager of the world. Only the word is wrong; "written at a lot switch only" was not checked (writers 0xC64630, 0xC65030, 0xC671E0, 0xC6B780).
- docs/67 corrected: 0x7CE4A0 projects the point on a line, it does not test corners, and 0x3C is a largest distance from that line, not a length.

### Batch 39, second leg: all 8 judged, still not added (stopped at the context limit)
- Checksums of both proposal files were right before judging. The second namer of half 1 has answered (`blind/out1.txt`). All 8 names hold, judged on the action by a first namer.
- 0xB02360: the second namer read bit 19 of the word at 0x98, the proposal says bit 25. The listing is in hex (`shr eax,19`), so bit 25 is right [verified: disassembly].
- 0xAB88A0: the word at 0xF988F0 is the float -0.0 and 0x107A538 is 1.0 [verified: bytes], so the rotation in the proposal is right.
- `add39.py` was NOT run and `run25.sh` does not call it yet. A run of seed 391 without it was stopped halfway and `docs/data` was restored from HEAD; `b25/s391` may be missing or stale.
- "Active lot" of 0xC88FD0: see docs/51, batch 39. Wrong comments, not changed: `steerro.cpp:501`, `replay.cpp:2477`, `lotfd.cpp:78`, `p4clone.cpp:9`, `stalelot.cpp:9`.

### Batch 39: closed with all 8 rows
- `add39.py 0` and `1`: the 8 rows of the two halves above, grade behaviour. `run25.sh` calls both. The notes of the two legs above are history.
- `count.py`: proven 6,536 to 6,544, not looked at 33,207 to 33,199. Top tier left: 806. Seeds 391 and 392 give identical files.

### Batch 40: closed with all 5 rows
- Rows: 0xC8AD90, 0xD803B0, 0xD80620, 0x4E9000, 0xB3DCF0, grade behaviour, added by `add40.py 0` (last add step of `run25.sh`). The checksum of `prop0.txt` was right before judging, and the blind second namer (`b40/blind/out0.txt`) agrees on the action of all five.
- 0xD803B0: the second namer was not sure which argument is which. Argument 3 is the reset flag, 4 is unschedule, 5 is reset now; 5 also sets unschedule [verified: disassembly, with the pushes of saved registers counted].
- `count.py`: proven 6,544 to 6,549, not looked at 33,199 to 33,194. Top tier left: 801. Seeds 401 and 402 give identical files.
- Uses in our code compared with the bodies [verified: read]: `levelpin.cpp` (no arguments, no return value, prologue bytes, level at 0x18, room at 0x20, flag 0x80), `fglprof.cpp` (cdecl with two arguments, only the low byte of the result is used) and the return addresses 0xD80449 and 0xD8069C in `yieldrefuse.cpp` fit; no real hook bug.
- Small mismatch, diagnostics only: `allocsites.cpp:38`, `uafcheck.cpp:75` and `crashfx.cpp:312` count 0x4E3D00 to 0x4E9000 as the EA allocator, but at least 0x4E8CD0 and the thread body at 0x4E8D60 belong to the timer callback processor [verified: disassembly], so a frame there is skipped as if it were the allocator. No code changed.

### Way of working from batch 41 on: two agents per batch
Five of the last six agents went over the context limit, so each batch of 5 rows is split.
- Agent A: reads 5 bodies, writes `bNN/prop0.txt` and freezes it with `prop0.sha`, compares the rows with our uses in `native/ts3native`, writes `addNN.py`, makes `blind/in0.txt` with `bl.py` and runs the blind second namer (it sees only that file) until `blind/out0.txt` exists. Notes in this file, commit, stop. No judging, no seeds.
- Agent B, fresh: checks `prop0.sha`, judges the rows on the action, settles a disagreement by reading only that body, takes a row that does not hold out of both files before `run25.sh` (it adds all it finds and restores `docs/data` from HEAD first), runs two seeds one after the other (they share `docs/data`), `count.py`, docs/51 for inferred area words, `check-docs-code.ts`, commit. Everything stays in the worktree: do not copy `game-copy/names2/` over the backup in the main checkout.

### Batch 41: closed with all 6 rows
- Rows: 0xB3DDC0, 0xB3DE50, 0x4E18E0, 0x4E1C00, 0x59ADF0, 0x5EE640, grade behaviour, added by `add41.py 0` (last add step of `run25.sh`, takes only the addresses in `b41/approved.txt`). The checksum of `prop0.txt` was right before judging; the text was not changed.
- The blind second namer (`b41/blind/out0.txt`) agrees on the action of five. 0x4E1C00: it read the arguments as (timeout pointer, mode) and said that mode 1 lets queued jobs finish. The proposal is right [verified: disassembly]: the first argument is the mode (0x4E1D87 pushes 2 last), the second the deadline pointer; in 0x4E1960 mode 1 waits only for the count of running jobs at 0x10, any other mode than 0 and 1 also for the job list at 0xD8.
- 0xB3DDC0: 0 only when a tile below is of kind 3 or 6 and a shape is touched, 1 in all other cases [verified: disassembly]. 0x4E18E0: both callers (0x4E1C43, 0x4E1D98) pass pool + 0xD8, so the class word is the thread pool; the second caller, 0x4E1D80, calls it without the lock, after the shutdown.
- `add41.py` was tested on a copy first: with 2 and with 6 approved addresses exactly those rows change, a second run changes nothing.
- `count.py`: proven 6,549 to 6,555, not looked at 33,194 to 33,188. Top tier left: 795. Seeds 411 and 412 give identical files. docs/51: inferred area words.
- Uses in our code compared with the bodies [verified: read]: `castrim.cpp:230` and `castrim.cpp:1483` call 0x5EE640 as thiscall with one key pointer; its result means "the key was found and its node erased", which is what they count, and it says nothing about the unregister call (the body drops that result). `fglprof.cpp` only wraps the calls of 0xB3DDC0 and 0xB3DE50 and reads the low byte of the result (`fglprof.cpp:447`), which fits; 0xB3DDC0 returns a full dword on one path and only the low byte on the others, so only the low byte may be used. No real hook bug found. The other four are not called by our code; 0x4E18E0, 0x4E1C00 and 0x59ADF0 appear in the address tables only as EA 1.69 or retail addresses of other functions.

### Batch 42: closed with all 5 rows
- "42" is the batch number; the batch has 5 rows. Rows: 0x61AC90, 0x61AE80, 0x61EB90, 0x631800, 0x641DF0, grade behaviour, added by `add42.py 0` (last add step of `run25.sh`, takes only the addresses in `b42/approved.txt`). The checksum of `prop0.txt` was right before judging; the text was not changed.
- The blind second namer (`b42/blind/out0.txt`) agrees on the action of all five: high for the three pool functions, medium for 0x631800 and 0x641DF0. It left the area words out, because it saw only the bodies; no action differs, so no body was read again.
- Area words of the pools: all seven calls push the size and tag that the proposals give (0x50 `Routing/AStarGoalNode`, 0x40 `Routing/cAStarGraphNode`, 0x48 `Routing/AStarStartNode`) [verified: disassembly]. Those of 0x631800 and 0x641DF0 come from the caller and from docs/99: see docs/51, batch 42.
- 0x628A90, called by 0x631800, also answers no for lot id 0, for all bits set and for the active lot, so "not in the table" in the comment covers these cases too [verified: disassembly].
- Existing class names that do not fit the node tags [verified: disassembly]: 0x61EBD0 is called AStarGoalNode_DeletingDtor but frees to the pool [0x11CEF90] of the start nodes (vtable 0xFEABD0, set by 0x61EB40); 0x61AD00 is called AStarNode_DeletingDtor and frees to the pool [0x11CEF50] of the goal nodes. The names stand in `tools/ghidra/names/anchors.csv`, `tools/ghidra/symbols/ts3w-1.67.symbols.csv`, `docs/data/routing-indirect-sites.csv` and docs/106, 109 and 117; not changed here, a rename touches all of them.
- `count.py`: proven 6,555 to 6,560, not looked at 33,188 to 33,183. Top tier left: 790. Seeds 421 and 422 give identical files.

Uses in our code compared with the bodies [verified: read]; no real hook bug found:
- `pools.cpp:24` to `pools.cpp:26`, stubs at `pools.cpp:175`: the hook replaces only the load of the pool pointer; the pool comes back in eax and ecx, edx are kept. `PlPopFrom` (`pools.cpp:148`) takes the first node and grows like the body. The returned node is not initialised, and nobody relies on it being clean.
- Wrong labels only, no effect on behaviour: `pools.cpp:23` calls 0x61AC90 A*, 0x61AE80 goal and 0x61EB90 cell. By the tags at the call sites they are the goal node (0x50 bytes), graph node (0x40) and start node (0x48) pools. The log text at `pools.cpp:188` prints the index only, so pool 2 = goal, 3 = graph, 4 = start. The same labels stand in docs/94 and in docs/51 (I-106-25, I-106-40).
- `lotfd.cpp:101` (clone) and `lotfd.cpp:170` (hook): same argument order, index rules, 64 bit result in edx:eax and out pointer as the body; 0 means no door, not an error.
- `tailunlock.cpp:231`: one argument, low byte of the result; the body always returns 1, so the result says nothing about the path.

### Batch 43: closed with all 5 rows
- "43" is the batch number; the batch has 5 rows. Rows: 0x66BB50, 0x70D990, 0x718620, 0x799000, 0x7A0F40, grade behaviour, added by `add43.py 0` (last add step of `run25.sh`, takes only the addresses in `b43/approved.txt`).
- The checksum of the frozen proposals was right before judging. The blind second reader saw only the exe (`b43/blind/blind-read-b43.md`; `out0.txt` is a summary written by the judge) and agrees on the action of all five.
- 0x70D990 is renamed to `SpeedTreeClusterModel_UpdateBillboardLodConstants`: 0x714410 registers the two parameters as `BillboardLodLimits` and `BillboardLightingAdjust`, and `BillboardFadeConstants` is another one [verified: disassembly]. The judge found this before the blind answer came; the reader found it too. The comments of 0x70D990 and 0x7A0F40 name the new evidence. The frozen text is `b43/prop0-frozen.txt`, so `prop0.sha` fits that file and no longer `prop0.txt`.
- Other words, same action, proposal kept: `operator new` for 0x66BB50, `MaterialData::SetTexturePointer` for 0x799000, `BillboardLeaf` for 0x7A0F40 (docs/51).
- 0x718620 is a constructor of the class with vtable 0xFFBF9C [verified: disassembly]. Slot 6 (0x718820) uses the string `StiltedFoundationFixupLOD`; the tag at the allocation is `Renderer/DistantTerrainFixupLOD`. The placeholder names of 0x718620 and of its caller 0xC206E0 follow the tag, not the class.
- The pool of 0x66BB50 is made at 0x66BBD0 with node size 0x3C and the tag `Routing/QTCellRef` [verified: disassembly].
- Uses in our code: only 0x66BB50, in `pools.cpp:24` and `inroom-test.cpp:923`. The pop stub replaces only the load of the pool pointer, as for the pools of batch 42; no real bug found. The other four are range limits or address table rows only.
- `count.py`: proven 6,560 to 6,565, not looked at 33,183 to 33,178. Top tier left: 785. Seeds 431 and 432 give identical files.

### Batch 44: closed with all 5 rows
- "44" is the batch number; the batch has 5 rows. Rows: 0x7F4000, 0x8066C0, 0x807B70, 0x80C300, 0x80F840, grade behaviour, added by `add44.py 0` (last add step of `run25.sh`, takes only the addresses in `b44/approved.txt`).
- The checksum of the frozen proposals (`b44/prop0.sha`) was right before judging; the text was not changed. The blind second reader saw only the exe (`b44/blind/answers.txt`; `out0.txt` is a summary written by the judge) and agrees on the action of all five and on the class of the four footprint rows. The confidence there is medium, the reader's value for the names; for the actions it gave high.
- Method word of the four footprint rows: `GetRouteClass` kept, the reader said `GetObstructionType`. Both are inferred. docs/98 §5.1 already calls slot `+8` the class slot, and so does `inroom-test.cpp`. Same pattern for all four (docs/51).
- docs/98 calls the vtable 0xFEBBC0 "object footprints". By the allocation tags 0xFEBBC0 is `Routing/PrivateFootprint` and 0xFEB848 is `Routing/ObjectFootprint` [verified: disassembly, both readers]. docs/98 was not changed.
- Uses in our code: `inroom-test.cpp:539-608` checks the rules of the four footprint rows against the game's own functions; the expected values there agree with both readings [verified: read, not run again]. 0x7F4000 is only a range limit in `allocsites-owners.h:23-24`.
- `count.py`: proven 6,565 to 6,570, not looked at 33,178 to 33,173. Top tier left: 780. Seeds 441 and 442 give identical files.

### New order (Rodney, 2026-12-24): functions our code does not use yet come first
- The top tier (`b30/direct.txt`, 780 left, next was 0x94ED90) goes to the BACK of the list, with "Old batch 45 list" below.
- `python tools/ghidra/names/rank_new.py FACTS.tsv TS3W.exe OUT.csv` ranks the unnamed functions that no source file in `native/`, `mods/` or `tools/` addresses (generated tables do not count as use), by inferred area, loops, waits and locks, file and memory imports, callers and named neighbours. `--self-check` needs no files. Output of today: `docs/data/fn-targets-new.csv`, 12,527 rows. The score only orders the reading. 480 rows have a data pointer (`data_pointer`, one place in a data section that holds the address).
- Read a group that shares a caller or class, not the list row by row.

### Batch 45: 25 names proposed, NOT added (stopped at the context limit)
- Group: the list of downloaded resources and the saved Sims databases (0x9A0D70 to 0x9CBF20). All 25 bodies were read by the first namer. `b45/prop0.txt` is frozen with `b45/prop0.sha`, the input of the blind second namer is `b45/blind/in0.txt`. The blind namer was not started, nothing is judged, the counts are those of batch 44 (proven 6,570, not looked at 33,173).
- None of the 25 addresses occurs in our code (grep over `native/`, `mods/`, `tools/`).
- Rows: 0x9A0D70 `DownloadedResourceEntry_FindByPackageKey`, 0x9A0FB0 `DownloadedResourceListHelper_dtor`, 0x9A17F0 `DownloadedResourceVector_Erase`, 0x9A1070 `DownloadedResourceListHelper_FindByKey`, 0x9A11C0 `DownloadedResourceListHelper_GetThumbnailKey`, 0x9A1380 `DownloadedResourceListHelper_GetPackageKey`, 0x9A1B70 `DownloadedResourceListHelper_RemoveByPackageKey`, 0x9A1C60 `DownloadedResourceListHelper_AddEntry`, 0x9A1D10 `DownloadedResourceListHelper_AddEntries`, 0x9A1750 `DownloadedResourceList_GetIndexPath`, 0x9A22A0 `DownloadedResourceIndex_LookupThumbnailKey`, 0x9A25A0 `DownloadedResourceIndex_LookupPackageKey`, 0x9A2A50 `DownloadedResourceIndex_AddEntriesAndSave`, 0x9A2C00 `DownloadedResourceIndex_RemoveEntryAndSave`, 0x9CA7C0 `SimStorageManager_LoadThumbnail`, 0x9CB030 `SimStorageManager_DeleteStoredResource`, 0x9CB1A0 `SimStorageManager_DeleteByPackageKey`, 0x9CB1E0 `SimStorageManager_DeleteByKey`, 0x9CA310 `SimStorageManager_RegisterDatabase`, 0x9CA720 `SimStorageDatabase_OpenExisting`, 0x9CB4A0 `SimStorageDatabase_CreateAndOpen`, 0x9CB600 `SimStorageManager_BindTravelDatabase`, 0x9CBD80 `SimStorageDatabase_SetLocation`, 0x9CBF20 `SimStorageManager_SetSaveFolder`, 0x99C510 `DownloadContent_ReadResourceToBuffer`.
- Layout read from the bodies: an entry is 0x50 bytes with keys at 0, 0x10 and 0x28 and a name string at 0x3C; the helper has a critical section at 0 and the vector at 0x20. A database record has its folder at 0, full path at 0x10, file name at 0x20 and the packed file at 0x30.

Possible EA bugs, both [verified: disassembly] for the code and [inferred] for the effect; no text in `docs/` names these two classes:
- 0x9A1D10 returns the result of the last add only. When the last entry of the vector is already listed, 0x9A2A50 stops without saving, so new entries before it are lost. Caller: the Sim import 0x9CC390, which also drops the result. Not checked: whether an import can end with an entry that is already listed.
- 0x9CB4A0 leaves the packed file object at 0x30 when the open fails, and 0x9CB600 takes a pointer there for an open database. After one failed open the next call binds the stream to a database that is not open and returns true. Not checked: what reads and writes then do.
- Cost, not a bug: 0x9A22A0 and 0x9A25A0 open and read the whole list package for one key. 0x9CA7C0 does this once per thumbnail. How often it is called was not measured.

### Next: batch 45, second half, then batch 46
1. Check `b45/prop0.sha`. Give `b45/blind/in0.txt` to a fresh blind namer (it sees only that file), answer in `b45/blind/out0.txt` as `ADDRESS|NAME|CONFIDENCE|ACTION`.
2. Judge on the action, put the approved addresses in `b45/approved.txt`, make `add45.py` from `add44.py`, add it before `rerank31.py` in `run25.sh`, seeds 451 and 452, `count.py`, docs/51 for the inferred words.
3. Then the rest of lane 1 in `docs/data/fn-lanes-new.csv`.
4. Low use, read but not proposed: the cookie store of the online features (0x7466B0, 0x746650, 0x7C6770, 0x7C6610).

### Lanes for agents that work at the same time
- `python tools/ghidra/names/lanes_new.py FACTS.tsv docs/data/fn-targets-new.csv docs/data/fn-lanes-new.csv ADDR..` splits the top of the list: 4 lanes of 60 functions, no function, table or address neighbourhood in two lanes. Lane 1 holds 24 of the 25 proposals of batch 45 and 36 unread rows. Lanes 2 to 4 are unread, except 0x7466B0, 0x7467F0 and 0x746650 (read, low use). Far functions with the same caller can be in two lanes.
- Lanes 5 and 6 (60 functions each, `lanes_new.py --more`) are for the Lenovo (side task, at most 2 lanes at once); same separation rules, files `fn-names-new-lane5.csv` and `lane6.csv`.
- Lanes 11 to 14 (60 functions each, 2026-12-24) are for the Lenovo: `--more` with lanes 1 to 10 all given as active, so no group is shared with any of them, and with 600 candidates in place of 400 (400 gave only 183 functions; `SIZE` was set to 75 at run time, the script is unchanged). The next free lane number is 15. (Taken, see the next line.)
- Lanes 15 to 18 (300, 300, 300 and 299 functions, 2026-12-24): `--more ... 4x300 5,6,8,9,10,11,12,13,14`, with the `fn-targets-new.csv` of 2f6ed37968 as RANK.csv because the merged one has no rows for named functions. A function with a direct link to one of an open lane is left out; before, a link over any number of steps counted, and that left at most 81 functions per lane. No address twice in lanes 1 to 18 and none with a name on any branch (40 refs, 10,076 named addresses). The next free lane number is 19.
- Lanes 19 to 22 (60 functions each, 2026-12-24) are for the Lenovo: `--more` with lanes 5 to 18 all given as active, `fn-targets-new.csv` of 2f6ed37968 reordered so that functions near an address in our `native/` or `mods/` source and the save/load and routing areas come first, a window of 1,600 candidates and lanes capped at 60. No address of any list, name CSV or symbols file of any ref (15,003 excluded). The next free lane number is 23.
- Collisions: (a) `run25.sh` restores `docs/data` from HEAD and rewrites `fn-names-outward-2.csv`, `fn-classes.csv` and `fn-targets-ranked.csv`; (b) `ix.py` has the path of this worktree in `W`, so a copy elsewhere reads the names of THIS worktree and `write` steps could go there: change `W` first; (c) this handoff, docs/51 and the batch numbers; (d) two names that are the same. The Ghidra and REA project lock is no problem, because this method opens neither. `mk.py` is not to be run at all, `count.py` only reads.
- Separation: one worktree and branch per lane; a copy of `game-copy/names2` with `W` changed; one file `docs/data/fn-names-new-laneN.csv` with the columns of `fn-names-outward-2.csv` (`ix.py` and `count.py` find it by its name); one handoff file per lane; group numbers `N-1`, `N-2` in place of batch numbers. Lanes do not run `run25.sh`, and leave docs/51 to the merge. The merge checks for double names and addresses, takes the rows out of the work lists, runs two seeds and `count.py` once.
- Possible EA bugs: when a lane is merged, add the bugs from its handoff to `docs/handoff/fn-names-new-bugs.md`.
- Measured: `names2` is 422 MB, one listing process takes 100 MB of RAM at its peak and 0.7 s. The exe and `facts2.tsv` are shared, read only. Only for a lane that wants Ghidra: the project `game-copy/ghidra/TS3.rep` is 416 MB; the RAM of Ghidra was not measured.
- Lanes 23 to 38 (16 x 300, 2026-12-24): taken in one pass in rank order, not with `lanes_new.py --more` (its rule of no direct link to an open lane, 11 to 22, left only 3,248 candidates). Lanes 23 to 28 keep the rule, 29 to 38 are partly or fully linked to open lanes. One group of 1,526 linked functions is cut by address. No address twice in lanes 1 to 38, none in lanes 23 to 38 with a name on any ref. The next free lane number is 39.

### Old batch 45 list, now last
Two agents as in batch 44: read and freeze, blind read, then a fresh judge (`add45.py` from `add44.py`, seeds 451 and 452).
Next start address: 0x94ED90.
1. 0x94ED90 (36 instructions), then on in `b31/kinds.txt`.
2. Long rows, own batches: 0x64A690 (181 instructions), 0x64D5B0 (496), 0x67C070 (466), 0x68FD80 (760), 0xB3ECE0 (284), 0xB3F0A0 (337), 0xB45B90 (409).
3. The easy extra names of batch 33 item 3.
4. Large, own batch: 0x92E0C0 and 0xB470C0.

## Batch 38: closed with all 8 rows
- `add38.py 0`: 0x81D3C0, 0x82A780, 0x8468C0, 0x8469F0, 0x85AE60, 0x93E190, 0x951420, 0x951890. Grade behaviour. Files in `b38/` (listings `l8.txt`, helpers `h.txt`, uses `u8.txt`).
- The checksum of the frozen proposals was right before judging. The blind second namer (`b38/blind/out0.txt`) agrees on the action of 7: high for 0x81D3C0, 0x951420 and 0x951890, medium for 0x82A780, 0x8468C0 and 0x85AE60, low for 0x93E190. Agreement was judged by a first namer, not by a third reader.
- 0x8469F0: it read a sum of height offsets up a parent chain (low, "a guess"). The loop is the same in both readings, the meaning is settled by the listing [verified: disassembly]: in the path table 0x10214D8 slot 0x12C (0x641360) returns the field 0x8C, slot 0xA4 (0x81F4F0) the float stored for the id, slot 0x7C (0x81FD00) the link at 0x17C. 0x81F020 hands the float of slot 0xA4 to slot 0x11C (0x81D9F0), which compares it with the length sums at 0x24 of the nodes, so it is a distance along the path. The caller 0x847390 passes the current path of the agent. 0x849810 (`Locomotion_RemainingDistance`) has the same loop.
- Changed after judging (frozen text in `b38/prop0-frozen.txt`): 0x93E190 has the plain name `Object_HasFlag15OrAnyListEntryTrue`, because root motion and actor are inferred (docs/144, docs/228); the comment of 0x8469F0 names the evidence above.
- Uses in `rtoro.cpp`, `avoidro.cpp`, `unseen.cpp`, `epro.cpp`, `steerro.cpp`, `unseenrm.cpp` and `clouded.cpp`: arguments, stack and results fit, no real bug found. The output records given to 0x85AE60 are aligned to 16 bytes; the points given to 0x8468C0 and 0x85AE60 in `avoidro.cpp` and `epro.cpp` are the pointers of the original call. That the game always aligns those is inferred. Nothing was built.
- docs/107 corrected: 0x81D3C0 is a copy constructor, it does not clear the options.
- `count.py`: proven 6,528 to 6,536, not looked at 33,215 to 33,207. Top tier left: 814. Seeds 381 and 382 give identical files.

## Batch 37: closed with all 10 rows
- `add37.py 0`: 0x654110, 0x657650, 0x669CB0, 0x6735C0, 0x6741D0, 0x752480, 0x7CFA30, 0x7D7580, 0x7F3790, 0x81CBE0. Grade behaviour. Files in `b37/` (listings `l10.txt`, uses `u10.txt`).
- The checksum of the frozen proposals was right before judging. The blind second namer, who saw only `b37/blind/in0.txt`, agrees on the action of all 10: high for 6, medium for 0x752480, 0x7CFA30 and 0x7D7580, low for 0x669CB0.
- One comment changed after judging (name unchanged; frozen text in `b37/prop0-frozen.txt`): the byte at 0x1C that 0x669CB0 tests is the sub-cell code, not the depth. The second namer doubted its meaning; 0x66A040 reads the next code from the table at 0xFEE518, and the depth is in the packed word at 0x18. `placero-core.h` already has it right.
- Uses in `p4clone.cpp`, `placero.cpp`, `smoothcut.cpp`, `replandedupe.cpp`, `discourage.cpp`, `lanea.cpp`, `pkgprobe.cpp` and `rtoro.cpp`: arguments, stack and results fit, no real bug found. Nothing was built.
- `count.py`: proven 6,518 to 6,528, not looked at 33,225 to 33,215. Top tier left: 822. Seeds 371 and 372 give identical files.

## Batch 36: closed with all 13 rows
- 12 rows with `add36.py 0`: 0xC29EE0, 0x4FA990, 0x4FAA70, 0x54DD80, 0x5ED820, 0x600280, 0x600850, 0x602380, 0x624A10, 0x624AB0, 0x6281A0, 0x652C50. One row with `add36.py 1`: 0x63C690, open since batch 33. Grade behaviour.
- The checksums of both proposal files were right before judging. The blind second namers agree on the action of all 13; agreement was judged by a first namer, not by a third reader. They gave medium for 0x600850, 0x602380 and 0x63C690, high for the rest. The area words they did not see are in docs/51.
- Two comments changed after judging, from the listing (names unchanged; the frozen texts are in `b36/prop0-frozen.txt` and `prop1-frozen.txt`): 0x624A10 takes the allocation name through the pointer at 4 (the second namer took its second argument for the name; the call to 0x4E3F90 passes it on as the third argument, after the name); 0x63C690 returns false for an unknown lot when the save context has failed before.
- `treedrop.cpp:20` corrected, text only (in the commit before). Uses in `castrim.cpp`, `watergrid.cpp`, `p4clone.cpp`, `pkgprobe.cpp`, `autshadow-run.cpp` and the typedefs in `replay.cpp`: arguments and stack fit, no real bug found. Nothing was built.
- `count.py`: proven 6,505 to 6,518, not looked at 33,238 to 33,225, the rest unchanged. Top tier left: 832. Seeds 361 and 362 give identical files.

## Batch 35: long rows closed with 3 of 4, next group of 12 added (stopped at the context limit)
- 3 rows with `add33.py 1`: 0xB22B00, 0xB46160, 0x4DAE40. The fresh second namer agrees on the action of all three (`b33/blind/out1.txt`).
- 0x63C690 stays out: the second namer read "remove a keyed entry with rollback" (low), the proposal says it saves the levels. The helpers do write to the stream, but they were not in its input. Full files: `b33/prop1-full.txt`, `b33/blind/out1-full.txt`.
- 12 rows with `add35.py 0` (`b35/prop0.txt`, `b35/blind/out0.txt`): 0x839E60, 0x83A650, 0x941CD0, 0x94EF80, 0xAABBC0, 0xB47040, 0xB47070, 0xD71E40, 0xD89930, 0x68E8F0, 0xB5FAB0, 0xB74D10. Grade behaviour. The second namer agrees on all 12 actions and saw no area for any; for 0xD89930 it took the opcode words for text. Agreement was judged by the first namer. The part about the byte at 0x22 in 0x94EF80 was added from the listing after its answer.
- `count.py`: proven 6,490 to 6,505, not looked at 33,253 to 33,238, the rest unchanged. Top tier left: 845. Seeds 353 and 354 give identical files.
- Comments at `fglprof.cpp:9` and `fglprof-core.h:10` corrected, text only. Nothing was built.
- Uses read: `eafix.cpp:802`, `hostmapiter.cpp:4`, `clouded.cpp:1566`, `treedrop.cpp:17`, `watergrid.cpp:410`, `userdiag.cpp:1013`: arguments and offsets fit, no real bug found. `treedrop.cpp:20` leaves out one case of the flag (docs/51), not changed.

### Batch 36, in this order
1. On in `b31/kinds.txt` after 0xB74D10 (line 56), same method: `b30/sq.py` and `b32/au.py` into files, `b31/bl.py PROP OUT HELPER..`, blind second namer, `add35.py 1` after `add35.py 0` in `run25.sh`.
2. 0x63C690 again with a new second namer: `b31/bl.py` with 0x621680, 0x6663C0, 0x62B2A0 and 0x5BE5A0 as helpers.
3. The easy extra names of batch 33 item 3.
4. Large, own batch: 0x92E0C0 and 0xB470C0.

## Batch 34: batch 33 closed with 12 rows, four long rows read (stopped at the context limit)
- 12 rows of batch 33 added with `add33.py 0`, grade behaviour. The second namer agrees on the action of all 12 (8 high, 3 medium, 1 low); for 0xC6F170 it read a cdecl call with four arguments, but 0xC6EB10 ends in ret 0x18, so six are right. It saw no area for most of them. Agreement was judged by the first namer. Two notes were made exact from the listing: 0x9519C0 leaves the count at 0x28 as it is, 0xA89030 also skips 0xC.
- `count.py`: proven 6,478 to 6,490, not looked at 33,265 to 33,253, the rest unchanged. Top tier left: 860. Seeds 331 and 332 give identical files.
- docs/67 (copy 0xA89030) and docs/1000 (ids of 0x7CFC00) are corrected.
- 0xB22B00, 0xB46160, 0x4DAE40 and 0x63C690 are read, proposals in `b33/prop1.txt`, input for the second namer in `b33/blind/in1.txt`. NOT in the lists: no second namer has been started.
- Uses compared: `clouded.cpp` (gate and late call of 0xB22B00: this, one argument, ret 4, result ignored), `dirwatch.cpp` and `dirwatch-core.h` (buffers, offsets, jump), `wastar.cpp:27` and `footprint.cpp:31` (0x63C690), `placero.cpp:11`: all fit. `fglprof-core.h:10` calls 0xB46160 fail-fast, true only without a list (docs/51). The body of the thunk `FpLotThunk` was not read.

### Batch 35, in this order
1. Give `b33/blind/in1.txt` to a fresh second namer (it sees only that file), answer in `b33/blind/out1.txt` as `ADDRESS|NAME|CONFIDENCE|ACTION`. Compare with `b33/prop1.txt`, put `"add33.py 1"` after `"add33.py 0"` in `run25.sh`, then `run25.sh 351 s351` and `run25.sh 352 s352`, compare, count, commit.
2. On in `b31/kinds.txt` from 0x839E60. 0x577060, 0x5B07A0 and 0x723130 are only jumps.
3. The easy extra names of batch 33 item 3.
4. Large, own batch: 0x92E0C0 and 0xB470C0.
- Cost: raw listings of many helpers in one call used most of batch 34; print at most three helpers at a time and no grep over all CSV files.

## Batch 33: item 1 closed, 12 names proposed but not added (stopped at the context limit)
- Item 1 done: `SatbHostSet1` fits 0xD79F50 [verified: disassembly]; docs/67 and docs/68 now call 0x619E10 the release of the vertex declaration.
- 12 bodies read, proposals in `b33/prop0.txt`: 0x951AE0, 0x951F20, 0x625140, 0x64E9A0, 0x9519C0, 0xA89030, 0xC6F170, 0x7CFC00, and four short rows further down kind 1 instead of the four long ones: 0x807B30, 0x839CA0, 0x869360, 0xAABB80. NOT in the lists yet: the blind second namer had not answered when this was written. `count.py` is unchanged (proven 6,478, top tier left 872).
- `add33.py K` is written and `run25.sh` already calls it with 0, so `run25.sh` stops until `b33/blind/out0.txt` is there with all 12 rows.
- Uses compared in our code: `slotguard.cpp`, `idlero.cpp`, `f5watch.cpp`, `eafix.cpp` (type and hook of 0xA89030, only the site check of 0x839CA0), `createsplit.cpp`, `clouded.cpp`, `userdiag.cpp`: arguments and return values fit. For `fglprof.cpp` only the comments and the address table were read.
- Contradictions, no real bug found: `fglprof.cpp:9` calls 0x807B30 "inside the lot", but it leaves out the outer row of tiles (docs/671 the same); docs/67:1588 says 0xA89030 copies every field raw, but the vector at 0x18 is copied by 0x6D3AB0 and 0x7C is not copied; docs/1000:18 calls the ids of 0x7CFC00 random, docs/361:138 and the body say clock and counter. The last two docs are not corrected yet.

### Batch 34, in this order
1. Read `b33/blind/out0.txt` against `b33/prop0.txt`; on disagreement reread the listing in `b33/l/` and write one line of evidence, or take the row out of both files. Then `run25.sh 331 s331` and `run25.sh 332 s332`, compare the two folders under `b25/`, run `count.py`, commit.
2. The long rows left out: 0xB22B00, 0xB46160, 0x4DAE40, 0x63C690 (listings and uses are in `b33/l/`), then on in `b31/kinds.txt` from 0x839E60. 0x577060, 0x5B07A0 and 0x723130 are only jumps.
3. The easy extra names of batch 33 item 3, and the two doc corrections above.
4. Large, own batch: 0x92E0C0 and 0xB470C0.
- Cost: listings run at about two characters per token; 0x951F20 and 0x64E9A0 alone took a tenth of the budget.

## Batch 32: the draft group closed, one wrong class word in our code found (stopped at the context limit after item 1)
- 10 rows added to `fn-names-outward-2.csv`, all grade behaviour, blind second namer (`b32/blind/out0.txt`): it agrees on the action of all 10; for five it saw no area. Agreement was judged by the first namer. `add32.py K` reads group K from `b32/propK.txt` (address, name, action, note) and `b32/blind/outK.txt`; `run25.sh` calls it with 0 before `rerank31.py`. Seeds 321 and 322 give identical files.
- `count.py`: proven 6,468 to 6,478, not looked at 33,275 to 33,265, slot or shape 3,365 and comment only 4,309 unchanged. Top tier left: 872.
- Contradiction [verified: disassembly]: 0x61A340 (class 0xFE9580) with its helper 0x619E10 is the wrapper of a vertex declaration, not of a vertex buffer. 0x61A010 stores the result of device slot +0x158 at +0x14 of the object that 0x61A300 makes. `eafix.cpp:978`, `:1007` and `:1158` and `crashfx.cpp:540` and `:706`, also `ts3native.ini:182`, call it a VB wrapper. Not a crash bug: the refcount is at +4 in both classes, so `VbFreeDelayMs` only frees these 0x24 byte blocks late too, and `VbGuard` lists declarations as "D3D VB". docs/67 and docs/68 are corrected, the native code is not.
- Uses compared, no other contradiction: `castrim.cpp` (0x5BFAB0), `eafix.cpp` (0x61A340, 0x61A410), `optsinit.cpp` (0x652BF0), `pools.cpp` (0x667920, 0x667990), `crashfx.cpp` (0x71D660, 0x722190), `audiodup.cpp` (0x862CC0). For 0xD79F50 only the prologue bytes and the log text of `satb.cpp` were compared, not the stub `SatbHostSet1`.

### Batch 33, in this order
1. Read the stub `SatbHostSet1` in `satb.cpp` against 0xD79F50 (thiscall, four stack arguments, ret 0x10).
2. The next 12 of `b31/kinds.txt`, skipping named rows: 0x951AE0 (357 instructions), 0x951F20, 0x64E9A0, 0x9519C0, 0xA89030, 0xB22B00, 0xB46160, 0xC6F170, then 0x625140. `b32/au.py ADDR..` prints all uses in our code. Add `"add32.py 1"` to `run25.sh`.
3. Easy extra names, bodies read here, not yet blind checked: 0x61A300 and 0x61A380 (constructors), 0x619E10 and 0x619F10 (release), 0x619FD0 (destructor).
4. Large, own batch: 0x92E0C0 and 0xB470C0.
- Cost: the start (rules, handoff, scripts) takes most of the 65k. Do not print code of our own files in blocks over 40 lines.

## Batch 31: batch 30 closed, work list split, 12 hook targets named (stopped at the context limit in item 4)
- 24 rows added to `fn-names-outward-2.csv`, all grade behaviour, each with a blind second namer: `add30.py` (the 12 proposals of batch 30) and `add31.py` (first group of hook targets). Agreement was judged by the first namer.
- Settled against the second namer: 0x83A1B0 picks an object on a given path, not a path (renamed `Locomotion_PickFurthestAlongPath`); 0xD89BF0 stores a static field, the second namer read a getter (push order of `stackval_to_data`). The vector that 0x8492B0 writes is at 0x10 of the pose, and gives the length; that the 16 bytes at 0x20 are the rotation is inferred.
- `rerank31.py` (last step of `run25.sh`) and `b28/rank.py`: the top tier holds only rows of `b30/direct.txt`, the others have the reason "only in a generated table or a comment of ts3native" and come next. Rank numbers are new, without gaps. Left: 882 real use, 848 below.
- Seeds 311 and 312, then 313 and 314, give identical files.
- 0xD9B130 is `MonoType_ctor_NativeBody` now in the symbol list and four docs. The generated `native/ts3native/stallnames.h:2142` still has the old name; it changes at the next run of `tools/native-names.ts` (native code was not to be changed here).
- Contradictions in docs, both corrected: docs/121 line 89 (0x76F0A0 is no slot position helper) and docs/22 line 54 (0x742710 calls the C# delegate at once, as docs/206 says). The comments at `unseenanim.cpp:625`, `:680` and `ts3native.cpp:3509` call it "event push to the EventQueue"; wrong word, no wrong use found.
- The uses in our code that were compared (`castrim.cpp`, `satb.cpp`, `crashfx.cpp`, `treedrop.cpp`) have the right arguments and offsets. Not every use was compared.

### Batch 32, in this order
1. `b31/prop2-draft.txt`: 10 more hook targets, read once. Check the two vertex buffer classes 0x61A340 and 0x61A410 and the area words, then `python b31/bl.py b31/prop2-draft.txt b31/blind/in2.txt`, blind second namer, `add32.py` before `rerank31.py` in `run25.sh`.
2. 0x625140 (192 instructions, listing in `b31/l/`) tests a point against two point pairs of each record in two lists of a room or component; not named. 0x577060, 0x5B07A0 and 0x723130 only jump to 0x576FB0, 0x731D40 and 0x731D00.
3. Go on in `b31/kinds.txt` (made by `b31/hk.py`): kind 1 hook words on the line, 2 called, 3 other, 4 only an address inside the function. Next: 0x951AE0, 0x951F20, 0x64E9A0, 0x9519C0, 0xA89030, 0xB22B00, 0xB46160, 0xC6F170.
4. Large, own batch: 0x92E0C0 (1,163 instructions) and 0xB470C0 (1,226).

## Batch 30: first 15 rows, 13 bodies read, 12 names proposed but not added (stopped at the context limit)
- Nothing was added to the lists; `count.py` stays at proven 6,444, library 728, slot or shape 3,365, comment only 4,309, not looked at 33,299 (reproduced at 25794c411b).
- The 12 proposals with the reason for each are in `game-copy/names2/b30/prop1.txt` (local, in the backup). The bodies were read once by the first namer. No blind second namer yet, so no grade.
- Read but no name: 0x84B0C0. It sets the byte at +0x181, drops the object at +0x178, fades or stops the clips of the main body and of the bodies at +0xB4, snaps the end position or facing, then sets the state of the paths; a name needs its callers.
- Not read: 0x84B590 and 0x849D40. The listings are ready in `b30/s2.txt` (7 and 16 KB).
- All 15 are function starts. No plain number was found among them.
- The rank "address used in ts3native code" is wider than it sounds. `rank.py` also counts an address inside a function, and the generated tables `vcallsites*.h` and `ts3addr-*.h`. Of the 1,754 rows left in that tier, 896 have a use in our code outside those tables (`b30/direct.txt`, by script); the other 858 only stand in a table or behind a comment sign. Of the first 15 only 0x76F0A0 and 0xD80460 are in the 896.
- No contradiction with our native code found for 0x76F0A0 and 0xD80460. docs/121 calls 0x76F0A0 the slot position helper; the body does not compute a slot position, it replaces a given position by the endpoint of a portal of the object [read once]. The erase that `hostmapiter.cpp` describes was seen for the maps at +0x16A0 and +0x16E0.
- Scripts: `b30/uses.py -N ADDR..` prints every place of our code and docs that writes an address inside the function; `b30/sq.py ADDR..` is `d21.py` with the reference count code squeezed (about half the size).

### Batch 31, in this order
1. Write `b30/blind/in1.txt` (like `bl26.py`, folder `b30`) for the 12 proposals, run the blind second namer, compare. Check 0x81F550 (which pairs give true), 0x8492B0 (what each output is) and 0x83A1B0 (meaning of path slot 0xA4) most closely.
2. Write `add30.py` after the pattern of `add26.py`, add it as the last step of `run25.sh`, two seeds. It must also take the named rows out of `fn-classes.csv` and `fn-targets-ranked.csv`, as `add29.py` does.
3. Read 0x84B590, 0x849D40, and 0x84B0C0 with its callers. The copy constructor 0x757690 of the 0x7C record and its constructor 0x7513F0 are easy extra names.
4. Go on with the 896 rows of `b30/direct.txt` first, then the rest of the tier. Print at most 15 KB of listings per group: this batch lost its room to two listings of 20 KB and more.

## Batch 29: EA's native bodies of managed methods named by script (items 1 to 4 complete)
- New list `docs/data/fn-names-binder.csv`, 3,032 rows, made by `add29.py` (last step of `run25.sh`; seeds 293 and 294 give identical files). Grade registered: 1,043 bodies (`_NativeBody`), 1,046 adapters (`_Adapter`), 924 init functions (`_Bind`). Not named: 10 bodies and 9 adapters that several managed methods share; they only have a comment. Overloads carry their parameter types in the name.
- More than the 1,900 expected: only 1,988 or so of these addresses are in the function list; the other addresses (most adapters) are real code that Ghidra did not make a function. `count.py` does not count them.
- Link checked [verified by script]: each of the 1,085 name hashes fits exactly one of 170,488 methods. For 923 of 924 init functions the IL hash constant equals the hash recomputed from the assembly (`b29/ilhash.ts`, docs/220), which does not use the name. In 1,202 of 1,207 places a body calls the registered body of the method that its reference names; the other 5 were not read, probably inlined callees [inferred].
- One differs: `SimClock.GetTicksToNext(DaysOfTheWeek)`, entry 213 (docs/51). The 161 entries without an init function rest on the name hash only (docs/51).
- Sharing with code outside the block: byte references to all addresses were searched in the whole image. Only the empty function 0xC0FD60 and 0xDC6C70 (returns 0, also used by the JPEG library) are real; the first keeps its older native call names, the second is a shared row. 186 adapters have no direct call to their body, because the body is inlined [inferred].
- Sample: 25 random rows (seed 2901), body code read beside the managed source, 0 wrong. The reader knew the name, so it is not blind; long bodies were judged by their calls. Two of the 25 are shared bodies and got no name.
- Older names: 47 bodies and 1 init function had one. 47 agree on the method; 0xD9B130 `ScriptHost_GlueCaller` is the body of `MonoType::.ctor(object)`. The older rows are unchanged, the column `conflict` names them.
- `fn-classes.csv` (35,238 to 33,299) and `fn-targets-ranked.csv` (22,058 to 21,625) keep only functions without a name, as designed in batch 28. `add29.py` takes the rows out; the rank numbers stay, so they have gaps.
- Scripts and inputs: `game-copy/names2/b29/` (local, in the backup).
- Not done: item 1 of the batch 29 list below (new sample of the final classes). No selftest-all, gate, game run or push.

### Batch 30, in this order
1. Name from the top of `fn-targets-ranked.csv` (functions our native code uses, script boundary and routing first), with a blind second namer.
2. Read the 5 differing calls that `b29/calls.py` prints, and some of the 161 bodies without an init function.
3. Sample the final classes again, 15 per class, new seed.

## Batch 28: every function without a name has a class, ranked work list made (no naming)
Four classes (main session, 2026-12-24): GAME (Sims 3 code), EA-ENGINE (EA's shared code), LIBRARY (third party, Mono, C runtime, managed library bodies, static setup), UNKNOWN. Choice made here: the online services code (SIGS) and the RenderWare audio core and movie player count as EA-ENGINE; EA's native bodies of `Sims3.*` and `ScriptCore.*` methods count as GAME.

| Class | Functions | Wrong in the blind sample of 15 |
|---|---|---|
| GAME | 20,009 | 0 |
| EA-ENGINE | 9,183 | 1 (0x58F800, DeviceConfig, is GAME), 1 not settled (0x92C220) |
| LIBRARY | 5,492 | 1 (0x717070, the game's SpeedTree wrapper) |
| UNKNOWN | 554 | no class to be wrong; all 15 could be placed by reading |

- The sample was drawn and read BEFORE the last correction. What it showed was then put into the rules: a font block, the audio and movie block 0xED0000 to 0xF30000, the SpeedTree wrapper. The corrected classes were NOT sampled again, so the rate of the final list is not measured. 15 per class is small: 0 wrong of 15 still allows about 18% wrong (95%).
- The reader saw no class while reading, but did see the nearest names, which the script also uses. The binder rows were judged by the same CSV the script uses, so they are no independent check.
- Leave-one-out on functions with a name (first version): 4,979 of 5,048 right, 45 wrong, 24 UNKNOWN. Named functions are easier than the rest.
- Evidence per function (own memory tag, shared vtable, neighbours, calls, range) is in `docs/data/fn-classes.csv`. About a third rests on neighbours and range only.

The two open blocks:
- 0xD9B000 to 0xE40000 is NOT the Mono runtime. It holds EA's native bodies of managed methods, registered by 0xE3E570 [verified: 924 functions of the block call the IL hash guard 0xD89D40; docs/220]. `docs/data/binder-bodies.csv` gives the managed method of all 1,085 bodies and adapters, and the init function follows from the same table: up to about 1,900 functions (compiler helpers included) can get a name by script.
- 0xF80000 to 0xF95000 is static setup and cleanup [verified by reading 12 samples: they fill globals or register with atexit; 1,359 functions stand in the startup pointer tables at 0xF96000 to 0xF98800].
- New: 0x474000 to 0x49C000 is a font engine [inferred: it tests the TrueType table tags glyf, loca, head and hmtx, and 33 functions of 0x478000 stand in one pointer area like instruction handlers]. Which product it is was not checked.

Work list: `docs/data/fn-targets-ranked.csv`, 22,058 rows. Order: 1,772 functions whose address our native code uses, 228 from its comments, 64 only in the docs, 5,653 direct callers and callees (functions with more than 40 callers are not followed), then 14,341 by area. Inside each step the area order of the main session holds. LIBRARY and UNKNOWN functions are in the list only when we use the address ourselves. Limit: addresses were taken from the sources by pattern, so a number that only looks like an address can be among them.

Scripts in `game-copy/names2/b28/` (local, in the backup): `classify.py`, `samp.py`, `c.py` (verdicts), `rank.py`, `class-sampled.csv` (the version the sample was drawn from). `count.py` is unchanged: 4,465, 728, 3,365, 4,349, 35,238.

### Batch 29, in this order
1. Sample the final classes again: 15 per class, new seed, `rd.py` output to a file, print one line per function.
2. Name the binder bodies, adapters and init functions by script from `binder-bodies.csv` and the table 0xE3E570 (check 10 by reading).
3. Name from the top of `fn-targets-ranked.csv`.

## Batch 27: batch 26 closed (item 1), game code split only prepared (stopped at the context limit in item 2)
Change of course (Rodney, 2026-12-24): Sims 3 game code first, library and middleware code last.
- Item 1 is complete: `add26.py` adds the 56 rows of batch 26, grade behaviour, and is the last step of `run25.sh`; seeds 31 and 32 give identical files. The blind second namer (saw only `b26/blind/in1.txt`) agrees on the action of all 56: 53 high, 2 medium (0x9E7080, 0x9EF000), 1 low (0x9EF330). Agreement was judged by the first namer. For 0x9EF330 the word 'allocator' rests on the first reading only; the row says so.
- The labels of 0x4DCC90 and 0x4DCD40 are corrected in `ts3w-1.67.mainthread.csv`. Not corrected: the placeholder `EAIO_PathExists__h1` of 0x4DCC00 and `EAIO_FileUtil` of 0x4DCA80, two rows above; the proven rows win in `count.py`.
- `count.py`: proven 4,409 to 4,465, library 728, slot or shape 3,365 to 3,365, comment only 4,352 to 4,349, not looked at 35,291 to 35,238.
- Item 2 is NOT done: no function has a class yet, no sample was read, no error rate exists. Item 3 (ranking, CSV) is not started.
- Ready for item 2 in `game-copy/names2/b27/` (local, in the backup): `load.py` (functions, best name state, own strings, vtable slots, callers and callees, from facts2.tsv, ix.pkl and the lists), `map.py` (proven names per 128 KB), `strmap.py` (strings per 32 KB), `tags.py` (memory tag prefixes; 4,461 functions use a tag).
- `strmap.txt` is noisy: it was made before `load.py` learned to take only the start of a string. Run `strmap.py` again into a file before using it.

What the map shows. Ranges are read off names and tags, not checked by reading a function [inferred]:
| Range | Content |
|---|---|
| 0x400000 to 0x440000 | ArgScript, then image formats, zlib, libpng, libjpeg |
| 0x4A0000 to 0x4B0000 | resource system and package files |
| 0x4B0000 to 0x4F0000 | EA base code: XML, call stack, EAIO, threads, memory |
| 0x4E0000 to 0x560000 | EA UI framework (UTFFoundation, UTFWin) and sockets |
| 0x560000 to 0x620000 | animation, script host, Create a Sim, sim outfits |
| 0x620000 to 0x680000, 0x800000 to 0x860000 | routing, paths, locomotion |
| 0x680000 to 0x720000 | renderer, lighting |
| 0x720000 to 0x7A0000 | script calls (about 1,300 registered names) |
| 0x7A0000 to 0x7C0000 | SpeedTree and shaders |
| 0x860000 to 0x8C0000 | audio |
| 0x8C0000 to 0x930000 | Swarm effects |
| 0x930000 to 0x970000 | game objects and components |
| 0x980000 to 0x9C0000 | downloaded content, game script calls |
| 0x9E0000 to 0xA40000 | online services (SIGS) |
| 0xA40000 to 0xD40000 | lots, world, terrain, lot renderer, roofs, build tools |
| 0xD40000 to 0xD88000 | UI, Mono script host, scheduler |
| 0xD98000 to 0xE40000 | about 2,000 functions, almost no strings, no names; they call mostly 0xD8, 0xD9, 0xE7, 0xEA and 0xF7; probably Mono runtime, open |
| 0xE40000 to 0xEC0000 | Mono runtime and garbage collector |
| 0xEC0000 to 0xED0000 | game host, main menu, load state |
| 0xED0000 to 0xF40000 | RenderWare audio core, VP6 video encoder |
| 0xF40000 to 0xF80000 | Lua, LuaSocket, libpng parts, network and SSL, C runtime |
| 0xF80000 to 0xF95000 | about 2,000 small functions; probably static setup and cleanup of all modules, open |

### Batch 28, in this order
1. Item 2 of batch 27: give each of the not looked at functions one class (game, library, unknown) by votes: own memory tag, vtable shared with a named class, nearest named neighbours on both sides, callers and callees, script-call table. A range alone is weak where modules mix (0x440000 to 0x4A0000, 0x7C0000 to 0x7E0000, 0x9E0000 to 0xA00000). Decide first where EA's shared code (UTFWin, Swarm, resource system, ArgScript) belongs, and write it down. Read 0xD98000 to 0xE40000 and 0xF80000 to 0xF95000 in a sample before giving them a class.
2. Read about 20 random functions per class (fixed seed, list saved before reading) and note the error rate.
3. Item 3: rank the game part by closeness to addresses in `native/ts3native`, docs/registry.md, docs/index.md and docs/04-re-findings.md, then the areas in this order: simulation and script calls, routing, lot streaming and world, objects, save and load, memory. CSV: address, area, reason, rank.
4. Only then name functions from the top of that list. Parked: items 2 and 3 of the batch 27 list below (directory helpers, file stream callers, memory stream).

## Batch 26: browser file access and the SSL certificate code read, names proposed but not added (stopped at the context limit in item 1)
- No row was added: the 56 proposed names have not been through the blind second namer. `count.py` reproduced at the start (proven 4,409, library 728, slot or shape 3,365, comment only 4,352, not looked at 35,291) and it is unchanged, because no list changed.
- Ready in `game-copy/names2/b26/` (local, copied to the backup): `prop1.txt` with `prop1.sha` (56 names, frozen before the second namer) and `blind/in1.txt` (46 KB, no name of ours; made by `bl26.py`). Groups: SSL certificates, RSA, base64, SHA-1 and MD5 helpers (`0xF704F0` to `0xF7A390`), the file access object (`0x9EED10` to `0x9EF000`), the EAIO functions behind it (`0x4DBD50` to `0x4DCF50`), browser start (`0x9E6DE0`, `0x9E7080`, `0x9EF100`, `0x9EF330`). MD2 (`0xF79B30`, `0xF79B50`, `0xF79BF0`) is not in `prop1.txt`, because only the digest of the empty input was compared.
- The four targets of item 1 [verified by reading]: `0x9EEFC0` makes the file access object of the browser DLL, `0x9E7080` hands five helper objects to the DLL, sets options and loads the cookies, `0xF73150` adds all certificates of a block, `0xF73170` checks the ones still pending. Details and one correction in docs/51.
- Emulator (`emu26.py`, `rsa26.py`): SHA-1 and MD5 equal Python for 60 inputs each, base64 for 100, RSA for 90 cases (512, 1,024 and 2,048 bits; exponents 3, 17 and 65537). A first run showed wrong RSA results for 2,048 bits; the cause was the instruction limit of the test, not the exe. Never give `emu_start` a count without checking the end address.
- Read only in part: `0xF708E0` (the first name of the issuer loop and the error exits were skimmed). Wrong older labels: `0x4DCC90` and `0x4DCD40` (docs/51).
- Not started: items 2 and 3, `add26.py`, the two-seed run. No selftest-all, gate, game run or push.

### Batch 27, in this order
1. Give `b26/blind/in1.txt` to a fresh second namer (it sees only that file), answer in `b26/blind/out1.txt` as `ADDRESS|NAME|CONFIDENCE|ACTION`. Compare, then write `add26.py` after the pattern of `add25.py`, add it to the end of `run25.sh`, run two seeds, count.
2. `0xF4D710`, `0xF4DBE0` and the directory helpers `0xF4ED40` to `0xF4EDC0`.
3. Callers of the file stream: `0x4557E0`, `0x4A42C0`, `0x4A4330`, `0x4A3930`, `0x89E0D0`; then slot `0x1C` of the memory stream (docs/51).
4. Write listings to a file and read slices: the SSL parser alone cost about 10k tokens here.

## Batch 25: reproducible lists, the file object of Lua's io functions, Lua table entries (all four items complete)
- Batch 24 committed nothing. Its findings: a rerun from `gen8.py` changed 51 comments of `fn-names-library.csv` (Python's hash order); no new error in the rows like `luaX_init` (`rk24.py` lists 42 with a close rival); 35 entries of the Lua tables had no row (`ls24.py`, `t24.py`).
- Reproducible now: `m8.py` (`Lib.rel`, four loops) and `gen8.py` (two loops) sort the strings and names they go through. Proof: `run25.sh SEED OUT` runs the whole chain from the files of HEAD; seeds 1 and 2, and after the new rows seeds 11 and 12, give identical files. Against 959645ae76 only 44 comments of the library list differ, no address, name or grade. `m9.py` with two seeds gives the same pairs as `m9.pkl`.
- Chain: `gen8.py`, `add19.py`, `add20.py lib`, `add20.py jpeg`, `add21.py lib`, `add21.py ea`, `add22.py`, `add23.py 1`, `add23.py 2`, `add25.py 1`, `add25.py 2`.
- File object `EaLuaFile_` (own word, not the EA class name) [verified by reading]: memory buffer at +0 or FILE pointer at +4; in the buffer capacity 0x204, data 0x208, size 0x20C, position 0x210. 13 rows with grade behaviour, 0xF4E9B0 to 0xF4ED10. That is one more than batch 24 counted: 0xF4ECB0 returns the size. The blind second namer (saw only `b25/blind/in1.txt`) agrees on the action of all 13, all high; agreement was judged by the first namer.
- Oddities [verified by reading]: 0xF4ECB0 leaves the file at its start, because it seeks back with the result of fseek and not of ftell. 0xF4EBA0 takes the offset off the size for origin 2 in a memory buffer, where fseek adds it. 0xF4EA80 sets the size to the end of the write, also when that is smaller than before. 0xF4EB80 only writes to address 0; its older row `Lua_io_read` is right as a table entry, but `io.write` uses the same function and 0xF597C0 and 0xF59BE0 call it too.
- 35 table entries, grade registered, in `fn-names-outward-2.csv`: 32 from the library tables (`tab25.py`), three from the method tables of handle types: 0xF5EAA0 and 0xF5EB70 ('RDIR*'), 0xF5F190 ('rc4*'). The string proves only the name that Lua scripts see. Only 0xF5EB70 is in the function list, so `count.py` rises by one.
- `count.py`: proven 4,395 to 4,408 to 4,409, library 728, slot or shape 3,365 and comment only 4,352 unchanged, not looked at 35,305 to 35,292 to 35,291.
- Backup `game-copy/names2-backup-1224/` of the main checkout: complete copy of `game-copy/names2/` with inputs and batch folders, and the library sources in `libsrc/y` (25 MB).
- No error found in older rows. No selftest-all, gate, game run or push.

### Batch 26, in this order
1. 0x9EEFC0 (table 0x1054B30, probably file access for EAWebKit [inferred]), 0x9E7080, then 0xF73150 with 0xF73170.
2. Callers of the file stream: 0x4557E0, 0x4A42C0, 0x4A4330, 0x4A3930, 0x89E0D0; then slot 0x1C of the memory stream (docs/51).
3. The callers 0xF4D710 and 0xF4DBE0 of the file object, and the directory helpers 0xF4ED40 to 0xF4EDC0 that the 'RDIR*' methods call.

## Batch 23: image reader and writer objects, format groups, browser start, file stream (both items complete)
- 53 targets, all in the function list: 29 for item 1, 24 for item 2. 52 rows with grade behaviour and one thunk (0x89B500, a plain jump to `EaDds_RegisterReader`) in `fn-names-outward-2.csv`.
- Reader object [verified by reading]: vtable 0xF9EA88, slots 0x00 to 0x1C; stream at +4, record at +8, context at +0xC, open flag at +0x10. Writer object: vtable 0xF9EAA8, slots 0x00 to 0x14, same fields. Prefixes `EaImage_Reader`, `EaImage_Writer`. 0x443D80 returns true also when the context is null.
- Format groups: 0x7D97F0 (Targa, PNG, JPEG; readers, and writers for PNG and JPEG), 0x89B500 (DDS), 0x89D170 (video converter: JPEG reader, PNG writer), 0x9E7170 (web browser start: BMP, GIF, JPEG, PNG, Targa readers).
- File stream [verified by reading]: 0xFB8300 is the plain table, 0xFA9958 a class derived from it with an allocator at 0x228 (`FileStreamPooled_`, own word, not the EA class name). They differ only in slots 0x00 and 0x08. All 20 slots of 0xFA9958 now have a proven name. 0xFB2270 has own functions in slots 0x00, 0x04, 0x08 and 0x18, jumps that move the object pointer by 8; not named.
- Second namer: two agents, each saw only `b23/blind/in1.txt` or `in2.txt`. They agree on the action of all 53: part 1 has 19 high, 8 medium, 2 low (0x443A90, 0x89B500), part 2 has 24 high. For 0x443A90 the word 'info' rests on the reader records, whose function at 0x14 is named. Proposals were fixed by checksum before (`prop1.sha`, `prop2.sha`); after that only 0x89B500 changed, to the thunk rule. Agreement was judged by the first namer.
- Three shape names (0x455A50, 0x4559C0, 0x4DB640) left `fn-names-vtable.csv` for a read name; `add23.py 2` takes them out again after a run of `vt.py`.
- `count.py`: proven 4,342 to 4,371 (item 1) to 4,395 (item 2), library 728 unchanged, slot or shape 3,368 to 3,365, comment only 4,354 to 4,352, not looked at 35,353 to 35,305.
- Local scripts: `c23.py`, `bl23.py`, `add23.py`. After `add22.py` run `add23.py 1` and `add23.py 2`. A copy of all `*.py` files is in `game-copy/names2-backup-1224/` of the main checkout; the inputs in the `b19` to `b23` folders are not in that copy.
- No selftest-all, gate, game run or push.

### Batch 24, in this order
1. 0xF4E9C0 to 0xF4EC10 with 0xF4EB80, and more rows like `luaX_init` (batch 21 list below).
2. The other browser helpers called by 0x9E7170: 0x9EEFC0 (table 0x1054B30, probably file access for EAWebKit [inferred]), 0x9E7080, 0x9E6DE0, 0x9EF100, 0x9EF600, and 0xF73150 with 0xF73170.
3. Callers of the file stream: 0x4557E0, 0x4A42C0, 0x4A4330, 0x4A3930, 0x89E0D0; then slot 0x1C of the memory stream (docs/51).

## Batch 22: the BMP, DDS and GIF records, the registrars and the list walkers (both items complete)
- Three records stand before 0x11460F0 [verified by reading]: 0x1146090 BMP reader (type 5), 0x11460B0 DDS reader (type 0x1F), 0x11460D0 GIF reader (type 7). The first record starts at 0x1146090; the registrar 0x413D30 passes that address. No format table stands before it, 0x1146058 belongs to other code.
- 59 targets: 15 record functions, 8 registrars (three were not on the list: 0x413D30, 0x414BE0, 0x415D90), 2 list heads, 4 walkers, 30 functions they call. Prefixes: `EaBmp_`, `EaDds_`, `EaGif_`, `EaDxt_`, with `EaImage_` for the lists.
- Open slot of 0x415370: the count is 6 for a cube map when the caller asks, else depth or mip levels. The GIF reader decodes from the start of the file for each image.
- 59 rows in `fn-names-outward-2.csv`, grade behaviour. The second namer saw only `b22/blind/blind-in.txt` and agrees on the action of all 59, 56 high and 3 medium. The medium ones are the registrars 0x413D30, 0x414BE0 and 0x415D90; it could not see the format of any of the 8 registrars. The formats in those names come from the contents of the records [verified by reading]. The first proposals were fixed by checksum before (`b22/prop.sha`), no wording changed after; agreement was judged by the first namer.
- Older row corrected: 0x446240 is `EaGimex_StreamGetSize`. Slot 0x1C of the file stream is 0x4DB670, which calls GetFileSizeEx, and 0x443870 tests for the type number of that stream class. Slot 0x24 is 0x4DB740 (SetFilePointerEx from the current place), so 0x446250 gets the position. The records did not prove slot 0x1C by themselves: only the Targa reader calls it.
- 12 of the 59 are in gaps of the function list and do not count: 0x4143A0, 0x4144E0, 0x414530, 0x414970, 0x415200, 0x4154D0, 0x415920, 0x415F40, 0x416070, 0x416E20, 0x416EA0, 0x4170A0.
- `count.py`: proven 4,295 to 4,342 (behaviour only, library stays 728), slot or shape 3,368, comment only 4,354, not looked at 35,400 to 35,353.
- Local scripts (`game-copy/names2`, ignored by line 16 of `.gitignore`, `game-copy/`; not committed, and `ix.py` holds local paths): `t22.py`, `c22.py` (listings), `bl22.py` (input of the second namer), `add22.py`. After `gen8.py` run `add19.py`, `add20.py lib`, `add20.py jpeg`, `add21.py lib`, `add21.py ea`, `add22.py`, in this order.
- `count.py` must run from the root of the worktree; from another folder it prints 0 for every state.
- No selftest-all, gate, game run or push.

### Batch 23, in this order
1. The object around the lists: 0x443D80 and 0x443F10 (the same as 0x443C80 and 0x443E50, with a file extension given by the caller) with 0x443B80, then the groups that register formats: 0x7D97F0, 0x89D170, 0x89B500, 0x9E7170.
2. The file stream vtable 0xFA9958: slots 0x04 to 0x4C, most are import calls and have no name yet.
3. 0xF4E9C0 to 0xF4EC10 with 0xF4EB80, and more rows like `luaX_init` (batch 21 list below).

## Batch 21: the PNG and Targa tables from 0x1146130, 29 names (item 1 of the list below complete)
- Three records start here, each with a next pointer, a type number and the functions [verified by reading]: 0x1146128 PNG writer (type 4), 0x1146140 PNG reader (type 4), 0x1146160 Targa reader (type 6). The tables end at 0x1146180, where the data of zlib begins.
- Writer slots: description, make context, encode, free. Reader slots: description, detect, open, read info, decode pixels, free. 0x443C80 calls the detect slot of every reader and takes the highest score; 0x443900 compares a file extension with the description [verified by reading; these two have no row yet].
- 28 rows in `fn-names-outward-2.csv`, grade behaviour: 14 table targets (the 15th, 0x42E0F0, had a row), 10 functions they call and 4 libpng callbacks they pass. Prefixes: `EaPng_`, `EaTga_`, `EaImage_`, and `EaGimex_` after the own string 'UI/EAGimex/galloc' at 0xF9EB5C.
- 1 row in `fn-names-library.csv`: 0x4342D0 `png_get_tRNS`, whole body read next to `pngget.c` of libpng 1.0.5.
- Second namer: saw only `b21/blind/blind-in.txt`; agrees on the action of all 28, 27 high and 1 low. The first proposals were fixed by checksum before (`b21/prop.sha`) and no wording changed after. Agreement was judged by the first namer.
- The low one, 0x446240 `EaGimex_StreamCallSlot1C`: what slot 0x1C of the stream returns is not shown, the name claims only the call.
- 10 of the 28 are in gaps of the function list and do not count: 0x4174B0, 0x418200, 0x418830, 0x418A60, 0x418AB0, 0x4160E0, 0x417190, 0x417490, 0x4174A0, 0x417C20.
- `count.py`: proven 4,276 to 4,295 (library 727 to 728), comment only 4,354, not looked at 35,419 to 35,400.
- No error found in older rows; only the rows named here were looked at.
- Local scripts: `d21.py` (listing, end found by following the flow), `add21.py`. After `gen8.py` run `add19.py`, `add20.py lib`, `add20.py jpeg`, `add21.py lib`, `add21.py ea`, in this order.
- No selftest-all, gate, game run or push.

### Batch 22, in this order
1. The tables before 0x11460F0, same interface: 0x11460B0 (type 31: 0x415200, 0x415300, 0x415370, 0x4154D0, 0x415920), 0x11460D0 (type 7: 0x415F40, 0x416070, 0x416E20, 0x416EA0, 0x4170A0) and the record that ends at 0x11460AC (0x4144E0, 0x414530, 0x414970 are its last ones; find its start). 0x4160E0 is the free slot of all three and has its name.
2. The users of the records: 0x417110, 0x417130, 0x417150, 0x417170, 0x418220 put a record in a list through 0x446270 (readers, 0x11B02AC) or 0x446290 (writers, 0x11B02A8); 0x443900, 0x443970, 0x443C80 and 0x443E50 walk the lists.
3. Items 2 and 3 of the batch 21 list below (0xF4E9C0 to 0xF4EC10 with 0xF4EB80; more rows like `luaX_init`).

## Batch 20: the 32 doubtful rows read, the emulator proof kind, 13 EA JPEG names
### Proof rule, new kind: emulator equality (decided by the main session, 2026-12-24)
The body of the exe and the function compiled from the public source run on the same inputs in an emulator. It counts as whole body proof, also with one direct relation, when all of this holds:
- All written memory (and the return value, where the function has one) is the same on every input, at least 300 inputs, no run ends in an error.
- Every plausible rival, that is every function of the same files that takes the same arguments, fails on some inputs. A rival with the same effect must be excluded by another proof (caller, slot), and the row says so.
- The inputs exercise the main branches. Measure it: the script prints how many of the reachable instructions ran. Without that number the result does not count.
- The comment names the kind: `proof kind: emulator equality`.

The rows 0x43AFC0, 0x43B2A0, 0x43FE40 and 0x442270 stay under this kind. `cov20.py` measured them: 223 of 223, 314 of 314, 178 of 178 and 334 of 334 instructions ran [verified by script].

### The 32 rows
- 30 confirmed, 1 wrong, 1 imprecise. Error rate 1 of 32 (3 %), 2 of 32 (6 %) with the imprecise one.
- Wrong: 0xF52BE0 is `luaT_init`, not `luaX_init` [verified by reading: 17 names from 0x113CC40, '__index' first]. `f_luaopen` calls 0xC0FD60, a single return, right after it: the place of `luaX_init`, probably emptied with the parser [inferred].
- Imprecise: 0xF60680 is `LoadMem` with `LoadBlock` inlined and a byte swap that is not in the source [verified by reading].
- 24 confirmed by reading the whole body next to the source. Six by emulator (`run20.py`, all 22 row functions of the three files as rivals, every instruction ran): 0x436E00, 0x436F80, 0x4370F0, 0x439030, 0x43ECD0, 0x43EE40. The two `invert_alpha` functions have the same effect; the caller tells them apart.
- Why they scored low: inlined callees, unrolled loops, changes of EA, and body ends cut wrongly (0x430F70 was cut at 46 of about 244 instructions).
- The other 555 rows were closest to their own function; they were not read again, so the rate is that of the doubtful rows only.
- By-product: `read_number` 0xF597C0 calls 0xF4EB80, which writes to address 0. The same stub is registered as `io.read` and `io.write`, so a script that calls either would crash [inferred, not run].

### The 13 EA JPEG functions
- A second namer saw only `b19/blind-in.txt`; it agrees on the action of all 13, 10 with high and 3 with medium certainty. Rows are in `docs/data/fn-names-outward-2.csv`, prefix `EaJpeg_`; 0x42E0F0 is `EaImage_CreateStreamContext`, because the table at 0x1146134 uses it too.
- The first namer's actions were written down in batch 19; the final wording came after the answer of the second. Agreement was judged by the first namer's side.
- Where the names claim less than one of the two said: 0x42D900 and 0x42DAA0 (what the record is for) stay open.

### Counts and scripts
- `count.py`: proven 4,272 to 4,276 (library 727, unchanged), slot 1,999, shape 1,369, comment only 4,354, not looked at 35,423 to 35,419. Nine of the 13 new rows are in gaps of the function list, so they do not count.
- Local scripts: `d20.py` (listing with the right end), `run20.py`, `cov20.py`, `add20.py`. After `gen8.py` run `add19.py`, `add20.py lib` and `add20.py jpeg`, in this order: `gen8.py` knows none of these changes.
- No selftest-all, gate, game run or push.

### Batch 21, in this order
1. Item 3 of batch 20, not started (context limit): the format tables from 0x1146130 (0x4174B0, 0x42E0F0, 0x417F00, 0x418200, then 0x1146148 and on). Expected 20 to 40 names, with a blind second namer for each.
2. Read 0xF4E9C0 to 0xF4EC10, the file object of EA behind the Lua io library, and settle 0xF4EB80.
3. Look for more rows like `luaX_init`: a rival in ANOTHER file of the library that scores better was the sign (0.96 against 0.56).

## Batch 19: weak rows run in an emulator, the 8 unread bodies compared (items 1 and 2 complete, item 3 read but not named)
- The three weakest libjpeg rows are confirmed, no name changed: `run19.py` runs 0x428C90, 0x42AF00 and 0x42BCE0 in `unicorn` next to the functions compiled from source. 300 of 300 random blocks give the same bytes as the named function, 0 of 300 the same as any other DCT function of the same direction [verified by script].
- The 8 unread bodies: `cc19.py` compiles zlib 1.1.3, libpng 1.0.5, Lua 5.1.1 and LuaSocket 2.0.2, `cmp19.py` compares. All 8 are closest to their own source function (score 0.72 to 0.89, next 0.25 to 0.61). Six new rows: 0x4397C0, 0x439EB0, 0x43AFC0, 0x43B2A0, 0x43FE40, 0x442270; 0x43EA40 and 0x441250 had a row, comment extended.
- Proof of the six: 0x4397C0 and 0x439EB0 have two direct relations. The other four have ONE direct caller, so the relation part of the rule does not carry them. They are in as whole body proof (letter B of `hand9.txt`): `run19b.py` ran each on 300 random inputs and all written memory is the same as from the source function. The score was not used as proof. If that reading of the rule is not wanted, take out these four.
- `add19.py` adds the six rows; run it after `gen8.py`, which does not know them.
- Error check over the 581 older rows: 549 closest to their own function, 32 not; every row has a compiled body.
- The 32 [verified: script result; the reason was not looked into, no row changed]. The score is weak for small bodies, siblings and inlined callees, so this is a reading list, not a list of errors. Those with a name here are at place 10 or worse, read them first.
  - zlib and libpng: 0x430F70, 0x436E00, 0x436F80, 0x4370F0, 0x439030, 0x43E150, 0x43ECD0, 0x43EE40, 0x440510.
  - Lua: 0xF49D50, 0xF49EB0, 0xF4A410, 0xF4A6E0, 0xF4C310 `luaL_newstate`, 0xF50BC0, 0xF52BE0, 0xF555B0, 0xF55EF0, 0xF57AB0 `lmemfind`, 0xF59030, 0xF59250 `io_fclose`, 0xF597C0, 0xF5BC00 `luaB_corunning`, 0xF60680, 0xF607D0, 0xF60F70.
  - LuaSocket: 0xF64CF0 `return_fd`, 0xF66280, 0xF66330, 0xF66AE0 `timeout_gettime`, 0xF66BE0, 0xF66C40.
- 576 of the 587 bodies had no end in the function table of the script; the end was found by padding or the next known start, so a wrong end can lower a score.
- `count.py`: proven 4,266 to 4,272 (library 721 to 727), slot 1,999, shape 1,369, comment only 4,354, not looked at 35,429 to 35,423.

### EA's JPEG code, read but not named
A name for own code of EA needs a second namer who has not seen the first name; that was not done. `b19/blind-in.txt` holds the 13 listings for that namer. What was read [verified by reading, names are proposals only]:
- 0x42DA30 tests the first four bytes; 0x42DAA0 makes a 24 byte object with the tag `JPEG` for a stream; 0x42DAF0 decodes the file once and fills a 0x2A70 byte image description; 0x42DDA0 decodes the rows into the memory of the caller, through 0x42D700; 0x42D5E0 multiplies three channels by the fourth.
- 0x42D7E0 is the handler for marker 0xED and looks for the text at 0xF9C0EC, which marks a file with alpha; 0x42D8E0 and 0x42E130 are the error exits (long jump) for reading and writing.
- 0x42D900 fills the description of the format (name, version, file extensions); 0x42E0F0 makes the object for writing; 0x42E150 writes the image, with 0x42DF50 to convert a row.
- The table around 0x1146110 holds 0x42D900, 0x42DA30, 0x42DAA0, 0x42DAF0, 0x42DDA0, 0x418200; 0x42E0F0 and 0x42E150 stand just before it [the grouping into one record is inferred].

### Batch 20, in this order
1. Blind second namer for the 13 listings, then the rows: up to 13 names.
2. Read the 32 rows above, the far ones first; `run19b.py` settles bodies without outside calls.
3. The tables next to 0x1146110: 0x1146130 and on hold 0x4174B0, 0x417F00 and more, probably the same interface for other image formats [inferred]. Expected 20 to 40 names.

## Batch 18: libjpeg rows compared with the real source (item 1 complete, item 2 not started)
- Method: `cc18.py` compiles the real libjpeg 6a files for x86 (MSVC 14.16, /O2, with and without inlining), `cmp18.py` compares each whole exe body with every compiled function: field offsets and constants, order of calls, score and place. `st18.py` compares setup function and field. The source text itself was read by eye only where the row comment says so.
- All 93 rows of batch 17, `jpeg_destroy` and the 8 reading rows of batch 16 have a new comment made from the script result. No name of batch 17 was wrong, none withdrawn.
- Corrected name: 0x41CE90 is `emit_marker`, not `emit_byte` (batch 16 script row) [verified by reading both whole].
- Corrected statement: the six `jpeg_idct_*` rows said "stored at field +0x10" of `start_pass`; that is a local variable, which the source then puts in `inverse_DCT`.
- 96 of 104 bodies are closest to their own source function. The other eight, with the reason: 0x41EFB0 and 0x4219A0 (inlining, read whole), 0x4217E0 (missing flush, read whole), 0x42C9B0 (another constant, no row), 0x426EF0 (its sibling scores nearly the same; read in part, one output row), 0x428C90 and 0x42AF00 (the four float constants agree, loops not read), 0x42BCE0 (13 large constants agree, loops not read). The last three are the weakest rows.
- Reasons marked [inferred] in a comment (unrolled loops, byte masks) were not read in the listing.
- The six rows that rested on each other are settled: the script finds each closest to its own source function by a wide margin (score 0.88 to 0.96, next 0.35 to 0.67), with the same field offsets and the same calls; `error_exit` calls `exit` through an import.
- The other script rows of batch 16 went through the same script (`all18.py`, `b18/all.txt`): of 244 rows 233 closest; apart from the names above only `expand_right_edge` 0x420640, `jdiv_round_up` 0x430340 and `jround_up` 0x430350 were not, and all three agree when source and listing are read whole [verified]. Their comments are unchanged.
- `count.py`: no change, proven 4,266 (library 721), slot 1,999, shape 1,369, comment only 4,354, not looked at 35,429.
- `mk17.py` and `hand17.txt` hold the old notes; `com18.py` builds the comments, `hand18.txt` holds `emit_marker`, `gen16.py` writes the list.

### Batch 19, in this order
1. EA code that calls libjpeg: 0x42DAA0, 0x42DAF0, 0x42DDA0, 0x42E130 in 0x42D5E0-0x42E390, table 0x1146114. Nothing read yet. Name only what the proof rule supports.
2. Read the loops of 0x428C90, 0x42AF00 and 0x42BCE0 next to the source, if a cheap way exists (run the function on test blocks in `unicorn` and compare with the compiled source).
3. The same compile and compare method for the libpng and zlib pairs dropped for rivals: `cmp18.py` separates siblings that the call graph cannot.
4. Not an area: the Lua parser and code generator, they are not in the exe (batch 9). This replaces that part of item 1 in the list of batch 17.

## Batch 17: the 96 libjpeg pairs settled, 93 rows added (complete)
- `jpeg_set_defaults` is 0x41F270 (state check, component array, quality 75, Huffman tables, then the colour space call); 0x41EFB0 is `jpeg_default_colorspace`, with `jpeg_set_colorspace` inlined in most cases [verified by reading both whole]. `jpeg_simple_progression` is not in the map: no body found for it.
- Three more proposed names were wrong and are corrected: 0x41EAE0 `jpeg_set_quality` (not `jpeg_set_linear_quality`), 0x41EB50 `std_huff_tables` (not `add_huff_table`), 0x4219A0 `start_input_pass` (not `start_iMCU_row`) [verified by reading, in part]. In each case the smaller function is inlined.
- The other rows: field and branch of the store site read for each stored function, then the body. The source text was open only for 0x41EFB0 and 0x41F270; the other bodies were compared with the libjpeg source from memory, so the words "matched to the public source" in those rows (and "next to the public source" in the commit e0bc35a3cd) mean that. A side by side check is open: `p17.py ADDR` prints both. Of the 93 rows 17 bodies were read whole and 76 in part; the comment of each row says which.
- No row for three pairs: 0x42C830 (one body for `jpeg_get_small` and `jpeg_get_large`), 0x4210A0 (a jump to `jpeg_destroy`; an encoder at 0x42E130 calls it too, so it also stands for `jpeg_destroy_compress` [inferred]), 0x42C9B0 (`jpeg_mem_init` by its caller and constant, but the address already has the shape name `ReturnConst_0x989680_42C9B0` in another list).
- Batch 16 rows with a partner that had no row: 55 of 137 script rows; 11 of them fell under two proven partners without it. With the rows of batch 17 all partners have a row. One row did not hold: `jpeg_destroy` 0x41E8A0 lost its partner 0x4210A0, so its body was read whole and the row is now a reading row. Nothing downgraded.
- Weak spot, not covered by the rule: six script rows (`encode_one_block`, `emit_restart` and `encode_mcu_huff` of `jchuff.c`, `start_pass_main` and `jinit_c_main_controller` of `jcmainct.c`, `error_exit`) support each other or rest on one grounded partner. Read them when near.
- Sample (seed 1717, 10 of the new rows, a second stretch of each body, source from memory): no wrong name, nothing withdrawn.
- `count.py`: proven 4,213 to 4,266 (library 668 to 721), slot 1,999, shape 1,369, comment only 4,354, not looked at 35,482 to 35,429. The other 40 new rows start in gaps of the function list.
- Scripts: `p17.py` (listing with names and grades), `st17.py` (store sites), `mk17.py` (writes `hand17.txt`; add the `jpeg_destroy` line again after it), `gen16.py` (writes the list, reads `hand16.txt` and `hand17.txt`), `c17.py` (partner check), `s17.py` (sample).

### Best next areas (gain per effort, [inferred])
1. The rest of the Lua API and auxiliary functions about 0xF49FC0-0xF4DFFF, if batches 9 to 11 left any, and `lparser.c`, `llex.c`, `lcode.c`: public source and working scripts exist.
2. The rest of `pngrtran.c` and the libpng and zlib pairs dropped for rivals: the store site and reading method of this batch settles such pairs quickly.
3. The callers of the libraries: EA's JPEG code at 0x42DAA0, 0x42DAF0, 0x42DDA0 and 0x42E130 and the codec table at 0x1146114. Few functions, but they open the image code.
4. The 1,999 slot-only names: read the body of short slots of proven classes; the class is known already.

## Batch 16: libjpeg 6a mapped, 145 functions named (stopped at the context limit, 96 pairs left)
- Map: 0x419CE0-0x4303E0 holds the object files of libjpeg 6a in alphabetical order, `jcapimin.c` to `jutils.c`, with 0x42D5E0-0x42E390 between them. `jmemansi.c` is linked, not `jmemnobs.c`: 0x42C860, 0x42C8D0 and 0x42C950 carry its message codes 0x3E to 0x41 [verified: script]. 0x419000-0x419CE0 has no libjpeg match [inferred].
- The order inside a file differs from the source in one way: a function that stores or calls later static functions can stand after them (`start_pass_huff` 0x41CA40, `start_pass_phuff` 0x41FE00, `start_pass_dpost` 0x428290) [inferred from the script map].
- Rows: the seven memory methods and `jzero_far` by reading (the seven bodies in part, table offsets of 0x42D4C0 +0x0 to +0x18); the rest marked `verified: script`, bodies not read. Rule: that of batch 8, with the message code set in place of an own string as in batch 15: no contradiction, no missing call, no rival in the file, and either a code set no other function of the file has or two callers, calls or stores plus the source order. A partner counts when the map has it, also when the partner itself has no row.
- Sample (seed 1616, 12 of the 141 script rows, start of source and listing compared): no wrong name, nothing withdrawn [verified by reading the starts, not whole bodies].
- `count.py`: proven 4,090 to 4,213 (library 545 to 668), slot 1,999, shape 1,369, comment only 4,354, not looked at 35,605 to 35,482. The other new rows start in gaps of the function list.
- No row for 0x42C840: one body for `jpeg_free_small`, `jpeg_free_large` and `zcfree` [inferred]. 0x42C830 is called where the source calls `jpeg_get_small` and `jpeg_get_large`.
- Scripts in `names2`, run order: `jx.py` (exe side, `jx.pkl`), `js.py` (source side), `al.py`, `gl.py` (one alignment, `gl.pkl`), `gr.py` (pins and grades), `gen16.py` (writes the list, reads `hand16.txt`), `s16.py` (sample). `gen15.py` would overwrite the list: do not run it.

### Batch 17, in this order
1. The 96 pairs without proof (`rest16.txt` has the proposed names, all [inferred]): jcapimin 419DA0 419E10 419F30; jccolor 41A980 41AA60 41AB80 41AC30 41AD80 41ADE0; jcdctmgr 41B370 41B780; jchuff 41C560; jcmainct 41CD00; jcmarker 41CF00 41D5B0 41D7B0; jcmaster 41E710 41E740; jcparam 41E930 41EAE0 41EB50 41EFB0 41F270; jcphuff 41F3B0 41FA40; jcprepct 420010 420470; jcsample 420690 420720 4208A0 420950 420A20 420CA0; jdapimin 4210A0; jdapistd 421500 421680; jdatadst 421760 421790 4217E0; jdatasrc 421860; jdcoefct 4219A0 421A00 421C80 422050 4227D0; jdcolor 422970 422A40 422B60 422C20; jdhuff 4236A0; jdinput 424250 4242A0; jdmainct 424310 4243C0 424510 4245F0 424690 424850; jdmarker 426510; jdmaster 4268B0 426C80; jdmerge 426CF0 426DC0 426EB0 426EF0 427040; jdphuff 427370 4275D0; jdpostct 4280C0 428140 4281F0; jdsample 428430 428450 428520 428530 428610 428670 4286E0 4287B0; jerror 428B10 428B30 428B70 428C20; jfdctflt 428C90; jfdctfst 42A510; jidctflt 42AF00; jidctfst 42B370; jidctint 42B790; jidctred 42BCE0 42C370 42C7F0; jmemansi 42C830 42C850 42C940 42C9B0; jutils 4303C0. Most have rivals only because siblings are stored by one `jinit_*` or `start_pass_*` function: read each branch that stores them and the body, then add a line to `hand16.txt` and run `gen16.py`.
2. `jpeg_set_defaults` 0x41EFB0 and `jpeg_simple_progression` 0x41F270 contradict each other in the script map: read both first.
3. Then items 2 and 3 of batch 16 below.

## Batch 15: sample of batch 14 clean, 36 libjpeg functions named (stopped at the context limit before step 3)
- Sample of batch 14 (24 rows: 4 of group A, 6 of B, 14 of C with 4 constructors, 3 destructors, 7 slots; random within each kind): no wrong and no uncertain name, no row withdrawn. For each row the table, all references to the function, the allocation with its tag and the start of the body (short bodies whole) were read [verified by reading]. Every slot function is in one table only and every constructor runs on the tagged block.
- Three things the sample showed that are not errors: `RibbonLife` is also allocated at 0x902C30, with the same tag (the row names one site); `Terrain_TerrainBuilder` also exists as a local object in 0xC605F0; slot 2 of `Renderer_VideoFixupLOD` and slot 0 of `SIGS_Crossroads_SetFriendSubscription` are deleting destructors with the destructor inlined, so their slot names could become destructor names.
- New list `docs/data/fn-names-jpeg.csv` (`gen15.py`), 36 rows at 0x42CFB0-0x430334: libjpeg 6a, 7 of `jmemmgr.c`, 14 of `jquant1.c`, 15 of `jquant2.c` [verified: listing next to the public source; the comment says where a body was read in part]. The version comes from the text '6a  7-Feb-96' and from the message table at 0xF9BEC8 (120 texts, the same numbers as in `jerror.h` of 6a). 26 rows are in the function list of `count.py`, 10 start in gaps.
- Order of the exe and of the source is the same for all three files. Inlined in the exe: `output_value`, `largest_input_value`, `find_biggest_color_pop`, `find_biggest_volume`. The empty finish functions are folded into 0xC0FD60 and get no name.
- `count.py`: proven 4,064 to 4,090 (library 519 to 545), slot 1,999, shape 1,369, comment only 4,354, not looked at 35,631 to 35,605.
- 0x42D5E0-0x42E390 is not libjpeg, no name: 0x42D5E0 turns one four-channel pixel into three channels, 0x42D700 converts a row by channel count, 0x42DA30 reads four bytes and compares with the JPEG starts FFD8FFE0, FFD8FFE1 and FFD8FFED [verified by reading]; 0x42DAA0, 0x42DAF0 and 0x42DDA0 were not read. 0x42DA30 is the first entry of a function table at 0x1146114 without a code reference to its start; EA's JPEG image codec [inferred].

### Batch 16, in this order
1. Rest of libjpeg 6a: the first seven methods in the table that 0x42D4C0 fills (0x42C9C0, 0x42CB10, 0x42CBD0, 0x42CC80, 0x42CD30, 0x42CDA0, 0x42CE10: `alloc_small` to `realize_virt_arrays` by position), 0x4303E0 `jzero_far`, then the decoder and encoder about 0x419000-0x42CFB0 [range inferred]. The source is in `jpeg-6a` below `X` of `csrc.py`; use the scripts of batch 8 with a new range.
2. The 11 inferred group C classes with a block of another tag (not started). The 16 classes with 8 byte blocks stay out.
3. The table at 0x1146114 and its neighbours: which code walks it.

## Batch 14: 148 tagged classes named, sample NOT done (stopped at the context limit before step 5)
- New list `docs/data/fn-names-class.csv`, 320 rows: 272 slot, 33 constructors (`tag`), 15 destructors (`class`); 148 rows more in `vtable-classes.csv`; class columns of `vtable-bases.csv` filled; 8 `deleting_dtor_ADDR` rows moved out of `fn-names-vtable.csv`. `count.py`: proven 4,016 to 4,064, slot 1,727 to 1,999, shape 1,377 to 1,369, comment only 4,377 to 4,354, not looked at 35,920 to 35,631.
- Group A: 20 classes, 23 rows, all slot. Group B: 56 classes, 56 rows, all slot. Group C: 72 classes, 241 rows.
- Correction of batch 13: 76 of the 175 are `Services/ArgScript`, not 79. The three others are `Services/D3DDeviceFakeW32`, `PropertyStreamReader` and `PropertyStreamWriter`; they are in group C (99 candidates).
- Group B has a further proof that batch 13 missed: the command string is passed through a pointer global, not as an immediate (`w14.py`). For 45 of the 56 it is the end of the class word. The other 11 fit by meaning: 'effect', 'align', 'animUV', 'bool', 'float', 'int', their plurals and 'texture', for example 'align' for `MetaParticleAlignment` [verified: script on the disassembly].
- 27 classes of group C stay inferred, no name written. 11 have a block with another tag (`x14.py`): eight `Animation/...Controller` classes, whose constructors also run on a block tagged 'Animation/Controller' (0x570E5D to 0x57116D), and 0x1042AF4, 0x1080518, 0x10898CC. 16 have a block of 8 bytes in which no member is reached, so the size says nothing: nine `Renderer/Model...Factory`, three `Audio/Factory...`, 0xFF7F9C, 0x1023170, 0x10714CC, 0x1076D0C. `gen13.py` prints the list.
- `cls5.py` did not see the 11, because it takes only blocks whose last vtable it can follow. The batch 3 rule asks for the same tag at every call site.
- Six classes have two functions that store the table. Ten of these functions were read in part: they are constructors or destructors of the same class (for example 0x874B60 and 0x8889A0 release the object). Where two constructors run on tagged blocks none is named.
- No other class body was read, and no random sample was drawn: the 320 rows rest on the script.
- Run order: `gen6.py`, `l14.py`, `w14.py`, `x14.py`, `gen13.py ABC`. `gen13.py` starts from the saved `vt-b13.csv`, `vc-b13.csv` and `vb-b13.csv`; save them again if an older script has changed these lists.

### Batch 15, in this order
1. The sample of batch 14: 15 random rows of `fn-names-class.csv` over the three groups, body or table read. With 2 or more wrong names find the pattern and withdraw the rows.
2. The 27 inferred classes: the eight controllers by reading 0x570E30 to 0x571190 (clone functions by the look of it, not read), the factories by resource type id as in batch 7.
3. 0x42D050-0x4301F0. Then the libpng and zlib bodies listed under batch 12, with the two script rows of batch 13.

## Batch 13: library list rebuilt, class candidates sorted but not named (stopped at the context limit in step 2)
- `fn-names-library.csv`: 538 to 581 rows, none gone, none renamed, 110 rows with only a changed comment. `count.py`: proven 3,974 to 4,016, library 477 to 519; slot 1,727, shape 1,377; comment only 4,381 to 4,377; not looked at 35,958 to 35,920. 105 rows start outside the function list.
- All 41 pairs of batch 12 are in. Two more came in through the unchanged script rule because their neighbours are proven now: 0x43EA40 `png_do_shift` and 0x441250 `png_write_find_filter`. Their bodies are NOT read.
- The 213 classes of `cls5.py`: no name written, no list changed. `r13.py` (evidence per class, writes `r13.pkl`), `a13.py` (overlap), `d13.py` (doubtful ones), `c13.py` (ArgScript command strings) are in `names2`. Only strings, tags, distances and counts were looked at, no class body was read.
- 26 of the 213 have a name in `vtable-classes.csv` already (`cls5.py` does not read that list). Skip them, else one table gets two names. 25 of them carry the same class name in the tag, so the tag agrees with an independent source; 0xFC3198 is `CAS/PoseObjectFactory` by tag and `BoneDeltaPoseResourceFactory` by type id.
- Leave out, by the rules of batches 3 and 4 (9): 0xFFB400 `RunJob` (method), 0xFF5984 and 0xFF595C (`New...Node`, method), 0x102C9C8 `StartCheckServiceStatus` (method; its thread is 'ServiceStatusJobThread'), 0x1058BDC `CrossroadsGetWall` (its thread asks for a passport id), 0x105A240 `SendDirectMessage` (its thread is 'CrossroadsDeleteCommentThread'), 0x105A1AC `SendPostImage` (its thread is 'CrossroadsSendPostThread'), 0x105EAB0 `HouseboatAttachment` and 0xFBA530 `DynamicTexture` (rejected in batch 4).
- On hold, read first (3): 0xFC1CB0 `RotateController` (member tags say 'Animation/OrientEvalNode'), 0x102F640 `Misc/Network/Telemetry` (an inner tag says 'Telemetry/Manager', may be a group), 0xFDDF70 `VariableRegistry/Variable` (inner tag 'UI/VarMan', three constructors).
- Left to name: 175. Of these 79 are `Services/ArgScript`. The 20 core commands registered by 0x40D810 have a further proof: the command string next to the allocation is the class word ('include' to 'define'). The other 59 are allocated by 0x8C3230, 0x8C7640, 0x8C9350, 0x8CCC20, 0x8D8920, 0x8E0FE0, 0x8EC6D0, 0x8F11D0, 0x901B90, 0x902C30, 0x90B350, 0x90F630, 0x911010, 0x920910; `c13.py` finds no command string there, they rest on the tag and the block size.

### Batch 14, in this order
1. Write `gen13.py`, run after `gen6.py`: start from `gen5.py` up to `R.sort(key` as `gen6.py` does, take `cls5.pkl` without the overlap, the 9 and the 3. Output `docs/data/fn-names-class.csv` plus rows in `vtable-classes.csv` and the class columns of `vtable-bases.csv`. Constructor (grade `tag`) only when the allocating function calls it; destructors (grade `class`) as in `gen3.py`; slots (grade `slot`) with the tests of `gen6.py`. Where the destructor of a class now named has a `deleting_dtor_ADDR` shape row, move it, so that one address does not have two names.
2. Groups, one commit each: ArgScript; Renderer, Shader, Terrain, SpeedTree, World; the rest. Then read 15 random new rows.
3. 0x42D050-0x4301F0. Then the libpng and zlib bodies listed under batch 12, now also to check the two script rows above.

## Batch 12: sample and dropped pairs read, list not rebuilt yet (stopped at the context limit)
- No row of `fn-names-library.csv` changed: 538 rows, proven 3,974. `gen8.py` did not run.
- Sample of batch 11: the 23 bodies that only had a script check were read whole next to the source by one reader, with the jump table of `reallymarkobject` and the constant 1000 of `timeout_lua_sleep`. No wrong name. With the two read in batch 11 all 25 hold [verified by reading].
- 41 of the 50 dropped pairs in `dr11.txt` were read whole and agree [verified by reading]; rule (b) of batch 9, not widened. They are in `hand9.txt` after `# batch 12: bodies read`, each as a B line. The four Lua and LuaSocket rows at the end are the ones that fell out in batch 11. Pairs: 0x430400 adler32, 0x4316E0 deflateReset, 0x431750 deflateInit2_, 0x432540 inflate_blocks_free, 0x4325D0 inflate_codes_new, 0x433CA0 inflate_trees_fixed, 0x433DC0 png_sig_cmp, 0x433E90 png_check_sig, 0x434060 png_get_io_ptr, 0x434070 png_create_info_struct, 0x4340B0 png_format_buffer, 0x434150 png_set_error_fn, 0x435070 png_read_update_info, 0x435570 png_read_image, 0x436430 png_write_image, 0x436920 png_read_transform_info, 0x43AEB0 png_crc_read, 0x43AEE0 png_crc_error, 0x43B8A0 png_read_start_row, 0x43DE70 png_set_gAMA, 0x43DE90 png_set_hIST, 0x43E120 png_set_sBIT, 0x43E300 png_set_tRNS, 0x43E3A0 png_set_interlace_handling, 0x43E880 png_default_flush, 0x43E910 png_do_pack, 0x43ECD0 png_do_write_swap_alpha, 0x43EE40 png_do_write_invert_alpha, 0x43EFA0 png_do_write_transformations, 0x43F110 png_save_uint_32, 0x43F1A0 png_write_chunk_data, 0x43F1D0 png_write_chunk_end, 0x43FA20 png_write_pCAL, 0x43FCA0 png_write_start_row, 0x440070 png_write_chunk, 0x440510 png_write_gAMA, 0x441170 png_write_filtered_row, 0xF50570 luaD_precall, 0xF52890 auxgetinfo, 0xF529E0 lua_getinfo, 0xF665D0 buffer_meth_send.
- Of the 50 pairs, 45 are zlib and libpng (37 read), 4 are the removed rows, 1 is `inet_pushresolved` 0xF5F330, disproved in batch 10. 0x43DF90 is no longer dropped; its row is in the list.
- Data read for them: version text '1.1.3', 'insufficient memory', the fixed tree sizes 9 and 5, the four pass tables, the PNG signature, 100000.0 and 0.5 for gAMA, and the imports `exit`, `longjmp`, `malloc`, `fflush`, `strchr`, `Sleep` (`k12.py`).
- 0x434060 `png_get_io_ptr` is an 8 byte getter of +0x54. It rests on the field (`png_default_flush` gives the same field to `fflush`) and on its place in `png.c`. Its two callers, 0x417197 and 0x417C27, are outside the library and were not read. It is the weakest of the 41.
- Not read, so still out: 0x4397C0 `png_build_gamma_table`, 0x439EB0 `png_init_read_transformations`, 0x43AFC0 `png_combine_row` (only the start agrees; the function list cuts it at 0x43B001), 0x43B2A0 `png_do_read_interlace`, 0x43EA40 `png_do_shift`, 0x43FE40 `png_do_write_interlace`, 0x441250 `png_write_find_filter`, 0x442270 `send_tree`.

### Batch 13, in this order
1. `m9.py`, `gen8.py`, `cmp9.py lib-538.csv` in the background, then `count.py`. Save the present CSV as `lib-538.csv` first. Expected: up to 41 rows more; check that none of the old rows is gone and that no B line fell to a contradiction.
2. The 8 unread bodies above, two at a time. The text is ready in `bod12/drop.txt` (written by `bod12.py`, 33 seconds); for `png_combine_row` list on from 0x43B001 to 0x43B2A0.
3. 0x42D050-0x4301F0 and the 213 `cls5.py` classes.
- The bodies cost about 1 token for 2 characters: start `gen8.py` before reading, not after.

## Batch 11: list rebuilt, stopped at the context limit in step 3
- `fn-names-library.csv`: 462 to 538 rows (Lua 332, libpng 115, LuaSocket 47, zlib 44), 80 new, 4 gone, 3 renamed. `count.py`: proven 3,913 to 3,974, library 416 to 477 of the function list; comment only 4,381; not looked at 35,958. 104 rows of all lists start outside the function list. When comparing two commits, the last column of `count.py` is all commits together, not the newest.
- libpng is built with PNG_USER_MEM_SUPPORTED (`csrc.py` sets it now). `png_create_read_struct` had the same mistake: 0x434350 is `png_create_read_struct_2`. 0x4365C0 is `png_destroy_struct_2`.
- 11 libpng bodies read whole next to the source by one reader, lines after `# batch 11` in `hand9.txt`: 0x436350, 0x436490, 0x435820, 0x436560, 0x4365C0, 0x4366A0, 0x436670, 0x4366C0, 0x436700, 0x436630, 0x436650.
- 0xF51310 is `traversestack` with `checkstacksizes` inlined; the batch 9 name was wrong (body read).
- Gone by the order rule, not disproved: 0xF50570 `luaD_precall`, 0xF52890 `auxgetinfo`, 0xF529E0 `lua_getinfo`, 0xF665D0 `buffer_meth_send`. The new rows moved the longest ascending run of their files. Read the four bodies.
- C runtime calls of the batch 10 bodies by import name (`crt11.py`, `crt11.txt`): the import names agree, also the ten of `match_class` 0xF57300 (as a set; which letter leads to which test was not compared by import). `memcpy`, `memcmp` and `strlen` in `hashnum`, `match_capture`, `resume_error` and `luaU_header` are not imports there, taken as inlined [inferred]. `f_setvbuf` 0xF59DE0 calls 0xF4EC30 instead of `setvbuf`.
- Sample NOT done as ordered. 25 of the 80 new rows (seed 1111, `s11.py`, `s11.txt`) went through `seq9.py` only: call order, strings and large constants, no wrong name, but no branches or arithmetic. Of the 25 only 0xF51310 and 0x4366A0 were read in batch 11. Some rows have no named call, so the script says nothing about them (`luaO_fb2int`, `getS`, `currentline`, `luaU_header`).
- Still dropped: 50 pairs (24 one relation, 18 order, 5 rival, 3 missing calls). `dr11.py` writes them with relations to `dr11.txt`; the present file is from before the 11 bodies, run it again.
- docs/51 has the entries of batches 9, 10 and 11.

### Batch 12, in this order (1 and most of 2 done, see above)
1. Read the bodies of the sample in `s11.txt` against the source, then the four gone rows.
2. Dropped zlib and libpng pairs with `rd10.py NAME...`, 5 at a time: pngset.c first (0x43DE70, 0x43DE90, 0x43DF90, 0x43E120, 0x43E300, all short), then the others of `dr11.txt`. A pair that agrees gets a B line in `hand9.txt`.
3. 0x42D050-0x4301F0 and the 213 `cls5.py` classes.
- New helpers: `lst.py ADDR...` (listing), `src.py NAME...` (source only). `m9.py`, `gen8.py` and `cmp9.py lib-b10b.csv` together take a few minutes: background. Commit messages must not contain the words that the hook takes for a tool line, for example "regenerated" followed by "with".

## Batch 10: bodies read, list not regenerated yet (stopped at the context limit)
- No row added to the list yet. The 71 pairs below were read whole next to the public source by one reader and agree [verified by reading]; rule (b) of batch 9, not widened. They are in `hand9.txt` after the line `# batch 10`. `m9.py` ran with them, `gen8.py` was stopped before it wrote, so the contradiction test, `count.py` and the sample of 25 are still open.
- Pairs: 0xF54A40 hashnum, 0xF54CB0 computesizes, 0xF54D10 numusearray, 0xF54D90 numusehash, 0xF54FE0 luaH_free, 0xF555B0 rehash, 0xF55C80 luaF_freeupval, 0xF55EA0 luaF_getlocalname, 0xF55EF0 luaZ_lookahead, 0xF55F50 luaZ_init, 0xF55F80 luaZ_read, 0xF4F6C0 luaO_fb2int, 0xF4F770 luaO_str2d, 0xF4FB20 luaO_pushfstring, 0xF50240 luaD_poscall, 0xF504E0 luaD_throw, 0xF50DE0 callallgcTM, 0xF51500 cleartable, 0xF51860 luaC_callGCTM, 0xF51980 remarkupvals, 0xF51E20 currentline, 0xF52540 getobjname, 0xF52760 addinfo, 0xF49DA0 lua_atpanic, 0xF4AB50 f_call, 0xF4BFA0 getF, 0xF4C260 getS, 0xF4C2B0 l_alloc, 0xF56510 luaU_dump, 0xF576B0 end_capture, 0xF57710 match_capture, 0xF64E40 global_select, 0xF66D20 timeout_markstart, 0xF501E0 callrethooks, 0xF502D0 resume_error, 0xF50E50 reallymarkobject, 0xF52000 luaG_checkopenop, 0xF52030 checkArgMode, 0xF524F0 luaG_checkcode, 0xF52510 kname, 0xF526C0 getfuncname, 0xF55280 unbound_search, 0xF55320 luaH_getn, 0xF55560 luaH_resizearray, 0xF55DC0 luaF_freeproto, 0xF55E60 luaF_freeclosure, 0xF60F70 luaU_header, 0xF56080 DumpString, 0xF56110 DumpConstants, 0xF56250 DumpDebug, 0xF563A0 DumpFunction, 0xF57300 match_class, 0xF57420 matchbracketclass, 0xF57530 max_expand, 0xF575D0 min_expand, 0xF66560 buffer_isempty, 0xF66570 sendraw, 0xF66730 recvraw, 0xF667D0 recvall, 0xF66870 recvline, 0xF66C90 timeout_get, 0xF56CC0 math_randomseed, 0xF59AF0 f_read, 0xF59CD0 f_write, 0xF59DE0 f_setvbuf, 0xF5BC00 luaB_corunning, 0xF66BE0 timeout_lua_gettime, 0xF66C40 timeout_lua_sleep, 0xF649B0 select_open, 0xF66B30 timeout_open, 0xF66F10 except_open.
- Wrong pairs found: 0xF5F330 is not `inet_pushresolved` (it pushes retcode, message_id, buffer and kvl: EA code); 0xF54D90 is `numusehash`, not `countint` (inlined there).
- Batch 9 rows: 0x433080 `inflateEnd` holds, whole body agrees. 0x436350 was wrong: seven arguments, so `png_create_write_struct_2`; corrected in the CSV by hand. `gen8.py` would write the old name again: take the line out of `hand9.txt` and build libpng with PNG_USER_MEM_SUPPORTED in `csrc.py`. Check the row of `png_create_read_struct` for the same mistake.
- Not read: 0xF52080 (`symbexec` by its place, inferred), the dropped zlib and libpng pairs (pngset.c and others).
- Not started: 0x42D050-0x4301F0, the 213 `cls5.py` classes, the docs/51 entries of batch 9 and 10, `check-docs-code.ts`.
- Next: fix the libpng define, run `gen8.py` in the background (over 2 minutes), `cmp9.py lib-b10a.csv`, sample, `count.py`, commit. Then the libpng pairs with `rd10.py NAME...` (source next to listing); `q10.py` and `un10.py` show callers and unnamed functions. By the way: 0xF61360-0xF64550 looks like an XML library, perhaps TinyXML (inferred from its strings).

## Batch 9: Lua API, zlib deflate and trees, libpng transformations
- `docs/data/fn-names-library.csv`: 201 to 462 rows (Lua 276, libpng 107, zlib 44, LuaSocket 35); 264 new, 3 gone. 46 start in gaps of the function list and are not counted.
- The exe has no Lua parser, lexer or code generator: none of the 24 long texts of `lparser.c` and none of the 4 of `lcode.c` is in the exe. `f_parser` (0xF50390) hands a text chunk to 0xF60660 (not read, probably the stub of `etc/noparser.c`) and a compiled chunk to `luaU_undump` (0xF610E0). Of `llex.c` nothing is there (batch 20: 0xF52BE0 is `luaT_init` of `ltm.c`). So these three files have nothing more to name.
- Changes to the method: the third range starts at 0xF49000 (cache `xf3.pkl`); a function of the same source file may be inlined although it also has its own body (this removed most false contradictions, for example the type error text inside the `luaL_check` functions); dropped pairs are tried again when the rest is stable; `pos9.py` pairs a callee by its place between two matched calls.
- Proof that goes beyond the rule of batch 8, named in the comment of each row: (a) every call of a matched caller runs in the source order with no unknown callee, so the place fixes the function, and the function also lies in the source order (43 rows); (b) `hand9.txt`: own data table read (`configuration_table` 0xF9C7B0, `bl_order` 0xF9E054, static tree records 0x1147760) or a short body read; (c) a second ascending run of 5 or more functions in one file counts as source order. The compiler moved some functions behind their neighbours, `lauxlib.c` has two runs.
- `hand9.txt` lines with C or P are only proposals from reading call lists and constants; `gen8.py` graded them by the rule. Lines with T or B pass without the rival, order and two-relation tests, but not with a contradiction.
- Cross-check from outside: 23 of the rows had an older name in the symbol lists. 21 mean the same (for example `Deflate_LmInit`, `Png_FlushIdat`); 0x434260 and 0x434290 were `SIGS_ItemProxy__h11` and `h12`, their bodies are `png_get_x_pixels_per_meter` and `png_get_text`.
- Sample (seed 909, `samp9.py`, `seq9.py`): 25 new rows and 10 of the 19 rows with a missing call. `seq9.py` compares the order of all calls and strings and the large constants of the whole body with the source. No wrong name. It does not compare branches or arithmetic; `gen_codes`, `flush_pending` and `lua_pushnumber` have no named call, so it says nothing about them.
- Missing calls of batch 8, causes: the partner had no name yet, an inlined helper, or a body cut in two by the function list (0xF5B8F0 `auxresume` goes on at 0xF5B93E).
- Correct but not proven, taken out: 0xF576B0 `end_capture` (rival), 0xF64E40 `global_select` and 0xF66D20 `timeout_markstart` (order).
- `png_handle_gAMA` and `png_do_read_transformations` print `%u` and `%d` where the source has `%lu` and `%ld`: EA changed the texts, or the version is not exactly 1.0.5.
- Not proven: 91 pairs (45 one relation, 24 order, 18 a rival, 4 missing calls).
- Not done: the 213 classes of `cls5.py`.
- Run order: `m9.py`, `gen8.py`, `cmp9.py OLD.csv`, `st9.py` (state per source file and why a pair was dropped), `seq9.py NAME...`, `cl9.py FROM TO` (call list with constants).

## Batch 8: Lua, LuaSocket, zlib, libpng from the public source
- Versions: zlib 1.1.3 (own copyright strings), LuaSocket 2.0.2 (own string), libpng 1.0.5 (the version check in 0x434350 compares with '1.0.5' at 0x11472DC; the texts fit 1.0.4 and 1.0.5 only), Lua 5.1.1: the texts fit 5.1.1 and 5.1.2 only, and 0xF5AF00 (`getfunc`) has the one call of 5.1.1, not the two branches of 5.1.2.
- `docs/data/fn-names-library.csv`: 201 rows, evidence `library`: Lua 113, libpng 53, LuaSocket 20, zlib 15. 177 are in the function list of `count.py`; 24 start in gaps of that list, so they are not counted. Static functions carry the source file in front (`ldo_growCI`).
- Method: `csrc.py` reads the sources as text (small preprocessor), `xf.py` reads calls, strings and pointers of the exe ranges 0x42D000-0x445000, 0x484000-0x48E000 and 0xF4E000-0xF67000, `m8.py` and `m9.py` pair them, `gen8.py` grades again with the full map and writes the list.
- Proof rule: no caller, callee or library string that contradicts the source, no unmatched function near it in the file that fits as well, and either a string only this function has (102 rows) or two direct callers or callees plus the place in the source order (99 rows). Size is not used. The linker kept the source order inside most object files; 7 rows are out of order and rest on their own string.
- 19 rows have a call or string of the source that was not seen in the exe (inlined, or a partner not matched); the comment names it.
- Sample (seed 808, 25 rows, start of source and listing compared): no wrong name. Shared error found: the source version was read as 5.1.2 first; the run with 5.1.1 gives the same 201 names.
- Dropped by the proof rule: 96 pairs (43 one relation, 27 contradiction, 17 a rival, 7 order, 2 missing calls). They are not in the list.
- Open: the Lua API and auxiliary functions lie outside the range that was read, about 0xF49FC0-0xF4DFFF (for example 0xF49FF0, 0xF4AB10, 0xF4C350, 0xF4C740). They have the most callers, so they are the best next step: widen the third range in `xf.py`, use a new cache name, run again.
- Open: parser, lexer and code generator (`lparser.c`, `llex.c`, `lcode.c`), `deflate.c`, `trees.c` and most of `pngrtran.c`. The seeds need strings; a second evidence source would be constants and the order of the calls inside a matched caller.
- 0xF4E9B0-0xF4ED10 are file functions called by the Lua io library where the source calls the C runtime: EA's, not Lua's. 0xF4EB80 is one stub registered for both `read` and `write`; the row keeps its registered name.
- Not looked at: the 213 classes of `cls5.py`; libjpeg (a copyright string of 1996 is in the exe).
- Run order: `m9.py`, `gen8.py` (`gen8.py s` prints the sample). The sources are expected in the directory `X` of `csrc.py`, outside the repo.

## Batch 7: last big bases, classes by resource type id
- Five of the six bases are named, 204 shared functions: `Audio_AudioSystem` 0x103B018 (124), `UTFFoundation_EAIniFile` 0xFB9220 (23), `Routing_PolygonFootprint` 0x1020AE8 (21), `Audio_EmitterSndPlayer` 0x1031550 (19), `Routing_FootprintBaseImp` 0x10205B8 (17). FootprintBaseImp is the weakest: one member tag in its constructor. Proofs are in `vtable-classes.csv`.
- The call at 0x8B3DA6 only reads a setting. 'AudioSystem' is the name field of the thread parameters; the thread (start 0x8B2A00) belongs to this object.
- 0xFB7B48 stays open: it writes the report text for the exception handler, but no string carries its class name.
- Error of batch 3 found on the way: 0xFCC608 is the table of a member of the crash reporter at +0x864, derived from 0xFB7B48. The constructor 0x58DAC0 keeps its name, 0x58DA90 is now shape-only. It was the only one of 255 named tables with stores that is never stored at offset 0. The correction is in `gen4.py`.
- PackedFile and UTFSocket keep their names, each has a second proof now: the PackedFile constructor 0x4A8F70 names a member 'ResourceLoad/PackedFile/RecordMultiMap'; 0x502410 makes the two classes derived from UTFSocket with the tags 'UTFSockets/DatagramSocket' and 'UTFSockets/StreamSocket'. The constructor is called `DatabasePackedFile_ctor` in an older list, the two spellings are not reconciled.
- Type ids (`rt7.py`): a factory derives from the factory base 0xFB21E8. A resource has the 7-slot resource interface (0xFA1B78 or 0xFB2C04, slot 6 pure there) and returns its type in slot 6. The names come from the managed `ResourceTypes` and `SacsResourceTypes`; the native spelling is not known.
- 60 of 62 tables decided, 58 new names (2 had one): 21 factories, 8 SACS nodes (made by the factory with the same id), 31 resources. Of the resources 11 are made by a factory with the same id, 3 have an allocation tag with the same name, 17 rest on the interface slot alone (the proof column says so). Open: 0xFE32C0 (geometry id in slot 24, another interface) and 0xFFBDB8 (speed tree id, 14 slots shared with factories, but no constructor chain to the base).
- `fn-names-base-2.csv`: 839 rows, 345 new. `vtable-classes.csv`: 116 tables, 35 of them bases.
- Sample (seed 707, `s7.py`): 20 of the 494 older rows and 20 new rows, start of each listing read: no error. By script for all 839: slot value, slot number and table family agree, no pointer in data outside the tables.
- Not checked: whether the 17 resources have a loader in the exe; the bodies behind the slot rows.
- Allocation sites in functions missing from the function list (0x864F20 with 'Audio/EmitterPacketPlayer', 0x8B0A89) are not seen by `chain5.py` and `cls5.py`.
- Run order: `gen4.py`, `gen5.py`, `cid.py`, `rt7.py`, `gen6.py`, `s7.py`. `pre7.py TEXT` lists the functions and tables that use a string.

## Batch 6: names for the base classes
- Relation check first (seed 66, `r6.py`): 15 random rows of `vtable-bases.csv`, constructor or destructor bodies read: no wrong relation.
- Main new proof: a slot function returns a class id, and one managed class has the same id (`ClassId` in the `UI` assembly, the texture step ids in `CASLogic`). The name goes to the table that all other tables with this id derive from. 33 classes this way: 28 UI, 5 CAS. The name is the managed name, the native spelling is not known.
- By hand: `ResourceSystem_PackedFile` 0xFB2600, `Renderer_SceneModel` 0xFF97F8, `UserTool_Undoable` 0x1084DC0, `Audio_Sound_103A930` (own allocation tag plus further tags inside), `UTFSocket` 0xFB9C90 (its debug line). PackedFile is the weakest: one of about 60 allocations has the class tag, the others name the owner. UTFSocket rests on one string.
- 8 more tables are base parts of these classes at another offset: a derived class replaces the table at the same offset. Their slots are called `Class::at0xNN_vfuncNN`.
- `docs/data/vtable-classes.csv`: 46 tables with offset and proof, 20 are bases, 16 of them among the 141. `docs/data/fn-names-base-2.csv`: 494 slot-only rows, 270 from the 1,012 shared functions, 190 only in a new named table, 34 missing slots of batch 3 tables. No descriptive names were given. 125 bases are still unnamed.
- Batch 3 tables read too short: `slots()` stopped at a function missing in the function list or at a false table start (code bytes that look like an address inside the table). `slots5()` in `chain5.py` reads them right; 10 tables gained the 34 rows. `proof2.py` itself is unchanged, so `vt.py` still reads short tables.
- Sample (seed 606, `s6.py`): 20 rows. Slot, table and class held in all; 4 rows had no offset in the name although the table lies at +4. Cause: the id table was taken for the first table of the object. Fixed for all 17 such tables, the offset now comes from the stores and agrees with the thunks. The slot value was compared again for all 494 rows.
- Not proven, next by yield: 0x103B018 (133 functions, the audio system object: init passes the name 'AudioSystem' to a call and stores the object in 0x11DA098; read what that call at 0x8B3DA6 does), 0x1031550 (27), 0xFB7B48 (27, crash report writer), 0xFB9220 (24, INI file), 0x10205B8 and 0x1020AE8 (47, footprints), 0xFA2170 (19), 0xFF9D00 (17), 0x105ECD8 (15), 0x10078F0 (14). 0xFB5BCC and 0xFB8300 return the ids 0x347223D2 and 0x34722300: compare with the public EAIO stream headers.
- By-product, not used: `cid.txt` lists slot functions that return a resource type id of the managed `ResourceTypes` or `SacsResourceTypes`. That can name many resource classes, but a factory can return the same id: tell the two apart first.
- Run order: `cid.py`, `cid2.py`, then `gen6.py` after every `gen5.py` run (it fills the class columns of `vtable-bases.csv` again), `s6.py`. `rank6.txt` and `info6.py` hold the evidence per base.

## Batch 5: base classes from constructor chains
- `chain5.py` follows `this` and fresh blocks through every function that can reach a vtable store, with summaries of the called functions. A constructor writes base then derived, a destructor derived then base. 2,900 vtables, 2,283 relations, 2,017 derived vtables, 363 bases. One pair was seen in both directions (0x112BCF4, 0x112BEA0) and is left out; no cycles.
- `docs/data/vtable-bases.csv`: one row per relation with offset, proof (ctor, dtor) and one function. A base there is an ancestor, not always the direct parent (the compiler drops dead stores). The relation at an offset other than 0 can belong to a member object, it still holds for the two vtables. 0x100DF80 is read 7 slots long and has 3: the scripts cut a base to its shortest derived table.
- Shared functions, counted once each: 1,849 (batch 3 counted 1,451 slot entries of the named classes only). 12 have a named base, 1,012 a base without a proven name (141 bases), 537 no common base (folded, or the base has no table in the exe), 201 sit at different slots (folded), 87 also stand in data outside the known tables.
- Only 2 of the 363 bases have a proven name: `UserTool_UserToolObject` and `Audio_Primitive_Water`. 11 functions named, slot only, in `docs/data/fn-names-base.csv`; one of the 12 had a shape name and keeps it. "Base" means the highest class with a table in the exe.
- Member tags do not prove a base name. Test on blocks with a known allocation tag, taking classes whose member tags are used nowhere else: 16 of 71 equal the allocation tag. Many of the other 55 are a better spelling of the same class, but some name another class (about 5 to 7 by a quick look, for example `Routing/RouteGoal` on `Routing/Route`). Candidates for a second proof, as comments only: 0xFF9D00 `Renderer/SceneObject`, 0x105ECD8 `World/BaseRoofType`, 0x1084DC0 `UserTool/UserToolUndoable`, 0x107BA18 `World/CTProduct`, 0xFBAAB8 `UI/UTFWin/Controls/Window`, 0x10205B8 `Routing/FootprintBaseImp`, 0x1020AE8 `Routing/PolygonFootprint`, 0x103A930 `Audio/Sound`, 0x1002D30 `SIGS/GameSharableItemProxy`.
- Free functions: 0x504E40 steps back to a 16-byte header and frees with the allocator stored there, else with the general one. 0xAE00F0 and 0x76AE00 put the block on a free list under a mutex. Blind second namer (listing only) agreed on all three actions; for the two lists it chose a pool name, the names here claim only the list.
- Deleting destructors: 27 use 0x504E40, 2 use 0xAE00F0, 1 uses 0x76AE00: 30 rows, shape only. The other 2 of the 32 (0x628A40, 0x953AD0) call 0x6679D0 and 0x933D60, which are open.
- Sample (seed 55, `s5.py`): 25 rows, 14 of the 30 destructors and all 11 slot rows; body and vtables read, and both constructors behind the slot rows. No errors. The relations were not sampled by hand beyond the mistakes found while building the script.
- Mistakes of the first runs, fixed: released blocks were read as constructors (117 pairs in both directions), deleting destructors with an unknown table counted as constructors, and code bytes or constants such as 0xFF0000 taken for a vtable start. `slots()` in `proof2.py` still has the last one and also stops at functions missing in the function list, so some batch 3 tables are too short; names given there are not affected as far as seen, slots are missing.
- By-product, not used: with exact end vtables of blocks `cls5.py` finds 213 more classes that pass the allocation tag and second proof (list `cls5.txt`). At least `RunJob`, the `New...Node` tags and `HouseboatAttachment` in it are wrong or already rejected; read before use.

## Batch 4: quality check of batch 3 (items 2 to 5 of the order not started)
- Sample (seed 4242, `s4.py`, `s4d.py`): 30 of the 248 constructors, none of them in the batch 3 sample, and 10 of the 161 `class` rows; body, allocation site and class strings read. Destructors: 0 errors. Constructors: all 30 are constructors of the class with that vtable, 1 has a wrong class name (0x60BFB0). No tag in the sample names a creating method, job or group.
- 0x60BFB0: the constructor gives the service base constructor 0x59ECC0 its own service name, `NPMessageServerService`; the allocation tag says `Services/IPMessageServer`.
- Then two script checks over all 248 (this is outside the sample). `own4.py`: service name argument, and strings of the constructor and destructors against the tag. `near4.py`: which tags the code around the class uses, and how far the allocation is. Only the conspicuous rows of both lists were read.
- Renamed: `Services_IPMessageServer` to `NPMessageServerService` (5 rows), `Services_RADSDK` (0x9E5270) to `InGameAdService` (4 rows).
- Back to comment only, constructor and slots (17 rows): `SIGS_BrowserWinView_DynamicTexture` (0x50A930, the class code lies among UI/UTFWin code), `SIGS_VideoConverter_AudEncoder` (0xF22440), `LotRenderer_HouseboatAttachment` (0xA44320). The class code lies far from the allocation, the code around it does not use the tag group, and no string in the class carries the name. The names are not disproved, only not proven.
- Kept with a note: 0xB63C10 `WaterLODCreator`; its member tags say `World/PondLODCreator`.
- The remaining 245 names still rest on the allocation tag. 80 of the 248 had no string of their own in constructor or destructors, so nothing contradicts them and nothing but the second proof supports them.
- `docs/394`, `docs/68` and `ts3w-1.67.mainthread.csv` hold some of the old names for the creating functions; not touched.
- Corrections are in `gen4.py`: run it after `gen3.py`, else they are lost.

## Batch 3: the tag constructors checked
- Random sample of 25 of the 351 (seed 1224), bodies and allocation sites read: all 25 are constructors, 3 had a wrong class name. 0x6CAF80 is one general material definition that many owners allocate under their own tags. 0xA448E0 builds a list class used by many functions. 0xA1C850 builds the purge message job; its tag names the job that creates it.
- Batch 2 looked at two allocators only. The aligned one, 0x4E3FB0, showed 12 constructors that also get other tags.
- Second proof (script `proof2.py`): the class carries a member tag that starts with its own tag; or tag, constructor and vtable are used for nothing else and the highest member reached by the constructor and the slots ends at most 8 bytes before the end of the block. Every call site must carry the same tag.
- Result for the 351: 227 kept, 89 back to comment only (no second proof), 35 back to comment only as wrong (12 other tags, 1 list class, 22 by reading the tag against the other strings of the class). The 22 are one reader's judgement, no blind second namer; the list is `HAND` in `gen3.py`. 21 constructors are new, found by the same proof.
- A class name that passes still comes from the tag; the 227 bodies were not all read. A tag that names the creating method and has no other string in the class can still slip through.

## Batch 3: `docs/data/fn-names-vtable.csv`
- `class` 161: deleting destructors and destructors of the 258 classes with a proven vtable. The destructor stores the vtable of the class and is called by its deleting destructor.
- `slot` 891: `Class::vfuncNN`, NN = slot number in decimal. The function pointer lies in that one vtable and nowhere else in the exe. 1,451 slot entries point to functions that are also in another table (inherited or folded by the linker): no name.
- `thunk` 126: import name, or the name of a target that is proven. 139 jump thunks have a target without proof. Imports 2 not found.
- `shape` 1,346: the whole body matches the pattern; the name carries the address and no class, because the linker folds equal bodies. 153 with an older name were left alone.
- Deleting destructors with another free function (32: 0x504E40 27 times, 0xAE00F0, 0x76AE00) are open; read those three first.
- 22 slot, thunk and shape rows drawn at random were compared with their listing: no error. 7 destructors were looked at in an earlier run of the script; the final `class` rows were sampled in batch 4.

## Lists
- `docs/data/fn-names-outward.csv` (session 1): 33 named, 2 unnamed (0xA8F6B0, 0xA8CB60). The four async loader rows are settled: all are methods of the object behind vtable 0xFFD388. 0xFFD39C is slot +0x14 of the same table, not a second vtable.
- `DatabasePackedStream` was wrong for all four rows. 0x72C6C0 and 0x72D790 are `PackedStream` (vtable 0xFFD790, constructor 0x72CC60). 0x734710 and 0x7347C0 are `ShadowedDBPF` (vtable 0xFFE078 at +8, constructor 0x7342F0, block tag at 0x737950). The old tag is only the allocator name of a string inside 0x72D790.
- `docs/data/fn-names-outward-2.csv`: 35 functions with many callers, 31 named, 4 unnamed. Proposals fixed by checksum, second namer blind, agreement judged by the first namer. Where only the action was agreed the name claims only the action (0x7D77C0 `AndByteAt14`, 0x7D7760, 0x7D7840, 0x4E3F90, 0x935770). Those five and 0x7282F0, 0x728760, 0x728DB0 got their final wording after the second namer's answer. Unnamed: 0x7D8290, 0x7D81A0, 0x406260, 0x728450.
- `docs/data/fn-names-mechanical.csv`: 131 Lua library functions (kind `registered`: name and function pointer side by side in a table of the exe) and the tag constructors (kind `tag`), graded again in batch 3.

## Next (older list; the current order is under batch 14)
Batch 10: the 91 dropped library pairs with `seq9.py` (most need the body read: `ltable.c`, `lobject.c`, `lfunc.c`, `lzio.c`, `pngset.c`), then the unnamed code before zlib, 0x42D050-0x4301F0 (EA code around embedded JPEG data and an unknown compressor; not read, no library known). Then the 213 classes of `cls5.py` (own tag and block size agree, not named yet) together with allocation sites outside the function list, then the smaller bases 0xFA2170, 0xFF9D00, 0x105ECD8, 0x10078F0. Older order: item 2 (accept a match on constants, strings or call structure, not on size), then 0xACD140, 0xACA060, 0xD8AAC0 and the callers of 0x7D77C0. Left from batch 5: names for the 141 bases (start with the candidates above, they unlock up to 1,012 slot names), the 213 classes of `cls5.py`, 0x6679D0 and 0x933D60.
1. The 494 vtables without a proven class (`vt.py` prints why): 187 have several tags, 133 share a tag. A base class shows when its constructor is called by the constructors of the others; then the functions in several tables can get the name of the base class.
   Read the actions of the slots of the classes in work (AsyncLoader, ShadowedDBPF, Lot managers) with one blind call per class.
2. Lua, LuaSocket, zlib and libpng core from the public source, starting at the 131 library functions.
3. Not reached: 0xACD140 (6.6 KB of listing) and 0xACA060 (16 KB of listing, loads the lot layers; its save context calls are named now). Read the callers of 0x7D77C0 for the class of the save context, that settles 0x7D7760, 0x7D7840, 0x7D8290, 0x7D81A0.
4. Async loader rest: 0x728450, 0x7294F0, 0x7297E0, 0x729CD0, 0x729E10, 0x72A020, 0x72A150, 0x728C30, 0x729060.
5. More callers first: 0xD8AAC0 (2,262), 0xD9A860 (1,085), 0xD89D40, 0xD89D90, 0x4E5920, 0x6D4AE0, 0x7D3AF0, 0x406260.
6. Resource rest: 0x4EB3B0, 0x735320, 0x7355A0, 0x4A7B80, 0x4AC9C0, 0x4ACBB0, 0x4AD020, 0x4B05F0, 0x736610, 0x7366B0, 0x5BC1F0. Lots rest: 0xACE910, 0xAB69F0, 0xC6DF70, 0xC6DFC0, 0xC5FB00 and the lists in the handoff of the lots branch.
7. At the merge: the lots branch and this one both append to `docs/51`.

Batch 5 scripts, in run order: `gen3.py` and `gen4.py` when the older lists change, then `chain5.py` (one minute, writes `chain5.pkl`), `gen5.py` (writes both batch 5 lists), `s5.py` (sample). `an5.py` holds the shared part. `chain5.py` once ended without output and without an error, so check that `c5.txt` has its counts.

Batch 3 scripts, in run order: `proof2.py` (reads the batch 2 list; run it only with `mechanical-batch2.csv` in place), `vt.py`, `gen3.py` (writes both lists, starts from `mechanical-batch2.csv`), `chk3.py` (sample). `mk.py` would overwrite the batch 3 grades: do not run it.

Local tools: `game-copy/names2/` in this worktree (ignored by git, lost with the worktree): `ix.py` (callers `c`, listing `d`, vtable `t`), `hot.py`, `blind.py`, `write.py`, `mk.py` (writes the mechanical list), `tags.py`, `lua.py`, `mech3.py` (patterns). The older `ix.py` in `ghidra-names-a/work/outward` cuts the last byte of each function and does not load the native-call names.

selftest-all did not run. No process of this lane is alive.

## Merge of lanes 7 to 10 (merge/fn-names-lanes-1224, 2026-12-24)

- 239 names (60, 59, 60, 60), 475 with lanes 1-4; no address or name twice in the eight lane files. Open: 0xD82C38 (not a function start).
- Lane rows taken out of the four work lists; `run25.sh` seeds 451 and 452 gave identical lists. `count.py`: 7,045 proven of 47,417.
- Not a landing on master: that comes after the third fold. Keep the lane worktrees (frozen proposals).

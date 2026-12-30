# Resource names, grading again: done (2026-12-24)

Branch `feature/fn-names-regrade-resource-1224`, from `feature/fn-names-collect-1224` (df70ddaf6a). Worktree `.claude/worktrees/fn-names-regrade-routing1-1224` (reused; the routing branch stopped at 740be3f232, 0 rows). Result: `docs/data/fn-names-regrade-resource.csv`, rules: "Lane rules" in `fn-names-anchors-1224.md`.

- 159 rows in `ts3w-1.67.resource.csv`. 4 are left out because lane G2 already has them, unnamed: 0x401AC0, 0x402160, 0x4A0A00, 0x4A3870. The other 155 were graded, no row is left.
- All bodies were read blind, as decompiled code. 8 names are confirmed by a string in the own body and a blind second namer; 147 are unnamed.
- 0x403030 rests on a four-character constant (`STRM`), not on a normal string. The collector may be stricter.
- 0x402280 lost its name on purpose: both namers read a shutdown of the manager, but the second one had low confidence in the object.
- Same meaning as before for seven of the eight; the lane's old spelling was `RWFS_`/`DBPF_`. Changed: 0x402100 is `RwFileSystemManager_Create`, it was `RWFS_Manager_Init`.
- After the commit of the names: docs, `native/`, `mods/`, `tools/` and the native-call table were searched by address. No table row, and no game test that gives a name. Matches were read as one-line extracts.
- No hook of ours has a site at one of these functions. The hits on 0x4AFD40 in `ts3addr-ea169.h` and `ts3bytes-ea169.h` are addresses of EA 1.69, not of Steam 1.67.

## Wrong-name patterns
- Automatic names from an allocation tag name the tag, not the action: 0x4021D0, 0x402410.
- A float constant that reads as text: `str_Kn` at 0x404D30.
- A caller's name on shared container code: `CasTexCacheList_EraseNode` at 0x4A8400 is a plain tree erase.

## Open
- docs/364 line 90 calls 0x4A6EB0 the package's size. The body only returns the field at +0x344 under the lock; what the field holds was not checked.
- `targets-F.csv`: the 30 `yes` rows are done, 15 in lane G1 and 15 in lane G2, 0 named. Nothing is left of the first batch.
- The symbol files were not changed.

Local work files: `game-copy/ghidra-names-a/work/rs1/` (`show.py` prints bodies, `write.py` writes the CSV) and the project copy `game-copy/ghidra-names-rt1/` (481 MB, can be deleted). The blind dump reports 5 names left, all members or parameters of Windows types. Selftest-all did not run. No process of this lane is alive.

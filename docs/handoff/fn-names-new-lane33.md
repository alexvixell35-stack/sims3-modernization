# Function names, lane 33: handoff (2026-12-24)

**Lane 33 is CLOSED (2026-12-25): 289 names, nothing left to draft or judge.** See "State" and "Next step".

Branch `feature/fn-names-lane33-1224`, worktree `.claude/worktrees/fn-names-lane33-1224`. The base is the list commit on `feature/fn-names-lanes23-38-1224` (lanes 1 to 22 as on the Lenovo's 83f84fa114, plus 23 to 38). Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 300 rows with `lane` 33 in `docs/data/fn-lanes-new.csv`. Areas [inferred, from callers and strings]: renderer 206, resource loading 32, base 27, script boundary 18. Names go only to `docs/data/fn-names-new-lane33.csv`. Lanes 19 to 22 belong to the Lenovo: never push to their branches.

300 of these functions have a direct link (call, neighbour, same table) to a function of lanes 11 to 22. Before you start, look up the names those lanes gave by then, and do not name their functions.

## Checks of the list
- No address is in another lane of the shared list, lane 32 included, or in a name list on master or any local or fetched `fn-names` branch (81 refs, 59 files) [verified by script, `l33g1/w/ovall.py`, after a fetch on 2026-12-25].
- All 300 are function starts in the function index [verified by script, `l33g1/w/start.py`]. Four to look at before their batch: 0x713080, 0x713430 and 0x714F00 lie inside the index entry 0x712C20 to 0x715D1B, which may have a false end; 0x6FDBE0 and 0x713080 have no padding before them. The listings of 0x713080, 0x713430 and 0x714F00 start and end cleanly [verified: listing, part l33g2q].

## Working folder
`game-copy/names2` is a real copy from lane 32 without its batch folders (20 MB, no links); the script paths point to this worktree. The exe and `facts2.tsv` in the main checkout are shared, read only. Never delete the worktree: the frozen proposals exist only there. `bash l33g1/w/show.sh N` writes the listings and callers of batch N; `python l33g1/w/pl.py ADDR..` prints full plain listings with all pushes.

## State
289/300 names accepted, final (the csv has 296 rows; 0x6EF500, 0x726A60, 0x726B20, 0x727E80, 0x7E07B0, 0x7E0910 and 0x7E0DF0 are library functions and library functions do not count for the lane; the counts per batch below are csv rows): batch 33-1 has 25 of 25, batch 33-2 22 of 25, batch 33-3 18 of 25, batch 33-4 25 of 25, batch 33-5 23 of 25, batch 33-6 23 of 25 (parts l33g2k to l33g2p, all judged and added 2026-12-25). Batch 33-7 has 23 of 25, batch 33-8 23 of 25 and batch 33-9 has 23 of 25 and batches 33-10 to 33-12 have 75 together so far: parts l33g2q to l33g3b, judged and added 2026-12-25. Parts l33g3c (15 rows from the back of the lane) and l33g3d (0x7172B0, the last row) are judged and added too. The other 11 of the 300 are library functions and do not count: the seven above, which have a csv row, and 0x727EF0, 0x728DE0, 0x728EE0 and 0x72E4E0, which have none. Details of judged parts and possible EA bugs 1 to 69: section "Archive" at the end of this file; do not read it for a new part.

## Next step
None in this lane. What is left for others: the merge of the branch (double names against lanes that are not merged yet, counts, docs index), and the open questions of the parts in the archive (last one: possible EA bugs 68 and 69).

Notes for later use of the tools:
1. Search double names and older rows with `bash game-copy/names2/l33g2p/names.sh REGEX` in the worktree root (about 20 s over all fn-names refs). (Symbol files write addresses as 0x00.., so search with `0*` before the address); 0x709200 goes to the back of the lane (to search names on other branches use one `git grep -h -o -E "^0x[0-9A-F]+,(NAME1|NAME2),"` over the commits of all refs with fn-names in the name, with `-- "docs/data/fn-names*.csv" "tools/ghidra/symbols/*.csv"`, a few seconds; `l33g2l/namesearch.py` over all refs is too slow); 0x6FDA70 and 0x6FDBE0 have agent-read names in the same render.csv, so they go to the back of the lane. The other rows without a name in batches 33-2 and 33-3 are at the back of the lane (see "Overlap rule"). Helpers in `game-copy/names2`: `python l33g2h/w.py FUNC:FROM:TO ..` prints a window of a body with names (keep windows small, three wide ones cost 20k tokens); `python l33g2h/scan.py REGEX FROM TO` finds instructions in a range of functions.
2. Look up the neighbours in the other lanes first: lane 26 has 0x6E1310 and 0x6E1390. One `git show` per file and ref takes minutes; `git cat-file --batch` over the unique blobs of all refs takes seconds.
3. For a judge: 0x6E2760 and 0x6F6F10 are long, print only the part you need (`pl.py ADDR | tr ';' '\n' | grep`). Check "at most" and "at least" against the direction of the jump, and read a jump table instead of guessing its order (both were wrong in the draft of l33g2f).
4. Names in other lanes: `python game-copy/names2/l33g2g/dup.py ADDR.. 6E1310` in the worktree root (it also reads `tools/ghidra/symbols` and `tools/ghidra/names`; the older `l33g2f/dup.py` does not). The last address is a control and must be found; the script needs some minutes, so run it in the background.

## Overlap rule (coordinator, 2026-12-25)
- Script labels, labels that are only inferred and `Parent__hN` placeholders on the branches fn-names-lots, map and resource (1224) count as unnamed: do not skip them.
- Only rows whose old name came from an agent that read the body go to the back of the lane (about 26 unfinished rows, with `tools/ghidra/symbols/ts3w-1.67.render.csv` of the branch fn-names-render-1224 counted in).
- If such a row is named here, keep our name and put the old one in the column `conflict`. Read the disassembly again when the meanings differ.
- Moved to the back in part l33g2h, from the same render.csv: 0x6EB1E0, 0x6EB990, 0x6EC0C0.
- Moved to the back in part l33g2i, from the same render.csv: 0x6EE970, 0x6EED70, 0x6EF260, 0x6EF500.
- At the back before that, all from that render.csv: 0x6E8F90, 0x6E9090, 0x6E9390.

## Lessons from lanes 15 to 18
- The blind reader must not use the `|` character inside a field.
- One agent closes at most one or two batches of 25, at about 115k tokens. Then a fresh agent goes on from this file.
- The blind reader gets only its input file, copied alone into an empty folder.
- Freeze the proposals by sha (`prop0.sha`) before the blind reading.
- Push with the personal token, never print it: `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" timeout 120 git -c credential.helper= -c 'credential.helper=!gh auth git-credential' push dev feature/fn-names-lane33-1224`. The default login answers "Repository not found".
- A pr-preflight warning without text is known; it does not block.
- Names of lanes that are not merged yet (5, 6, 6b, 11 to 18 and the other new lanes) are not all in this worktree: the merge checks for double names.

## Make the worktree (done 2026-12-25 with lane 32 as the source of the copy; kept for reference)
In the main checkout, Git Bash. Needs the branch `feature/fn-names-lanes23-38-1224` (local, or fetched from dev) and only reads the lane 23 worktree.
```
N=33; W=.claude/worktrees/fn-names-lane$N-1224
timeout 300 git worktree add -b feature/fn-names-lane$N-1224 $W feature/fn-names-lanes23-38-1224
mkdir -p $W/game-copy/names2
(cd .claude/worktrees/fn-names-lane23-1224/game-copy/names2 && tar -cf - --exclude='l23g*' --exclude=__pycache__ .) | tar -xf - -C $W/game-copy/names2
sed -i "s/fn-names-lane23-1224/fn-names-lane$N-1224/g" $W/game-copy/names2/*.py
```

## Batches
12 batches of 25. The order is group, then address. Addresses of batch N, run in `game-copy/names2`:

`N=1; awk -F, '$1==33' ../../docs/data/fn-lanes-new.csv | sort -t, -k2,2n -k3,3 | sed -n "$((25*N-24)),$((25*N))p" | cut -d, -f3`

Close a batch (judged, added, committed) before you start the next one.

## Steps for one batch (example 33-1, folder `l33g1`)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Make the folder `l33g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments. All numbers in the listing are hex, also shift counts.
3. One line per function in `l33g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l33g1/prop0.txt > l33g1/prop0.sha`. Before a later correction copy the file to `prop0-frozen.txt` and note the change here.
5. Blind input: `python b44/bl.py l33g1/prop0.txt l33g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints. Copy the answer to `l33g1/blind/out0.txt`.
7. Check `sha256sum -c l33g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l33g1/approved.txt`, one per line, then run `python addlane.py 33 l33g1`. Run it twice: the second run must change nothing.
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

## Archive: judged parts (reference only)

### Batch 33-1 part 1 and the old state text
39/300 names accepted. Batch 33-1 is closed (25 of 25), batch 33-2 has 14 of 25. Batch 33-1: the listings are made (`l33g1/w`). Part 1 (folder `l33g1`) is drafted, frozen, blind read, judged and added (2026-12-25). Part 2 (folder `l33g1b`) is judged and added too (2026-12-25). Part 3 (folder `l33g1c`) is blind read, judged and added (2026-12-25). Part 4 (folder `l33g1d`) is judged and added (2026-12-25). Part 5 (folder `l33g1e`) is blind read, judged and added (2026-12-25). Part 6 (folder `l33g1f`) is blind read, judged and added (2026-12-25): 0x6E1D70, the last one of batch 33-1, and the first two of batch 33-2. Part l33g2b (0x6E2500, 0x6E3770, 0x6E3AF0) is blind read, judged and added (2026-12-25). Part l33g2c (0x6E3BF0, 0x6E3D60, 0x6E4210) is blind read, judged and added (2026-12-25). Part l33g2d (0x6E4290, 0x6E43F0, 0x6E4440) is blind read, judged and added (2026-12-25). Part l33g2e (0x6E44A0, 0x6E47F0, 0x6E4920) is blind read, judged and added (2026-12-25). Next address to draft: 0x6E72D0 (folder `l33g2f`).

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6DCBE0 | `ModelProxy_SetModel` | kept |
| 0x6DCF60 | `ModelProxy_FixupLODCallbacks_RemoveIfOfType` | renamed from `ModelProxy_RemoveFixupCallbacksOfType` |
| 0x6DCFC0 | `ModelProxy_EndDelayedSwap` | kept |
| 0x6DD530 | `ModelProxy_RemoveFixupCallback` | kept |
| 0x6DD600 | `ModelProxy_SetFixupCallback` | kept |

The blind reader gave the same action for all five; the differences were in the class word only (StreamedAsset, EntryList). The frozen draft is `l33g1/prop0-frozen.txt` (sha256 `e5549730295c...`). Changed after the freeze: the name of 0x6DCF60, its 4th argument (a pointer to the type id), the full name of 0x5A9FA0, the byte of 0x6DCFC0 without swap data, and an [inferred] mark for "loaded" and "shown" in 0x6DD600.

- Class word ModelProxy confirmed: 0x71AB80 allocates 0x78 bytes with the tag Renderer/SwarmRenderer/ModelProxy and runs the constructor 0x6DD580 on them (0x71AB90 to 0x71ABC1) [verified: listing]. The scene model holds the same object at 0x210.
- 0x6DCF60 is a static helper that only moves entries and gives the new end; it frees nothing. The old name said "remove", which is the work of 0x6DD530. The list tag gives the class word; 0x6F92F0 is the same helper for another list (0x6F8DA0).
- The byte of 0x6DCFC0: 0 is complete, 1 is abort. 0x5A9FA0 writes 0 (0x5AA16C) and 0x5AA1A0 writes 1 (0x5AA248); 0x703CB0 compares the message at 0x70450C and passes the byte on at 0x7048C1. 0x702E52 and 0x703A4C only pass the message id to a slot of another object, probably to register and unregister [first part verified, last part inferred].

#### Possible EA bugs (look only, no fix)
1. 0x6DCBE0, setting the current model again leaves another waiting model: **confirmed in code**. The return at 0x6DCBFE leaves 4 and 0xC as they are, 0x6DC5B0 moves 4 to 0 later (0x6DC983 to 0x6DC99C), and neither 0x6F4910 nor 0x700150 checks or clears the waiting model [verified: listing]. Player effect: an object could end with the wrong model when A, B, A are set without a delayed swap before the LOD of B is loaded [inferred, no game path that does this was found]. A completed delayed swap always writes 4, so it does not have this problem.
2. 0x6DD160, the LOD index at 0xC of new swap data: **confirmed in code that it is not set there; no harmful path found**. The allocator (0x4E3F90, 0x4E69D0, 0x4E5E40) does not clear the block: the only fill call under it (0x4E5789) is for a pool header [verified: listing, for the small block path]. Only 0x6DC5B0 sets it, at 0x6DC73E, 0x6DC76E and 0x6DC79E, always before the ready callback at 0x40 runs for that swap (0x6DC7E9 to 0x6DC81A). The game code read waits for that callback or runs from it: Sim.cs:44896 and 61733, CASLogic.cs:12121, BuffTransformation.cs:146. SimBuilderTask.cs:828 waits for its own Done flag, not followed further. An early complete would read old memory, but a too high index is limited at 0x6DCFF7 and a negative one is skipped at 0x6DBF3C and 0x6DCC2D, so the effect is at most a wrong first LOD [inferred].

### Batch 33-1 part 2: judged and added (2026-12-25)
Folder `l33g1b`; the frozen draft is `prop0-frozen.txt` (sha256 `ea759b2bd6e5...`). All five names kept, none open.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6DDA90 | `Renderer_ParticleJetRateFixupLOD_RateToControl` | kept, action corrected |
| 0x6DDC70 | `Renderer_ParticleJetRateFixupLOD_GetCurrentRate` | kept |
| 0x6DDDE0 | `Renderer_ParticleJetRateFixupLOD_ctor` | kept |
| 0x6DE6D0 | `CameraFade_GetFadeFinishDistance` | kept |
| 0x6DE700 | `CameraFade_GetFadeStartDistance` | kept, address corrected |

The blind reader gave the same action for all five; only the class words differed (TimedBlendEffect, FadeType: its input has no strings). Its inner and outer distance are our finish and start.

Changed after the freeze:
- 0x6DDA90: the result is at least 1.0, not at most 1.0 (0x6DDAD7 to 0x6DDAE2); the blind reader had this right.
- 0x6DDDE0: the two floats are the script parameters only from 0x6FF190; 0xBEE570 passes values of its own.
- 0x6DE6D0: the distance is to a box and the result is limited to 1.
- 0x6DE700: the read of the type starts at 0x6D845A; 0x6D8456 is inside an instruction.

Checked [verified: listing and the bytes of the exe]:
- Start and finish: the key strings in 0x6DE490 give 0x1158ED0 object start (default 0.5), 0x1158ED4 rabbit hole start (2.0), 0x1158ED8 object finish (0) and 0x1158EDC rabbit hole finish (0). In 0x6F6F10 the result of 0x6DE6D0 goes to stack slot 0x2C and that of 0x6DE700 to 0x20 (counted without the pushes); 0x6F71F0 to 0x6F7208 divides by slot 0x20 minus slot 0x2C.
- 0x6DDC70 goes linear between the converted values and turns the result back (0x6DDD96 to 0x6DDDAC). 0x6DDBD0 is (50 / v - 1) / 49, limited to 0 and 1.
- The control block at 8 (start value, start time, end value, end time) is the 4 float value of DynamicParticleJetRateControl (0x6DDF19, 0x6DDFA6, 0x6DDFAA).
- The tag 0xFFA034 stands at all three call sites of the constructor.

#### Possible EA bug (look only, no fix)
3. A jet rate change starts again when a model LOD is prepared: **confirmed in code**. 0x6DDAF0 does not begin from the current rate: it converts the old start rate at 0x18 again (0x6DDB34 to 0x6DDB62) and writes start time now and end time now + duration (0x6DDB67, 0x6DDB98). Only the constructor writes 0x18, and only 0x6FF190 asks for the current rate (0x6FF76F), for a new fixup. 0x6DDE60 calls 0x6DDAF0 without a condition (0x6DDF00). The byte that would make 0x6DC150 skip a fixup is always 0 here (0x6F49CA). 0x6DC5B0 runs 0x6DC150 for a new LOD when the byte 0x5D is set (0x6DC895, 0x6DC9D5), and 0x6DBDE0 sets it when it takes another LOD (0x6DC0F2). 0x6DCED0, called after other visual overrides, runs it too [verified: listing]. Player effect: a fountain jet that was turned off (FountainJet.cs, 1 to 0 in 1 second) can spray again for about a second when its LOD changes or another override is set [inferred, not seen in game].

### Batch 33-1 part 3: judged and added (2026-12-25)
Folder `l33g1c`; the frozen draft is `prop0-frozen.txt` (sha256 `efeb21199218...`). All five names kept, none open.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6DE7E0 | `CameraFade_SetObjectFadingEnabled` | kept, action and purpose completed |
| 0x6DE920 | `CameraFade_RegisterFadeObjectsCommand` | kept |
| 0x6DEAC0 | `StateNotifier_ctor` | kept |
| 0x6DEB00 | `StateNotifier_ReleaseHold` | kept, purpose completed |
| 0x6DEB40 | `StateNotifier_RemoveDependencyState` | kept |

The blind reader gave the same action for all five; only the words differed (GlobalFlag, MessageListener, StateArbiter: its input has no strings). The class word StateNotifier comes from lane 14 (0x6DEA70 `StateNotifier_SetState`).

Changed after the freeze:
- 0x6DE7E0: the message goes out also when the stored byte did not change (the switch DisableObjectFading turns a 1 into 0). With 0, models with the flag 0x200000 can still get the fade bit (0x6F4E32).
- 0x6DEB00: 0x6DEB40, 0x6DEBB0 and 0x6DECB0 do change the state during a hold.

Checked [verified: listing and the bytes of the exe]:
- The byte 0x1158F0C is field 0x3C of 0x1158ED0 and is read at 0x6F4E2A. 0x704EBF calls slot 0x90 of each model, which is 0x6F4E10 in six vtables (0xFF97F8 first).
- The strings are fadeObjects (0xFF7210) and its usage text (0xFF7128); slot 0x10 of 0xFF74E8 is 0x6DE8A0. 0x96EBE0 sends the opposite of its argument (0x96EC48).
- Still [inferred]: slot 0x1C of the message server puts the message in a queue, and the third argument 1 of slot 0x24 makes the server keep a reference. The server class was not read.

#### Possible EA bug 4: not a bug (no effect found)
The hold of a model LOD is not kept when a dependency is added or removed. The gap is in the code: 0x6DEBB0, 0x6DEB40 and 0x6DECB0 set the state without a look at the byte 0xC, only 0x6DEC20 tests it (0x6DEC6A). The only hold is in the CAS model build, from 0x5DC073 to 0x5D86AE, and the state can become 3 in between (0x5CD126, through 0x690F20 and 0x6DED60). But nothing uses it there:
- The build is one call: 0x5DC000 makes the LOD, sets the hold and calls 0x5D8430 (0x5DC219), which releases it. The LOD is new and is only stored at 0x158 of the builder [verified: listing].
- The getter 0x5C9590 has six callers. 0x5E229B and 0x5F06C9 run after the build in the same function. The other four (0x5E0100, 0x5E0130, 0x5E0CB0, 0x5E0CE0) only pass the LOD to 0x5C8700 and 0x5C8750, which walk its drawables and do not read the state [verified: listing].
- The build step compares the state with 3 at 0x5E2324, after the release. The release takes the state from the counts again, and the counts are also kept during the hold, so an early 3 does not stay [verified: listing].
- Nobody is notified: 0x6DED60 is the only direct caller of the constructor that links a DependencyEntry to a target, and all six calls of 0x6DED60 have the object at 0x2C or 0x30 of a drawable (its materials) as target, never a LOD. The direct calls under the build (289 functions, 5 levels) do not contain a reader of the LOD state [verified by script and listing].
- Player effect: none [inferred: calls through vtables and what 0x5C8420 and 0x5C8490 do were not followed].

### Batch 33-1 part 4: judged and added (2026-12-25)
Folder `l33g1d`; the frozen draft is `prop0-frozen.txt` (sha256 `f6868e9fd1e5...`). All five names kept, none open. The addresses are in no other lane and in no name list (82 refs, 59 files) [verified by script].

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6DEBB0 | `StateNotifier_AddDependencyState` | kept, purpose completed |
| 0x6DEC20 | `StateNotifier_ChangeDependencyState` | kept, the draft was right |
| 0x6DEDE0 | `StateNotifier_ReleaseDependency` | kept, purpose completed |
| 0x6DEE60 | `StateNotifier_RemoveAllDependencies` | kept |
| 0x6DF190 | `RenderPickManager_Shutdown` | kept |

The blind reader gave the same action for four; for 0x6DEC20 it was wrong on one point. Its class words differ (StateNode, ResourceHolder: its input has no strings).

- 0x6DEC20 with equal states: 0x6DEC2A jumps to 0x6DEC6A, which is the test of the hold byte and not a return. So only the counts are skipped, the state is still set. In practice 0x6DEA70 calls listeners only after a change (0x6DEA7C) [verified: listing].
- The argument order is old, new: 0x6DEA9C to 0x6DEA9E push new, old, notifier, and 0x6DED40 passes its 2nd and 3rd argument on in that order [verified: listing].
- 0x6DEE60: that the list is normally empty in the destructors stays [inferred].
- 0x6DF190: the values at 0xC and 0x10 are not owned. 0x79A160 returns the index of a shader parameter in a table (0x79A173 to 0x79A191), so no leak. Between the call at 0x6E9A18 and the free at 0x6E9A2C there is only an empty function (0xC0FD60). The renderer shutdown destroys the object at its field 0x24 before (0x6E99A2 to 0x6E99B1), which explains why this function only clears the pointer. What the object at 0x24 is was not looked at. The word Shutdown is a choice (medium), the action is certain [verified: listing].

Changed after the freeze: the byte limit in 0x6DEBB0, and in 0x6DEDE0 that two callers pass the new material for 0x30.

#### Possible EA bug 5: a mistake in the code, not a bug for the player
When the material at 0x30 of a drawable is replaced, 0x68ECA6 and 0x690BCB release the dependency of the new material and not that of the old one [verified: listing]. The release only runs when 0x30 already holds something (0x68EC8B, 0x690BB0), and it is empty in every known call:
- The constructor sets 0x30 to 0 (0x68FA80). Between 0x68E940 and 0x691100 only 0x68EC60 and 0x6909E0 write another value to it [verified by script; a write inlined elsewhere was not searched for].
- 0x5CAB8B, 0x5CACBA, 0x5CADBA and 0x5CAF2A copy into a drawable that was made just before in the same function [verified: listing].
- 0x6DB1D1 copies into the drawables that 0x6DB1A9 has just made: 0x6DACA0 destroys the old ones first and makes new ones (0x6DACA4 to 0x6DAD9F) [verified: listing].
- The LOD loader makes the drawables at 0x6DA2BA and handles each one once. The calls at 0x6DA904 and 0x6DA9EB exclude each other (jump at 0x6DA8C7, and 0x6DA91B jumps over the second) [verified: listing].
- The roof renderer, 0xB9E63E: 0xB9E5D0 has one caller, 0xBA05F6 in 0xBA0470. That function first makes a new model (0xBA0493; its drawables come from 0x6D4FEB, and 0x6D4C80 sets only 0x2C, at 0x6D51D9) and a new scene model (0xBA0512, 0xBA0524), and gives it the new model (0xBA055B). 0xB9E5D0 takes the model from that scene model and passes each LOD and drawable once [verified: listing]. The fixup that can run in between (0xBA05E3 to 0xBA05F2) was not followed; a clone copies an empty 0x30, and no fixup calls 0x68EC60 directly [inferred that it stays empty].
- Player effect: none. A hook or a new caller that sets 0x30 twice would meet the mistake.

#### Possible EA bug 6: the limit is real, no case in the game found [inferred]
The counts at 0xD to 0xF are single bytes without a limit (0x6DEBC6 to 0x6DEBD0, 0x6DEC3B to 0x6DEC47) [verified: listing].
- Not only exactly 256: a LOD with more than 256 waiting materials also passes 256 when it is built and again while the materials get ready, one by one. At that moment the count reads 0 and the LOD can become 3 (ready) with 256 materials still waiting [verified: arithmetic of the listing].
- A material waits in state 2 (0x6C9E2B to 0x6C9E33) until its own counter at 0x48 is 0, then it gets state 3 (0x6C9F49 to 0x6C9F4F, 0x6C9794, 0x6C99E2). So it is the count at 0xF that can pass 256 [verified: listing].
- Nothing in the loader stops it: the number of drawables is a 32 bit value from the file and goes to 0x6DACA0 without a limit (0x6DA2B4 to 0x6DA2BA). Each drawable has up to two materials (0x2C and 0x30). The same material used twice counts once (0x6DEDCA) [verified: listing]. The model builder 0x6D4C80 takes its number from a list (0x6D4F93 to 0x6D4FEB); a limit in its callers (floors, roads, lot sea, skirts, roofs) was not looked for.
- So custom content or a generated model with 256 different materials in one LOD, all waiting at once, could reach it [inferred]. No model of the game was counted.
- Player effect: at most a model that is shown before all its textures are there, for a short time [inferred, not seen in game].

### Batch 33-1 part 5: judged and added (2026-12-25)
Folder `l33g1e`; the frozen draft is `prop0-frozen.txt` (sha256 `c4d014dcdfca...`). All four names kept, none open.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6DF1D0 | `RenderPickManager_GetPickResult` | kept, action corrected |
| 0x6E11E0 | `RenderSystem_BindRttPairToShaderSlots` | kept |
| 0x6E1460 | `RenderSystem_DrawTexturedRect` | kept, action completed |
| 0x6E1D00 | `RenderSystem_AddSimpleCubeRTT` | kept, the draft was right |

The blind reader gave the same action for all four; only the words differed (PickState, RenderTargets, ScreenQuad: its input has no strings).

Changed after the freeze:
- 0x6DF1D0: the answer of 0x6F82B0 is never null, it falls back to the object itself (0x6F833F to 0x6F8343). The draft said it can be null.
- 0x6E11E0: the slot types are now checked for all 11 pairs. 0x6E1460: the height does not change for type 1, and type 1 is a cube texture (no longer inferred).

Checked [verified: listing and the bytes of the exe]:
- 0x6DF1D0: 0x6F82B0 takes the nearest entry (squared distance to the position at 0x30 of each 0x60 byte entry). The value 0x5C is written only when the byte 0x101 is on, and then the position at 0x70 stays 0 (0x6E0443 to 0x6E0452). That byte is set by two CASUtils functions of the script (0x5A5204, 0x5A526A). The id 0x499DC66 is answered by 0x6F8070, slot 3 of the tables 0xFF99D8 and 0x10760E8, and 0x938D7230 by 0x718940, slot 3 of SwarmObject (0xFFC0D0); both return the same pointer. The class name for 0xFF99D8 was not looked up.
- 0x6E11E0: 0x617580 stores the surface in the table at 0 of the registry and 0x617650 the texture in the table at 0x20; 0x617500 and 0x617540 read the same tables. 0x6E1B80 takes the texture key as argument 3 and the surface key as argument 4, and all 11 calls pass surface, texture with the matching pair and the matching slots of 0x6E05A0 (type 6 surface, type 5 texture).
- 0x6E1460: the arguments are target rectangle, texture, source rectangle, colour, flag. Nothing between 0x6E1509 and 0x6E1667 changes the flags, so colour 0 becomes white. The slot 0xE8 (ObjectToWorldSpaceMatrix) gets the identity, 0xD0 (WorldToClipSpaceMatrix) and 0xEC (ObjectToClipSpaceMatrix) get the clip matrix. The constants are 2, -2, -1, 1, 0.5 and 6.
- 0x6E1D00: the fourth argument 1 of 0x619910 is the render target flag: it is kept at 0x20, and 0x618D50 turns bit 0 into usage 1 (0x618D8B to 0x618D90), which 0x619540 gives to the device.

#### Possible EA bug 7: narrower than the draft said
A pick can name the wrong object only when a slot of the scene list is used again.
- Removing an object does not move the others: 0x6E4920 writes 0 to its slot in the list (0x6E4941) and keeps the lowest free index at 0x14 (0x6E4948 to 0x6E494D). A removed object therefore gives no object, not another one [verified: listing].
- The window that is left: 0x7EB6D0 asks for the pick (0x7EB71A) before it calls the readback of that frame (0x7EBBBD), so it uses the index of an earlier frame [verified: listing]. If one object is removed and a new one takes its slot in between, the new one is named [inferred: that adding takes the free index was not read; look at 0x6E84B0 and the scene functions near it].
- Also inferred: more than 65535 objects do not fit in the 16 bits (0x6E0425).
- Player effect: at most a wrong hover or click target for about a frame [inferred, not seen in game].

### Part 6: judged and added (2026-12-25)
Folder `l33g1f`; the frozen draft is `prop0-frozen.txt` (sha256 `86500020bb74...`). All three names kept, none open. 0x6E1D70 is the last one of batch 33-1, the other two are the first of batch 33-2.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E1D70 | `RenderSystem_CreateCubeStripTargets` | kept, the draft was right |
| 0x6E1EA0 | `RenderSystem_AddTextureBuilderRTT` | kept, number of calls completed |
| 0x6E20D0 | `RenderStopListener_Unregister` | kept, "stop" is now verified |

The blind reader gave the same action for all three; it guessed "depth texture support" for the test 0x617A20, which is wrong (see below).

Changed after the freeze:
- 0x6E1EA0: six call sites but up to 12 calls, two sites are in loops of 4 (0x6E2034, 0x6E2096).
- 0x6E20D0: slot 0x14 of a service is the stop call. 0x59ECE0 calls it for every service; its only caller is 0x588DF0, and that is only called by App_Shutdown (0xEC9B94) [verified: listing].

Checked [verified: listing]:
- 0x617A20 calls slot 0x30 of the surface (GetDesc) and tests the field 0x10 of the answer (MultiSampleType).
- 0x6E1B80 takes width, height, texture key, surface key, format; the call at 0x6E1E66 fits the draft.
- 0x6E1870 adds at the end of the list, 0x6E36C0 takes from the end.
- Still [inferred]: that the 0x20 by 0xC0 strip holds the 6 cube faces, and why the extra depth surface is needed.

For the merge:
- Lane 26 calls the table at 0 of the registry the texture map and the one at 0x20 the target map. The code shows the opposite: 0x617580 stores surfaces at 0 and 0x617650 textures at 0x20 (see part 5). So `RenderSystem_EraseTextureEntry` (0x617440) erases a surface. Not changed here.
- The key AB556775 is erased by 0x6E1310 and looked up by 0x6B1C20, but no code holds it as a constant to register it [verified by script]. It looks like a rest of an older version.

#### Possible EA bug 8: the gap in the lock is real, probably not reachable
- The gap [verified: listing]: 0x6E20D0 tests the back link at 0x6E20DC, takes the mutex at 0x6E20F0 and does not test again. If 0x6E36C0 takes the same object off in between, both links are 0 (0x6E3737, 0x6E373A) and 0x6E20FB writes to address 0.
- It is a little wider than the draft said: 0x6E36C0 adds a reference (0x6E373D) to an object whose destructor may already wait for the mutex, and then calls slot 8 on it (0x6E3751) [verified: listing; the effect is inferred].
- 0x6E36C0 runs only on the main thread, once, in App_Shutdown (chain above) [verified: direct callers].
- 0x6E20D0 runs only from the destructor 0x7EAF60, when the last reference to the window data goes. The scene window lets go of it in 0x7EB080 (slot 0x1C of the tables 0x101D280 and 0x101D438) [verified: listing]. The sim thread owns the window tree (docs/47), so this is normally the sim thread [inferred].
- The sim thread is ended in the same stop loop: slot 0x14 of the script service (0x76B260) clears the run flag of the script host (0xD70EA0) and waits for the thread without a time limit (0x76B2B1, timeout -1 at 0x1007B70) [verified: listing]. The loop goes backwards through the list (0x59ECF1, 0x59ED08) [verified].
- The render service is registered in 0x589080 (0x589327), the script service in 0xEC9710 (0xEC9729) [verified]. If the script service is later in the list, the sim thread is gone before 0x6E36C0 runs and the crash cannot happen [inferred: that 0xEC9710 runs after 0x589080 and that a new service goes to the end of the list were not read; look at 0x59F500 and the callers of 0xEC9710].
- Player effect: probably none; at most a rare crash while the game closes [inferred, not seen].

### Part l33g2b: judged and added (2026-12-25)
Folder `l33g2b`; the frozen draft is `prop0-frozen.txt` (sha256 `b6f93c38c13e...`). All three names kept, none open.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E2500 | `RenderSystem_CreateFurAndPeelTargets` | kept, purpose corrected (one erased key) |
| 0x6E3770 | `RenderSystem_Shutdown` | kept, order of the mesh pools and the device list completed |
| 0x6E3AF0 | `RenderSystem_AppendGlobalShaderKeywords` | kept, callers completed |

The blind reader gave the same action for all three; its words were PostEffect_CreateRenderTargets, RenderManager_Shutdown and RenderManager_GetResourceIds (its input has no strings or key names).

Checked [verified: listing, unless marked]:
- 0x6E2500, the word fur: seven keys were computed again and fit exactly (three furmap keys, three peelmap keys, furtexturedimensions). The simple path has only known fur keys, and the size parameter with the fur name is set on both paths. The five keys without a word are the color pairs 518ABAD0/36B247BE and 518ABAD1/36B247BF and the depth surface 8115605E. 0x6EF260 makes the same draw call (0x6EED70) with the same arguments into 36B247BE and 36B247BF as into furmaptarget0 on the simple path (0x6EF382, 0x6EF45E), so they are the fur layers of the other path [inferred, the words are still unknown].
- 0x6E2500, the word peel: the three peelmap keys are made only when 0x115B17C is above 1. So the name covers the largest case; a run can make fur targets only.
- 0x6E3770: the device list at 0xE4 is for device resets. 0x610590 calls slot 0 of each entry, from 0x610B4B, before Reset at 0x610C1C. Slot 0 of the render system is 0x6E21C0, slot 4 is 0x6E3240, which makes the targets again. The order is 0x118, 0x114, 0x110, 0xF8, pools 0xF4 and 0xFC, then 0x100, 0x104 and the textures.
- 0x6E3AF0: all seven callers test 0x11D1530 for null just before the call, also 0xB60220 (0xB6029A to 0xB602A2) and 0xB68400 (0xB68461 to 0xB68469). These two look up the shader set with the result too (0xB602E0, 0xB684A7).
- Still [inferred]: that a second run of 0x6E3770 finds nothing to release, and the word keyword. The destructors behind the four globals were not read.

#### Possible EA bug 9: a wrong key in the code, no effect for the player found
On the simple path (field 0x40 of the object at 0x11D753C is not 0) 0x6E1140 erases 32CBF8E6 (0x6E11BC), but 0x6E2500 makes 50BB1991 (furmaptexture0). No code makes 32CBF8E6: it is only a shader slot in 0x6E05A0 (0x6E0B68). So this texture entry is never erased [verified: all places that hold the two keys].
- No crash at a device reset: every texture is also in the list at 0xD8 of the device, and 0x610AB0 calls slot 0x14 of each entry (0x610B82), which releases the texture itself (0x619B40) [verified: listing; 0x6196B0 was not read].
- No growing leak: 0x6E1B80 stores the new texture under the same key, and 0x617650 releases the old one (0x6176B2) [verified: listing].
- Player effect: none; one screen size texture stays until the next creation or the end of the game [inferred].

New helpers: `python l33g2b/raw.py ADDR:LEN ..` (listing from any address, also outside the index) and `python l33g2/w/q.py b ADDR..` (bodies with names and strings), `k KEY..` (who holds a value), `v ADDR..` (values). The addresses for `b` must be function starts or lie inside a function.

### Part l33g2c: judged and added (2026-12-25)
Folder `l33g2c`; the frozen draft is `prop0-frozen.txt` (sha256 `00cbd723ece1c537...`, checked before the judging). All three names kept, none open.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E3BF0 | `RenderSystem_QueueCondemnedResource` | kept, one table address corrected |
| 0x6E3D60 | `RenderSystem_CreateMsaaMatchedColorSurface` | kept, nothing changed |
| 0x6E4210 | `SceneCullFilter_ShouldRemove` | kept, writers of the byte 0x208 completed |

The blind reader gave the same action for all three; its words were DeferredQueue_AddRefAndPushFromOtherThread, Renderer_CreateMatchingMsaaRenderTarget and ObjectFilter_Accepts. The last one is the same test seen from the other side: true means "taken out", because 0x6E47F0 copies an entry only when the answer is 0 (0x6E4810 to 0x6E4814) [verified: listing].

Checked [verified: listing]:
- 0x6E3BF0: the slot of 0x6D9130 is 0x14 of the table 0xFF67FC (the constructor 0x6D9090 stores it), not slot 4 of 0xFF680C. 0x731DD0, the release of the cache, calls slot 0x14 too.
- 0x6E3D60: the argument order on the stack was counted again: width, height, format 0x15, type and quality from the description, not lockable.
- 0x6E4210: 0x6FD430 changes only the bits 0x10 (6FD455) and 0x20 (6FD487) of the byte 0x208, 0x6FFE80 only the bit 4 (6FFED1). 0x6FACE0 changes the bit 0x80. Not searched again: other writers of that byte.
- Still [inferred]: that 0x38 is the group and 0x190 the object it hangs on. The meaning of the bits at 0x44 and of the bit 0x80 was not read.

#### Possible EA bug 10: the list of condemned resources has no lock: confirmed in code, no common lock found
- 0x6E3BF0 adds to the vector at 0x228 on any thread but the main thread; 0x6E3540 walks and shortens it on the main thread. Neither takes a lock, nor do the four callers, nor 0x731D40 and 0x731DD0 above them [verified: listing].
- Main thread side: 0x588E00, 0x59ED20 and 0x6E3620 take no lock around 0x6E3540 themselves [verified: listing]. Their callers were not read.
- Cache side: 0x732B60 and 0x732E90 collect the entries under the cache mutex (0xFFDD34) but release them after the unlock (0x732CB8 before 0x732CC9, 0x7330C9 before 0x7330EA), so this mutex does not cover the add. Only 0x732A00 releases under it (0x732B39), and the main thread does not take that mutex for its walk [verified: listing].
- Two threads that are both not the main thread can also add at the same time [verified: no lock in 0x6E3BF0].
- The gap is smaller than the draft said: 0x6E3540 moves entries that were added during its walk (0x6E35E7 to 0x6E35F2). It goes wrong when 0x8621C0 makes the vector larger during the walk, because that frees the old block (0x8622A9), or when an add falls between the read and the write of the end [verified: listing; the effect is inferred].
- The usual trim of the cache runs in 0x737560, from a service update (0x7377F0), so on the main thread, where 0x6E3BF0 adds nothing. The list needs a last release on another thread [inferred]. Which threads do that was not found: the callers that release through the table slots 1 of these classes were not read.
- Player effect: a small leak or a rare crash [inferred, not seen in a dump].

New helper: `python l33g2c/scan.py REGEX.. > FILE` lists all instructions of the index that match (about a minute, send it to a file).

### Part l33g2d: judged and added (2026-12-25)
Folder `l33g2d`; the frozen draft is `prop0-frozen.txt` (sha256 `085a7cbf66a4...`, checked before the judging). All three names kept, none open.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E4290 | `Scene_RefreshObjectShaders` | kept, nothing changed; the word keyword stays [inferred] |
| 0x6E43F0 | `SceneCullEntry_CopyRange` | kept, result corrected |
| 0x6E4440 | `SceneCullEntry_CopyRangeBackward` | kept, result corrected, "rarely or never used" settled |

The blind reader gave the same action for all three; its words were ObjectList_CallVirtualOnFlagMatches, Element30Array_CopyForward and Element30Array_CopyBackward (its input has no strings).

Checked [verified: listing]:
- 0x6E43F0 and 0x6E4440: the draft said "no result set on purpose". eax holds the end (6E4434) or the start (6E445D) of what was written, as the blind reader saw; the three callers overwrite it.
- 0x6E4440: all 18 calls of 0x6E49D0 in 0x6E4F90 and 0x6E5880, and the one in 0x6E4D80, come after a test that the end has reached the capacity, and pass that end. 0x6E49D0 then takes its other path (6E49E4), so no direct call found leads to 0x6E4440.
- 0x6E4290: slot 0x68 of 0xFF97F8, 0xFFB5F8, 0x106DDF0, 0x106E508 and 0x1073A38 was read again, with the counter test in each; both calls of 0x6E84E0 pass 1. Not read again: the other five SceneModel tables and the tables with the empty slot. The meaning of the single mask bits was not read.
- For part 5, bug 7: the name list of another lane says that 0x6E63B0 gives a new object the first free index, from the index at 0x14 on; its listing agrees (6E63B0 to 6E6435) and 0x6E6480 stores the object there. So the point that was inferred there holds.

New helpers: `python l33g2d/slots.py OFFSET VTABLE..` (a slot of several tables) and `python l33g2d/rng.py FILE FROM TO..` (part of a `pl.py` listing).

#### Possible EA bug 11: a shader keyword that is switched on and never off: the mistake is real, no case in the game found
- The mistake: the short path of 0xD6E350 (product bit 0x100000 set, bit 0x8000 not set) adds BB9EE5E0 at 0xD6E63B on any difference between "is on" and "should be on"; it has no remove. The block for BB5EA4E before it has both (0xD6E5FE, 0xD6E605) [verified: listing].
- The long path, which can remove it (0xD6F568), never helps here: its switch 0x11EE110 has one writer, 0xD6D896, and gets the same product bit 0x8000 [verified: listing, scan of the index].
- When it should be on: only with the state 1 (dystopia) at 0x3DC of the world manager. The value is 1.0 for state 1 and 0 for state 2, the limit at 0x108A244 is about 1.2e-7; every other state skips the calculation and gives off (0xD6E389 to 0xD6E3A0) [verified: listing and constants]. So the bug needs a change from state 1 to another state while the keyword stays.
- Writers of 0x3DC of the world manager: the init 0xC671E0 (4, normal, at 0xC675CB), 0xC5FEE0 (from World_SetVisualOverrideImpl 0x788E40) and 0xC603B3 in 0xC602D0, which reads a stored value back, probably from the save [first part verified, "save" inferred]. The only managed call is ToInWorldState.cs:104, at the start of the load of the future world [verified: search in the decompiled code].
- Each in-world phase makes a new world manager: 0xEC7140 allocates it and runs the init (0xEC719D), the end runs the shutdown and deletes it (0xEC7384 to 0xEC7396, 0xEC6F7A to 0xEC6F8C). The shutdown removes the keyword (0xD6D808 through 0xC6B500, 0xC6B666) [verified: listing]. So the state 1 does not stay after the trip home [inferred: that a trip leaves the in-world phase was not read].
- What is left: 0xC602D0 changing the state after a weather update has run. It should run during the load, before the first update [inferred, its caller through the table 0x1078894 was not read].
- Player effect: none found. If it did happen: a wrong (dystopia) look that stays until the world unload, and a walk over the object list (0x6E4290) on each weather update, only with Into the Future and without Seasons [all inferred, the names of the two product bits too; not seen in game].
- Not read: the way to 0xC6B500 through 0xC6CC20 (table 0x10788C0), and the branch at 0xC6B8A0 that goes around 0xC6B500.

### Part l33g2e: judged and added (2026-12-25)
Folder `l33g2e`; the frozen draft is `prop0-frozen.txt` (sha256 `1e87697ffba3...`). All three names kept, none open. The addresses are in no other lane and in no name list (83 refs, 62 files) [verified by script].

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E44A0 | `SceneCullTransform_CopyRangeBackward` | kept, the draft was right |
| 0x6E47F0 | `SceneCullList_CopyKept` | kept, one word in the purpose corrected |
| 0x6E4920 | `Scene_RemoveObject` | kept, the draft was right |

The blind reader gave the same action for all three; its words were copy_backward_128byte_elements, remove_copy_if_30byte_elements and Manager_RemoveAndReleaseObject.

- Changed after the freeze: in 0x6E47F0 "behind the source" is now "a lower address than the source".
- 0x6E44A0: all eight blocks are right on the first pass too, and both calls of 0x6E4B70 come only when the end has reached the capacity (6E54E8, 6E5C5A) [verified: listing]. The word transform stays [inferred].
- 0x6E4920: the stack was counted again, the group is at esp+8 and the place at esp+0x10 after the pop at 6E4970 [verified: listing].
- Not checked: what the byte and bit cleared by 0x6E75D0 and the list at 0x20 of the scene are for.

#### Possible EA bug 12: the order in the code is wrong, no case in the game found
- The order [verified: listing]: 0x6FB550 releases the scene's reference of an attached object (6FB586) and reads the next link from it afterwards (6FB59B). Attaching (0x6FC860) takes no reference, and it runs this walk over all attached objects of the parent each time (6FC9A3).
- The last release does free at once [verified: listing]: 0x692720 calls slot 8 with 1, the destructor (0x6FD9D0, 0x6F72E0) calls 0x4E3F70, and 0x4E51B0 puts the block on a free list in the same call, without a delay.
- Even then the link usually survives: the destructor 0x6FD930 does not change the object's own link at 0x20, and the free writes only to the block header and its end, not to 0x20, unless a large block is given back to Windows [verified: listing]. Without a new scene, a wrong link needs another thread to take the block in between; with a new scene 0x6E84B0 gets the destroyed object (6FB596) [inferred].
- Of the three attachers named in the draft, 0x71DA00 only detaches (parent 0 at 71E09D and 71E22F). The calls that can attach are 6FE5AD, AE3F0F and D5B00C; 6FE5C7, 6FD97D, AE401B and D5B988 detach [verified: listing].
- 0x6FE530 (message handler 0x703CB0): the object comes from the table of the scene object manager. The table takes its own reference (700CE8), and 0x703430 takes the object out of the scene (7034DF) before the table lets go (703412). The scene is not the only holder [verified: listing; the manager's destructor 0x702B40 was not read].
- 0xAE3CD0 (houseboat): the pointer at 0x2A4 holds a reference (9DC529) and 0xAE3FD0 releases it after the detach and the removal [verified: listing].
- 0xD59C10 (thumbnail of a Sim): the objects stand in the list at 0xA8 of the request; after 0xD53DB0 adds one, the local reference is released (D5A1F1). So the list should hold a reference [inferred: 0xD53DB0 and the place that empties the list were not read].
- Player effect: none found. A crash stays [inferred, not seen in game].

### Part l33g2f: judged and added (2026-12-25)
Folder `l33g2f`; the frozen draft is `prop0-frozen.txt` (sha256 `e92b252131ae...`). Three names added, one of them changed, none open. The addresses are in no other lane and no other name list [verified by script, `dup.py`: 9469 local refs, 74 files, and 801 files in 385 worktrees; no new fetch]. The control 0x6E1310 was found in lane 26.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E72D0 | `SceneWindow_FrameSimHead` | name and three facts corrected (draft: `SceneWindow_FrameSimPortrait`) |
| 0x6E7460 | `SceneLODScheduler_LoadObjectSizeHideFactor` | kept, one fact in the purpose corrected |
| 0x6E74B0 | `SceneLODScheduler_UnregisterDebugVariables` | kept, the draft was right |

The blind reader gave the same action for all three; its words were CallWithZeroSecondArg_6E6E90, LoadObjectSizeCullFactor and SubmitFiveGlobalEntriesAndMember (low; it could not tell registering from taking out, slot 0x4C = 0x5A0BA0 deletes the entry).

Changed after the freeze [verified: listing]:
- 0x6E72D0: the bone 0xF97B21B is the FNV-1 hash of `b__Head__`, so head is no longer a guess, and portrait is out of the name.
- 0x6E72D0 is called for window mode 2, not 3. Jump table 0x7EBC80: mode 1 = 0x6E7300, 2 = 0x6E72D0, 3 = 0x6E6CA0, 4 = 0x6E6C30.
- 0x6E6E90 also returns 0 when the value from 0x692770 is below 0.5 or a pointer is missing, and returns 1 with a fixed box when the scene has no objects.
- 0x6FCD30 uses the value of the object, but at least 0.5 (draft: at most).
- The argument order of 0x6E72D0 holds: the pushes were counted.
- Who sets the window mode (0x7EB250): 5AD48B sets 2 when the field at 0x28 of its argument is 1, else 5AD481 sets 3; 5AD4B2 sets 1 and 5AD761 sets 4.

Not checked: what the byte at 0x42 of the object of 0xC65030 means; that the object is a Sim and the flags are age and gender [inferred].

Use: thumbnails or small Sim windows (0x6E72D0), visibility of small objects (0x6E7460), shutdown of the renderer (0x6E74B0). No link to save, routing or a crash found.

#### Possible EA bug 13: one debug variable stays registered, no effect for the player
0x6E7B60 registers seven variables, 0x6E74B0 takes out six; Object Size Hide Factor (0x11D1850, 6E7D89) stays in the registry [verified: listing]. Its address and callbacks are static, so nothing points to freed memory. Player effect: none [inferred]. Closed, no further work.

### Part l33g2g: judged and added (2026-12-25)
Folder `l33g2g`; the frozen draft is `prop0-frozen.txt` (sha256 `3711179e0769...`). Five names kept, none renamed, rejected or open. Duplicate check: `l33g2g/dup.out`, no real name for the five.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E75D0 | `SceneLODScheduler_ResetObjectState` | kept, the draft was right |
| 0x6E7DB0 | `SceneLODScheduler_Update` | kept, four facts corrected |
| 0x6E8D30 | `Renderer_FreePostProcessTextures` | kept, the draft was right |
| 0x6E9220 | `Renderer_GetWaterReflectionDetail` | kept, the key is now certain |
| 0x6E9400 | `Renderer_SetBelowGroundLotView` | kept, two facts corrected; "below ground" stays [inferred] |

The blind reader gave the same action for all five; its words were LodManager_ResetObjectState, LodManager_UpdateObjectLods, RenderResources_ShutdownStatics, SceneObject_GetField294IfKeyRegistered (low) and Scene_SetActiveLotMode.

Changed after the freeze [verified: listing]:
- 0x6E7DB0: the flag 0x200000 was the wrong way round. Only objects with it take the volume test with radius 0x64 (6E810C to 6E8111). State 3 makes no call for objects with a flag of 0x2000020 (6E817B). The arrays are resized, not only grown. In state 1 an object of the lot at 0x30 can get the fixed distance 0.1 (6E8085 to 6E80C4). The order of the six arguments and the state rules held.
- 0x6E9220: 0xBC0C28F2 is the FNV-1 hash of `waterreflectiontexture` (calculated), so the target is the water reflection texture. 0x6E2760 makes it when the byte 0x179 is set (6E29AE).
- 0x6E9400: 0x6E8310 returns 1, not 0, while 0x515 is set and 0x270 is not.

"Below ground" in 0x6E9400, support found: 0x29C of the lot renderer is a level between the lowest (0x68) and the highest plus 1 (0x6C) (0xAE4D80, 0xAE7A60); 0xAE1B80 passes 1 only when it is below 0 (AE1C1A) for the active lot; 0xD669D0 (precipitation) returns early while 0x515 is set and 0x270 is not (D66A1F to D66A2F) [verified: listing]. Script code treats a level below 0 as a basement (NectarBottle.cs:996) [verified: script code]. Not followed: the path from World_LotSetDisplayLevelImpl (0x786350, 0xAC0570) to 0x29C, so the link between the two stays [inferred].

Use: LOD choice each 4th frame pass (0x6E7DB0, stutter and texture memory), basement view (0x6E9400), water reflection setting (0x6E9220), shutdown (0x6E8D30). No link to save or routing found.

#### Possible EA bug 14: the missing upper limit is real, but nothing that switches the code on was found
When the count is below 400, the float at 0x2C goes up by 0.03 per run; a value below 0 becomes 0 and there is no upper limit (6E82C6 to 6E82F6) [verified: listing]. The code runs only when the byte 0x18 of the scheduler is set. The only creation is 6EB685 (stored at 0xC of the renderer); the constructor clears the byte (6E787D), its config keys do not touch it, and the debug variables cover 0x2C, not 0x18. A script over the scheduler functions, the renderer range 0x6E0000 to 0x710000 and every function that uses the renderer getter 0x6E8330 found no other access to the byte than the test at 6E82A4 [verified by script; a pointer passed on in another way was not searched for]. Player effect: none. Closed, no further work.

### Part l33g2h: judged and added (2026-12-25)
Folder `l33g2h`; the frozen draft is `prop0-frozen.txt` (sha256 `1031911fe77f...`). Ten rows: eight names kept, two renamed, none rejected or open. The blind reader gave the same action for all ten; its class words differ (SceneObject, SmartPtr, BitArray).

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6E9490 | `Renderer_SetDarkLotView` | kept, purpose completed |
| 0x6E9540 | `JobPtr_Assign` | kept, class word confirmed |
| 0x6E96D0 | `Vector_ReflectDirectionAcrossPlane` | kept |
| 0x6E9740 | `Vector_ReflectPointAcrossPlane` | kept |
| 0x6E9E30 | `Renderer_DrawCASLightMap` | kept |
| 0x6EAAC0 | `RenderBufferSet_MergeVisibleObjectBits` | renamed from `RenderSet_MergeVisibilityBits`, purpose corrected |
| 0x6EAFE0 | `Renderer_SetShadowViewOverride` | kept, purpose completed |
| 0x6EB170 | `Renderer_CanDrawPrecipitationShadowMap` | renamed from `Renderer_CanDrawSecondShadowMap` |
| 0x6EB940 | `Renderer_UpdateFrameConstants` | kept |
| 0x6ED230 | `Renderer_SetSeaMurkScale` | kept |

Changed after the freeze [verified: listing]:
- 0x6E9490: the calls at AE4BF0 and AEA817 both pass 0.
- 0x6EAAC0: the draft had the byte 0x268 the wrong way round. The merge runs when 0x268 is set and 0x270 is 0 (6F205F to 6F206F). The class word is that of the destructor 0x68E4A0, which frees 0x200. The set at 0x1C is filled by the reflection cull 0x6EA260; a bit is an object of the scene list.
- 0x6EAFE0: 0x6E9F00 shows the block as direction, middle point and radius.
- 0x6EB170: 0x6EC840 looks up the texture 0xD536718 and touches the parameter at 0x22C, PrecipitationShadowMainMap. That the map keeps rain and snow out of covered places stays [inferred].

Use: the shadow, reflection and precipitation views of each frame (stutter), CAS lighting, thumbnails. No link to save or routing found.

#### Possible EA bug 15: lengths can differ, no write outside the block found
0x6EAAC0 has no length check, and its only caller (6F207B) does not make one either [verified: listing]. Both culls size their list to the number of scene objects (6E4FA1 to 6E4FCA, 6E5892 to 6E58BA). The lists can differ: with the setting at 0x294 on 0 the reflection cull is skipped (6EA270) and the set at 0x1C keeps an old, perhaps longer list [verified: listing].
That old list does not write past the memory of the main list: the resize 0xAEF830 moves only the end when a list gets shorter, so the main list keeps the room of its largest size, and 0x7AAB20 fills new entries again when it grows [verified: listing]. The main cull of the same frame gave it at least that size [inferred].
Left open: whether an object can be added to the scene between the main cull and the reflection cull of one frame, when they run as jobs (6EBC83 to 6EBD20). 0x6EBB70 runs the deferred scene callbacks before it submits the jobs (6EBC49); direct adds from other threads were not searched for. Player effect: none found; old bits can at most mark objects as visible that are not [inferred].

### Part l33g2i: judged and added (2026-12-25)
Folder `l33g2i`; the frozen draft is `prop0-frozen.txt` (sha256 `7db74b3af72e...`, checked before the judging). Seven rows: six names kept, one renamed, none rejected, open or duplicate. The blind reader used the class word CameraController for all (a guess, it said so). Its action agrees for five; for 0x6EE500 (effect states) and 0x6F2250 (transition to a view) it was unsure, and the bodies were read again: both draw.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6ED4C0 | `Renderer_AddViewAxisLines` | kept |
| 0x6EDC70 | `Renderer_UpdateReflectionCamera` | kept |
| 0x6EE500 | `Renderer_DrawPostProcessPasses` | kept, purpose corrected |
| 0x6EEC60 | `Renderer_CreateSceneReadyJob` | kept, purpose completed |
| 0x6F2250 | `Renderer_DrawFilteredSceneView` | kept |
| 0x6F4F10 | `SceneModel_SetContentPending` | renamed from `SceneModel_SetFlag8AndQueueRefresh` |
| 0x6F4F70 | `SceneModel_IsModelPending` | kept |

Changed after the freeze [verified: listing]:
- 0x6EE500: 0x6E8940 has three curse levels, not two (strings 0xFF83A4, 0xFF8398, 0xFF838C).
- 0x6EEC60: 0x6F7B40 sets the bit 0x40 at 0x40 when 0x6DB760 says that a model swap is open, and the bit 2 when the model is not loaded or bit 8 of 0x29C is set. So the job waits for loaded content. The caller 0xEC1860 belongs to Scripting/SceneReadyNotifier.
- 0x6F4F10: 0x6F7B93 leads to the bit 2 at 0x40 (6F7BAC), the "not loaded" bit. The new name was searched in `docs` and `tools/ghidra` of this worktree only, not on the other branches.
- 0x6F4B50 was read but not drafted: it gives back the values at 0x2C and 0x30 of an object found through the material of a part (0x68ECF0, flag 0x400 at 0x18, 0x79A3E0). What the two values are is open; 0x79A370 and 0x79A400 write them.

Use: post process and reflection of each frame (stutter), lot imposters, LOD textures and thumbnails (loading). No link to save or routing found.

#### Checked, no bug: the list at 0x4F8 without a lock
0x6EEC60 adds to the list and 0x6F3E90 walks it; both run on the main thread, so they cannot overlap.
- 0x6F3E90: only caller 0x6E3620, the update of the render system service on the main thread [verified].
- 0xAD9780: only caller 0xADAE50, a job with mask 1 (main). The probe run of I-44-3 (docs/51) counted 201 calls on main, 0 on the sim thread, 0 on others [verified by measurement].
- 0xEC1860: GameUtils_WaitForSceneReadiness (0xEC1C10, sim thread) does not call it; it gives the message 0xB577AA16 with the notifier to slot 0x1C of the message server 0x44C470 [verified: listing]. The queue of that server is handled by its service on the main thread (0x588890, docs/61) [inferred from the docs, the queue code was not read again]. Only the answer goes back to the sim thread, as a job with mask 4.
- An add from inside the walk, on the same thread, would be safe: it only puts an entry at the end [inferred].

### Part l33g2j: judged and added (2026-12-25)
Folder `l33g2j`; the frozen draft is `prop0-frozen.txt` (sha256 `7ad0e0856d40...`, checked before the judging). Nine rows: eight names kept, one renamed, none rejected, open or duplicate. The judge wrote its own reading (`blind/out0.txt`) from the bodies before it opened the draft; reader and judge were the same agent this time. All nine actions agree.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6F4B50 | `SceneModel_GetMaterialLinkedTechnique` | kept |
| 0x6F80C0 | `InstanceArray_SetInstanceTransform` | kept, purpose completed |
| 0x6F81E0 | `InstanceArray_SetAllHighlighted` | kept, purpose now verified |
| 0x6F8260 | `InstanceArray_HasInstance` | kept |
| 0x6F82B0 | `InstanceArray_FindNearestInstanceObject` | kept |
| 0x6F8350 | `InstanceArray_GetInstanceTransform` | kept |
| 0x6F8670 | `InstanceArray_ApplyInstanceTransforms` | renamed from `InstanceArray_UploadInstances` |
| 0x6F8780 | `FixupCallbackList_FindByType` | kept |
| 0x6F87C0 | `InstanceArray_CopyInstances` | kept |

Changed after the freeze [verified: listing]:
- 0x6F81E0: the message object for 0x0F67C4D4 comes from 0xCDCD80 and has the tag "Lot/MessageData/tSetHighlightStateForStiltedFoundationsMsgData". So "highlight" is proven.
- 0x6F80C0, 0x6F8350: 0x6FA620 passes the last row (0xB0) and the first row (0x80) of its matrix, so the vectors are position and direction.
- 0x6F8670: no upload. It makes the wanted vectors the ones in use and fills the arrays of "Renderer/InstancingData" in memory; the draw 0x6F8EB0 does the upload.
- 0x6F4B50: the index is that of a technique (0x79A330 searches the list that 0x79A570 prepares) [verified]. That the pass is the shadow or depth pass stays [inferred].

Class: the table 0xFF99D8 is set by 0x6F9A10 next to the tag "Renderer/InstanceArray" [verified: listing]. The entries of 0x60 bytes lie from 0x2D8 to 0x2DC: id at 0, wanted vectors at 0x10 and 0x20, vectors in use at 0x30 and 0x40, highlight at 0x50.

Duplicate check: `l33g2j/dup.py` (master, fn-names and symbol refs): `dup.out` for the draft, `dup2.out` for the new name; no double name.

Use: drawing of many equal objects in one call (stutter), mouse pick. No link to save, routing or crash found.

#### Possible EA bug 16: a click can select the neighbour of the object that was hit [inferred, not tested]
All instances of an array are one scene object for the pick. 0x6DF1D0 has only the hit point and asks 0x6F82B0, which takes the instance whose position is nearest to that point, not the one that was hit [verified: listing]. When two equal wide objects stand close together at different angles, the hit point on one can lie nearer to the position of the other, so the neighbour would be selected. Not checked: which objects a player can click are drawn this way, and whether later code corrects the choice.

### Part l33g2k: judged and added (2026-12-25)
Folder `l33g2k`; the frozen draft is `prop0-frozen.txt` (sha256 `fe2b10b32036...`, checked before the judging). Eleven rows: eight names kept, three renamed, none rejected, open or duplicate. The judge did not write the draft and wrote its own reading (`blind/out0.txt`) before it opened the draft; reader and judge were the same agent.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6F83B0 | `InstanceArray_Draw` | kept, purpose now verified |
| 0x6F8830 | `InstanceArray_CopyInstancesBackward` | kept |
| 0x6F8930 | `InstanceArray_UpdateBounds` | kept, caller added |
| 0x6F8C70 | `InstanceArray_GetNearestInstanceBoundsAndTransform` | kept |
| 0x6F8EB0 | `InstanceArray_DrawInstances` | kept |
| 0x6F92F0 | `FixupCallbackList_RemoveIfOfType` | renamed from `FixupCallbackList_RemoveByType`: it frees no nodes, same rule as 0x6DCF60 |
| 0x6F95A0 | `InstanceArray_ClearInstances` | kept |
| 0x6F9910 | `InstanceArray_dtor` | kept |
| 0x6F9AF0 | `InstanceArray_AddInstance` | kept |
| 0x6FAB50 | `SceneNode_SetVisibilityFlags` | renamed from `SceneGroup_SetVisibilityFlags`: same fields as the constructor 0x6FA880 (tag Renderer/Scene/SceneNode) |
| 0x6FABB0 | `MeshInstanceBatch_Flush` | renamed from `ModelInstanceBatch_Flush`: an entry is one mesh with a matrix, not a model |

One disagreement: the judge read the argument of 0x6F95A0 as a list of new instances. The draft is right, it is a count to reserve (0x6F93B0) [verified: listing]; the callers that were looked at (0xA696C0, 0xBEF5D0, 0xC20AC0) pass 0.

[inferred] words tested:
- "Shadow pass" in 0x6F83B0: the shadow map 0x6EC0C0 writes 8 at 4 of its draw context (just after 0x6EC39A) [verified: listing]. Other passes with that bit were not searched.
- "Visibility" in 0x6FAB50: the culling 0x6E5880 adds the word at 0x38 of the node to its flag mask (0x6E595B) [verified: listing]. The meaning of each bit stays [inferred].
- 0x6F8930: the base update 0x6F7B40 passes the model (0x6F7C88) [verified: listing].
- Still [inferred]: hardware instancing and shader data in 0x6F8EB0, "mesh" in 0x6FABB0, what the word at 4 of the batch is (0x2EC of the scene manager in the shadow pass).

Duplicate check: `l33g2k/dup.out` shows only placeholders for the addresses. The three new names were searched in all fn-names branches and master: not there, the control `RenderSystem_ReleaseCubeStripTargets` was found.

Use: drawing of many equal objects in one call and culling (stutter). No link to save or routing found.

#### Possible EA bug 17: box too small for fence rails that only go downhill [code verified, effect inferred]
0x6F8930 takes the largest y of the second vectors, starting from 0, so negative values add nothing to the height of the box. For a rail that y is the slope with its sign (0xA69790: end minus start, divided by the horizontal length) [verified: listing]. When all rails of one array go down from start to end, the box gets no room for the slope. Player effect: such a rail could vanish at the edge of the screen while a part of it should still be seen [inferred, not tested]. One rail that goes up in the same array hides the mistake, at least in part. A post always passes a row of the world matrix of the lot; roofs and stairs were not checked.

#### Possible EA bug 18: a failed write to the instance buffer is remembered as good [code verified, no trigger found]
0x6E0F00 writes the place in the buffer to 0x334 of the array before it locks the buffer. After a fault in the write loop 0x6F8EB0 leaves out the draw, but in the first round it keeps 0x334, and 0x6E0FE0 still moves the end of the used data forward. After a failed lock 0x334 stays too, and a later array can write its data at the same place. In both cases the next draw takes the data as valid until the buffer starts again or the array changes [verified: listing]. Player effect: copies of an object (fences, stairs, icicles) in wrong places or missing for a short time [inferred]. It needs a failed lock or a fault first, for instance a lost device; none was seen.

### Part l33g2l (12 of 12, judged and added 2026-12-25)
Freeze: draft sha256 `4a928b34e8de...` (`prop0-frozen.txt`), notes `db2c6a5b9d22...`. The judge wrote `blind/out0.txt` from the listings before opening the draft and the notes. Eleven names kept, one renamed, three texts corrected in `prop0.txt`:
- 0x6FAD10 `SceneObject_UpdateHighlightEffect`, renamed from `SceneObject_SyncLODFixupTypeWithFlag8`: 0xBD398D6F is the FNV-1 hash (32 bit) of `highlight` [verified: computed]. In 0x6F5000 the second argument 1 leads to 0x6F5078 (fixup object made), 0 removes the fixup [verified: listing].
- 0x6FB550: 0x38 of the object is its scene node, not flags (0x6FD9F0 stores it, 0x6E6480 gives it to 0x6FA860) [verified: listing].
- 0x6FB3D0: state 2 of a light rig means no solver (0x6B7490 with 0, 0x6B8590) [verified: listing].
- 0x6FB280, 0x6FB2E0: the values at 0x1B0 to 0x1C4 are one light key of 0x18 bytes, compared and copied by 0x6B7580 [verified: listing]. Lot id is [inferred]; x and z of a position are passed at 0xB2A5E9 [verified: listing].
- Names searched in the lists of all 86 refs with fn-names in the name (65 commits): none is used elsewhere; the control name of 0x6E1310 was found. Address check: `l33g2l/dup.out`, only placeholders.

#### Possible EA bug 19: a child is used after its release [code verified, no trigger found]
0x6E4920 ends with a release of the object (0x6E49B7). 0x6FB550 then adds the same child to the new scene (0x6FB596) and reads its next link (0x6FB59B). If the scene held the only reference, both read freed memory. A child held only by its scene was not found; unproven that a player can hit it.

#### Possible EA bug 20: a child does not get the fade factor of its parent [code verified, may be on purpose]
0x6FD320 multiplies only the alpha at 0x1DC of the parents, not their factor at 0x1E4. An attached object could stay solid while the parent fades [inferred, not tested].

#### Possible EA bug 21: the draw distance of a parent is not updated on attach and detach [code verified for the two bodies, effect unproven]
0x6FCC50 raises the value at 0x48 of a parent to that of its children, but 0x6FC860 does not call it, and the call for a child does not update the parent. A parent could vanish too early or be drawn too far until its next update; whether callers update it later was not checked.

#### Checked, no bug: children and the alpha of the parent
0x6FCAB0 tells the children only when a limit (0.001, 0.3, 0.999) is crossed, but 0x6FD4D0, which changes the alpha at 0x1DC, always tells them itself after that (0x6FD6A1) [verified: listing].

### Part l33g2m (12 of 12, judged and added 2026-12-25)
Draft sha256 `fbdea6f5a467...`, sealed notes `13d07f929578...`, both checked before the reading. The judge's own names were written before unsealing: `l33g2m/blind/out0-frozen.txt`, sha256 `0f7f86049ba5...`. 10 names kept, 2 changed, none rejected.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x6FD6B0 | `SceneObject_UpdateWorldBounds` | kept |
| 0x6FD9F0 | `SceneObject_OnSceneChanged` | kept; argument order corrected to scene, node, index (0x6E64BC to 0x6E64BE) |
| 0x6FDC80 | `SceneObjectManager_IsLotShown` | kept; the judge had only seen two ids, 0x701270 shows what they do |
| 0x6FDCC0 | `Color_UnpackRGBToFloats` | kept |
| 0x6FDD20 | `SceneObjectManager_MoveObjectToScene` | kept |
| 0x6FDDE0 | `SceneObjectManager_IsPointInLotRoomFlagged` | kept; the item is a lighting room, the meaning of its byte at 0x19 is open |
| 0x6FDE30 | `SceneObjectManager_RadiusEffectEntry_CopyCtor` | renamed from `SceneObjectFadeRecord_CopyCtor`: no proof for "fade", 0x6FE890 tests the distance against a squared radius |
| 0x6FDF20 | `RefPtr_Clear` | kept |
| 0x6FE0E0 | `SceneObjectManager_GetLotObjectsBounds` | kept |
| 0x6FE530 | `SceneObjectManager_AttachObject` | kept |
| 0x6FF190 | `SceneObjectManager_SetVisualOverride` | renamed from `SceneObjectManager_SetModelEffect`: the 11 kinds are the script enum eVisualOverrideTypes |
| 0x701000 | `SceneObjectManager_CreateSceneModelArray` | kept |

Checks: `dup.out` is valid (control 0x6E1310 found). None of the 12 names is used for another function in the 90 unique name files of the 86 fn-names refs.

Done 2026-12-25: three rows have older names, now in the column `conflict` of the csv: 0x6FF190 `SceneObjMgr_AddOccultFixupLOD` and 0x701000 `SceneObjMgr_CreateSceneModelArray` (both ts3w-1.67.render.csv), 0x6FDC80 `PriorityLotTest` (Apex Radiance, MIT, may be committed with credit; ts3w-1.67.apex.csv). Our names stay, the body supports them. Do not run `addlane.py 33 l33g2m` afterwards: it clears the column.

Possible EA bugs (look only, no fix)
22. 0x6FF190, the Werewolf override (kind 5) cannot be removed: the removal table 0x6FF810 sends it to the failure exit 0x6FF802 [verified: table and listing]. A player cannot reach it in the unmodded game: the only gameplay call of World.ObjectRemoveVisualOverride is for FrostedGlass (Vehicle.cs:1605); werewolf code clears with kind None, which works (OccultWerewolf.cs:1250) [verified: search of the decompiled scripts]. A mod could reach it.
23. 0x6FE530, an unknown parent id detaches the child and still returns 1, without a second try [verified: listing]. It may be on purpose (id 0 as detach). An attached object left in the wrong place after messages in the wrong order is [inferred]; no such order was found.
- Not counted: 0x6FDD20 uses the object after it left the old scene. Objects in the manager table hold another reference (0x700CB0), so no bug was shown.

Use: 0x6FDD20, 0x6FDC80 and 0x6FE0E0 for lot streaming and object hiding (stutter); 0x6FF190 and 0x701000 for renderer memory.

### Part l33g2n: judged and added (2026-12-25)
Folder `l33g2n`, 10 rows, all accepted, none open: 4 rows unchanged, 3 names kept with a changed text (0x701090, 0x701C00, 0x702850), 3 names changed. The frozen draft is `prop0-frozen.txt`, the judge's own reading `blind/out0.txt` was written before the draft and the notes were opened. That file still has the first, wrong reading of 0x701A90 (old and new entry the wrong way round).

| Address | Accepted name | Verdict |
|---|---|---|
| 0x701090 | `SceneObjectManager_CreateTree` | kept, missing interface test added |
| 0x701220 | `SceneObjectManager_RefreshLotTreeRoomFlags` | kept |
| 0x701A90 | `SceneObjectManager_StartField1E0Fade` | was `StartOpacityFade` |
| 0x701C00 | `SceneObjectManager_PlaceObjectInScene` | kept, mask test described |
| 0x701D00 | `SceneObjectManager_FogAreaMap_FindOrInsert` | kept |
| 0x701EA0 | `SceneObjectManager_SetFogAreaEffect` | kept |
| 0x702270 | `SceneObjectManager_StartAlphaFade` | was `StartLightIntensityFade` |
| 0x702490 | `SceneObjectManager_StartColorFade` | was `StartLightColorFade` |
| 0x702850 | `SceneObjectManager_GetOrCreateSharedModelArray` | kept, last argument is the scene; older name in `conflict` |
| 0x7029A0 | `SceneObjectManager_RemoveSharedModelArray` | kept |

- Why alpha: 0x6FD320 multiplies the 4th float at 0x1D0 with 0x1E4 and 0x1E8 to the alpha, and 0x702A90 takes target and start from the top bytes of two packed colours [verified: listing]. The value at 0x1E0 is not part of that product; its meaning is open.
- 0x6FDE30 has the older word RadiusEffectEntry for the value type of the map at 0x1188. The message sender is World_ObjectSetFogAreaEffect, so fog area is the better word; the row was not changed.

#### Possible EA bugs (look only, no fix)
24. 0x701A90, the test for a new entry is turned round: a new entry starts from 0, not from the value at 0x1E0 of the object [verified: listing, 0x700930, 0x6FE260, 0x701BAD to 0x701BDB]. The first fade of an object without the start byte jumps to 0 first [effect inferred]. The only sender 0x960950 passes the byte on from its caller; what the scripts give and what the value shows on screen was not followed.
25. 0x702490, new entry: the 4th floats of duration and elapsed are old memory (0x700BD0 sets only the key) [verified: listing]. 0x701270 divides all four and ends on their sum: with 0/0 the colour jumps to the target at once, other values make the entry end too late [effect inferred].
26. 0x702270 clears the elapsed time of all four floats (0x7023D7 to 0x7023ED), also on a running colour fade; 0x702490 keeps the 4th one [verified: listing]. An alpha fade started during a colour fade makes the colour jump back to its start and fade again [effect inferred, not seen in game].
27. 0x701C00 tests (flags == 0) and mask instead of flags and mask (0x701C0E to 0x701C1E). With the mask 0x1000000 of 0xAD9A20 and 0xADAA10 it never refuses an object [verified: listing]. That this is a missing pair of brackets, and any effect for the player, is [inferred].
28. 0x701090 reads address 0 when the loaded resource does not have the interface 0x1A59301 (0x70118C to 0x7011A5) [verified: listing]. It needs a tree key of another resource type; no such path was looked for.
- Not counted: with the start byte set, an alpha or colour fade overwrites the running target of the other one with the present value; may be on purpose.

### Part l33g2o: judged and added (2026-12-25)
Folder `l33g2o`, 12 rows, all accepted, none open. All 12 names kept; the text of three rows was corrected. The frozen draft is `prop0-frozen.txt`. The judge's own reading `blind/out0.txt` was written before the draft and the notes were opened; afterwards only the bars around m in the 0x70C920 line were replaced, because `addlane.py` splits on that character.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x706C60 | `ScreenCaptureEffects_DrawFilterEffect` | kept; it writes 8 parameters, not 7 |
| 0x706F80 | `ScreenCaptureEffects_DrawPhotographyStyle` | kept; style ids are the script enum PaintingStyle |
| 0x709570 | `ScreenCaptureEffects_ApplyToTarget` | kept; same enum added |
| 0x70BBF0 | `ShaderLibrary_FindSetByKeywords` | kept |
| 0x70C590 | `SphericalHarmonics_AssociatedLegendre` | kept |
| 0x70C920 | `SphericalHarmonics_NormFactor` | kept |
| 0x70C970 | `SphericalHarmonics_EvalBasis` | kept |
| 0x70CBA0 | `Lighting_ParabolicUVToDirection` | kept |
| 0x70CCA0 | `Lighting_CubeFaceUVToDirection` | kept |
| 0x70CF90 | `Skin_FreeJointData` | kept |
| 0x70CFF0 | `Skin_FindJointIndex` | kept |
| 0x70D070 | `Skin_dtor` | kept |

- The draft found no script enum for the style id. There is one: Sims3.SimIFace.PaintingStyle, 0 Normal to 15 Sketch; 4 PhotoSpecial, 5 to 8 the paint styles, 10 PhotoBloomy, 11 to 14 PhotoFail_Gnome, Finger, Blurry and Noise [verified: PaintingStyle.cs, matches the jump table]. PhotoBloomy only gets PassThrough.
- Older names are in the column `conflict` for 0x706F80, 0x709570, 0x70BBF0 (render.csv, inferred) and 0x70D070 (script list). Do not run `addlane.py 33 l33g2o` afterwards: it clears the column.

Possible EA bugs (look only, no fix)
29. 0x706F80, style 4 (PhotoSpecial): technique index from stack memory that was never written: **confirmed in code** [verified: listing]. 0x79A2D0 turns an index past the end into 0, so it cannot read outside the technique list [verified: listing]; the picture gets a random or plain look [inferred]. No decompiled script names PhotoSpecial, but Photography.cs:1749 and 1811 read styles from XML tables, which were not checked. 0x115B318 has its own mask 8 for style 4, so it may once have used the filter path [inferred].
30. 0x706C60 leaves the source texture in the parameter table, and 0x709570 then releases a temporary one: **confirmed in code** [verified: listing]. Only when the picture is larger than the shared texture. A later draw that uses SourceTexture without setting it was not looked for; harm [inferred].
31. 0x709330 (not our row) reads entry 0 of an empty list when no record fits style and skill: **confirmed in code** [verified: listing]. Address 0 is read only if the list never had an entry. Scripts pass skill 0 for a Sim without the skill (Skill.cs:1252); the skill ranges of the records in 0x7088B0 were not read, so whether a player can reach it is open.
32. 0x70CF90 leaves the joint count: **confirmed in code** [verified: listing]; 0x70CFF0 would then read address 0. Use after this slot not followed [inferred].
33. 0x70CCA0 with a face above 5: the unset vector is there, but **refuted as a bug**: the only caller 0x6B4870 loops over faces 0 to 5 (0x6B49C2) [verified: listing].

Use: 0x706C60, 0x706F80 and 0x709570 for photo and painting captures, 0x70BBF0 for shader loading, 0x70CFF0 for Sim thumbnails.

Checks: double names searched with one `git grep` over the 86 refs with fn-names in the name (14 seconds; `docs/data/*.csv`, `tools/ghidra/symbols/*.csv`, `tools/ghidra/names/*.csv`; addresses with and without 0x and leading zeros, both cases; control 0x6E1310 found). Only the four older names above and `__hN` placeholders turned up, and none of the 12 names is used on those refs. Not covered: refs without fn-names in the name and uncommitted files of other worktrees. `dup.py` over all refs was stopped by the judge after about 3 minutes without output, so that run has no result.

### Part l33g2p: judged and added (2026-12-25)
Folder `l33g2p`, 7 rows, all accepted, none open. All 7 names kept; the text of four rows was corrected. The frozen draft is `prop0-frozen.txt`. The judge's own reading `blind/out0.txt` was written before the draft and the notes were opened. This file did not show names or bugs of the part, but it named the neighbour 0x70E5E0, which gives away the word SpeedTree.

| Address | Accepted name | Verdict |
|---|---|---|
| 0x70D220 | `SpeedTreeClusterModel_SetDrawFlagsByLot` | kept; lot id and record layout added |
| 0x70D3C0 | `SpeedTreeClusterModel_SetInstanceShaderParams` | kept |
| 0x70D590 | `SpeedTree_WriteBillboardQuad` | kept |
| 0x70D750 | `SpeedTreeClusterModel_LimitDrawDistance` | kept; the caller compares the distance, not its square |
| 0x70DB70 | `SpeedTreeClusterModel_DrawShadowComposite` | kept; older name in the column `conflict` |
| 0x70DF60 | `SpeedTree_WriteHorizontalBillboardQuad` | kept; vector at 0x18 and the texture values settled |
| 0x70EC30 | `SpeedTreeClusterModel_SetSeasonShaderParams` | kept; source of the snow values and HasTwigTexture made exact |

- Flag words of 0x70D220: they are at 0x30 of three records of 0x40 bytes from 0x3E0 (address at 0x1A0, count at 0x19C) [verified: constructor 0x712030]. 0x6E4F90 (0x6E543A) and 0x6E5880 (0x6E5BC6) test the word at 0x30 of their cull entries against a mask [verified: listing]. That these entries are copies of the records is [inferred]; the copy was not followed.
- Vector at 0x18 in 0x70DF60: sine, cosine and minus sine of the turn around the vertical axis, packed to 4 shorts [verified: shuffles read by hand]. The 4th short is probably the common scale of 0x7CF610 [inferred: the end of that function was not read].
- The parameter indices of 0x115B488 that the draft marked as inferred are right [verified: pushes and stores in 0x714410]. The bytes 0x1D8 and 0x1D9 are the results of 0x523860 for 0x8000 and 0x100000, probably the packs Seasons and Into the Future [inferred].
- Do not run `addlane.py 33 l33g2p` again: it clears the `conflict` entry of 0x70DB70.

Possible EA bugs (look only, no fix; the draft had none)
34. 0x70EC30 without the tree renderer (0x115B488 is 0): the jump at 0x70EC4D goes to 0x70EF30, which reads address 0x1D8. **Confirmed in code** [verified: listing], no effect for players: both callers read the same global object just before the call (0x710E86, 0x70F54B) [verified: listing].
35. 0x70EC30 with argument 1 (caller 0x70F100) tests the texture at 0xC8 but uses the one at 0x110, and sets HasTwigTexture to 1 also when 0x110 is empty; 0x70DB70 tests 0x110 itself. **Confirmed in code** [verified: listing]. Player effect: far trees could show wrong twigs when a tree type has only the first texture [inferred, no such tree type was looked for].

Checks: double names with `names.sh` over all fn-names refs: only `TreeShadowCompositor_Draw` for 0x70DB70 and `__hN` placeholders for 0x70D3C0, 0x70D750 and 0x70EC30; none of the names tested is used elsewhere. The earlier `conflict` entries are unchanged.

### Part l33g2q: judged and added (2026-12-25)
Folder `l33g2q`, 8 rows, all accepted, none open. All 8 names kept; one row got a text correction, made in the csv only. `prop0.txt` and `notes-sealed.txt` are unchanged. The judge's reading was written and hashed before the draft and the notes were opened: `blind/out0-asread.txt` (sha256 8a98b59a..). `blind/out0.txt` is the same text without its last line, a bug note that `addlane.py` cannot read.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x70EBB0 | `SpeedTreeClusterModel_UpdateLightScalars` | the same | kept |
| 0x70F100 | `SpeedTreeClusterModel_DrawBillboards` | the same | kept; the limits test the absolute value of y (text corrected) |
| 0x70F740 | `SpeedTreeClusterModel_Unload` | `SpeedTreeClusterModel_ReleaseResources` | kept, same action |
| 0x710200 | `SpeedTreeClusterModel_BuildLodDrawLists` | `SpeedTreeClusterModel_SortInstancesByLod` | kept, same action |
| 0x713080 | `SpeedTree_SetWind` | `SpeedTree_SetWindStrengthAndDirection` | kept, same action |
| 0x714F00 | `SpeedTreeTemplate_dtor` | `SpeedTree_SpeedTreeTemplate_dtor` | kept |
| 0x715D40 | `SpeedTreeVariant_HasWinterTwigTexture` | `SpeedTreeGeometry_HasWinterTexture` | kept; the class word is the tag SpeedTree/SpeedTreeVariant at 0x714AF0, and the texture at 0xC8 goes to TwigDiffuseMap in 0x70EC30 [verified: listing] |
| 0x715D80 | `SpeedTreeVariant_IsAnyTexturePending` | `SpeedTreeGeometry_AreTexturesLoading` | kept; that bit 0 means still loading stays [inferred] |

- The winter flag of 0x710200 (third argument of 0x7B8880) sets the first leaf level to 0 at 0x7B8B3B [verified: listing].
- Do not run `addlane.py 33 l33g2q` again: it would undo the text correction of 0x70F100.

Possible EA bugs (look only, no fix)
36. Note A of the draft: 0x70F740 uses the variant at 0x4B4 before it tests it for 0. **Refuted as a bug for players** [inferred from verified listings]: the byte 0x534 that lets it run is set only in 0x7129C0, which uses the same pointer without a test right after; the only caller of 0x7129C0 is 0x714AF0, just after the constructor and with a variant that is not 0; 0x70F740 clears the byte before it clears the pointer.
37. Found by the judge: a failed load counts down twice. When 0x718290 fails (no SpeedTree object, or 0x7172B0 fails) it takes back its own count at 0x320 of the variant; 0x7129C0 then calls 0x70F740, which counts down again through 0x7170A0, so the count goes from 0 to -1. **Confirmed in code** [verified: listing of 0x718290, 0x7129C0, 0x70F740, 0x7170A0]. The template keeps the variant (0x180) for later clusters, and 0x718290 returns success without building when the count is not 0, so the next cluster of that tree kind is taken as loaded without its buffers [verified: 0x718290, 0x714AF0]. Player effect: only after a failed load (for example no memory for buffers), then trees of one kind could be missing or the draw could use empty buffers [inferred, no such case was looked for].

Checks: double names with `names.sh` over all fn-names refs: none of the 8 names is used elsewhere. The csv has 145 rows, 145 different addresses and 145 different names.

### Part l33g2r: judged and added (2026-12-25)
Folder `l33g2r`, 8 rows, all accepted, none open. All 8 names kept; two rows got a text correction, made in the csv only. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged. The judge's reading was written and hashed before the draft, the notes and `w/` were opened: `blind/out0-asread.txt` (sha256 f1bd58f4..). `blind/out0.txt` is the same text in the format of `addlane.py`, without the bug line. The class word is the tag SpeedTree/SpeedTreeVariant from part l33g2q.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x715E90 | `SpeedTreeVariant_DrawBranches` | `SpeedTreeGeometry_DrawBranches` | kept; that the first strip list is the branches stays [inferred] |
| 0x715F00 | `SpeedTreeVariant_DrawFronds` | `SpeedTreeGeometry_DrawFronds` | kept; fronds stays [inferred] |
| 0x715F70 | `SpeedTreeVariant_DrawLeafCards` | `SpeedTreeGeometry_DrawLeafCards` | kept |
| 0x715FF0 | `SpeedTreeVariant_DrawLeafMeshes` | `SpeedTreeGeometry_DrawLeafMeshes` | kept |
| 0x7161B0 | `SpeedTree_PackVectorShort4` | `PackFloat3ToShort4` | kept, same action |
| 0x7162F0 | `SpeedTreeVariant_WriteStripVertices` | `SpeedTreeGeometry_WriteBranchFrondVertices` | kept, same action |
| 0x716560 | `SpeedTreeVariant_WriteLeafCardVertices` | `SpeedTreeGeometry_WriteLeafCardVertices` | kept; "wind weight" marked [inferred] in the csv text |
| 0x716930 | `SpeedTreeVariant_WriteLeafMeshVertices` | `SpeedTreeGeometry_WriteLeafMeshVertices` | kept; "wind weight" marked [inferred] in the csv text |

- Do not run `addlane.py 33 l33g2r` again: it would undo the text corrections of 0x716560 and 0x716930.

Possible EA bugs (look only, no fix)
38. Note A of the draft: 0x716560 and 0x716930 divide by the count of 0x7C2740 without a test for 0. **Refuted**: the count is never 0. The constructor 0x7C4240 (run by the static initializer 0xF82DA0) gives the vector at 0x114 one entry, and the only other code found that sizes it, 0x7C3E50 (from the wind file loader 0x7C3EF0), raises a count below 1 to 1 [verified: listing]. A missing wind file leaves the one entry.
39. Found by the judge: the number of copies at 0x2F4 can become 0. 0x718290 sets it to 8000000 / size when 9 copies need 8000000 bytes or more, and then to 0x7FFF / vertices when copies * vertices is 0x7FFF or more (0x7184C6 to 0x718507); there is no lower limit of 1. **Confirmed in code** [verified: listing]. It needs one part of a tree with more than 32767 vertices or 8000000 bytes at one level. The first buffer would then be asked for with 0 bytes (0x7173A8), which probably fails, so the tree kind does not load; if it did load, the four draws would divide by 0 [inferred]. No game tree of that size was looked for; at most a risk for custom trees.

Checks: double names with `names.sh` over all fn-names refs: none of the 8 names is used elsewhere; the first four addresses have only `__hN` placeholders. The csv has 153 rows, 153 different addresses and 153 different names.

### Part l33g2s: judged and added (2026-12-25)
Folder `l33g2s`, 8 rows, all accepted, none open. All 8 names and texts kept. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged. The judge's reading was written and hashed before the draft, the notes and `w/` were opened: `blind/out0-asread.txt` (sha256 3ddbac05..). `blind/out0.txt` is the same text in the format of `addlane.py`, without the bug line; its two mistakes (see the table) are left in. The reading was not fully blind for the class word of the first four rows: the judge had seen SpeedTreeVariant in the names of part l33g2r.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x717070 | `SpeedTreeVariant_Release` | `SpeedTreeVariant_Release` | kept, same name |
| 0x7170A0 | `SpeedTreeVariant_Unload` | `SpeedTreeVariant_RemoveUser` | kept, same action; it is the opposite of 0x718290 |
| 0x717270 | `SpeedTreeVariant_UpdateShaderSets` | `SpeedTreeVariant_UpdateMaterialsForShaderLevel` | kept; the judge had the argument the wrong way round, the draft is right: 0 always updates, not 0 updates only after a change (0x717289 to 0x717296) |
| 0x718290 | `SpeedTreeVariant_Load` | `SpeedTreeVariant_LoadGeometry` | kept; the judge took two locals for arguments, the draft is right: no arguments (plain ret) |
| 0x71A640 | `SwarmRenderer_CreateSceneModel` | `SwarmManager_CreateSceneModel` | kept, same action; older agent-read name `Swarm_CreateSceneModel` has the same meaning (column conflict) |
| 0x71A9E0 | `SwarmRenderer_FlushParticleVertices` | `SwarmRenderer_FlushParticleBatch` | kept, same action |
| 0x71AB00 | `SwarmRenderer_LoadDefaultResources` | `SwarmManager_LoadDefaultModel` | kept, same action; it loads a texture too |
| 0x71AD10 | `UIntKey12_PushHeap` | `PushHeap_12ByteUIntKey` | kept, same action; class word as 0x71C5B0 `UIntKey12_AdjustHeap` of another lane |

- Do not run `addlane.py 33 l33g2s` again: it would empty the column conflict of 0x71A640.

Possible EA bugs (look only, no fix)
40. Note A of the draft: when 0x7172B0 fails, 0x718290 goes out without the four calls that free the source data of the SpeedTree object (0x7BADE0, 0x7BA0E0, 0x7BA110, 0x7B84A0). **Confirmed in code** [verified: listing, 0x71851B to 0x718563 against 0x718564 to 0x71857B; 0x716070 does not free them either]. Weak: memory only, only after a failed buffer creation; that the data stays until the SpeedTree object goes away is [inferred].
41. Found by the judge (the draft had it as a fact, not as a bug): 0x717270 stores the new render value at 0x31C also when 0x7170D0 failed. **Confirmed in code** [verified: listing, the result in al is not tested between 0x71729A and 0x71729F]. 0x7170D0 stops at the first shader set that is not found and leaves 0 in that slot, and 0x70BBF0 can return 0 (0x70BC29). Later calls with the argument not 0 then skip the update until the value changes again. Effect for the player [inferred]: trees of that kind drawn with a missing or old shader set; no such case was looked for.

Checks: double names with `names.sh` over all fn-names refs: none of the 8 names is used elsewhere; older rows are the agent-read name of 0x71A640 and script labels of 0x71A640 and 0x71A9E0. The csv has 161 rows, 161 different addresses and 161 different names.

### Part l33g2t: judged and added (2026-12-25)
Folder `l33g2t`, 8 rows, all accepted, none open. All 8 names kept; two rows got a small text change, made in the csv only. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 cc7c13f3.., 9e16c791.., 73805b17.., checked before the reading). The judge's reading was written and hashed before the draft, the notes and `w/` were opened: `blind/out0-asread.txt` (sha256 a7555ed6..). `blind/out0.txt` is the same text without the bug line; its mistake (see 0x71C520) is left in. The callers were read from the exe with a script that shows no names.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x71ADE0 | `SwarmTransform_RotateX` | `Transform_RotateAboutLocalX` | kept, same action; csv text: the flag has the value 2 |
| 0x71AEE0 | `SwarmTransform_ToMatrix` | `Transform_ToMatrix44` | kept, same action |
| 0x71B020 | `Vector3_NormalizeSafe` | `Vector3_Normalize` | kept, same action |
| 0x71C3A0 | `SwarmModelInstance_Assign` | `SwarmInstance_CopyConstruct` | kept, same action; the class word stays [inferred] |
| 0x71C520 | `SwarmModelInstance_UninitCopyRange` | `SwarmInstance_UninitializedCopy` | kept; the judge missed the fifth argument, the draft is right: pushed at 0x71F116 and 0x71F142, never read |
| 0x71C6D0 | `SwarmModelInstance_CopyBackward` | `SwarmInstance_CopyBackward` | kept, same action |
| 0x725E70 | `WaterReflectionManager_SetSurface` | `WaterHeightMap_SetSurface` | kept; csv text names the two hash table functions |
| 0x7260F0 | `RcolResource_SetChunk` | `RcolContainer_SetChunkObject` | kept, same action; the class word Rcol stays [inferred] |

Claims of the draft that rested on other lanes or on code it had not read
- 0x5CD8C0 finds the entry of a key or returns the end; 0x725C70 adds an entry when the key is missing (next entry at 0x30) [verified: listing]. So 0x725E70 makes or overwrites one entry per key.
- 0x725A70 reads the vector as centre and radius, keeps the height and the two dwords of the best surface, and does not read the third dword (0x18) [verified: listing]. 0x725A60 is called with the same key in 0xB67DB0 [verified: listing].
- Class word of 0x725E70: the object at 0x4F4 of the renderer is allocated with the tag Renderer/mpWaterReflectionManager (0xFF88D4, pushed at 0x6F0C7A) [verified: listing and data]. That the caller is pool geometry comes from another lane's row [inferred].
- 0x7260F0: bit 0 means still to be loaded. 0x726480 returns at once when it is clear, else clears it and starts a child stream; 0x726690 and 0x7269E6 (in 0x7266F0) call it for entries with the bit [verified: listing]. 0x7266F0 passes 1 only when slot 6 of the object it got from slot 22 succeeds and its byte at 0x1D is 0 [verified: 0x726823 to 0x72683F]; "another provider" stays [inferred].
- 0x91EE40 calls 0x71B020 with a sum at 0x91EFEC and with products at 0x91F026 (its calls at 0x91F060 and 0x91F0EA were not read); 0x91B78D and 0x92ED9E pass differences [verified: listing around the calls].

- Do not run `addlane.py 33 l33g2t` again: it would undo the two text changes.

Possible EA bug (look only, no fix)
42. Note A of the draft: 0x71BBC0 gives slot 3 of the object at 0x38B4 the address of the dword at 0x68 of a list entry, and the list can move later. The code is as described [verified: listing, 0x71BC4D to 0x71BC65]. **Refuted as a bug** [inferred from verified listings]: 0x71FEC9 calls the same slot of the same object with the address of a local variable and reads the result right after the call, so the slot fills it during the call; if it kept the address, that call would leave a pointer into the stack. The code behind slot 3 was not read. The judge found no other possible bug in the 8 bodies.

Checks: double names with `names.sh` over all fn-names refs: none of the 8 names is used elsewhere; four addresses (0x71ADE0, 0x71AEE0, 0x71B020, 0x725E70) have only `__hN` placeholders. The csv has 169 rows, 169 different addresses and 169 different names.

### Part l33g2u: judged and added (2026-12-25)
Folder `l33g2u`, 8 rows, all accepted, none open. All 8 names kept; two rows got a small text change, made in the csv only. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 a263dcaa.., f9fe0820.., 014ad01b.., checked before the reading). The judge's reading was written and hashed before the draft, the notes and `w/` were opened: `blind/out0-asread.txt` (sha256 de78de96..); `blind/out0.txt` is the same file. The tool output for callers showed names of some other functions, none of the 8.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x726140 | `RcolResource_GetChunkData` | `ChunkedResource_GetChunkData` | kept, same action |
| 0x726270 | `RcolResource_GetKeyByIndex` | `ChunkedResource_GetKeyAt` | kept, same action |
| 0x7262D0 | `RcolResourceFactory_WriteResource` | `ResourceFactory_WriteSingleChunkFile` | kept, same action |
| 0x7263E0 | `RcolResource_ReleaseChunks` | `ChunkedResource_Clear` | kept, same action; csv text: the caller is 0x726D90 |
| 0x726430 | `RcolResource_GetKeyByReference` | `ChunkedResource_GetKeyByRef` | kept, same action |
| 0x726480 | `RcolResource_LoadChunk` | `ChunkedResource_LoadChunk` | kept, same action |
| 0x7266F0 | `RcolResource_LoadAllChunks` | `ResourceFactory_LoadAllChunks` | kept, same action; csv text: the caller is 0x726D90 |
| 0x726A60 | `EastlVectorU8_AssignRange` | `ByteVector_AssignRange` | kept, same action |

Claims checked after the draft was opened
- 0x726DB7 is not a function start: it is a jump target inside 0x726D90 (body to 0x727004, slot 9 of the factories). The function index has an extra entry there [verified: listing].
- 0x7262D0: 31 tables, slot 15 is 0x44DB00 (always false) in 30 and 0x67EE40 in one, table 0xFEFAD8; slot 6 is 0x7261C0 and slot 9 is 0x726D90 in all 31 [verified: data].
- The class word Rcol stays [inferred].
- Do not run `addlane.py 33 l33g2u` again: it would undo the two text changes.

Possible EA bugs (look only, no fix)
43. 0x726480 clears bit 0 of the entry (0x7264B3 to 0x7264B7) before the read and no failure path sets it again; a second call returns true at 0x7264A8, and 0x726690 then gives out an object that was not filled [verified: listing; the judge found it too]. New: a reader that ignores the failure exists. 0x6D9EA0 (slot 14 of the factory table 0xFF69A8, through 0x6DA1C0) stores the 0 of 0x726690 at 0x6D9F91 and 0x6DA138 without a stop and still returns true at 0x6DA1B5 [verified: listing]. So the load goes on after a failed nested chunk, and a second reference to it gets the half-filled object. It needs a damaged chunk, a missing factory or a failed allocation first; the effect for the player is [inferred] and was not seen.
44. 0x726D90 builds a context on its stack when the caller gives none, and never sets the byte at 0x1D (esp+0x35); 0x726BA0 and 0x7263C0 do not set it either, and 0x7266F0 reads it at 0x7266F9 and 0x726A19 [verified: listing; the judge missed it]. The asynchronous path sets it at 0x72957C [verified: listing]. Not 0 means: chunks that were already loaded are read again into the shared object, and the main chunks are not registered. The synchronous load functions 0x4B0480 and 0x4B05F0 pass on the context of their own caller; that this is 0 in the game, what the stack byte holds then, and the effect are [inferred], not read.

Checks: double names with `names.sh` over all fn-names refs: none of the 8 names is used elsewhere; 0x7262D0, 0x726480 and 0x726A60 have script labels or `__hN` placeholders only. The csv has 177 rows, 177 different addresses and 177 different names.

### Part l33g2v: judged and added (2026-12-25)
Folder `l33g2v`, 8 rows, all accepted, none open. All 8 names kept; one row got a text change, made in the csv only. Six rows count for the lane: 0x726B20 and 0x727E80 are library functions (draft and judge agree). `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 b04251ad.., 0c2e6c57.., 8a756542.., checked before the reading). The judge read the bodies from the exe and hashed the answer before opening the draft, the notes or `w/`: `blind/out0-asread.txt` (sha256 6dfacc04..). `blind/out0.txt` is the same without the last line (a bug note that `addlane.py` cannot read). The judge saw none of the 8 names before that; the tool output for callers showed names of some other functions.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x726B20 | `EastlVectorU8_Reserve` | `ByteVector_Reserve` | kept, same action; library function |
| 0x727010 | `RcolResource_ReadHeaderFromStream` | `RcolHeader_ReadFromStream` | kept, same action |
| 0x727440 | `AsyncLoader_StartElapsedTimer` | `AsyncLoad_SetStartTime` | kept, same action |
| 0x727540 | `AsyncLoader_CopyRecordToMemory` | the same | kept |
| 0x727E80 | `EastlIntrusiveHashMap_InsertByResourceKey` | `IntrusiveHashTable191_Insert` | kept, same action; library function |
| 0x72DF80 | `ResourceSystem_ParseDevicePathToKey` | `ResourceDevice_ParsePathToKey` | kept, same action |
| 0x72E790 | `ResourceMan_GetBuiltInPackageId` | `DirectoryManager_GetBuiltInPackageId` | kept: the partner 0x72E7F0 is `ResourceMan_IsBuiltInPackageId`; csv text: thiscall on the directory manager, and the caller is given by its call 0x983E68, because 0x983DE8 is not the start of an instruction |
| 0x72E860 | `ResourceMan_DestroyDirectoryManager` | `DirectoryManager_Shutdown` | kept, same action |

Passed over as library functions, to the back of the lane (draft; not read by the judge): 0x727EF0 (find in the table of 0x727E80), 0x728DE0 and 0x728EE0 (insert and erase of an EASTL deque), 0x72E4E0 (constructor of a fixed string).

- Slot 32 of the manager table 0xFB2DA0 is 0x4AFF40, which only calls 0x4AECE0 [verified: listing and data].
- Do not run `addlane.py 33 l33g2v` again: it would undo the text change.

Possible EA bugs (look only, no fix)
45. 0x727540 takes only a read of 0 bytes as a failure (0x7275F2) and never compares the count with the size, so a short read gives true and a record of the full size [verified: listing; draft and judge found it on their own]. The same loader does compare the two after unpacking (0x72A3CF) [verified: listing], and 0x727010 compares its reads too. The rest of the buffer is not written: 0x4DEE40 and 0x4DEBE0 do not clear the new block [verified: listing]; that the allocator behind them does not clear it is [inferred]. Needs a read error or a cut package; the effect for the player is [inferred] and was not seen.
46. 0x727010 uses the counts of the header without a limit, the 32 bit sum can wrap (0x72708F to 0x7270AC), and 0x726B20 does not check the new block (0x726B4F to 0x726B62) [verified: listing; draft and judge found the missing limit on their own]. Needs a damaged geometry resource; a failed allocation and the read to address 0 after it are [inferred].

Checks: double names with `names.sh` over all fn-names refs: none of the 8 names is used elsewhere; 0x727440, 0x727540, 0x727E80, 0x72E790 and 0x72E860 have script labels or `__hN` placeholders only. The csv has 185 rows, 185 different addresses and 185 different names.

### Part l33g2w: judged and added (2026-12-25)
Folder `l33g2w`, 10 rows, all accepted, none open, no library functions. All 10 names and texts kept. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 7bd0c915.., f2642eac.., b4ad690c.., checked before the reading). The judge read the bodies from the blind input and the exe and hashed the answer before opening the draft, the notes or `w/`: `blind/out0-asread.txt` (sha256 1b2fbbe0..). `blind/out0.txt` is the same without the last line (a bug note).

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x737D70 | `ResourceSystem_LoadConfigDatabases` | `ResourceSystem_LoadConfigFile` | kept, same action; the draft is more exact: argument 1 is the directory, argument 2 the config names |
| 0x7573E0 | `Route_BeginFollowingAnimationSpec` | `Route_BeginFollowingAnimSpec` | kept, same action; slots 4 and 5 are lock and unlock or add and release a reference [inferred] |
| 0x757690 | `AnimationStyleDefinition_CopyCtor` | the same | kept |
| 0x7695E0 | `ScriptHost_AddScriptPackages` | the same | kept |
| 0x7697A0 | `ScriptHostBase_GetObjectResourceKey` | `ScriptHost_GetObjectResourceKey` | kept, same action |
| 0x769A10 | `RollingWindow128_AddU64` | `SampleWindow128U64_Add` | kept, same action |
| 0x769A70 | `RollingWindow128_AddU32Sum64` | `SampleWindow128U32_Add` | kept, same action |
| 0x76B9D0 | `ScriptAssembly_ReadEncrypted` | `ScriptAssemblyResource_Load` | kept, same action |
| 0x76BF30 | `PackageId_CopyTo` | `PackageKey_ToGuid128` | kept, same action |
| 0x76BF60 | `PackageId_FromNativeKey` | `PackageKey_FromGuid128` | kept, same action |

Possible EA bugs (look only, no fix)
47. 0x737D70 stops at the first folder or writable package whose init or open fails (0x7381B6, 0x7381D1): the later entries of that config are not opened, and the new object is not released [verified: listing; the missing release was found by draft and judge on their own]. The caller 0x738670 does not look at the result (0x738C2D) [verified: listing]. Player effect: one bad line could turn off the rest of a resource.cfg [inferred; when the open fails was not read]. Packages without the byte at 0x19 go through 0x737950, whose failure is ignored.
48. 0x737D70 uses the new object without a check when the allocation failed (0x737FF3, 0x738157) [verified: listing; draft and judge found it on their own]. Needs a full address space.

Open, not counted as a bug: 0x769A10 and 0x769A70 move the position before they write, so at the first wrap entry 0 comes off the sum without ever being written [verified: listing]. Harmless when the constructor clears it; the constructor was not found.

Checks: `addlane.py` run twice, the second run changed nothing. Double names with `names.sh`: none of the 10 names is used elsewhere; 0x7697A0 has a vtable slot label only. The csv has 195 rows.

### Part l33g2x: judged and added (2026-12-25)
Folder `l33g2x`, 14 rows, all accepted, none open, no library functions. All 14 names kept, three texts corrected after the judging (0x76C3F0, 0x76C4C0, 0x76D1E0; the frozen draft is `prop0-frozen.txt`, so `prop0.sha` no longer fits `prop0.txt`). `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` were unchanged before the reading (sha256 ee141ebc.., f16e5bff.., 532c0598..). The judge read the bodies from the blind input and the exe and hashed the answer before opening the draft, the notes or `w/`: `blind/out0-asread.txt` (sha256 7718e18c..). `blind/out0.txt` is the same without the last line (a bug note).

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x76BFD0 | `Vector4_CopyToAligned` | `Vector4_LoadToSimd` | kept, same action |
| 0x76C370 | `Matrix44_CopyToAligned` | the same | kept |
| 0x76C3F0 | `PendingTimes_AddClock` | `SimClockDelta_AddFrame` | kept, same action; text corrected: the step at 0x58 can be a forced one (0x5943F0) |
| 0x76C440 | `PendingTimes_MoveTo` | `SimClockDelta_MoveInto` | kept, same action |
| 0x76C4C0 | `FrameStream_WriteDwordAt` | `FrameStreamWriter_PatchU32At` | kept, same action; text corrected: what the callers write (0x76C8A0, 0x76C770) |
| 0x76C500 | `FrameStream_WriteRecord` | `FrameDb_WriteRecord` | kept, same action |
| 0x76D190 | `ScriptObject_CreateByNameHash` | `ScriptHost_CreateObjectByNameHash` | kept, same action |
| 0x76D1E0 | `ScriptObject_DestroyAndRemove` | `ScriptHost_DestroyObjectAndRemove` | kept, same action; text corrected: the stairs manager is no caller, 0xB04AF0 (lot removal) is |
| 0x77D500 | `FloorManager_GetElevationAtVertex` | `LotTerrainHeights_GetAt` | kept, same action; the draft is more exact: 0x77D530 reads the same fields of the floor manager at 0x290 of the lot |
| 0x798E60 | `MaterialParams_GetEntry` | the same | kept |
| 0x798EC0 | `MaterialParams_CountTextureKeys` | the same | kept |
| 0x798EF0 | `MaterialParams_FindNextTextureKey` | the same | kept |
| 0x798F70 | `MaterialParams_GetTextureKey` | the same | kept |
| 0x798FA0 | `MaterialParams_SetTextureKey` | the same | kept |

Possible EA bugs (look only, no fix)
49. 0x798F70 and 0x798FA0 always add the block address to the value (0x798F80, 0x798FE4), but in a block with the magic MTRR (0x5252544D) the value is an address (0x798E60, 0x799060) [verified: listing]. 0x5CEF40 calls 0x798EF0, which knows MTRR, and then 0x798F70 on the same block. No trigger found: the exe has the MTRR number only in five compares (0x798DE7, 0x798E3E, 0x798E94, 0x798F4D, 0x7990AA), never in a write [verified: byte search]; such a block could only come from a file [inferred].
50. 0x798FA0 accepts type 6, whose value field holds a plain pointer (0x799000, 0x6CACE0), and then writes 0x14 bytes at block + pointer (0x798FE4) [verified: listing; found by the judge]. A wild write if it happens; no caller with a type 6 entry was found. Of the callers, 0x5CEF40 only passes type 4 entries; 0x5C9020 and 0x5CA560 look the entry up by name and do not check the type in the parts read.

Open, not counted as bugs: 0x798FA0 writes 0x14 bytes also for an entry that was type 5 with count 1 from the start, whose place could be smaller [not checked]. While paused, 0x594230 leaves the game step at 0x64 of the clock as it was, and 0x76C3F0 still adds it; the paused byte goes along, and whether the simulator looks at it first was not read. 0x76C8A0 has the old label `Simulate_CanSeeSky_B`, but the body writes a frame into the frame database (for the merge).

Checks: `addlane.py` run twice, the second run changed nothing. Double names with `names.sh`: none of the 14 names is used elsewhere; six of the addresses have only `Parent__hN` placeholders. The csv has 209 rows.

### Part l33g2y: judged and added (2026-12-25)
Folder `l33g2y`, 19 rows, all accepted, none open, no library functions. All 19 names and texts kept. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 cb0f693a.., b6f6d8a4.., 83f2146b.., checked before the reading). The judge read the bodies from the blind input and the exe and hashed the answer before opening the draft or the notes; `w/` was not opened: `blind/out0-asread.txt` (sha256 96a3502c..). `blind/out0.txt` is the same without the last line (a bug note). In two rows (0x799060, 0x79F710) the judge read it differently; the body was read again and the draft is right, so the `blind second namer` in the csv is wrong there.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x799060 | `MaterialParams_SetValue` | `MaterialParams_GetValue` | kept, the draft is right: the judge took source and target the wrong way round; read again, the target of the copy is the block (0x799098 to 0x79909C) and the source is argument 2 |
| 0x799130 | `MaterialMaker_WriteEntries` | `MaterialParamsBuilder_WriteHeader` | kept, same action |
| 0x7991A0 | `MaterialMaker_WriteBlock` | `MaterialParamsBuilder_WriteBlock` | kept, same action |
| 0x799280 | `MaterialData_ConvertMtnfWithKeys` | `MaterialParams_ResolveTextureIndices` | kept, same action |
| 0x799540 | `MaterialMaker_AddParam` | `MaterialParamsBuilder_AddParam` | kept, same action |
| 0x799660 | `MaterialMaker_AddTextureKey` | `MaterialParamsBuilder_AddTextureKey` | kept, same action |
| 0x7996B0 | `MaterialMaker_ResizeToMark` | `MaterialParamsBuilder_RestoreSize` | kept, same action |
| 0x799700 | `MaterialMaker_AddFloatsByName` | `MaterialParamsBuilder_AddFloatsByName` | kept, same action |
| 0x799730 | `MaterialMaker_AddIntsByName` | `MaterialParamsBuilder_AddIntsByName` | kept, same action |
| 0x799CB0 | `ShaderParamTable_SetTextureByIndex` | `ShaderEnvironment_SetTexture` | kept, same action |
| 0x79A330 | `ShaderSet_FindTechnique` | `ShaderSet_FindTechniqueIndex` | kept, same action |
| 0x79A370 | `ShaderSet_ResolveSubstitute` | `ShaderSet_ResolveLinkedTechnique` | kept, same action |
| 0x79A4F0 | `ShaderSet_SetTechniqueByHash` | `ShaderSet_SetCurrentTechniqueByName` | kept, same action |
| 0x79A860 | `ShaderDB_Destroy` | `ShaderLinkTable_Dtor` | kept, same action; the draft is more exact: the objects are vertex and pixel shaders (chunk tags at 0x79994C) |
| 0x79A8E0 | `SamplerDB_Destroy` | `ShaderSamplerStateTable_Dtor` | kept, same action |
| 0x79AD10 | `ShaderEffect_ReleaseScreenGeometry` | `FullscreenGeometry_Release` | kept, same action |
| 0x79AD50 | `ShaderEffect_DrawScreenGeometry` | `FullscreenGeometry_Draw` | kept, same action |
| 0x79ADC0 | `ShaderEffect_CreateScreenGeometry` | `FullscreenGeometry_Create` | kept, same action |
| 0x79F710 | `VertexSemanticTable_ctor` | `ShaderKeywordList_Init` | kept, the draft is right: 0x79F7E0 fills the record from the 8 byte elements of a vertex declaration (read again after the unsealing), the judge had guessed shader keywords |

0x79ADC0 has the older name `ShaderEffect_CreateFullscreenQuad` in render.csv, marked inferred; it is in the column `conflict`. The body makes a triangle and a quad.

Possible EA bugs (look only, no fix)
51. 0x799060 tests that the entry has at least the given count (0x79907B), but copies the count of the entry (0x79908F, 0x7990B3) [verified: listing; draft and judge found the wrong count on their own]. A longer entry gets what lies behind the source of the caller; only a read past the source, no write outside the entry. For 0x5C8390 (halo colors) the sources in the caller 0x5C87A0 are 0x10 bytes apart, so four values stay in the record. No trigger found.
52. 0x799280 uses the key number from the file without a check against the key list (0x7992AC to 0x7992C9) [verified: listing; draft and judge found it on their own]. Only caller 0x5C7620 (CAS geometry). A broken file can give a read outside the list [inferred]; no such file was looked for.

Checked, no bug: 0x79A370 keeps the old index at 0x30 when the set is not found, while 0x2C is 0; the only caller of the getter 0x79A3E0, 0x6F4B50, tests for 0 (0x6F4B78) [verified: listing]. Open: 0x799130 does not write the header dword at 8; no reader was searched for.

Checks: `addlane.py` run twice, the second run changed nothing; the `conflict` text of 0x79ADC0 was put in after that. Double names with `names.sh`: none of the 19 names is used elsewhere. The csv has 228 rows.

### Part l33g2z: judged and added (2026-12-25)
Folder `l33g2z`, 25 rows, all accepted, none open, no library functions. All 25 names and texts kept. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 e352e898.., ec67f598.., 9d4e1635.., checked before the reading). The judge read the bodies from the blind input and the exe and hashed the answer before opening the draft or the notes; `w/` was not opened: `blind/out0-asread.txt` (sha256 3e263ed6..). `blind/out0.txt` is the same without the last two lines (bug notes). In 0x7CFFF0 the judge read the source of the return value wrong; the body was read again and the draft is right.

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x7C9610 | `CsvFile_ReadLineUtf16` | `CsvFile_ReadLine` | kept, same action |
| 0x7C96A0 | `CsvFile_SaveEncrypted` | `CsvFile_SaveEncrypted` | kept, same action |
| 0x7CB3D0 | `CsvFile_LoadEncrypted` | `CsvFile_LoadEncrypted` | kept, same action |
| 0x7CCEF0 | `EAPath_AppendRelativePart` | `Path_AppendComponentsBeyondBase` | kept, same action |
| 0x7CCFC0 | `PathString_MakeFull` | `Path_MakeAbsolute` | kept, same action |
| 0x7CD020 | `PathString_MakeFullFolder` | `DirectoryPath_MakeAbsolute` | kept, same action |
| 0x7CD4A0 | `Geom_TriangleArea2D` | `Triangle2D_GetArea` | kept, same action |
| 0x7CD540 | `Geom_ClosestPointOnSegment3D` | `Segment3D_DistanceToPoint` | kept, same action |
| 0x7CD750 | `Geom_PointLineDist2D` | `Line2D_DistanceToPoint` | kept, same action |
| 0x7CE4A0 | `Geom_ProjectPointOnLine2D` | `Line2D_ProjectPoint` | kept, same action |
| 0x7CE550 | `Polygon2D_IntersectsSegment` | `Polygon2D_IntersectsSegment` | kept, same action |
| 0x7CEC60 | `ObjectId_GetMachineHash16` | `UniqueId_GetMachineId16` | kept, same action |
| 0x7CED40 | `CameraManager_GetControllerCamera` | `CameraManager_GetActiveCamera` | kept, same action |
| 0x7CED70 | `Camera_ScreenToRay` | `Camera_GetPickSegment` | kept, same action |
| 0x7CF610 | `Vertex_PackPositionShort4` | `PackVector3ToShort4Scaled` | kept, same action |
| 0x7CFDD0 | `HashStringFNV24_W` | `HashStringLower24` | kept, same action |
| 0x7CFFF0 | `IniFileMem_Load` | `IniFileMem_Load` | kept, the draft is right: the judge took the answer for the low byte of the file size; read again, it is that of 0x4EEDF0 (the copy to bl stands behind that call) |
| 0x7D1EC0 | `ProductInfo_GetProductCode` | `ProductInfo_GetProductCode` | kept, same action |
| 0x7D1FB0 | `Random_FromSeedTable` | `RandomTable_GetValue` | kept, same action |
| 0x7D44E0 | `ObjectStreamWriter_Write` | `PersistWriter_Write` | kept, same action |
| 0x7D7470 | `HashTable_CopyWordKeys` | `ResourceTableIOContext_GetIndices` | kept, same action; the two names differ in the class only |
| 0x7D74E0 | `Stream_WriteResourceKey` | `Stream_WriteResourceKeyTGI` | kept, same action |
| 0x7D7720 | `RecordStream_ctorShared` | `ResourceStreamContext_ctorBorrow` | kept, same action |
| 0x7D7780 | `RecordStream_AssignShared` | `ResourceStreamContext_Assign` | kept, same action |
| 0x7D8390 | `RecordStream_LoadIntoMemory` | `ResourceStreamContext_LoadToMemory` | kept, same action |

Possible EA bugs (look only, no fix)
53. 0x7C96A0 makes the file new (slot 0x4C, call before 0x7C98A1) and ignores the answers of both writes (slot 0x38, 0x7C98D9 to 0x7C98FF), then returns true [verified: listing; found by the draft, confirmed by the judge after the unsealing]. A full disk leaves a cut file and the old one is gone [inferred].
54. 0x7D8390 accepts a short read: only 0 is a failure (0x7D8460 to 0x7D8466) [verified: listing; draft and judge found it on their own]. Effect [inferred], no trigger found.
55. 0x7CCEF0 compares only the number of path parts, not the texts [verified: listing; draft and judge found it on their own]. No bad caller input shown [inferred].
56. 0x7CD750 divides by the length of A to B without a test [verified: listing; draft and judge found it on their own]. The callers were not checked.
57. 0x7CE550 skips an edge when the cross product, not divided by the lengths, is below 0.01 [verified: listing; draft and judge found it on their own]. A real crossing of short edges can be missed [inferred].

Withdrawn: the judge's blind note said that 0x7CFFF0 returns the low byte of the file size and so fails for sizes that are a multiple of 256. That is wrong, there is no such bug: the answer is that of 0x4EEDF0 [verified: listing].

Checks: `addlane.py` run twice, the second run changed nothing. Double names with `names.sh` (control name found): none of the 25 names is used elsewhere. The csv has 253 rows.

### Part l33g3a: judged and added (2026-12-25)
Folder `l33g3a`, 18 rows, all accepted, none open, no library functions. All 18 names and texts kept. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 1f30e179.., 76b2ad87.., af8c62f1.., checked before the reading). The judge read the bodies from the blind input and the exe and hashed the answer before opening the draft or the notes; `w/` was not opened: `blind/out0-asread.txt` (sha256 dcd1b6c2..). `blind/out0.txt` is the same without the last four lines (bug notes).

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x7D84E0 | `RecordStream_WriteCountedBytes` | `RecordStream_WriteSizedBytes` | kept, same action |
| 0x7D8520 | `RecordStream_WriteCountedUInt16s` | `RecordStream_WriteSizedString16` | kept, same action |
| 0x7D8560 | `RecordStream_ReadId128` | `RecordStream_ReadId128` | kept, same action |
| 0x7D91E0 | `RecordStream_OpenFirstOfType` | `RecordStream_OpenFirstOfType` | kept, same action |
| 0x7D9410 | `RecordStream_ReadString` | `RecordStream_ReadString8` | kept, same action |
| 0x7D9460 | `RecordStream_ReadWideString` | `RecordStream_ReadString16` | kept, same action |
| 0x7D94B0 | `RecordStream_ReadStringPadded4` | `RecordStream_ReadString8Padded4` | kept, same action |
| 0x7D9520 | `ResourceKey_InstanceToString` | `ResourceInstance_ToString` | kept, same action |
| 0x7D95E0 | `ResourceKey_ToDebugString` | `ResourceKey_ToString` | kept, same action |
| 0x7D9760 | `RecordStream_ReadUInt32Vector` | `RecordStream_ReadUInt32Vector` | kept, same action |
| 0x7D9BA0 | `VersionScreen_ReadThumbnailVersion` | `ThumbnailVersion_ReadFromFile` | kept, the draft is more exact: 0x7D9A50 starts at the first digit (class bit 0x10) and ends at white space; the judge wrote "word" |
| 0x7D9ED0 | `VersionScreen_ReadTccVersion` | `TccVersion_ReadFromFile` | kept, the draft is more exact: 0x7D9A50 starts at the first digit (class bit 0x10) and ends at white space; the judge wrote "word" |
| 0x7DA840 | `XmlStreamAdapter_ReadAttributeString` | `XmlStreamAdapter_GetAttribute` | kept, same action |
| 0x7DB650 | `XmlStreamAdapter_BeginRead` | `XmlStreamAdapter_BeginRead` | kept, same action |
| 0x7DB6E0 | `XmlStreamAdapter_NextElement` | `XmlStreamAdapter_NextElement` | kept, same action |
| 0x7DB800 | `XmlStreamAdapter_EndRead` | `XmlStreamAdapter_EndRead` | kept, same action |
| 0x7DB860 | `XmlStreamAdapter_dtor` | `XmlStreamAdapter_dtor` | kept, same action |
| 0x7DB8F0 | `XmlStreamAdapter_FindElement` | `XmlStreamAdapter_FindElement` | kept, same action |

Possible EA bugs (look only, no fix)
58. 0x7D9760 has no limit for the count and does not stop on a failed read (0x7D9791 to 0x7D97E5) [verified: listing; draft and judge found it on their own]. A damaged count can append up to 4G zeros, so memory runs out [inferred]. Only caller: the pond reader 0xB62650.
59. 0x7D9410, 0x7D9460 and 0x7D94B0 resize a string to a length from the file without a limit (calls before 0x7D943F, 0x7D948F and 0x7D94F6) [verified: listing; draft and judge found it on their own]. Effect [inferred], no trigger found.
60. 0x7DB650 keeps a reader that is left from an earlier read and ignores the new stream (0x7DB661 to 0x7DB6A1); 0x7DB800 does not free the reader [verified: listing; draft and judge found it on their own]. No caller that opens one adapter twice was seen, but the callers were not all read [inferred].
61. 0x7DB650 tests the reader error only when the state is 1 already, but there it is 0 (0x7DB6BB to 0x7DB6CF), so an error on opening still gives true [verified: listing; found by the draft, confirmed by the judge after the unsealing]. Harmless, the next call tests again [inferred].

Checks: `addlane.py` run twice, the second run changed nothing. Double names were searched by the drafter (none); no name was changed, so the search was not repeated. The csv has 271 rows.

### Part l33g3b: judged and added (2026-12-25)
Folder `l33g3b`, 9 rows, all accepted, none open. Six count for the lane; 0x7E07B0, 0x7E0910 and 0x7E0DF0 are library functions (EASTL vector and vector_map), found by the draft and the judge on their own. All 9 names kept; two rows (0x7DF1E0, 0x7F36B0) got a text correction, made in the csv only, so do not run `addlane.py` for this folder again. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 08986760.., 6ab7e726.., 47e392e8.., checked before the reading). The judge read the bodies from the blind input and the exe and hashed the answer before opening the draft or the notes; `w/` was not opened before that: `blind/out0-asread.txt` (sha256 bf37e638..). `blind/out0.txt` is the same without the last four lines (bug notes).

| Address | Accepted name | Judge's own name | Verdict |
|---|---|---|---|
| 0x7DF130 | `CollectionsManager_AddItem` | `CollectionsManager_AddItem` | kept, same action |
| 0x7DF1E0 | `CollectionsManager_GetCollectionPresets` | `CollectionsManager_GetCollectionPresets` | kept, text corrected: four lookups give a default product for a missing key |
| 0x7E07B0 | `EastlVectorMapCollection_InsertValueAt` | `EastlVectorCollectionEntry_Insert` | kept, same action; library function, not counted (draft and judge agree) |
| 0x7E0910 | `EastlVectorMapCollection_InsertWithHint` | `EastlVectorMapCollection_InsertHint` | kept, same action; library function, not counted (draft and judge agree) |
| 0x7E0980 | `CollectionsManager_CreateCollection` | `CollectionsManager_CreateCollection` | kept, same action |
| 0x7E0DF0 | `EastlVectorMapCollection_GetOrAdd` | `EastlVectorMapCollection_Subscript` | kept, same action; library function, not counted (draft and judge agree) |
| 0x7E0EA0 | `CollectionsManager_ReadCollection` | `CollectionsManager_ReadCollection` | kept, same action |
| 0x7E1AC0 | `CollectionsManager_LoadCollections` | `CollectionsManager_LoadCollections` | kept, same action |
| 0x7F36B0 | `DecisionGraphExecutionContext_GetParameterValue` | `SacsParams_GetStringValue` | kept, the draft is more exact: the constructor 0x7F5F40 stores the driver at 0 and the tags of DecisionGraphExecutionContext, and the value is a hash; the judge wrote "text". Default of the definition added to the text |

Possible EA bugs (look only, no fix)
62. 0x7E0EA0 resizes the item vector to a count from the file without a limit (0x7E0FEC to 0x7E0FF9) and does not stop the item loop on a failed read (0x7E1005 to 0x7E104B) [verified: listing; draft and judge found it on their own]. A damaged collection package can ask for up to 4G items of 0x18 bytes [effect inferred, no trigger found].
63. 0x7E0EA0 removes the collection with the same id before it reads the new one (0x7E0F10) and leaves a half read one in the map; 0x7E1AC0 does not remove it (0x7E1DC0 jumps to 0x7E1E01) and still notes the time of the file, so an older good file with the same id is skipped or already replaced [verified: listing; draft and judge found it on their own]. A damaged file could show an empty or cut collection [inferred].
64. 0x7DF1E0 asks the lookups 0xC8E8D0, 0xC8E870, 0xC8E800 and 0xC8E930 with a flag 1 that gives a default product (the first of the list, for 0xC8E800 the one with the key at 0x11ED220) when the key is missing [verified: listing; found by the judge before the unsealing]. A collection could show a wrong product in place of one that is not installed; it may be meant so [inferred].

Checks: `addlane.py` run twice, the second run changed nothing; the two text corrections came after it. Double names were searched by the drafter (none); no name was changed, so the search was not repeated. The csv has 280 rows.

### Part l33g3c: judged and added (2026-12-25)
Folder `l33g3c`, 15 rows, all accepted, none open. 14 count for the lane; 0x6EF500 is a library function. All 15 names kept; two rows (0x6EF260, 0x6EF500) got a text correction and all rows the older name in the column `conflict` (empty when it is the same), made in the csv only, so do not run `addlane.py` for this folder again. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 ddba45d7.., 46d5f83c.., 794ea75e.., checked before the reading). The judge read the blind input and the exe and hashed `blind/out0-asread.txt` (sha256 186af58d..) before opening the draft, the notes or `w/`, and had seen none of the older names. `blind/out0.txt` is the same without the last three lines.

| Address | Accepted name | Judge's own name | Older name | Verdict |
|---|---|---|---|---|
| 0x6E8F90 | `Renderer_BindShadowMapTexture` | `Renderer_BindShadowMap` | `Renderer_BindTargetToSampler` | kept, same action; the older name is too wide |
| 0x6E9090 | `Renderer_SetScenePassStates` | `Renderer_SetPassRenderStates` | `Renderer_SetOpaquePassStates` | kept, same action |
| 0x6E9390 | `Renderer_ClearForScenePass` | `Renderer_ClearFrame` | `Renderer_ClearPassTargets` | kept, same action |
| 0x6EB1E0 | `Renderer_SetSeaClipPlane` | `Renderer_SetSeaClipPlane` | `SceneManager_SetMirrorClipPlanes` | kept, draft and judge agree against the older name: a fixed height plane, no mirror plane |
| 0x6EB990 | `Renderer_CopyTargetToTexture` | `Renderer_CopyTargetToTexture` | `Renderer_CopyTargetToTexture` | kept, same action |
| 0x6EC0C0 | `Renderer_DrawShadowMap` | `Renderer_DrawShadowMap` | `Renderer_DrawShadowMap` | kept, same action |
| 0x6EE970 | `Renderer_DrawDebugOverlays` | `Renderer_DrawDebugLines` | `Renderer_DrawDebugOverlays` | kept, same action |
| 0x6EED70 | `Renderer_DrawEntryList` | `Renderer_DrawRenderList` | `Renderer_DrawMirrorAwareSetsThunk` | kept, same action |
| 0x6EF260 | `Renderer_DrawFurTargets` | `Renderer_DrawFurLayers` | `Renderer_DrawDepthTargetPass` | kept, text corrected: the depth clear runs only when byte 0x13 or 0x14 is set (0x6EF3E6, je 0x6EF404), the draft had it the other way round; the older name misses the colour targets |
| 0x6EF500 | `RenderSet_MergeSortEntries` | `EastlMergeSortBuffer_RenderSetEntry` | `RenderSet_SortRecursive` | kept; the draft is right on the order (larger keys first, 0x6EEE60), the judge wrote ascending; library function found by the judge, not counted |
| 0x6FDA70 | `SceneObject_GetDebugString` | `SceneObject_GetDebugInfo` | `SceneObj_BuildDebugInfo` | kept, same action |
| 0x6FDBE0 | `SceneObjectManager_ReadObjectHidingConfig` | `SceneObjectManager_ReloadObjectHiding` | `SceneObjMgr_ReadObjectHidingConfig` | kept, same action |
| 0x709200 | `ScreenCaptureEffects_InitOnce` | `ScreenCaptureEffects_Init` | `ScreenCaptureEffects_BindShaderParams` | kept, same action |
| 0x70E5E0 | `SpeedTreeClusterModel_CreateBillboardBuffers` | `SpeedTreeClusterModel_BuildBillboardBuffers` | `SpeedTreeClusterModel_CreateBuffers` | kept, same action |
| 0x713430 | `SpeedTreeRenderer_ReadLODConfig` | `SpeedTreeManager_LoadLodSettings` | `SpeedTree_ReadLODDistancesConfig` | kept, same action |

Possible EA bugs (look only, no fix)
65. 0x6EF260 clears depth with Z = 1000.0 when byte 0x13 or 0x14 of the pass parameters is set (0x6EF3E6 to 0x6EF3FF); 0x60F270 gives it unchanged to the device's Clear, and 0x6EA370 loads the same value [verified: listing; draft and judge found it on their own]. Direct3D 9 wants 0 to 1; the effect is unknown [inferred].
66. 0x70E5E0 cuts the tree count to 16 bits (0x70E622) and writes 16 bit indexes, 4 per tree, so above 16384 trees in one cluster they wrap [verified: listing; draft and judge found it on their own]. Whether a cluster can be that large was not checked.
67. 0x712480 ignores the answer of 0x70E5E0 (call 0x712937) and then clears the rebuild byte 0x535, so a failed build is not tried again from there [verified: listing; found by the judge before the unsealing]. No trigger found; missing far trees would be the effect [inferred].

Checks: `addlane.py` run twice, the second run changed nothing; the corrections came after it. No name was changed, so the search for double names was not repeated. The csv has 295 rows.

### Part l33g3d: judged and added (2026-12-25), the last row
Folder `l33g3d`, 1 row, accepted, none open. `prop0.txt`, `notes-sealed.txt` and `blind/in0.txt` are unchanged (sha256 eb0c4fff.., 138f0c0c.., cd5d145c.., checked before the reading). The judge read the blind input and the exe and hashed `blind/out0-asread.txt` (sha256 a326520d..) before opening the draft or the notes. Limits of the blindness: the caller and helper tools printed the names of the caller 0x718290 and of the helpers 0x7162F0, 0x716560, 0x716930 and 0x7170D0 before the hash; the draft name and the older name were not seen. The drafter had seen the older name.

| Address | Accepted name | Judge's own name | Older name | Verdict |
|---|---|---|---|---|
| 0x7172B0 | `SpeedTreeVariant_CreateBuffers` | `SpeedTreeVariant_CreateGeometryBuffers` | `SpeedTreeVariant_CreateBuffers` | kept, same action; `conflict` is empty because the older name is the same. Text: added that only the first strip of a level is used and that a level without one gets no buffer; the use of the vectors at 0xA0 for billboards is now verified. The text corrections are in the csv only, so do not run `addlane.py` for this folder again |

Possible EA bugs (look only, no fix)
68. 0x7172B0 treats a failed lock as success: when a vertex buffer (0x7173BD, 0x717AA0, 0x717D51) or index buffer (0x7174DF, 0x7176E6, 0x717C0B, 0x717EC8) cannot be locked, the fill is skipped, the buffer stays unfilled and the function returns true; every other failure returns false [verified: listing, also of 0x619E80 and 0x616BB0; draft and judge found it on their own]. Trees drawn from undefined data would be the effect [inferred]. No trigger shown.
69. 0x7172B0 tests its small buffer objects for null after the allocation and then reads their table anyway (0x717377 to 0x71737F and six more places) [verified: listing]. A crash if 0x4E3FB0 returns null, which was not shown [inferred].

Checked, no bug for the player: the six lists at 0x40 to 0x90 are only appended to, and 0x716070 and 0x7170A0 do not empty them [verified: listing]. A load after the last unload of the same object adds a second set behind the first; readers take the first, which should be the same values, so only a few bytes grow [inferred]. The read of the first leaf record at 0x717FB9 has no check of the level count, but 0x718290 guards only its own loop; no case without leaf records found [inferred]. Levels without a strip leave null in the list; the drawing code 0x710BC0 tests for that in both lists (0x711C32, 0x7117C3) [verified].

Checks: `addlane.py` run twice, the second run changed nothing; the corrections came after it. The search for double names is the one of the sealed notes (exact match, only the older name of the same row). The csv has 296 rows.

# Automatic function names for TS3W.exe 1.67: handoff after leg 2 (2026-12-24)

Branch `feature/fn-names-auto-1224`. Static only. Project copy: `game-copy/ghidra-names-a/` (copy of `ghidra-122/fix8g`). It still holds the LEG 1 names, including the wrong Mono ones: apply `work/import4.csv` before you use it.

## Files
- `tools/ghidra/NameFacts.java`: instruction facts per function (output stays local).
- `tools/ghidra/names/run.ts`: headless runner on the copy (refuses when a game runs or under 8 GB RAM free).
- `tools/ghidra/names/harvest.ts`: facts plus exe to names; `--check` tests the committed CSV.
- `tools/ghidra/names/coverage.ts`: combined count over all name lists; `--selftest` tests the classes.
- `tools/ghidra/symbols/ts3w-1.67.auto-names.csv`: 16,706 names. `ts3w-1.67.auto-conflicts.csv`: 201 places where symbols.csv has another name (it wins).

## Rerun (W = absolute path of the copy's `work` folder)
1. `node tools/ghidra/names/run.ts facts2 -noanalysis -readOnly -postScript NameFacts.java W/facts2.tsv` (about 35 s)
2. `node tools/ghidra/names/harvest.ts game-copy/bin/TS3W.exe W/facts2.tsv W/import4.csv`
3. `node tools/ghidra/names/coverage.ts W/facts2.tsv`
4. To put the names in the project: `run.ts apply4 -noanalysis -postScript ImportSymbols.java W/import4.csv`

## Combined count (47,417 functions, all lists by address)
| Class | Functions |
|---|---|
| meaningful | 10,771 (22.7%) |
| structural only | 11,909 (25.1%) |
| none | 24,737 (52.2%), of these 5,923 with a call-tree placeholder (`Parent__h12`) |

Lists: symbols.csv, routing, render, Mono (read from their lane branches until merged), mainthread.csv, automatic. A meaningful name beats a structural one of any list. `Class::vf_07` counts as meaningful because the class is known; the name does not say what the method does. Main thread names taken from a tag or string in the body count as structural.

## Error found in leg 1: all 484 corlib names were wrong
The name array ends one empty dword before the function array 0x10B5838, so every `mono_corlib_` name sat one function too far. Leg 1 marked them verified. Found through the conflict list (0xE7A590, 0xE7A410, 0xE786C0). Checked against icall names of symbols.csv, mainthread.csv and lane C: 69 of 77 agree with the shift, 2 of 77 without; the 8 others are the same methods written differently. Do not use the leg 1 CSV (8bfd232ef0) for Mono.

## Sample of 40 (seed 20261224, drawn from the leg 1 names, first 9 instructions plus references)
| Kind | Wrong or misleading |
|---|---|
| vtable-slot inferred | 2 of 4 (`ArgScript`: 7 vtables share that tag) |
| dtor inferred | 1 of 2 (`Load`: 2 vtables share the tag) |
| alloc-tag-ctor verified | 1 of 3 (`Data::ctor`: name says nothing without its owner, vtable 0x0107396C is folded) |
| mono-corlib-table | 1 of 1 (the shift above) |
| the other 18 kinds sampled | 0 of 30, 1 to 5 per kind |

5 of 40. With 1 to 5 per kind this is a hint, not a rate. The `uses_` rows were only checked for shape, not for the tag itself. No fresh sample was drawn after the rule changes; only 5 of the new inferred dtors were looked at, and three showed no doubt-free proof in the lines printed.

## Rules changed
- A class needs a one-to-one pair of tag and vtable. 121 of 671 tags sat on several vtables (`Scripting/ScriptFunctions` on 41): such a tag names a purpose, not a class.
- A leaf shared by several tags, a short one or a verb gets its owner in front (`FrameDatabase_Service`, `SceneMgrWindow_Data`).
- Several tags on one vtable that end in the same words give those words, inferred (`LightRig` with `SecondaryLightRig`): 68 vtables. The rest stays structural.
- One body under several names in a binding table is a folded stub and gets no name from it.
- A function that stores its vtable in the first 0x18 bytes and does not return `this` is a destructor, inferred. Constructors that return `this` through EAX are recognised.
- Vtables with a class went from 808 to 720 of 2,330 because of the stricter pairing.

## Conflicts
Column `status`: `same` 158 (same class or name), `slot` 31 (the known name says what the body does, the automatic one which class's table holds it), `open` 12. The 12 have NOT been read in the disassembly. Look first at 0x6946A0, 0x6AFDC0, 0x6EF780, 0xC7D8F0: the existing name says setup or debug, the evidence says constructor or destructor. `same` and `slot` are set by script from the names only; 0x4AC9C0 (`CASPartSearch_Leaf` against IndexCompressed) and 0x853820 deserve a look too.

## Not done
1. The 12 open conflicts, and a fresh sample on the new CSV with at least 10 rows for each inferred kind.
2. Classes for the 1,610 vtables without one. Ideas with numbers: (a) `NameFacts` does not record `MOV reg, EAX`, so a constructor called through a saved register is missed; add that event and track the block. (b) 0x5748A0 (RigPosePool_Alloc, 21 tagged calls) may be a further allocator. (c) Few strings of the form `Class::Method` exist (36), so strings give little.
3. zlib (symbols.csv says 1.1.3), libpng, libjpeg and others: not started.
4. Three addresses where no function could be created: 0x77FE80, 0x5934D0, 0x6CFF70.
5. `harvest.ts --check` and `coverage.ts --selftest` are not in selftest-all, and selftest-all did not run on this branch.
6. `tools/ghidra/names/run.sh` lies untracked in the worktree: the delete was refused by a hook. Remove it by hand.

## Lane A pilot, first batch (2026-12-24)
File: `docs/data/fn-names-lane-A.csv`, 60 rows (all first-batch rows of lane A, all P1). Its columns: address, name, type, grade, comment (first evidence), evidence_2, disproved_by, conflict.

Method: `tools/ghidra/BlindDecompile.java` through `names/run.ts` (2 min for 526 bodies, our names removed in memory), then short extracts, call sites from capstone, and strings. Thunk names survive the script: it renames plain functions only.

Limits of this batch:
- Long bodies were read only in part (0x759B20, 0x75C2D0, 0x7606E0, 0x5E9AA0, 0x5F0E50, 0xD5D910 and others). Names there rest on strings and callers.
- "Game table" for the registered calls is the script binding table; the second evidence is a short look at the body.
- The number of names per commit was not kept: all 60 went into one commit.
- Neither `selftest-all` nor the scoring ran.

Labels to correct (no bug seen in our code):
- `values.cpp:67` JobRng_Next (0x4FA840): a general random helper with 24 callers.
- Not a conflict: `anchors.csv` gives 0x5E2050 the label lotLighting, but `verify.cpp:97` says buildStep. The label column of `anchors.csv` can take the text of the next row; check the source line before reporting a conflict.
- `IC_EATrace_AssertImpl` (0x5BFB90): a shared `return 0` stub.
- `MessageServer_Get` (0x44C470) and `ThumbnailManager_Placeholder` (0xD5C830): no evidence found for these names.

Blind second namer (Opus, bodies only, 15 confirmed names that are not script-call entries): 14 agree in meaning, 1 agrees in part, 0 contradict, so nothing was downgraded. The part: 0x78F2B0 was read as "calls a script callback by table index"; that the indexes are world events comes from the managed enum, which the second namer did not have. It also read 0x764420 as copying a route from another one, which is what our label `route copy` says.

The CSV has 32 confirmed, 15 single, 7 unnamed, 6 structural. 10 of the 32 are script-call entries whose name comes from the exe's own table; the second namer did not see these, nor 7 other confirmed names.

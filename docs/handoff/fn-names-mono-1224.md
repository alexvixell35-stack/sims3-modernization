# Function names, lane C: Mono, its collector, allocators (leg 1, 2026-12-24)

Branch `feature/fn-names-mono-1224`. Static only, no game run. Low priority.

## Version and collector
- [verified] Closest public source is Mono 1.2.3. Of 633 assert file and line pairs in the exe, 191 fall on the right source line in 1.2.3, 189 in 1.2.3.1, 92 in 1.2.2 and 1.2.2.1, 88 in 1.2.4. The rest moved because EA added or removed lines.
- Source: https://download.mono-project.com/sources/mono/mono-1.2.3.tar.gz . Its `libgc` folder is the Boehm collector. eglib is not in that archive; it was read from github.com/mono/mono at commit `b3b5112ac2c1cb9e4a27f7c2b81c3f228de5248f` (2007-01-26) [inferred: nearest date, not matched line by line].
- [verified] Collector: Boehm, as docs/57 and docs/290 say. `libgc` strings and order match. The exact libgc version string was not read.
- The interpreter is mint. There is no JIT in the exe (docs/29), so the brief's "JIT" item is the IL transform (`transform.c`).

## Layout (useful for every later leg)
- [verified, assert paths] The Mono block runs from about `0xE44800` to `0xEBF800`: eglib `0xE450C0`, libgc `0xE48E80`-`0xE513D0`, `tramp.c` `0xE51400`, interpreter `0xE51E60`-`0xE643B0`, metadata `0xE64B50`-`0xEBBC20`, utils to `0xEBEF20`. Files are in alphabetical order inside each folder.
- [verified, assert lines] Inside one source file the functions do not follow source order once. They come in several rising sweeps (`class.c` has about five).

## Method
`tools/ghidra/mono-names/`: `Dump.java` (function bounds from Ghidra), `feat.py` (strings, constants, calls from the exe bytes), `src.py` (functions of the source), `align.py` (aligns both lists, allowing the sweeps), `emit.py` (CSV), `ver.py` (version check). Run from `game-copy/`, scripts and data in `game-copy/ghidra-names-c`, source in `game-copy/mono-src-names-c`. Needs Python with capstone and numpy.

The final run is `align.py --anchor <symbols.csv>`, where names we already had pin their function. `0xE6A030` was left free because the match disagrees.

## Result
- `tools/ghidra/symbols/ts3w-1.67.mono-names.csv`: 623 new names, 392 verified, 231 inferred. "Verified" means an automatic match on a string or assert (or calls plus a constant) with a clear lead over the next candidate. No function was read in the decompiler for this.
- 1,630 functions in the block. 783 (48%) now have a name with the ones we had. The new names cover 51.7% of the code bytes.
- 709 weaker matches were dropped, not published.
- `ts3w-1.67.mono-conflicts.csv`: 26 rows. `ts3w-1.67.symbols.csv` is unchanged.

## Error rate
- Test against names we already had, before they were used as anchors. Verified tier: 43 functions, 32 the same, 11 different. Eight of the 11 are our own descriptive label for the same function. `0xE9DF20` and `0xEA8720` are open, and `0xE59FD0` is changed by EA. So about 5 to 7% suspect.
- Inferred tier: 34 functions, 23 the same, 11 different, not all judged. Expect 10% wrong or more.
- The anchored run was not tested this way. It renamed 101 matches, dropped ones included.
- 20 random rows of the run before anchoring were looked at by their shared evidence only: 19 plausible, one doubtful (`0xE8B200`, 1,713 instructions). This is a weak check.

## Conflicts that need a look
- `0xE869F0` is `mono_get_method_from_token` (asserts and strings match). `0xE856B0`, which has that name now, is 15 instructions, probably a wrapper [inferred].
- `0xE6A030` looks like `mono_class_setup_properties`, and `0xE6EBA0` like `mono_class_setup_vtable` [inferred]. Our file calls them `mono_class_setup_vtable` and `Class_EnsureVtable`.
- `0xE6A1E0`: `mono_get_unique_iid` (asserts match).
- `0xE4E160` is `GC_init_inner`, `0xE4E4C0` is `GC_init`. `0xE4D270` is `GC_mark_some_inner`, `0xE4D460` `GC_mark_some` [inferred]. `0xE49B10` is `GC_add_to_heap`, `0xE4EEF0` `GC_win32_get_mem` [inferred].
- Probably our match is wrong: `0xE7A590`, `0xE85810`, `0xE9DF20`, `0xEA8720`.

## EA differences
Line drift = assert line in the exe minus the line in 1.2.3. A step shows where lines were added or removed.
- `interp.c`: +512 lines already at source line 549, and +3268 by line 3919. Largely rewritten. Functions there with no source match: `0xE51E60`, `0xE51E70`, `0xE520E0`, `0xE52160`, `0xE52B40`, `0xE52B50`, `0xE52B60`, `0xE52C70`, `0xE52D70`, `0xE52DD0`, `0xE52E70`, `0xE53550`, `0xE53E80`. Some are the known task state and yield functions (docs/119, docs/130). The others are candidates, not proven EA code.
- `0xE59FD0` asserts `pState->pLocalContext != 0`, a text in EA's naming style: saved task state inside the runtime-invoke function.
- `transform.c`: +442 lines between source lines 118 and 707, more steps before 2335 and 2891. That fits the added opcodes and the peephole pass of docs/130 [inferred].
- `class.c`: +105 before line 132, about +200 between 762 and 1541.
- `metadata.c`: +130 between 1683 and 2029. `marshal.c`: +190 before 5380. `loader.c`: about -200 between 869 and 1311, code removed.
- Unchanged up to the last assert seen: `image.c`, `locales.c`, `security-manager.c`, `string-icalls.c`, `mono-debug-debugger.c`. The start of `icall.c`, `marshal.c` and `reflection.c` too.

## Leg 2 (2026-12-24, stopped at the context limit)
Done:
- `Decomp.java` wrote all 1,630 functions of the block (2 failed) to `game-copy/ghidra-names-c/dec`, local only. `view.py` shows one next to its source with our names filled in. No Ghidra run is needed for the next leg.
- `ts3w-1.67.mono-read.csv`: 88 more names in libgc, 77 verified, 11 inferred. For long functions only the opening lines were read. The eight names marked "our label" are descriptions, not libgc names.
- `ts3w-1.67.mono-corrections.csv`: 13 proposed corrections to `ts3w-1.67.symbols.csv`, 9 verified, 4 inferred. That file itself is unchanged.
- Named now: 871 of 1,630 functions (53%).
- Collector version: the matching source archive carries libgc 6.6 (`version.h`). No version string was found in the exe, so 6.6 is inferred for the exe.

Error rate: **not settled**. The random sample of 40 rows was drawn (seed 1224) but not read. What was read is one group only: 22 inferred libgc rows, 22 right. They are now verified. This says nothing about the inferred rows in `metadata`, and nothing about the verified tier. "Verified" on unread rows still means the automatic rule of leg 1.
In libgc, weak matches that were dropped with a score near 0 were wrong about as often as right, so the cut-off is right.

Conflicts: 9 of the 26 addresses in the conflicts file have a proposed correction. Settled by reading: `0xE869F0`, `0xE856B0` (it is `field_from_memberref`, not a wrapper; not a row of its own in the conflicts file), `0xE6A030` (same), `0xE6EBA0`, `0xE49B10`, `0xE49FB0`, `0xE4D460`, `0xE4EB70`, `0xE4EEF0`. New: `0xE50D50` is not `GC_typed_mark_proc`; that is `0xE50A30`.
Leg 1 listed `0xE85810` as probably our mistake. It is more likely right: its callee is `field_from_memberref`.

EA changes in libgc [verified, read]: each block header has a second bit array at `+0x9C`. Marking skips objects whose bit is set there, `GC_block_empty` ignores them and the sweep sets the bit when it puts a word on the free list. So the array marks free objects. `0xE4C1E0` clears it when an object is handed out. This corrects docs/57 line 37, which calls it the mark bit; docs/290 already says "free word".

Our own code: searched `native/`, `mods/`, `tools/` for the corrected addresses. Only `0xE49FB0`, `0xE4D270`, `0xE4D460`, `0xE4EEF0` and `0xD70900` appear. The comments seen at the first four match what the functions do. `allocsites` treats `0xD70900` as the source of Boehm heap memory, which is right; only the libgc name it cites belongs to `0xE4EEF0`.

## Plan written for leg 3 (items 1, 2 and 4 to 5 partly open, see leg 3 below)
1. Read the 40 sample rows with `view.py` (`random.seed(1224)`, 20 per tier from `mono-names.csv` at commit `75a2110029`, verified tier first).
2. The remaining conflicts: `0xE4E160`, `0xE4E4C0`, `0xE51400`, `0xE51F20`, `0xE51FC0`, `0xE59FD0`, `0xE5CA90`, `0xE696A0`, `0xE696B0`, `0xE6A1E0`, `0xE78780`, `0xE7A590`, `0xE82FE0`, `0xE9DF20`, `0xEA1080`, `0xEA17D0`, `0xEA8720`. Many are only a different label for the same function.
3. Not started: the EA functions in `interp.c` (list under "EA differences") against docs/119, docs/130 and docs/293; `transform.c`.
4. Not started: the game's own allocators and the script host `0xD70000`-`0xD8A000`.
5. `emit.py` rewrites `mono-names.csv` and would undo the 22 upgrades; it does not know `mono-read.csv`.

Work data can be deleted after the last leg: `game-copy/ghidra-names-c`, `game-copy/mono-src-names-c`.

## Leg 3 (2026-12-24, stopped at the context limit)
Done:
- The EA functions of `interp.c`: 17 names in `mono-read.csv`, whole bodies read, 16 verified and 1 inferred. Thirteen of the 17 are our labels; `do_icall`, `ves_icall_get_trace`, `mono_interp_cleanup` and `get_trace_ips` are upstream functions that leg 1 missed. `0xE52B40`, `0xE52B50`, `0xE52C70`, `0xE52D70`, `0xE52DD0` keep their names, which are right.
- `0xE59FD0`: the existing name is right. It is upstream `interp_mono_runtime_invoke` rebuilt around a saved state: first run or resume, returns early when the task slept, otherwise boxes the result and frees the state.
- Wrong row found: `0xE52B90` was `ves_exec_method` (inferred). It prepares a method and runs nothing. Removed from `mono-names.csv`, named in `mono-read.csv`. Our code already uses it with the right meaning (docs/68 line 301).
- Save and load of script stacks: read from end to end; differences are in docs/293 §1.1, docs/130 §1.6 and docs/51.
- docs/57 line 37 corrected. `native/ts3native` has `+0x9C` right in `gcroots.cpp`, `memexp.cpp`, `gcroots-test.h` and `gcgen-toy-test.h`: free bits, with the mark bits at `+0x1C`. Searched for the literal `0x9C` in `native/ts3native/*.cpp` and `*.h` only.

Not done:
1. The 40-row error check. Error rate still **not settled** for both tiers; the one wrong row above was in the inferred tier.
2. `emit.py` still loses the 22 upgrades, and would put `0xE52B90` back.
3. The 17 conflicts, except `0xE59FD0` (settled: keep our name). 16 open.
4. `transform.c`, the script host and the allocators.

Tool: `game-copy/ghidra-names-c/x.py` (local): `xref <addr>..` lists callers and data references, `dis <start> <end>` disassembles. `0xE53EB0` has no decompiled file, use `dis`. The files in `dec` start at `0xE450C0`, so `0xD7xxxx`-`0xD8xxxx` also needs `dis`.

887 of 1,630 functions of the block (54%) have a name after leg 3.

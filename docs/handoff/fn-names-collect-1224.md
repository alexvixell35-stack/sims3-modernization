# Collected function names: handoff (2026-12-24)

Branch `feature/fn-names-collect-1224`, from `feature/fn-names-mono-1224` (17b354d162), which already has the lane rules, lane C and the Mono name lists.

- Added `docs/data/fn-names-lane-{D,E,F,A17,B2,C2}.csv`. Lane B was added later, see "Lane B and progress".
- `0x98FF00` (lane F) is unnamed again: the fresh blind namer gave no name.
- Older names corrected or marked `name doubtful` in `ts3w-1.67.symbols.csv` and `ts3w-1.67.mainthread.csv`. Each changed row names its lane CSV, and a renamed row keeps the earlier name in its comment.
- The corlib icall table pairs name i with function i [verified: disassembly 0xE82591-0xE825B4, exe bytes]: 613 names, 613 functions, both ended by a zero. Check: `tools/ghidra/names/corlib-table.py`.

## Corlib table names (2026-12-24)
`python tools/ghidra/names/corlib-table.py <TS3W.exe> docs/data/fn-names-corlib.csv` writes the table names our files did not have. Class of each slot: u16 first-slot array 0x10B4C68 over the 93 class names at 0x10B4D28 [verified: exe bytes, loop 0xE824DC-0xE824ED].
- 533 addresses: 402 named `registered` (tiny bodies read, the others not), 26 shared with no name (23 with several table names, 3 folded: 0xB742C0, 0xA23C40, 0xF4F560), 105 already in our files.
- Of the 105, before the step below: 87 same, 2 spelling (kept: 0xE7C250 `GetInterfaces_internal`, 0xEBA660 `Resume_internal`), 16 different.
- The 16 different ones are settled below.

## The 17 differences (2026-12-24)
All 17 bodies, their direct calls and the pointers to them were read [verified: exe bytes]. Counts are from a byte scan for direct calls and stored addresses. Each changed row keeps the earlier name in its comment.
- **Table right, old name wrong (2):** 0xEBB980 is `Interrupt_internal`, with `signal_thread_state_change` inlined at its end. 0xEB67A0 is `GetCurrentUserSid`, with the token code inlined; `GetCurrentToken` is 0xEB6450.
- **Shared address, neutral name (11):** 0x4E1330 `GetTickCount_Thunk`, 0x5BFB90 `Stub_Return0`, 0x619EF0 `Stub_Return1` (kept), 0x620D60 `Stub_ReturnFalseAl`, 0x7EAEA0 `Stub_ReturnTrueAl`, 0xC0FD60 `Nop_RetStub` (now in both files), 0xE66E10 `Shared_InterlockedIncrement`, 0xE78F60 `Shared_RegisterRunFinalize`, 0xE9DD30 `Stub_LoadDword`, 0xEA0970 `Stub_ReturnArg`, 0xEBA720 `MonoMisc_StoreDword` (kept).
- **Old name right (4):** 0xE8E6E0, 0xEAB6C0, 0xEB1020, 0xEB9F40. Mono binds these managed names straight to a C function with another name, so the table shows the managed name of the same function.
- **Hooks:** none relies on a wrong name. `satb.cpp` swaps the table entry of 0xE66E10 and 0xF4F560, not the body, so the other callers are untouched. `unseenrm.cpp` (0xC0FD60) patches one call site, `memexp.cpp` (0xC0FD60) one stored pointer. `steerro.cpp`, `avoidro.cpp`, `rtoro.cpp`, `gvhits.cpp` and `gcgate.cpp` only compare or call the constant stubs.

### Tiny bodies among the new corlib rows
98 of the 428 rows have a body of at most 6 instructions, or only a jump. 16 of them are shared rows with no name. Two were named until now, but code outside Mono uses them: 0xA23C40 (jump at 0x76FE40) and 0xF4F560 (call at 0xF4B9A6).
- Shared: 0x624F60 0x7E3EB0 0x927420 0xA23C40 0xB742C0 0xE8DC50 0xE8DC80 0xEB9AE0 0xEBA1F0 0xEBA6D0 0xEBA6E0 0xEBA6F0 0xEBA700 0xEBA710 0xEBA730 0xF4F560
- Named, no direct call or stored address found outside Mono (82): 0xE65030 0xE65040 0xE65EA0 0xE65EE0 0xE65EF0 0xE69660 0xE76930 0xE76940 0xE78400 0xE78410 0xE78420 0xE78470 0xE78480 0xE78490 0xE784A0 0xE78FD0 0xE79090 0xE79FB0 0xE7A400 0xE7A970 0xE7A980 0xE7B110 0xE7BAD0 0xE7BB20 0xE7C160 0xE7EE50 0xE7EEE0 0xE81240 0xE81250 0xE81260 0xE813D0 0xE81940 0xE81A30 0xE81F40 0xE82160 0xE87890 0xE88B30 0xE8D9B0 0xE8D9F0 0xE8DC30 0xE8DC40 0xE8DC60 0xE8DC70 0xE8DC90 0xE8DE00 0xE8DE30 0xE8DE40 0xE8DE50 0xE8DE60 0xE8DEE0 0xE8DEF0 0xE8DF00 0xE9F850 0xEA4DE0 0xEB61F0 0xEB6220 0xEB6540 0xEB66D0 0xEB66E0 0xEB66F0 0xEB6BF0 0xEB6C00 0xEB6C10 0xEB6C20 0xEB73A0 0xEB93B0 0xEB93C0 0xEB9620 0xEB9780 0xEB9790 0xEB97A0 0xEB97B0 0xEB97C0 0xEB97D0 0xEB9840 0xEB98F0 0xEB9B00 0xEB9B30 0xEB9FA0 0xEBA120 0xEBA130 0xEBA140

## Lane B and progress (2026-12-24, second leg)
**Lane B was finished, only not collected.** Its result was on `feature/fn-names-map-1224` (d42e83f480), handoff `docs/handoff/fn-names-map-1224.md` there. `docs/data/fn-names-lane-B.csv` is copied unchanged: 30 rows, exactly the `first30` rows of `targets-B.csv`, 12 confirmed, 18 unnamed. No new naming was done in this leg.

**Lane E handoff.** The untracked `docs/handoff/fn-names-lane-E.md` in the worktree `merge-third-fold-1223` is an older state, identical to the copy in `game-copy/ghidra-names-a/work/`. The file is not on this branch. Its 10 names are in `fn-names-lane-E.csv`; its other 20 addresses are unnamed there too.

**Conflicts.** Script check over the lanes A17, B, B2, C, C2, D, E, F and the corlib list: no address with two names, no name on two addresses. Two symbol file names were settled:
- `0x63F490`: `LotPlanner_GoalRooms` is now `LotPlanner_TestRoomsConnected` (lane B, blind second namer).
- `0xC678D0`: `WorldManager_LoadLots` is now `WorldManager_LoadObjectManagers`. The body has an own branch for nodes of type 2 [verified: decompiled body]; docs/38 lists type 1 = lot, 2 = object group in the same list. Not changed: other docs, `loadprof.cpp` and `stallnames.h` (display only).
- The other earlier names of the 12 lane B functions have the same meaning (lane B handoff) and stay.

**Lane A pilot is not collected.** `docs/data/fn-names-lane-A.csv` (60 rows, 47 named) is only on `feature/fn-names-auto-1224` and is older than the lane rules. Lane A17 graded 17 of its rows again: 12 keep a name, 5 lose it (0x572400, 0x5AF640, 0x5E75A0, 0x789DD0, 0x7920A0). Use A17 for these. The other 43 rows need a check against the lane rules first.

**Progress.** Total: function entries in `game-copy/ghidra-names-a/work/facts2.tsv`. Named = at least one name, no call-tree placeholder, each address once. "Verified" is the tag of the row: over 700 such rows of `symbols.csv` prove only the function entry, not the name.

| State | Named | Verified tag | Inferred or unverified | Unnamed |
|---|---|---|---|---|
| Before (master 20b72d2f94: symbols, mainthread) | 6,192 | 4,446 | 1,746 | 41,225 |
| Plus lane C's Mono lists and the corrected symbol files | 6,590 | 4,792 | 1,798 | 40,827 |
| Plus the lanes and corlib (this branch) | 7,014 | 5,223 | 1,791 | 40,403 |

All of the 47,417. Of the unnamed, 6,456 carry only a placeholder. The verified column counts `registered` names too.

| List | Rows | Confirmed | Registered | Unnamed | Had no name before |
|---|---|---|---|---|---|
| A17 | 17 | 10 | 2 | 5 | 1 |
| B | 30 | 12 | 0 | 18 | 0 |
| B2 | 30 | 15 | 0 | 15 | 2 |
| C | 29 | 15 | 0 | 14 | 3 |
| C2 | 30 | 24 | 0 | 6 | 11 |
| D | 30 | 9 | 0 | 21 | 3 |
| E | 30 | 10 | 0 | 20 | 5 |
| F | 30 | 17 | 0 | 13 | 10 |
| corlib | 428 | 0 | 402 | 26 | 399 |

"Had no name before" compares with master. The lanes keep no inferred names (lane rule 2).

**Not collected, on the lane branches:** routing (586), render (363), lots (110), resource (159) and the automatic list (16,706). Lane rule 6 asks to grade them again first. The first four would raise the named functions to 8,204.

**Next batch:** the 30 `yes` rows of `targets-F.csv`. Lane F gave the most new names of the lanes with an open second 30 (10 of 30; E 5, D 3). Two agents with 15 rows each, by the newer lane brief on `feature/fn-names-map-1224`. After that: grade the routing list again.

Checks: check-docs-code passed. Selftest-all did not run. No process of this leg is alive.

## Open
1. Settled: `0xC678D0` is `WorldManager_LoadObjectManagers`, see "Lane B and progress".
2. `0xE4EC40`: docs/120 says it runs at every collection, docs/130 line 185 says never on NT.
3. `native/ts3native/stallnames.h` is generated from `symbols.csv` and still has the earlier names (display only). Regenerate it with `tools/native-names.ts` at the next native build. Labels in native source and `tools/harness/snap-counters-report.ts` also keep the earlier names.
4. Other docs and generated data files still use the names that were only too narrow (`DoorRouting_AddDoorPortals`, `LotRouting_QuadTreeBuild`, `RoutingWorld_GoalFootprintGather`).
5. `anchors.csv` was not regenerated, so it shows the earlier names. The same holds for the generated tables with the shared stubs (`routing-indirect-sites.csv`, `mono-glue-*.csv`, `route-planlocked-callees.csv`, `apex-address-map*`).

Checks for the corlib step: check-docs-code, check-log-paths, `anchors.ts --self-check` and the script asserts passed. Selftest-all did not run. No process of this work is alive.

# Function names lane B: handoff (2026-12-24, after leg 3)

Branch `feature/fn-names-map-1224`. Map of the exe: `docs/1047-exe-subsystem-map.md`, `docs/data/subsystem-map-1224.csv` (leg 1).

## Leg 2: routing core 0x61A000-0x680000
- `tools/ghidra/symbols/ts3w-1.67.routing.csv`: 356 names (310 body read, 46 inferred). 666 of 1,134 functions have a name now (59%, was 27%); 50% of the instructions.
- "Body read" means the decompiled body, not the full disassembly. Long bodies were read up to 420 characters: 0x67C070, 0x66A760 and 0x6641B0 are marked inferred for that reason.
- Spot check of 20 random names against the disassembly: 1 wrong name (0x662C00, its pair 0x662BC0 had the same error) and 1 wrong detail (0x6316E0 returns -1 for an absent lot). All fixed.
- The decompiler drops constant return values, so the sense of a predicate can be wrong. A second check of 8 found one more: 0x669CB0 is true for an INVALID position. The other eight are settled in leg 3.
- No row overwrites `ts3w-1.67.symbols.csv` or a verified row of `ts3w-1.67.mainthread.csv`; placeholder rows of the latter for the same address are superseded. No conflicts found.

## Working files (gitignored, main checkout, `game-copy/names-b-work/`)
- `todo.txt` (the 824 addresses), `dec/` (their decompiled bodies: Ghidra is not needed again for this range).
- `b.py <max chars> <doc fact width, 0 = none> <nlo:nhi:start:count | 0xaddr ...>` prints compact bodies of functions that have no name yet, with callers and known names.
- `add.py < file` with lines `ADDR Name v|i evidence` checks duplicates and conflicts and writes the CSV.
- `spot.py ../bin/TS3W.exe` prints the disassembly of 20 random rows.

- `big.py <start> <count> <chars>` prints one head line and the first characters of the smallest unnamed bodies; `ds.py <chars> <addr ...>` prints compact disassembly; `upd.py` replaces rows (same line format as `add.py`, `=` keeps the name).

## Leg 3: routing core, second part
- 230 names added: 90 body read, 140 inferred. The CSV has 586 rows (405 body read, 181 inferred). 896 of 1,134 functions have a name (79%), 59% of the instructions.
- "Body read" in leg 3 means the whole decompiled body was printed, or the returns were checked in the disassembly. Rows with a cut body are inferred and say "start of the body read".
- Eight predicates checked: 1 wrong name (0x66D5A0 is a kind bit test, now `WorldObject_HasKindBit`), 1 wrong evidence text (0x669D40), 6 right.
- Spot check of 20 random leg 3 names against the start and end of the disassembly: 0 wrong. Before that, the disassembly check of yes/no functions corrected 0x61A240 (lock, copy, unlock) and 0x66D980 (class byte not 0).
- Names that do not settle the role: 0x67DD00, 0x67DD70.
- The path table and two ideas are in docs/1047. The range 0x806700-0x837B49 was not started.

## Next batch
238 left in the core, 51,380 instructions, all 66 or more instructions. Most called first (callers/instructions): 0x61A9B0 11/99, 0x6534A0 9/119, 0x644080 7/249, 0x621FE0 6/91, 0x6223C0 6/104, 0x64E640 6/126, 0x6774A0 6/76, 0x6267E0 5/96, 0x628220 5/77, 0x631D70 5/73, 0x634F10 5/83, 0x6438D0 5/148, 0x6649C0 5/122, 0x61EED0 4/162.
Run `python big.py 0 80 250` in the work folder. Then routing world and jobs 0x806700-0x837B49 (516 functions): new decompile dump needed (`gh.sh`), below-normal priority, about 8 GB free RAM.
No process of this lane is alive.

## First 30 by the lane rules (2026-12-24)
Result: `docs/data/fn-names-lane-B.csv`: 12 named, all on strings in the own body and confirmed by a blind second namer; 18 unnamed. No row is left unread.

- 0x83B3A0 lost its name (its string is only a buffer tag). 0x63F490 is now `LotPlanner_TestRoomsConnected`, and 0x6729D0 keeps `WaterGrid_BuildCells`.
- Of the nine unfinished bodies four got a name (0x632E40, 0x63F6E0, 0x6729D0, 0x65E0D0) and five did not. 0x65E0D0 was read in full by two blind namers, not by the lane agent; they agree on the meaning, one left "World" out.
- 0x846B70 and 0x85F5A0: the second namer offered names but was unsure of the object, so both stay unnamed.
- Docs search for the 18 unnamed functions: no game test that shows what one of them does. Only .md lines that mention a run near the address were read. Doc names are no evidence.
- Earlier names of the 12 named functions: `ts3w-1.67.routing.csv` (this lane) has none of them. `ts3w-1.67.symbols.csv` has another name for all 12; two differ in meaning and stand in the `conflict` column: 0x63F490 (`LotPlanner_GoalRooms`) and 0x6729D0 (`WaterGrid_BuildCells`). The symbol files were not changed.
- Both conflicts are settled (names changed after the blind second namer). Lesson: check the old name's doc and the direct callers before replacing an existing name.
- Still open: the other earlier names of this lane are not graded again (rule 6).

For lanes C-F:
- One agent cannot read 30 full bodies plus callees in 100k context: the 30 bodies alone are about 300 KB. Read the small ones whole, the others through a filter that drops declarations, or take 15 per agent (now in the lane brief).
- Search docs with one pattern file (`grep -iFf`), once. A `git grep` per address took over 2 minutes for 30.
- Buffer tags can mislead: 0x655880 carries `DisplayHangingFootprints` and displays nothing.
- A check of the constants in the 30 bodies against FNV32 (lower case) of the exe's strings gave 0 hits; the check itself was not tested on a known hash.
- `run.ts` needs `C:/` paths; it took a few minutes and wrote 403 files for 30 targets with 4 callers each.

Work files (local): `game-copy/ghidra-names-a/work/lane-B/`, `lane-B.txt`, `mkB.py` (writes the CSV), `fnvB.py`. No process of this lane is alive.

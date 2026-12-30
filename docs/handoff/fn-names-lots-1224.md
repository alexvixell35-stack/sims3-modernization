# Function names lane E, lots / LOD / save 0xAAB320-0xB08938: handoff (2026-12-24, leg 1)

Branch `feature/fn-names-lots-1224`, from `feature/fn-names-map-1224`. Static only.

## State
- `tools/ghidra/symbols/ts3w-1.67.lots.csv`: 110 names (65 body read, 45 inferred). The target was 300: the leg stopped on context, not on hard functions.
- The range has 1,486 functions in lane A's project (1,428 before its new functions). 75 had a name; 185 have one now (12%).
- "Body read" means the decompiled body, not the full disassembly.
- Read so far: bodies up to 110 bytes in 0xAAB320-0xAB84D0. Functions passed over there are still open.
- Checks against the disassembly: 1 of 20 random names was wrong in detail (0xAAC680). A second look at doubtful names found 4 more wrong: 0xAACBD0 adds a listener (was "remove"), 0xAAC380 copies out (was "assign"), 0xAB2330 applies and 0xAB2360 adds a reference (were "add" and "release"). All fixed; the other rows had no second check.
- No row overwrites `ts3w-1.67.symbols.csv` or a verified row of `ts3w-1.67.mainthread.csv`. No conflicts found.
- World state 0xC9 / 0xCA / 0xCC (world +0x154) is not decoded, so 0xAB17D0 and 0xAB17F0 carry the numbers in their names.

## Working files (gitignored, main checkout, `game-copy/ghidra-names-e/work/`)
- `dec/`: decompiled bodies of 1,485 functions. Ghidra is not needed again for this range.
- `python b.py <max chars> <doc width> r:LO:HI[:max bytes]` or `nlo:nhi:start:count` (most called first) or addresses: compact bodies without a name.
- `python asmv.py <max chars> <addr...>`: compact disassembly. `python spot.py`: 20 random rows.
- `python add.py < file`, lines `ADDR Name v|i evidence`; `=ADDR` replaces an own row (`=` as name keeps it). `python cnt.py`: counts and the most-called open functions.
- `facts.out`: 82 documented functions without a name, with the doc line. Cheapest next names.

## Next batch
1. `facts.out` (names from the docs, body check each).
2. Most called (callers, bytes): 0xAD94A0 (145, 455), 0xAFD430 (88, 146), 0xAF7E90 (83, 14), 0xAF7FF0 (83, 4), 0xAEF830 (77, 93), 0xAFD560 (73, 110), 0xAF9770 (68, 141), 0xB01770 (68, 20), 0xAF7FC0 (63, 42), 0xAD75A0 (62, 80), 0xAD8670 (60, 143), 0xAD06B0 (56, 177), 0xAD3F40 (54, 108), 0xADD630 (50, 106).
3. `python b.py 270 0 r:AB9000:B08938:110`, in slices of about 50. The slice read in this leg cost about 25k tokens; read list add / find / release code in the disassembly before naming it.

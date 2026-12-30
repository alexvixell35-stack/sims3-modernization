# Resource names by call chain: first batch (2026-12-24)

Branch `feature/fn-names-chain-resource-1224`, from c4ecd9fd09, worktree `.claude/worktrees/fn-names-regrade-routing1-1224`. Result: `docs/data/fn-names-chain-resource.csv`, a separate file because lane rule 2 in `fn-names-anchors-1224.md` does not allow a name by role.

Column `evidence`:
- `string`: own string plus body, grade `confirmed` (lane rule 1);
- `chain`: role in a class whose constructor or neighbours are proven, body agrees;
- `behaviour`: disassembly shows the action, fields and callees included. The name is ours, not EA's.

All rows went to a blind second namer. The `string` and `chain` rows were read as decompiled code, `behaviour` rows in the disassembly. The first namer was not blind: docs/39 and docs/364 were read first. The second namer for the first 38 rows got the class tables and the meaning of the hole table, so 0x4A6EB0 is weaker as a blind result; it is settled in the disassembly.

## Findings
- 0x4A6EB0: end of the used space of the package file, not the size on disk (docs/364 section 2).
- The "global locks" in docs/39 are timeout constants. Each package has its own locks; the manager has four (docs/39, top).
- The plain load, manager slot 0x18, never uses the resource cache; slot 0x0C does (docs/39, top).

## Leg 2: stutter lead (docs/1058)
Both claims about the two load slots hold in the disassembly. Nine callers found, a lower bound. Measurement designed, not built. No names were added in this leg: the context went to the lead.

## Next
Scope from Rodney (2026-12-24): name only functions that our hooks, patches or open lanes touch, call or depend on, or that the stutter lead needs.

1. Stutter lead: who calls `0x5ADBF0` (CAS compositor pass) and vtable slots `0x1088F08` / `0x1088F18` (thumbnails), how often and on which thread. Then the 55 getter calls that were not followed (`miss.py` lists them).
2. Name what the lead and our hooks use, if still unnamed: `0x4B0810`, `0x4B05F0` (body read, second namer missing), `0x736610`, `0x7366B0`, `0x5BC1F0`, `0x4A8380`, `0x7324E0`. Read the disassembly; the second namer gets bodies only.
3. Check which of the skipped functions below our native code uses (`docs/data` hook lists, `tools/hook-sites.ts`). Only those come back in scope.
4. docs/549 section 4 has names from a GPL source: do not use them.

Skipped by that scope, bodies decompiled but not read, and not checked against our hooks:
- async loader: 0x7274D0, 0x7282F0, 0x7293E0, 0x7297E0, 0x727C50, 0x727D20, 0x728500, 0x728810, 0x728C30, 0x728DB0, 0x729060, 0x729CD0, 0x729E10, 0x7294F0, 0x72A020, 0x72A150;
- index slots: 0x4AA0D0, 0x4AA140, 0x4AA470, 0x4AAFD0, 0x4AB5A0, 0x4AC9C0, 0x4ACBB0, 0x4ACF10, 0x4AD020;
- RefPack 0x4EB2F0, 0x4EB3B0, 0x4EC010 (`decompress.cpp` patches the call in 0x4EC010, so these are in scope); file stream 0x4DB4C0, 0x4DB850; package access 0x734550, 0x734710, 0x7347C0, 0x735320, 0x7355A0;
- 0x732A00: the decompiled text misses a branch, read the disassembly first;
- the unnamed rows of `fn-names-regrade-resource.csv`.

Read but left unnamed: 0x4A6A00, 0x4A6C80, 0x4A6E90, 0x4A7B80, 0x4A7D80, 0x4A8D20, 0x4AFDA0, 0x4B00C0, 0x4B0130, 0x4B0810, 0x4B18A0, 0x4B1CD0, 0x4B1D50, 0x4B2770, 0x731EA0, 0x731F30, 0x731FC0, 0x732A00.

Work files (local): `game-copy/ghidra-names-rt1/work/cr/`: `sh.py <max chars> <addr ...>` prints bodies, `pe.py` has the disassembly helpers, `names.py` + `write.py` write the CSV, `callers3.py` follows the manager pointer to its slot calls, `ctx.py <call>` shows the code before a call. Selftest-all did not run. No process of this lane is alive.

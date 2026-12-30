# Routing names, grading again, first half: stopped (2026-12-24)

Stopped before row 1 on a change of scope: 0 of 293 rows graded, no CSV written. Next row: the first.

- The list `tools/ghidra/symbols/ts3w-1.67.routing.csv` (branch `feature/fn-names-map-1224`) has 586 rows, all with a different address. First half: 0x61A220-0x62D610; second half starts at 0x62D670.
- None of the 293 addresses is in a collected lane file.
- 40 of the 293 bodies hold an own string, most of them only the EASTL allocator tag; no constant matches the FNV32 hash of a string of the exe [verified: exe bytes]. By the lane rules the other 253 can only get a name from a game test or the native-call table.
- Local work files: `game-copy/ghidra-names-a/work/rt1/` (`scan.json` = strings and direct callers per function, `dec/` = blind bodies, `names left 0`, 413 of 414 functions decompiled).

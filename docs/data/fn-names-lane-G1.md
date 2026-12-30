# Function names, lane G1 (2026-12-24)

First 15 of the 30 `yes` rows of `tools/ghidra/names/targets-F.csv`. Rules: `docs/handoff/fn-names-anchors-1224.md`, "Lane rules".

- Result: 0 confirmed, 0 inferred names, 15 unnamed. Rows: `fn-names-lane-G1.csv`.
- All 15 bodies were read in full, blind [verified: decompiled body]. None holds an own string; the code bytes were scanned too, and the scan finds the strings of two lane F functions [verified: exe bytes].
- No name candidate, so no second namer ran.
- After the first commit the docs, `native/`, `mods/`, `tools/` and `docs/data/native-call-names.csv` were searched by address: no row in the native-call table. The hits were read as extracts. No extract shows a game test that proves an action well enough for a name.
- Nearest to a name by a game test, not graded: `0x007324E0` (find counters, docs/190 section 5.5), `0x00731D00` and `0x00731D40` (reference counters, docs/191). These tests were built on the static reading.

## Earlier names
Nine of the 15 have a row in `ts3w-1.67.symbols.csv` or `ts3w-1.67.mainthread.csv`, two of them placeholders. The symbol files were not changed.

- `0x00409010` `ThumbnailManager_RenderSim__h2`: wrong placeholder. It measures a zero-terminated 16-bit text and assigns it to a wide string [verified: disassembly].
- `0x00728760` `AsyncLoader_RequestResource__h5`: wrong placeholder. It cancels a pending request or releases a finished one [verified: decompiled body].
- `0x004B2EC0` `ResourceMan_SetDatabasePriority`: states the intent only. The new priority is compared but not stored, and the pair put back is the next one in the list [verified: decompiled body; docs/549 found the same].
- `0x007377F0` `ResourceSystemService_Update`: the name fits, its comment does not. The manager is at `+0x18`; `+0x14` is the argument [verified: disassembly 0x7377F0-0x7377F7].
- The other five fit the bodies: `0x004B0070`, `0x004B2D00`, `0x007294F0`, `0x007324E0`, `0x00731D40`.

## State
Done: all 15 rows. Work files (local): `game-copy/ghidra-names-g1/`, with its own Ghidra project copy; it can be deleted. The blind dump reports 4 "names left", all the member `s` of a Windows `LARGE_INTEGER`. No process of this lane is alive.

# Lane G2: last 15 of the second 30 of lane F (2026-12-24)

Result: `fn-names-lane-G2.csv`, 15 functions, 0 confirmed, 0 inferred names, 15 unnamed. The comments say what each body does, from its structure only.

- **Why no name:** none of the 15 bodies has a string of its own or a 32-bit constant that is the FNV32 hash of a text in the exe [verified: scan of the code bytes, not only the decompiled text]. The hash scan finds known class names elsewhere in the exe, so it works. Lane rules 1 and 2 then give no name. No second namer was needed.
- **Strings one call away:** `0x402160` (string in the called `0x402100`: `Services/rw/core/filesystem/Manager/Allocate`) and `0x405460` (string in the caller `0x4056A0`: `Services/ArgScript/`). Rule 2 does not accept these.
- **After the blind commit:** docs, symbol files and `native-call-names.csv` were searched once by address. No row in the native-call table, no game test that shows what one of them does.
- **Earlier names:** two real ones on this branch, `Accessor_GetField1C` (`0x72C920`) and `Resource_SetCacheSize` (`0x731CC0`). Both fit the body. Eight others are call-tree placeholders (`..__h<n>`), and `0x9B1440`, `0x4B0B90`, `0x4B1F50`, `0x401AC0`, `0x405460` had nothing. Names on `feature/fn-names-resource-1224` for four of them also fit; see the column `conflict`. No earlier real name is wrong.
- **`0x72C920`** is shared code: 41 stored pointers. A name of one class would be wrong.

**Tool problem:** `tools/ghidra/BlindDecompile.java` stops with a StackOverflowError when a body has a long text between two quotes. Its string pattern `(?:[^"\\]|\\.)*` recurses once per character. A local copy with `[^"\\]*+(?:\\.[^"\\]*+)*+` worked: 89 of 92 functions written, `names left 1`, a false hit (`.s` of `LARGE_INTEGER`). The script in the repo is not changed.

Work files (local): `game-copy/ghidra-names-g2/` with its own project copy. It can be deleted. No process of this lane is alive.

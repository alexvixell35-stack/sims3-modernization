# 2097. A .Sims3Pack that was cut off counts as a good one

Status: `[PackFiles]` (`packfiles.cpp`), on by default. EA-085, EA-082 and EA-029 of issue #2099. Steam 1.67 only. Passed in game (2026-12-27).

## 1. What is wrong

Writing: "Share" in Edit Town (`EditTownModel.ExportAndShareInWorldHousehold`), for a Sim, a household or a lot, ends in `Sims3PackFile_Write` (`0x9C80D0`). It writes a header, the list of the contents and
then the contents themselves. [disassembly]

| step | code | on a failed write |
|---|---|---|
| header and list | `0x9C8140` to `0x9C822E` | nobody looks |
| contents | `Stream_CopyInBlocks` `0x9C5960`, write at `0x9C59B4` | drops the answer, always says yes |
| the end | `0x9C8319` | looks only at the answer of the contents |

So with a full disk the game says that the Sim is shared, and the file is cut off. EA has the path for a failure: `0x9C831E` deletes the file,
the answer is no, and the game shows its message that sharing failed. It is only never taken. A read that gives nothing while bytes are left
repeats for ever in the same loop, so the game hangs.

Reading: `Sims3PackFile_CopyEntryData` (`0x9C6630`) takes every read that is not 0 bytes for a full block of 4096. The end of a file that was
cut off, for example by a broken download, is filled with what was in the buffer before, and an error (-1) counts as a full block too.

## 2. The fix

- `0x9C5960` is replaced by the same loop, which stops with "no" at the first write or read that fails.
- `0x9C8314`, the call that closes the new file: before that, the stream is asked for its error (`+0x224`, set at `0x4DB8D3`, kept until the
  file is opened again). It covers the header and the list. An error makes the answer "no".
- `0x9C670E` (4 bytes): `test eax, eax; je` becomes `cmp eax, esi; jne`, so a read that gave less than asked is a failure.

All three places are checked first; if one differs, nothing is written. For whole files nothing changes. The new file has the same bytes.

The copy has two more callers. `0x9C59E0` passes the answer on to `Sims3PackFile_Write`. `0x9C9DAC` (a resource of an installed file goes into a
file of its own) does not look at it, as before. An error in only
that small file gives a pack in which this one entry is empty (seen once in a test, an entry of about 96 KB).

Log: `pack files:`. `Enabled=2` installs it switched off: it then only logs a broken file, and the short read stays a failure.

`selftest` (`packfiles-test.h`): the patched places with streams that fail as told. Several blocks, short reads that go on, the second write
fails, a read that gives nothing, an error in the header only, and the four bytes at `0x9C670E` with a short and a failed read.

## 3. In game

Bridgeport baseline save, the active household is shared through EA's Edit Town model. For the failing runs the file of the pack gets a handle
that may not write, so Windows refuses the writes (error 5). No core mod package was needed for this: the code is native.

| | the game says | file |
|---|---|---|
| no failure, fix on | shared | whole, 1,648,666 bytes |
| write fails, fix off | **shared** | **99,089 bytes, cut off** |
| write fails, fix on | not shared, EA's message | deleted |

Log with the fix: `pack files: the .Sims3Pack is not complete (Windows error 5): deleted, the game says so`. A share after the cut off one
was whole again. The refused short read (EA-029) is covered by the selftest only.

# 2294. A package whose compaction fails loses its records

Status: `[PackageCompact]` (`packcompact.cpp`), on by default. EA-119 of issue #2099. Steam 1.67 only. Tested in game with
the switch off and on (section 4).

## 1. What is wrong

`0x4A9B70` writes a changed package (`DatabasePackedFile`, vtable `0xFB2600`, slot `+0x24`). When more than 15% of the file is free space
(`0x4A6F10`, limit at `+0x340`) and bit 0 of `+0x33C` is on, it first calls `0x4A9B20` / `0x4A9150`. That copies all records to a
`TempDBPF_` file, closes the package, moves the old file away, moves the new one to its name and opens it again. Three faults: [disassembly]

- **The source loses its index.** `0x4AE510` copies one record and is told with its last argument whether to delete it from the source. The
  slow path (`0x4AE6A6`) does so when the flag is set, the quick path for two package files (`0x4AE5AD`) when it is not set. The only caller
  passes 0. After the copy the source has no records, and the next write stores that in the old file.
- **A bad copy counts as good.** `0x4AE6E0` gives the number of records it copied; `0x4A9304` only tests for -1, which never comes. The
  commit of the new file (`0x4A8500`) always says yes (the same fault as in docs/2095). So a file with missing records, or without an index,
  takes the place of the old one.
- **The package stays closed** when the files cannot be swapped. If the old file cannot be moved back either, both copies are deleted.

What is left, from the emulator: the real code of the functions above with a model of the files and the index, a package of 6 records.

| fault | EA's code: records in the file | with the fix |
|---|---|---|
| none | 6 | 6 |
| one record cannot be read | 5 | 6 |
| the disk is full after 3 records | 3 | 6 |
| the index of the new file cannot be written | 0 | 6 |
| another program has the file open, it cannot be moved | 0, package closed | 6, package open |
| the new file cannot be moved to its place | 0, package closed | 6, package open |
| the same, and the old file cannot be moved back | no file | the old file is kept in the temp folder |

## 2. Who uses it

Bit 0 is on from the constructor (`0x4A8F70`, `+0x33C` = `0x13`), so every package opened for writing can get here. 59 functions make one.
By their names [inferred], among them: the world and lot parts of a save (`0xAAD2A0`, `0xAB14B0`, `0xACBF50`, `0xC6CC40`), collections
(`0x7DED80`), the merged Downloads package (`0x987170`; `0x9859D0` calls `0x4A9B20` itself after it removed content), exported Sims
(`0x9C95C0`, the same) and design presets (`0xB31E00`, `0xB33960`). The CAS part cache (`0x5AE170`), the compositor cache (`0x5BC6D0`) and
the thumbnails (`0xD4C9F0`) turn bit 0 off.

## 3. The fix

| site | change |
|---|---|
| `0x4AE5B2` | `jne` to `je`: the source keeps its records |
| `0x4A9304` (36 bytes) | the copy is good only when it has as many records as the source (index slot 3), the file stream kept no error (`+0x258`) and the index was written (`+0x2D8` off) |
| `0x4A93C5` (6 bytes) | a package that is closed after a failed swap is opened again, as EA does after a good one |

Slot 5 of the index, which `0x4A9150` asks before the copy, is the sum of the record sizes (for one hole of that size), not their number.
Records deleted before are not in the index; a record that is still open stops the compaction earlier (`+0x2FC`). So the two numbers
differ only when a record was not copied. Such a package is not tried again until it is opened anew, and only keeps its free space.

The source is now closed with its full index, so a good compaction writes that index once more to the old file before it is moved away.
All three sites are compared first; if one has other code, none is changed. Log: `package compact:`.

`selftest` (`packcompact-test.h`): the patch and both stubs with stand-in packages and real files. The quick copy path itself is EA's code
and was only run in the emulator.

## 4. Test in the game

Steam 1.67, Bridgeport save. Two small collections of our own (`Collections\User`, one record each, with free space in the file) were changed
in the running game. A script held one of them open for reading without permission to delete, as a backup program does. Then the game was
quit the normal way, which writes the collections.

| `[PackageCompact]` | held collection | free collection |
|---|---|---|
| off | **0 records**, 100 bytes: the collection is gone | 1 record, 347 bytes |
| on | 1 record, 1,050 bytes, not compacted | 1 record, 347 bytes |

With the fix on, the log said that the file was in use and the package was opened again. Not tested in the game: a full disk, a record that
cannot be read.

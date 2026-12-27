# 2095. A save that could not be written replaces the good one

Status: `[SaveCommit]` (`savecommit.cpp`), on by default. EA-176 of issue #2099. Steam 1.67 only. Tested in game.

## 1. What is wrong

`LoadSaveManager_Save` (`0xAB1030`) writes a save in these steps (docs/15, phase 7): the world goes into the working copy `CurrentGame.sims3`
(`0xAAC110`), the package is committed (`0xAB12C1`), the old save becomes `<name>.sims3.backup` (`0xAB134E`), and the working copy takes its
place (`0xAB1363`). The commit is slot 7 of the package's vtable `0xFB2600`, `0x4A8500`. It stores the records that are still open and then the
index, without which nothing in the file can be found. The answer of every step is dropped: [disassembly]

| step | code | on a failed write |
|---|---|---|
| one record | `0x4A8910`, called at `0x4A8EAE` | takes the record out of the index and answers no |
| all open records | `0x4A7910` | does not look at the answers, always says yes |
| the index | `0x4A9B70`, called at `0x4A8528` | answers no, nobody looks |
| the commit | `0x4A8500`, called at `0xAB12C1` | the caller looks only at the result of the step before |

So when Windows refuses a write (the disk is full, another program blocks the file), the save goes on: the good save becomes the backup, the
broken file takes its place, and the game says that it is saved. The next save with the same name makes the broken file the backup as well, and
then nothing good is left.

EA has a path for a save that failed: error codes 9 to 13 of `eLoadSaveErrorCode`, the message with the number, the working copy renamed to
`<name>.sims3.bad`. The old save is not touched there. A failed commit only never gets to it.

## 2. The fix

At `0xAB12C1` (9 bytes, checked first) the commit runs as before. Then two things are read:

- the file stream inside the package (`package+0x34`): it keeps the error of a failed `WriteFile` (`+0x224`, set at `0x4DB8D3`) until the file is
  opened again, so an error of any record of this save is still there;
- the mark "index not written" of the package (`+0x2D8`), which stays on when the index could not be built, for example without memory.

If one of them says that the file is not complete, the result is 12 (`kWorldFileSaveFailure`), and the game takes its own path for a failed
save. An error from an earlier step stays that error. A save that works does the same as before. Nothing in the save changes.

The sites of `[SaveWrite]` and of Apex Radiance's save preparation (`0xAB12AF`, docs/148) are next to it and are not touched.

Log: `save commit:`. `Enabled=2` installs it switched off: it then only logs a broken save.

`selftest` (`savecommit-test.h`): the patched code with a real file. A good save, a write that Windows refuses, an index that could not be built,
an error from before, and the refused write with the switch off, where the empty file counts as saved.

Not covered: the copy of the finished file (`0xAB1363`) deletes the old save before it copies. EA checks that copy and reports error 16, and the
backup made just before is good. The small packages beside the world file (travel, export) are written elsewhere.

## 3. In game

Bridgeport, 2026-12-27 (`savecommit` test mode: the last write of the package gets Windows error 5). For each name a good save first, then one whose
last write fails. Afterwards every file was checked: does it have an index that lies inside the file?

| | switch off | switch on |
|---|---|---|
| what the game reports | saved | result 12 |
| the save | broken: no index, 0 entries of 5572 | the good one, 5573 entries |
| `.backup` | the good one | the good one before |
| `.bad` | none | the broken file |

A save under a new name right after the failed one is whole, and the log line `save commit: the save file is not complete` came for the two failed saves
only. The test saves through a script, which shows no message box; the box for error 12 was not seen.

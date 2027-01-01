# 2295. A save that fails half way damages the old one

Status: `[SaveReplace]` (`savereplace.cpp`), on by default. Steam 1.67 only. Tested in game (section 3). Builds on
`[SaveCommit]` (docs/2095), which makes a failed write visible.

## 1. What is wrong

Three faults in the save code around `LoadSaveManager_Save` (`0xAB1030`): [disassembly]

- **The old save is deleted before the new one is there.** `0xAAFC50` deletes the target folder (10 tries, 500 ms apart) and copies file by
  file. It makes the backup (`0xAB101C` in `0xAB0F80`) and puts the new save in place (`0xAB0F5D` in `0xAB0E80`). The delete does not stop at
  a file that is in use: all others are gone then. The game says "error 16". On the next try the only test of the old save is whether
  `<world>.nhd` is in it (`0xAB1332`), so the damaged folder can replace the good `.backup`. Without that file, as at the first save in a new
  world, there is no backup step at all.
- **The save before a trip writes over the home world.** It opens `CurrentGame.sims3\<world>.nhd` empty (`0xAB1293`) and writes it. On an
  error the trip goes on, and the next saves take the broken file into the save and then into `.backup`.
- **The mark "save folder is bad" stays.** When `CurrentGame.sims3` cannot be emptied at the main menu, `0xAAF450` sets `+0x1D`. Every load,
  new game and save is refused then. A later clean-up that works does not clear the mark.

## 2. The fix

**Replacing.** The working copy is copied to `<name>.sims3.new`. When it is whole: `.backup` to `.old`, the save to `.backup`, `.new` to the
save, `.old` deleted. What is on the disk when a step fails (the game reports error 16 each time and makes its `.bad` copy):

| step that fails | EA: save / `.backup` | with the fix: save / `.backup` |
|---|---|---|
| delete of `.backup` (a file is held) | good / half deleted | good / good |
| copy to `.backup` (disk full) | good / partial | no such step |
| delete of the old save (a file is held) | half deleted / good, after a second try half deleted too | good / good |
| copy of the new save | partial / good, after a second try partial too | good / good |
| rename of the new save | no such step | good / good (renamed back) |
| the same, and the way back fails too | no such step | none / the old save; the new one is whole as `.new`, the older one as `.old` |
| delete of `.old` | no such step | new / old; the next save deletes `.old` |
| the process ends between two renames | partial / good | worst case: none / old save, and the new one whole as `.new` |

- Windows does not rename a folder in which a file is open, also when the other program allows deleting (cloud sync), where EA's way works.
  Its files are then moved one by one; if one cannot be moved, all go back.
- EA needs room for one save less, as it deletes first. When the room is too small and would be enough without `.backup`, `.backup` is
  deleted before the copy, as EA does. The save itself stays whole.
- The backup step (`0xAB1342`) runs for every old save and only notes that `.backup` may be replaced. When it did not run, because another
  hook at `0xAB134E` keeps `.backup`, or when the old save has no world file, `.backup` stays and the old save is deleted last.
- A save from before saves were folders, the `.bad` copy, and names too long for the new endings go EA's way.
- `[SaveWrite]` starts no worker for the backup: nothing is copied for it. One copy of the whole save less per save. Since the worker ran
  beside the writing of the world, the time the player waits gets shorter only by what the game waited for it. The log has the time of both
  steps: `save replace: <name>: copied in N ms, names changed in N ms`. `[SaveFlush]` works as before.

**Trip.** Before the open (`0xAB1281`) the old file is moved to `CurrentGame.sims3.old`, beside the folder, so no save can copy it. After the
save (`0xAB1319`) it is deleted on result 0 and put back on any other. The home world is then the one of the last save; the trip goes on as
before. Without room for both files, or when the file is in use, it is written over as before, with a log line.

**Mark.** `0xAAF49C` clears `+0x1D` with `+0x1C`.

All six sites are compared first; if one has other code, none is changed.

## 3. Test

`selftest` (`savereplace-test.h`): the hooks and both stubs on real folders. Every row of the table but the full disk, with forced failures
and with files that are held; the same save again after each; the travel save with result 0, 12 and 15.

**In game**, switch off and on, the same save of Bridgeport, saved under a name of its own. A script held one file of the old save open without
permission to delete, as a backup program or a virus scanner does, while the game saved:

| what happened | off: save / `.backup` | on: save / `.backup` |
|---|---|---|
| two normal saves | 5 files / 5 files | 5 files / 5 files |
| a small file was held | **1 file, 0 KB, no world file** / 5 files | 5 files / 5 files |
| released, saved again | 5 / 5 | 5 / 5 |
| the world file was held | 1 file of 5 / 5 files | 5 files / 5 files |
| the same again | **1 file of 5 / 1 file of 5** | 5 files / 5 files |
| released, saved again | 5 files / 1 file | 5 files / 5 files |
| forced failures 1 to 4 | | 5 files / 5 files each time, the same as before |

After each failed save with the fix the two folders had the same content as before it, by checksum. The next normal save worked each time.
A trip to France and back with the switch on also went well: no Sim of the town was lost, no warning in the log, no file left over. A trip
save that fails was not tried in the game.

For the game: `ts3native_savereplace.fail` (1 copy, 2 to 4 the renames, + 8 the way back) fails one save.

## 4. Not covered

- A read-only file in `CurrentGame.sims3` (from a read-only save) still cannot be deleted, so the mark comes again at every start.
- The mark is cleared at the next return to the main menu, not by a second try at the load itself.
- After a process that ended between two renames the player has to take `.new` or `.backup` by hand.

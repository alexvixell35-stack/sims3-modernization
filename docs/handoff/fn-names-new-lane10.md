# Function names, lane 10: handoff (2026-12-24)

Branch `feature/fn-names-lane10-1224`, worktree `fn-names-lane10-1224`. The base is `feature/fn-names-lenovo-1224` plus the merged names of lanes 1 to 4 (a85264783e), so listings show those names and `addlane.py` refuses doubles. Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 60 rows with `lane` 10 in `docs/data/fn-lanes-new.csv`. Names go only to `docs/data/fn-names-new-lane10.csv`.
Main areas [inferred, from callers and strings]: lot placement, save rename and world install, downloaded content manifest, routing objects per level, wall renderer teardown, floor cutouts, scene culling, textures.
Left open by lane 3 and now here: 0xAA3340. First impressions stand under "Next" in `docs/handoff/fn-names-new-lane3.md`; they are [inferred], and the blind reader must not see them.

## State
| Group | `group` values in the list | Functions | State |
|---|---|---|---|
| 10-1 | 1 to 7 | 20 | done, 20 names |
| 10-2 | 8 to 19 | 20 | done, 20 names |
| 10-3 | 20 to 33 | 20 | done, 20 names |

Close a group (judged, added, committed) before you start the next one. Rows with the same `group` value call each other, lie close together or share a caller or table: read them together.

Lane complete: 60 of 60 functions have a row, no group and no function is left. Ready to merge. Still to do in the merge: `run25.sh`, `count.py`, the rows in docs/51 and the line in `docs/index.md` (see "Do not run").

These files are only in `game-copy/names2` of this worktree, git does not have them. `l10g3/old-before10-2.csv` has the 20 rows of 10-1; the 20 rows of 10-2 were added without changing them. `l10g3/old-before10-3.csv` has those 40 rows; the 20 rows of 10-3 were added without changing them either.
Keep the comment format of lanes 1 to 4 (`addlane.py`). `addlane10.py` and `l10g1/text.txt` are unused leftovers.
Reading budget: 10-1 cost about 60k tokens, mostly long callers. Cut callers and callees at 400 characters.

### Group 10-3
- The blind reader agreed on the action of all 20; no name changed. Its names were general where only callers, strings or vtables show the owner. Low confidence: 0x79B840 (the hash body was not in its text; 0x7CFE70 is the string hash, read again) and 0xB49500 (it called the edge an id; the edge comes from the callers).
- Text corrected after the blind read (frozen copy: `l10g3/prop0-frozen.txt`, which matches `prop0.sha`): 0xEBA5B0 takes no real lock, 0x799D10 tests bits 1 to 14 of the counter, 0x9937F0 also accepts MinReqVersion without a version, 0x747060 returns true when the start fails.
- Weak spots that stay: the owner words package (0x79BB90), material (0x79B190), stamp (0x799D10) and roof (0xBF4F40) are [inferred]; the second graph of 0xB49500 and slot 0x7C in 0x6E40B0 are not read; 0xEBA5B0 has its name from the behaviour and from the exception text of its caller 0xEBA660. In 0xBF4F40 the constant 0xF988F0 is -0.0, not 1.0: the cross products are normal.
- Use: load 0xC632C0, 0x79BB90, 0x9931F0, 0x9937F0, 0x76D500; stutter 0x799D10, 0x79B190, 0x79B840, 0x6E40B0, 0xA72850, 0xA72920, 0xC63230, 0x747060; placement and walls 0xB05530, 0xB49500, 0xBF4F40; hang 0xEBA5B0; memory 0xC94AF0; collections 0x7DFCA0, 0x7E0C20.
- Possible EA bugs (not chased):
  - 0x747060 [verified: disassembly, confirmed by the blind read and 0x40B700 read again]: 0x745C80 returns null when the registry key htmlfile open command cannot be opened or its default value cannot be read, and 0x40B700 reads through that pointer without a test. Effect [inferred]: the game crashes when it opens a web page on a PC without that key. The flag that skips this path is the Mac flag (0x2A8, read by DeviceConfig_IsMac 0x740E80), so Windows always takes it.
  - 0x747060 [verified: disassembly, confirmed by the blind read]: returns true when CreateProcessW fails (the ShellExecuteW result is dropped too), does not fill in a %1 in the command, and after a good start waits up to 5000 ms on the calling thread. Effect [inferred]: the link does nothing without a message, or a freeze of up to 5 seconds.
  - 0x747060 [verified: disassembly, new from the blind read]: starts the browser with inherit handles set. Effect [inferred]: the browser can keep inheritable handles of the game open after the game closes; whether the game has such handles is not known.
  - 0x7E0C20 [verified: disassembly, confirmed by the blind read]: the result of the file delete (0x4DBBD0) is dropped after the entry is already erased. Effect [inferred]: a collection whose file is locked comes back after a restart.
  - 0x7E0C20 [verified: disassembly, new from the blind read]: the byte at 0x58 is set only when the collection is found, not when only its id was in the order list. Effect [inferred]: harmless, at most a stale id in the saved order.
  - 0xEBA5B0 [verified: disassembly, confirmed by the blind read]: waits without limit for the resumed thread and drops the result of the wait. Effect [inferred]: a hang when that thread never answers.
  - 0xEBA5B0 [verified: disassembly, new from the blind read]: the lock and unlock calls are the empty shared functions 0x5BFB90 and 0xC0FD60 (docs/118 has the same for other Mono code), so the state bits at 0x20 and the event at 0x68 are not protected. Effect [inferred]: two threads that resume the same thread at once can overwrite the event, and one of them waits forever; whether scripts do that is not known.
  - 0x9931F0 [verified: disassembly, new from the blind read]: hexadecimal fields are not checked, a damaged field is stored as whatever the parser returns and the record still counts as valid. Effect [inferred]: only with a damaged patch list.
- Looked at and dropped: 0xC63230 reads the key again after it frees a node, but its only direct caller 0xC63E40 passes a key on its own stack [verified: disassembly].

### Group 10-2
- The blind reader agreed on the action of 18 functions outright. Its class names were general where only callers or vtables show the owner.
- The other two were read again in the disassembly. 0x664BA0: the visitor is argument 1 and the filter argument 2, the reader was right. 0xAD0140: the reader said the 4 neighbour tiles, we said the 4 corners; the table at 0x1069E8C and 0x1069E9C holds (0,0), (1,0), (1,1), (0,1), so our text stands.
- Text corrected after the blind read (frozen copy: `l10g2/prop0-frozen.txt`, which matches `prop0.sha`): 0x664BA0 argument order, 0x848890 which steps are added from which table, 0x79F8C0 32 slots and not 31, 0xC34580 order of the tests. No name changed.
- Weak spots that stay: the owner names of 0x6FCD80, 0x79F8C0 and 0xC34580 come from callers; the lot kind in 0xAD0140, room type 6 in 0xAD06B0 and the two distance tables in 0x848890 are [inferred].
- Use: load and save 0x72B9F0, 0x72B480, 0x72BBC0; stutter 0x6FCD80, 0x68E440, 0x68D7C0, 0xAF4360, 0xAF54A0, 0xC34580, 0x72A680; routing 0x664BA0, 0x848890; placement 0xAD0140, 0xB08A00.
- Possible EA bugs (not chased):
  - 0xC34580 [verified: disassembly]: the exact less-than test at 0xC3464B runs before the test with the tolerance, so a pair within 0.001 counts as different when the new point is slightly smaller. Effect [inferred]: a few wall ends too many are updated in the cutaway view; harmless for the player.
  - 0x79F8C0 [verified: disassembly]: the slot number from the program is not checked against 32. Effect [inferred]: only a damaged shader file could write past the stack array.
  - 0x72B480 [verified: disassembly]: closing frees the records and empties the tree at 0x50 but leaves the hash table at 0x74. The readers 0x72B9F0 and 0x72BA90 test the open flags first. Effect [inferred]: old keys show up again if the same object is opened once more; whether that happens is not known.
  - 0xB97F80 [verified: disassembly]: tests the level only for below 0, not against the number of levels. Effect [inferred]: a read past the table with a level that is too high; whether a caller can pass one is not known.
  - 0x6FCD80 [verified: disassembly]: the radius does not follow a scale in the matrix. Effect [inferred]: too small spheres for scaled models; whether scaled matrices come here is not known.

### Group 10-1
- The blind reader agreed on the action of all 20. Its class names were general where only callers show the owner: XML nodes as an object registry (0x4B4290, 0x4B42F0, 0x4B4390), the floor manager as a tile grid (0xA94EB0, 0xA95220), the lot as shared tile data (0xACCBC0, 0xACCC10), the floor render manager as a world view (0xAA3340, low). The owner in our names comes from callers and strings.
- Text corrected after the blind read (frozen copy: `l10g1/prop0-frozen.txt`, which matches `prop0.sha`): 0x98DD00 checks one file twice and not two files, 0xAA3340 starts with an enable byte at 0x70, 0x98DDC0 takes the manifest as argument 3 and uses argument 2, handler limit 0x1000. No name changed.
- Use: stutter 0xAA3340, 0xACCBC0, 0xA95220 (four messages per tile over the whole lot); routing 0x834240, 0xA94EB0; save 0x4DBBF0; install and load 0x98DDC0, 0x98DD00, 0x4DBC60, 0x4B42F0, 0x4B4390, 0x73BE00; memory 0xC55480, 0xC55650, 0xC55530, 0xC555C0, 0x6B9FE0, 0x6B9F70, 0x4B4290.

### Possible EA bugs (not chased)
- 0x98DD00 [verified: disassembly]: at 0x98DD70 the path from slot 0x24 is fetched and dropped, 0x98DD75 pushes the first path again, so the second file is never measured. Effect [inferred]: a cache whose second file is over the limit still gets new content.
- 0x98DDC0 [verified: disassembly]: with the flag it takes the first list entry without a test for an empty list. Whether the list can be empty there is not known.
- 0x4DBC60 [verified: disassembly]: only the low 32 bits of the size; a file of 4 GB or more looks small.
- 0x4DBBF0 [verified: disassembly]: the test for an existing target and the move are separate steps and the move always replaces. Effect [inferred]: a target that appears in between is overwritten.
- 0x6B9FE0 [verified: disassembly]: always clears and uses the built in bucket array, no check of the new count and none for the old array being the same one. Effect [inferred]: entries lost on a second growth; whether one happens is not known.

## Steps for one group (example 10-1)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Addresses: `awk -F, '$1==10 && $2>=1 && $2<=7 {print $3}' ../../docs/data/fn-lanes-new.csv`. Make the folder `l10g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments.
3. One line per function in `l10g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l10g1/prop0.txt > l10g1/prop0.sha`. Do not change the frozen file after that without a copy `prop0-frozen.txt` and a note here.
5. Blind input: `python b44/bl.py l10g1/prop0.txt l10g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `l10g1/blind/out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints.
7. Check `sha256sum -c l10g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l10g1/approved.txt`, one per line, then run `python addlane.py 10 l10g1`. Run it twice: the second run must change nothing.
9. In this file: state of the group, disagreements, use (save, load, stutter, routing, clouding, memory, crash) and possible EA bugs. Commit the csv and this file only.

A row without agreement stays out of the csv and is listed here as open.

## Do not run
- `mk.py`: it overwrites grades in the shared lists. The old `add*.py` (not `addlane.py`), `gen*.py` and `doc*.py` write to shared lists or docs too.
- `run25.sh`, `tools/ghidra/names/count.py` and rows in docs/51: for the merge only. The line in `docs/index.md` is also for the merge. `run25.sh` resets `docs/data` to HEAD.
- `lanes_new.py --more`: the lists are fixed.

## Limits
- Lanes 5 and 6 belong to the Lenovo; lanes 7 to 10 run at the same time. Do not name functions outside your own list, also not callees: note them here.
- `game-copy/names2` is a real copy with only scripts and index files. The paths in all scripts point to this worktree. Old text inputs are missing, so old batch scripts can fail.
- The exe and `facts2.tsv` in the main checkout are shared, read only.

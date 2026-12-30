# Function names, lane 8: handoff (2026-12-24)

Branch `feature/fn-names-lane8-1224`, worktree `fn-names-lane8-1224`. The base is `feature/fn-names-lenovo-1224` plus the merged names of lanes 1 to 4 (a85264783e), so listings show those names and `addlane.py` refuses doubles. Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 60 rows with `lane` 8 in `docs/data/fn-lanes-new.csv`. Names go only to `docs/data/fn-names-new-lane8.csv`.
Main areas [inferred, from callers and strings]: resource system, downloaded content and household import/export, floors and curved walls, route destinations and clip monitor, thread pool, terrain blend map and stairs.
Left open by lane 3 and now here: 0x8423B0 and 0x7354F0. First impressions stand under "Next" in `docs/handoff/fn-names-new-lane3.md`; they are [inferred], and the blind reader must not see them.

## State
| Group | `group` values in the list | Functions | State |
|---|---|---|---|
| 8-1 | 1 to 10 | 21 | closed, 20 names added, 0xD82C38 open |
| 8-2 | 11 to 22 | 20 | closed, 20 names added |
| 8-3 | 23 to 38 | 19 | closed, 19 names added |

Close a group (judged, added, committed) before you start the next one. Rows with the same `group` value call each other, lie close together or share a caller or table: read them together.

## Steps for one group (example 8-1)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Addresses: `awk -F, '$1==8 && $2>=1 && $2<=10 {print $3}' ../../docs/data/fn-lanes-new.csv`. Make the folder `l8g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments.
3. One line per function in `l8g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l8g1/prop0.txt > l8g1/prop0.sha`. Do not change the frozen file after that without a copy `prop0-frozen.txt` and a note here.
5. Blind input: `python b44/bl.py l8g1/prop0.txt l8g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `l8g1/blind/out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints.
7. Check `sha256sum -c l8g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l8g1/approved.txt`, one per line, then run `python addlane.py 8 l8g1`. Run it twice: the second run must change nothing.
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

## Group 8-1 (2026-12-24)
- Files, local only, in `game-copy/names2/l8g1`: `prop0.txt` (20 rows, frozen with `prop0.sha`), listings `sq.txt`, callers `c.txt`, blind input `blind/in0.txt`. The second reader opened only a copy in `C:/tmp/l8b1-1224` and answers there in `out0.txt`.
- 0xD82C38 stays open: it is not the start of a function. Jump tables and padding lie before 0xD82C20, and the code from 0xD82C20 runs into 0xD82C38 [verified: bytes]. The body reads typed fields from a stream into a buffer, or skips them when the buffer is null. The index has no entry for 0xD82C20.
- Comment form: these 20 rows have the plain sentence first, then "Signature", "Behaviour" and "Use". That form was asked for and then withdrawn; rows already written stay. `addlane.py` was changed for this group only and is back to the original. Do not run it again on `l8g1`: that would add wrong labels to the comments. For groups 8-2 and 8-3 use the four fields of step 3.
- Judged: the second reader (Sonnet, listings only) agrees on the action of all 20 (15 high, 5 medium). Differences, none on the action:
  - 0x7354F0, 0x7368F0: it called the listed objects databases and could not see what slot 0x28 does. The list is tagged FRCacheList and slot 0x28 of the cache vtable 0xFFDD94 is ResourceCache_RemoveMatching [verified: disassembly].
  - 0xA5D430: it did not mention that the path with free room copies only 3 of the 4 bytes [verified: disassembly].
  - 0x8423B0: it guessed a debug display class. The object is the global 0x11D9140, the locomotion system in our docs.
- Possible EA bugs, not chased:
  - 0xA5D430: see above; the fourth byte keeps an old value. The callers read insert only when the array is full, a path that copies all 4 bytes, so harmless there [inferred].
  - 0x735F40: first text not checked for null; when the first folder cannot be created, the second text is added to an empty path [verified: disassembly]. Whether this happens in play is [inferred].
  - 0x7461F0: the loaded flag is set before the load, so a failed load is not tried again there [verified: disassembly]; the effect is [inferred].
  - 0xD828E0 (second reader): an array class writes its namespace first and then its element class with its own namespace, so a name could read System.System.Int32[]. The order is [verified: disassembly]; that array classes carry a namespace is [inferred].

## Group 8-2 (2026-12-24)
- Files, local only, in `game-copy/names2/l8g2`: `prop0.txt` (20 rows, four fields, frozen, sha256 starts 051771003fbb9247), listings `sq.txt`, callers `c.txt`, blind input `blind/in0.txt`, also copied to `C:/tmp/l8b2-1224/in0.txt`. `bl.py` left only the names of memcpy and memset in the text.
- Judged: the second reader (Sonnet, listings only) agrees on the action of all 20 (8 high, 12 medium). It gave general names (mesh batcher, container, lot content), because the listing hides the classes. One difference in a step:
  - 0xAD5540: it said the function writes the key list of type 0x94EC4B54. The body was read again: the array is emptied, 0xAD4F00 fills it (it reads with Stream_ReadUInt32), and then the loop copies each key of it. So it is a read, as proposed [verified: disassembly].
- Possible EA bugs, not chased (the blind reader must not see them):
  - 0x7425A0: the count of events in use goes up even when no block could be made [verified: disassembly]; the effect is [inferred].
  - 0x7422C0: the loop ends only when slot 0x10C of the window leads to the erase of the entry; else it would not end [verified: the loop has no erase]. Whether that happens is [inferred].
  - 0xC39B00: 16 bit indices of the merged wall range wrap above 65535 vertices, without a test in this function [verified: disassembly]; whether a caller limits the size is not read.
  - 0xC395D0 copies with plain memcpy, while its neighbours 0xC394F0 and 0xC396B0 use the guarded copy 0x6157A0 [verified: disassembly]; a crash there is [inferred].
  - 0xAA5CB0: walks the message array with start and end read before the calls; a handler that adds to the array would make them stale [inferred].

## Group 8-3 (2026-12-24)
- Files, local only, in `game-copy/names2/l8g3`: `prop0.txt` (19 rows, frozen, sha256 starts 5f992a7a699aa21e), listings `sq.txt` and `sq2.txt` (callers and callees), callers `c.txt` and `cx1.txt`, blind input `blind/in0.txt`, also copied to `C:/tmp/l8b3-1224/in0.txt`. `bl.py` left only the name of memset in the text.
- Judged: the second reader (Sonnet, listings only) read all 19 (10 high, 9 medium). No name changed; one action text was corrected. Differences, each settled by reading the body again [verified: disassembly]:
  - 0x6DB830: the second reader was right. The function returns false when the field 0 is null or has bit 1 set, not when it holds a plain pointer. The csv has the corrected text. The frozen file is kept as `prop0-frozen.txt` (same sha256); `prop0.txt` now differs in this one phrase, so `sha256sum -c` fails on it on purpose.
  - 0x9ADDF0: it guessed that 0x4DCC00 creates the folder. 0x4DBF60 tests for a folder, 0x4DCC00 removes it with its content, and 0x4DCFF0 creates it when missing, so the proposal holds.
  - 0xC16920: it wrote minus 1; the constant 0xF9A5AC is 0.5, so the proposal holds.
  - 0xC18D30: it wrote the non negative part; the constant 0xFAA210 is -1, so it is the absolute value, as proposed.
- Possible EA bugs (the blind reader must not see them):
  - Script side of 0x753C50: `ForceUpdateWalkStyle` in `BoatSteeringAdaptor.cs:91` and `SimSteeringAdaptor.cs:351` packs the walk styles of the objects that move along at index j, j+1, j+2, j+3, not j*4. `RouteStart` in `SteeringAdaptor.cs:117` does it right with j*4. With two or more such objects the values overwrite each other and the rest stays 0 [verified: decompiled code against 0x753C50, which reads 4 dwords per object]. With one object it is right. Effect in play: wrong or missing walk style for passengers or a led group after a change of walk style [inferred].
  - 0x7529B0, called by 0x753C50: when a new array has 0 entries it frees the old arrays and sets them to null, but keeps the old count at 0x1E0; the copy loop then reads from null, and the new arrays are not freed [verified: disassembly]. It needs an empty list after a list with entries. That this happens in play is [inferred].
  - 0x753C50 does not pass on the number of object ids; 0x7529B0 reads as many ids as there are specs [verified: disassembly]. More specs than ids would read past the end [inferred: not seen in the script code].
  - 0x800100: a name with 0x somewhere in the middle and a hex digit after it gives that number, not the hash of the name [verified: disassembly]; whether such a name exists is not checked.
  - 0xC16920: a first weight of 0.001 or less ends the sum at once, so later weights are ignored and the upper limit is -1: the function returns -1, not a valid index. With a first weight of exactly 0 it also divides 0 by 0, but the limit step turns that into -1 too [verified: disassembly]. That a sky setting has such a first weight, and a wrong sky value in play, is [inferred].
  - 0x4DBE60, used by 0x9ADDF0: 0x9ADDF0 has room for 256 characters but passes 260, and 0x4DBE60 lets GetLongPathNameW write up to 259 (the copy of the override path up to 260). A long temp path of 256 or more characters writes over the return address [verified: disassembly]. A crash at the export of downloaded content on such a path is [inferred]; normal temp paths are far shorter.

## Next
Lane 8 is complete and ready to merge: 59 of 60 names are in the csv, 0xD82C38 stays open (not the start of a function). For the merge: the steps under "Do not run" that are kept for it (counts, docs/51, `docs/index.md`). The frozen proposals and blind answers exist only in `game-copy/names2` of this worktree, so do not delete it before the merge.

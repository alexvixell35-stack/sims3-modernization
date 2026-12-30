# Function names, lane 1: handoff (2026-12-24)

Branch `feature/fn-names-outward-1224`. Work list: lane 1 in `docs/data/fn-lanes-new.csv`. Names go to `docs/data/fn-names-new-lane1.csv` only. Background and proof standard: `docs/handoff/fn-names-outward-1224.md`.

## State
| Group | Functions | State |
|---|---|---|
| 1-1 (batch 45) | 25 | closed, 25 names added |
| 1-2 | 36, the rest of the lane | closed, 36 names added |

Lane 1 is complete: all 61 functions have a name. Left for the merge: `run25.sh`, `count.py`, docs/51.

`run25.sh`, `count.py` and docs/51 were not touched; that is for the merge.

## Group 1-1: closed with all 25 rows
- The checksum of `b45/prop0.txt` was right. The blind second reader opened only `b45/blind/in0.txt` and agrees on the action of all 25 (24 high, 0x9CA310 medium).
- Two argument orders in the proposals were wrong, and the second reader had them right. 0x9A2C00 takes (key, save flag, path); 0x99C510 takes (database, key, out size, out pointer) [verified: disassembly for the first and for the out pointer of the second; the size argument is the second reader's reading]. The comment of 0x9CA7C0 follows. The frozen file was not changed: `l1/addlane1.py` makes the corrections and writes the list.
- Inferred words, for docs/51 at the merge: "package key" (key at 0x10; the second reader says "resource key"), "SimStorageDatabase" for the record of a database (the second reader calls it a slot of the manager).
- Useful for: save and load (0x9CA310, 0x9CA720, 0x9CB4A0, 0x9CB600, 0x9CBD80, 0x9CBF20); load time (0x9A22A0, 0x9A25A0, 0x9CA7C0, 0x99C510); lost downloaded content (the other 15).

## Group 1-2: closed with all 36 rows
- The checksum of `l1/g2/prop0.txt` was right. The blind second reader opened only `l1/g2/blind/in0.txt` and agrees on the action of all 36 (29 high, 7 medium: 0x72E7F0, 0x99C410, 0x4A44C0, 0x4A4610, 0x4AC730, 0x4ACE80, 0xB17DF0). Every body was also read again when judging.
- One difference: 0xB16480. The reader took 0x44 and 0x50 as fixed minimum and maximum corners, so that some types would be lines or points; it did not have the jump table. The table at 0xB16594 and the body show a rectangle for 0, 2, 4 and 6, with the order of the corners changing by direction [verified: disassembly]. The proposal stands.
- Corrected against the frozen text by `l1/addlane1.py` (`FIX2`) [verified: disassembly]:
  - 0x4AC730: 0x14 is the root of the tree, not a list. "Pending" is settled: the package keeps freed ranges in a second table at 0x368 and joins them to the table at 0x344 here.
  - 0x4ACE80: slot 0x24 of the vtable 0xFB2910 (tag PackedFile/IndexMap), not slot 0x14 of 0xFB2920. The argument order was right.
  - 0xB17DF0: the height is that of the lot at the upper corner, lowered by 0.75 per unit, not base plus rise.
  - 0x73EE40: needs an element before first that does not sort after the value. 0xBE84F0: the dword at 0x14 is not copied.
- "Modular stairs" is settled for 0xB17F00, 0xB17DF0 and 0xB16480: callers such as 0xAFFA35 and 0xB3E71C pass the object at 0x2B4 of the lot, the Lot/ModularStairsManager (V-660-10 in docs/51).
- Inferred words, for docs/51 at the merge: "built-in" (0x72E7F0), "direction" (0xB16480).
- Useful for: load and memory (hash table growth 0x9D19C0, 0x9D1AA0, 0x5A8CF0, 0xBE8440, 0xA67E70, 0xA67DB0), save (0x4AC730, 0x4ACE80), clouding and routing (0xB17DF0, 0xB17F00), the rest none.

## Possible EA bugs
No text in `docs/` names these functions, except the two rows already in the older handoff. The code is [verified: disassembly] unless marked, the effect in the game is [inferred], nothing was tested.
- 0x9A1D10 with 0x9A2A50: the result is that of the last add only, so new entries are not saved when the last one is already listed. Found by both readers.
- 0x9CB4A0 with 0x9CB600: after a failed open the object stays, and the next call takes it for an open database. Found by both readers.
- 0x9CB600: the pointer at 0x70 is tested before the lock and not again inside it, so two threads can both create the travel database.
- 0x9CBD80: copies a fixed 0x410 bytes; that the source is the folder argument, so that a shorter string is read past its end, is the second reader's finding and was not read again.
- 0x9A2A50: a failed load of an existing list is ignored, so the save can replace it with only the new entries. Not checked: what 0x9A1E40 leaves in the list.
- 0x99C410 (group 1-2): calls itself for each dependency and has no test for keys already visited, only for the key itself. Two packages that depend on each other would recurse until the stack is full. 0x989CA0 returns the stored list of the package and has no test for a loop either [verified: disassembly]; whether real packages hold such a pair was not checked. Found by both readers. Caller: the package export 0x99F8B0.
- 0xA6A880, 0xA6B210, 0xBE84F0 (group 1-2): the test for a failed node allocation covers only the copy; the next link is written anyway, so a failed allocation is a write near address 0. The six rehash functions 0x9D19C0, 0x9D1AA0, 0x5A8CF0, 0xBE8440, 0xA67E70 and 0xA67DB0 clear the new bucket array without a test. Matters only when memory is out. Not checked: whether the allocator 0x4E3F90 can return null.
- 0x4A44C0 (group 1-2): entries with two or more open records are not flushed, and the stream is used without a null test. May be intended.

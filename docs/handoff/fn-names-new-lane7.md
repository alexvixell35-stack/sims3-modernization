# Function names, lane 7: handoff (2026-12-24)

Branch `feature/fn-names-lane7-1224`, worktree `fn-names-lane7-1224`. The base is `feature/fn-names-lenovo-1224` plus the merged names of lanes 1 to 4 (a85264783e), so listings show those names and `addlane.py` refuses doubles. Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 60 rows with `lane` 7 in `docs/data/fn-lanes-new.csv`. Names go only to `docs/data/fn-names-new-lane7.csv`.
Main areas [inferred, from callers and strings]: walls and terrain in the lot and world renderer, routing (footprints, path nodes, blocker check), roof arrays, script tick, thumbnails.
Left open by lane 3 and now here: 0xC518D0. First impressions stand under "Next" in `docs/handoff/fn-names-new-lane3.md`; they are [inferred], and the blind reader must not see them.

## State
| Group | `group` values in the list | Functions | State |
|---|---|---|---|
| 7-1 | 1 to 14 | 20 | closed, 20 names |
| 7-2 | 15 to 31 | 23 | closed, 23 names |
| 7-3 | 32 to 47 | 17 | closed, 17 names |

Close a group (judged, added, committed) before you start the next one. Rows with the same `group` value call each other, lie close together or share a caller or table: read them together.

All 60 rows of the lane are closed. Next: the merge (docs/51, the shared counts, `run25.sh` and the line in `docs/index.md`), not in this lane. Keep the worktree until then.

## Group 7-3: closed with all 17 rows
- The checksum of the frozen proposals was right before judging. The blind second reader opened only its input file and agrees on the action of all 17 after the corrections below. No name changed.
- Corrected after a second look at the body; the frozen text is `l7g3/prop0-frozen.txt`, so `prop0.sha` fits that file and no longer `prop0.txt`:
  - 0x565C80: the first argument is used: slot 0 of the factory gets it, not the type id. The reader was right.
  - 0x4DAA70: the byte at 0x240 is cleared to 0 (a run byte), not set to 1. The reader was right.
  - 0x62BEB0: the tested bit is 21 (the shift is 0x15), not 15. The reader was right.
- Reader wrong: 0x7291E0, a request that already has the failed mark (0x9E) still goes through the listeners and the waiting clients; only the loaded byte at 0xA1 skips them.
- Other meaning, same action: 0x581D80 (scene unload), 0x6A7400 (textures for a key, low confidence), 0x70D540 (plain vector copy). The owner words come from callers and tags the reader could not see.

Weak words that stay [inferred]:
- 0x565C80: the class of the objects behind the factory table was not read, nor what the first argument is (callers give a field of their own object).
- 0x62BEB0: Mailbox comes only from the tag; the meaning of bit 21 at 0x98 was not read.
- 0x581D80: which owner uses the handle. The message handler 0x581EA0 destroys the object through 0x5815F0 and clears the id [verified: disassembly].
- 0x6A60B0, 0x6A7400: "room light" from the callers and from the textures; 0x6A4C10 was only read in part.
- 0x70D540: "Wind"; the object behind 0x70 of the model was not read.
- 0xB1E3D0: that the id is a railing.
- 0xACBBA0: the flag component is known (0x11E92A8, visual state), the meaning of bit 0x40 comes from the tag and the caller 0xC63040.

Use [inferred, nothing measured]: load 0x565C80, 0x7291E0, 0xB7ADD0; routing 0x62BEB0, 0x82ABB0; stutter 0x7291E0, 0xACBBA0 (all objects on all levels of two lots in one call when the active lot changes), 0x6A7400; clouding 0x62BEB0, 0x82ABB0; shutdown 0x4DAA70 (waits without limit); memory for the clear and free functions.

Possible EA bugs (code [verified: disassembly], effect [inferred]):
1. 0x565C80: when the load of the new object leaves the ok byte at 0, it returns null without releasing the object, a leak.
2. 0x9C6630: the byte count that the read returns is tested only against 0, then the full block is written, so a short read would write old buffer bytes. Not checked: whether the source stream ever reads short.
3. 0x581D80: when the allocation of the new handle fails, the null pointer is read at 0x10. 0x9CA1E0: the same for the memory stream.
4. 0x62BEB0: with two or more mailboxes it writes the position of each and then the first one again; only wasted work. When the first one has no position component it returns false although the output may be filled.

## Group 7-2: closed with all 23 rows
- The checksum of the frozen proposals was right before judging. The blind second reader opened only its input file and agrees on the action of all 23 after the corrections below. No name changed.
- Corrected after a second look at the body; the frozen text is `l7g2/prop0-frozen.txt`, so `prop0.sha` fits that file and no longer `prop0.txt`:
  - 0x6D7E30: the tag is MATD, not MTLD. The reader was right.
  - 0x992C20: the flag 0 gives true at once; the work is done when it is set. The reader was right.
  - 0xB99150: with the neighbour flag it goes up to two levels above, not one. The reader was right.
  - 0x650E20: a count of 0 gives false; added.
  - 0xB9B8C0: "x, y" is now "two coordinates", the order was not checked.
- Reader wrong: 0xB99330, the vector is argument 1 and the level argument 2 (listing with all pushes read again).
- Other meaning, same action: 0x650E20 (slot cache), 0xC7CCC0 and 0xC7CF50 (state), 0xB9BC90 (offset value), 0x84D700 (strings). The owner words come from callers and tags the reader could not see.

Weak words that stay [inferred]:
- 0xC7CF50 and 0xC7CCC0: "edit view" for the modes 0xC9, 0xCA and 0xCC. 0xC63040 tests the same three values at 0x154 of the world manager.
- 0xB99330: "style" for the dword at 0x2C of a roof; the test function 0xC03FD0 was not read.
- 0x6B2280: "SH" from 16 weights per pixel; the writer of the weight table (0x6B4F70) was not read. The reader guessed the same.
- 0xA88650: "batch" for the values of the map.
- 0x9B4220, 0x9C1240, 0xD72E30: generic helpers.

Use [inferred, nothing measured]: load 0x6D7E30, 0xAC3FD0, 0x992C20, 0x9B4220, 0x9C1240; save 0xAC4150; routing 0x650E20, 0x84D700; stutter 0x6B2280 (0x8000 pixels per call on the processor), 0xA6F4A0 and 0xB2DEE0 (all held messages in one go), 0xC7CF50; memory 0xA88980, 0xA88650, 0xD72E30.

Possible EA bugs (code [verified: disassembly], effect [inferred]):
1. 0xD72E30: the result of the allocation is not tested before it is zeroed, so a failed allocation writes near address 0. A new count of 0 would divide by zero. Not checked: whether a caller can pass 0.
2. 0xB99150 without the neighbour flag, and 0xB99330: the level is tested only against 0, not against the number of levels, so a too high level would read past the array at 0xC. Not checked: whether a caller can pass one.
3. 0xB9B8C0: the list is not emptied between levels, so lower levels test the roofs of the higher ones again; only wasted work, reported by the blind reader, not read again.

## Group 7-1: closed with all 20 rows
- The checksum of the frozen proposals was right before judging. The blind second reader opened only its input file and agrees on the action of all 20 after the corrections below. No name changed.
- Corrected after a second look at the body; the frozen text is `l7g1/prop0-frozen.txt`, so `prop0.sha` fits that file and no longer `prop0.txt`:
  - 0xC51020: the node holds one red-black tree (root at 0x10), not a list of trees. The reader was right.
  - 0x6C9440: the texture branch is taken when the word at 0x30 is 2 OR the one at 0x48 is not 0. The reader was right.
  - 0xC2A370: argument 2 is the byte order for the number reads (0xC5F9F0 gives it, 0x4DD700 uses it); the leak below was added.
  - 0x9636E0: wording only.
- Other meaning, same action: 0x6C9440. The reader calls it a record of used resources (low confidence). Kept as shader parameters: 0x6C95D0 and 0x6C9600 write values behind the same data pointer (0x14 of the entry) and 0x6EAC70 calls them for entries 7, 8 and 9 just before it. The class word Material is [inferred].
- Class words the reader could not see: AvoidanceField comes from the tags in the constructor 0x85D590, BlueprintIdMap from the tag at 0xCA3C40, the wall words from the callers. Camera axis is [inferred].
- Use [inferred, nothing measured]: load 0xC2A370; routing 0x641BF0, 0x643210 (one lot and room look-up per unmarked node, also of interest for clouding), 0x641A10, 0x85CB20, 0x807360; stutter 0x6C9440, 0x6FE020, 0x6BC940, 0xC518D0; memory for the clear and erase functions; none for the debug lines 0x814B90 and 0x814C30 and the camera rows.

### Possible EA bugs (code [verified: disassembly], effect [inferred])
1. 0xC2A370: when the open or the read fails it returns null without releasing the new height map, a leak. A failed allocation leads to a reference count write near address 0. The caller 0x6729D0 tests for null. Not checked: whether the read ever fails in play.
2. 0x643210: the loop limit is the node count minus 1 as an unsigned number, tested only against 0, so an empty path would read outside the node array. Not checked: whether 0x642880, which runs before it in 0x64E380, lets an empty path through.
3. 0xC518D0: for kind 0 the first number is shifted by 4 and the second by 15 without a range check, so a first number above 0x7FF runs into the second one, and two different walls could get the same key. The numbers come from a counter at 0x198 of the wall manager. Not checked: resets of the counter and how high it gets.
4. 0x6BC940: the mix uses the distance to the first plane whenever it is above 0, also when the second is larger. May be intended.

## Steps for one group (example 7-1)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Addresses: `awk -F, '$1==7 && $2>=1 && $2<=14 {print $3}' ../../docs/data/fn-lanes-new.csv`. Make the folder `l7g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments.
3. One line per function in `l7g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l7g1/prop0.txt > l7g1/prop0.sha`. Do not change the frozen file after that without a copy `prop0-frozen.txt` and a note here.
5. Blind input: `python b44/bl.py l7g1/prop0.txt l7g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `l7g1/blind/out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints.
7. Check `sha256sum -c l7g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l7g1/approved.txt`, one per line, then run `python addlane.py 7 l7g1`. Run it twice: the second run must change nothing.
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

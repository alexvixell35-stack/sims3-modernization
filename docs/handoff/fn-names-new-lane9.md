# Function names, lane 9: handoff (2026-12-24)

Branch `feature/fn-names-lane9-1224`, worktree `fn-names-lane9-1224`. The base is `feature/fn-names-lenovo-1224` plus the merged names of lanes 1 to 4 (a85264783e), so listings show those names and `addlane.py` refuses doubles. Proof rules and background: `docs/handoff/fn-names-outward-1224.md`.

Work list: the 60 rows with `lane` 9 in `docs/data/fn-lanes-new.csv`. Names go only to `docs/data/fn-names-new-lane9.csv`.
Main areas [inferred, from callers and strings]: resource manager and key lists, lot save and object lists of the world, shader packages, floor surface and level partition, script tick, model builder.
Left open by lane 3 and now here: 0xC33810. First impressions stand under "Next" in `docs/handoff/fn-names-new-lane3.md`; they are [inferred], and the blind reader must not see them.

## State
| Group | `group` values in the list | Functions | State |
|---|---|---|---|
| 9-1 | 1 to 9 | 20 | closed, 20 added |
| 9-2 | 10 to 17 | 22 | closed, 22 added |
| 9-3 | 18 to 30 | 18 | closed, 18 added |

**Lane complete: 60 of 60 closed, none open, ready to merge.**

Close a group (judged, added, committed) before you start the next one. Rows with the same `group` value call each other, lie close together or share a caller or table: read them together.

### Group 9-1, closed
- 20 of 20 agree with the blind reader on the action; checksum held. The reader was more general in class words (product catalog, SACS, sea life, manifest), which come from callers, strings and constructors that it did not see.
- Text changed after the judging, frozen copy in `l9g1/prop0-frozen.txt`: 0x982980 takes a pointer to the pivot, not a copy (the reader was right); 0x6D0DA0 flag 2 is 32 bit, 0 is 16 bit; 0x7F3D20 renamed from `DecisionGraphRequests_NoneBlocked`, because the meaning of bit 0 is not known.
- Use: memory 0x732CF0, 0xC10360, 0xC0FE20, 0xC33550, 0x7F3C00; routing 0xC33810, 0x80C930; the rest none or build mode.
- Possible EA bug, not chased: 0xC8BF00 marks a set of kind 3 or 4 without child items as purchased [verified: the flag starts at 1 and the loop does not run]; that such sets exist is [inferred].
- Helper: `python near.py LO HI ..` in `names2` lists known names in an address range. Ignore `l9.py` and `l9g1/comment.txt` there: a comment format that was withdrawn.

### Group 9-2, closed
- 22 of 22 agree with the blind reader on the action; checksum held. The reader used more general class words (serializer, deque, hash table), because ours come from strings, callers and vtables that it did not see.
- One difference: 0x4A4090. The reader took argument 1 as the directory path; the raw bytes show argument 2, so our text stays.
- Text changed after the judging, frozen copy in `l9g2/prop0-frozen.txt`: 0xC71C90 runs near the end of the lot save, not before it; 0x4A3FB0 attach with null returns false; 0xC6EFA0 does not use its two last arguments; 0xC6ED40 takes the instance from its arguments; 0x9AFCD0 purpose reworded.
- Use: save 0xC6EFA0, 0xC6ED40, 0xC71C90, 0x7D87D0, 0x7D8240, 0x7D8260; load 0x4A3AD0, 0x7D96E0, 0x7D8310, 0x9AFCD0, 0xAD6860, 0xB7D320; memory 0xD737A0, 0xC32D40, 0xC32DD0, 0xC32E60; the rest none.
- Possible EA bugs, not chased. 0x9AFCD0: the count from the file goes to the vector resize without a check against the stream size, which 0x7D96E0 does have [verified]; that a damaged world package crashes there is [inferred]. 0xAD6860: the results of the copies are dropped [verified: no test after both calls]; a failed copy of a lot resource at import would stay unnoticed [inferred]. 0x7D8260: the result of the seek is not looked at [verified]. 0x4A3DE0: copies a name without a size check [verified]; too long names are [inferred]. 0x4A3FB0: detach with a null manager and none stored reads through null [verified]; that a caller does this is [inferred].
- Not in our list, seen on the way: 0xC71740 and 0xC72170 use the resource types 0x04A4D951 and 0x04F7BDA7 too, probably the loaders of 0xC6ED40 and 0xC6EFA0 [inferred]; 0x9AFE20 writes the table of 0x9AFCD0.

### Group 9-3, closed
- 18 of 18 agree with the blind reader on the action; checksum held, and no name or text changed after the freeze. The reader used more general class words (hash table, entry list, tree node), because ours come from callers and constructors that it did not see.
- Read again: 0xB02B30 and 0xB026E0, where the reader guessed slots. The iterator 0x9465C0 gets mask 5 with the exact byte set, so bits 1 and 4 must both be set [verified]; that the items are footprint polygons comes from its other callers, the meaning of the flag words stays [inferred]. 0xC8AF30: same action, the replacement by the global manager holds.
- 0xC89F20: the reader feared a null owner together with a lot id. It does not happen by a direct path: 0xC8A5E0 and 0xC8A8A0 test the lot before, and 0xC8AF30 clears the id first when the owner is null [verified].
- Use: save 0xD4E470; load 0xAB8DC0, 0xAB0C20, 0x80B810; routing 0xB02BB0, 0xB026E0, 0xAB8DC0, 0x80B810; memory 0xA81430, 0xC50850, 0xC508B0, 0xAA8770; clouding and crash 0xC8AF30; crash 0x4E77C0; the rest none.
- Possible EA bug, not chased. 0xA81430: when the allocation of a texture object fails, 0x619C80 is still called on the null pointer and writes to it, although both buffers before it are tested [verified]; that the game crashes there when memory is full while a lot is drawn is [inferred]. The result of 0x619C80 is dropped too [verified].
- 0xAB0C20 drops the result of the path builder 0xAAB430 [verified]; no effect on a player is known.
- Seen on the way: 0x4E77C0 builds a failure text on the stack and drops it [verified: nothing reads the buffer after 0x4E75C0]; so damaged guard or free fill found by the debug allocator is not reported there. That the output call was removed for the release build is [inferred]. It is a lost diagnosis, not a crash cause.
- 0xAB8DC0 tests only the edges of the lot, so sea fully inside a lot does not set the flag [verified]; that a lot like that exists is [inferred].

### Next
Nothing is open in this lane. For the merge: take `docs/data/fn-names-new-lane9.csv` (60 rows), then the shared counts, the rows in docs/51 and the line in `docs/index.md`.

## Steps for one group (example 9-1)
Work in `game-copy/names2` of this worktree (ignored by git).
1. Addresses: `awk -F, '$1==9 && $2>=1 && $2<=9 {print $3}' ../../docs/data/fn-lanes-new.csv`. Make the folder `l9g1/blind`.
2. Read every body: `python b30/sq.py ADDR..` (listing), `python ix.py c ADDR..` (callers), `python cx.py CALLSITE..` (code around a call), `python ix.py t VTABLE COUNT` (slots). Send long output to a file. `ix.py` and `sq.py` hide the pushes of saved registers: count them when you number arguments.
3. One line per function in `l9g1/prop0.txt`: `ADDR|NAME|ACTION|PURPOSE`, four fields, no other `|`, address without 0x. Mark words that the code does not show as [inferred].
4. Freeze: `sha256sum l9g1/prop0.txt > l9g1/prop0.sha`. Do not change the frozen file after that without a copy `prop0-frozen.txt` and a note here.
5. Blind input: `python b44/bl.py l9g1/prop0.txt l9g1/blind/in0.txt`. The last line it prints must show no name of ours left in the text.
6. A fresh second reader opens only that file, copied to an empty folder. It answers in `l9g1/blind/out0.txt`: `ADDR|NAME|CONFIDENCE|ACTION`, four fields. It gets no names, areas or hints.
7. Check `sha256sum -c l9g1/prop0.sha`, then judge on the action, not on the words. Where the two differ, read only that body again.
8. Put the addresses that hold in `l9g1/approved.txt`, one per line, then run `python addlane.py 9 l9g1`. Run it twice: the second run must change nothing.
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

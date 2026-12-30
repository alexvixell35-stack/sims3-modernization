# Function names, lane 2 (world and routing): handoff (2026-12-24)

Branch `feature/fn-names-lane2-1224`, from 4edf3f10e4. Method and proof rules: `docs/handoff/fn-names-outward-1224.md`. Work list: lane 2 in `docs/data/fn-lanes-new.csv` (60 functions). Names go to `docs/data/fn-names-new-lane2.csv`.

## Group 2-1: closed, 25 of 25 rows added
- `prop0.sha` was right before judging; `blind/out0.txt` has 25 rows of 4 fields. All 25 names hold on the action; other words of the blind reader stand in the column `evidence_2`.
- One disagreement: 0xC07100. The blind reader is right: the four members of 0x1C bytes from 0x98 on are red-black trees, not hash tables [verified: disassembly]. Only the comment changed; the frozen text is `l2g1/prop0-frozen.txt`, so `prop0.sha` fits that file.
- `addlane.py 2 l2g1` ran twice with the same result (25 rows, only the lane csv changed). Copy of `docs/data` from before: `l2g1/data-before/`.

## Group 2-2: closed, 35 of 35 rows added; the lane is done (60 of 60)
- `prop0.sha` (affe7f04...) was right before judging and the text was not changed. The blind reader saw only a copy of `blind/in0.txt` in an empty folder; `blind/out0.txt` has 35 rows of 4 fields (32 high, 3 medium: 0xB96DB0, 0xC054D0, 0xC42C40).
- No disagreement on the action of any row; it used other words and no area words, because it saw only the bodies. Its names stand in the column `evidence_2`.
- Points checked again in the listing [verified: disassembly]:
  - 0xC054D0: outside the grid or without a grid the result is -1 when the second argument is set, else 0; no bit in the low four flag bits gives -1; bit 0x10 takes one level less.
  - 0xC42C40: returns the dword at 0xC of the edge whose other end is the second corner; callers use members of it at 4 and 0x24. That it is a wall is [inferred].
  - 0x734030: argument 3 goes on as flags, 4 as alignment, 5 as offset; only size and argument 4 decide about the pool. No direct caller, only the pointer at 0xFFDFCC. The word "name" for argument 2 is [inferred]: the body does not read it.
  - 0x7276C0: the argument is a node with its key at 8.
  - 0xB96830: the start value at 0xFCBB3C is -FLT_MAX [verified: bytes].
- In the comments "slot 4", "slot 8" and "slot 0x40" are byte offsets in the vtable, not slot numbers.
- `addlane.py 2 l2g2` ran twice with the same result: 60 rows, the 25 old rows unchanged, no name or address double, the addresses are exactly those of lane 2. Copy of `docs/data` from before: `l2g2/data-before/`.

## Possible EA bugs (not chased)
- 0x7356D0 (calls 0x734860): the table hashes a wide string by its characters, but compares the keys by pointer [verified: disassembly]. Two equal strings at different addresses would give two entries [inferred]; harmless if the strings are shared.
- 0x6B1390: frees each node without freeing the storage of its two vectors at 0x20 and 0x50 [verified: disassembly]. A leak only if that storage can lie outside the node; the spacing suggests inline storage [inferred].
- 0xB96C00 and 0xB96DB0: a failed node or message allocation is used without a check (write near address 0) [verified: disassembly]. That the allocator can return 0 here is [inferred].

## Tools
- `game-copy/names2` is a copy (ignored by git); `W` in `ix.py` and the path in `write.py` point to this worktree. Listing: `python b30/sq.py ADDR..`, uses: `python b32/au.py ADDR..`, blind input: `python b31/bl.py PROP OUT HELPER..`, add: `python addlane.py 2 DIR`.
- At the merge: docs/51 rows for the words marked [inferred] in the comments, the line for this file in `docs/index.md`, and the steps listed under "Lanes" in the handoff above.

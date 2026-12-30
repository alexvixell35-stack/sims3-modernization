# Function names, lane 3 (world and routing): handoff (2026-12-24)

Branch `feature/fn-names-lane3-1224`, from 4edf3f10e4. Method and proof rules: `docs/handoff/fn-names-outward-1224.md`. Functions: lane 3 in `docs/data/fn-lanes-new.csv` (60). Names go to `docs/data/fn-names-new-lane3.csv` only; `run25.sh`, `count.py` and docs/51 were not touched, that is for the merge.

## State
| Group | Functions | State |
|---|---|---|
| 3-1 specific functions and containers | 19 | closed, 19 names added |
| 3-2 hash tables: free, recycle, erase | 18 | closed, 18 names added |
| 3-3 hash tables: rehash, copy, find, insert | 18 | closed, 18 names added |
| no proposal | 5 | open |

Each group had its own blind second reader, which opened only `game-copy/names2/l3/blind/gN/in.txt` (local; answers in `out.txt` there). `l3/addlane3.py` checks `prop0.sha`, takes every group with an `out.txt`, makes the corrections below and writes the list; safe to run again. The frozen file was not changed.

## Useful for
- Groups 3-2 and 3-3: memory and load time (table growth, node frees); the names carry the layout only, no class. 0x62BE20, 0x62C1C0 and 0x62C230 have routing callers (footprints, 0x62D9F0, 0x634D50), 0x625BC0 the portal path search: routing.
- Group 3-1: memory (0x4E4D80, 0x4E4DF0, 0x4E86F0), lot load (0xACB130), roofs and slopes (0xB99400, 0xB994E0), lighting (0x6B5A80), routing and animation (0x849BF0, 0x74AE70), downloaded content (0x9C6800, 0x98C000), snow renderers (0xB28490), none for the rest.

## Judging notes
- Groups 3-2 and 3-3: the second reader agrees on the action of all 36, all with high confidence. It adds that 0x83FEE0 and 0x83F210 do not free the vector buffer (inline storage, [inferred]). "Slot 4" and "bit 4" in the proposals meant the offset 4 and the bit value 4; the list says so.
- Group 3-1, first namer's check against the listings, made before the second reader had answered [verified: disassembly]:
  - 0xB994E0: the argument order was wrong. It is (point and level, flag, out vector), seen in the body and in the callers 0xC05184 and 0xCB0725.
  - 0x6B5A80: the frozen name was wrong. The two helpers only clear one flag bit; the callers show the 0x24 byte element of `Lighting/LightCellInfo` with the vectors LightRigs and Lights, so the new name is `Lighting_LightCellInfo_dtor`.
  - 0x83F1A0: "string" was not shown (the element has an inline buffer pointer at 0x10), so the new name is `List_FreeNestedVectorNodes`.
  - 0x73F610: the pivot comes by pointer and is copied, not by value. 0x4E4D80: bit value 2, not bit 2. 0x74AE70: the value at 0x1E4 is one byte read as a flag.
  - 0x73B7B0 (1 off the length when the child count is 0, the total gets the full length), 0x98C000 and 0x4E86F0 fit.
  - The second reader agrees on the action of all 19 (13 high, 5 medium, 0x73B7B0 low), and had 0xB994E0, 0x6B5A80 and 0x83F1A0 right where the proposals were wrong. One more correction comes from it: the first argument of 0x9C6800 is a 16 bit entry index, not a key (0x9C5EE0 [verified: disassembly]).
  - [inferred] words: "roof manager" for 0xB99400 and 0xB994E0, from the callers only (the second reader could not name the class); "SetNamespaceMap" for 0x849BF0, which also creates the map.

## Possible EA bugs
- 0xACB130, object list between levels: NOT a bug [verified: disassembly]. 0xAC9460 empties the output vector at its start when its last argument is set, and 0xACB130 passes 1 there, before any early exit.
- Still [inferred], not chased: 0x74AE70 (count from the stream, no limit here), 0x73B7B0 (result of the calls for the children dropped), 0x98C000 (no upper limit of the number). The second reader found the last two on its own.
- New from the second reader, [inferred], not chased: 0xB994E0 does not compare the level with the number of tables; 0x74AE70 returns before the flag at 0x1E4 is read when the count is 0 or less; 0x4E86F0 frees every block when the pointer belongs to none.

## Next
- Lane list is ready for the merge.
- The 5 without a proposal, listings read once, nothing frozen, words in brackets are first impressions [inferred]:
  - 0xC518D0: computes two batch keys at 0x30 and 0x34 of a wall locator by the kind at 4 (0, 1, 2), byte 0x2A set to 1; bit value 0x40 of the byte at 0x70 sets the top bit of both, 0x20 keeps the extra bits out of the second. Callers in the wall render manager.
  - 0x8423B0: destructor; deletes the two objects at 0xD8 and 0xDC under the lock at 0xE0, takes the debug displays "Display Paths", "Display Skeletons" and "Display Sim Axes" away, then empties the tables at 0xB8, 0x8C, 0x6C, 0x4C and 0 and the list at 0xAC. Class not known; base or member vtable 0xFB2CBC at 0x28.
  - 0xC33810: starts an iteration over a deque of deques (outer element 0x30, inner 8 bytes), writes 4 bytes to the output for the first entry that is not null; true when found.
  - 0xAA3340: two pending flags at 0x130 and 0x158, each handled and cleared under its own lock (0x110, 0x138), then 0xAA0650 on both parts of every 8 byte entry of the deque at 0x4C; caller 0xAE4CB0 in the lot update.
  - 0x7354F0: slot 0x30 of vtable 0xFFE2F0; collects a list `ResourceSystem/FRCacheList` with slot 0x64 of the object at 8, calls the slot at offset 0x28 of each with a copy of the 16 byte key, frees the list.

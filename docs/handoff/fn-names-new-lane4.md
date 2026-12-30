# Function names, lane 4 (world and script boundary): handoff, 2026-12-24

Branch `feature/fn-names-lane4-1224`, worktree of the same name, from 4edf3f10e4. Rules and method: `docs/handoff/fn-names-outward-1224.md`. The lane is `lane` 4 in `docs/data/fn-lanes-new.csv` (60 functions).

State: lane finished, all 60 functions have a name in `docs/data/fn-names-new-lane4.csv` (groups 4-1: 25, 4-2: 31, 4-3: 4). Left: only the merge steps below.

## Group 4-1: closed with all 25 rows
- The checksum of `l4-1/prop0.txt` was right. The blind second reader opened only `l4-1/blind/in0.txt` and agrees on the action of all 25; `l4-1/addlane4.py` wrote the list.
- Different words, same action. 0x735B40: the reader calls it a string with a largest length of 59; the body was read again, the loop puts 0 at the place found and goes on one further, which fits a split at semicolons better, but the word stays [inferred]. 0x740210: sphere instead of circle; the native call above it says circle. 0x688850: release instead of remove handler; the class words come from the callers and stay [inferred].
- The reader found the bugs in 0x735B40, 0xD74100 and 0x4E29A0 too, without having been told.
- The use column is a judgement [inferred], nothing was measured.

| Address | Name | Useful for |
|---|---|---|
| 0xAB5290 | `Lot_IsPointInGreenhouse` | clouding/far-sim |
| 0xAB52F0 | `Lot_IsTilePartInGreenhouse` | clouding/far-sim |
| 0xAB5370 | `Lot_GetGreenhouseTilePartMask` | none |
| 0xAB5480 | `Lot_IsEdgeInGreenhouse` | none |
| 0x4E1160 | `ThreadHandleTable_AddOrRemove` | crash |
| 0x4E10E0 | `ThreadHandleTable_CloseFinished` | none |
| 0x4E29A0 | `EAThread_WaitForEnd` | stutter, crash |
| 0x4E2640 | `EASemaphore_AddCountAfterDebt` | stutter |
| 0x68E4A0 | `RenderBufferSet_dtor` | none |
| 0xD74100 | `ScriptHost_ExceptionToStringDropped` | crash |
| 0xD72760 | `ScriptObjectMap64_EraseKey` | stutter |
| 0x688850 | `MessageServer_RemoveHandlerForIds` | none |
| 0x740920 | `DebugDraw_Update` | none |
| 0x740450 | `DebugDraw_dtor` | none |
| 0x7405D0 | `DebugDrawTimedLines_UninitializedCopy` | none |
| 0x740170 | `DebugDraw_AddLine` | none |
| 0x740210 | `DebugDraw_AddCircle` | none |
| 0x735B40 | `ResourceSystem_SetSemicolonList` | load |
| 0xA9E1D0 | `RoomLightMap64_Find` | stutter |
| 0xA77640 | `FireplaceMap_FindGroupOfObject` | none |
| 0xA77760 | `FireplaceMap_FindPartBefore` | none |
| 0xD706C0 | `Atomic64_Exchange` | none |
| 0x6D3940 | `Vector12_InsertValue` | memory |
| 0xAE5560 | `HashMapU16_Find` | stutter |
| 0xAE9240 | `LotRenderer_SetByteById` | stutter |


## Possible fixes and EA bugs (code read, effect [inferred])
`docs/index.md` was searched only for the resource system, with no hit; the other three were not searched there. Of the addresses, 0xD74100 occurs in docs/131, docs/361 and `lostsim-repair-1222.md` and 0x4E29A0 in docs/270; the lines seen there do not name these bugs.
1. 0x735B40 (0x735B73 to 0x735BB6): the find call looks for the running position as a character, from index 0x3B on. 0x3B is the semicolon, so the arguments look swapped and a list with semicolons is not split. The search of 0x730000 to 0x73C000 for the offset found no reader of the string at 0x744, so the effect may be nothing. Not checked: readers elsewhere, and what 0x589080 passes.
2. 0xD74100: a ToString that returns null gives a read at address 8 (0xD74152, 0xD74164 and the loop after it; string characters are at 8). It runs on every script exception that comes back through its callers, and the text is thrown away. Not checked: a crash report with this address.
3. 0x4E1160: with 300 threads in the table the new handle is closed, but 0x4E1200 and 0x4E1270 still store it in the thread slot. Not checked: whether the game ever comes near 300.
4. 0x4E29A0: when the thread record is missing at the start and appears during the wait, the result pointer is set to null, so the caller gets no result word. Not checked: a caller that uses it (0x4E8A6D and 0x8B0B87 pass null).
5. 0x4DBB20 (group 4-2): it opens the file with GENERIC_READ only (0x80000000) and calls SetEndOfFile when the truncate flag is set, without testing the result [verified: disassembly]. SetEndOfFile needs write access, so the file would keep its old content [inferred, from the Windows rules]. The callers 0x76DA2C, 0x87C65F (register ebx, set to 0 before) and 0x898600 pass 0; the flag at 0x7E02B8 (ebx) was not traced, and 0x4A6489, 0x76DCB1, 0x76E179 and 0x8982D0 were not read.
6. 0x4DA3C0 (found by the second reader): when the largest count is reached inside the walk, the jump to 0x4DA52F goes past FindClose (0x4DA50E), so the search handle stays open [verified: disassembly]. Most callers pass 0x100000 as the largest count, so it is probably never reached [inferred]; 0x4DA6AE passes what is left of a total, and 0x58DF85, 0x76DEFD, 0x86A8E5, 0xAAF863, 0xAAF8C2 and 0xEC3A1A were not read.

## Groups 4-2 and 4-3: closed with 31 and 4 rows
- Both checksums were right before and after judging. Two fresh second readers each opened only their own `blind/in0.txt`. `l4-3/addrest.py` merged the rows; the 25 old rows are unchanged and no name or address is double in the `*names*.csv` files here.
- Bodies read again where the two differ, and texts corrected against the frozen proposal:
  - 0x99ED50: the reader takes the first word for a version. It is the offset; the first namer was right.
  - 0x805490: the frozen text was wrong. A record not yet marked is marked AND the event is sent; only an already marked record sends nothing.
  - 0x9A3430: the frozen text said it creates the file; it opens with mode 5, which empties an existing file.
  - 0x58A0F0 and 0x796000: the reader says string; the elements are copied with Variant_Assign.
  - 0xA934F0: level 0 is left out (seen by the reader, right).
  - 0xB01060: floor category 6 also counts when the flag is not 0 (the frozen text had it the other way round).
  - 0xC08D20: new tiles go into room 0 (seen by the reader, right).
- Words that stay [inferred]: "pending" in 0xA9D810 (the reader had low confidence and gave no purpose), the class words marked so in the csv, "fire" in 0x796000.
- 0xB01060 is "pool" because the managed pick code 0xF00D is kPoolDescriptor (ScenePickArgs) and the terrain type 0x40 is LotPool; the reader had low confidence and could not see these.

## Next: for the merge only
docs/51 rows for the inferred words, `run25.sh`, `count.py`. Do not run `l4-1/addlane4.py` again: it writes the csv with only 25 rows.

## Tools
Run in `game-copy/names2`: `python ix.py c ADDR..` (callers), `python ix.py d -4500 ADDR..` (listing), `python b44/bl.py PROP OUT` (blind input), `python cx.py CALLSITE..` (code around a call). `W` in `ix.py` and the path in `write.py` point to this worktree; the older `doc*.py` still point to `fn-names-outward-1224`, do not run them. `ix.py` hides the pushes of saved registers, count them when you number arguments. The local address list is `lane4.txt`.

selftest-all did not run. No process of this lane is alive.

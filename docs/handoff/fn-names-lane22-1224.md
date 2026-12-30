# Function names, lane 22: handoff (2026-12-24)

Branch `feature/fn-names-lane22-1224`, base 83f84fa114. Method and proof standard: `docs/handoff/fn-names-outward-1224.md`. Rows: lane 22 of `docs/data/fn-lanes-new.csv` (60 functions). Names go in `docs/data/fn-names-new-lane22.csv`. Local work files are in `game-copy/names2/b22-1`, `b22-2` and so on (ignored).

## Status
20 of 60 rows done: 20 proven, 0 unproven. Next is batch 5 (`b22-5`): 0xC6E3E0, 0xAB4FD0, 0x6DC110, 0x6DBD30, 0x6DC320. Nothing of it is read yet.

Per batch: save the readings as `b22-G/prop0.txt`, then run `bash b22-tools/pre.sh G [HELPER..]`. It freezes the file, builds the blind input (`data.txt` in the batch folder is added for table contents), and checks names and our uses. Give the callees that matter as helpers.

Closed: the possible endless loop in 0x800B20 is ruled out [verified: disassembly, 2026-12-25]: both callers (0x8010F0, 0x801430) set two guards first (+0x71 = 1, +0x10 = 0), so the callback returns false, and null objects never enter the list. The null gap in 0x800AC0 is closed by the same list fact.

Batch 4 notes:
- The judge agreed on all five, no text changed. The blind second namer had the two dwords of the pair in 0x802D20 swapped; the raw start of 0x802B40 shows the frozen text is right (the first goes to +0x20, the second to +0x24). It gave medium for 0x800AC0, 0x802D20 and 0xC6E320, high for the other two.
- Area words are inferred for docs/51: "AnimationNode" (taken over from 0x801E80; `native/ts3native/float5free.cpp` calls a SACS class with vtable 0x102000C "Walker", which may be the same object, not checked), "Request" (0x800AC0) and "ObjMgr" (from 0xC70150). The record type in 0x8008F0 and the lot byte +0x4BC that selects the first list in 0xC68A40 are not known.
- 0xC6E320 reads the end of the vector once. If a handler of event 0xB or 0x15 added or removed an object of the same owner, the loop would use old pointers. That a handler does this is not shown, so this is no bug report. The callers are 0xACE4A0 and 0xAA9050; that far lots or clouded Sims reach it is not checked.
- Name check: no name taken. No row is hooked or called by `native/ts3native` at its start address.

Batch 3 notes:
- 0x800B20: the judge accepted the action but rejected the frozen name `AnimationNode_FlushPendingEvents` (nothing shows "pending events"). The row uses the judge's name `AnimationNode_SignalWaiters`: docs/62 has host slot +0x124 (0xD77FB0) as the call that wakes a waiter. The blind namer read the same (`WaitList_ResumeAllWithResult`) and also saw that the node is not advanced on a true callback or a null object. The class comes from `AnimationNode_SetState` (0x801E80), which shares the fields [inferred for docs/51].
- 0x850E20: the judge corrected the action. 0x84CE30 is called with flag 0 here, and then it destroys nothing and keeps the effect list (checked in the listing). The symbol name `Locomotion_DestroyEffectList` only fits flag 1. "Style entry" is our own word for the 0x1C byte records at +0x188.
- 0xAB2870: the meaning of visual state bit 0x800, of the model value +0x54 and the owning class are not known.
- The blind namer had medium confidence on 0x850E20, 0xAB2870 and 0x800B20.
- No row is hooked or called by `native/ts3native` at its start address; `vcallsites2.h` and `vcallsites5.h` list two virtual call sites inside 0x850E20.
- Name check: no name taken. Possible EA bugs: none new, only 0x800B20 above.

Batch 2 notes:
- Name check of batches 1 and 2 with the faster `uniq.py` (copied from lane 12, 37 s, all CSV files in `docs/data` and `tools/ghidra/symbols` on 47 naming refs): no name taken.
- The class name in 0x62AC80 (`RefObjectTable`) is our own word; the code shows only the map, the counter and the optional vector.

Batch 1 notes:
- The judge corrected two action texts (0x9D0360: this+0x18 is the allocator name argument, not flags; 0x9D0740: when the previous node is compared). The names did not change.
- 0x61AC10 was first rejected because the blind input leaves out the body of 0x61AB00, which names its object `EASTL fixed_hash_set`. The same judge agreed after reading that listing. The blind second namer saw a constructor but not the container kind.
- The blind second namer had medium confidence on 0x61AC10 and 0x66CDB0 and did not know the class of 0x66CDB0. "RTData" there is inferred for docs/51: `RoutingRTData_Load` (0x66D110) clears and fills the same fields.
- No row is hooked or called by `native/ts3native` at its start address.
- Possible EA bugs: none seen.

Local helpers in `game-copy/names2/b22-tools/` (ignored, copied from lane 21): source `lane.sh` first (`$RUN`, `L ADDR..`), `cx.py` (callers), `around.py START END` (raw disassembly), `nat.py G` (our uses), `uniq.py G` (about 40 s, leaves out lane 22's own list), `pre.sh G`, `judge.md`, `fin.py G`, `ho.py`, `push.sh "message"`. The old worktree path in `ix.py` is fixed. Pass callees that matter as helpers to `bl.py` (third argument on). The blind namer reads `C:/ts3wt/_blind22/bG/in.txt` and writes `out.txt` there.

## Batches
| Batch | Rows | State |
|---|---|---|
| 1 | 0x9D0360, 0x9D0430, 0x9D0740, 0x61AC10, 0x66CDB0 | done, 5 proven |
| 2 | 0x83F920, 0x6234D0, 0x6235D0, 0x62AC80, 0x629B60 | done, 5 proven |
| 3 | 0x99E460, 0x850E20, 0xAB2870, 0x775F30, 0x800B20 | done, 5 proven |
| 4 | 0x800AC0, 0x8008F0, 0x802D20, 0xC68A40, 0xC6E320 | done, 5 proven |
| 5 | 0xC6E3E0, 0xAB4FD0, 0x6DC110, 0x6DBD30, 0x6DC320 | not started |
| 6 | 0x934C70, 0xABF010, 0x798980, 0x583C90, 0x584010 | not started |
| 7 | 0x723890, 0x7418E0, 0xB5F030, 0xD7DD10, 0xC99820 | not started |
| 8 | 0x7886C0, 0x69E070, 0x6A30B0, 0x6A3140, 0x6E3B80 | not started |
| 9 | 0xA4F330, 0xC4D710, 0xEA4BB0, 0xEA4BE0, 0x57B1A0 | not started |
| 10 | 0xA51340, 0x6E9F00, 0xB95A60, 0x4A5620, 0x742DD0 | not started |
| 11 | 0x6B1190, 0xC6CBC0, 0x6E8940, 0x83EA80, 0xB25440 | not started |
| 12 | 0xBE9850, 0xC25850, 0xC87C30, 0xD41FF0, 0x804110 | not started |

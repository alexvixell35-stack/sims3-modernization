# Function names lane F, resource system: handoff (2026-12-24, after leg 1)

Branch `feature/fn-names-resource-1224`, from `feature/fn-names-map-1224`. List: `tools/ghidra/symbols/ts3w-1.67.resource.csv`, 159 names (116 body read in full, 43 inferred, 16 of them with the body read in part). The target of 300 was not reached; the context limit came first.

| Range | What | Functions | Named (all lists) |
|---|---|---|---|
| 0x401000-0x405129 | async file streaming (RWFS), stream requests, stopwatch | 94 | 90 |
| 0x4A0980-0x4B3EBD | ResourceMan, DBPF packages, resource config | 366 | 117 |
| 0x4D8E80-0x4DF599 | file streams, paths, directory watch | 169 | 10 |
| 0x7260E0-0x739FEC | async loader, factories, memory DB, resource cache | 373 | 28 |
| 0x7CC350-0x7DD1D3 | product info, ini, registry, streams | 404 | 15 |

- "Body read" means the full decompiled body, not the disassembly. Names from a body that was cut in the view are marked inferred, "body read in part".
- Spot check, 20 random names against the disassembly: 0 wrong names, 3 wrong evidence texts, all the same error (next point). Outside the sample one inferred name was wrong and is fixed (0x402F70). The fix was applied to every row of the list.
- `RWFS_`/`RWStream_` names are our own words for the roles; the class names are inferred.
- No row overwrites `symbols.csv` or a verified row of `mainthread.csv`. 39 rows also have an automatic name in lane A's list; use the names here for those.

## Findings
- [verified, disassembly] The constants docs/39 calls locks (0xFB24F8, 0xFB2CD0, 0xFFDD34) are not locks: they are in `.rdata` and are pushed as the deadline argument of `Lock_Acquire 0x4E16F0`. The lock is in ecx and belongs to the object: package +0x270 (and +0x2A0 for its file stream), manager +0x170, resource cache +0x58, RWFS device +0x18, stream +0x08. So `DBPF_PackedFile_OpenRecord 0x4A94C0` blocks other readers of the same package only. Counting references to the constant still finds the lock sites, but not which object is locked.
- [verified] `DBPF_PackedFile_Compact 0x4A9B20` rewrites the whole package file while it holds the package lock.
- [inferred] Stutter: a read of that package during a compact waits for the full rewrite.
- [inferred] `RWStream_Destroy 0x403E80` and `RWFS_Device_dtor 0x401740` wait in Sleep loops for a running read; the thread that closes a stream pays for the disk.
- [inferred] `DBPF_HoleTable_TotalBytes 0x4AA4E0` walks the whole tree on each call.

## Working files (gitignored, main checkout, `game-copy/names-f-work/`)
- `todo.txt` and `dec/`: all 1,305 unnamed functions of the five ranges are dumped, Ghidra is not needed again.
- `ls.py <lo> <hi> <min n> <max n> <chars>` prints compact bodies, `add.py < file` adds rows, `spot.py` / `da.py <chars> <addr...>` print disassembly, `vt.py <vtable>` lists slots, `lk2.py` shows the lock object.
- In these bodies `Lock_Acquire(&g0f...)` shows the deadline, not the lock: use `da.py` for the lock.

## Next batch
Most called first (callers). They are nearly all small:
- File range: 0x4DD700 (352), 0x4DDBD0 (229), 0x4DBBA0 (116), 0x4DD660 (100), 0x4DD540 (96), 0x4DD4F0 (90), 0x4DDAD0 (77), 0x4DDFF0 (74), 0x4DDD20 (72).
- Platform range: 0x7D77C0 (559), 0x7D7760 (230), 0x7D7840 (221), 0x7D3AF0 (164), 0x7D8290 (156), 0x7D91B0 (112).
- Loader range: 0x731CF0 (143), 0x739270 (26), 0x72F180 (20), 0x730090 (16), 0x72EC00 (14), 0x726690 (13), 0x733540 (13).
- Then the bodies of 31 or more instructions in 0x4A0980-0x4B3EBD.

No process of this lane is alive.

# Lot names from proven call chains: handoff (2026-12-24)

Branch `feature/fn-names-chain-lots-1224`, from 761881602d. Result: `docs/data/fn-names-chain-lots.csv`, 42 functions: 33 named, 9 unnamed.

It is a separate file because lane rule 2 forbids a name taken from a caller or from structure. The column `evidence` tells the rows apart:

| Value | Meaning | Rows |
|---|---|---|
| `string` | own string | 6 |
| `chain` | role in a call chain, body agrees | 14 |
| `behaviour` | the disassembly shows what it does; the name is ours, not EA's | 13 |
| empty | second namer had another meaning or no name: no name | 9 |

A blind second namer agrees with the meaning of all 33 (first 24 rows: leg 1; 9 rows: leg 4, see below). The first namer was not blind: older names were visible. In leg 1 the proposals were not committed before the answers came in; in leg 4 they were. In both legs agreement was judged by the first namer. The rows 0xAABBC0 and 0x5F0360 rest on low-confidence answers.

## The three functions our hooks use [verified: disassembly, Steam 1.67]
- **0xAABB80** (`userdiag.cpp`): calls slot +0xC of every load/save listener (list at +0x20). One argument, `ret 4`, stops at the first false. The call at 0xAAC2F3 is before the world save; a false ends the save with 0xB. The hook passes the same argument and result on: correct.
- **0xAABBC0** (`userdiag.cpp`): the same with slot +0x14, after the world save (0xAAC34A); a false gives 0xD. Hook correct.
- The log words "pre-save / post-save listeners" say too little: the listeners write data. Only SimService overrides slot +0x14, so the "post-save" phase is the save of the Sims, and result 0xD means that SimService_Save 0x5EFD60 failed. World user data, thumbnails, inventory and scene captures are written in the "pre-save" phase (0xB).
- **0xAB4BC0** (`clouded.cpp`): two arguments (message id, message), `ret 8`. Passes them with lot +0x364 to slot +0x1C of the message server. Does nothing when lot +0xC9 is set, +0x364 is 0 or there is no server. `ClImpKick` builds and sends the message as EA does at 0xAC2133-0xAC2177: correct. It returns no result, so `ClImpKick` returns true, and `g_clImpClears` counts, also when nothing was sent.

## Useful for lots
- Lot load calls 0xAABCA0 and lot save calls 0xAABC50, both with kind 1. All seven listeners do nothing for kind 1 (default stub, or an early return in SimService and ThumbnailManager). These loops are no source of lot-load stutter.
- Listeners (vtable): SimService 0xFE5120, LotContentManager 0x1065D68, ThumbnailManager 0x1088EF8, ObjectDesignerService 0x106BE40, InventoryStorage 0x104C8A4, SceneCaptureManager 0x10522B4, WorldManager 0x1078884. Only 0xAAB380, 0xAAB640, the constructor and the destructor use the singleton pointer.
- WorldManager +0x45 is set while a game is saved and +0x44 while one is loaded. They select between the save game path and the world file path.

## 0xAB4BC0: the silent case and clouding (leg 2)
Facts and sources: last section of `docs/51`.
- Lot +0x364 is the LotRenderer, +0xC9 is set while a lot is emptied [verified]. Message server slot +0x1C is `Post`: queued, delivered on the main thread (docs/61).
- A clouded lot in normal play does not reach the silent case [inferred]. The narrow opening is a placement in Edit Town (BinCommon.cs:823) or an import that failed there.
- If it does happen: `ClImpKick` returns true, `g_clImpClears` counts and `g_clImpKicked` is set although nothing was sent. An existing renderer keeps request bit 1 clear, and `Lot_SetActive` sends again only when +0xC1 changes [verified]. The loaded lot can then keep its imposter until it goes inactive and active again [inferred]. This is visual only; the objects load.
- Suggested fix, not made: in `ClImpKick`, before the allocation, return false when lot +0xC9 is set or +0x364 is 0, and log that once per lot. Also treat renderer +0xD = 0 as not sent, once it is known when that happens.

## Direct callees of the three lot functions (leg 2)
Listed only. Leg 3 read some of the bodies, see below.
- Verified: `Lot_Load` posts `Lot_CreateRenderer` to the main thread with the synchronous call 0xABE970 (0xACF857-0xACF863), so the loading thread waits for it.
- `Lot_Load` 0xACF520, unnamed: C6DF70 C713C0 AC68D0 4F5E60 4F5CE0 4F55A0 AB1F90 AB8CF0 AB4680 A946A0 A8F6B0 A8F7C0 AB6D60 446710.
- `Lot_FinishLoad` 0xACF170, unnamed: AB4920 ACBC90 B552B0 C0A1D0 B6E4F0 B587D0 A952C0 B675F0 AC72E0 ACF080 6243D0 631C20 8295E0 637900 80B490 ACE220 AB69F0.
- `Lot_Save` 0xACB8A0, unnamed: ACB2C0 A8CB60 408890 40E920 C67EA0 4EF330 AB1E60 C6DE80 AC5E30 AB49C0 C6EFA0 C6ED40 9715A0 C5FB00 C71C90.
- 0x7D7xxx and 0x7D6xxx are resource functions and belong to the other lane.

## Leg 3: bodies read, names proposed (answers: leg 4)
All facts here: disassembly, Steam 1.67, unless marked [inferred]. The proposals below were committed (808b195e3e) before any answer.

**Correction:** our site 0xACF0EA is not in `Lot_FinishLoad`. It is in 0xACF0C0 (callers 0xC63040 and 0xC654F0). Only 0xACF3CF is in `Lot_FinishLoad`.

| Address | Proposed name | Grade | What the body does |
|---|---|---|---|
| 0xACBC90 | Lot_LoadArchitecture | behaviour | opens the stream context at lot +0x3A8 and calls 0xACA060; without a context, or when its ok byte ends false, opens lot +0x70 through 0xC6DFC0 and calls 0xACA060 once more; returns the ok byte |
| 0xACF080 | Lot_TrimEmptyTopLevels | behaviour | first 0xACF040, then lowers the top level while it is empty |
| 0xACF040 | Lot_TrimEmptyBottomLevels | behaviour | raises the bottom level while it is empty |
| 0xABC730 | Lot_IsLevelEmpty | behaviour | asks basement, roof, floor, partition, stairs and object layers |
| 0xACEF70 | Lot_SetLevelRange | behaviour | (min, max) into +0x17C / +0x180 through 0xACEEE0, message 0x41F9E24, 0xA97940, World_FireLotLevelInfoChange |
| 0xACE220 | Lot_RefreshBuildableShell | behaviour | shell object +0x2E8: when its key (+0x310/+0x314) changed, removes and adds its cells and rebuilds the floor tiles |
| 0xACD140 | Lot_AddObjectCells | behaviour | counterpart of Lot_RemoveObjectCells 0xACD7B0 (body now read to its end: it does more, see leg 4) |
| 0xA934F0 | FloorManager_RebuildAllTiles | behaviour | loops over levels x width x depth, one 0xA92DE0 per tile |
| 0xACF0C0 | Lot_EndEdit | behaviour | partitions, platforms (our gate), level trim, bounds, releases the objects at +0x428 and +0x42C |
| 0xAB6D60 | Lot_UpdateBounds | behaviour | box at +0x230, world event 0xF, message 0xED57CCD |
| 0xAB4920 | Lot_LoadRoutingData | chain | opens +0x3A8, calls RoutingWorld_LoadLotData 0x82CA10 |
| 0xAB1E60 | Lot_SaveRoutingData | chain | RoutingSystem_SaveLot 0x8361B0, RoutingWorld_SaveLotData 0x82C820 |
| 0xAE59B0 | LotRenderer_Init | chain | called by Lot_CreateRenderer 0xAB4A20 after the constructor; copies lot fields, registers the renderer |
| 0xACE4A0 | Lot_ImportContents | chain | IC_DownloadContent_ImportLotContentsImpl 0x997540 > 0xAD5000 > here |

### Threads, waits and cost
- `Lot_Load` runs on the sim thread at world load (docs/38). It makes no lock of its own around the wait: the renderer call at 0xACF862 comes before `Lot_FinishLoad` takes the lot lock +0xD0 (0xACF8D8), so this wait cannot deadlock on that lock.
- 0xABE970 has no timeout. On the main thread it runs inline. Otherwise the caller waits in 0x59A500, and runs its own queued jobs meanwhile.
- The main thread runs 0xAB4A20: one 0x400-byte allocation, constructor 0xAE6C20, 0xAE59B0. No file read or loop over objects seen. The constructor was read to 0xAE6EDA; 0xAE54B0 (houseboats) was not followed. Cheap [inferred, not measured].
- The main thread takes such jobs once per frame (0x599A10, docs/36). So each lot can cost the sim thread up to about one main frame plus the job [inferred]. For N lots that is up to N loading-screen frames of load time, not in-game stutter. Not measured; a timer around 0xACF862 would settle it.
- 0xACA060 (via 0xACBC90): sim, file reads, creates the deck, terrain, basement and partition managers. Read to 0xACA539; the rest is from docs/370 section 36.1.
- 0xACE220: sim. Expensive only for a lot with a buildable shell whose key changed: a full tile loop, and 0xA92DE0 allocates a message per tile part. Other lots skip it at the call site (+0x2E8 = 0).
- 0xACF080: sim, only for lot files older than version 0x25, or at the end of an edit when +0x426 is set (the constructor sets it).
- No main-thread hot spot was found in these functions.

### Our hooks
- 0xACF0EA (`ClGatePlat`): the manager is in ecx and its first field is the lot, as the gate reads it; two arguments, as at 0xB587D4. 0xACF0C0 runs on the lot that was active (0xC63040, modes 0xC9, 0xCA, 0xCC) or on the active lot when the mode changes (0xC654F0). When the gate skips, the dirty byte +4 stays set. No fault found.
- 0xACF3CF (`[LoadProf]`): the call runs only for lot files older than version 0x45, so the row `RoutingSystem_LotLoadFloorUpdate (Lot_FinishLoad)` reads 0 for newer lots. That is not a broken hook.

### Scope test for the callee lists
Named in our native code: B6E4F0, B587D0, B22B00 (`clouded.cpp`), 631C20 (`rtoro.cpp`), C6DE80 (`treedrop.cpp`). The other callees are touched only indirectly; not read unless listed above.

## Leg 4: answers of the blind second namer
It got one file: the 14 bodies and the bodies of their direct callees (cut at 900 characters), with the strings of the exe and without our names. It reports that it opened nothing else.

| Grade | Accepted | Refused |
|---|---|---|
| `behaviour` | 8: 0xACBC90, 0xACF080, 0xACF040, 0xABC730, 0xACEF70, 0xACE220, 0xA934F0, 0xAB6D60 | 2: 0xACD140, 0xACF0C0 |
| `chain` | 1: 0xAE59B0 | 3: 0xAB4920, 0xAB1E60, 0xACE4A0 |

- 0xACD140: our proposal was too narrow. The second namer says `Lot_AddObject`, and the full body supports that.
- 0xACF0C0: same actions, but only the callers show that an edit ends there.
- 0xAB4920 and 0xAB1E60: `unknown`; the bodies do not show that the data is routing data.
- 0xACE4A0: answered `Lot_Load`, perhaps an import variant. That name belongs to 0xACF520.
- 0xACF080 is named `Lot_TrimEmptyLevels`, the second namer's name: it trims both ends.
- Weakest accepted rows: 0xA934F0 and 0xAE59B0 (low confidence). For 0xAE59B0 the second namer gave the method only; the class comes from the chain.

The findings of leg 3 are in the last section of `docs/51`.

## Next
1. A fresh proposal for 0xACD140 (`Lot_AddObject`) would need a new blind check. Read the rest of 0xACA060.
2. 0xC6DE80, 0x631C20 and 0xB675F0 (ponds, clouding).
3. Who calls 0xAEA440, and can renderer +0xD be 0 for a live lot?
4. The unnamed rows of `fn-names-regrade-lots.csv`: only rows that pass the scope test; not sorted yet.

Extra local tool: `off.py OFF LO HI [w]` lists the instructions that use `[reg+OFF]` (with `w`: only writes).

Local tools: `game-copy/ghidra-names-a/work/chain-lots/` (`ix.py`: callers, vtables, disassembly without Ghidra; `strs.py`: functions by string; `write.py`; `blind-28.txt`: what the second namer saw in leg 1; `blind14.py` writes the leg 4 file `../blind-b/in.txt`). The function ends in `F.tsv` cut the last instruction. selftest-all did not run. No process of this lane is alive.

# 1047. Subsystem map of TS3W.exe 1.67 (lane B, leg 1, 2026-12-24)

Static only, no game run. The map is `docs/data/subsystem-map-1224.csv`: 77 address ranges, one label each, over the 38,952 functions of the patched Ghidra 12.2 project. **No new function names in this leg**: the deep names of step 3 were not started (context limit).

## Method
1. `tools/ghidra/FnFacts.java` (read-only) writes one line per function: size, call targets, global references, strings.
2. The game's own allocation tags ("Component/Class/member") name the component in many functions. Tags and verified names of `ts3w-1.67.symbols.csv` were listed in address order. The range starts and labels were set by hand from that list and are in `tools/ghidra/subsystem-map.ts`.
3. The script moves each start by at most 15 functions to the gap that the fewest local calls and shared globals cross, then counts functions and evidence.

Repeat: run `FnFacts.java <out.tsv>` headless on the project, then `node tools/ghidra/subsystem-map.ts <out.tsv>`.

## Coverage
| Confidence | Functions | Share |
|---|---|---|
| high | 35,057 | 90.0% |
| medium | 3,692 | 9.5% |
| none (unknown) | 203 | 0.5% |

Read these shares with care:
- They count functions **inside a labelled range**. They do not mean each function was checked. All labels are [inferred] from evidence in the range; few functions carry a tag or a verified name themselves (columns `verified_names`, `functions_with_strings`).
- Confidence was set by hand: high = tags or strings that agree through the range, mostly with verified names; medium = one kind of evidence or a mixed range.
- Edges can be off by some functions. Small foreign islands inside a range are not split out, for example animation functions at 0x93E500-0x942000 inside the objects range.
- `functions_with_strings` counts any text of four letters or more, also shared build paths, so it is an upper bound for tags.
- Code that Ghidra has not made a function is not counted (0xD81840 is a known case).
- `subsystem` "Mono VM" at 0xD9D2D0-0xE39C5F rests on the native body range in docs/130, not on strings.

## Rank for stutter
Column `stutter_rank`, 1 = first. Only routing has a measurement behind it: docs/669 puts 60.8% of the sim thread's CPU in hitch windows into 0x618000-0x680000 (one Isla Paradiso run, 11 hitches). The other ranks are judgement [inferred].

## Next legs (lanes C and D own Mono, GC, allocators and the renderer)
| Order | Range | Functions |
|---|---|---|
| 1 | routing core 0x61A460-0x67DC3A | 1,102 |
| 2 | routing world and jobs 0x806700-0x837B49 | 516 |
| 3 | routing host 0x74A850-0x766DF7 | 242 |
| 4 | lots, LOD creation, save 0xAAB320-0xB08938 | 1,428 |
| 5 | world manager 0xC5D010-0xC7E49C | 395 |
| 6 | async loader and resource cache 0x7260E0-0x739FEC | 373 |
| 7 | locomotion 0x837B60-0x861128 | 387 |

First candidates and their caller counts are in `docs/handoff/fn-names-map-1224.md`.

## Routing core: from request to finished path (leg 3)
Every "calls" below is a direct call in the static call list of the project [verified]. The role of a step is [inferred] unless another doc is named. Virtual calls are not in the list.

| Step | Function | Calls |
|---|---|---|
| 0 worker job | `RoutingJob_Execute` 0x81B2A0 | step 1 |
| 1 plan with retries | `PathPlan_WithRetries` 0x661B50 | step 2 |
| 2 whole plan | `PathPlanner_PlanHierarchical` 0x65E0D0 | steps 3 and 4 |
| 3 which lots and portals | `LotSearch_Entry` 0x640E00 | `LotPortalSearch` 0x63EC40, also reached from `LotPlanner_GoalRooms` 0x63F490 |
| 4 plan on one lot | `LotPlan` 0x6410B0 | `LotPlan_Inner` 0x63F6E0, which calls step 5 |
| 5 path in one room | `InRoomPlan` 0x632E40, `InRoomPlanToPoint` 0x632630 | step 6, `QuadCell_Class` 0x66B600 |
| 6 cell A* | `QuadTreeCellAStar` 0x61E500 | `QuadCell_ExpandNeighbours` 0x66BFD0, `AStarOpen_AdvanceMin` 0x61BAF0, step 7 |
| 7 cells to a path | `AStarSearch_ExtractPath` 0x61DD40 | |

Hot functions of docs/669 in this path (its shares, one run):

| Hot function | Place | Caller |
|---|---|---|
| `Polygon_ClipToRect` 0x67C070 | not in the search: footprint add, remove and room ids | `Polygon_ClipToRectNoFlags` 0x67C6A0; `LotRouting_FootprintRoomIds` 0x635440 above it (docs/669 3.1) |
| `LotQuadTree_CollectMasked` 0x669230 | footprint queries on the quadtree | `LotQuadTree_FootprintVisitor` 0x669CD0 |
| `QuadCell_ExpandNeighbours` 0x66BFD0 | step 6 | 0x61E500 and `AStarSearch_Run` 0x61E8A0 |
| `AStarCellTable_Find` 0x664370 | step 6, per neighbour | 0x664590, 0x6645D0 |
| `QuadCell_EdgeCost` 0x66C0C0, `QuadCell_SegmentCost` 0x66BCE0 | step 6, per edge (0x66C0C0 has no direct caller) | 0x66C0C0 calls 0x66BCE0 |
| `QuadLeaf_ClassFromMaskedEntries` 0x667DB0 | below the class getters 0x66B600 and 0x66B670 | 0x66B090 |
| `AStarBucket_InsertSorted` 0x61B880 | step 6, open list | `AStarOpen_Insert` 0x61DF50, `AStarOpen_Update` 0x61DFB0 |

Ideas only [inferred, not measured, not checked against existing features]:
- 0x667DB0 and `QuadLeaf_AnyEntryBlocksShape` 0x667D20 load a 64-bit shape mask per entry. A combined mask per leaf would answer "no entry blocks this shape" with one test; it needs an update at each entry insert and removal.
- 0x67C070 runs for each cell the footprint walk visits. A bounds test that finds cells fully inside a convex footprint could skip the clip for them.

Name conflict, not changed: 0x66B090 is `QuadTreeCellPos_C` in `ts3w-1.67.symbols.csv`, but docs/669 describes it as the recompute of the cell class (`QuadCell_Recompute`).

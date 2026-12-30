# 94. Routing snapshot: change events, architecture and proof plan (I/O study part D)

Written 2026-10-18. Static only; the game was not run, no probe, no native code. Part D of the routing I/O study that PLAN "Routing off-thread" item 6 opened after the wait split (`ip-ar-ab-wait`: A10 moved 33 s of planning off the sim thread, and it came back as +49 ms/s of keyed waits on the game's shared routing data). Parts A-C (docs/91-93, written in parallel) map what the route search reads and writes; this doc covers how our own copy of that data stays in sync with the game, which shape the copy takes, and how we prove both.

Sources: docs/50, 59 §3, 60, 63, 66, 68, 76, 79, 80, 83, 84, 87-90 and `native/ts3native/steerro-test.cpp` (read). New static facts come from capstone 5 on `game-copy/bin/TS3W.exe` (Steam 1.67): a raw `E8` caller index of `.text`, direct-call closures of 5 hops that flag `Lock_Acquire 0x4E16F0` with `0x918` in the 20 instructions before it, `World_FireEvent 0x78F2B0` and `GlobalHandlerChain 0x936C90`, absolute-pointer scans, and a store-displacement scan; plus grep of `game-copy/decompiled`. Scratch scripts stay in the session scratchpad. Ghidra was not needed.

Tags as in AGENTS.md: **[verified]** = read in the disassembly, decompile, source or a run file; **[inferred]** = reasoning, with a ledger row (docs/51 §27, I-94-*). "Direct closure" claims cover direct calls only; vtable and register-indirect calls are not followed.

## 1. Summary

> **Changes 2026-10-18:** §8 added: per world-level input (R base, R type bits, R blocked bits, footprint grid `P+0xDC`, G and its marks, blend layer 0, tuning, door lock state) what the snapshot copies, on which change signal and which hook, and what docs/76 misses (sources: docs/100, 105 §9, 107 §9-§11, 108 §7, 109, 112). Rows E12, E13, E14, E16, E26 and E28 are amended there (§8.3). Phase plan and effort updated in §5: P1 and P3 grew; totals **~13-21 h hands-on (G)** and **~19-31 h (R)**, plus 2-3 clean nights.
>
> **Changes 2026-10-18 (§11):** the P1 runs failed G1 (1,598 / 1,941 writer rows/s BP / IP, 19-38 STARTs/s, start or goal lot dirty at most STARTs). The lot side of §3.2-§3.3 is replaced by **ordered leaf replay into a worker-owned clone** (§11.4): the P1 leaf stubs record each routing-data write, the worker applies the same game functions to its own clone up to the START's sequence number, no lot is copied at START. G1 is rewritten in §11.5; the unattributed callers are mapped in §11.6. Totals **~15-24 h (G)**.

- **Mirror the routing data, not the object world.** The search reads the game's routing structures (lot table, lot graphs, per-lot quadtrees, footprints, portals, lock-key map, world road graph; docs/60 §1.1, docs/83 §2). Those are written only by a small set of routing-world writer functions, and the game itself keeps them in step with objects through its own handlers (footprint component events `0x21`, `0x0E`, `9`, `0x0A`, docs/89 §2). So the sync point for our copy is **the routing-data writer layer**, not the object events of docs/76/79: whatever the game's routing data says, our copy says, bugs included (a carried grandchild whose routing footprint the game never updates is stale in both, which is what "same answer as the game" needs).
- **Every source is now placed (§2).** Footprint writes funnel into `RoutingWorld_UpdateObjectFootprintCore 0x8321F0` (7 call sites, 6 functions) plus the remove leaves `0x82A0C0`, `LotRouting_RemoveObjectFootprints 0x635700` and the lot rebuilds `0x834DC0`/`0x834DF0`/`0x834F00`/`0x8350C0` [verified callers]. The quadtree, lot table, lot graph and polygon writers are the W1-W6 leaves (docs/83 §6) that ts3native already stubs. World/lot lifecycle has `World_FireEvent` ids and the docs/60 §2.5 drain ICs.
- **Coverage gaps (§2.3):** (1) **portal and lock-key ICs** (`AddPortal`, `RemovePortals`, `Add*Portals`, `SetPortalCost`, `SetPortalAgeGenderFlags`, `SetPortalLockStatus`, `AddPortalLocationVariation`, `Footprint*LockKey`) take no `+0x918` and fire no event in their 5-hop direct closure [verified, direct calls]: they need IC binding-slot swaps (no code patch); (2) **door permission is per Sim and managed** (World event 59 callback inside the plan, docs/18): it cannot live in a world snapshot, it stays a per-request call to the sim thread; (3) **frozen ponds** (Seasons: `PathType.FrozenPondPath` exists in SimIFace) have no writer found: until traced, a temperature/season change bumps the epoch; (4) **lazy state**: pending lot updates (`P+0x10E`, applied inside `Route_PlanLocked`), deferred quadtree inserts (flushed at the next query) and first-touch lot graph builds happen inside a plan today; the snapshot must force them on the sim thread at the cut; (5) **houseboat lots** move with no event (docs/76 I-76-8): rebuilt on every cut while one sails; (6) **terrain cell shapes** are replaced on the main thread on LOD change (docs/38 §6), an existing race; heights are static outside build mode and the Meteor IC.
- **Recommended architecture (§3): H, sim-published immutable lot images plus a worker-owned working world.** The sim thread marks lots dirty from the writer-layer barrier, and at a route START (the existing `Route.Plan` handshake) copies only the dirty lots into new immutable images and publishes a version (array of lot-image pointers, refcounted). The worker turns images into its own mutable working copy, so lazy builds and A\* scratch never touch game memory. No job ever reads or locks the game's routing data, which is what removes the A10 failure mode. Memory cap 64 MB for images plus working copy [design], against a 1.34 GB largest free block after a BP session (docs/66).
- **The real fork is which search runs on the copy (§3.4):** G = the game's own search code over a layout-compatible clone (fast to build, but every global the search writes must become per-thread, from the write set of docs/91-93), or R = our own search over our own structures (no shared globals, 2-4x the effort). Decide at gate G2 from the measured global write set.
- **Proof (§4):** a cheap live read-set probe (Frida Stalker block coverage on the route worker only, plus sampled memory-operand callouts for image globals) checks the static maps; an incremental-equals-rebuild audit proves the sync live and offline; a shadow compare of our search against the game's on the same request proves answers; steerro-test-style offline sections run the game's own writers and search on mapped data.
- **Phases (§5):** P1 change counters (observe) ~1.5-2.5 h, P2 read-set probe ~1 h + runs, P3 snapshot plus sync audit ~3-5 h, P4 search shadow ~4-8 h (G), R adds ~6-10 h, P5 A/B ~2-3 h + 1 night, P6 widen and release ~2-3 h + 1-2 nights. Total **~13-21 h hands-on (G)** or **~19-31 h (R)** plus 2-3 clean nights (~2-4 working days calendar) of Claude-with-agents-and-Rodney time, with a go/no-go gate after each phase.

## 2. Change events that alter routing inputs

### 2.1 Principle: two layers

| Layer | What it sees | Use |
|---|---|---|
| **Writer layer (sync source)** | every write to the routing structures, whatever caused it | marks the lot (or the world) dirty; nothing else |
| Event layer (attribution) | object events (docs/76, docs/79), `World_FireEvent` ids, IC slots, drain ICs | epochs (world load, travel, build/buy exit), per-source rates, and the audit's "which change preceded a mismatch" |

Why the writer layer: every object-side path found in docs/76/79/89 ends in the same few routing writers, and some paths have no object event at all (the footprint enabled bit `0x947590`, docs/76 I-76-9; discourage footprints; build tools). Hooking the writers covers them all without a per-source list [inferred, I-94-1].

### 2.2 Source table

> **Changes 2026-10-18:** the table below is the lot-side source list as written. World-level inputs (R bits, footprint grid, G, blend layer 0, tuning) and the amendments to E12, E13, E14, E16, E26 and E28 are in §8; where they differ, §8 wins.

Thread is the sim thread unless stated: every routing writer found runs there (docs/84 §7.3 for `fp+0x20` and `LotGraph_Reset`; docs/60 §1.1; the footprint ICs and object event handlers are sim) [verified in those docs]. Rates are estimates until phase P1 counts them.

| # | Change | Native path to routing data | Hook (prefer existing lists; no new detour where a stub exists) | Rate | Snapshot applies it as |
|---|---|---|---|---|---|
| E1 | Object footprint re-sync (parent changed) | footprint component handler for object event `0x21` (`0x947630` -> `0x947040` -> `RoutingWorld_UpdateSimFootprint 0x833560` -> `0x8321F0`) [verified docs/89 §2] | writer layer: `0x8321F0` entry and the remove leaves (`0x82A0C0`, `0x635700`); attribution: our own node on event `0x21` (docs/76 §3.3 mechanism) | ~1-20/s (prop and carry attach, docs/79) | dirty lot(s) of the object, incremental |
| E2 | Object moved (transform published) | footprint handler for `0x0E` -> `0x9470B0` -> `RoutingWorld_ObjectFootprintFromTool 0x8334A0` -> `0x8321F0` [verified docs/89 §2] | as E1; attribution node on `0x0E` (high rate: count only, docs/79 §1) | non-Sim ~1-30/s; Sims skipped by the game's own test | dirty lot, incremental |
| E3 | Object lot change | footprint handlers for events `9`/`0x0A` -> `0x946160` -> `RoutingWorld_UpdateObjectLot 0x82D280`, `RoutingWorld_UpdateObjectFootprint 0x833680` [verified callers this pass] | writer layer | per lot crossing | both lots dirty |
| E4 | Footprint enabled bit (locomotion start/stop, hidden flags, build tools) | `Footprint_SetEnabled 0x947590` (no object event) -> `0x833560` [verified docs/76, docs/89] | writer layer only (the event layer has nothing) | ~2 per route (I-89-7), ~10-20/s [inferred] | dirty lot |
| E5 | Script footprint enable/reset | `IC_World_ObjectEnableFootprint 0x78D520` (`0x947160`), `IC_World_ObjectResetFootprintState 0x78D5B0`, `IC_World_ObjectSetHiddenFlags 0x78D360`: closure takes `+0x918` at `0x833560` [verified direct closure] | writer layer | script rate, <10/s | dirty lot |
| E6 | Discourage footprints | `IC_RouteManager_Add/RemoveDiscourageFootprint` -> `0x834370`/`0x834860` -> `0x8321F0` [verified callers]; design D already queues them (docs/84 §2.1) | writer layer; D's FIFO is a second attribution point | ~1-10/s [inferred] | dirty lot |
| E7 | Private footprints (social, dynamic Sim footprints) | `IC_RouteManager_AddPrivateFootprint 0x75DCF0` -> `RoutingWorld_AddPrivateFootprint 0x831BA0` (takes `+0x918`); remove `0x754610` -> `0x82A0C0` [verified] | writer layer: `0x831BA0` entry is a new leaf (not in W1-W6) | per social, <5/s | dirty lot |
| E8 | Footprint lock keys | `IC_RouteManager_FootprintAdd/Remove/Set/ClearLockKey(s)` -> `RouteManager_FootprintLockKeyById 0x82B3E0` and the map at `world+0x8B8`; **no `+0x918` in the direct closure** [verified, direct] | IC binding-slot swap (5 slots, docs/59 §3.4 mechanism), record (footprint id, op) | rare | lock-key table row, incremental (world-level table) |
| E9 | Portals added/removed | `IC_RouteManager_AddPortal 0x757E10` -> `LotRouting_AddPortal 0x6379E0`; `IC_RouteManager_RemovePortals 0x74D6B0` -> `LotRouting_RemovePortals 0x6399E0`; `AddStairPortals 0x74B440` -> `0x82F770`, `AddPlatform/PoolPortals 0x74B410` -> `0x82F750`, diving board `0x82F710`, water slide `0x82F730` (all -> `0x82D2E0` -> `0x6379E0`); `AddPortalLocationVariation 0x74D3F0` -> `0x637C30`. **None takes `+0x918`** in its direct closure [verified, direct]; they reach the lot table through the lookups our gate stubs cover [inferred] | IC slot swaps (8 ICs) or one leaf on `0x6379E0`/`0x6399E0`/`0x637C30` (internal callers: lot rebuild `0x832890`, `0x82D2E0`); prefer the slots (no code bytes) and add the leaves only if P1 finds portal writes the slots miss | elevator, velvet rope, trampoline, horse jump, stall, pool and stair changes: rare in live play, bursts in build/buy | dirty lot |
| E10 | Portal cost and age/gender flags | `IC_RouteManager_SetPortalCost 0x758110`, `SetPortalAgeGenderFlags 0x758220`: `LotRouting_PortalsForObject 0x62F760`, then in-place writes on the portal objects; no lock, no leaf function [verified callees] | IC slot swaps (only option: the write is inline) | `Door.SetPortalCost` (privacy situations, door settings), Gialt boulder: rare | dirty lot |
| E11 | Portal lock enable per lot | `IC_RouteManager_SetPortalLockStatus 0x74B490` -> `LotTable_GetIfPresent 0x62FB60`, then the lot entry byte `+0x8F` (store at `0x74B4BD`) [verified]; the planner's `Portal_LockState 0x64F2C0` also clears it (`0x64F4EE`) when the callback says "no listeners" | IC slot swap; the planner-side clear is a search output (docs/91-93) | once per lot load (`Lot.cs`) | lot image field |
| E12 | **Door permission per Sim** | not stored: `Portal_LockState 0x64F2C0` -> World event 59 -> managed `LotManager.PortalLockedCallback` -> `Sim.OnPortalPathPlan` (doors, poles, stalls, elevators, ladders) during the plan, answer cached per plan (docs/18) [verified there] | none possible in a world snapshot (managed state, depends on the Sim) | 2-30 calls per plan with lot legs (docs/18) | **per request**: the worker's existing `Proxy` round trip to the owner thread (`ts3native.cpp` `Proxy`), as A10 does today; option: pre-answer the start/goal lots' portals at START (§3.5) |
| E13 | Build/buy edits (walls, floors, roofs, stairs, pools, placed objects) | tools write through E1-E10 while the clock is paused; on exit `IC_RouteManager_OnExitBuildBuy 0x74B6B0` -> `RoutingSystem_OnExitBuildBuy 0x835240` -> `0x834F00` (walls and floors, `UpdateTerrainFootprints`) and `RoutingWorld_ApplyLotUpdate 0x82B590` [verified callers] | epoch: IC slot `RouteManager_OnExitBuildBuy` (`0x1160DA8`, docs/76 §2.2; `0x835240` itself is `[Verify]`'s, docs/68 rule 3) | ~0-10/h | **lot rebuild** of the edited lot at exit (all lots if the lot is unknown) |
| E14 | Lot load (world load, travel arrival) | `Lot_FinishLoad 0xACF170` -> `0x834DC0` (floor footprints); `RoutingWorld_LockedOp_WorldInit 0x829410` (from `0xAACF60`, `World_LotStreaming 0xC622D0`) [verified callers]; world events `5`, `7`, `0x10`, `0x46` (docs/76) | `World_FireEvent` stub (docs/76 §2.2, not built) plus the world-init leaf | per load | **world epoch**: drop all images, full build after world-load-finished (event `7`) |
| E15 | Lot remove, bulldoze, houseboat create/delete, lot library place | `IC_World_BulldozeLotImpl 0x7868E0` / `DeleteHouseboatLotImpl 0x788800` -> `0xA48CC0` -> `RoutingWorld_RemoveLot 0x829D50` (via `0xAB1EB0`) and `RoutingSystem_RebuildLotRouting 0x835110`; `CreateHouseboatLotImpl 0x792CA0` -> `0x835110`; lot-side create `0xACE4A0` -> `0xAC79E0` -> `0x8350C0`/`0x832890` [verified callers]; world events `0x0D`/`0x0E`/`0x0F`/`0x10` | `World_FireEvent` stub; `0x829D50` is a leaf for "lot gone" | Edit Town, rare | lot added: build; lot removed: drop image (the version keeps the old one alive for running jobs) |
| E16 | Pending lot updates | `P+0x10E` set by `LotGraph_Build 0x63CB90` (`0x63CC1E`) and `0x6236D0` (from `0x63C8E0`), cleared by `RoutingWorld_ApplyPendingUpdates 0x82C420` (callers `Route_PlanLocked`, `RoutingSystem_SaveLot`) [verified store scan and callers]; per-lot `LotTable_LotHasPendingUpdate 0x631A60` | read the flag at the cut | after lot changes | at the cut the sim runs `ApplyPendingUpdates` under `+0x918` (no job holds it any more) before copying, so images never carry pending state [design] |
| E17 | Deferred quadtree inserts | `LotQuadTree_Insert 0x666C50` queues; `LotQuadTree_FlushDeferred 0x666A40` applies at the next query (docs/83 §2) | W1/W2 leaves see the apply, not the queue | per footprint write | at the cut, flush every dirty lot's Q on the sim (the game's own `0x666A40`) before copying [design] |
| E18 | First-touch lot graph builds | `LotGraph_Build 0x63CB90` (W4) and lot-table inserts `0x62E680` (W5) on a miss, inside plans today (docs/80 §2) | W4/W5 leaves | once per lot per change | G: worker builds lazily in its working copy; R: build at image time from our own data |
| E19 | Save | `RoutingSystem_SaveLot 0x8361B0` and `RoutingWorld_Save 0x834FC0` -> `0x834DF0` (lot walls) and `ApplyPendingUpdates` [verified callers]; `IC_World_BuildRoutingDataImpl 0x78AE40` takes `+0x918` in `RoutingWorld_LockedOp_Save 0x8293D0` [verified direct closure] | writer layer (they go through the same leaves) plus `g_rtBusy` (docs/60 §2.4) | per save | dirty lots, or epoch for `BuildRoutingData` |
| E20 | Travel, quit, return home | `IC_GameUtils_TransitionToLoadWorldImpl 0xEC1180`, `...ToNotInWorldImpl 0xEC11B0`, `WorldManager_Shutdown 0xC6B780` (docs/60 §2.5) | the S5 drain ICs (planned there) | rare | close: refuse START, drop the version after the last job; then E14 |
| E21 | Terrain height | `IC_World_LotSetTerrainHeightImpl 0x7897D0` (Meteor only in live play): no `+0x918` in the direct closure, fires world event `0x0F` via `0xAB6D60` [verified]; terrain footprints rebuilt through `RoutingWorld_EnsureTerrainFootprints 0x8341D0` (from `RoutingWorld_SurfaceAtPoint 0x834B80`) and `0x831710` [verified callers] | `World_FireEvent` id `0x0F` | ~never | lot rebuild |
| E22 | Terrain cell collision shapes | main thread, `WorldTerrain_Update` on LOD change (docs/38 §6) | none needed if heights are copied at the world epoch; otherwise the live query stays as today (existing race, not ours) | 64 per 7 min (docs/38) | static per load [inferred, I-94-6] |
| E23 | World road and footpath graph | built at world init and `BuildRoutingData` (docs/60 §1.1) | E14/E19 epochs | per load | static per load [inferred there] |
| E24 | Water | `IC_RouteManager_SetOceanPortalOwner 0x74B470` -> `0x829520` (3-function closure, no lock) [verified]; pond levels read-only ICs | IC slot swap (rare) | rare | world-level row |
| E25 | Seasons: snow, weather | `IC_World_LotSnowUpdate 0x789560` posts to the message server only (8-function closure, no routing writer) [verified]; `IC_World_SetObjectSnowImpl` writes a visual component [verified callees] | none | weather rate | no routing effect [inferred, I-94-7] |
| E26 | Seasons: frozen ponds | `PathType.FrozenPondPath` (SimIFace) and `RoutingComponent` branches exist; **no writer of the frozen state found** | gap: until traced, world epoch on season and temperature change (managed `SeasonsManager` events, ts3fixes listener) | a few per season | world epoch [gap, I-94-8] |
| E27 | Lot streaming (camera, active lots) | `Lot_SetActive 0xAC20E0`: scene add/remove only, no world event (docs/76 I-76-4) | none; P1 confirms the writer layer stays quiet during a camera pan | camera | none [inferred] |
| E28 | Houseboat sailing | lot parented to the boat object; no per-move event (docs/76 I-76-8) | always rebuild a sailing houseboat lot at each cut | while sailing | lot rebuild per cut |
| E29 | Sims in motion | a walking Sim's footprint is inactive (I-89-7); steering avoidance is not a planner input | E4 covers start/stop | per route | dirty lot |
| E30 | Tomb rooms (World Adventures) | `TombRoomManager` room reveal; routing effect not mapped (docs/76 §2.1) | treat tomb lots as always rebuilt, like docs/76 | rare | lot rebuild per cut |

### 2.3 Gaps, ranked

| Gap | Risk if missed | Closure |
|---|---|---|
| Portal and lock-key ICs with no event and no lock (E8-E11, E24) | stale portals: a route through a removed velvet rope or an elevator that is gone, or a missing new one | 15 IC slot swaps (no code bytes, docs/59 §3.4 mechanism); P1 counts leaf writes with no recorded source (must be 0) |
| Door permission per Sim (E12) | wrong door answer if cached across plans | never snapshot it; per-request proxy (today's behaviour) |
| Frozen ponds (E26) | routes over or around ice differ from the game's | epoch on season/temperature change; trace the writer before P4 (ledger I-94-8) |
| Lazy state inside plans (E16-E18) | images with pending updates or unflushed inserts answer differently | force at the cut on the sim thread; the audit (§4.2) compares after the same forcing |
| Writes the leaves miss (cached-pointer writers, register-indirect calls not followed) | silent divergence | P1 "unattributed write" check plus the live audit; the docs/79 store scan method on the routing structures |
| Houseboats and tombs (E28, E30) | stale lot transforms or rooms | always rebuild while present |

## 3. Snapshot architecture

### 3.1 Options

| | A. Double-buffered immutable snapshot, published by the sim at IC points | B. Worker-owned copy updated from a change queue | **H. Per-lot immutable images + worker working copy (recommended)** |
|---|---|---|---|
| Who copies game data | sim, whole world or dirty lots | sim records changes; the worker must not read game memory, so the record has to carry the data (serialised footprint, portal) | sim, dirty lots only, at START |
| Consistency | one cut, consistent by construction | the queue order must replay the game's writer semantics on our copy exactly (a second implementation of every writer) | one cut per START; lots copied whole, so no replay semantics |
| Sim cost | full copy per publish: too much unless incremental | lowest (append records) | dirty lots only: ~20-60 writer calls/s touching 1-5 lots [inferred] |
| Worker writes (lazy builds, A\* scratch, refcounts) | impossible on an immutable shared copy | free | free (the working copy is the worker's) |
| Memory | 2x routing data | 1x + queue | images (shared between versions) + 1 working copy: ~2x, old images freed when no version holds them |
| Failure mode | stale between publishes | replay bug = permanent divergence until an epoch | a missed dirty mark = stale lot until its next change (the audit finds it) |

B's catch is decisive: a record must carry everything the writer read (the object's footprint polygons, its lot, its level, its flags) or the worker would read live objects, and applying it means reimplementing `UpdateObjectFootprintCore` and the portal writers on our copy. H copies the game's own result instead, after the game's writer has run, so there is no second writer to get wrong.

### 3.2 H in detail [design]

> **Changes 2026-10-18:** the cut (step 2) runs under `+0x918` and also refreshes the world-level images of §8.2 (R, footprint grid, G tiles) from their dirty flags; new leaves `0x82B590`, `0x82A190`, `0x636BF0`, `0x62D9F0` and the G-build call sites join step 1 (§8.2).

1. **Dirty marks (sim, at the writer layer).** The leaves of §2.2 record the lot key they touch into a small set (`dirtyLots`, ≤ 64 entries; overflow = all lots dirty). Existing stubs: W1-W6 (`steerro.cpp`, always installed while `[SteerRO]` or its writer set is on) already run on these leaves; they gain a sim-side branch that marks the lot. New leaves: `0x8321F0`, `0x831BA0`, `0x82A0C0`, `0x635700`, `0x829D50`, plus the 15 IC slots of E8-E11/E24. A world epoch counter is bumped by the `World_FireEvent` stub ids of docs/76 §2.2 and the drain ICs.
2. **Cut at START (sim).** In the `Route.Plan`/A10 handshake, before the job is posted: if the epoch changed, full build; else for each dirty lot: `ApplyPendingUpdates` if `P+0x10E` (E16), flush its Q (E17), copy the lot into a new **lot image** (flat arrays: footprint records with polygons per level, quadtree as a footprint index, portals with costs and flags, the lot transform and level data, lock-key rows) and swap it into a new **version** (pointer array over all lots + world-level tables). Unchanged lots share their image with the previous version. Versions are refcounted; the worker holds one per job.
3. **Working copy (worker).** G: the worker materialises each image into game-layout structures in its own heap (lot table node, lot graph, Q, footprint objects with the game's vtables), rebuilt only when the lot's image pointer changed since the last job; the game's search code then runs on it with `world`/`P` pointing at the worker's copy. R: our search reads the images directly.
4. **Per-request data** (route options, lock keys of the route, forbidden portals, ignore lists, valid rooms; docs/91-93 inputs) is copied at START, as A10 does with the start point and kind.
5. **Door permission** (E12): unchanged per-plan proxy to the owner thread; or pre-answers (§3.5).

The game's own planner keeps running untouched on the game's data for every sync plan, fallback and steering query; with H there is no gate, no QL and no `+0x918` wait between them and the worker, because the worker never reads game routing memory.

### 3.3 Memory and rebuild cost

| Item | Estimate | Basis |
|---|---|---|
| Routing data of one world | 10-40 MB [inferred] | "Routing/*" allocation tags (QuadTree, ObjectFootprint, RoutingDataCT, RTData/chunks; docs/60 §1.1); not measured. P1 reads it from the existing `/allocations` tag split |
| H total (images + working copy + one old version during a job) | ~2.2x routing data: 22-88 MB | design |
| Budget cap | 64 MB, refuse to enable above it and log | docs/66: BP largest free 1.53 GB at start, 1.34 GB after 30 min; 64 MB is under 5% of it. Error 12 is not close in these sessions |
| Full build (epoch) | 30-150 ms on the sim [inferred: a few thousand footprints x polygons] | only at world load, travel, build/buy exit, Edit Town: all are loading screens or paused clock |
| Incremental cut | 20-100 µs per dirty lot [inferred]; 1-5 dirty lots per START at ~6 STARTs/s (6,073 async starts in 18 min, PLAN item 6) | ~0.2-3 ms/s sim time; must stay under ~2 ms/s (offload rule, CLAUDE.md) |

A finer cut (per-footprint records instead of per-lot images) is the fallback if the incremental cost misses the 2 ms/s budget.

### 3.4 G or R: the search on the copy

| | G: game's search code on the worker's clone | R: our own search |
|---|---|---|
| Build effort | ~1-2 h build after P3 (materialiser + rebinding the world/planner pointers the search reads) | ~7-12 h (G build plus ~6-10 h writing and matching the A*: lot-level search, portal edges, world A\* over the road graph, path smoothing, result encoding) |
| Answer equality | by construction for the same data, if every global the search touches is private | must be proved case by case; tie-breaks differ (mismatch class M1) |
| Blockers | any global written by the search (A\* scratch `Q`, generation stamp `0x11580C4`, docs/18 S0) that the sim-thread planner also uses: needs per-thread redirection of every such global, i.e. patched code or a TLS swap around the job. **Not possible while the sim also plans** unless the write set is small and redirectable | none on game memory |
| Decision input | docs/91-93 global write set plus the P2 probe | |

**Rule (gate G2):** choose G if the search's written globals are ≤ ~5 addresses that can be redirected by swapping a pointer the code loads (no inline absolute writes), else R. If the worker and the sim both run the game's planner on the same globals, G is a no-go.

### 3.5 Door permission options

1. **Proxy (default):** today's `Proxy` hands each callback to the owner thread; cost is a round trip per (portal, rooms, direction) not yet in the per-plan cache. P2 counts them per job.
2. **Pre-answer at START:** world legs never ask (docs/18), so only the start and goal lots' portals matter [inferred]; the sim asks `Sim.OnPortalPathPlan` for each of those portals before posting the job and ships the answers in the request. Same managed work the vanilla plan does on the sim, but in one batch and without round trips. Build only if P2 shows round trips cost more than ~1 ms/s.

## 4. Proof plan

### 4.1 Live read-set probe (P-RS): confirm the static maps cheaply

Goal: the set of functions and image globals the route search touches in real jobs, compared with docs/91-93. Not a full data trace.

| Level | Mechanism | Cost | Output |
|---|---|---|---|
| L1 block coverage | Frida Stalker `follow` on the route worker thread only, from `RoutingJob_Execute 0x81B2A0` entry to its return, every job; `transform` callback records each new basic block once (compile event), nothing per execution | first execution of each block is slow (compile), then near native; the worker is off the sim thread, so it costs job latency only | set of functions entered (block -> function via `functions.csv`), per job kind; diff against the static closure: functions run but not in the map = map gaps |
| L2 globals | in the same transform, a callout on instructions with an absolute memory operand inside the image (`.data`/`.bss`), sampled 1 job in 20 | callout per such instruction in sampled jobs only | exact global addresses read and written, by function; diff against the docs/91-93 global lists (this is the G/R decision input) |
| L3 heap classes | sampled 1 job in 50: callout on memory operands with a base register, recording (function, operand offset, `VirtualQuery` allocation base bucket); no per-address log | bounded by sampling; ring buffer of 64k entries | per function, which structure offsets are read; cross-check with the read-set tables of docs/83 §2 style maps |
| L4 managed | the existing `InvokeHook`/`HostCallHook` counters per job, plus the MonoMethod pointer | free | managed calls per job (expect only event 59 callbacks) |

Safety (memory: probe safety): test the Stalker script first on a dummy process that runs a mapped `0x81B2A0`-free loop (the steerro-test child), detach cleanly at load end, JS exception handler opt-in. Runs with async on (jobs on the worker), 10 min BP and IP. Sim thread untouched, so the probe does not distort the sim-side numbers it is not measuring.

### 4.2 Sync proof: incremental equals rebuild

- **Invariant S:** at any cut, the image of every lot equals an image built from scratch from the game's live data at that cut.
- **Live audit (`[RouteSnap] Audit=1`):** at every Nth cut (N = 50) the sim rebuilds one lot (round-robin plus every lot dirty in the last cut) from scratch and compares it with the version's image by content hash, then field by field on a hash mismatch. Counters: `snapAudits`, `snapAuditMismatch`, `snapAuditUs`; on mismatch a JSONL record: lot key, differing table (footprints, portals, lock keys, transform), the last 32 dirty marks and their sources (event layer), epoch.
- **Unattributed writes:** every leaf write on the sim with no source recorded since the last cut increments `snapUnattributed` (P1, must be 0 or explained).
- **Mismatch classes:** S1 missed dirty mark (a lot differs and no mark since its last image) = coverage gap, fix the hook; S2 lazy state (pending or deferred insert differs) = cut order bug; S3 off-sim writer (a mark from the main thread or worker) = thread assumption broken; S4 epoch race (world changed during the cut) = drop the version.

### 4.3 Answer proof: shadow compare

At START, the worker runs our search on the version and the game's planner runs as today (sync plan on the sim, or the A10 job with `Kinds` shadow). Compare at collect:

| Class | Meaning | Rule |
|---|---|---|
| M0 | same result code, same node list (positions within 1e-3), same portal ids, same cost | pass |
| M1 | same result and cost, different node list (tie-break) | allowed under R only; logged |
| M2 | same result, cost or end point differs beyond epsilon | 0 under G; under R explain each class |
| M3 | result code differs (success vs fail, or a different fail) | must be 0 |
| M4 | ours refused (unsupported option, kind, lot, epoch mid-flight) | counted, falls back; target < 5% |
| M5 | version stale: a dirty mark for a lot on the path arrived between the cut and the game's plan | not a mismatch; counted to size the staleness window |

Logging: counters `snapShadow`, `snapM[6]`, `snapShadowUs`; a JSONL record per M2/M3 with the request (start, goals, options, Sim id, lots), version id and the dirty marks since the cut, so the case can be replayed offline from a version dump (`[RouteSnap] DumpOnMismatch=1`, capped at 20 per run). (2026-10-18) The per-compare record the G4 report reads is §13.

### 4.4 Offline harness (steerro-test style)

New section K in `native/ts3native/steerro-test.cpp` (mapped TS3W.exe, random lots, lot tables, quadtrees and footprints with the game's vtables, as sections A and E already build):

| Case | What runs | Pass |
|---|---|---|
| K1 sync | random sequences of the game's own writers on the mapped data (`0x8321F0`, `0x833560`, `0x831BA0`, `0x82A0C0`, `LotRouting_AddPortal 0x6379E0`, `RemovePortals 0x6399E0`, `LotGraph_Build`, `LotTable_Insert`, flush `0x666A40`) through the installed leaf stubs; cut after random steps | incremental version == fresh full build, every cut (invariant S); seeds 1-4 x 3000 |
| K2 cut order | a pending update and a deferred insert left open at the cut | images equal to a build after the game's own `ApplyPendingUpdates` and flush |
| K3 search (G) | the game's lot search and world A\* on the game's data vs the same code on the worker clone | M0 for every case (2026-10-19: built for the in-room search on the replay clone, §13.3) |
| K3 search (R) | the game's search vs ours on the same data | M3 = 0, M2 classes listed |
| K4 concurrency | sim-thread writers running while the worker searches an older version | no read of game memory by the worker (guard page on the mapped game heap during the worker's run); answers equal to the version, not the live data (2026-10-19: built without the guard page, writes between plans and uncut writes, §13.3; it found the clone's live parent links, I-94-193) |
| K5 lifetime | versions released while a job holds one; lot removed mid-job | no use after free (debug heap), refcounts back to 0 (2026-10-19: the replay clone's form, a clone path outliving its lot copy, §13.3) |

`tools/emu` specs (docs/63) for the pure pieces: the image builder's footprint polygon copy and the hash.

### 4.5 Live jobs

All on `queues/clean-night*.json` (clean machine, CLAUDE.md), 10 min per profile job, 18 min ABBA for A/B, fail-fast waits.

| Job | Phase | World | Duration | Pass |
|---|---|---|---|---|
| `bp-snap-events`, `ip-snap-events` | P1 | BP, IP | 10 min | per-source rates logged; `snapUnattributed` 0 or every hit explained |
| `bp-snap-events-bb` | P1 | BP + repro `snap-buildbuy-edit` (enter build, add a wall and a door, place a stair, exit) | 10 min | E13 rebuild fires once per exit |
| `bp-snap-events-portal` | P1 | BP + repro `snap-portal-churn` (velvet rope place/remove, elevator ride, lock a door) | 5 min smoke | E8-E11 slot counts > 0 |
| `bp-snap-readset`, `ip-snap-readset` | P2 | BP, IP, async on | 10 min | P-RS outputs; map gaps listed |
| `bp-snap-audit`, `ip-snap-audit`, `sv-snap-audit` | P3 | BP, IP, Sunset Valley | 10 min | `snapAuditMismatch` 0 over ≥ 5,000 audits per world; cut cost ≤ 2 ms/s; memory within cap |
| `snap-travel-audit` | P3 | BP -> France -> BP (travel repro) | one round trip | epoch fires at each load, 0 mismatches after |
| `bp-snap-edittown` | P3 | repro `snap-bulldoze` (Edit Town bulldoze + place a lot) | 5 min | E15 handled, 0 mismatches |
| `bp-snap-shadow`, `ip-snap-shadow` | P4 | BP, IP | 10 min | ≥ 10,000 compares per world; M3 = 0; M2 = 0 (G) |
| `bp-snap-ab`, `ip-snap-ab` | P5 | BP, IP, `--ab routesnap` | 18 min ABBA | §5 gate G5 |
| `bp-snap-soak` + save matrix | P6 | BP 45 min, save BP/SV/IP | 45 min + matrix | 0 crashes, 0 stuck Sims above baseline (logged only), 0 audit mismatches |

Repros named here are new `repros.json` entries with agent actions (memory: repro actions), added in the phase that first runs them.

## 5. Phased build plan and gates

> **Changes 2026-10-18** (§8): P1 gains pass-through counters on the four new leaves and the G-build call sites (~+0.5 h); P3 gains the world-level images (R, footprint grid, G with mark tiles, blend layer 0 and tuning) and their audit (~+1-2 h); G3 checks them. P2, P4, P5 and P6 unchanged. The docs/105 door scheme (including the `CommonDoor.ImportContent` refresh) is costed in docs/105, not here.
>
> **Changes 2026-10-18 (§11):** G1 below is superseded by §11.5 (design B limits); P1b (§11.7, ~1-1.5 h + a count run) comes before P3; P3 becomes the clone, recorder and replay (~4-6 h), P4 loses the materialiser (~3.5-7.5 h for G).

Effort in wall-clock hours for Claude with agents and Rodney, from measured pace (build, game runs, fix rounds); clean nights run unattended and are listed separately.

Figures were converted 2026-10-18 from the older coarse "d" unit.

| Phase | Work | Effort | Gate to the next phase (go / no-go) |
|---|---|---|---|
| P0 | Static maps: docs/91-93 (inputs, outputs) and this doc | done | the read set of docs/91-93 names every structure §2 hooks |
| P1 | **Built 2026-10-18 as ts3native 0.25.0, `[RouteSnap] Count=1`, counters v46 (§10); not run yet.** Observe-only change counters: sim branch in the W1-W6 stubs, new leaf counters (`0x8321F0`, `0x831BA0`, `0x82A0C0`, `0x635700`, `0x829D50`), 15 IC slot counters, the docs/76 `World_FireEvent` stub (counts by id), object-event nodes for attribution; reserve a counter version (docs/registry.md); hook-sites rows (docs/68); (2026-10-18) pass-through counters with thread class on `0x82B590`, `0x82A190`, `0x636BF0`, `0x62D9F0` and the five G-build call sites, shared with `[ProbeValues]` where it owns the site (§8.2) | build ~30-60 min, game runs 2 jobs ~30 min, fix rounds ~30-60 min; total ~1.5-2.5 h | **G1:** `snapUnattributed` = 0 (or each source added); leaf write rate ≤ ~200/s and dirty lots per START ≤ 5 at p95; no off-sim writer except the known main-thread terrain shapes |
| P2 | Read-set probe P-RS (Frida, worker only) | mostly covered by probe pass 1/2 and Stalker U1 (docs/106, 109, 113); remaining ~1 h + runs | **G2:** executed functions ⊆ static closure + listed gaps; global write set known; G or R chosen by the §3.4 rule; managed calls per job = event 59 only |
| P3 | Snapshot H: cut, images, versions, audit; no search yet (`[RouteSnap] Enabled=0 Mode=0` audit-only); steerro-test K1, K2, K5; (2026-10-18) world-level images of §8.2: R, footprint grid table, G with high-cost tiles and `blockedNodeMap`, blend layer 0 and tuning | build ~1.5-2 h, runs 2-4 jobs ~30-60 min, fixes ~1-2 h; total ~3-5 h | **G3:** 0 audit mismatches on BP/IP/SV, travel and Edit Town, **including** the R image against live R (both docs/108 sums plus a bit-7 hash), the grid table and the G tiles; cut cost ≤ 2 ms/s BP; memory ≤ 64 MB; 0 crashes. A miss here stops the plan before any search work |
| P4 | Search on the copy, shadow only (`Mode=1`): G materialiser or R search; steerro-test K3, K4 | G: build ~1-2 h, shadow runs ~30-60 min, fix rounds ~2-4 h; total ~4-8 h. R adds ~6-10 h | **G4:** ≥ 10k shadow compares per world, M3 = 0, M2 = 0 (G) or explained (R), M4 < 5%, worker job time ≤ the game's plan time |
| P5 | Answers taken (`Mode=2`) for `ReplanFromPosition`, the A10 order; in-load A/B | build ~30-60 min, daytime check ~30 min + one clean-night A/B, fixes ~1 h; total ~2-3 h + 1 night | **G5 (no-regression gate, PLAN.md offload goal):** sim keyed waits not above off (the A10 failure mode: `wait-ab.ts` per site), it/s not down more than ~2% vs off on BP and IP, 0 crashes, 0 new sim-thread waits, 0 audit mismatches; else stop and keep the build off |
| P6 | Widen to `PlanFromPoint`, `Replan`, `Plan`; soak, save matrix, travel; release notes | build ~1 h, release checklist queue ~5-6 h unattended, fixes ~1-2 h; total ~2-3 h + 1-2 nights | **G6:** release checklist (`queues/async-release.json` pattern, drafted as `queues/snap-release.json`, §20) passes with the snapshot on |

Totals: **option G ~13-21 h hands-on + 2-3 clean nights (~2-4 working days calendar)**, **option R ~19-31 h + nights**. The first stop points are cheap: G1 (~2 h in) shows whether the writer layer is closed, G3 (~6-10 h in) whether sync holds live, before any search is written.

What this plan does not cover: steering (`0x82EDB0`, `0x85FD10`) and the other sim-thread routing queries stay on the game's data and keep their own designs (S2, ObstructedRO, SH); with H the worker no longer contends with them, so their waits should fall to the vanilla level, which `bp-snap-ab` measures.

## 6. Symbols added (CSV, append only)

`RoutingSystem_LotLoadFloorUpdate 0x834DC0`, `RoutingSystem_SaveLotWalls 0x834DF0`, `RoutingSystem_ExitBuildBuyLotUpdate 0x834F00`, `RoutingSystem_RebuildLotWalls 0x8350C0`, `RoutingWorld_AddObjectPortals 0x82D2E0`, `RoutingWorld_AddLotObjectPortals 0x832890`, `LotRouting_AddPortalVariation 0x637C30`, `World_RemoveLotCommon 0xA48CC0`: callers verified by the raw `E8` index, roles inferred from them.

## 7. Status: P1+P2 probe built (narrowed to the indirect-target sampler, 0.23.0)

> **Changes 2026-10-18:** the root list below names "R blocked bits `0x82B590`/`0x832890`"; per docs/112 §3.2 the bit-7 writers are `0x82B590` and `0x82A190` (`0x832890` only reads bit 7). A later `snap-vcall-sites.py` pass should add `0x82A190` as a root; the shipped table is left as built.

**Scope (Rodney, 2026-10-18):** the live runs only have to find what static analysis cannot see: the runtime targets of indirect calls in the routing closure (vtable slots of EP and mod objects, the per-search callbacks of `QuadTreeCellAStar`, function pointers). The P1 change counters, the docs/93 return-code counts and the G/R checksums are **not built**; they stay in §5 for later.

**What is built [verified offline]:**

- `tools/snap-vcall-sites.py` (capstone 5, Python like `tools/emu`): direct-call closure (E8 and tail `E9`, 12 hops, stops at `Lock_Acquire 0x4E16F0`, `Lock_Release 0x4E17B0`, `EA_AllocTagged 0x4E3F90`, as docs/91 §4) from 51 roots: `Route_PlanLocked 0x82C6E0`, `Route_PlanCommon 0x7606E0`, the four route ICs, every writer leaf of §2.2 and docs/83 W1-W6, `ApplyPendingUpdates 0x82C420`, R blocked bits `0x82B590`/`0x832890`, G marks `0x670510`/`0x670750`, the portal ICs and leaves (E9) and the lock-key ICs and `0x82B3E0` (E8). Result: **1,723 functions, 1,182 sites** (1,122 `call r/m32`, 60 `jmp r/m32` incl. switch tables) written to `native/ts3native/vcallsites.h` (address, length, instruction bytes). Left out: absolute `[disp32]` forms (import thunks), 11 sites in the first 16 bytes of a function (detour prologues get relocated by us, S3SS and Frida), 4 sites within 16 bytes of an address docs/68, `tools/probe/agent.js` or `tools/frida/*.js` names. `0x80E610` (W6b) has no `functions.csv` entry and is walked up to the next entry.
- `native/ts3native/vcall.cpp`, `[ProbeSnap] Enabled=0` (off): int3 on the first byte of each site; a vectored handler (first in the chain, added only when arming) finds the site in the sorted table, computes the target from the CONTEXT (ModRM/SIB decode of the table bytes), records (site, target) with a count (8 targets per site, more counted as overflow) and emulates the instruction (call: push the return address; Eip = target), so it runs on every thread with no trampoline. Each site disarms itself after `PerWindow` hits (16); every `WindowSec` (30) all sites are re-armed, the first time `DelaySec` (90) after start-up so S3SS and the other start-up patchers see the original bytes. Before each arming the bytes are compared with the table; a site another hook rewrote is dropped for good. An unreadable or null target disarms the site for good and lets the original instruction run (the game's own fault, unchanged). Every window the log gets `vcall SITE -> TARGET n=N [jmp] [out=module]` for pairs whose count changed, and a `vcall window` summary line.
- Counters v43 at `0x15C4` (`vcReady`, `vcSites`, `vcSkipped`, `vcHits`, `vcPairs`, `vcOutside`, `vcOverflow`, `vcFaults`, `vcWindows`, `vcArmed`; docs/registry.md), read by `tools/probe/agent.js`.
- `tools/harness/snap-report.ts <ts3native.log> [...]`: merges logs, names site and target functions (symbols CSV, `game-copy/analysis/functions.csv` when present), flags **NEW** (a TS3W.exe target with no row in `tools/ghidra/symbols/ts3w-1.67.symbols.csv`) and **OUT** (outside TS3W.exe, with the module; `anon` = heap code), prints only those sites unless `--all`.
- Tests: selftest `TestProbeSnap` (decode of 6 forms, target from a CONTEXT, unreadable operand, then a live int3 round trip on our own code: `call [eax+4]`, `call ecx`, `jmp [eax*4+table]`, `call [esp+4]`, self-disarm after the budget, native run after it, kernel32 targets counted outside, 9th target overflow, log line count, a rewritten site dropped at re-arm); `steerro-test` seeds 1 and 2 x 3000 pass; `hook-sites --check` 0 missing; `check-docs-code` ok.

**Cost [inferred, I-94-15]:** each sampled hit is one exception dispatch (WoW64, about 5-15 µs). Budget per window = hit sites x 16. With ~600 hot sites that is ~10k dispatches per 30 s, ~0.1-0.2 s per window spread over every thread, about 0.3-0.6% of one core on average; the worst case is a burst at a window start when one sync plan meets many freshly armed sites (tens of ms, twice a minute). Outside the windows' first hits the sites run native. `vcHits` gives the real count. Frida's `enableExceptions()` (agent.js, opt-in) would put a JS callback in front of every hit: do not turn it on in these jobs.

**Limits:** counts are first-N samples per window, not frequencies; a target seen only after a site's budget is spent in every window is missed (more windows or a larger `PerWindow` widen it). Sites in code reached only through indirect calls are not in the table: a NEW target found in the run is a new root for the next `snap-vcall-sites.py` pass. Per-thread and in-plan splits are not recorded.

**Run (Rodney, clean night):** asi parked at `game-copy/ts3native.asi.snapprobe`; `node tools/harness/queue.ts tools/harness/queues/snap-probe.json` (jobs `bp-snap-probe`, `ip-snap-probe`, 10 min each, env-on settings, seed 12345, `ProbeSnap.Enabled=1`). Then `node tools/harness/snap-report.ts probe-out/queue/snap-probe-<date>-bp-snap-probe-<HHMM>-ts3native.log probe-out/queue/snap-probe-<date>-ip-snap-probe-<HHMM>-ts3native.log`. Pass: no crash, `vcReady` 1, `vcFaults` 0, `vcSkipped` = 0 at arm time (else the log names the rewritten sites), frame times within noise of `bp-env-on`/`ip-env-on`. The answer: the NEW and OUT targets per site, which become docs/91 §4 / docs/82 class rows or new closure roots.

## 8. World-level inputs: copy, change signal, hook (2026-10-18)

> **Changes 2026-10-18:** new section. It folds in docs/100 (G), docs/105 §9-§10 (door mirror; §10 and ledger §55 are on master, merged after this branch was cut), docs/107 §9-§11 (`O+0x58`, footprint grid `P+0xDC`, blend layer 0), docs/108 §7 (live values), docs/109 (dead stamp reader, option bits) and docs/112 (blocked-bit writers, type bits, G build thread). Static design only; no code, no game run. New inferred claims: docs/51 §58 (I-94-17 to I-94-23).

### 8.1 What the new findings change

- **R is static except two bit fields** [verified live, docs/108 §7 F-2 and §6.6; writers verified, docs/112 §3]: at load R equals the `.world` resource `0x05CD4BB3` byte for byte (BP and IP checksums equal `rtdata-decode.ts --checksum`). After that, only the flag byte `+1` of a waypoint changes: bit 7 (blocked) through `RoutingWorld_ApplyLotUpdate 0x82B590` and `RoutingWorld_RestoreLotBlockedBits 0x82A190`, and the type bits `0x1F` (`0x10`<->`0x13`, `0x02`<->`0x15`) through the shoreline step `0x66FD00` of every G build. Bit 7 fills in lazily as lots get their first plan (0 -> 284 in a BP 10-min window), not at load.
- **G is load-time state** [verified live, BP and IP]: built once per load on the **sim** thread (688 ms BP, 505 ms IP), no rebuild in 10 min of play; sea height fixed after load. Its footprint-driven parts (10 high-cost maps, `blockedNodeMap`) still change with every footprint insert and remove (docs/100 §5-§6).
- **Two inputs were missing from the docs/91 list**: P's footprint grid `P+0xDC` (world-level records of footprints that reach outside their lot or have none; read by world cost modes 1-4 for edge bytes 2 and 7, and by goal validation) and terrain blend layer 0 (`0xC6BAB0`, a static per-world mask) [verified, docs/107 §10-§11].
- **One "input" is an output**: `O+0x58` (the path's EditPath footprint skip list) is filled by the PlanCommon tail after the search; the snapshot does not hold it (docs/93 §4.4).
- **Tuning is the compiled default** (`0x673C70`; Sims3.ini does not replace it) [verified live]. **Dead code** the search need not mirror: the A\* stamp reader `0x61C9B0` and the context bit `0x20` path `0x669530` (docs/109 §2, docs/112 §4.1). Option bits seen live: `0x4`, `0x1/0x2/0x8/0x10`, and `0x200000` in IP only (docs/108 §7 U6); they are per-request inputs, copied at START with the route options (§3.2 step 4).

### 8.2 Per input: what the snapshot copies, when, and the hook

Thread notes: `0x82B590` runs on the async worker inside `Route_PlanLocked` when the game's async jobs are on (171 of 256 calls in BP), and `LotGraph_Build` (which reaches `0x82A190`, `0x636BF0` and `0x62D9F0`) runs inside jobs too; the stubs therefore set their dirty flags with interlocked operations, and the cut copies under `+0x918` so no writer runs during the copy [inferred, I-94-23].

| Input | Snapshot copies | Change signal | Hook (owner rule: docs/68 rule 3) | docs/76 covers it? |
|---|---|---|---|---|
| **R base** (records, offset table, components) | the whole record array (`world+0x54`: `+0xC`, size `+0x10`; 0.74-1.17 MB) into an immutable R image shared by versions; the R path may parse the `.world` resource offline instead, then apply the two bit fields | world epoch, taken **after the load's G build**, not at world event `7` alone (the build may come after it [inferred, I-94-18]) | the G-build stubs below give the "load G build done" point | no: event `7` gives the epoch, not the G-build order |
| **R type bits** (`0x1F` of flag byte `+1`) | whole-array recopy (as R base) | G-build epoch: any call of `WaterGrid_Build 0x6734A0` (load message `0x38E3C1E`, build/buy exit, message `0x6EF1610`, `BuildRoutingData`; docs/100 §3.1) | after-call stubs at the call sites `0x834A82` (-> `0x6734A0`), `0x82A098`, and `0x8352F1`, `0x835390`, `0x8358B5` (-> `0x82A030`); `[ProbeValues]` owns these rel32 sites today, so one stub serves both sections (or `[RouteSnap]` takes them and `[ProbeValues]` reads its counter) | no: only one trigger (build/buy exit slot) and no load-order guarantee |
| **R blocked bits** (bit 7) | whole-array recopy when the flag is set (1 MB copy, about 50-100 µs [inferred]; at ~0.4 writer calls/s in play that is far under the 2 ms/s budget). Per-lot recopy (the lot's edge waypoint list as `0x82B590` walks it, plus the R references in the lot's portal words as `0x82A190` decodes them) is the fallback if bursts at load cost too much | any call of `0x82B590` or `0x82A190` since the last cut ("R dirty" flag; lot id recorded for the audit) [inferred complete, I-94-17] | entry detours: `0x82B590` (`83 EC 2C 56 57`, owned by `[ProbeValues]` `PV_LAZY3`: share the stub) and `0x82A190` (`8B 44 24 04 85 C0 56`, 7 bytes, no relative operand, free) [verified bytes, docs/112 §3.4] | partly (docs/112 §3.4): build/buy exit, lot add/remove and lot load (event `0x10`) yes; lazy first use, `World.LotSetEntranceByTargetPoint`, lot and world saves, the `WaterPath_Plan2` rebuild no |
| **Lazy first use of a lot** (bits restored inside a plan) | the cut forces `LotGraph_Build` (through the game's own `RoomGraph_FirstUse 0x63D2F0`, on the sim, under `+0x918`) for the request's start and goal lots if unbuilt, then `ApplyPendingUpdates` (E16), then copies [design; need depends on I-94-21] | per START, only for unbuilt start/goal lots | none new (the leaves above see the writes) | no |
| **Footprint grid `P+0xDC`** | a world-level table in the version: records by cell, grouped by lot id (lot 0 = footprints with no lot), rebuilt for dirty lot ids from the live grid at the cut (docs/107 §10.3) | lot ids passed to `PathPlanner_AddHangingFootprint 0x636BF0` (lot argument; key from `lot+0x48/+0x4C`, null = 0) and `0x62D9F0(lotId, key)`; full rebuild on `PathPlanner_Reset 0x635B70` (world load, clear, destroy = world epoch) [inferred complete, I-94-19] | entry detours on `0x636BF0` and `0x62D9F0` (not in any docs/68 row; prologue bytes and relocation to check in P1 with `hook-sites.ts --check`) [design]. Upstream writer leaves (§3.2 step 1) alone are not enough: `LotGraph_Build` and `Lot_FinishLoad` reach the grid without them | partly: object events `0x21`/`0x0E`/`9`/`0x0A` cover object moves; not the enabled bit (I-76-9), lazy lot builds or the remove at `Lot_FinishLoad` |
| **G cells, passability maps, body table, shoreline trees** | whole copy (about 0.5 MB cells + 5 x 0.26 MB maps + small trees, docs/100 §10) | G-build epoch (as R type bits) | the G-build stubs | no |
| **G high-cost maps and `blockedNodeMap`** | copy-on-write tiles of the 10 maps (64 x 64 cells, 4 KB per map tile) + the whole `blockedNodeMap` hash (small) when dirty; never recompute (stale marks after a rebuild are real, docs/100 §12.1) | the same `0x636BF0` / `0x62D9F0` calls (they reach `0x6733C0`/`0x66FB40` and `0x670510`/`0x66F6D0`); dirty tiles from the footprint's bounds widened by one G cell (insert: after the call; remove: before) [inferred exact, I-94-20]; fallback: memcmp of the 10 maps against the last image when the flag is set | the grid detours above; `[ProbeValues]` keeps its own detours on the inner writers | no |
| **Blend layer 0** | the decoded mask (bitmask, 0.5 MB for 2,048 m) per world: from resource `0x05DA8AF6` offline (`rtdata-decode.ts --blend0`) or copied from `[WM+0x54]+0x0C`, vector `+0x2C` layer 0 after load | world epoch; also re-read at build/buy exit and Edit Town exit until a play-time writer is excluded (cheap, clock paused) [inferred: edit-tool brush/undo writers not traced, I-94-22] | none new (world epoch) | yes for the world epoch (events `5`/`7`); exits through the docs/76 build/buy slot |
| **Tuning** | W `+0x8C/+0x90` and the tuning block read by `0x673C70`, once per world load; compare with the compiled defaults and log a difference | world epoch | none new | yes (world epoch) |
| **Door lock state** (not a world snapshot input) | the docs/105 §4.1 **door mirror** (managed, sim side), shipped with the request by the plan prologue; replaces the per-request proxy of E12. **Built lazily** (docs/105 §10): events only mark a lot's door mirror invalid; the plan prologue at START rebuilds it for each named lot whose mirror is invalid | invalidate on: E9 portal add, docs/76 world load and lot added, build/buy exit; refresh on `World.DoorLockStateChanged` (IC slot swap of `0x788310`) and the ts3fixes patches of `CommonDoor.AddToOwnerList`, `RemoveFromOwnerList`, `HouseholdSimChanged`; plus **one ts3fixes postfix on `CommonDoor.ImportContent`** (covers every door subclass, including the closed `ElectronicGate` import). Lock changes with no lock event (docs/105 §9.4, §10): `ImportContent` (lock type only; SelectedActor/SelectedHousehold/Pets/OwnerList come back as Anybody), save load through `PersistReader` `FieldInfo.SetValue` (covered by the world-load invalidation, also travel), lot import (bin/library placement, Edit Town rotate: Lot/object `ImportContent` runs after the native `DownloadContent_ImportLotContentsImpl 0x997540`, so after the door's portals likely exist [inferred, I-105-14/16/17]); handler-list identity by `ReferenceEquals` on a ts3fixes static (docs/105 §9.2) | managed patches and one IC slot; no native detour | invalidation points only (world load, lot added, build/buy exit, destroy event `6`); docs/76 hooks see no managed field writes. Live proof: the I-105-8 shadow diff |
| **Water options per request** (boat class, frozen ponds) | nothing world-side: the route option word picks the passability map, and `EnablePondPlanning` the ice (docs/100 §1 items 4 and 6) | per request | none | n/a |

### 8.3 Amended rows of §2.2

| Row | Amendment |
|---|---|
| E12 door permission | the docs/105 scheme (door mirror, lot mirror, plan prologue, native evaluator) replaces the per-plan proxy as the target design; the mirror is rebuilt lazily per named lot at START after invalidation, plus a `CommonDoor.ImportContent` postfix (docs/105 §9.4, §10). The proxy stays the fallback |
| E13 build/buy exit | also a G-build trigger (when `world+0x983` is set) and an `ApplyLotUpdate` caller: both reach the snapshot through the §8.2 hooks, not only through the exit slot |
| E14 lot load | per lot, `Lot_Load 0xACF520` sends routing message `0xF252DC33`, whose handler runs `0x82B590` then `0x82A190` (docs/112 §3.2); the world image is built after the load's G build (§8.2) |
| E16 pending updates | lazy first use also writes R bit 7 directly through `LotRouting_FinishBuild 0x63CAF0` -> `0x82A190`, before any pending flag is applied; the cut forces first use for the start and goal lots (§8.2) |
| E26 frozen ponds | closed (docs/100 §1 item 6): a per-request option, no world epoch |
| E28 houseboat sailing | not needed (docs/100 §8): houseboat lots sit at fixed off-map slots; only create/delete (E15). The Sim-frame half of L7 is still open (docs/100 §12.2) |

### 8.4 What the docs/76 hooks miss

docs/76 gives a world epoch (`World_FireEvent`), the build/buy slots and the object event lists. For the routing inputs above it misses: (1) every G build except the one after build/buy exit, and the order of the load's G build against event `7`; (2) R bit-7 writes from lazy first use, `World.LotSetEntranceByTargetPoint`, lot and world saves and `WaterPath_Plan2`; (3) footprint grid and G mark writes from lazy lot builds and from the footprint enabled bit `0x947590` (I-76-9); (4) every managed door field write: `CommonDoor.ImportContent` (also the closed `ElectronicGate` import and lot import after `0x997540`) and save load through `PersistReader` `FieldInfo.SetValue` (docs/105 §10). The leaf hooks and managed patches of §8.2 cover all four, which is why §2.1 keeps the writer layer as the sync source and docs/76 as attribution only.

### 8.5 Cut order (replaces §3.2 step 2 for the world-level part)

On the sim thread at START, holding `+0x918`: (1) if the world epoch moved, full build (lots, then world-level images) once the load's G build has run; (2) force first use of unbuilt start/goal lots; (3) `ApplyPendingUpdates` if `P+0x10E`; (4) flush dirty lots' quadtrees; (5) if a G build ran since the last cut: new G image and new R image; else if "R dirty": new R image; (6) grid table rows of dirty lot ids; (7) G mark tiles and `blockedNodeMap` if dirty; (8) lot images of dirty lots; publish the version. Steps 5-7 share unchanged images with the previous version.

### 8.6 Open after this pass

- I-94-18: order of the load's G build against world event `7` (count both with a sequence number in P1).
- I-94-20: high-cost cells of a footprint inside its bounds plus one cell (the polygons come from shape slot `+0xDC`, the bounds from `+0x2C`); the P3 audit compares tiles, so a miss shows as a mismatch.
- I-94-21: whether a plan that first-builds its start or goal lot restores that lot's bits before the world A\* reads them (decides whether step 2 of §8.5 is needed).
- The `0x636BF0`/`0x62D9F0` prologues and their relocation (P1, `hook-sites.ts --check`).
- I-107-19 (grid cell and record counts per world) sizes the grid table; I-107-15 (`O+0x58` non-empty rate) does not affect the snapshot.

## 9. Answers to §8 open questions (2026-10-18)

> **Changes 2026-10-18:** new section. Static only (capstone on the Steam exe, raw `E8`/`E9`/`0F 8x` caller scans, one emulator spec); no game run, no native change. Ledger: docs/51 §59 (I-94-24 to I-94-31). The §8 tables are left as written; §9.7 lists the amendments.

### 9.1 I-94-18: the load's G build runs before world event `7` [verified static; event 7 timing inferred]

Order inside `WorldManager_LoadWorld 0xC6CF80` (sim, from `IC_LoadSaveManager_LoadGame_Impl`, docs/38 §5), with the event and message sites:

| Step | Site | Thread | Routing effect |
|---|---|---|---|
| 1. Old world shut down (if one) | `WorldManager_Shutdown 0xC6B780` at `0xC6CF92` | sim | message `0x38E3C6C` |
| 2. **World event `5`** (load started) | `World_FireEvent` at `0xC6CFD6` | sim | none |
| 3. Message `0x38E3C0E`, sync send through `ScriptMessageServer` slot `+0x18` | `0xC6D154` | sim | routing handler branch `0x8353D0` (docs/100 §3.1: `0x38E3C0E` sets `+0x983`); sent only on one branch |
| 4. World init `World_LotStreaming 0xC622D0`, `RemoteCall_PostSync(0, ...)` | `0xC6D176` | main, sim waits | terrain, R load (`0x66D110`, docs/91), blend maps (`0xC2ECA0` through `0xC2EFE0`/`0xC2F000` from `0xC622D0+0x2B8`/`+0x2BF`) |
| 5. Lots: `WorldManager_CreateLotsFromLayer 0xC65E00`, then `WorldManager_LoadLots 0xC678D0` (or `0xC64630`) | `0xC6D105`, `0xC6D264` | sim | per lot `Lot_Load 0xACF520`: event `0x10` (`0xACF78B`), message `0xF252DC33` (`0xACF984`) -> `0x82B590`, `0x82A190` (docs/112 §3.2) |
| 6. `World_PostLoadInit 0xC6AEB0`, `RemoteCall_PostSync(0, ...)` | `0xC6D311` | main, sim waits | sends `0x38E3C1E` to the main `MessageServer` (`0x44C470`, slot `+0x18`) at `0xC6B07B` |
| 7. **G build**: `0x38E3C1E` sync send through `ScriptMessageServer` slot `+0x18` | `0xC6D33A` | sim | `RoutingWorld_OnMessage 0x835300` -> `0x835390` -> `WaterGrid_BuildFromWorld 0x82A030` while `+0x983` is set, then clears it |
| 8. **World event `0x0A`** (save loaded, `[mgr+0x44]` set) or **`9`** (world file) | `0xC6D3E4` / `0xC6D402` | sim | none |
| 9. `RemoteCall_PostAsync(0xC60230)`, return to the managed caller | `0xC6D424` | sim | none |
| 10. **World event `7`** (load finished), then message `0x6EF1610` posted (slot `+0x1C`) | `ScriptHost_PostWorldReady 0x769950` at `0x769993`, `0x7699CF`; from `ScriptHost_ScriptTick 0xD80BC0` (`0xD81222`, `0xD81296`, `0xD814FC`) | sim | `0x6EF1610` reaches `0x8358B5` -> `0x82A030` only if `+0x983` was set again after step 7 |

The live log (docs/112 §5.4) saw the load build at `0x835390` on the sim thread, which is step 7 (step 6 runs on main) [verified live + static]. Event `7` comes later: `0x769950` fires it only when the script host's pending-task counter `+0xA2C` (raised by `ScriptHost_AddPendingTask 0x769930` from the task starters `0xD7EE21`, `0xD7F81C`, lowered in the tick) reaches 0 and `+0xA28` is 0, then latches the counter at -1 [verified]. The load runs inside a script task (the LoadGame IC), and steps 1-9 are one synchronous call on the sim thread, so no tick can fire event `7` between them [inferred: the load task is one of the counted tasks; not traced through the managed side]. Events `9`/`0x0A` come after the build in the same call [verified].

**Answer:** world event `7` (and `9`/`0x0A`) come after the load's G build. A world image built at event `7` holds the post-build R type bits and a full G. The G-build stubs stay for the later builds: the `0x6EF1610` post right after event `7`, build/buy exit, `RoutingWorld_BuildWorldRoutingData 0x8349C0` (world save, `IC_World_BuildRoutingDataImpl`, world-file save `0xC6CC40`, message `0x7FDA974`, sender not found statically).

### 9.2 I-94-20: high-cost cells vs footprint bounds [line extent verified by emulator; bounds rule refuted as stated]

**Line rasteriser.** `WaterGrid_MarkFootprintPolygon 0x6733C0` draws the closed outline of one polygon (8-byte x, z points; edge i -> i+1, last -> first) into each selected class map with `WaterGrid_MarkB 0x670750(x0, z0, x1, z1, 1, class, record)`. `0x670750` steps in 1 m units from the start point (step count `|floor(x1) - floor(x0)| + |floor(z1) - floor(z0)| + 1`) and writes cell `trunc(v) >> 2` (4 m cells; negative values fail the unsigned bounds check). `tools/emu/specs/watergrid_mark_line_extent.py` runs it on 2,000 random segments (30% with end points on or next to 4 m lines): **every written cell lies inside the box of the two end cells widened by one cell**, only the selected map is written, the start cell always is; 147 cases write a cell outside the strict end-cell box, so the one-cell margin is needed [verified, emulator, 2,000/2,000; ftol ran its x87 path, the live SSE2 path truncates the same way]. So the cells of one `0x6733C0` call lie inside the bounding box of its polygon's vertices plus one cell.

**Polygons vs bounds.** In `PathPlanner_AddHangingFootprint 0x636BF0` the bounds (slot `+0x2C(out, 0, 0.0)`) and the stamped polygons (slot `+0xDC(0, list)`) are widened differently [verified]:

- `w` (bounds widening): 0.75 when slot `+0x5C` is true, the agent mask is not all ones and `fp+0x1C & 0xE1C` is non-zero; 0.25 when slot `+0x5C` is false and the flag argument is 0; else 0. The bounds grow by `w` on each side; these widened bounds go to the grid records and to `WaterGrid_BlockedNodesAdd 0x66FB40`.
- `r` (polygon inflation): `w`, plus `slot +0x40() + 0.25` in the first case. When `r > 0` every polygon is offset outward by `r` with `Polygon_Offset 0x832FB0` (per vertex along the corner bisector with a corner factor: constants 0.95, 1.4 and 0.5 in the code, so a vertex can move more than `r` [exact factor inferred]).

So in the first case the stamped outline can reach `slot +0x40() + 0.25` (times the corner factor) past the widened bounds, and the rasteriser adds one more cell. "Bounds plus one cell" is not a safe dirty rule [verified for the widening; whether the un-inflated `+0xDC` polygons always lie inside the `+0x2C` bounds was not checked per shape class].

**Exact rule instead:** take the dirty tiles from the polygon argument at `0x6733C0` entry (vertex box of each polygon plus one 4 m cell). `0x6733C0` is the only insert-side writer of the high-cost maps after load (docs/100 §5), and `[ProbeValues]` already detours it (docs/68): one shared stub. For removes, `0x670510` clears only recorded cells of the record keyed (owner, footprint); the stub records the tiles per key at the `0x6733C0` call (args 1-4 are that key) and marks them again at `0x670510` entry (also a `[ProbeValues]` detour). After a G rebuild the remove finds no record and writes nothing (docs/100 §12.1), so the stale key entry only over-marks. `blockedNodeMap` (`0x66FB40`/`0x66F6D0`) uses the widened bounds and stays a whole-hash copy when dirty.

### 9.3 I-94-21: first use of the start and goal lots comes before the world A\* in the same plan [verified static]

`PathPlan_WithRetries` (from `RoutingJob_Execute+0xCD9`, inside `Route_PlanLocked`) calls `PathPlanner_PlanHierarchical 0x65E0D0`. Its order:

1. Start lot (`[esp+0x50]` non-null): `LotSearch_Entry 0x640E00` at `0x65EB8E`; failure returns 5 before any world search.
2. Goal lot (`[esp+0x58]`): `LotSearch_Entry` at `0x65ECDE`, then per goal candidate at `0x65EDE5`.
3. `LotEdgePortals_Gather`/`Choose`, `ClosestWaypoints_Find`, then **`WorldAStar_Search 0x676260`** at `0x65F809` (retries at `0x65FB99`, `0x65FDA5`).

`LotSearch_Entry`, once `LotTable_Contains` passes, calls `RoomGraph_FirstUse 0x63D2F0` on the lot's outside room (`entry+0x16C`, at `0x640E66`), which calls `LotGraph_Build 0x63CB90` when the entry's built byte `+0x8C` is 0 (`0x63D310`); `LotGraph_Build` reaches `LotRouting_FinishBuild 0x63CAF0` -> `RoutingWorld_RestoreLotBlockedBits 0x82A190` (docs/112 §3.2). No function under `WorldAStar_Search` reaches `LotGraph_Build` (its callers are `RoomGraph_FirstUse`, `LotGraph_RebuildRooms` and their lot-level callers only).

The goal lot is often built earlier on the sim by `Route_GoalStep 0x75C2D0` (`LotPlanner_GoalRooms` -> `RoomGraph_FirstUse`), which `Route_PlanCommon` runs at `0x760BFA`, before `Route_PlanLocked` at `0x760DE1`; the start lot has no such earlier step.

**Answer:** yes, a plan that first-builds its start or goal lot writes that lot's R bit 7 before the world A\* reads R. A version cut before such a plan would hold the old bits, so §8.5 step 2 (force first use of unbuilt start and goal lots under `+0x918` before the copy) is needed. Intermediate lots the world path crosses are never first-built inside the plan; their bits stay as the last builder left them, which the R image copies as is.

### 9.4 I-94-22: blend layer 0 has no play-time value writer; it is reloaded [verified for the blend-map code; values equal inferred]

Code that touches the world-builder layer vector `+0x2C` after load (every function in `0xC21000-0xC24400` that indexes it, plus the 42 callers of the `+0x0C` getter `0x89F6C0`, none of which indexes `+0x2C`/`+0x30` of the result):

| Function | Caller | What it does to `+0x2C` |
|---|---|---|
| `TerrainBlendMap_RemoveWorldBuilderLayer 0xC22D70(index)` | `TerrainRender_UpdateBlend 0xC825F0` at `0xC8265C` with index **1**, when terrain flags `+0x140 & 6` are 0 | frees layer 1, never layer 0 |
| `TerrainBlendMap_CompactLayers 0xC23580` via `0xC23820` | `0xC825F0` at `0xC82B73` | frees a raw 16 x 16 block only when every byte is 0 inside the rectangle and the block lies fully in it, storing the uniform value 0: weights unchanged; also lists the layers with data in the rectangle |
| `TerrainLayerMaps_CopyRegion 0xC220B0` via `0xC22390` | `0xC24720` <- `0xC24800` <- `0xC825F0` | reads layer blocks into a texture buffer |
| `0xC223C0`, `0xC22C30` | `TerrainData_SaveBlendMaps 0xC2C740` (world-file save `0xC6CC40`) | read: presence test, serialise to resource `0x05DA8AF6` |
| `0xC23370` (via the vtable thunk `0xC23430`) | blend map destruction | frees all layers |

`0xC825F0` runs from `WorldTerrain_Update` (render side). The terrain paint helpers (`0xC223E0`, `0xC22360`, `0xC22A70`, `0xC23270`) work on the paint layers `+0x1C`. So no in-place writer changes layer-0 weights.

**But the layer object is rebuilt during play:** `TerrainData_ReloadJob 0xC62AC0` (a rendering job posted by `WorldManager_PostTerrainReload 0xC63840` on the main record queue) reloads the height map, `TerrainData_LoadBlendMap 0xC29DB0` and `TerrainData_LoadWorldBuilderLayer0 0xC29CE0`. `0xC63840` is called by `IC_World_LoadHeightMapRelatedDataImpl`, `0xB04AF0` (`IC_World_BulldozeLotImpl`, `IC_World_DeleteHouseboatLotImpl`, Edit Town `0xD42640`) and `WorldManager_LotRebuildCaller 0xC6BCC0` (world save, `IC_World_BuildRoutingDataImpl`) [verified callers]. The reload reads resource `0x05DA8AF6` again; the only writer of that resource is the save serialiser above, which writes the in-memory layer, so the content round-trips unchanged [inferred]. The map object and its block pointers change, on main, outside `+0x918`.

**Answer for the design:** copy layer 0 as decoded values (offline decode per world, or a copy at the world epoch), never a pointer into the live map. Re-check at the reload points (bulldoze, houseboat delete, Edit Town lot change, world save, `BuildRoutingData`) only if I-94-28 fails; build/buy exit needs no check (no reload there).

### 9.5 I-94-23: writer threads [verified for the routing writers; two non-routing exceptions]

| Input | Writers | Thread and lock |
|---|---|---|
| R bit 7 | `0x82B590` from `ApplyPendingUpdates` (inside `Route_PlanLocked`), `RoutingWorld_RebuildLot`, `RoutingSystem_RebuildLotRouting`, `RoutingSystem_OnExitBuildBuy`, message `0xF252DC33` (`Lot_Load`); `0x82A190` from `LotRouting_FinishBuild` (lazy first use, `LotRouting_SetEntranceTransform`) and the same message | worker only inside `Route_PlanLocked` / `RoutingJob_Execute`, under the job's `+0x918` hold (docs/112 §5.2 measured); every other caller is an IC, a message from `Lot_Load` (sim at load and lot add) or a save (sim) |
| R type bits, G | `WaterGrid_Build 0x6734A0` from `0x82A030` (`0x835390`, `0x8358B5`, `0x8352F1` build/buy exit) and `0x8349C0` (`LotRebuildCaller`, `0xC6CC40`, message `0x7FDA974`) | sim (load: §9.1 step 7, live); none of the 24 `+0x918` acquire sites is in `0x82A030`, `0x8349C0`, `0x835300` or `0x835240`, but the cut runs on the sim, so a sim writer cannot overlap it |
| Footprint grid `P+0xDC`, high-cost maps, `blockedNodeMap` | `0x636BF0`, `0x62D9F0` and their inner writers | sim writer leaves, or inside `LotGraph_Build` on the worker under `+0x918` |
| Blend layer 0 | reload `0xC62AC0` (§9.4) | **main render job, no `+0x918`** (exception 1; values unchanged, so a value copy stays right) |
| World load | `World_LotStreaming 0xC622D0` (R base load, sets up the planners) and `World_PostLoadInit 0xC6AEB0` | **main with the sim waiting** in `RemoteCall_PostSync` (exception 2; before the world epoch, no plan runs) |

**Answer:** every routing-input writer of §8.2 runs on the sim thread or on the worker inside the job's `+0x918` hold, so a cut on the sim holding `+0x918` sees no concurrent routing write. The two exceptions are outside the cut's reach: the blend reload is copied by value (§9.4), and the world-load steps finish before the epoch. Sim-side writers (lazy first use from the goal step, G builds) take no `+0x918` in the vanilla game outside our `[RouteGate]` stubs; they can overlap a running job today, which the snapshot removes for the worker's reads.

### 9.6 Detour prologues of `0x636BF0`, `0x62D9F0`, `0x82A190` [verified]

| Function | First bytes | Stolen bytes | Relative operand | Branch into bytes 1-4 |
|---|---|---|---|---|
| `0x636BF0` | `55 8B EC 83 E4 F0` (push ebp; mov ebp, esp; and esp, -16) | 6 | none | none |
| `0x62D9F0` | `83 EC 4C 53 55` (sub esp, 0x4C; push ebx; push ebp) | 5 | none | none |
| `0x82A190` | `8B 44 24 04 85 C0` (mov eax, [esp+4]; test eax, eax) | 6 (docs/112's 7 with `56` also works) | none | none |

Checked: no `E8`/`E9`/`0F 8x` rel32 in `.text` and no jump inside each function targets entry+1..+4 (callers: 8, 3 and 2). `node tools/hook-sites.ts --check` passes today (347 addresses, 0 missing) because it scans only `native/ts3native` sources; it will need docs/68 §2 rows for `0x636BF0`, `0x62D9F0` and `0x82A190` in the commit that adds the `[RouteSnap]` stubs, and the `[ProbeValues]` row gains "shared with `[RouteSnap]`" for `0x82B590`, `0x6733C0` and `0x670510`. No third-party window in docs/68 §1 is near these addresses.

### 9.7 Changes to the snapshot design

- §8.2 R base / G rows: the world image may be built at world event `7` (the load's G build precedes it); keep the G-build stubs for the later builds (§9.1).
- §8.2 high-cost row: dirty tiles come from the polygon argument at `0x6733C0` (vertex box plus one 4 m cell) and from a per-key tile list replayed at `0x670510`, both on the existing `[ProbeValues]` detours; the footprint bounds are not used for these maps (§9.2). The `0x636BF0`/`0x62D9F0` detours stay for the grid table.
- §8.5 step 2 (force first use of unbuilt start and goal lots) is required (§9.3).
- §8.2 blend row: value copy only; no blend epoch needed while I-94-28 holds (§9.4).
- §8.2 thread note: confirmed for routing writers; the two exceptions in §9.5 need no lock.

## 10. Status: P1 change counters built (0.25.0, counters v46)

> **Changes 2026-10-18:** new section. Build only; the game was not run. Ledger: docs/51 §63 (I-94-32 to I-94-36).

**What is built [verified offline]:** `native/ts3native/routesnap.cpp`, `[RouteSnap] Count=0` (off by default; `Audit`, `Enabled` and `Mode` of §4.2/§5 stay for P3+). Every hook counts and runs the game's code unchanged.

| Layer | Sites | Counts |
|---|---|---|
| Writer leaves (19 rows) | W1-W6 (12 sites, §2.2 / docs/83 §6), W4 `0x63CB90`, `0x8321F0`, `0x831BA0`, `0x82A0C0`, `0x635700`, `0x829D50`, R bit 7 `0x82B590` and `0x82A190`, footprint grid `0x636BF0` and `0x62D9F0`, high-cost maps `0x6733C0` and `0x670510` (§9.2), the five G-build call sites (§8.2), blend layer 0 reload `0xC62AC0` (reload pass only, §9.4) | per row and thread class (sim / route worker / other); on the sim also per source (none, IC, world event, object event, `Footprint_SetEnabled`); G builds per call site with a sequence number against world event 7 (I-94-18 live check) |
| IC slots (39, no code bytes) | the 16 writers of E8-E11 and E24, plus `DestroyPortalHandle`, `MarkRoomForUpdate`, discourage and private footprint add/remove, `OnExitBuildBuy`, `LotClusterTrees`, `DoorLockStateChanged`, the four E5 footprint/hidden ICs, `BuildRoutingData`, bulldoze, houseboat create/delete, `LotSetTerrainHeight`, `LotSetEntranceByTargetPoint`, and the four route ICs | calls, and sim leaf hits inside each IC's frame; the route ICs are the START points |
| World events | `World_FireEvent 0x78F2B0` entry (id = argument 2, read at `0x78F2B3` [verified]) | calls by id (0-94, 95+), off-sim calls; id 7 registers the object nodes |
| Object events | head node (priority `INT_MAX`) and tail node (`INT_MIN`) for 4, 6, 9, 0x0A, 0x0B, 0x0E, 0x18, 0x21 through `ObjectEvents_Register` | calls by id and thread class; writes between head and tail count as object-event caused |
| E4 | `Footprint_SetEnabled 0x947590` entry | calls by class; a source frame |
| START windows | sim entries of the four route ICs | distinct known dirty lots since the previous START (0..5, 6-10, >10), writes per START, STARTs with writes whose lot is unknown, set overflow |

**One owner per address (docs/68 rule 3):** W1-W6 are counted inside the `[SteerRO]` W stubs when that section is on, `0x63CB90` inside `[RouteGate]` site 3, `0x82B590`, `0x82A190`, `0x6733C0`, `0x670510` and the G-build call sites inside the `[ProbeValues]` stubs when that section is on (and `0x62E680`/`0x63CB90`/`0x80E5B0` when it owns them); otherwise `[RouteSnap]` installs its own pass-through stub with the same bytes. The owner's stub calls `SnEnter` first, before any probe swaps the return address.

**Attribution rule:** a sim-thread leaf hit takes the innermost open source frame (IC slot shim, `World_FireEvent`, `Footprint_SetEnabled`; return-address frames as in `values.cpp`), else "object event" while a head node ran and its tail node did not, else it is **unattributed** and its caller (the leaf's return address) goes into a 16-key table. Worker and other-thread hits are counted by class only.

**Lot per leaf:** only leaves that carry their lot (`0x82B590`, `0x82A190` lot pointer argument 1; `0x636BF0` argument 2; `0x635700`, `0x829D50`, `0x62D9F0` lot id arguments 1-2) mark a lot [inferred for the last four, I-94-33]; the others count as "unknown lot" writes in the START window. Resolving a footprint to its lot is P3 work.

**G1 as the report applies it** (`tools/harness/snap-counters-report.ts`, numbers are after - before over the 10-minute window): (1) `snUnattributed` = 0, else OPEN with the caller list to explain or add as a source; (2) writer-row hits (rows 0-16, all threads) ≤ 200/s; (3) known dirty lots per START ≤ 5 at p95 (printed with the share of STARTs that also had unknown-lot writes); (4) no writer-row hit on an "other" thread (the route worker inside its job's `+0x918` hold and the blend reload on main are the known exceptions, §9.5); (5) probe complete (`snReady` bits 0-2, 0 skipped sites, 39 slots, no frame overflow). PASS only when all five pass; any FAIL stops before P2/P3.

**Checks:** selftest `TestRouteSnap` (layout, attribution per source, unwound frames, object nodes on a fake list with the game's priority rule including a stopped chain, START windows and overflow, blend phase filter, G sequence, live entry detour, call site and IC slot on dummies, sharing through the `[SteerRO]`, `[RouteGate]` and `[ProbeValues]` stubs, shared rows carry the owner's bytes); `steerro-test` seeds 1 and 2 x 3000 pass and check all 32 sites and 39 slots on the image; `hook-sites --check` 0 missing; `snap-counters-report.ts --self-check`; `check-docs-code` ok.

**Run (counts only, daytime OK):** asi parked at `game-copy/ts3native.asi.snapp1` (sha256 `cd21cb12330041eef8f9f5b2d1c4aae8d641284e87906db999cce30aebc08dfc`); `node tools/harness/queue.ts tools/harness/queues/snap-p1.json` (jobs `bp-snap-p1`, `ip-snap-p1`: env-on settings, Spring saves, seed 12345, 10 min, `RouteSnap.Count=1`), then `node tools/harness/snap-counters-report.ts probe-out/queue/snap-p1-<date>-bp-snap-p1-native.json` and the same for IP.

**Cost [inferred]:** one pushad stub per hit (~50-100 ns) at the docs/94 §3.3 estimate of 20-60 writer calls/s plus W6 cache rebuilds, the event rates of docs/76 (0x0E is the high one: two extra cdecl calls per transform publish), and ~6 STARTs/s; well under 1 ms/s of sim time. The build/buy and portal repros of §4.5 (`bp-snap-events-bb`, `bp-snap-events-portal`) are not in this queue: they need new agent actions (memory: repro actions) and add only the E8-E13 slot counts.

## 12. P4 design: option G redirect (2026-10-18)

> **Changes 2026-10-18:** new section. Static design only: no code, no game run. New static facts come from capstone 5 on `game-copy/bin/TS3W.exe` (Steam 1.67): the bytes of the five patch sites, a raw 4-byte reference scan of the whole image for the three redirected addresses, and the call shape at `0x64F4D3`. Sources: docs/101 §2-§3 (globals census, the five-site thunk form), docs/109 §2 (stamp reader dead), docs/113 (U1/U3 probe, not run), docs/98 §3.3-§3.4, docs/99 §12.5, docs/93 §4, §8-§9, docs/108 §7 F-7, docs/92 §3.2, docs/87 §10 (A10), `ts3native.cpp` `ServeAsync`, `routegate.cpp` (`kRgSites`, `t_rg`), `steerro.cpp` (S2 clone). The footprint and quadtree image format is decided in §11 (parallel branch); §12.8 names where it plugs in. Ledger: docs/51 §68 (I-94-60 to I-94-69; ids start at 60 to stay clear of rows §11 may add).

### 12.1 Summary

- **Five instruction sites, four thunks** (§12.2). docs/101 §3 names the sites; docs/94 §3.4 only gives the rule. Two sites hold the A\* generation stamp (`AStarSearch_Init 0x61E360` and `AStarSearch_NodeState 0x61E030`). One stamp site is dead code (`0x61CC73` in `AStarSearch_StampReader`, docs/109 §2): we patch it anyway because it costs nothing. One site is the clip scratch (`0x66AC37`) and one is the routing world root (`RoutingWorld_GetImpl 0x836200`). The raw scan finds no other reference to these three addresses that the search could run (§12.2.2) [verified].
- **Corrections to docs/101:** the stamp `add` is **8 bytes** (`66 83 05 C4 80 15 01 01`), not 9 [verified]. **`[RouteGate]` already owns `0x61E360`** (gate site 8, a relocating detour), so the stamp patch must be shared with it (docs/68 rule 3).
- **Thread rule:** each thunk compares the TEB thread id (`fs:[0x24]`) with `g_snapRunTid`. That value is non-zero only while the route worker runs the game's search on the working copy. A match takes the per-job context `g_snapCtx`; any other thread gets the original global. No TLS lookup sits on the hot path, which matters because `AStarSearch_NodeState` runs once per node.
- **The stamp lives with the working copy, not the job** (§12.3). Nodes keep their stamp field from one search to the next, so restarting the stamp at each job would make old nodes look current. The scratch object belongs to the worker. The root belongs to the job.
- **How the copy runs** (§12.4, §12.5): `Mode=1` adds a shadow step to `ServeAsync`. The live A10/`PlanAsync` job runs as today, and its `Route_PlanLocked` inputs and outputs are captured. After the live lock is released and `J_DONE` is published, the worker calls the game's `Route_PlanLocked` trampoline with `ecx` = the working copy's world and a private path list. The door answers are replayed from the live run at the `0x64F4D3` call site, so the clone run makes no managed calls. The worker then compares the two results and keeps the game's answer. The handshake is the same one A10 uses: START, then READY, then collect. Collect does not change in `Mode=1`.
- **Every ts3native stub passes through during a clone run** (§12.4.3). This covers the gate, W1-W6/QL, `[ProbeValues]`, `[RouteSnap]` leaves and `[Verify]`. The `[RouteSnap]` leaves instead mark the touched lot "worker-dirty", and that lot is rematerialised from its image before the next job.
- **Effort:** P4 (G) is **~8-13 h** hands-on plus two 10-min shadow jobs. This replaces §5's 4-8 h. Most of the difference is the stub pass-through rule, the door replay and the output capture, which §5 did not cost (§12.9).

### 12.2 The patch list

#### 12.2.1 Sites [bytes verified, Steam 1.67]

| # | Address (function) | Bytes now | Instruction | Redirects (live -> copy) | Patch kind | Thunk (behaviour) | Owner today |
|---|---|---|---|---|---|---|---|
| T1 | `0x61E360` (`AStarSearch_Init`, first instruction) | `66 83 05 C4 80 15 01 01` | `add word [0x11580C4], 1` | stamp word `0x11580C4` -> `ctx->work->stamp` | call-site redirect: `E8 rel32` to `SnStampAdd` + `90 90 90` (8 bytes) | sim/other threads: `add word [0x11580C4],1`. Clone run: `add word [ctx.stamp],1`, then if it wrapped to 0, set it to 1 and set `ctx.work->wrap`. Saves no flags: the next flag writer is `or ecx,-1` at `0x61E375`, and nothing reads flags before it [verified, I-94-61] | **`[RouteGate]` site 8** (relocating detour, 8 stolen bytes). Shared: when site 8 is installed, its trampoline runs `call SnStampAdd` in place of the relocated `add`, and `routegate.cpp` takes that instruction from `routesnap.cpp`. Otherwise `[RouteSnap]` writes the 8 bytes itself |
| T2 | `0x61E030` (`AStarSearch_NodeState`, first instruction) | `A1 C4 80 15 01` | `mov eax, [0x11580C4]` | stamp read -> `ctx->work->stamp` | call-site redirect: `E8 rel32` to `SnStampLoad` (5 bytes) | eax only: the live dword on other threads, the context dword in a clone run. Only `ax` is used after it (`cmp ax,[esi+0x30]`, `movzx edi,ax`) [verified]. Flags are free: `sub esp,0x10` follows | none (not in docs/68, `native/`, `tools/probe`, `tools/frida`) |
| T2' | `0x61CC73` (`AStarSearch_StampReader`, mid-function, target of `je` at `0x61CC68`) | `A1 C4 80 15 01` | `mov eax, [0x11580C4]` | as T2 | call-site redirect to the same `SnStampLoad` (the branch lands on the instruction start, which is fine) | as T2. Dead in 1.67 (docs/109 §2, I-109-3). Patched so a future caller cannot read the live stamp from a clone run; a counter in the thunk that should stay 0 (`snDeadStamp`) | none |
| T3 | `0x66AC37` (`QuadTreeCell_ClipScratch 0x66AB70`, mid-function) | `B9 80 85 15 01` | `mov ecx, 0x1158580` | clip scratch object (two vectors, 0x20 bytes) -> `ctx->worker->clip` | call-site redirect: `E8 rel32` to `SnClipEcx` (5 bytes) | ecx only. `0x1158580` on other threads, the worker's private object in a clone run. eax and edx are already pushed (`0x66AC30..36`) and must be kept. `mov` leaves flags alone, and so does the thunk | none (`watch-stalk.js` reads it under Frida only: never run both) |
| T4 | `0x836200` (`RoutingWorld_GetImpl`, the whole body; `RoutingWorld_Get 0x8292D0` is `jmp 0x836200`) | `A1 28 91 1D 01 C3` | `mov eax, [0x11D9128]; ret` | routing world root -> `ctx->world` (the working copy's world object) | body replacement: `E9 rel32` to `SnWorldGet` + `CC` | eax only: `[0x11D9128]` on other threads, `ctx.world` in a clone run. 32 call sites in the search (docs/101 §2.2) | none. `steerro.cpp` calls `0x8292D0` from the sim (unaffected). `values.cpp` and the tests read or write `0x11D9128` directly, which the thunk still serves |

`this` of `Route_PlanLocked` (`ecx`) is the second root (docs/101 §3). It needs no patch, because the worker passes the working copy's world when it calls the trampoline.

#### 12.2.2 Completeness of the redirected addresses [verified, raw 4-byte scan of the whole image, I-94-60]

| Address | References | Meaning |
|---|---|---|
| `0x11580C4` | `0x61E363`, `0x61E031`, `0x61CC74` | T1, T2, T2': all three |
| `0x1158580` | `0x66AC38`, `0xF91F63` | T3; `0xF91F63` is the static destructor at exit |
| `0x11D9128` | `0x836201`, `0x836224`, `0x83626A`, `0x8362F2` | T4; set in the routing system init `0x836210`, cleared at teardown `0x836260`, null-tested by the setter `0x8362F0` (which sets byte `0x11D912C`). None of the three is in the search closure |

The patch set closes the docs/101 §2.2 must-redirect items only if docs/101 §2.2 is the whole write set. The docs/113 U1 probe checks that; it has not been run yet. Gate (§12.7): U1 verified, or the K3 offline section plus the shadow compare showing no M2/M3, before `Mode=1` counts toward G4.

#### 12.2.3 Thunk mechanics [design]

- Each thunk is four to six instructions. For example: `mov eax, fs:[0x24]`, `cmp eax, [g_snapRunTid]`, `jne live`, then the context load. (T3 and T4 use the register they return in as scratch. T1 needs one push/pop because it returns nothing.) Cost on other threads: one TEB read, one compare and one predicted branch, about 1-2 ns. T2 runs per A\* node, so this is the hot one [inferred].
- `g_snapRunTid` and `g_snapCtx` are written only by the worker. It sets them right before the trampoline call and clears them right after, and also in the exception handler. Another thread can see a stale non-zero value, but its own thread id never equals the worker's, so it always takes the live path. That makes the selector safe without fences [design, I-94-62].
- Install: `[RouteSnap] Mode>=1` with `Enabled=1`. Before writing, each site's bytes are compared with the table above; a mismatch refuses P4 as a whole (`snP4Ready` bit cleared, logged with the site), and plans run as today. T1 is installed through `[RouteGate]` when that section owns the site, so the gate stub's relocated copy runs the thunk call; a selftest checks that the trampoline holds the call. docs/68 gains rows for T2, T2', T3 and T4, and the site 8 row gets "shared with `[RouteSnap]` P4". `hook-sites.ts --check` must pass.
- Uninstall at world close (docs/60 §2.5 drain point): restore the bytes only when no clone run is active (`g_snapRunTid == 0`, checked under the job lock).

### 12.3 Per-job and per-copy state

#### 12.3.1 The context

`SnapCtx` (one per job, in the job slot) points at `SnapWork` (one per working copy) and `SnapWorker` (one per worker thread). The asm thunks read them through `g_snapCtx`. C++ code on the worker also has `t_snap` (`__declspec(thread)`, the pattern of `t_rg` in `routegate.cpp`), so stubs can test "am I in a clone run" without the thread id compare.

| Field | Lifetime | Source | Read by |
|---|---|---|---|
| `world` | job | the working copy's routing world object for `ver` (§12.8) | T4, `ecx` of the trampoline call |
| `ver` | job (refcount held from START to the end of the shadow) | the cut at START (§8.5) | materialiser, epoch check |
| `work->stamp` (u16 in a dword) | working copy, monotonic across jobs | 0 after a full materialise (every node stamp field reset to 0 by the materialiser), then T1 increments | T1, T2, T2' |
| `work->wrap` | working copy | T1 when the stamp wraps | after the job: all lots of the working copy rematerialised and stamps reset (the game itself never resets at wrap; we do because our copy restarts from 0 on every rematerialise and could otherwise meet an old stamp sooner) |
| `worker->clip` (0x20 bytes) | worker thread | at worker start: zeroed vectors, with the allocator words copied from the live object at `0x1158580`, so the game's own clear and refill (`0x67C070`) allocate and free through the same allocator. The exact layout is read in the build [inferred, I-94-63]; freed at worker exit through the game's free (`0x4E3F70`, the static destructor's call) | T3 |
| `args` | job | captured at the live `Route_PlanLocked` entry on the worker: `starts` and `goals` vectors deep-copied, `agent`, `doPlan`, the options object copied (length taken from the copy in `0x81D440`), `guidLo/Hi` | trampoline call |
| `outList` | job | a private EASTL list head laid out like `route+0xE0` (docs/93 §4.1), empty (I-94-67); `out1`, `out2` private ints | trampoline call; compare; release afterwards (path vtable unlink slots and refcount release as `0x757250` does, list nodes through `0x866E90`) |
| `live` | job | captured at the live `Route_PlanLocked` leave: the bool, `out1`/`out2`, then per path in `route+0xE0`: status `+0x94`, `PathType +0xB0`, object id `+0xB8`, `PortalStartPos`, node count, per node xyz, `+0x20`, `+0x24`, flags `+0x2C`, the path length `+0x8C`, blocker records `+0xD0..+0xD8` | compare |
| `doors` | job | (9 argument dwords -> eax) of every `World_FirePortalLockedQuery 0x791C00` call the live run made on the worker (call site `0x64F4D3`, cdecl, `add esp,0x24` [verified]) | replay at `0x64F4D3` in the clone run |
| `abort` | job | first reason that voids the compare (§12.6) | compare -> M4 |
| `workerDirty` (lot keys, max 64, overflow = all) | working copy | `[RouteSnap]` leaf stubs hit inside the clone run | rematerialise before the next job |

#### 12.3.2 Every global the search writes (docs/101 §2.2) under G

| docs/101 item | Class | Under G |
|---|---|---|
| #1 stamp `0x11580C4` | S | T1/T2/T2', per working copy |
| #2 clip scratch `0x1158580` | S | T3, per worker. U3 (docs/113) says how often it runs; it is patched either way |
| #3 quadtree count `0x11CF168` (`0x664650` +1, `0x666350` -1) | C | not redirected. The materialiser creates and destroys quadtrees on the worker, so the non-atomic live count drifts more than today. Nothing in the closure reads it except as the new tree's serial `+0x50` (I-101-3). A drift is harmless. If P4 shows a serial reader, give the worker its own count through two more call-site thunks |
| #4-#6 pools `0x11581DC`, `0x1165B80/8C`, `0x1165D48` | P | none. Each pool takes its own lock; the clone run and the sim share them, as the async jobs do today |
| #7-#10 cached flags | L | none (idempotent) |
| #11-#27 statics | L/I | **warm-up check before the first clone run:** the sim must have run at least one plan of each kind in this load, and the guard bytes of #12 (`0x11CF010`) and #14 (`0x11CF02C/30`) and guard bit 0 of #27 (`0x11D9060`, added 2026-10-19, docs/109 §8.5) must be set; otherwise the clone run is refused (M4 `cold`; `P4Cold` in `p4.cpp`, selftest covers #12 and #27). #14 takes its value from field `+0xB8` of the object being built, so it must be set by the live data first. A clone-set value would equal it only if the materialiser copies `+0xB8` exactly [inferred, I-94-64] |

Heap state (docs/101 §2.3) under G: H1-H8 and H12-H14 are private because they hang off the cloned root. H9 (the portal-lock flag rewrite `0x632460`) and H10 (lot `+0x8F` clear) write the working copy, and their leaves make the lot worker-dirty, so the next job starts from the image again. H11 is per job. H15 (lot index rebuild under `WM+0x228`) stays live and locked. H16-H17 are per request. H18 is atomic. H19 (`LockedDoorsDuringPlan`) is not touched by the clone run (door replay, §12.5).

### 12.4 How the worker job gets the copy

#### 12.4.1 START (sim, inside the existing `PlanAsync`/A10 START, before the job is posted)

1. If `[RouteSnap] Enabled=1` and P4 is ready: run the §8.5 cut under `+0x918`, then take a reference on the new version: `j->snap.ver`. A cut that fails (memory cap, set overflow while the epoch moves) leaves `j->snap.ver` null, and the job runs as today (M4 `nover`).
2. Shadow sampling: arm `j->snap` for 1 in `ShadowEvery` jobs (default 1). Skip it if the slot table holds another queued job (`snShadowBusy`), so the shadow never delays a live job's start. A skipped job releases its version at once.
3. The request inputs are not copied here. `Route_PlanLocked`'s arguments are built by `Route_PlanCommon` inside the job (the goal step runs there, docs/87 §10), so they are captured at the worker's live `Route_PlanLocked` entry (§12.3.1 `args`). This keeps the compare boundary at `Route_PlanLocked`, which is docs/93's boundary.

#### 12.4.2 Worker (`ServeAsync`, `Mode=1`)

1. Live part as today: take `+0x918`, `CallIc`, release. Inside it, the `Route_PlanLocked` detour sees `t_snap.armed`, so it captures `args` at entry and `live` at leave, and the `0x64F4D3` stub (shared with `[ProbeValues]`, which owns that call site) records `doors`.
2. Publish `J_DONE` and signal as today. The sim's collect runs from here on, unchanged. The job's `SnapCtx` moves out of the slot into the worker's shadow queue, so collect and slot reuse never wait for the shadow.
3. Shadow part, with no live lock held:
   - **Epoch check.** `ver->epoch` must equal the live world epoch now, or the run is refused (M4 `epoch`).
   - **Materialise.** Bring the working copy to `ver`: rebuild every lot whose image pointer changed since the last job, or that is in `workerDirty`, or every lot after `work->wrap` (§12.8).
   - **Arm.** Set `t_snap`, `g_snapCtx = ctx`, `g_snapRunTid = GetCurrentThreadId()`. Save the FPU state and load the job's (`x87`, `mxcsr`, as `ServeAsync` does).
   - **Run.** Call `g_planOrig(ctx->world, 0, &ctx->outList, args...)` inside `__try`. `Route_PlanLocked` takes the working copy's own `+0x918`. `LockAcquireHook` sees a lock that is not `g_rgLock`, so it passes the call straight through.
   - **Disarm.** Clear the selector and the FPU state, then compare (§12.6), release the private paths and release `ver`.
4. Any exception in step 3 is caught: log the fault address, disarm, throw the working copy away, set `snP4Ready = 0` for the rest of the session (crash-cause rule: our code is at fault until proven otherwise), and count `snShadowFault`.

#### 12.4.3 Pass-through rule for our own stubs during a clone run

Every ts3native stub whose code can run inside the search must test `t_snap.running` first. When it is set, the stub calls the original and does nothing else: no gate counting, no `+0x918` take or borrow, no QL hold, no tripwire, no probe value, no dirty mark on the live sets. One exception: the `[RouteSnap]` writer leaves add the lot to `workerDirty`.

| Module | Stubs in the closure | During a clone run |
|---|---|---|
| `routegate.cpp` | 15 gate sites (site 8 = T1 host), `LockAcquireHook`/`LockReleaseHook` | pass through; T1 still runs its thunk |
| `steerro.cpp` | W1-W6, QL, tripwires T4/T-S7 | pass through (the clone writes are not game data, and the sim's S2 clone must not see a QL hold) |
| `values.cpp` (`[ProbeValues]`) | 43 sites incl. `0x82C7AD`, `0x63257E`, `0x632595`, `0x64F4D3`, `0x6733C0`, `0x670510` | pass through, except `0x64F4D3`, which replays (§12.5) |
| `routesnap.cpp` | writer leaves, G-build sites, `World_FireEvent` | leaves -> `workerDirty`; `World_FireEvent` from a clone run is a tripwire (`snCloneEvent`, M4 `event`): docs/92 finds no event other than 59, and 59 goes through `0x791C00` |
| `verify.cpp`, `rtsites.cpp`, `lotfd.cpp`, `slotro.cpp`, `discourage.cpp` | any of their sites hit from the worker | pass through (corrected 2026-10-18, §17.4 D1: except the `rtsites.cpp` #1 and #5 worker guards and `[HeightCache]`'s `0xC2A570` in-flight count, which keep acting) |
| `InvokeHook` (managed proxy) | — | a call from a clone run is a tripwire (`snCloneManaged`, M4 `managed`); it is still served so the game does not hang |

### 12.5 Answers and the handshake

- **`Mode=1` (P4, shadow).** No change on the sim side. START, READY, CANCEL and collect (`IcCollect`) stay exactly as A10 built them, the game's answer is the only one handed back, and the shadow result is only compared and counted. A CANCEL or route destroy after `J_DONE` does not affect the shadow, because the shadow holds only its own copies (`args`, `live`, `doors`, `outList`).
- **Door replay.** At `0x64F4D3` in a clone run, the stub looks up the 9 argument dwords in `doors`. On a hit it returns the recorded eax without calling `0x791C00` (I-94-68). On a miss (the clone asks about a portal the live run did not ask about, which means the paths already differ) it returns 0 (`NoListeners`, the native answer is kept) and sets `abort = door-miss`. A miss is counted with the portal id and logged on the first 20. The clone therefore makes no managed call, does not touch `LockedDoorsDuringPlan` (H19), and needs no owner-thread pump after `J_DONE`.
- **`Mode=2` (P5 preview, not built in P4).** The job runs only the clone part, before `J_DONE`, with no live `+0x918` held. It writes into the real `route+0xE0` (the route is owned by the job during A10 as today). Door answers then come from the docs/105 evaluator or the per-request proxy, because there is no live run to replay. This needs I-94-66: paths built on the copy hold no pointer into the working copy.

### 12.6 Shadow compare and fallbacks

**Compare at the end of the shadow (worker).** Under G the same code runs on the same data, so the default rule is **exact**. Tolerances are logged but count only for the classes shown below.

| Field | Rule | Class |
|---|---|---|
| `Route_PlanLocked` bool, path count, per path status `+0x94` | equal | M3 |
| `out1` (start index), `out2` (goal index) | equal; if the goal differs and both goals are in the tie set, the class is M1-tie. The tie set comes from the docs/108 F-7 hook (goal pick, owned by `[ProbeValues]`), which records the candidate scores in both runs. Ties are real: 2 in 8,257 IP plans | M2 / M1-tie |
| per path `PathType`, object id, `PortalStartPos` | equal | M2 |
| node count; node xz | equal; xz bit-equal, with the ULP distance logged on a difference (threshold 1e-3 for the docs/94 §4.3 M0 class) | M2 |
| node y | **bit-equal** (docs/99 §12.5: y feeds every follow reader; inner nodes are -100, start and goal as built) | M2 |
| `+0x20` segment length, `+0x24` running length, `+0x8C` path length | bit-equal (docs/99 §12) | M2 |
| node flags `+0x2C` | equal | M2 |
| blocker records (status 16) | id, type equal; location bit-equal | M2 |
| door questions | the clone asked exactly the live set (no `door-miss`, and every recorded entry was used) | M2 if a recorded entry was unused |
| time | `snShadowUs` against the live `Route_PlanLocked` time | report (G4: worker time ≤ game plan time) |

Classes follow §4.3. Under G, M1 (a different node list at the same cost) and M1-tie are logged as **order defects of the working copy** (§12.8). They are not allowed to pass silently: G4 counts them as M2 unless they are tie-set members and their rate is not above the live F-7 tie rate. M5 (staleness) is recorded when a dirty mark for a lot on either path arrived between the cut and the live plan's entry (`[RouteSnap]` keeps the per-lot mark sequence). An M5 job's mismatches count as M5, not M2/M3.

Logging: counters `snShadow`, `snM[6]` + `snM1Tie`, `snAbort[reason]`, `snShadowUs`, `snMatUs`, `snShadowBusy`, `snShadowFault`, `snDeadStamp`, `snCloneManaged`, `snCloneEvent`, `snP4Ready` (reserve a counter version, docs/registry.md). One JSONL record per M2/M3/M1-tie with the args, the version id, both results and the dirty marks since the cut, capped at 20 per run with `DumpOnMismatch=1` (§4.3).

**Fallbacks.** In every case the game's answer from the live run stands. In `Mode=2` the job is marked `J_SKIPPED`, so the collect runs the plan sync, as `ServeAsync` already does for a changed world.

| Condition | Where detected | Result |
|---|---|---|
| P4 not ready (site bytes differ, a site is owned by an unknown hook, P3 audit off, an earlier fault) | install / START | no shadow; `Mode=2` stays the plain live job |
| no version (cut failed, memory cap 64 MB, `[RouteSnap] Enabled=0`) | START | M4 `nover` |
| version stale: `ver->epoch` ≠ live epoch, or `rtClosing`/`rtBusy` set | worker, before materialise | M4 `epoch`; `Mode=2` sync |
| cold statics (§12.3.2) | worker | M4 `cold` |
| materialise failed (allocation, unknown footprint vtable, §11's own checks) | worker | M4 `mat`; working copy dropped |
| request outside the supported set (kinds not in `Kinds`, a world with a sailing houseboat lot, options with bits not seen live, e.g. `0x200000` until checked) | START / worker | M4 `unsupported` |
| door miss, managed call, world event, live lock acquire from the clone run (`LockAcquireHook` sees `g_rgLock` with `t_snap.running`) | stubs | M4 with the reason; the live-lock case also logs the caller (a design breach: the clone reached live routing data) |
| exception in the clone run | `__try` | M4 `fault`, P4 off for the session |

### 12.7 Gate G4 as applied to G

> **2026-10-19:** the rule as the report applies it, with the tie classes, is §13.2; K3, K4 and K5 as built are §13.3.

G4 (§5) needs all of the following:

- ≥ 10k compares per world (BP, IP); M3 = 0; M2 = 0; M1-tie no more often than the live F-7 tie rate; M4 < 5%;
- `snShadowFault` = 0, `snCloneManaged` = 0, `snCloneEvent` = 0, live-lock aborts = 0, `snDeadStamp` = 0;
- worker shadow time ≤ the game's plan time at p50 and p95;
- U1 (docs/113) verified, or K3 offline plus the 10k-compare shadow, as the stand-in;
- steerro-test K3 (G) and K4 pass. K4 puts a guard page on the mapped live routing heap and checks the clone run never touches it.

### 12.8 Where §11 (footprint and quadtree images) plugs in

§11 picks the image strategy. The G redirect needs these properties from it, whichever strategy it picks:

1. **Game layout with private pointers.** The working copy is a routing world object whose fields the search reads at the game's offsets: lot planner P `+0x95C` with lot table `P+0x48`, Q `P+0xBC`, water planner `+0x960`, flags `+0x974..+0x983`, the footprint grid `P+0xDC`, R `+0x54`, and G. Every pointer reachable from it is private, apart from the non-routing roots docs/101 lists (world manager, object service, physics, terrain, allocators). The footprint lock-key pointer `fp+0x20` must point at a copied key set (docs/101 §1), not the live object's component.
2. **Insertion order kept.** Cell entry lists, neighbour vectors (docs/98 §3.3, insertion order) and lot table bucket order must equal the live order. Otherwise ties break differently, which is the M1/M1-tie class.
3. **Polygon caches prebuilt** (H7). A lazy rebuild (`0x80E5B0`) in a clone run reaches live owner objects and their `X+0xA0` lock (docs/82). The `[RouteSnap]` stub on it counts `snClonePolyRebuild` and aborts (M4 `poly`).
4. **Node stamps reset to 0** on every materialise (§12.3.1).
5. **A registry of working-copy objects** (or a private heap) so that K4 and the live-lock tripwire can tell copy memory from live memory.
6. **Rematerialise by lot.** The working copy rebuilds only the lots whose image changed, plus `workerDirty`. The materialise time goes into `snMatUs` and is charged to the worker, not the sim.

If §11 picks per-footprint records instead of game-layout clones, the materialiser has to build game objects with the game's own constructors and insert functions on the worker (`LotQuadTree_ctor 0x664650`, `LotQuadTree_Insert 0x666C50`, footprint constructors). Those calls run inside a clone run (selector armed), so their writes land in the copy, and properties 2 and 3 are then the materialiser's job.

### 12.9 Effort (hours, Claude with Rodney, CLAUDE.md)

| Work | Hours |
|---|---|
| T1-T4 thunks, installer with byte checks, the `[RouteGate]` site 8 share, selftest on dummies (thread selector, wrap, flags, register preservation) | 0.75-1 |
| `SnapCtx`/`SnapWork`/`SnapWorker`, capture at the live `Route_PlanLocked`, private out list and release, the shadow step in `ServeAsync`, `__try`, fallbacks | 1-1.5 |
| Pass-through rule in every stub module (§12.4.3), `workerDirty` | 0.5-0.75 |
| Door record and replay at `0x64F4D3` (shared with `[ProbeValues]`) | 0.5 |
| Compare, counters (new version), JSONL, report script with the G4 rule | 1 |
| Materialiser on top of the §11 images (game layout, order, polygon caches, stamps) | 1-2 (depends on §11) |
| steerro-test K3 (G) and K4 | 1-1.5 |
| Shadow runs `bp-snap-shadow`, `ip-snap-shadow` (10 min each) + report | 0.5-1 |
| Fix rounds | 2-4 |
| **Total P4 (G)** | **~8-13 h** (§5 had 4-8 h) |

### 12.10 Open risks

1. **Write set not proven live** (U1, docs/113, not run). A global written through a computed address would not be redirected, so the sim and the worker would race on it. The shadow would show this as M2/M3 noise, not as a crash, and the cause would be hard to find. Run U1 before P4 runs. (BP answered 2026-10-18, docs/113 §7.2: 24 sim-thread plans write one address outside docs/101 §2.2, `0x114C900`, the shared empty hash-table bucket array; the store is 0 over 0, so no redirect, no atomic and no new thunk. U3: `0x66AB70` never ran. Still open: IP and the worker thread.)
2. **Live non-routing reads without `+0x918`.** Today's async job holds `+0x918` for the whole job. The clone run holds no live lock while it reads the world manager lot list, Lot objects (floor heights `Lot+0x290`, partitions `Lot+0x298`), the object service, physics and terrain. Those reads were never under `+0x918`, but the job's hold kept sim routing writers out at the same time. Writers that update a Lot object and its routing data together could now be seen half-done (the K4 guard page does not cover non-routing memory). Edit Town and travel are covered by the epoch check (I-94-69). (Answered 2026-10-18 in §17: guards D1-D3 for the seven changing reads, M5 classing D5.)
3. **Order preservation** (§12.8 item 2). Any reordering in the materialiser shows up as M1/M1-tie at a low rate, which is easy to misread as real ties.
4. **Stamp persistence** (I-94-65). If nodes outlive a search inside cells, a stamp scheme other than the per-working-copy one would give wrong state. The design assumes they do.
5. **Door replay misses.** These happen only when the paths already differ, so a high `door-miss` rate means the data differs. It is a symptom, not a cause; the logged portal ids point to the lot.
6. **Shadow sampling.** Skipping the shadow while other jobs are queued lowers the compare count. Reaching 10k per world may take longer runs, or `ShadowEvery=1` with the worker's spare time.
7. **`Mode=2` path validity** (I-94-66): blocker records and the undecoded node fields have not been checked for pointers into the routing world. (Answered 2026-10-18 in §17.5: no pointer in any field the plan writes [verified]; K5 still closes it.)
8. **Hook sharing.** T1 inside `[RouteGate]`'s trampoline and the door replay inside `[ProbeValues]`'s `0x64F4D3` stub each depend on another module's stub layout. Both need selftests and docs/68 rows in the commit that builds them.
9. **Quadtree count drift (#3).** Harmless only while I-101-3 holds.

## 13. Shadow compare record (P4, 2026-10-18)

> **Changes 2026-10-18:** new section. Format and report only; no native side yet, the game was not run.

**Where:** the P4 build (`[RouteSnap] Mode=1`) writes one JSON line per shadow compare at collect, all classes (not only M2/M3 as §4.3 first planned: G4 needs the M0 count and the times), to `probe-out/.../<tag>-shadow.jsonl`, next to the §4.3 counters. A line is written for every START the shadow path saw, refused or stale ones included. Version field `v` = 1, **2 since the P4 part A build** (adds `nr`, §18; the report reads both); a field change bumps it and the report together. No counter slots: this is a log, not a `Ts3nCounters` block (the §4.3 counters get their own docs/registry.md row when P4 is built).

| Field | Content | Source |
|---|---|---|
| `v` | record version, 1 | |
| `plan` | plan id (per-run sequence of STARTs) | our START hook |
| `ic` | `Plan`, `Replan`, `PlanFromPoint`, `ReplanFromPosition` | the route IC slot (§10 START windows) |
| `world` | world tag (`BP`, `IP`, `SV`, ...) | harness job |
| `search` | `G` (game's code on the clone) or `R` (our search), §3.4 | build |
| `epoch`, `ver` | live routing epoch at `Route_PlanLocked` entry, version id the copy ran on | §3.2 |
| `start`, `goal` | first start record xyz, the game's chosen goal record xyz | job `+0x28` records |
| `tie` | goal indices of the job's tie set by the docs/99 §4.1 rule (equal priority, every distance within 0.05 m² of the best); `[]` or absent = no tie. Filled since 0.30.3: all n indices when the job draws (§13.1), `[]` before | `p4.cpp` `P4TieN` on the captured records |
| `refused` | null, or the refusal reason (`option`, `kind`, `lot`, `epoch`, ...) = M4; `copy` is then null | our START hook |
| `stale` | true when a dirty mark for a lot on the path arrived between the cut and the game's plan = M5 | §4.3 |
| `nr` | **v2** (§17.4 D5, added 2026-10-18 with the P4 part A build, §18): bits of the non-routing writer families that changed between the live `Route_PlanLocked` entry and the end of the shadow and that the plan read (1 physics, 2 terrain swap, 4 destroy, 8 lot index rebuild, 16 world events `0x0D`-`0x10`, 32 blend reload, 64 lock-key ICs); a mismatch (M1-M3) with `nr` ≠ 0 is M5 | p4.cpp `P4NrBits` |
| `gameUs`, `jobUs` | the game's plan time (sim thread, sync or A10 job) and our worker job time, µs | |
| `game`, `copy` | an answer each (below) | |

Answer: `mType` (result `+0x00`, docs/93 §2.1), `status` (first path `+0x94`), `startIdx` and `goalIdx` (`*job+0x38`, `*job+0x3C`, docs/93 §4.3), `paths` in route order, each with `type` (`PathType` hash, path `+0xB0`), `obj` (path object id `+0xB8/+0xBC`, hex string), `len` (path `+0x8C`, which CopyNodes computes in 3D, docs/99 §12), `o58` (path options `+0x58` id list, docs/93 §4.4, hex strings) and `nodes`: per 48-byte route node `[x, y, z, +0x20 segment length, +0x2C flags, type]`, where type is the O2 search node `+0x1C` the node came from (-1 when not known). Route cost = the sum of `len` (route `+0xA4`).

<!-- docs-code: ok -->
```json
{"v":1,"plan":1234,"ic":"Replan","world":"BP","search":"G","epoch":77,"ver":76,"start":[310.2,-100,1490.5],"goal":[312.4,4.1,1496.7],"tie":[],"refused":null,"stale":false,"gameUs":812,"jobUs":640,
 "game":{"mType":1,"status":2,"startIdx":0,"goalIdx":0,"paths":[{"type":"0xC6600B67","obj":"0x0","len":7.1,"o58":[],"nodes":[[310.2,-100,1490.5,0,0,0],[312.4,-100,1496.7,6.6,8,0]]}]},
 "copy":{ "...": "same shape" }}
```

**Classes as the report applies §4.3** (`tools/harness/shadow-compare-report.ts`, first match wins; epsilon = 1e-3, relative above 1):

| Order | Class | Rule |
|---|---|---|
| 1 | M4 | `refused` set or no copy answer |
| 2 | M5 | `stale` |
| 3 | M3 | `mType` or path status differs |
| 4 | M0 | both failed with the same code (failures compare status only, docs/93 §8) |
| 5 | M1 goal-tie | goal index differs and both indices are in `tie` (docs/108 §7: ties occur, any member is valid); nothing else is compared |
| 6 | M2 | start index differs; goal index differs outside the tie set; route cost differs; subpath signature (count, type, object id, order) differs; a path's `o58` set differs; last node xz differs |
| 7 | M1 | same result, cost, ends and subpaths, but a path's `len`, node count, or a node's xz, y, `+0x20`, flags or type differs (y and `+0x20` per docs/99 §12.5) |
| 8 | M0 | everything equal within epsilon |

The docs/93 §9 letters map onto these: `S` -> M3, `G`/`T` -> M2, `G-tie` -> M1 goal-tie, `H`/`N` -> M1, `L` -> M2 (route) or M1 (one path only), `stale` -> M5. Under R the docs/93 §9 "equivalent" tolerances (length max(0.25 m, 1%), Hausdorff 0.5 m) are looser than this exact compare; the report does not apply them yet (G is the planned path).

**G4 verdict per world:** §13.2 (2026-10-19; replaces the first rule written here, which had no path ties, no percentiles and left a real M1 under G OPEN). The report also prints a per-IC class table and the first mismatches (M3, then M2, then M1) with their diff lines; exit code 1 when a world FAILs.

**Run:** `node tools/harness/shadow-compare-report.ts <bp-shadow.jsonl> <ip-shadow.jsonl> [--first 10]`; `--self-check` covers every class, the tie set, both tie kinds, the epsilons, each gate rule and the report layout on synthetic records.

### 13.1 Tie rules of the searches P4 runs (2026-10-19)

> **Changes 2026-10-19:** new subsection (G4 prep). Static reads with capstone 5 on `game-copy/bin/TS3W.exe` (Steam 1.67), raw `E8`/`E9` caller scans of `.text`, and the offline K3 of §13.3. Ledger: docs/51 §100 (I-94-190 to I-94-195; ids start at 190 to stay clear of rows the parallel 0.30.2 work may add).

A tie is two answers of equal cost where the search picks one by its own order. Under G the clone runs the game's code, so it picks the same one whenever its data is in the same order and no draw is random. Per search:

| Search | How it breaks ties | Same in a clone run? | Tag |
|---|---|---|---|
| Goal pick, `RoutingJob_Execute 0x81B2A0` (docs/99 §4.1) | Loop `0x81B8CC..0x81BAB9`: tie flag starts as n > 1; a record whose priority `+0x20` is not equal (`ucomiss`) to the running best's clears it; so does a record i ≥ 1 whose float d² (`0x81B9E7..0x81BA01`, SSE: dx², dz², sum) to the first start (x `+0`, z `+8`, pushed by `0x6563E0` at `0x81B767`) is more than 0.05f (`0x106C770`) from the running best d² before it (x87 `fsub; fabs; fcompi` at `0x81BA11`). With the flag still set the index is `rng(n)` over all n records (`0x81BC5A..0x81BC65`) | **No.** The job is a stack local of `Route_PlanLocked` (ctor `0x819D50` at `0x82C7A4`, `Execute` at `0x82C7AD`); the ctor seeds `job+0xD0` from RDTSC (`push -1` at `0x819DBE` -> `0x4FA800`, `rdtsc` when the argument is -1); 1337 only with the debug byte (`0x588780` true, `0x81BC41`). The clone run builds its own job and draws again: on a tie any index of the set is the game's answer | verified |
| World A\* `WorldAStar_Search 0x676260` (docs/99 §2.5) | Binary heap on f: push sifts up while `parent.f > f` (`0x5EB920`: `comiss; jbe` stops on equal), pop prefers the right child on equal f; push order = R record order, then G-map entries in key order | Yes, when R and G keep their order: R is the P3 image copied in record order (audited), G is live | verified (heap); order of R inferred from the P3 audit |
| In-room cell A\* `QuadTreeCellAStar 0x61E500` (docs/98 §8.3) | Bucket insert walks while `node.f > cur.f` and inserts before the first `cur.f >= node.f` (`0x61B880`: `comiss; jbe`), so a new node goes before equals; best goal by strictly greater score; neighbours in side order -z, +x, +z, -x, high end first | Yes, when entry and child order match (replay K1 audits it) **and** the clone's tree links are its own: they were not (I-94-193, §13.3) | verified; K3 |
| In-room start set (red-black set, `0x61C1E0`: `cmp edi,[node+0x10]; setb`, unsigned pointer key) | Ascending pointer order, the only pointer-keyed order in the search | Moot: one start node per search. One insert site per wrapper (`0x632987` in `InRoomPlanToPoint`, `0x63328B` via `0x61C330` in `InRoomPlan`), outside every loop but the retry loop, which releases the node first | verified (call sites, loop edges) |
| Goal lookup order `0x65E0D0`, lot exits `0x654CC0`, closest waypoints `0x6543B0` (docs/99 §4.2-4.5) | EASTL sort: insertion sort with strict `>` for 28 or fewer (stable), introsort above (deterministic for the same input order) | Yes (input order copied) | verified (docs/99) |
| Other random draws | No caller of the two LCG draws `0x4FA840` and `0x4FA820` in `0x600000-0x6FFFFF` or `0x810000-0x83FFFF` except `0x81BC65`. The A\* object (`0x61BFA5`) and the world planner (`0x657C9C`) seed RNGs at construction that nothing there draws | — | verified for those ranges; the rest of the closure inferred (I-94-191) |

**Result.** Under G a correct clone gives bit-equal answers except at goal ties. A path tie (same result, start, goal, subpaths and end, equal cost, other nodes) means the clone's order or links differ from the game's: an order defect to find, not an accepted answer. Goal ties are real answers of the game.

**Capture (ts3native 0.30.3, `p4.cpp`).** `P4TieN` applies the goal rule above to the captured start and goal records (float steps as the game's, the 0.05 test in double on float operands) and writes `"tie": [0, ..., n-1]` into the §13 record (empty when no draw); `P4Classify` counts a differing goal index inside the set as M1 and `snM1Tie` (v50 slot, already reserved). Record version stays 2: the field existed and was always `[]`. Selftest: d² ties at 0.04 / 0.06 / 0.08 from the running best, a moved running best, unequal priority, one record, no start; end to end `"tie":[0,1]` and M1 goal-tie.

### 13.2 G4 pass rule (2026-10-19)

`tools/harness/shadow-compare-report.ts` classes, first match wins (epsilon 1e-3 relative above 1; tie epsilon 1e-5 relative):

| Order | Class | Rule |
|---|---|---|
| 1 | M4 | refused or no copy answer |
| 2 | M5 | `stale`, or `nr` ≠ 0 with M1-M3 (§17.4 D5) |
| 3 | M3 | `mType` or status differs |
| 4 | M0 | both failed with the same code |
| 5 | **M1 goal-tie** | goal index differs, both in `tie` (§13.1) |
| 6 | M2 | start index differs; goal index differs outside the set; route cost differs beyond 1e-3; subpath type or object differs (portal choice follows the copied portal list, never a tie); a path's `o58` differs; end point differs |
| 7 | **M1 path-tie** | none of 6, route cost equal within 1e-5 (float rounding of a sum in another order), and a path's node count or a node's xz differs |
| 8 | M2 | other geometry at a cost that differs beyond 1e-5 |
| 9 | M1 (real) | same geometry, another y, `+0x20`, flags, type or `len`: the data differs |
| 10 | M0 | equal |

**G4 per world (BP and IP each)**, compares = M0 + M1 + M2 + M3:

| # | Rule | Fails as |
|---|---|---|
| 1 | compares ≥ 10,000 | FAIL |
| 2 | M3 = 0; M2 = 0; real M1 = 0 (under R: M2 and real M1 OPEN, explain each) | FAIL |
| 3 | goal ties: any number, counted apart; records with a tie set ≤ 0.5% of compares (live F-7: 0 in 21,063 BP plans, 2 in 8,257 IP, docs/108 §7) | above 0.5%: OPEN (the tie rule or `P4TieN` is suspect) |
| 4 | path ties = 0 under G (under R they pass) | OPEN: read each; it passes only once its order source is named and fixed |
| 5 | M4 < 5% of all records | FAIL |
| 6 | worker job time ≤ game plan time: sum, p50 and p95 over the compares | FAIL |
| 7 | from the run's counter dump (not in the JSONL): `snShadowFault`, `snCloneManaged`, `snCloneEvent`, `snCloneLiveLock`, `snDeadStamp`, `snDlOnClone` all 0 (§12.7, §21.4) | FAIL |
| 8 | offline: `steerro-test` K3, K4, K5 (§13.3) pass **without** the relink stand-in (no `K3 WARNING` line), K6 passes **with no `K6 WARNING` line** (I-94-220 and I-94-221 fixed in P4's working copy, §13.3 K6), and §12.7's U1 or its K3 stand-in | not ready to judge (K6 part met offline on 0.32.0, §21.13) |

PASS = every rule holds. The report applies 1-6 and prints `M1 = goal-tie a + path-tie b + real c`, the tie-set count and the p50/p95 times; 7 and 8 are read by hand from the counter dump and the steerro-test output.

### 13.3 K3, K4, K5 on the mapped game image (steerro-test, 2026-10-19)

> **Changes 2026-10-19:** new subsection. Built in `native/ts3native/steerro-test.cpp` (test only) next to REPLAY K1; ts3native 0.30.3 (the `p4.cpp` tie capture of §13.1). The game was not run.
>
> **Changes 2026-10-19 (K6):** K6 added: the game's world A\* on a fake routing world, live vs the P3 working copy (test only, no DLL change, ts3native stays 0.31.4). It found that P4's working copy never reaches the world search: the copy keeps the live planner W (I-94-220), and a byte copy of G keeps live tree anchors (I-94-221). Ledger docs/51 §106. On 0.31.4 K3 prints no `K3 WARNING` line (the `RpTree` fix is in).
>
> **Changes 2026-10-19 (0.32.0):** I-94-220 and I-94-221 fixed in `PcAcquire` (§21.13). K6 now runs on the DLL's own cut snapshot (`PcSnap`) and `PcAcquire`, with live W, R, G trees, group hash and blockedNodeMap on guarded pages: a live access or the live W from `0x829C00` fails K6 (`K6 FAIL`), so the two `K6 WARNING` lines are gone. Ledger docs/51 §108.
>
> **Changes 2026-10-19 (K8, 0.33.4):** K8 added: the planner above the world search (`PathPlan_WithRetries 0x661B50` → `0x65E0D0`) on PcAcquire's W' with the replay clone's lots, live data on no-access pages. It found I-94-321 (the clone's lot graph hashes `g+0x120` / `g+0x140` were byte copies of the live ones; fixed in `replay.cpp`, ts3native **0.33.4**, counters v61 unchanged) and I-94-322 (a game read of unset stack in the world A\* costs). Ledger docs/51 §120.

**What runs.** The REPLAY world (replay-fake.h built from game objects, the game's own ApplyInsert/ApplyRemove, random allocation pads) and its replay clone. The search is the game's `InRoomPlanToPoint 0x632630` (cell A\* `0x61E500`, cell classes, neighbours, node emit `0x62A470`), called once with `ecx` = live P and once with the clone's P, each with its own `cAStarSearch` (ctor `0x61BF60`) in P `+0xBC` and its trees' `+0x28`, as `PcAcquire` sets them, and a Q reset (`0x61E320`) before each plan as the hierarchical plan does. Compared: the return code and every 64-byte node except `+0x3C` (stale stack). Fakes: `FindLotById 0xC62D40` (a dummy lot object the search only hands on), `Lot_RoomIdAtPoint 0x624780` (room 4, the outside room of level 0) and the portal lock refresh `0x632460` (no portal footprints here). The routing pools get the game's pool objects from their own init functions (`0x61AD30`, `0x61AEE0`, `0x61EC00`, `0x66BBD0`), and every tree gets the default class 0 / multiplier 1 through `0x662CD0` as `QuadTreeBuild` does at `0x62FABD` for a lot with a default in P `+0x68` (SetBounds leaves class 12 = blocked) [verified].

| Case | What | Result, seeds 1-2 and 2-3 x 3000 |
|---|---|---|
| K3 | a sweep of random start/target pairs on every lot and level, on the freshly built clone and after the tie lot's cut; a **tie lot**: an empty lot with one blocking square (class `0xFEB5F8`, byte `+0x34` = 3) at 28..36, queried across it on both axes in both directions, so the two ways round cost exactly the same (mirror images in exact binary coordinates) | 1,579 / 1,576 plans equal (1,438 / 1,433 found); tie lot 8 / 8 equal, each path on one side of the box (the tie broken by insertion order, the same way on the clone) |
| K4 | 12 rounds per seed: 25 recorded writer steps, a cut (the consumer applies them), a sweep (clone == live), then 25 more writes **without** a cut and the kept queries again on the clone | 24 cuts, clone == live after each; 591 / 588 clone plans after the uncut writes equal the version's answers while 182 / 171 live answers had moved |
| K5 | a path built on the clone, then its lot removed live and the cut frees the clone's copy | the path bytes unchanged (values only, I-94-66), the clone's copy gone, clone memory back to 0 at the teardown |
| K6 | the game's world A\* `WorldAStar_Search 0x676260` on a fake R and G (below), once through the live planner W and once through a private W' on the working copy that p4clone.cpp's own `PcR` / `PcHighCost` / `PcBnm` build from the P3 version of a reader cut; random start/goal pairs over every waypoint, cost modes 1-4, option bits `0x40`, `0x80`, `0x100`, `0x200`, `0x10` with a start hub; 12 rounds per seed of 25 writes (R blocked bits, blockedNodeMap slots, high-cost polygons through the game's `0x670750`) and a cut, then 25 uncut writes; a **tie lattice** (4 x 4 waypoints 4 m apart, edge byte 7) on every corner pair in modes 1 and 4 | seeds 1-2 / 2-3 x 3000: 1,664 / 1,664 plans equal (path refs, best ref, closed bits; 1,018 / 917 found, 109 / 68 through water links); 26 reader cuts each, audit 0 mismatches, the copy's R, high-cost maps and blockedNodeMap == live at each; 576 / 576 lattice cases equal, all shortest, and an R with the lattice records' neighbour order reversed picks another path of the same length in 448 (the tie follows record order, which the image keeps); 741 / 634 copy plans after the uncut writes equal the version's answers while 564 / 483 live answers had moved. Two `K6 WARNING` lines (I-94-220, I-94-221) on 0.31.4; on 0.32.0 (`PcAcquire`'s W', guarded live pages) the same counts, 2,981 / 2,874 guarded copy runs with no live access, no warning (§21.13) |
| K8 | the planner above the world search, `PathPlan_WithRetries 0x661B50` → `PathPlanner_PlanHierarchical 0x65E0D0` (lot lookups, lot exits `0x654CC0` / `0x65BC20`, closest waypoints `0x65BB90`, lot legs `LotPlan 0x6410B0` → `LotPlan_Inner 0x63F6E0` / `LotSearch_Entry 0x640E00`, the world A\*, water legs, the 19 node passes `0x64E380`, the retry), called as `RoutingJob_Execute` calls it (`0x81BF33..0x81BF79`), once on the live W and once on PcAcquire's W' over the replay clone; random start / goal pairs over open ground, lot 0 and lot 1 (all 9 pairings), quadtree levels, cost modes 1-4, the job's flag words (water planning `0x9008000`, retry `0x800000`, `0x40`, `0x8000`); live world object, P, replay world, R, G trees, W, group hash and blockedNodeMap on `PAGE_NOACCESS` pages during each copy run; every EA free checked (a free of a non-EA block fails) | seeds 1-2 / 2-3 x 3000: 320 / 320 plans equal (return code, start and goal index, every node but the unset `+0x36` / `+0x3C`), 320 / 320 guarded copy runs with no live access and no foreign free; 186 / 129 found, 123 / 71 through a lot exit, 11 / 0 with a water leg, every pairing found at least once; reached 508 / 430 closest-waypoint searches, 546 / 422 exit gathers (1,279 / 1,310 candidates), 1,044 / 804 world A\* runs. I-94-321: each cut, both lot hashes of every clone lot private and equal to live; negative check (the clone lot's `g+0x120` given the live bucket array again, as before 0.33.4): the copy run faults on the live arena in `LotEdge_WaypointPosition 0x653020`, 2 / 2 |

**K8: the planner above the world search (2026-10-19).** The world is K6's (the routing world object and P on their own pages, R, G, W, the world manager-like object) with the REPLAY world's planner P and lots in place of snap-fake.h's P (`world+0x95C` = `W+8` = the replay P), built from game objects on an arena that the copy runs see as no-access; the snapshot's lot strategy is the replay, so `SpCut` cuts the replay clone that `PcAcquire` hands the copy. The cut is `PcCutFn`'s minus `PcPrepare` (no pending lot updates or deferred flushes here) and the consumer drains before the acquire, as on its own thread in the game. Game layouts set up [verified in the disassembly unless marked]:

- the live W from the game's own ctor `0x657C50` (its container ctor stubbed) and FindClosest init `0x652C50`; `W+0x88` = 1 (R usable, `0x82C753`); world manager `W+0xC` with origin `+0xB4/+0xB8`, size `+0xBC/+0xC0` (the closest-waypoint gather stops there, `0x654838`), an empty pond list `+0x100`; G's water grid row length `G+4` (`0x66D887`);
- lots 0 and 1 at world (0, 0) and (64, 64), 64 m square: world-to-lot and lot-to-world rows `g+0xD0` / `g+0x110` (`0x62ED40`, `0x62ECD0`); world manager lot objects (16-aligned) with id `+0x48`, world origin `+0x190` / `+0x198` and angle `+0x1A0` = 0 (`Lot_WorldToLocal2D 0xAB8540`, a node pass), size `+0x174/+0x178`, partition `+0x298`; P `+0x10C` = 1 (`0x63F6E9`); a live `cAStarSearch` in P `+0xBC` and every Q `+0x28`;
- per lot a hub (type 1) and its neighbours as lot-edge waypoints (type 2, hub first, edge bytes 1 / 2 / 7 as docs/99 §1.6; records with fewer than 4 neighbours get no portal, `0x654FDC`); rooms `g+0x90` indexed by room id (outside room of level L = 4 + L, `0x6247DB`), `g+0x16C` = 4; exit portals (vtable `0xFED048`) in the outside room's `+4` with lot-local point `+0x14..+0x1C`, other side `+0x20..+0x28`, rooms `+0x48` / `+0x4A` (`0xFFFF` = none), R reference `+0x4C`, world point `+0x50/+0x54`, enabled `+0x58` bit 1; the room's `+0x34` sized one list per portal (an empty `+0x34` builds nothing, `0x63D384`), then the game's `RoomGraph_FirstUse 0x63D2F0` builds the lists; the lot-edge hash `g+0x120` (key `chunk << 16 | waypoint` → portal index, bounded by `g+0x10`) and the hub reference `g+8` [portal `+0x34` kind and the one-group-per-lot group values inferred].

Faked (world manager, terrain, physics and partition; each a leaf the clone design leaves live by design, docs/94 §17): `World_LotLookup 0xC68990`, lot by id `0xC62D40`, lot near a point `0xC68B00` (its lot grid is not built), lots on a segment `0xC69790`, terrain heights `0xC6A540` / `0xC6A250`, sea `0xC61670`, ponds `0xC60E70`, routable terrain `0xC6BAB0` / `0xC6BBC0`, the terrain object's queries `0xB793F0`, `0xB7E020`, `0xB87D30`, physics `0x686A90` / `0x686CC0`, `PartitionManager_RoomAtPoint 0xB499D0` (0: the outside room), and two Lot methods, sea level `0xAB3380` and the structure query `0xB01470`. The planner itself, `0x65BB90` and its ring and segment tests, the exit gather and choice, every lot-level search, the world A\*, the water path `0x671930` and the node passes run as the game's code.

**Findings by K8 [verified offline + static].**

1. **I-94-321: the clone's lot graph hashes were live.** The lot graph's `g+0x120` (lot-edge waypoint → exit portal index) and `g+0x140` are 0x20-byte EASTL hashes that the game's own lot graph copy `0x62DE40` deep-copies (`0x6267E0`). `RpLotShell` byte-copied the node, so the clone kept the live bucket array: the first K8 copy run that reached a lot-edge waypoint read live nodes (`ClosestWaypoints_GatherChunk 0x654C04`, `LotEdge_WaypointPosition 0x653020`; guarded fault at `0xD38B17`). The sim thread clears and refills that hash (`0x656250` from the lot build `0x6236D0`, `LoadLotData`, the build/buy exit path `0x836045` / `0x6573F8`), so a clone run could read freed nodes [timing inferred]. **Fix (0.33.4, `replay.cpp`):** `RpHashCopyEA` gives every clone lot private copies of both hashes as `0x6267E0` makes them (EA buckets with flag `0x400000`, end marker kept, 12-byte nodes in chain order), freed in `RpLotFree`. The other containers `0x62DE40` copies (`+0x44`, `+0x54`, `+0x64`, `+0x74`, rooms) were already private; `+0x84` / `+0x88` stay shared pointers (no reader in K8's runs; not swept).
2. **I-94-322: the world A\* costs read unset stack.** The search options (`0x65E828`, ctor `0x652BF0`) leave the start and goal lot hub references `+4` / `+0x34` (and the points after them) unset when the start or goal is on open ground; `RouteCost_Mode1` compares the goal hub `+0x34` before testing flag `0x20` (`0x674F7B`), and modes 3 and 4 do the same (`0x67438C`, `0x6745A6`, `0x675989`, `0x6759F0`). Seed 1, plan 71: the copy run's stack held lot 1's hub at `+0x34` from an earlier call, the live run's held 0, the costs differed and the answers too (each side repeatable). This is the game's own nondeterminism, not the copy's: a P4 shadow compare can show it as M1/M2 between the sim's and the worker's stacks [inferred size: 1 of ~70 plans here]. K8 clears the stack below each run (`K8ZeroStack`), after which every plan matches. A patch that sets both references to `0xFFFFFFFF` in `0x652BF0` would make it deterministic (not built). **P4 shadow:** zeroing `+0x34` in the copy run alone would not stop false mismatches (the live run still reads the sim thread's stack, unknown to the copy), so P4 should not do it; triage an M1/M2 on an open-ground goal near a lot hub as I-94-322 first, and only the both-sides patch removes it.
3. **I-94-251 answered:** in the clone run's closure (§21.13.1, 1,105 functions) a room record's `+4` / `+0x14` are written only on a stack copy (`0x633FA0` copies the record with `0x6223C0` at `0x633FF6` and destroys it with `0x621D20`), and in the new lot graph `LotTable_GetOrInsert 0x62EAB0` builds for a missing key (`0x62EAFB` → `0x62DE40` → `0x622820`); no existing record. K8's copy runs freed no non-EA block.

**Not driven by K8:** LotGraph_Build (a D4 stop in a clone run) and the lots' quadtree rebuilds; door portals in rooms (`+0x14`, the portal lock refresh `0x632460` and the managed lock query); stairs between levels (cross-level pairs only fail); the active lot (`LotTable_Contains` refuses it); car and boat starts that need the job's options object (`job+0x28` empty here); `RoutingJob_Execute` itself (goal records, the split, the copy into the route) and `Route_PlanLocked`; P4's thunks and stamps (the copy runs use the game's global stamp, as K6). Water legs: 11 with seeds 1-2, 0 with seeds 2-3.

**Defect found (I-94-193) [verified offline + static].** The first K3 plan differed (live 28 nodes, clone 10; each side deterministic; every cell's class, multiplier and position record equal on both sides). Cause: `replay.cpp` `RpTree` copies an inner node's 0x1C bytes and keeps `+8`, the parent link, pointing at the **live** parent (309 of 310 inner nodes in the first tree). The game's live trees hold `+8` = parent (0 bad links in 310), and the cell neighbour step `0x66A220` climbs them (`pos+0xC = node+8`, `pos+8 = parent+8`, `0x66A31A..0x66A32A`; called from the neighbour functions `0x66B8D0`/`0x66B9C0` and the small-cell clearance `0x66A380`). So a clone run walks into the live tree: unlocked reads of live memory (the K4 guard page would trip) and answers mixed from both trees (M1/M2 noise in a shadow run). `ApplyInsert`/`ApplyRemove` reach `0x66A040` (descend) only, not `0x66A220` [verified call graph; inline `+8` reads there not checked, I-94-194]. **Fix (replay.cpp, not made here: 0.30.2 is being built there by another agent):** give `RpTree` the clone parent and set it after the copy:

<!-- docs-code: ok -->
```cpp
static u8* RpTree(RpCtx& x, const u8* n, int depth, u8* parent = NULL) {
    ...
        memcpy(m, n, 0x1C);
        *(u8**)(m + 8) = parent;  // the clone's parent, not the live one (inner +8; the root's is 0), I-94-193
        m[7] = 1;
        for (int i = 0; i < 4; i++) *(u8**)(m + 0xC + 4 * i) = RpTree(x, RpP(n + 0xC + 4 * i), depth + 1, m);
```

Until then the test relinks every clone tree before each search (`K3Relink`, a stand-in for the fix) and prints `K3 WARNING (I-94-193)` with the count; `K3_NORELINK=1` shows the failure. G4 rule 8 needs the fix and no warning line. No P4 shadow run is worth judging before it: its in-room plans would carry this noise.

**K6: the world A\* (2026-10-19).** The fake world is snap-fake.h's (G, P, lots, W, world manager; the snapshot on) with R, G's water links, the blockedNodeMap and W replaced by game layouts [layouts verified in the disassembly unless marked]:

- R (docs/99 §1.2-§1.4): 4 x 4 chunks of 32 m, 5-12 waypoints per chunk on a 2 m grid (exact equal costs are common), types `0x10`, `0x11`, `0x07`, `0x0D`, `0x0E`, `0x02`, `0x01`, `0x13`, `0x15`; each waypoint linked both ways to its 2-4 nearest compatible waypoints in its own or a neighbouring chunk, one link per chunk pair, street to street; edge bytes by type pair (3, 5, 6, 1, 2, else 7, sometimes 4); a lot-edge waypoint lists its hub first; 1 in 30 records without edge bytes (flag `0x40` clear, so edge byte 0). Chunk 15 is the tie lattice.
- G: the two water-link trees at `G+0x30` (key `chunk << 16 | wp`: body byte `+0x14`, foot slot `+0x18`, boat slot `+0x1C`, -1 = none) and `G+0x4C` (key = body byte: ref `+0x14`, the slots), EASTL node layout (right `+0`, left `+4`, parent `+8`; anchor right = last, left = first, parent = root), lower and upper bound as `0x676260` walks them, the step `0x4E0B20`; body values `G+0x3A0 + 8 * body` (`0x66D8D0`, `this` = G); blockedNodeMap buckets with a sentinel (`0x66F890`: present = blocked slot).
- W (docs/99 §2.1): `+8` P, `+0x10` R, `+0x14` G as `0x654060` sets them (`0x829FC4..0x829FE3`), the lot-edge group hash `+0xA0` (buckets `+0xA4`, count `+0xA8`, node key / group / next, key `chunk << 16 | wp`, `0x653200`), the container at `+0x18`: `+0` vtable `0xFEF990`, `+4` R (docs/99 §2.1 says `+0`: `0x6735C0` is `add ecx,4; jmp 0x673500`), pool list `+0x14/+0x18`, free list `+0x20`, the compiled tuning defaults (threshold 50, SHORT 1.3/2/2/2/2/2, LONG 1.3/2/4/10/10/10), the closed list from the game's `0x6735C0`.
- The search is called as the planner calls it (`0x65F7F4..0x65F809`): `ecx` = W+0x18, R = `[W+0x10]`, G = `[W+0x14]`; opts is a 16-byte aligned block (`0x673812` stores the circle centre with `movaps`), `opts+0x88` = that W, `opts+0x8C` -> a job block whose first word is the boat AGS code (0 or `0xC00`). Mode 3 never gets `0x80` (its water entry needs RoutingWorld_Get, the lot lookup `0xC68990` and sea level `0xC61670`).
- The copy: a reader cut (`SpCut(world, true)`, every tile built, audit), then `PcR`, `PcHighCost`, `PcBnm` exactly as `PcAcquire` calls them on a byte copy of the cut's world, then K6's own W': the live W's bytes with `+0x10` / `+0x14` -> the copy, G's two trees re-made under the copy's anchors from the live trees, and a fresh container. (0.32.0: replaced by `PcSnap` + `PcAcquire` and the W' that `0x829C00` returns on the copy, §21.13.) Compared per plan: found, every path ref, the best ref (`param 7`) and the closed bits the search left.

**Findings by K6 [verified offline + static].**

1. **I-94-220: P4's working copy runs the world planner on live data.** `PcAcquire` copies the world's 0xA00 bytes and replaces `+0x95C`, `+0x918`, R `+0x54`, the high-cost vector and the blockedNodeMap, but `+0x960` stays the live W. `RoutingJob_Execute` takes the world from `RoutingWorld_Get` (T4: the copy in a clone run) and W from it through `0x829C00` (`0x81B3E7`); K6 calls `0x829C00` on the working copy and gets the live W at every cut. The hierarchical planner `0x65E0D0` then takes R `[W+0x10]` and G `[W+0x14]` (the live world's `+0x54` and `+0x8C`) for the world A\*, writes the live container `W+0x18` (closed bits, node pool, heap: docs/101 H2) and the W caches (H3), and loads P from `[W+8]` 22 times, among them `LotSearch_Entry 0x640E00` (3 calls), `LotPath_AddPortalNodes 0x62FBE0`, the transform `0x62EF30`, so those lot-level calls run on the live P, not the replay clone. Consequences: (a) the P3 R image, the high-cost tiles and the blockedNodeMap copy never reach the world search; (b) a clone run reads live R, G and P without `+0x918` (the copy's lock is private) and writes the live container while the sim may plan: a race [inferred: the overlap was not measured]; (c) a shadow compare of those parts compares live with live, so its M0 says nothing about the copy. **Fix (built in 0.32.0, §21.13; designed as):** give the copy a private W': W's 0x198 bytes, `+8` = the clone's P (W holds a counted reference, `0x654060`: ours must not release the live one), `+0x10` / `+0x14` = the copy's `+0x54` / `+0x8C`, a fresh container (closed list by `0x6735C0` on the copy's R, rebuilt when R's shape changes; own pool), empty private caches at `+0xC4`, `+0xE0`, `+0x100`, `+0x128`, `+0x160` (written per plan), the group hash `+0xA0` copied at the epoch (read-only in a plan [inferred]), and `[copy+0x960]` = W'. ~2-3 h with a selftest; K6 then runs on PcAcquire's W' instead of its own and must print no `K6 WARNING`. **Until then, `snap-p4` results do not count for G4 and the run itself is a race risk.** (0.32.0 builds it; crash F's stack is this path, §21.13.)
2. **I-94-221: a byte copy of G cannot be read by the world search.** G holds its two water-link trees inline (anchors `G+0x30`, `G+0x4C`); in a byte copy the root's parent still points at the live anchor. K6 calls the game's tree step `0x4E0B20` from the copy's last `+0x30` node and gets the live anchor, never the copy's end, at every cut; an equal range that ends at `end()` (the largest key) then walks into the live G header. So W' must not point at a byte copy of G: the trees are copied node by node (K6 does it; they change only at a G build, so once per epoch), or W' keeps the live G and P4 accepts live G (then the blockedNodeMap and high-cost copies are moot for this search).
3. **The world A\* reads from G only** the two trees, the blockedNodeMap (`0x66F890`) and the body table (`0x66D8D0`); no `+0x7C0` (high-cost) read in `0x673500..0x676700` [verified, raw scan]. The high-cost maps matter to other readers (the segment test `0x627780` was not followed with a world manager, I-94-222).

**Not driven by K6:** the segment test `0x627780` (edge bytes 2 and 7 against the job's polygon set) and the lot-edge point test `0xC6BAB0` both need the world manager (`[0x11ECBC4]` = 0 here, so they answer "clear"); mode 3's lot-bound water entry; the planner above the search (goal lookup order `0x6542E0`, lot exits `0x654CC0`, closest waypoints `0x65BB90`, the start/goal lot legs) and the job's goal draw (`RoutingJob_Execute`, RDTSC seed: the selftest of §13.1 covers the rule); the group hash and W caches as P4 would copy them (K6's W' shares the live group hash, read only).

**Not covered offline:** the planner above the world A\* (see K6); the goal draw (`RoutingJob_Execute` is above `InRoomPlanToPoint`; covered by the selftest of §13.1 and the live `tie` field); door answers and portal costs (the lot-level planner; door record/replay is in the selftest, H20 references in REPLAY H20b); the P4 provider's acquire itself (the test sets P `+0xBC` and the trees' `+0x28` the same way; selftest P4 part B covers acquire); agent options (X `+0x40` = NULL); a guard page (the live heap here is the CRT heap; the parent-link check is the live-read finding it would have made).

**Effort (hours, Claude with Rodney):** tie rules and scans ~1; `P4TieN`, classifier, report rule and self-checks ~1; K3/K4/K5 harness and the I-94-193 hunt ~2; docs ~0.5: **~4.5 h**. Left for G4: the `RpTree` fix (~10 min + K3 rerun), the two shadow runs (~30-60 min) and the report. K6: static reads of the world A\* and its callees ~1, fake world, copy and checks ~1.5, the W and G findings ~0.5, docs ~0.5: **~3.5 h**. Left for G4 from K6: the private W' and G trees in `PcAcquire` (~2-3 h, DLL change), then K6 on it and the two shadow runs. K8: static reads of the planner, lot exits, closest waypoints and lot legs ~2.5, fake world, lots and leaf fakes ~3, I-94-321 and its fix ~0.75, the I-94-322 hunt ~1.5, docs ~0.75: **~8.5 h**. Left: park 0.33.4 for the next `snap-p4` / `snap-p5` runs (~13 min each); the I-94-322 patch only if shadow M1/M2 noise needs it (~1 h with a selftest).

## 14. P3 build status: snapshot H world images and audit (0.26.0, counters v47)

Built 2026-10-18, offline only; not run in the game. Code: `native/ts3native/snap.cpp`, switch `[RouteSnap] Enabled=1 Mode=0` (default off; the section is shared with P1's `Count=`, and `Enabled=1` installs P1's sites too). No search reads the images (that is P4). No detour of its own: the change signals come from P1's stubs (`SnEnter` calls `SpNote`; `SnIcEnter` calls `SpIcNote` and, at a route START, `SpStart`). Counters v47 at `+0x20C0..0x2197` (54 fields, docs/registry.md), after v46's real end.

**Scope change after the P1 live run (BP, §10 report, G1 FAIL):** footprint state is hot (writer rows ~1,600/s: W6 polygon caches 26k/min, footprint removes and grid removes 20k/min, `UpdateObjectFootprintCore` 14k/min driven by object event `0x0E`, W1-W3 4-6k/min each; dirty lots per START p95 6-10), while R bit 7 changes 20-30 times a minute and G and blend not at all in play. So the world-level images below are built as designed, and **the per-lot footprint / quadtree image is a pluggable strategy with no live implementation**: only its interface and the audit/compare scaffolding are built.

**World images** (immutable, refcounted, shared between versions):

| Input | Image | Dirty when | Not imaged (why) |
|---|---|---|---|
| R | `world+0x54`: w, h, size, chunk offset table, record area (type and blocked bits included) | `0x82B590`, `0x82A190`, any G build | component vectors (built once by the flood at load) |
| Gcore | G header `+0..+0x1C`, cells, body table `+0x39C..+0x79C`, sizes `+0x7A0..+0x7AF`, the passability maps | G build | shoreline trees (G-build only; P4 adds them if the G search reads them) |
| Gtiles | the 10 high-cost maps in 64 x 64-cell tiles, one image per tile with every map | `0x6733C0`: vertex box of the polygon argument (arg 5) plus one 4 m cell, recorded per (owner, footprint) key (args 1-4) and replayed at `0x670510`; an unknown key or a full key map: every tile; G build: every tile (§9.2) | |
| bnm | `blockedNodeMap`, sorted (cell, count) pairs (node key `+0`, byte `+4`, next `+8`, as `0xD38B00` reads them) | `0x636BF0`, `0x62D9F0` | |
| grid | `P+0xDC` records (bounds, key, owner, flag, mask, lot id) sorted by lot id; only dirty lot ids are re-read | `0x636BF0` (lot pointer arg 2), `0x62D9F0` (lot id args 1-2); world events `0x0D`-`0x10`: whole grid | polygon set pointer `+0x08` |
| blend | world-builder layer 0 as decoded bytes (layer = `[[WM+0x54]+0x0C]+0x2C`[0]: block array `+0`, count `+4`; map width `+8`, height `+0xC`, blocks per row `+0x10`; a block value up to `0xFF` is uniform, else it points at 256 bytes, as `0xC21AE0` reads it) | blend reload job pass 4 (`0xC62AC0`, main thread: value copy, §9.4) | |
| tune | `W+0x8C/+0x90`, `W+0x18+0x24..+0x63` | world epoch only | |

**Per-lot footprints and quadtrees: where the strategy plugs in.** `struct SpLotStrategy` in `snap.cpp` (the design agent's delta log or per-plan copy implements it; the result is documented in this section):

| Hook | When | Contract |
|---|---|---|
| `note(site, slot)` | every hit of a lot leaf (W1-W6, `0x8321F0`, `0x831BA0`, `0x82A0C0`, `0x635700`, `0x829D50`), any thread, under the snapshot's dirty lock, from `SpNote` | `site` = P1's `kSn` index, `slot` = the stub's return-address slot (`slot[-2]` = ecx, `slot[1..]` = arguments) |
| `begin(v, old, world, d, lots, n)` | at the cut (sim thread, `+0x918` held), from `SpBuildVersion` | give version `v` the images it carries for the lot set (`lots == NULL`: every lot; P4 passes the request's lots); `d` holds the cut's dirty flags (portal ICs and lot events set "every lot") |
| `image(v, key)` | from the audit | the carried image of one lot in the canonical `SpBuildLot` format, or NULL when not carried |

`v->lots` / `v->nLots` (sorted by key) hold what `begin` built; `SpVerRel` releases them. The audit compares every carried image with a fresh `SpBuildLot` of the live lot, and a carried lot that left the table counts as a mismatch. The canonical lot image: key, lot graph pointer, level base `+0x40`, built byte `+0x8C`, both transforms `+0xA0..+0x11F`, portal pointers `+0x44`, add/remove list sizes, and per level quadtree its pointer, `+0x44` and every leaf entry (leaf node, FootprintMapEntry, mask, footprint, footprint id) from the root `Q+0x24`. It leaves out lazy state and search outputs: room records, polygon caches, the Q pin counter `+0x48` and deferred flag `+0x4C`, and lock byte `+0x8F` (the planner clears it, §2.2 E11). Live default: `none` (no lot images, no lot audits). A reference strategy "copy the whole lot when marked" (`kSpLotCopyRef`) exists for the offline tests only. It exercises the interface, the marks (Q from W1/W2 ecx, lot graph from W4 arg 1, lot id from W3 and the remove leaves) and the audit. It is not a design candidate.

**Cut and versions.** At a route START (P1's IC entry, sim thread), at most every `CutMs` (250), never while an async job runs or is queued (`AsyncBusy`: P3 has no consumer, so it never adds a wait), holding `+0x918` through the game's `Lock_Acquire 0x4E16F0` / `Lock_Release 0x4E17B0` (so `[RouteGate]` and the async bookkeeping see the hold). World events `5`, `7`, `9`, `0x0A` or a new routing world move the epoch: full build (the load's G build precedes event 7, §9.1). Otherwise only the dirty images are rebuilt and the rest are shared. A fault while copying keeps the old image (`spFaults`). The new version replaces the current one; a job (P4) holds one with `SpVerRef` / `SpVerRel`. Above `CapMB` (64) the build switches itself off. P3 does not force anything at the cut: first use of the start/goal lots (§9.3), `ApplyPendingUpdates` (counted, `spPendingAtCut`) and deferred quadtree flushes (counted, `spDeferredAtCut`) are left to P4.

**Audit (Mode=0).** Every `AuditEvery` cuts (20; the queue uses 4), under the same hold, every image is rebuilt from live memory and compared with the version (invariant S): `spAudits[input]`, `spMis[input]`. The first `LogMismatch` (32) differences are logged as `snap audit MISMATCH <input> key ...: first difference at +0x.. (image XX, live YY), object <live address>`. A mismatch on an image that was not dirty at its cut is a missed change signal (S1). Report: `node tools/harness/snap-audit-report.ts <native.json> --log <ts3native.log>`. It gives G3 for one world: build on, every world input audited, at least 5,000 image audits, 0 mismatches, cut cost at most 2 ms/s, memory at most 64 MB. Lot audits count only once a strategy is plugged in. `--self-check` tests the report itself.

**Door mirror contract (native side; managed side docs/105 §10.5).** Channel: `Route.GetOption2` with RouteOption bits 63 and 58 set and a code in bits 48-55 (the native hook sees `optHi = 0x84000000 | code << 16`), a 32-bit value in the low half (`optLo`); the route handle is ignored (0 is fine); answer 1 = accepted, 0 = protocol error. Sim thread only. Codes:

| Code | Value |
|---|---|
| `1` / `2` | lot id low / high (high opens the lot and clears its records) |
| `3` / `4` | door object id (portal owner id) low / high (high starts a record) |
| `5` | `DoorRecord.Kind` bits (Door 1, IBarnDoor 2, GateDouble 4, IElectronicGate 8, CanLargeAnimalUse 16, DoorSingleGender 32) |
| `6` | lock type (`tLock` 0-6) |
| `7` / `8` | lock owner SimDescription id low / high |
| `9` / `10` | lock owner household id low / high |
| `11` | one-way room |
| `12` / `13` | room A / room B |
| `14` / `15` | one owner-list id low / high (appended to the record) |
| `16` | managed epoch (`GetLotDoors`' `out epoch`) |
| `17` | end; value = record count (a different count leaves the lot invalid) |
| `18` / `19` | invalidate one lot (low / high) |
| `20` | invalidate all |
| `21` / `22` | query (low / high): answer 1 when the native table of that lot is valid in the current native epoch |

Adapter for ts3fixes (built 2026-10-18, offline only; mapping and tests in docs/105 §10.5 "Native binding"; differences: it sends `16` once per lot right after `2`, and on a 0 answer it drops its own cached lot before the read): at a route START, for each lot it mirrors, query `21`/`22`. On 0 it calls `DoorMirror.GetLotDoors(lot, out epoch)`; when the answer is not null it sends `1`, `2`, then per record `3`-`16`, then `17`. A null answer sends nothing, so the lot stays invalid. The native side invalidates at the world epoch and at the build/buy exit IC; ts3fixes keeps its own `Invalidate` for `ImportContent`. P4's native reader `SpDoorFind(lot, owner id)` answers only for a valid lot of the current epoch. An owner id with no record is unknown and takes the guard path, never Anybody (I-105-32).

**Checks [offline]:**

- `build.cmd` selftest `TestSnapImages`: K1 on 3 seeds x 300 writes with a C rasteriser (210 cuts; audit 0 mismatches and incremental == full rebuild at every cut; unsignalled writes are found), K2, K5, strategy `none` (no lot images, world audit only), the tile rule, world events, START gating and the door channel through the GetOption hook.
- `steerro-test` section SNAP, seeds 1 and 2 x 3000 writes, high-cost stamps and removes through the game's own `WaterGrid_MarkB 0x670750`: 714 and 718 cuts, 0 mismatches, incremental == full, unsignalled writes found, 9,281 and 9,564 tiles rebuilt. The other steerro-test sections pass.
- `node tools/hook-sites.ts --check`: 0 missing, no new site.
- `snap-audit-report.ts --self-check`, `queue.ts tools/harness/queues/snap-p3.json --dry-run`, `node tools/check-docs-code.ts`.

The fake world's writers are stand-ins with the game's layouts (only the rasteriser is game code); the live audit checks the game's footprint writers.

**Run (audit only, no timing claim, so daytime is fine):** asi parked at `game-copy/ts3native.asi.snapp3` (sha256 `6c8a8971f20174cb90f347a4ed663585d08d006ec82df0ec628b0de2355bc365`). Command: `node tools/harness/queue.ts tools/harness/queues/snap-p3.json` (jobs `bp-snap-p3`, `ip-snap-p3`: env-on settings, Spring saves, seed 12345, 10 min, `RouteSnap.Enabled=1 Mode=0 AuditEvery=4`). Then `node tools/harness/snap-audit-report.ts probe-out/queue/snap-p3-<date>-<job>-native.json --log <that job's ts3native.log>`.

**Cost [inferred, I-94-37]:**

- A cut that rebuilds nothing walks the lot table once (deferred-flush count) and copies pointers: tens of µs.
- Grid and bnm are rebuilt at most once per cut while footprints churn: grid removes run at ~330/s live, but one rebuild per cut, ~4 cuts/s.
- A full build (epoch) copies about 8-10 MB: R ~1 MB, G cells and maps ~4 MB, blend 4 MB at 2,048 m.
- An audit rebuilds every world image, several ms. At `AuditEvery=4` that is about one audit per second, so the audit run is not a performance run. The audit's fresh copies count in `spKBMax` while they live.

**Left for P4:**

- The per-lot strategy (design agent) plugged into `SpLotStrategy`.
- The cut moves into the async START handshake with the request's lot set, and the START forces first use, `ApplyPendingUpdates` and the deferred flushes.
- The shoreline trees, if the G search reads them.
- The ts3fixes door adapter above is built (docs/105 §10.5); P4 adds the reader and the request's lot set.
- The search on the copy, and K3/K4.

Effort: this build took about 3 h of session time. Left in P3: the two audit jobs (2 x 10 min) and their report.

## 11. Footprint image design from P1 data (2026-10-18)

> **Changes 2026-10-18:** new section. Static design from the first P1 runs (`bp-snap-p1`, `ip-snap-p1`, ts3native 0.25.0, 10 min each, env-on settings) plus a raw `E8`/`E9` caller scan of the Steam exe for the unattributed callers; no game run, no code. It replaces the lot side of §3.2-§3.3 (per-lot immutable images copied at START) and gate G1 of §5/§10. World-level inputs (§8) are unchanged. Ledger: docs/51 §67 (I-94-50 to I-94-58).

### 11.1 What P1 measured

Per second over the 10-minute window, from `node tools/harness/snap-counters-report.ts probe-out/queue/snap-p1-2026-10-18-{bp,ip}-snap-p1-native.json` [verified run files]:

| Row | BP | IP | What it is |
|---|---|---|---|
| Writer rows, all threads | 1,598 | 1,941 | every hit of rows 0-16, so one logical change counts at several leaves |
| W1 apply insert / W2 apply remove | 96 / 60 | 81 / 48 | quadtree entry changes, the only per-entry tree writes |
| `0x8321F0` UpdateObjectFootprintCore | 240 | 322 | "rebuild this object's routing footprints": remove-all, new 0x44-byte footprint per level, insert. Object event `0x0E` causes 73% (BP) / 84% (IP) |
| `0x635700` remove-all = `0x62D9F0` grid remove | 337 | 407 | one grid remove per remove-all, also when the object had nothing in the grid |
| Grid add `0x636BF0`; high-cost marks `0x6733C0` + `0x670510` | 5.8; 9.8 | 13; 14 | world-level footprint grid and G marks (§8.2) |
| W6 polygon caches (8 sites) | 433 | 571 | 94-95% on the sim; mostly lazy cache fills by readers (§11.6) |
| Discourage ICs: calls / writer rows inside | 59 / 501 | 39 / 320 | design D's Add/Remove; a third (BP) / a sixth (IP) of all rows |
| Route STARTs (4 route ICs) | **38.3** | **19.1** | sync and async; §3.3 assumed ~6/s |
| Known dirty lots per START: p50 / p95 | 2 / 6-10 | 2-3 / 6-10 | only leaves that carry a lot id; 85% (BP) / 81% (IP) of STARTs also had writes of an unknown lot |
| Writer rows per START, median bucket | 11-20 | 21-50 | |
| R bit 7, lot graph builds on the sim | 0.3, 0.12 | 0.3, 0.18 | rare, as §8 expected |

Reading: the rows are dominated by Sims and objects moving on the lots where plans start and end (`0x0E` handlers, discourage footprints). The G1 limits of §5 ("≤ 200 rows/s", "≤ 5 dirty lots per START at p95") assumed that per-lot images would be copied rarely; with 19-38 STARTs/s and the start or goal lot dirty at most of them, any design that copies a lot at START copies on almost every plan.

### 11.2 Which lots a plan reads, and when they are known

| Lot | Reader | Known at START? |
|---|---|---|
| Start lot | `LotSearch_Entry` for the first start point, then the start lot leg (§9.3, docs/99 §2.8 step 6) | yes: `World_LotLookup` on the first start point |
| Goal lot(s) | goal step on the sim (`Route_GoalStep 0x75C2D0`, before the job), then `LotSearch_Entry` for the goal and, on failure, for each goal record in lookup order (docs/99 §2.8 step 7) | the primary goal's lot yes; with several goal records on different lots, only as a set of candidates |
| Transit lots | the world path through a third lot's hub gets its own lot leg between the neighbouring waypoints (docs/99 §2.8 step 9) | **no**: known only after the world A\* returns [I-94-50] |
| PlanCommon tail (`EditPath`, in the job in async mode) | `0x82F0B0` on the goal lot, else the start lot (docs/83 §2) | yes |
| World A\* | R, G, the grid `P+0xDC`, high-cost maps, `W` hashes; no per-lot quadtree [inferred, I-94-51] | world-level, §8 |

So a per-plan copy can cover start and goal at START, but transit lots are discovered during the search. Their lot legs would need either a stale image (wrong answers possible), a lazy copy requested from the sim (a round trip and a wait: the A10 failure mode in small), or a refusal and a sync fallback.

### 11.3 Options

**Lot copy cost.** BP has 82 lots and 330-386 level trees (4-4.7 per lot; 330 levels in the docs/25 `[FootprintIndex]` verify, 386 trees in the docs/98 count). Footprint entries are not measured; the docs/25 save scan (0.84 s for 330 full-map scans, cache-missing entries) suggests about 100k-250k entries world-wide, so 1.2k-3k per average lot and several times that on busy lots [inferred, I-94-56]. A deep copy into game layout (tree nodes, 12-byte leaf slots, 0x14-byte `FootprintMapEntry`, 0x44-byte footprint, polygon cache `0x24` per level plus vertex vectors, pointer fix-up through a map) costs about 0.2-0.5 µs per entry, so **0.25-1.5 ms per average lot** [inferred, I-94-56].

| | A. Per-plan copy at START | B. Ordered leaf replay into a worker clone (**recommended**) | C1. Shared immutable parts + versioned overlay | C2. Live reads under a reader lock (docs/83 QL) |
|---|---|---|---|---|
| What runs | sim copies the start and goal lots (1-2) under `+0x918`; transit lots lazily or refused | the P1 leaf stubs record each routing-data write in order; the worker applies the same game function to its own full clone, then searches | lot images with copy-on-write nodes; static footprints (walls, floors, terrain) shared, dynamic ones in an overlay | the worker reads game data while holding QL shared; sim writers take QL exclusive |
| Sim cost | 0.25-1.5 ms x ~1.3 lots x misses (85%) per START: **12-73 ms/s** BP for all STARTs, **1.8-11 ms/s** for async STARTs only (5.6/s, PLAN item 6) | record header ~0.1 µs per leaf record, footprint clone with forced polygon build ~2-5 µs per insert: **~0.15-0.6 ms/s** BP and IP [inferred, I-94-57] | as B for the overlay plus compaction copies | none, until a writer meets a held lock |
| Worker cost | none extra | 1-3 µs per applied record: ~0.5-1.7 ms/s, off the sim | composition per read | none |
| Budget (≤ 2 ms/s sim, PLAN Goal) | **fails** except the best case with async only | **passes** on both worlds with a 3x margin | passes, but see risks | **fails by design**: worker duty ~3.4% (5.6 jobs/s x ~6 ms) x 250-400 writer calls/s ≈ 9-14 collisions/s x 3-5 ms ≈ **30-70 ms/s** of sim waits, the A10 +49 ms/s failure again |
| Exact cut | yes for copied lots; transit lots stale or refused | yes: the worker applies records up to the START's sequence number before searching | yes | yes |
| Main risk | cost, transit lots | a write that bypasses the recorded leaves; replay determinism | leaf entries of static and dynamic footprints share leaves, final bits and entry order (§11.4), so "immutable parts" are not separable below the leaf | waits; deferring writes instead (design D style) changes what the game's own sync plans and steering see |

**Why not "rebuild from current footprints".** Tree state depends on history, not only on the current set: a leaf's final bits are cleared when an added entry covers a shape partly (docs/98 §15.4) and removes do not set them back [inferred, I-94-52]; the class rule keeps the last type `0x16`/`0x0A` entry of a leaf list (docs/98 §5.2), so entry order matters; node splits and merges follow the insert order. A from-scratch image (and C1's shared/overlay split) can differ from the live tree. Option A copies the live result and is exact; option B is exact if it replays the game's own leaf functions in the game's order on an identical prior state [inferred, I-94-53].

### 11.4 Recommendation: B, ordered leaf replay into a worker-owned clone

1. **Epoch (sim, loading screen):** at world event 7 (after the load's G build, §9.1), build the full clone in the worker's heap in game layout: lot table, lot graphs, level trees, entries, footprints with valid polygon caches, portals, lock-key set contents (`fp+0x20`, docs/101 §6), plus the §8 world images. Cost 30-150 ms (§3.3), once per load, travel, build/buy exit and Edit Town.
2. **Recorder (sim, the existing P1 stubs):** each hit of W1 apply insert, W2 apply remove, W3 tree create, W5 lot table insert, grid add `0x636BF0` and remove `0x62D9F0`, high-cost `0x6733C0`/`0x670510` and R bit 7 appends one record (sequence number, leaf, arguments with live pointers mapped to clone ids) to a single-producer ring. An insert record carries a clone of the footprint made on the sim right there (EnsureAllPolygons `0x80E610` first, so the worker never runs a cache rebuild that reads live lots, heights or the `X+0xA0` lock, docs/82). W6 cache fills are not recorded (§11.6). Inline writers (portal cost, age/gender flags, portal lock status, ocean owner, the 4 lock-key ICs) record the new value from their IC slot shim (the P1 slots).
3. **Rebase records:** a sim-side `LotGraph_Build` / `LotRouting_FinishBuild`, a portal IC that reaches `LotRouting_AddPortal`/`RemovePortals`, lot load, lot remove and build/buy exit record "copy lot K" after the call (option A's copier, used rarely: 0.12-0.18 lot builds/s on the sim) and suppress the leaf records nested inside.
4. **Cut at START (sim, `+0x918`):** §8.5 steps 2-4 (force first use of unbuilt start and goal lots, `ApplyPendingUpdates`, flush the deferred queue of every tree with queued inserts, which the W stubs track), then publish the ring's sequence number with the request. No lot is copied at START.
5. **Worker:** before each job, apply records up to that sequence number with the game's own functions on the clone (single consumer, so no versions, refcounts or copy-on-write for lot data), then run the search (G, docs/101 thunks). Records that arrive during a search wait in the ring.
6. **Footprint identity:** clone ids keyed by the live footprint pointer, dropped at its last W2 remove and at footprint delete (`0x80F2F0`, one more pass-through stub) so a reused address cannot alias. Object pointers stay opaque ids on the worker (owner tests compare them, never dereference).
7. **Overflow:** ring full (4 MB, ~50k records) = world epoch rebase on the sim at the next START; async refused until it is done (counted).

**Costs** [inferred, I-94-57]: sim ~0.15-0.6 ms/s (BP 510, IP 564 records/s by the rows above), plus the cut's deferred flushes (work the game's own first query would do anyway) and rebases ≤ ~0.5 ms/s; worker ~0.5-1.7 ms/s; memory one clone (10-40 MB, §3.3) plus the 4 MB ring, under the 64 MB cap and below H's ~2.2x.

**Correctness risks and their check:**

| Risk | Check |
|---|---|
| A write that bypasses the recorded leaves (in-place footprint scalar writes, portal fields from a path without an IC slot) | P3 audit (§4.2): at 1 START in 50 (async STARTs only, audit runs only) the sim hashes the live lot and the worker the clone lot at the same sequence number; mismatch class S1 names the lot and the last records |
| Replay non-determinism: anything keyed or ordered by pointer value (`FootprintSet` sorted by sub-object pointer in `0x82F0B0`, docs/83 §2) | steerro-test K1 with randomised clone allocation addresses; tree hashes must match, answers through K3 |
| A clone footprint slot that reads live state (polygon rebuild `+0xF8`, per-footprint agent lists) | caches forced valid at record time; a worker-side guard on those slot targets refuses the plan (M4) instead of reading |
| Order of deferred inserts | records are taken at the apply leaves, so the clone sees the game's apply order, including flushes started by readers |
| Lot graphs need live non-routing reads (walls, rooms, `Lot+0x298`) | built only on the sim (step 3 rebases); the worker never first-builds a lot |

**What changes in P3/P4.** P3 drops lot images, versions and the per-lot working-copy materialiser; it gains the epoch clone builder, the recorder (the P1 counters become producers), the ring, the worker apply loop, the lot rebase and the clone-vs-live audit. steerro-test K1 becomes "random writer sequences through the stubs, replay, compare clone and live trees by hash"; K2 (cut order) and K5 (lifetime: footprint delete during queued records) stay; K4 checks that the worker reads only the clone. P4 is unchanged except that the materialiser step disappears (the clone is already in game layout). World-level images (§8) go into the same clone through the same ring.

**Effort** (Claude with Rodney, hands-on hours): P1b (§11.7) ~1-1.5 h + one daytime count run per world; P3 ~4-6 h (was 3-5); P4 (G) ~3.5-7.5 h (materialiser gone); P2, P5, P6 as §5. Totals **~15-24 h (G)** plus 2-3 clean nights; R would replay into its own structures instead and keeps its +6-10 h.

### 11.5 G1 rewritten for design B

Applied by `snap-counters-report.ts` after the P1b additions; PASS only when all pass.

| # | Check | Limit | BP / IP today |
|---|---|---|---|
| 1 | Unattributed sim writer-row hits, after the §11.6 frames | ≤ 1% of sim writer rows, and no single caller ≥ 0.5%; the caller table has no "other" bucket above 1% (64 keys, keyed by leaf + return + the next frame) | OPEN: 16,336 / 7,841 (1.7% / 0.7% of rows), 61% / 47% in "other" |
| 2 | Replay records (W1, W2, W3, W5, grid add/remove, high-cost, R bit 7, inline IC records) | ≤ 1,000/s mean and ≤ 5,000/s in the worst 1-s bucket (ring sizing) | ~510 / ~564 per s (mean) PASS; buckets need P1b |
| 3 | Estimated sim record cost = records x measured per-record time (selftest timing of the clone path) | ≤ 1 ms/s | needs P1b |
| 4 | Rebase rate (sim-side lot graph builds, portal list changes, lot load/remove, build/buy exit) | ≤ 1/s in live play; measured copy time per rebase p95 ≤ 2 ms | 0.12 / 0.18 per s PASS; copy time needs P1b |
| 5 | Off-sim writer rows | only the game's own route job (absent with the snapshot on) and the blend reload | PASS |
| 6 | Probe complete | as §10 | PASS |

Dropped: "writer rows ≤ 200/s" and "known dirty lots per START ≤ 5 at p95" (they sized per-START copies, which design B does not do). Kept as information: STARTs per second and dirty lots per START.

### 11.6 Attribution of the unattributed callers

The P1 caller table keys a hit by the leaf's return address. Static closure: callers of each address through raw `E8`/`E9` scans, stopping at the P1 source frames (39 IC slots, `World_FireEvent`, `Footprint_SetEnabled`, the object event handlers) [verified call edges; which family dominates each count is inferred, I-94-54].

| Return address (hits BP / IP) | Leaf called there | Unattributed sources above it |
|---|---|---|
| `0x63590B` in `0x635700` (2,330 / 815) | grid remove `0x62D9F0` (one per remove-all) | every unattributed remove-all: the `0x82B51F` row, lazy terrain footprints, lazy lot builds, the platform manager and the design D drain (below) |
| `0x82B51F` in `RoutingWorld_LockedLotUpdate 0x82B450` (1,459 / 516) | remove-all `0x635700` | the remove-all of `0x8321F0`/`0x833560` when no frame is open: **Lot PlatformManager footprint refresh `0xB57F20`** (strings "Lot/PlatformManager/existingPlatformObjects"; from `Lot_FinishLoad`, `IC_World_SetActiveLotImpl`, `IC_UserToolUtils_UserToolGenericImpl`, vtables at `0x1085260` and `0x107F8E8`) -> `0x8334A0`; **UserToolWorldObject TryDrop `0xD442B0`** (vtable `0x1087FFC`), which calls the `0x0E` handler `0x9470B0` directly, outside the event list; **`TreeComponent_Create 0x95EC10` -> `FootprintComp_TreeInit 0x948F30`** -> `0x833560`. BP's `0x8321F0` "none" rate (146/min) equals this row |
| `0x833534` in `RoutingWorld_ObjectFootprintFromTool 0x8334A0` (72 / -) | `0x8321F0` | the same `0xB57F20` and `0xD442B0` paths (the only callers of `0x8334A0` besides the `0x0E` handler) |
| `0x666C7A` in `LotQuadTree_Insert 0x666C50` (879 / 388) | W1 apply insert (immediate, tree not pinned) | `PathPlanner_AddFootprint 0x6376D0` under: **lazy terrain footprints** (`World_SurfaceTypeAtPoint 0xAB9580` -> `RoutingWorld_SurfaceAtPoint 0x834B80` -> `EnsureTerrainFootprints 0x8341D0` -> `UpdateTerrainFootprints 0x831710`), reached from `FootstepAudio_Surface 0x8693E0` (audio event handler `0x86C000`) and non-slot ICs (`TestObjectPlacement*`, `FindGoodLocation*`, `FindPlaceOnRoad`, `GetTerrainSurfaceType`, `GetFloorSurfaceType`, `GetInformationAboutRoom`); the `0x82B51F` families; `InRoom_ApplyPortalLockFootprints 0x632460` in plans without a slot frame (`World_FindPlaceOnRoadOffScreen` `0xC7BF70` -> `Route_PlanLocked`) |
| `0x666E54` in `LotQuadTree_Remove 0x666E30` (829 / 283) | W2 apply remove | remove side of the same families (`0x6675B0` from `0x637900` terrain footprints, `0x635700`, `0x632460` portal-lock flips) |
| `0x6669B2` in `LotQuadTree_ApplyRemove 0x666750` (736 / -) | `call edx`: footprint slot inside the remove (W6) | nested in the W2 row |
| `0x63D315` in `RoomGraph_FirstUse 0x63D2F0` (5 / -) | W4 `LotGraph_Build` | lazy first use outside the route ICs: `IC_World_GetConnectedRoomsImpl 0x7929F0`, `IC_World_FindPlacesOnShoreline 0x78C440` (via `LotSearch_Entry`), `0x655EE0` (via `0x63D880`), the `0xC7BF70` plan |
| `0x636CA3`, `0x637365`, `0x637480` in `PathPlanner_AddHangingFootprint 0x636BF0` (1 each / -) | footprint slots, `0x6733C0` | AddFootprint under the same roots |
| `0x85FA55` in `RouteFollow_EditPath 0x85F5A0` (in "other" / 1,927) | W6 `Footprint_EnsureLevelPolygons 0x80E5B0` | **cache fill by steering**: `Locomotion_ObstacleCheck 0x85FD10` in the locomotion tick (docs/82 §2); not an input change |
| `0x834964` in `RoutingWorld_RemoveDiscourageFootprint 0x834860` (in "other" / 203) | remove-all `0x635700` | **design D's own drain** (ts3native replays queued discourage removes at `+0x918` acquires and `RgEnter`, outside the IC frame, docs/84 §2.1) |
| "other callers" (10,023 / 3,709) | | table full after the first keys. By the static map: W6 fills from readers (`0x80E5B0` callers `0x80E690`, `0x80E8A0`, `0x80E910`, `0x85FA50`), deferred flushes started by readers (`LotQuadTree_FlushDeferred 0x666A40` from `QuerySegment 0x667400` (steering `0x82F0B0`), `QueryPoint 0x667480` (`FootprintsNearPoint 0x631F10`, `FootprintsAtPointNoLock 0x631FD0`), `Pin 0x666F70`), and the families above |

**P1b frames** (pass-through stubs or return-address frames as in `values.cpp`; prologues to check with `hook-sites.ts --check` and docs/68): "lazy terrain" `0x834B80`; "platform" `0xB57F20`; "user tool" `0xD442B0`; "tree init" `0x948F30`; "lazy lot build" `0x63D2F0` when no route IC frame is open; "off-IC plan" `Route_PlanLocked 0x82C6E0` when no route IC frame is open; "reader flush" `0x666A40` (its W1/W2 hits belong to the earlier queued insert, order kept); "design D drain" (ts3native sets the frame itself in its drain loop); W6 hits outside any writer frame count as "cache fill" and leave the unattributed total. The caller table grows to 64 keys keyed by (leaf, return, next frame).

### 11.7 P1b: what to add before P3

| Item | Why | Effort |
|---|---|---|
| The §11.6 frames, the 64-key caller table, a "cache fill" class for W6 | G1 check 1 | ~30-45 min |
| Records per 1-s bucket (max, p99) and the record count by kind | G1 check 2, ring size | ~15 min |
| Lot size walk at world event 7 (per lot: trees, leaves, entries, footprint bytes, polygon vertices) and one timed deep copy of the largest and the median lot on the sim | I-94-56, rebase cost (G1 check 4); confirms A's cost estimate | ~30 min |
| Lots per job: distinct lots passed to `LotSearch_Entry` per `RoutingJob_Execute`, split start / goal / transit | I-94-50, how often option A would have needed a lazy lot | ~15 min |

Run: the `snap-p1` queue again (counts only, daytime OK), BP and IP, 10 min each.

## 15. P1b status: attribution frames and design B record rates (0.27.0, counters v48)

> **Changes 2026-10-18:** new section. Build only; the game was not run. Builds the G1 inputs of §11.5 on top of P1 (§10) in `routesnap.cpp`; `snap.cpp` gets one helper (`SpProbeLotCopy`) and a layout assert. Ledger: docs/51 §69 (I-94-70 to I-94-76).

**What is built [verified offline]:** still `[RouteSnap] Count=1` (no new switch, observe only, every hook runs the game's code unchanged).

| Part | What it does | Counters (v48) |
|---|---|---|
| Six source frames (§11.6) | entry detours on Lot PlatformManager refresh `0xB57F20`, UserToolWorldObject TryDrop `0xD442B0` (its direct `0x0E` handler call is inside), `RoutingWorld_SurfaceAtPoint 0x834B80` (lazy terrain footprints), `World_FindPlaceOnRoadOffScreen 0xC7BF70` (the road plan without a route IC), `LotQuadTree_FlushDeferred 0x666A40`; the call `0x95EFF2` in `TreeComponent_Create` to `FootprintComp_TreeInit 0x948F30` (its only caller; the entry itself has a `call rel32` in its first 5 bytes) [bytes, call edge and branch scan verified on the Steam 1.67 exe]. Each pushes a return-address frame on the sim thread, like the P1 IC frames | `snSrc2[row][source]`, `snFrameCalls[6]` |
| Design D drain | `g_discDraining` (discourage.cpp, sim thread) is a source of its own and wins over an open frame: the drain replays the game's Add/Remove outside any IC frame | `snSrc2[row][6]` |
| Cache fills | a W6 hit with no source open counts as a cache fill and leaves the unattributed total (§11.6: steering `0x85FA55`, readers of `0x80E5B0`) | `snCacheFill` |
| Caller table | 64 keys: leaf << 24 \| return address, plus the next frame (the first word above the return slot that is a code address right after a `call`; heuristic, frame sizes are not known per caller) | `snUa2Key/Next/N[64]`, `snUa2Other`; v46 `snUaKey` stays 0 |
| Design B records (§11.4 step 2) | one record per hit of W1, W2, W3, W5, grid add `0x636BF0`, grid remove `0x62D9F0`, high-cost `0x6733C0`/`0x670510`, R bit 7 (`0x82B590`, `0x82A190`), and per call of the four lock-key ICs and the four portal-field ICs (cost, age/gender, lock status, ocean owner) from their slot shims; the route worker's own writes are not records (they go to its clone in B); records nested in a rebase IC frame (portal ICs 4-11, `OnExitBuildBuy`, `BuildRoutingData`, bulldoze, houseboat create/delete, `LotSetTerrainHeight`) count as suppressed | `snRec[12]` |
| 1-s buckets | records per wall-clock second into 8 bins (seconds with none included), the worst second since start | `snRecSec[8]`, `snRecMaxSec` |
| Record cost | QPC time of the record bookkeeping (lock, bucket), and on each sim W1 hit a clone-equivalent copy into a 64 KB scratch ring: footprint 0x44 bytes (W1 arg 1 = the footprint [verified `0x665C58`]), the level 0 cache entry `[fp+0x38]` (0x24 bytes [verified `0x80E5B9`]) and its polygon vector (16-byte elements whose `+0` is a heap block [verified `0x61EE20`]; element `+4` = block end [inferred, I-94-72]) | `snRecUs`, `snCloneUs/N/BytesK/MaxBytes/Fault` |
| Rebase copy | the lot of each sim `LotGraph_Build` (W4 arg 1 = lot graph = lot table node + 0x10, as P3's `SpRefNote`) is copied once with P3's canonical `SpBuildLot` at the next route START and timed; P3's image counters are left as they were | `snLotCopyN`, `snLotCopyUs[8]`, `snLotCopyMaxUs/MaxKB`, `snLotCopyFault` |

**Rules kept from P1:** one owner per address (docs/68 rule 3): `0x666A40` is a `[ProbeValues]` site; when that section owns it, `[RouteSnap]` counts from inside its stub and pushes **no** frame there, because a swapped return address would change the owner's caller keys (`VfRealRet` only knows the `[Verify]` thunk). The same holds for W4 (`[RouteGate]` site 3): no rebase frame there.

**G1 as the report now applies it** (`snap-counters-report.ts`, §11.5, PASS only when all six pass; v46 run files give OPEN on 1-4):

| # | Check | Counters |
|---|---|---|
| 1 | unattributed ≤ 1% of sim writer rows, top caller < 0.5%, "other" bucket ≤ 1% | `snUnattributed`, `snUa2*`, `snLeaf[0..16][0]` |
| 2 | records ≤ 1,000/s mean and the worst 1-s bucket ≤ 5,000 (top non-empty bin; p99 printed) | `snRec`, `snRecSec` |
| 3 | (bookkeeping + clone-equivalent copy time) / window ≤ 1 ms/s | `snRecUs`, `snCloneUs` |
| 4 | rebases ≤ 1/s (sim W4, sim lot removes, rebase ICs) and lot copy p95 ≤ 2 ms (OPEN while no copy was timed) | `snLeaf`, `snIc`, `snLotCopyUs` |
| 5 | no writer row on an "other" thread (blend reload and route worker are known) | `snLeaf[..][2]` |
| 6 | probe complete (`snReady` bits 0-2, 0 skipped, 39 slots, no frame overflow) | as §10 |

Information lines (no longer gates): STARTs/s, known dirty lots per START p95, writer rows/s. On the P1 BP file the new report reads: unattributed 1.87% of 871,618 sim rows (top caller 0.27%, other bucket 1.15%), ~505 records/s from the leaf rows, rebases 0.12/s; checks 1-4 OPEN (v46).

**Known limits [inferred, I-94-73, I-94-74]:** W4's own nested leaf hits are not suppressed (no frame at the `[RouteGate]` site), so the record rate and the worst bucket are upper bounds by the leaves of 0.12-0.18 lot builds/s; the clone-equivalent copy covers level 0 only and does not force the polygon build (a lower bound for the copy, an upper bound for nothing); the deferred flush frame also wraps flushes that a writer starts inside an IC, so `snIcWrites` can drop against P1 for the same play. Not built from §11.7: the lot size walk at world event 7 and lots per job (I-94-50, I-94-56 stay open; the timed lot copies give the rebase side).

**Checks:** `build.cmd` selftest: `TestRouteSnap` (v46 parts, now with the 64-key table) and `TestRouteSnapP1b` (each P1b frame with a leaf inside, a shared site without a frame, the drain over an IC frame, cache fill, caller keys with next frame and overflow, record kinds, 1-s buckets with empty seconds, other-thread records, rebase suppression, IC records, the clone copy on a fake footprint and its fault path, the rebase lot copy on the snap fake world with P3 counters unchanged, a live frame detour on a dummy); `steerro-test` seeds 1 and 2 x 3000 ok, "38 sites and 39 IC slots match" on the image; `hook-sites --check` 0 missing (docs/68 row added); `snap-counters-report.ts --self-check`; queue dry-run; `check-docs-code` ok.

**Run (counts only, daytime OK):** asi parked at `game-copy/ts3native.asi.snapp1b` (sha256 `0b219edeb31aaf7256f43cf74e89989c2cc26eb686797d07c186502f4bff603b`); `node tools/harness/queue.ts tools/harness/queues/snap-p1b.json` (jobs `bp-snap-p1b`, `ip-snap-p1b`: the `snap-p1` settings, 10 min each, `minCounters` 48), then `node tools/harness/snap-counters-report.ts probe-out/queue/snap-p1b-<date>-bp-snap-p1b-native.json` and the same for IP.

**Cost [inferred]:** P1's stubs plus six frame stubs (the frames are entries of rare functions except the terrain lookup and the flush), two QPC reads per record (~0.5-2k records/s), one 100-500 byte copy per sim W1 (~100/s) and one lot walk per sim lot build (0.1-0.2/s): well under 1 ms/s of sim time, the same order as the quantity being measured; the report's check 3 includes our own bookkeeping, so it overstates design B slightly.

**Effort (hours, Claude with Rodney):** this build ~1.5 h; the two runs ~25 min of game time plus reading; if check 1 still fails, one more frame per remaining family ~10-20 min each.

### 15.1 Polygon cache layout (I-94-72)

> **Changes 2026-10-18:** new subsection. Static only (disassembly of the Steam 1.67 exe plus one emulator run); no game run, no code change. Answers I-94-72 and explains the live P1b result: the clone-equivalent copy faulted 647 times out of 39,132 (1.7%, `snCloneFault`). Ledger: docs/51 §79 (I-94-120 to I-94-127).

**Who has a cache [verified].** Only footprints built by the middle constructor `0x80EED0` (outer vtable `0x1020AE8`) have one; that is every concrete class in docs/82 §3.1 except the box footprint `0xFEAE08`. Their vtable slot `+0x70` is `Footprint_EnsureAllPolygons 0x80E610`. The box class (constructors `0x80B3C0`, `0x620C80`, on the base constructor `0x807A20` only, 0x4C-byte object) has slot `+0x70` = an empty `ret` (`0xC0FD60`) and stores its box as four floats at `+0x38`, `+0x3C`, `+0x40`, `+0x44` (`0x80B451..0x80B46B`), flags at `+0x48`/`+0x49`. The lot table entry holds two such boxes at `+0x84`/`+0x88` (`LotTable_InitLotEntry 0x630CF0`, allocated with tag `0xFEAF90`, size 0x4C).

**Layout [verified at the addresses given].**

| Where | Field | Evidence |
|---|---|---|
| footprint `+0x38` | pointer to the level entry array, 0 if the allocation failed | `0x80EEF0` zeroes it, `0x80EDC0` fills it |
| footprint `+0x3C` | level count n (1 or 3; equals vtable slot 0: `0x619EF0` returns 1, `0x83F5F0` returns 3) | `0x80EE48`, `0x80EEB8` |
| array | n = 1: one 0x24-byte block from a pool free list (`0x1165D48`); n > 1: `GeneralAllocator_Memalign` of n * 0x24, align 4 | `0x80EDC0` |
| entry `+0x00/+0x04/+0x08` | polygon vector begin, end, capacity (16-byte elements) | `0x80E716..0x80E749`, `0x806700` |
| entry `+0x0C` | allocator name pointer (`0x1020AA0` after construction) | `0x80EF1E` |
| entry `+0x10..+0x1C` | bounds, four floats: zeroed by the build, then `+0x18 = +0x10`, `+0x1C = +0x14` and grown over the polygons by `0x676EB0` (bounds slot `+0xFC 0x80E570`); min x, min z, max x, max z order [inferred] | `0x80E5E2..0x80E5F1`, `0x80E57D..0x80E59A` |
| entry `+0x20` | valid byte: 0 = not built or invalidated, 1 = built **or build in progress** | `0x80E5BF`, `0x80E5CB`, `0x80E0C8`, `0x80F6F9` |
| polygon element `+0x00/+0x04` | vertex begin, end; vertex stride 8 bytes (x, z floats; count = (end - begin) >> 3) | `0x80E720..0x80E72B` (count passed to `0x7CE550`) |
| polygon element `+0x08` | vertex capacity | `0x806700` (16-byte element) |
| polygon element `+0x0C` | allocator name pointer (`0xFEBF4C` "Routing/PathPlan/FootprintPoly" from resize, `0x1020498` "Routing/Footprint" in the box path of `0x80CB40`) | `0x80673A`, `0x80CCB3` |

**When it is built and cleared [verified].**

- **Build** `Footprint_EnsureLevelPolygons 0x80E5B0(level)`: returns at once if the valid byte is set. Otherwise it sets the valid byte to 1 **first**, clears the polygon vector with `0x61EE20`, zeroes the bounds, then calls vtable `+0xF8` (polygon build; for `0xFEB848`/`0xFEB970` it forwards to `+0x100`, e.g. `0x80CB40`, which resizes the vector with `0x806700` and fills vertices) and `+0xFC` (bounds). `0x80E610` (slot `+0x70`) does the same for every level. Emulator: 300 cases, 100% block coverage of `0x80E5B0` and `0x61EE20` (spec run from the scratch directory, not committed): the build stub sees valid = 1 and an empty vector, every non-null vertex block is freed, the element `+0` words stay as they were, bounds end at 0, a valid entry makes no call.
- **Clear** `0x61EE20` (vector of polygons): frees each element's vertex block with `EA_Free 0x4E3F70` and sets end = begin. It does not free the polygon array and does not null the element `+0` words (dangling, but outside [begin, end)).
- **Invalidate** vtable `+0x18` `0x80E0B0`: sets the valid byte to 0 for all n levels and nothing else; the old polygons and vertex blocks stay allocated (stale) until the next build frees them.
- **Install from outside** `0x80F6A0` (copy-assign through `0x80BA90`) and `0x80F710` (swap begin/end/capacity with the caller's vector): bounds, then valid = 1.
- **Who builds on the sim path:** W1 itself. `LotQuadTree_ApplyInsert 0x665C50` calls slot `+0x70` at `0x665D36`, after its early exits and **after** the P1b detour point (the entry). Lazy readers (`0x80E690`, `0x80EF80`, `0x80F790`, steering `0x85FA50`, ten call sites in all) build one level on first use.

**Copy recipe (design B clone, sim thread).**

1. Read the outer vtable `[fp]`. If slot `+0x70` is not `0x80E610`, the object has no polygon cache: copy it flat (a box footprint is 0x4C bytes, so 0x44 is short by its flags) and stop. Never read `+0x38` as a pointer for such an object.
2. Read n = `[fp+0x3C]` and the array `[fp+0x38]`. If the array is 0, copy the footprint with array 0 (`0x80E610` and `0x80E0B0` check for 0, `0x80E5B0` and the lazy readers do not, so such a clone must not reach them).
3. Take the copy **after** the game's own build: hook W1 so the copy runs after `0x665D36` (or call slot `+0x70` yourself on the sim thread before copying; it is what W1 does next anyway). Then every level has valid = 1 and current polygons.
4. For each level L < n, entry = array + L * 0x24. If the valid byte is 0 (only possible when step 3 was skipped), do not copy the polygons: they are stale. Either build first (step 3) or give the clone an empty vector with valid = 0, and then the clone must never be built on the worker, because the build reads the object model (`0x938B50`, `0x939560`, `0x935770` in `0x80CB40`).
5. Copy the 0x24-byte entry, then give the clone its own polygon array: count = (end - begin) >> 4 elements of 16 bytes; for each element allocate its own vertex block of (end - begin) bytes, copy, and set begin, end, capacity = end in the clone. Keep each `+0x0C` allocator name word as it is.
6. Allocate the clone's vertex blocks and polygon array with the game allocator (`EA_AllocTagged 0x4E3F90` with the same tag), not our own heap: any game code that clears the clone's cache frees vertex blocks with `EA_Free 0x4E3F70`. The clone's level array (n * 0x24 bytes) is ours and is freed by our code; do not take it from the n = 1 pool free list `0x1165D48`, which the game's footprint code owns (not shown to be thread-safe [inferred]).
7. Point the clone's `+0x38` at its own array and keep `+0x3C`. Valid = 1 and an empty vector is a real built state (a build that produced no polygon, e.g. `0x80CB40` with no object), not an unbuilt one.

**How to tell an unbuilt cache:** valid byte `+0x20` = 0. Begin = end alone does not mean unbuilt, and begin ≠ end with valid = 0 means stale (invalidated, polygons from the previous transform). On a thread other than the builder's, valid = 1 can also mean a build in progress (the byte is set before the vector is filled), so off the sim thread neither field proves a finished cache.

**Likely cause of the 1.7% faults [inferred, I-94-125].** `SnCloneProbe` treats `[fp+0x38]` as the level array for every W1 argument. For a box footprint `0xFEAE08` that word is the box's min x as a float, so the probe reads 0x24 bytes and then two more pointers from an address made of float bits: a fault when unmapped, garbage copied (and counted as a success) when it hits mapped memory. Faults are therefore a lower bound on box hits. Less likely causes: an invalidated level is stale but still allocated, so it does not fault (I-94-123); a build racing on another thread frees vertex blocks the probe may read, but the freed heap memory normally stays mapped (I-94-126). Test: the next probe build checks slot `+0x70` before reading `+0x38` and counts W1 hits per outer vtable; if `snCloneFault` drops to 0 and the box count is at least 647, the cause is confirmed. Copy time from P1b is still a lower bound for design B: it did not build the cache and did not allocate (I-94-127).

## 17. P4: non-routing live reads (I-94-69, I-94-66)

> **Changes 2026-10-18:** new section. Static design only: no code, no game run. Sources: docs/101 §2.2 (pointer roots) and §7 (rooms, floor heights); docs/91 rows 3, 8-10, 14; docs/102 §4.1 and docs/106 §3 (engine sites that fired live); docs/60 §2.2 (closures #1-#10 of the async job); docs/88 §1-§2 (destroys); docs/38 C1 and `heightcache.cpp` (terrain graveyard); docs/108 §7 and §11.1 (rates). New static facts from capstone 5 on `game-copy/bin/TS3W.exe` (Steam 1.67): the blocker record builder and both its call sites, the path's blocker getter, the node copy `0x819E10` and the subpath record setter `0x81A0E0` (§17.5). Ledger: docs/51 §71 (I-94-90 to I-94-98).

### 17.1 Summary

- **Twelve non-routing reads** sit in `Route_PlanLocked`'s closure (§17.2). Under option G the clone run reads them live, without the live `+0x918`. One needs a copy (lock-key sets, already §12.8 item 1). One is replayed (door answers, §12.5). Three are static after load or while the sim runs and are read live with no guard (world bounds and sea level, blend layer 0, floor heights). Seven change in play and **need a guard during the clone window**: lot index, world lot tree, Lot objects, room partitions, objects by id, physics quadtree, terrain cell shapes. None needs the sync fallback in normal play; the fallback stays for lazy lot builds (D4) and the cases already in §12.6.
- **The guards exist already, for the async job** (docs/60 §2.2 closures #1, #2, #4, #5, #6, #7, #10). The §12 design switches most of them off for the clone run, in two ways: (1) §12.4.3 passes every `rtsites.cpp` stub through on the worker, which drops the worker-side `g_qtLock` hold (#1) and the `WM+0x228` hold (#5); (2) the sim-side closures key on job-live (`RgJobLive()` in `routegate.cpp`: `g_callerTid` set or `g_async.state == A_RUNNING` [verified source]), which is false after `J_DONE`, when the shadow runs (§12.4.2 step 2). So the shadow as designed would read the physics quadtree, the object hash, Lot objects and partitions with no guard, a crash risk the async job does not have today. **Design change (§17.4): the clone window counts as "live" for the non-routing closures only**, through `SnLive()` with an in-flight handshake, and the worker-side guards stay on in a clone run.
- **Answers can differ between the live run and the shadow** for reasons that are not defects of the copy: Sims move (physics), objects are destroyed, the camera swaps terrain LOD shapes. §17.4 D5 counts each writer family between the live `Route_PlanLocked` entry and the end of the shadow; a mismatch with such a write in the window is M5 (stale), not M2.
- **I-94-66 [verified for every field the plan writes]:** blocker records are 40-byte plain values (kind, two 64-bit ids, x, z, a level number), built by one function from two call sites and copied with `rep movsd`; route nodes and subpath records hold only scalars. A path built in a clone run holds no pointer into the routing world, only links to sibling paths of its own list (§17.5). K5 stays as the closing test.
- **Effort:** +2-3 h on P4 (P4 (G) now ~10-16 h). docs/88 design G becomes a prerequisite of `Mode=2` (§17.4 D6).

### 17.2 The reads

"Window" = from the live `Route_PlanLocked` entry to the end of the shadow: the live job (mean 5.1-6.1 ms in BP, 10.6 ms in IP, docs/88 §4) plus the shadow (§12.4.2), at 38.3 / 19.1 route STARTs per second (§11.1).

| # | Read in the search | Data, writer, thread | Rate in play | If read while it changes | Handling |
|---|---|---|---|---|---|
| N1 | World manager root `0x11ECBC4`: origin and bounds `WM+0xB4..+0xC4` (G cell index `0x66D850`, range test of `0xC6BAB0`); sea level `0xC61670` | world load | 0 [verified live, docs/108 §7 F-12, L10] | nothing | **live, static after load**; a new world moves the epoch (§12.6 `epoch`) |
| N2 | Lot index: `World_LotLookup 0xC68990 -> WorldManager_LotGridLookup 0xC688A0` (42 sites in P, also cost mode 3), lot list `0xC68960` | `WorldManager_RebuildLotIndex 0xC68680` under `WM+0x228`, main or sim, lazily when `WM+0x1CC` is set (by `Lot_Load`, houseboat create, `World_RemoveLotCommon 0xA48CC0`, docs/109 §D) | rare: lot add, remove, move [not measured] | the rebuild swaps the vectors: freed memory (crash) or a lot not found (other answer) | **live under the docs/60 #5 worker-side `WM+0x228` hold**: a worker-only stub, so it covers a clone run once it is not passed through (D1). A lazy rebuild on the worker nests, as today |
| N3 | World lot tree `WM+0x9C`: `WorldManager_FindLotById 0xC60D30` / `FindLotById 0xC62D40` -> `SceneNode_FindRecursive` (docs/102 §4.1 #18-20, fired live, docs/106 §3), from lot builds and room ids `0x635440` | lot load, houseboat create and delete, lot remove (sim) | rare | a relinked tree under the walk: crash | **live, writers drained** (D2: gate 15, saves, travel); world events `0x0D`/`0x0E` in the window give M5 |
| N4 | Lot objects: key `+0x48/+0x4C`, flag `+0x4BC`, bounds `+0x148..`, houseboat corners `+0x134`, transform for `Lot_WorldToLocal2D 0xAB8540`; job start test `0xB01390`, floor helper `0xAB1F00` | lot load and create (`Lot_FinishLoad`, `0xACEB20`), houseboat sailing (`Lot_SetHouseboatParent 0xAB9C40`), lot remove and `Lot_dtor 0xAC1EB0` (sim). Streaming bytes `+0xC1/+0xC4` (main) are not search inputs [inferred] | 0 outside lot events and sailing | torn transform: another lot-local point (M2); freed Lot: crash | **live, static between lot events**; a sailing houseboat lot is already refused (§12.6 `unsupported`); lot create and remove drained (D2) [I-94-95] |
| N5 | Floor heights `Lot+0x290` (`0xA8DF80` through `Lot_LevelAtPoint 0xAB78B0`, from `LotPlan_Inner`) | lot load; floor and terrain edits in build mode (`LotSetTerrainHeight` IC, floor tools) | not measured; none expected outside build mode | another level or height (M2); a resized level grid: crash | **live, static while the sim runs**: build/buy pauses the sim, so no route START happens during edits, and a window open at build entry closes in ms [inferred, I-94-94] |
| N6 | Room partitions `Lot+0x298` (`PartitionManager_RoomAtPoint 0xB499D0` from `0x624780`; `0x635440` in lazy builds) | lot load and create; rebuild `0xB54B60` from `RoutingSystem_RebuildLotRouting 0x835110` (bulldoze, houseboat, lot save, `BuildRoutingData`); wall-graph edits (build mode) (sim) | **0 writes in 10 min, BP and IP** [verified live, docs/108 §7 U8] | a rebuild frees grid blocks: crash; a stale room id | **live, writers drained** (D2: gate 15 and saves wait for the window) |
| N7 | Objects by id: `ObjectService_FindById 0x939560` (no lock, no AddRef; 15 sites in the job closure, docs/88 §1), component lookup `0x958560`: footprint owners, stairs, portal owners | create (lock-free insert, publish order verified, docs/60 #4); `ObjectService_DestroyById 0x939420`: hash erase (safe for a concurrent reader [verified, docs/88 §1]), then the last `Release` frees the object (not safe) (sim) | ~35 destroys/s in all; 1.0-1.2/s inside a job in BP, 0.15-0.3/s in IP [verified, docs/88 §2] | object freed under a raw pointer: crash; destroyed in the window but found by the live run: other answer (M5) | **hold a reference.** P4: a destroy in the window waits for it (docs/60 #4, extended by D2). Before `Mode=2`: docs/88 design G (park one reference, destroy now, release at a point with no job and no clone run) covers the window without a wait |
| N8 | Physics loose quadtree: `Routing_PhysicsRangeQuery 0x83B3A0` (from `0x654CC0`, hierarchical planner) and `Routing_PhysicsRayVertical 0x6583E0` (from `0x6593F0`, the obstacle path that builds blocker records) | shape add `0x6823E0`, remove `0x682080`, move `0x6819B0` (through `PhysShape_SetTransform 0x6871C0`); sim thread only, other threads post messages (docs/33); no lock | every moving object, every tick [not counted per second; object event `0x0E` drives 73-84% of the 240-322 footprint rebuilds/s, §11.1] | reinsert under a query: crash or a missed shape; positions also move between the live run and the shadow (other answer) | **live under `g_qtLock`** (docs/60 #1). No copy (thousands of shapes, changed every tick) and no fallback: the async job reads it live today. D3: the sim's mutators take the lock always while P4 is armed. Mutations in the window give M5 when the plan called a physics reader |
| N9 | Terrain height: `Terrain_GetHeight 0xC6A540`, `World_GetHeightAt 0xC6A250 -> WorldCellGrid_Raycast 0xC2A570` -> cell shape `cell+0x38` (~70 call sites; cost mode 3) | `WorldCellGrid_SetCellShapes 0xC2A840` on a terrain LOD change (main, no lock); terrain edits (build mode) | 64 swaps per 7 min in BP (~0.15/s) [measured, docs/60 #2] | use-after-free of the old shape (docs/38 C1); a height from another LOD shape [inferred equal, docs/91 §3.8] | **live**: `[TerrainGrave]` parks the swap's release while any ray is in flight on any thread (`g_tgInFlight`, counted in `[HeightCache]`'s `0xC2A570` stub, which the worker's rays also pass). That stub must stay active in a clone run (D1). A swap in the window gives M5 [I-94-96] |
| N10 | Terrain blend layer 0 (`0xC6BAB0` from the cost modes; `[[WM+0x54]+0x0C]+0x2C`) | world load; reload pass `0xC62AC0` (main, a value copy, §9.4) | 0 in play [verified, §14 from the P1 data] | another weight (other answer), no free | **live, static after load**; a reload in the window gives M5 |
| N11 | Lock-key sets through `fp+0x20` (on the object's footprint component, docs/101 §6) | the 4 lock-key ICs (sim, unlocked) | rare [not measured] | set reallocated under the read: crash; another door answer | **copy** (already §12.8 item 1: the working copy's footprints point at copied sets; design B records the IC values) |
| N12 | Door permission: World event 59 through the script host `0x11D4BBC` (`0x791C00` from `0x64F4D3`) | managed, per Sim | 4.30 / 8.78 calls per plan [verified, docs/108 §7] | — | **replay** in `Mode=1` (§12.5); docs/105 mirror in `Mode=2`. Not new |

Not reads of changing data: allocators and the three locked pools (docs/101 §2.2 #4-#6), component bit constants. `0xAC5832` (world object queries) was not reached in either world (docs/106 §3).

### 17.3 Pairs a writer updates together (I-94-69)

I-94-69 asks whether a writer that changes a Lot object and its routing data together can be seen half-done. Under G the routing half is the copy (the cut plus design B records up to the START sequence) and the non-routing half is live, so the question becomes: which pairs can the clone see from two different times?

| Pair | Writer | Seen split? | Effect | Handled by |
|---|---|---|---|---|
| Lot index, lot tree + lot table, lot graph | lot add and remove, houseboat create and delete | yes, if the lot event lands after the cut | a lot found live but missing in the copy: the clone run starts a lazy `LotGraph_Build` on the copy | D2 drains the writers during the window; D4 trips on a lazy build in a clone run (M4 `lazy`, sync in `Mode=2`) |
| Partitions + footprint room ids (`0x635440`) | `RebuildLotRouting 0x835110` | yes | stale rooms, or a freed grid | D2 (gate 15 waits for the window) |
| Floor heights + floor footprints | build-mode edits, then `OnExitBuildBuy` | no in live mode (no START while building) [inferred, I-94-94] | — | build/buy exit is already a rebase and gate 14 |
| Physics shape + object footprint | object move: `0x6871C0` (physics, live) and `UpdateObjectFootprintCore 0x8321F0` (copy, recorded) | yes: the footprint as of the START sequence, the shape as of the clone run | another obstacle answer; no crash | M5 through D5. The async job has the same skew today in a smaller window (footprint writers wait on its `+0x918`, physics writers do not) |
| Object + footprint owner id | destroy | yes | owner not found in the shadow | D2 wait (P4), design G (P5); M5 |

So I-94-69 resolves as: **no crash path once D1-D3 are in; time skew only, which D5 classifies.** The live verdict comes from the shadow runs (I-94-92).

### 17.4 Design changes to §12

- **D1. Pass-through exceptions (§12.4.3).** In a clone run these keep acting: the `rtsites.cpp` #1 reader stubs `0x6583E0`/`0x83B3A0` (take `g_qtLock`), the #5 worker stubs `0xC688A0` and `0x82C420` (take `WM+0x228`), and `[HeightCache]`'s `0xC2A570` in-flight count used by `[TerrainGrave]`. The §12.4.3 row "`rtsites.cpp` ... pass through" becomes "pass through except #1 and #5". The other `rtsites.cpp` sites (destroy, saves, debug frame, lifecycle) are sim-side and are not hit from the worker.
- **D2. The clone window is "live" for the non-routing closures.** `SnLive()` = `g_snapRunTid != 0`. Rare sim-side writers use an in-flight handshake (the `[TerrainGrave]` pattern): the stub does an interlocked increment of `g_snNrIn`, then reads `SnLive()`; if live, it decrements and waits for the window to close (pumping, as `WaitAsyncDone` does); if not, it runs the original and decrements. The worker sets `g_snapRunTid` with an interlocked exchange and spins until `g_snNrIn` is 0 before its first read. Interlocked operations are full fences on x86, so a writer has either finished before the first clone read or waits [design, I-94-91]. Applied to 8 sites: `ObjectService_DestroyById 0x939420` (#4), gate sites 14 `0x835240` and 15 `0x835110` (#7), `Save_WritePackage 0xAAC110`, `IC_World_BuildRoutingDataImpl 0x78AE40` and `RoutingSystem_SaveLot 0x8361B0` (#6), and the travel/quit transition ICs `0xEC1180`/`0xEC11B0` (docs/60 §2.5 drain), which also empty the shadow queue. Job-live behaviour is unchanged; `SnLive()` is an extra condition.
- **D3. Physics mutators lock always while P4 is armed.** With `[RouteSnap] Mode>=1` the #1 writer stubs (`0x6823E0`, `0x682080`, `0x6819B0`) take `g_qtLock` on every call, not only while a job runs, so the hottest writer needs no handshake. Cost: one uncontended critical section per shape update, tens of ns; contended only while the worker is inside one of the two physics readers [inferred, I-94-93; the existing `vfRtQtWaitUs` measures it].
- **D4. Lazy-build tripwire.** `LotGraph_Build 0x63CB90` (owned by `[RouteGate]` site 3) and the insert path of `LotTable_GetOrInsert 0x62EAB0` count `snCloneLazy` when hit in a clone run and set `abort = lazy` (M4). The run is not cut short: the build writes only the copy (through T4) and reads Lot objects under D2. In `Mode=2` the job becomes `J_SKIPPED` and the plan runs sync. Expected 0 with design B's full clone [inferred, I-94-97]. **Changed in 0.30.0 (P4-H20c, §21.8):** the run is now stopped before the build or insert runs (our SEH exception `0xE0503401`, caught by the clone run's guard: record `lazy`, clone discarded, P4 stays on), because their pushes would grow the clone's `RpAlloc` vectors with the game's allocator (an EA free of our block) and write portals into the copy.
- **D5. Window counters and M5.** At the live `Route_PlanLocked` entry the job saves seven counters and reads them again at the end of the shadow: physics mutations (the #1 writer stubs), terrain swaps (`vfSwaps`), destroys (`0x939420`), lot index rebuilds (`0xC68680`, count-only today), world events `0x0D`-`0x10`, blend reloads (`0xC62AC0`) and lock-key IC calls. A family counts only if the plan called one of its readers (a per-job bitmask set by the N2, N7, N8 and N9 reader stubs on both runs). Each family that changed sets a bit in a new `nr` field of the §13 record (record `v` 2); `shadow-compare-report.ts` classes a mismatch with `nr != 0` as M5 and prints the bits.
- **D6. `Mode=2` prerequisite.** Before P5 takes clone answers, docs/88 design G is built and tests `SnLive()` as well as job-live, so a destroy in the window parks a reference instead of waiting.

**Fallbacks added to §12.6:** `lazy` (D4); a travel/quit drain during a shadow discards it (`epoch`). No other read needs the sync plan: N2-N10 are safe under D1-D3, and N11/N12 read no live data.

**What D2 costs in a shadow run.** Destroys in the window wait for it. At 1.0-1.2 destroys/s inside jobs in BP and a window of one job plus one shadow, that is about the docs/88 job-wait cost again (7.8-8.8 ms per wait, ~8-9 ms/s of sim waits in BP) [inferred from docs/88 §4]. Shadow runs are correctness runs, not timing runs; the report prints `snNrWaitUs` so this cost is not read as a P4 result. Design G (D6) removes it.

### 17.5 I-94-66: do paths built in a clone run point into the routing world?

[verified, capstone on the Steam 1.67 exe, unless marked]

- **Blocker records.** `0x64E7E0` builds one 40-byte record from eight by-value stack arguments and appends it with `rep movsd` (10 dwords). Its only callers are `0x62737F` (in `0x6271A0`, quadtree leaf entries) and `0x659597` (in `0x6593F0`, the physics vertical-ray obstacle path). Layout: `+0x00` kind (footprint slot `+0xC`: type byte `+0x35`, or 10 for class `0xFEAE08`); `+0x08` 64-bit footprint id (slot `+0x7C`: `fp+0x14/+0x18`); `+0x10` a 64-bit value (slot `+0x80`: `fp+0xC/+0x10`, stored by `UpdateObjectFootprintCore 0x8321F0` at `0x832397` and `0x8326EE` from its 64-bit third and fourth arguments; an id, not a pointer, since pointers are 32 bits here [meaning inferred]); `+0x18`/`+0x1C` the query point x and z; `+0x20` a level number (`(byte +0x32 & 0xF) - 4` of the query). The physics site passes its kind, zeros for both ids and `+0x20`, and two floats. `+0x04` and `+0x24` are never written or read (the getter `0x81D990`, path slot `+0x164`, reads `+0x00` and `+0x08..+0x20` only). `RoutingJob_Execute` copies the records into `path+0xD0` with `rep movsd` at `0x81C6D7`. **No pointer.**
- **Route nodes.** `0x819E10` writes position, direction, `+0x20`, `+0x24`, `+0x28` (always 0: the local is zeroed at `0x819E9C` and never stored again) and flags `+0x2C` (from search-node word `+0x0E`, bits 0 and 1). It does read the routing world (`RoutingWorld_Get` at `0x819E23`, passed on to `0x819680`), which T4 serves as the copy in a clone run, but stores no pointer. The undecoded 64-byte search-node fields (docs/93 §4.3) are read by the builder and the splitter, not stored in the path.
- **Subpath records.** `0x81A0E0` sets up a 64-byte record with `PathType` `+0x10`, object id `+0x18/+0x1C` and `PortalStartPos` `+0x20`, the three values `RoutingJob_Execute` copies into each `RoutingPathImp` (docs/93 §4.2). The splitter also reads world `+0x988/+0x98C` (ocean portal owner, an id).
- **Pointers the path does hold:** its own node and blocker vectors, the sibling links (path slots `+0x78/+0x80`, other paths of the same private list) and its refcount. None points into the working copy.

Verdict: a path built in a clone run stays valid after the working copy is rematerialised or freed, for every field `Route_PlanLocked` writes. The rest of the 0x190-byte object (constructor `0x8204B0` state, the options copy filled by the PlanCommon tail, which runs live) is not written in the clone run [inferred]. K5 (free the working copy, then walk the paths under the debug heap) stays as the closing test.

### 17.6 Checks this adds

| Check | Where | Pass |
|---|---|---|
| K4-NR: a fake sim thread runs the #1 mutators, `DestroyById`, gate 15 and a save entry against dummies while a clone run is armed | `TestRouteSnap` selftest | each writer either finished before the worker's first read or waited for the window; `g_snNrIn` 0 at disarm; no read of a freed dummy (debug heap) |
| K5 (I-94-66) | steerro-test, offline | as I-94-66 |
| Shadow: `snCloneLazy`, `snNrWaitUs`, the `nr` bits, M2/M3 with `nr = 0` | `bp-snap-shadow`, `ip-snap-shadow` | `snCloneLazy` 0; every M2/M3 either has `nr != 0` (then M5) or is explained |
| `Lot_dtor 0xAC1EB0` hits with `SnLive()` set | count-only stub | 0 |

### 17.7 Effort (hours, Claude with Rodney)

| Work | Hours |
|---|---|
| D1 pass-through exceptions, D3 always-lock under P4 | 0.25-0.5 |
| D2 `SnLive()` and the `g_snNrIn` handshake at 8 sim-side sites; the drain empties the shadow queue | 0.75-1 |
| D4 tripwire, D5 window counters, record `v` 2 and the report's M5 rule | 0.5-0.75 |
| K4-NR selftest, `Lot_dtor` count stub, docs/68 rows | 0.5-0.75 |
| **Total added to P4** | **2-3 h** (P4 (G) now ~10-16 h) |

docs/88 design G (D6) is costed in docs/88 and is needed only before `Mode=2`.

### 17.8 Note 2026-10-18: pass 16 node heights (docs/99 §12.8)

Post pass 16 `0x64C7C0` and its helper `0x64C580` give every planner node its real y inside `Route_PlanLocked` (docs/99 §12.8, I-99-50), so the clone run computes node heights on the worker from live data. The reads are the existing N1, N2, N4, N5 and N9, plus two that §17.2 did not list, both inside `World_GetHeightAt 0xC6A250` (and `0xC6A540` for water):

| # | Read in the search | Data, writer, thread | Rate in play | If read while it changes | Handling |
|---|---|---|---|---|---|
| N13 | Foundation height `0xB06A10 -> 0xB066E0` (lot-local through `Lot_WorldToLocal2D 0xAB8540`), from pass 16 for every node | foundation edits in build mode [inferred] | none expected outside build mode [not measured] | another node y (M2) | **live, static while the sim runs**, as N5 [inferred, I-99-54] |
| N14 | Water height `0xB793F0 -> 0xB74D10`, `0xB745A0` (world manager `0x11ECBC4`, `0x7CE4A0`, `0xC6A540`), from pass 16 | pond edits in build mode; ocean static [inferred] | none expected outside build mode [not measured] | another node y (M2) | **live, static while the sim runs** [inferred, I-99-54] |

No new guard: both writers run only in build mode, like N5. A node y that differs between the live plan and the clone run with a terrain swap in the window is M5 through D5 (N9). The §13 example record shows y = -100; real records carry the pass 16 heights, and the compare keeps y (docs/99 §12.5).

### 17.9 Line-of-sight display level writes (I-105-3)

> **Changes 2026-10-18:** new section. Static only (capstone 5 on `game-copy/bin/TS3W.exe`, Steam 1.67; `functions.csv` bounds); no game run, no code change. Live input: the BP value probe of 2026-10-18 (`values-report.ts`, I-105-3 line): `Lot_SetDisplayLevel` calls inside a `World_CanSeeObject` frame from `0x75AC22`, by thread sim / worker / other **146 / 400 / 0** (1,586 from all CanSee callers). Raise and restore are counted separately, so that is about 73 sim and 200 worker raise/restore pairs in 10 min. Ledger: docs/51 §85 (I-105-50 to I-105-59).

**What is written** [verified, docs/105 §1, §9.1]: `lot+0x39C` (plain store at `0xAC05F6`) and bit `0x10000` of the word `+0x2C` of each of the lot's level groups (`PhysShape_SetLevelEnableBit 0x681F20`: a non-atomic `or`/`and` on memory). On the restore (level goes down) the same call first runs the active camera controller's slot `+0x54` (`0xAC05D1..0xAC05F3`, before the quiet test), which zeroes the main camera's anchor `+0x7B0` (docs/107 §5.1). Quiet skips the scene-node refresh, the message and event 68. No free, no allocation on the quiet path.

**Who reads `lot+0x39C`** [verified sites: scan of every function for displacement `0x39C`, 49 functions, of which these act on Lot objects; meaning and thread inferred unless marked]:

| Reader | Use | Thread |
|---|---|---|
| `World_CanSeeObject 0x789DD0` (`0x789E7F`) | decides whether to raise; saves the level it restores | sim (script IC `0x78F0F7`, sync plans), worker (async goal building) [verified live] |
| `IC_World_LotGetDisplayLevelInfoImpl 0x7869F0`, `0xAC23A0` (`LotChangeDisplayLevel` = current ± 1) | script reads; the floor buttons compute the new level from the current one | sim [verified: ICs] |
| `IC_World_LotSetForceDoorVisibilityCheckImpl` -> `0xAB4AA0` | door visibility refresh when display level <= top | sim [verified: IC] |
| `Lot_UpdateObjectSceneNode 0xABFAC0` (`0xABFBC3`) | clamps the object's shown level to the display level (cutaway) | sim or main, by caller (docs/48 §3) |
| Main camera: `0x972B70` (from the controller update `0x976FC0`, `vt_CameraControllerMain` `+0x1C`, and `0x9743C0`), `0x97C410` | display level of the active lot (`0xC5FB00` compare) for the camera's floor | main [inferred] |
| `0xAB6800` (from `0xC636D0`), `0x981CD0`, `0x86CDF0` / `0x86F120` (from `0x86D250`, vtable `0x1029DDC`), `0xAEA440` (copies it into `+0x29C` of a lot render object), `0xABD060` (build tools `0xCD0ED0`, `0xCDA880`, `0xCF4C80`, `0xD3AD50`, `0xD3C520`) | level of a point or object against the display level (picking, placement, lot render state) | not traced |
| Writers' own reads: `Lot_SetDisplayLevel 0xAC0570`, `Lot_RoofUp 0xAC2190`, `0xAC5C90`, `0xACEEE0`, `Lot_Load 0xACF520`; lot save/load streams `0xAC68D0`, `0xACB2C0` | | sim |
| Routing debug `0x815C70` (`RoutingDebug_FrameUpdate`) | sets each lot to its top level | main, debug flags only |

Build-tool functions in `0xCCEDA0..0xD18690` (11) also read a `+0x39C`; not classified (build mode only, where async START is refused). **No routing function reads it**: the direct-call closures of `Route_PlanLocked 0x82C6E0` (1,320 functions) and `IC_Route_Plan 0x765160` (1,385) reach none of the readers above [verified, direct calls only].

**Who reads the level bit** [verified static]: the group word `+0x2C` is written only by `Realm_CreateGroup 0x682120` (`= 0x9FFFF`, bit set) and `0x681F20`, and read only by the ray leaf visitor `0x680F80` (one caller, `LineOfSight 0x6814B0`) within `0x67D000..0x690000`. The bit counts only for a mask with `0x10000` in it: `PhysicsWorld_RayCastSegment 0x686FD0` with its 5th argument set (CanSee, `IC_World_CanSeeSkyFromPosImpl`, `IC_World_PickWallAtWindowPoint`, `IC_World_PickFloorAtWindowPoint` (2), `RoutingWorld_RouteToObjectCheck`'s `0x82AEC0`, camera `0x964D70`, `0x96BB40`, `0x96C480`, `0x974770`, `0x9E57E0`, `0x9E5940`, build tools `0xCCE990..0xCCF390`; the camera functions `0x97F440`, `0x97F6C0`, `0x97F910` pass 0) and **`PhysicsWorld_RayCastVertical 0x686CC0`, which always uses mask `0x10010`**. The vertical ray is the planner's `Routing_PhysicsRayVertical 0x6583E0` (obstacle path `0x6593F0`, goal step `0x658830`). So routing already depends on the display level in vanilla: a shape under a level group above the lot's display level is invisible to the planner's vertical rays [path verified; that object shapes hang under level groups is inferred, I-105-9].

**Can a raise seen by a reader change anything?** Upper floors count as solid (bit set) for one ray set; nothing is freed. Effects by reader [inferred]:
- A sim-thread `World_CanSeeObject` (script IC) that starts during a worker raise sees the raised level, skips its own raise, and can have its rays cut by the worker's restore: a wrong line-of-sight answer. If it starts with a lower level it raises and later restores the value it saw, so whichever restore runs last wins.
- **Lost update** (the persistent case): a sim-thread level change inside the worker's window (floor buttons, `PlayFlowModel` on a lot change, `Sim.cs` roof/attic, a script CanSee) is overwritten by the worker's restore, which writes the old level and bits back without a scene refresh (quiet). The scene shows the player's floor while `+0x39C` and the bits hold the old one: wrong floor for the camera (`0x972B70`), wrong picks (`PickFloorAtWindowPoint` uses the bit), and other planner and RouteToObject answers, until the next level change. The floor buttons (`0xAC23A0`) read `+0x39C` during a raise and go one floor from the raised level. The `or`/`and` on the group word can lose the other writer's bit the same way.
- Sim-thread readers outside `+0x918` (`LotGetDisplayLevelInfo`, `CanSeeSky`, the pick ICs, object scene updates from sim ICs) get one wrong answer; a scene update keeps the wrong cutaway for that object until its next update (flicker of one object, not of the floor).
- Main-thread readers (camera, scene updates from `WorldService_Update`) and the camera call on the restore are **not new**: vanilla runs the raise and restore on the sim thread, which is not the main thread either.

**(2) Real in today's async build? Yes, a race, not a crash.** With `[RouteAsync] Enabled=1` (off by default, so a default install is not affected) the worker runs the whole `Route.Plan` IC, goal building included, and the probe saw 400 raise/restore calls there. The worker holds `+0x918`, which excludes only sim-thread readers that take it (`RoutingWorld_RouteToObjectCheck` and the gated planner sites). Display-level writers and the readers in the bullets above take no lock. Saves are covered (docs/60 #6: a save waits for the job). A sim-thread write inside a worker window was not observed; its rate is unmeasured (I-105-55).

**Fix for today's async build: keep these plans on the sim thread (chosen).** START refuses a route whose options have `ForcePhysicsBasedRaycast` (`RoutingOptions_Test 0x81C880` with `0x2000000`, the test `GoalPoint_Validate` makes before `0x75AC22`); new refusal reason `Los`, counted. The 10 script sites that set the option all build radial destinations (docs/105 §6.4), so this is exactly the set that can reach the raise, and those plans run as in vanilla. Check: `pvRaiseIn` worker = 0 with async on, and the refused share against all STARTs. Effort 0.5-1 h.
Rejected: a lock that every reader takes (main-thread camera, render and pick paths, many sites; it would also make the main thread wait on the worker). Kept for later, if the refused share turns out large or P5 needs these plans off the sim thread: **line of sight without the write.** On the worker, skip both `Lot_SetDisplayLevel` calls in CanSee and give the ray a per-thread level override (lot, level) that the group test uses instead of bit `0x10000` of that lot's level groups. That needs a replacement for the visitor's group test (the only reader, one call site `0x6814D7`), not for the shapes. Exact by construction, but it touches the hottest physics loop. 1-1.5 days with an emulator check against `los_level_mask.py`. Proxying the raising CanSee calls to the sim thread also works, but in async mode a proxy waits for the next READY poll, one tick per call (docs/60 §2.3).

**(3) P4 copy runs: N15**

| # | Read in the search | Data, writer, thread | Rate in play | If read while it changes | Handling |
|---|---|---|---|---|---|
| N15 | Level-enable bit `0x10000` of the level groups (`+0x2C`), read by the clone run's vertical rays `0x6583E0 -> 0x686CC0` (mask `0x10010`) -> `0x680F80`. The clone run never writes it and never reads `lot+0x39C` (closures above) | `Lot_SetDisplayLevel 0xAC0570`, `Lot_RoofUp 0xAC2190`, `0xAC5C90`: player floor changes, script ICs, script CanSee (sim); the live async job's goal building (worker) until the fix above | 1,586 calls in 10 min BP from CanSee callers alone, mostly paired [measured, value probe]; floor changes not counted | another obstacle answer (M2); no free, no crash | **live, counted.** D5 gains the family "display level": calls of the three writers between the live `Route_PlanLocked` entry and the end of the shadow, counted only if the plan called `0x6583E0`; a write in the window = M5. No D2 guard (no crash path). The live job's own raise ends before its clone starts (same worker, goal building first), and with the fix above radial-LOS plans never become jobs. Tripwire `snDlOnClone`: writer calls on the clone thread while `SnLive()` is set, expected 0 |

For P5 (`Mode=2`): the clone answer depends on the display level at clone time, as the live answer depends on it at plan time; a level change between the two is M5, so P5 needs nothing more. Effort on P4: +0.25 h (one D5 family, one tripwire).


## 18. P4 part A status: redirect, capture and shadow plumbing (0.28.0, counters v50)

> **Changes 2026-10-18:** new section. Build only; the game was not run and no asi is parked (nothing can run a clone before P3-B). Code: `native/ts3native/p4.cpp` (new), hooks in `ts3native.cpp`, `routegate.cpp`, `rtsites.cpp`, `values.cpp`, `routesnap.cpp`, `steerro.cpp`, `verify.cpp`, `discourage.cpp`, `heightcache.cpp`, `snap.cpp` (`Mode` now 0-1). Builds §12 except what needs the clone's internals, plus §17 D1-D5. Ledger: docs/51 §73 (I-94-100 to I-94-106).

### 18.1 What is built [verified offline]

Switch `[RouteSnap] Enabled=1 Mode=1` (default `Mode=0`). It installs only with the P3 images, `[RouteAsync]`, `[RouteGate] Enabled=1 Sites=1 Enforce=1` (every docs/60 site) and the `Route_PlanLocked` detour; otherwise `SKIP` and nothing is patched.

| Part | What it does | Counters (v50) |
|---|---|---|
| T1-T4, T2' (§12.2) | the five sites as §12.2.1, every byte set checked first (all or nothing). T1 goes into `[RouteGate]` site 8's trampoline (its relocated `add` becomes `call SnStampAdd` + 3 `nop`), or onto the game's bytes when the gate does not own the site. Thunks compare `fs:[0x24]` with `g_snapRunTid`; the worker's clone run reads `g_snapCtx` (`+0` world, `+4` per-copy stamp, `+8` per-worker clip). T1 wraps to 1 and sets the copy's wrap flag; T2' counts; T3 keeps eax, edx and the flags | `snP4Ready` bits 0-1, `snStampWrap`, `snDeadStamp` |
| Door answers (§12.5) | `P4DoorStub` at the call `0x64F4D3`: chained behind `[ProbeValues]`' stub (its jump slot re-pointed, one owner of the code bytes) or on its own call site. Live capture: calls `0x791C00` itself and records the 9 argument dwords and eax (128 per job). Clone run: first unused entry with equal arguments, else 0 (`NoListeners`) and abort `door-miss`; never a managed call | `snP4Ready` bit 2 / 3, `snDoorRec`, `snDoorReplay`, `snDoorMiss`, `snDoorUnused`, `snDoorOver` |
| Per-job context (§12.3.1) | armed at the async START (1 in `ShadowEvery`, the provider's cut as version); `ServeAsync` sets a capture flag around the job's IC call; `PlanLockedHook` then captures at the live `Route_PlanLocked`: start and goal vectors deep-copied, the options object as 0x9C bytes with its four id vectors (I-94-100), agent, plan byte, guid, the out-list head's tail words; at the leave the answer (per path status `+0x94`, type `+0xB0`, object id `+0xB8`, length `+0x8C`, per 48-byte node xyz, `+0x20`, `+0x2C`), the plan time, the D5 counters at entry, the reader bits | `snShadowArmed` |
| Shadow (§12.4.2) | after `J_DONE` and the signal, on the worker, from private copies only: busy check (another job queued: skipped, no record), refusals (below), `P4CloneAcquire`, arm (`t_snapRun`, `g_snapCtx`, interlocked `g_snapRunTid`, then wait for `g_snNrIn == 0`, D2), the job's FPU state, `g_planOrig(copy world, private args, private list head)` under `__try`, disarm, answer capture, private paths released (`0x757250`'s per-path loop, then `0x866E90` on the head; verified shapes, I-94-106), compare, one JSON line, `P4CloneRelease` with the wrap/discard flags and the worker-dirty lots | `snShadow`, `snM[6]`, `snShadowUs`, `snShadowMaxUs`, `snLiveUs`, `snMatUs`, `snPathsFreed` |
| Fallbacks (§12.6, §17.4) | refusal reasons in `snAbort` (record `refused`): `clone` (no provider), `nover`, `epoch` (`rtClosing`, `rtBusy`, or the P3 epoch moved since the live entry), `cold` (I-94-105), `unsupported` (kind not in `Kinds`), `capture` (a copy failed, more than 16 paths or 4,096 nodes; the IC returning before `Route_PlanLocked` is counted with no record), `nrbusy` (a writer stayed in flight > 250 ms at the arm), `mat` (provider), `door-miss`, `door-over`, `managed`, `event`, `livelock`, `lazy`, `fault`, `other`. A fault: logged with code and address, the worker's leftover gate frames undone, the copy discarded, `snP4Ready = 0` and `g_p4On = 0` for the session (the thunks stay and serve live values) | `snAbort[16]`, `snShadowFault` |
| Pass-through (§12.4.3 with D1) | `t_snapRun` checks: `RgEnter` (site 8's trampoline still runs T1; site 3 = D4), `LockAcquireHook` (live `+0x918` = `livelock`), `LockReleaseHook`, `PvEnter` (`LotTable_Insert` = D4; the door replays behind it), `SnEnter` (writer leaves -> worker-dirty lot keys, 64, overflow = every lot; `World_FireEvent` = `event`), `SnIcEnter`, `QlEnterBody`, `TwEnterBody`, `VfEnter`, the discourage Add/Remove hooks, `RtEnter` except #1 (`g_qtCs` readers) and #5 (lot grid, pending updates), which keep acting (D1); `InvokeHook` / `HostCallHook` = `managed` (still served). `[HeightCache]`'s ray stub stays on (D1). `lotfd`, `slotro`, `obstructro` already pass every thread but the job owner | `snCloneManaged`, `snCloneEvent`, `snCloneLazy`, `snCloneLiveLock`, `snWorkerDirty`, `snDirtyOver` |
| D2 handshake | `P4NrEnter`: publish in `g_snNrIn`, step back and wait while `SnLive()`; a reader-marked gate frame (`RG_REL_NR`) ends it at the call's return. At the 8 sim-side sites while P4 is installed: destroy `0x939420`, gates 14/15, `Save_WritePackage`, `BuildRoutingData`, lot save, both travel/quit ICs (the shadow runs inline, so there is no queue to empty; `rtClosing` refuses the next one as `epoch`) | `snNrWaits`, `snNrWaitUs`, `snNrArmWaitUs` |
| D3 | the #1 physics mutators take `g_qtCs` on every call while P4 is installed | (existing `vfRtQtWaitUs`) |
| D5 | seven families: physics mutations, destroys and lot index rebuilds (our stubs, `g_nrN`), `vfSwaps`, `snWev[0x0D..0x10]`, the blend leaf, the four lock-key IC slots. A family counts when it changed between the live entry and the end of the shadow and the plan read it (reader bits from the #1, #5 and `[HeightCache]` stubs in either run; destroys, events, blend and lock keys always). A mismatch with `nr` ≠ 0 is M5, natively and in the report | `snNrBits[7]` |
| Record (§13) | `ts3native-shadow.jsonl` next to the asi, one line per shadow (refused ones included), **v2** (adds `nr`); `ShadowWorld` gives `world`. `shadow-compare-report.ts` reads v1 and v2 and applies the `nr` rule | `snJsonl`, `snJsonlFail` |

### 18.2 Interfaces left for the clone (P3-B)

`struct P4CloneProvider { cut, acquire, release }`, registered with `P4SetCloneProvider(&provider)` (external linkage, callable from snap.cpp or a new file):

- `DWORD cut()`: sim thread, inside the async START before the job is queued (§12.4.1 step 1; design B: publish the ring sequence, §11.4 step 4). 0 = no version (`nover`).
- `int acquire(DWORD ver, P4Clone* out)`: worker, before each clone run: bring the clone to `ver` (apply records, rematerialise worker-dirty lots and, after a wrap, every lot), fill `world` (a routing world object in game layout, §12.8), `ver`, `epoch`, and `fresh = 1` when every node stamp was reset to 0 (P4 then restarts the per-copy stamp). Return -1, or a `P4_AB_*` reason (`epoch`, `mat`, `unsupported`).
- `void release(const P4Clone*, LONG flags, const u64* dirty, int nDirty)`: worker, after the run: `P4REL_WRAP` (the stamp wrapped: rematerialise every lot), `P4REL_DISCARD` (fault: throw the copy away), the lot keys the clone run wrote (`nDirty = -1`: every lot).

Not P4's: the epoch build of the clone, the record ring, the materialiser with its order and polygon-cache guarantees (§12.8 items 1-3, 5-6), and the steerro-test K3/K4/K5 sections that need a real copy.

### 18.3 Deviations from §12/§13 and what is not built

- **Boundary values.** The record's `mType` is derived at the `Route_PlanLocked` boundary for both answers (first path status through `0x752620`'s table, no path = 2, I-94-104); `o58` is `[]` on both sides (the PlanCommon tail fills it later); node `type` is -1; `tie` is `[]` (the docs/108 F-7 tie set is not captured, so a goal tie shows as M2 until part B adds it); `stale` is false (the per-lot mark sequence is P3-B's). `PortalStartPos` and the blocker records of §12.6 are not compared (not in the §13 format).
- **Written on the worker after the shadow**, not at the sim's collect (§13 said collect): no sim time. `gameUs` is the live job's `Route_PlanLocked` time on the worker.
- **Unused door answers** are counted (`snDoorUnused`), not classed M2 (no record field).
- **Private arguments** rest on I-94-100 to I-94-102 (options size, plain start/goal records, out-list tail words).
- **Not built:** the `Lot_dtor 0xAC1EB0` count stub of §17.6; the §12.2.3 uninstall at world close (the thunks are inert without a clone run); freeing the per-worker clip scratch at worker exit (the worker never exits); the "one plan of each kind" part of the cold check (the live job of the same kind always runs first, so only the guards are tested, I-94-105); options bits "not seen live" and the sailing-houseboat case as `unsupported`.
- **Counters v50 sit after a 128-int32 placeholder for P3-B's v49** (`p3bReserved`, `+0x2768..+0x2967`). When P3-B merges, its v49 replaces the placeholder; if it is not exactly 128 int32, v50 moves to its end (update the `static_assert` in `TestP4`, `agent.js` and docs/registry.md).

### 18.4 Checks

- `build.cmd` selftest `TestP4`: the v50 layout; T1-T4 on dummy code (refused on one differing byte; live values by default; the copy's values for the armed thread and the live ones for another thread at the same time; the word-only stamp add; the wrap to 1; T2' counted; T3 keeps eax, edx and CF; T1 inside a gate trampoline); the door stub chained behind `[ProbeValues]`' slot and on its own call site, pass-through, record, replay, a used-up entry as `door-miss`; D2 (a writer thread waits for the armed window and enters after the disarm; the arm gives up on a writer in flight; the `RG_REL_NR` undo); D5 bits; the whole shadow with a fake planner and a fake provider: refused `clone` with no provider, M0 with the door replayed and the private path released through a fake `0x866E90`, M1 (node y), M2 (goal index), M3 (status), M5 (a destroy in the window, `nr` 4), `door-miss`, busy (no record), `epoch`, `cold`, `unsupported`, tripwires, worker-dirty keys and overflow, and a fault in the clone run (P4 off, copy discarded, nothing armed afterwards). The 11 records it writes, read by `node tools/harness/shadow-compare-report.ts`, give the same classes (M0 1, M1 1, M2 1, M3 1, M4 6, M5 1).
- `shadow-compare-report.ts --self-check`: v2 `nr` cases and one line exactly as `P4Record` writes it.
- `steerro-test` seeds 1 and 2 x 3000: ok; new line "P4: 5 thunk sites, the door call and the list release prologue match" on the Steam 1.67 image.
- `node tools/hook-sites.ts --check`: 0 missing (docs/68 row added, site 8 row amended); `node tools/check-docs-code.ts`.

### 18.5 Risks

1. **Door replay key** (I-94-103): if any of the 9 arguments is a pointer into routing data, every clone-run query misses (`door-miss` on every plan that asks about a door). Read this first in part B, before the first shadow run.
2. **Private arguments** (I-94-100 to I-94-102): the options size and the out-list tail words are inferred; a wrong guess shows as M2/M3 noise or a fault (caught, P4 off).
3. **D2 waits**: destroys, saves and gates 14/15 wait for a running clone run (§17.4 cost note). The worker's arm waits at most 250 ms for writers already in flight; after the arm a clone run must never need a lock a waiting D2 writer holds. The only shared lock is `g_qtCs` (D3), which the sim takes in physics mutators; a D2 writer that finds itself inside one (it owns `g_qtCs`) does not wait and logs "did not wait" (first 20), so no deadlock, but that write is unguarded. None is expected: no destroy, save or gate 14/15 entry is known to run inside a mutator [inferred].
4. **D3 lock always**: one uncontended critical section per physics shape update while P4 is installed, also when no shadow runs.
5. **A fault leaves the game consistent only if the clone run touched nothing live**: the K4 guard page (with P3-B's copy) is the check.

### 18.6 Effort (hours, Claude with Rodney)

| Work | Hours |
|---|---|
| This build (p4.cpp, hooks in 10 modules, D1-D5, counters v50, report v2, selftest, steerro-test site checks, docs) | ~3 |
| Left of §12.9 and §17.7 for part B: plug in P3-B's provider, the I-94-103 and I-94-100..102 reads, the F-7 tie set, the `Lot_dtor` stub, K3 (G), K4, K5, the two shadow runs and their report, fix rounds | ~6-11 |

## 19. P5 prerequisites: door answers and mod guard (2026-10-18)

Static design only: no code, no game run. Question: what `Mode=2` (P5, our clone answer taken, §12.5) needs for portal/door answers, which no longer have a live run to replay, and which mod checks of docs/104 must pass before `Mode=2` is allowed. Inputs: §12.4-§12.6, §14 (door channel), docs/105 (§2-§5 rules, §9.3 shadow, §10.5 door mirror), docs/104 and docs/107 §2 (mod guard, `[TypePatch]`), docs/103 §7, docs/108 §7 (event 59: 4.30 / 8.78 per plan BP / IP), docs/115 (`invcache`), docs/60 §2 (async proxy latency), docs/116 (go/no-go, gap group J). Ledger rows in docs/51 §74 (I-94-110 to I-94-118). Hours are Claude with Rodney (CLAUDE.md).

### 19.1 Door answers in `Mode=2`

In `Mode=1` the stub at `0x64F4D3` replays the live job's recorded answers (§12.5). In `Mode=2` the clone run is the only run, before `J_DONE`, with no live `+0x918` held, so each `World_FirePortalLockedQuery 0x791C00` call needs an answer from somewhere. Three options:

| | (a) Native evaluator from the door mirror | (b) Proxy the managed callback to the sim thread | (c) Sync fallback for plans that ask |
|---|---|---|---|
| What | docs/105 §4.5: evaluate §2's rules natively from the door mirror (§14, docs/105 §10.5), the lot mirror and a per-plan Sim profile written by a `ScriptCore.Route` prologue; S-tier lots (privacy, turnstile, VIP door, apartment elevator) answered in the prologue or sent to "ask" | the stub calls `0x791C00` as the game does; the host delegate call is already proxied to the owner thread by the `0xD75FA0` detour (0.7.1) whenever an async job runs, and served at READY polls and blocking acquires (docs/60 §2) | the clone run aborts on its first event 59 ask (`J_SKIPPED`) and the collect runs the plan sync; only plans that ask nothing keep the clone answer |
| Build (hours) | evaluator 2-3, prologue + Sim profile + channel codes 1-1.5, S-tier answers 1 (or 0 by sending those lots to "ask"), I-105-12 shadow patch 1 + 1-2 live jobs; **plus the full docs/104 guard** (§19.2) 5-8 and mod probes ~2: **~11-16 h** + 2-4 live jobs | stub branch, tripwire exemption, counters, selftest: **~1-1.5 h**; no extra live job (the P5 daytime check and the G5 night measure it) | ~0.5 h |
| Coverage | all plans whose lots pass the guard; the rest fall to (b) per lot | **all `Mode=2` plans** | plans with 0 asks inside `Route_PlanLocked`: **not measured**. docs/108 gives only the mean (4.30 / 8.78). A Poisson spread with those means would leave 1.4% / 0.02% of plans with no ask; the real spread is lumpier (world legs and in-room plans ask 0, door-heavy house plans many), so the share is higher but unknown [inferred]. A plan cannot be classified before the run (asks are lazy), so every asking plan pays the clone run **and** the sync plan |
| Correctness risk | **medium**: a reimplementation of 12 decisions (venue hours, greeted lists, 8 `OtherSimCanIgnorePrivacy` overrides, turnstiles, VIP rooms). Inputs verified static (I-105-7), equivalence open (I-105-12); a miss is a visible door bug (Sims walk through locked doors or stand at open ones). Correct only together with the mod guard | **low**: the game's own chain (vanilla or modded) answers the same lazy asks the live search would make, on the sim thread, as A10 does today. Answers read managed state at serve time, not cut time: the same skew A10 already has [inferred] | none for answers (the game plans); high waste |
| Sim cost | removes the 121-151 dispatches/s (docs/115 §5) from the sim: a sim-thread gain of its own [inferred, ~0.5-2 ms/s] | keeps today's managed dispatches on the sim (same as A10 and sync) | worse than A10 for asking plans: worker work thrown away, then a sync plan on the sim |
| Latency | none added | each ask waits for the next serve point, up to about one sim tick [inferred, docs/60 §2]; with 4.3 / 8.8 asks per plan (fewer after `Portal_LockState`'s per-search cache) a plan can take several ticks longer. **Difference from A10:** A10's live job waits while holding live `+0x918`, which is what grows sim keyed waits (I-94-11); the `Mode=2` clone holds only the working copy's lock, so the wait delays that Sim's route only (I-94-111) | sync plan latency for asking plans |

Not chosen either: §3.5 option 2 (pre-answer every portal at START) is the eager table that docs/105 §4.7 rejected (20-100 dispatches per plan, more than today).

**Decision: (b) for P5.** It is the only option that covers every plan, keeps the game's own answer (mods included, §19.2), and costs about an hour. (c) is rejected as a mode: it cannot pick plans in advance and doubles the cost of every plan that asks; it survives only as the existing `J_SKIPPED` error path. **(a) is a later, separate step**, built only if G5 shows the door waits are what limits `Mode=2` (rule below), and always together with the docs/104 guard, which (a) needs and (b) does not.

**Rule for building (a)** (from the P5 counters, I-94-112): build it when, in the G5 in-load A/B, either the door wait is more than half of `Mode=2` job wall time (`snM2DoorWaitUs / snM2JobUs` > 0.5), or ticks slept per plan in `PlanAsync` at p95 exceed A10's by more than 1 tick. Otherwise (b) stays.

**What P5 builds for (b)** (ts3native, `[RouteSnap] Mode=2` only; `Mode=1` unchanged):

1. **Stub `0x64F4D3`, `Mode=2` branch.** When `t_snap.running` and the job is `Mode=2`: set a thread-local `t_snapDoorAsk`, call the original `0x791C00` (9 dwords, cdecl, answer in eax, I-94-68), clear the flag, return the answer. No record lookup, no `door-miss` abort. `Mode=1` keeps the replay.
2. **Tripwire exemption.** `InvokeHook` (`snCloneManaged`) and `World_FireEvent` in `routesnap.cpp` (`snCloneEvent`) accept a call from a clone run only while `t_snapDoorAsk` is set and the event is `0x3B`; any other managed call or event from a clone run stays a tripwire (M4 `managed`/`event`, the job `J_SKIPPED`).
3. **No new pump.** The `Mode=2` clone run is inside the async job before `J_DONE`, so A10's serve points already serve it (I-94-110). CANCEL or route destroy during a pending proxied ask takes A10's existing path for a live job.
4. **`LockedDoorsDuringPlan`** is written by the handler as it is served, as in A10; nothing at collect. A `Mode=2` job that asked and is then `J_SKIPPED` replans sync and may add the same doors again: the same as A10's async-to-sync fallback today (I-94-116).
5. **Counters** (reserve a counter version in docs/registry.md): `snM2DoorAsk` (sum), `snM2DoorHist[5]` per job (0, 1-2, 3-5, 6-10, 11+ asks), `snM2DoorWaitUs` (QPC around each proxied ask), `snM2JobUs`. The histogram also measures (c)'s coverage (I-94-113) for the record.
6. **Selftest:** in `TestSnapImages`, a fake clone run through the stub in both modes: `Mode=1` replays, `Mode=2` calls the original once per ask, an exempt ask raises no tripwire, a second managed call does.

### 19.2 Mod guard for `Mode=2`

docs/104 guards the **S tier**: managed code that runs inside event 59. It exists because the PAT variants and the native evaluator replace or batch that chain (docs/104 §2). Under (b) nothing replaces it: every ask the clone run makes goes to the game's own chain, lazily, in the order the search makes it. When the clone equals live, that ask set is the live set (G4's "door questions" row, §12.6), so a modded chain (GoHere's lot handler, a MonoPatcher `[TypePatch]` on `Lot.OnPortalPathPlan` or `Sim.OnPortalPathPlan`, a mod door class overriding `IsAllowedThrough`) runs exactly as it does under A10 today (I-94-114). NRaas overrides in the C and R tiers (GoHere `SimRoutingComponentEx.CreateRoute`, `RoutingComponentEx.DoRoute`) run on the sim before submit and after collect, also unchanged from A10 (docs/104 §3.4).

**Checks P5 must pass before `Mode=2` runs (option (b)):**

| # | Check | When | Trip action |
|---|---|---|---|
| M2-1 | Foreign native hooks inside the clone closure: every hooked site the clone run executes (`Route_PlanLocked` closure, the §12.2 patch sites, the §12.4.3 stub table) has our expected prologue or a site owner listed in the compiled docs/68 table (`hook-sites.ts`) | install (P4's existing "P4 not ready" check, now gating `Mode=2` too) | `Mode=2` off for the session, P4 shadow off, log line `RouteSnap: Mode=2 off: site <addr> owned by unknown hook`; plans run as A10 |
| M2-2 | Event 59 asks come only through the stub (tripwire, §19.1 item 2) | per clone run | that job `J_SKIPPED` (M4 `managed`/`event`), the plan runs sync; after 3 in a session, `Mode=2` off for the session (crash-cause rule: our design is wrong until shown otherwise) |
| M2-3 (log only) | docs/104 L1 (10 EA image GUIDs) and L2 (MonoPatcher ASI signatures: the `0xD7E560` detour and the `0xE59218` bytes, docs/107 §2.2) | load, world load | **no fallback**; one `ModGuard:` info line per finding so G5/G6 run files and player reports show the mod setup (~0.5 h) |

Nothing else from docs/104 is a P5 prerequisite: not L3 (method integrity), L4, L5, the census, P1 (event 59 delegate), P2 (lot handler lists) or O1-O5. They become prerequisites **of (a)**, not of `Mode=2`.

**Checks (a) needs, when it is built** (docs/104 §3, with three amendments):

1. L1, L2 (with the docs/107 §2.2 signatures added to `0xE5CA90`, `0xE5637D`, `0xE648DC`), L3 over the 550 S methods, L5, the census on `0xEA1E30`, P1 (event 59 delegate = one element, `LotManager::PortalLockedCallback`), P2 for each lot the evaluator answers for (chain = `Sim::OnPortalPathPlan`, then `PrivacySituation::OnPortalPathPlan` x n), O1 for census door classes, O2-O5 Sim side in the prologue.
2. **L3 checks the declaring class of each guarded method**, not the patched type, and resolves slots before mods load or by scanning `MonoClass+0xBC`, because a `[TypePatch]` on a subclass can swap the base's `MonoMethod` and overwrites `+0x1C` (docs/107 §2.1, I-107-5).
3. **L4's whitelist adds our own `Lot.OnPortalPathPlan` body patch** (`invcache`, docs/115, and the I-105-12 shadow hook in the same patch, docs/115 §4). `Lot.OnPortalPathPlan` is the dispatcher at the root of the S closure; docs/104 L4 lists only `hoursmemo`, so without this every vanilla install with `invcache` on would trip L3 (I-94-117).

**Trip action under (a): downgrade the answer source, never turn `Mode=2` off** (I-94-118). Session-level trips (L1, L2, L3, P1): evaluator off for the session, every ask proxied as in (b). Lot-level trips (P2, O1/O2 census hit on that lot): the evaluator returns "ask" for that lot's portals, which takes the (b) proxy. Sim-level trips (O3-O5): every ask of that plan takes the proxy. Only M2-1 and M2-2 turn `Mode=2` off or send a plan sync.

### 19.3 Effort and what changes in the plan

- **P5 door path (b) + guard M2-1 to M2-3: ~1.5-2 h** (stub branch, exemption, counters, selftest ~1-1.5 h; M2-3 log lines ~0.5 h; M2-1 is P4's check reused). This replaces docs/116 §4's "door path: proxy ~0 h / evaluator ~3-6 h" for P5; P5 becomes ~3.5-5 h + 1 clean night.
- **(a) evaluator + guard: ~11-16 h + 2-4 live jobs**, deferred behind the I-94-112 rule. In docs/116 gap group J, I-105-7/I-105-12 and I-104-2 to I-104-10 move from "P5 yes" to "(a) only"; the door-mirror rows (I-105-14 to I-105-32, I-105-40 to I-105-43) were already "evaluator path only".
- **Mod runs belong to G6 (release)**, not P5: one `Mode=2` job on a GoHere save with door settings and one with a MonoPatcher test mod (I-94-114), plus one with S3PP installed for M2-1 (I-94-115).
- This section is design only; nothing here is built or measured.

## 20. P6 release checklist (2026-10-18)

> **Update 2026-10-24 (superseded in part):** the generic jobs below (matrices, travel, soak, crowd/sweep repros) now come from `node tools/release-check.ts <prev tag> --features routesnap --min-counters 110` (feature `routesnap` in `tools/release-features.ts` and `tools/harness/feature-repros.json`, real keys of 0.36.39 / counters v110: `RouteSnap.Mode=2`, `RouteSnap.Kinds=8`, `RouteAsync.Kinds=4`, `Lots=replay` and the P5b/P5c/docs/182 switches). `snap-release.json` keeps only jobs 14-20 of §20.2 (door lock, houseboat, the 3 mod jobs, the 2 G5 A/Bs) with those keys. Remaining game runs and times: docs/116 §L.

Draft queue `tools/harness/queues/snap-release.json` for gate G6 (§5), modelled on `queues/async-release.json`. **DRAFT, not run**: every job note says so. Nothing in it can run before P5 (`Mode=2`, §19) and the P6 widening are built. `node tools/harness/queue.ts tools/harness/queues/snap-release.json --dry-run` parses all 20 jobs; it flags `game-copy/ts3native.asi.snapp5` as missing on every job (the P5/P6 build, not built yet; copy the build there under that name).

### 20.1 Settings shared by every job

- ini: the A10 stack as `async-release.json` (`RouteAsync` Enabled=1 Mode=1, `RouteGate` Enabled/Sites/Enforce=1, `Discourage` Enabled=1) plus `RouteAsync.Kinds=7` (all three Replan-family ICs, P6's widening), `RouteSnap.Enabled=1`, `RouteSnap.Mode=2` and `RouteSnap.Kinds=7`.
- **Placeholders**: `RouteSnap.Mode=2` is the §19 name but P5 has not built it; `RouteSnap.Kinds` is an invented name for "which plan kinds take the clone answer" (P5 = `ReplanFromPosition` only, P6 = all; bits mirror `RouteAsync.Kinds`). Rename both to what P5/P6 define.
- `minCounters: 49` is a floor (v49 is the next free version, docs/registry.md); raise it to P5's reserved counter version so an older asi refuses.
- `-disablestoryprogression`, Spring baseline saves (as `async-release.json`).

### 20.2 Jobs and pass rules

**Pass rule for every job:** 0 crashes, 0 watchdog lines, 0 stuck Sims (logged only, per the stuck-Sims rule), 0 snapshot audit mismatches (`snap-audit-report.ts`), `Mode=2` still on at the end (no `RouteSnap: Mode=2 off` line), fewer than 3 M2-2 `J_SKIPPED` trips (§19.2). One failure of any job fails G6; a crash is our bug until shown otherwise (two clean runs to call it fixed).

| # | Job | Run | Extra pass rule | Expected min | Timeout |
|---|---|---|---|---|---|
| 1-3 | `bp-`, `sv-`, `ip-snap-matrix` | full save matrix (`matrix: []`, all cases + reload) | every case passes (save-change test matrix rule) | ~20 each | 60 each |
| 4-9 | `bp-snap-travel-france`, `-china`, `-egypt`, `-university`, `-future`, `-future-direct` | travel save case, as `travel-all.json` | travel case passes; audit 0 after each world load | ~15 each | 45 each |
| 10 | `bp-snap-soak` | soak 45 min, ultra | largest free block not falling; image memory under `CapMB` | ~55 | 70 |
| 11-12 | `bp-`, `ip-snap-rt-s2b-sweep` | profile 10 min, repro `rt-s2b-sweep` | (shared rules) | ~14 each | 30 each |
| 13 | `bp-snap-steer-crowd` | profile 5 min, repro `steer-crowd` | steering waits not above the A10 level | ~9 | 20 |
| 14 | `bp-snap-door-lock` | profile 5 min, repro `bp-door-lock` | locked-out Sims stop at the door, household passes, `snM2DoorAsk` > 0 | ~9 | 20 |
| 15 | `ip-snap-houseboat` | profile 5 min, repro `ip-houseboat-create` | (shared rules) | ~9 | 20 |
| 16 | `bp-snap-mod-gohere` | profile 10 min, repro `bp-door-lock`, save `Snap-GoHere-BP`, `fixes.install: nraas-gohere` | door behaviour as with `RouteSnap` off on the same save; no M2-2 trip from GoHere's lot handler (I-94-114) | ~14 | 30 |
| 17 | `bp-snap-mod-monopatcher` | profile 10 min, repro `bp-door-lock-typepatch`, `fixes.install: portalplan-typepatch-test` (pulls in `monopatcher`) | the `[TypePatch]` handler runs for clone-run asks (`PortalPlanCounts` calls and locked up between the first and last repro step); `ModGuard:` L2 line present; no M2-2 trip (I-94-114) | ~15 | 30 |
| 18 | `bp-snap-mod-s3pp` | profile 10 min, `fixes.install: s3pp` | M2-1: `Mode=2` stays on, or turns off naming a site owner listed in the docs/68 table, never "owned by unknown hook" (replaces the shared `Mode=2`-on rule) (I-94-115) | ~15 | 30 |
| 19-20 | `bp-`, `ip-snap-ab` | profile 10 min, seed 12345, `ab: routesnap`, slice 2 (warm-up, then ABBA) | **G5 no-regression**: it/s on ≥ off − 2%, sim keyed waits on ≤ off (`wait-ab.ts` per site), 0 new sim-thread waits; valid only with the machine load line ok | ~14 each | 30 each |

Jobs 19-20 are timing runs: **clean night only**. Jobs 1-18 are correctness runs and can go in the same night queue; run them in a daytime window only with `--only` and never mix their timings into G5.

### 20.3 Total queue time

- Expected: ~60 (matrix) + ~90 (travel) + ~55 (soak) + ~28 (sweeps) + ~27 (repros) + ~44 (mods) + ~28 (A/B) = **~330 min, ~5.5 h** unattended, within P6's ~5-6 h (§5). Per-job figures come from past runs: profile 5 min ≈ 8.5 min and 10 min ≈ 13.6 min a job (snap-probe2, 2026-10-18), save matrix 7-9 min of cases per world plus load and reload (2026-10-15 save-matrix runs); travel and soak are [inferred] from their timeouts and `async-release.json`.
- Worst case (every job hits its timeout): 790 min, ~13 h; the queue stops earlier on two crashes in a row.

### 20.4 What is still missing

| Missing | Blocks | Effort (hours, Claude with Rodney) |
|---|---|---|
| P5/P6 build: `Mode=2`, P6 widening, the real ini key names and counter version; copy to `game-copy/ts3native.asi.snapp5` | every job | P5 ~3.5-5 h (§19.3), P6 build ~1 h (§5) |
| `routesnap` runtime switch in `profile-world.ts` (`nativeNames` or `counterSwitches`); without it the toggler sends `routesnap` as a C# patch name | 19-20 | ~0.25 h, with P5 |
| GoHere (2026-10-18: `fixes.json` `nraas-gohere`, manual download; queue `queues/snap-gohere-save.json` job `make-snap-gohere-bp` loads `Baseline-BP-Spring` with GoHere installed and saves `Snap-GoHere-BP`, repro of the same name, UNVERIFIED). Left: put the `NRaasGoHere*.package` download in the installer's downloads folder, run that queue once, then set GoHere door filters on the home front door by hand in game and save over `Snap-GoHere-BP` (no agent command sets them; the dry-run does not check saves) | 16 | ~0.5 h (one 20 min job, then the door settings by hand) |
| MonoPatcher test mod (2026-10-18: `mods/portalplan-test`, `[TypePatch]` on `Lot.OnPortalPathPlan` with the game's behaviour plus counts `Ts3PortalPlanTest.PortalPlanCounts.Read`, `[Plugin]` start; built by `build-fixes.ts` into `build/ts3-portalplan-test.package` against `MonoPatcher.dll` from the `monopatcher` download, `fixes.json` `portalplan-typepatch-test`, repro `bp-door-lock-typepatch`). Builds; never run in game: the first job 17 run is also its first test (patch applied, counts rise, door lock still works) | 17 | ~0 h (runs with the queue) |
| Repros `steer-crowd` and `ip-houseboat-create` never run (UNVERIFIED in repros.json); verify each in a short run first (repro-actions rule) | 13, 15 | ~0.5 h + 2 short runs |
| Travel: none of the 2026-10-16 `travel-all` jobs (build be4267a) failed with "trip aborted" (that message came from the earlier `followup` job `bp-future-travel-2`, where autonomy replaced the queued portal Travel). China, Egypt and France made both trips with every save check passing; they failed only on the `fixes switched on` check because `cachedreflection` was not available in that game, which bbb56ca made an info line for the travel case. University arrived and waited 20 min with no active household in the housing pick (docs/77 §2.1; `uni_move_in` and the 90 s no-progress rule since 2710d87/bbb56ca). Future never left Bridgeport (in_travel set, Sims went on with autonomy) and its child was stopped from outside, so the queue showed no verdict. Since 2026-10-18 a trip failure ends with `at failure: world/dest/in_travel/household/state; queue ...` and a child with no verdict gets `FAIL: exit N with no verdict line`. 2026-10-18 rerun (`chain21`, 23:52 PHT): University arrived (`uni_move_in` into Henry Hall, away save clean), then `travel_home` hung 8 min with no active household and no switch, and the rule did not fire (it needed `in_travel`); cause: the agent sent the NPC dorm roommates along and never dropped the student out, so the van took the early-single-departure path (docs/77 §2.3). Fixed 2026-10-19: `travel_home` in University = the phone's "Leave University" (drop out, roommates stay), plus two stall rules (no household without a switch, 90 s; trip status unchanged 120 s). A rerun of `travel-all` on the current build is needed; G6 still needs the travel cases passing with the snapshot **off** first, or a failure cannot be blamed on it | 4-9 | ~1.5 h unattended (6 jobs, 45 min caps; vacation jobs ~5 min each) |
| `S3PP` is a manual download (`fixes.json` s3pp `source.kind: manual`); the archive must be in place for `install-fixes.ts` | 18 | ~0 h if already downloaded |

Writing this checklist: ~1 h (this section and the queue file). Running it: one clean night plus ~1-2 h of fix rounds (§5).

## 16. P3-B status: design B replay clone and lot audit (0.28.0, counters v49)

> **Changes 2026-10-18:** new section. Build only; the game was not run. Implements §11.4 (design B) as the `SpLotStrategy` "replay" in a new `replay.cpp`, plus three P3 fixes in `snap.cpp` from the first P3 live runs, and the load-time lot prebuild Rodney decided the same day. Ledger: docs/51 §70 (I-94-80 to I-94-89 and I-94-99; I-94-90 to I-94-98 are taken by §17-§19). Layout facts below come from capstone on the Steam 1.67 exe [verified static] unless marked.

**Switches:** `[RouteSnap] Enabled=1 Lots=replay` (default `Lots=none`), `ReplayAuditEvery=4`, `ReplayCapMB=128`, `Prebuild=0|1`. Audit only: no search reads the clone (P4).

### 16.1 What is built

| Part | What it does | Where |
|---|---|---|
| Clone (§11.4 step 1, §12.8) | private copy of the lot planner P (0x110 bytes) with its own footprint map M = `[P+0x24]` (buckets `+4`, bucket count `+8`, size `+0xC`, rehash policy `+0x10`, node pool `+0x1C`; 0x18-byte nodes key `+0`, FME `+8`, next `+0x10`), its own lot table (`P+0x4C` buckets, `P+0x50` count, 0x194-byte nodes chained at `+0x190`, lot graph at `+0x10`), every lot's Q (0x58 bytes: vtable `0xFED994`, owner P `+0x20`, root `+0x24`, refcount `+0x34`), tree nodes (inner 0x1C from pool `0x667990`, leaf 0x14 from pool `0x667920`; flags `+4`, refcount byte `+7`, leaf list `+8`: one inline 12-byte entry or a heap array \| 1 with count `+0xC`), FootprintMapEntries (0x14: vtable `0xFEAC7C`, ref `+4`, footprint `+8`, Q `+0xC`, level and flags `+0x10`; the map node holds the only reference) and footprints. Chain order, bucket count and leaf order are copied as they are; polygon caches are copied valid. Objects the game may free come from the game's pools and allocator (nodes, leaf arrays, FMEs, map nodes and buckets, polygon and vertex arrays); P, M, lot nodes, Q and footprint blocks are ours. Clone Qs and footprints carry a refcount bias so the game's release never deletes them. | `RpBuild` (world event 7, sim, `+0x918`) |
| Recorder (step 2) | in `SpNote` before P3's dirty lock (new strategy hook `pre`): W1 `ApplyInsert(Q, footprint, flag)` → INS record with a footprint copy made on the writing thread; W2 `ApplyRemove(Q, keyLo, keyHi)` → REM; W3 `QuadTreeBuild` / W4 `LotGraph_Build` → STALE (rebase that lot at the next cut). W1's own child recursion (return `0x665F87`, its only self call) is not recorded: the replayed parent inserts the children. W6 is not recorded (§11.6). | `RpPre` |
| Footprint copy | class table from the factory `0x62CD40` (sizes 0x40-0x4C); the box class `0xFEAE08` (0x4C, box floats at `+0x38..+0x44`) is copied flat; the others get `EnsureAllPolygons` (slot `+0x70` = `0x80E610`) on the live footprint first, every level must then be valid, level array copied, polygon (16-byte) and vertex (8-byte) arrays copied into `EA_AllocTagged 0x4E3F90` blocks with their `+0xC` words. Children (list `+0x24`, nodes {next, prev, footprint}) are copied into the parent's block. A refused copy (unknown class, a level still invalid, shape caps, fault) is counted (`rpCopyFail`); its INS forces a rebase of that lot instead. | `RpFpCopy` |
| Ring (step 2) | 65,536 records of 24 bytes, appended under a spin lock by any writing thread (the sim, the game's route job and our async worker all write under `+0x918`), one consumer. Full = records dropped, rebuild at the next cut. | `RpPush` |
| Cut (step 4) | in P3's `SpBuildVersion` (sim, `+0x918`): each lot's signature (node, built byte, level base, Q pointers, both transforms, portal list, add/remove sizes) against the sim's mirror of what the clone holds; changed, new and removed lots plus the forced (STALE / refused-copy) lots go out as one LOTS record: whole-lot copies, their map nodes, fresh copies of every footprint whose key was touched by a record on a Q the clone does not know, and the whole live map order. Then SYNC (map size, bucket count, lot count) and, every `ReplayAuditEvery` cuts, AUDIT (a hash of every live lot). Then the ring position is published. | `RpCut`, `RpRebase` |
| Consumer (step 5) | thread "snap replay": applies records up to the published position with the game's `ApplyInsert 0x665C50` / `ApplyRemove 0x666750` on the clone, holding `+0x918` through the game's `Lock_Acquire` (at most ~1 ms per hold). LOTS: drop the old lot's map nodes and trees, link the new lot, swap every clone FME from the old footprint copy to the fresh one, then re-chain the whole map in the live order with the live bucket count. SYNC: a difference sets a rebuild. AUDIT: the clone lots are hashed (outside the lock) and compared. Footprint blocks no FME holds are freed after each drain. | `RpDrain`, `RpApply` |
| Audit | pointer-free lot hash: key, built byte, level base, transforms, portal pointers, add/remove sizes, per Q its lot id and bounds fields and a pre-order walk of the tree (node flags without the refcount byte; per leaf entry its masks, FME level/flags, footprint vtable, id and `+0x34`). Same code on live and clone memory. | `RpLotHash` |
| Prebuild (`Prebuild=1`) | at world event 7, before the clone: for each lot in the planner's table that `LotTable_Contains 0x628A90` accepts and whose built byte is 0, `RoomGraph_FirstUse 0x63D2F0` (thiscall P, entry, outside room word `+0x16C`), the path `LotSearch_Entry` takes at `0x640E66` (→ `LotGraph_Build` → `LotRouting_FinishBuild 0x63CAF0` → `RestoreLotBlockedBits 0x82A190`). Counters `rpPrebuilt`, `rpPrebuildFail`, `rpPrebuildUs`, `rpPrebuildKB` (process private bytes added: the game's lot graphs). | `RpPrebuild` |

**Deviations from §11.4 and why:**

- **Rebase detection by signature compare** at every cut rather than by IC- or leaf-specific records only: the portal ICs, lot insert/remove, transforms and first-use builds all show in the signature; W3/W4 records only add a forced rebase (a replaced Q may reuse the old Q's address).
- **The consumer holds `+0x918`.** The tree node pools (`[0x11CF42C]`, `[0x11CF430]`, pop at `0x667949`, push at `0x668962` / `0x6679D0`) and the map node pool (`[M+0x1C]+0x10`, `0x624A10`, `0x6281A0`) are unlocked globals; only the routing lock serialises them, as for the game's own route job (docs/106 I-106-6). Applying under the lock is the game's own discipline; a private pool redirect (4-6 detours) is the alternative if the hold time shows up in gate waits. **Refuted 2026-10-18 (§16.6):** many sim writers, and one main-thread path, use these pools without `+0x918`, and `PathPlanner_Reset` frees the pools themselves. The private pools are required, not optional.
- **Footprint state is shared across lots.** `+0x68` (`0x80E0E0`) / `+0x6C` (`0x80E130`) count lot inserts in bits 26-30 of `fp+0x34` and transform the polygons by the lot matrix (`+0xF0` = `0x80EC30`, `entry+0xA0` / `+0xE0`) when the count goes 0 → 1 and back. A record the consumer skips (its Q is not in the clone yet) changes a footprint other lots share, so the cut sends fresh copies of the footprints with those keys, and a rebase swaps every clone FME to the fresh copy.
- **The map is re-chained at each rebase.** `ApplyRemove` removes `~key` entries, then `key` entries, in chain order, and the map insert `0x628220` puts a new node after the first node of its key; the rehash `0x6644E0` re-links nodes head first. Chain order and rehash timing therefore decide the order of removals within a Q, which decides leaf merges and final bits (a K1 seed failed on a final bit before the re-chain).
- **§8.5 steps 2-4 are not forced at the cut.** Records are taken at the apply leaves, so the live state and the clone are equal at the published position without them; P4 forces them for the search.
- **No P4 provider yet.** P4 part A's `P4CloneProvider` wants a routing world in game layout; this clone is the planner P only. The wrapper (a world copy with `+0x95C` = clone P and the P3 world images) and the version handshake are P4's (§16.5).

### 16.2 P3 fixes in this build (from the P3 live runs)

| Finding | Cause | Fix |
|---|---|---|
| `tune` 580/580 (BP) and 483/483 (IP) audits mismatch at `+0x2` | `W+0x8C` is `MinimumDistanceForCarTravel`: `IC_RouteManager_SetMinimumDistanceForCarTravel 0x74B500` → `0x82A590` writes `world+0x968` and `W+0x8C` in play; the G-build path copies `world+0x968/+0x970` to `W+0x8C/+0x90` at `0x829FE8` [verified static] | tune re-read at every cut (72 bytes), shared when equal |
| IP cut cost 4.28 ms/s, Gtiles rebuilt 24,517 times; "key map full 512" | the high-cost key map (`0x6733C0` keys for `0x670510`) never erased a key, so it filled and every remove of an unrecorded key marked every tile [inferred] | erase on `0x670510` (tombstones), 16,384 slots, probe 64; tiles 32 cells (a footprint box copies 10 KB, not 40) |
| steerro-test SNAP K1 seed 4 step 725: one `Gtiles` cell cleared outside its key's box | pre-existing (fails with both changes above reverted); seeds 1-2 pass | open, I-94-89 |

### 16.3 Checks [offline]

- `build.cmd` selftest `TestSnapReplay`: fake world of `replay-fake.h` (stand-ins for `ApplyInsert` / `ApplyRemove` with leaf splits and collapse, final bits cleared and never set back, entry order, map insert after the first equal key, rehash), random allocation pads; 4 seeds x 600 writes, 487 cuts, 4,123 lot audits, 530 rebased lots: clone == live at every cut, no rebuild needed; negative control (an insert with no record) found; consumer thread drain; world event 7 builds and publishes the clone; prebuild of the unbuilt lots the table accepts; W1's child recursion not recorded; memory back to 0. P3's tile rule test updated to 32-cell tiles.
- `steerro-test` section REPLAY on the mapped Steam exe: the game's own `ApplyInsert` / `ApplyRemove`, Q constructor `0x664650` + `SetBounds 0x6646F0`, footprints of six game classes, identity lot transforms; the node, FME and map-node pools and `EA_AllocTagged` / `EA_Free` pointed at random-pad allocators for the section. Seeds 1-2, 2-3 and 3-4 x 3000 writes: 1,479, 1,537 and 1,526 cuts, 13,430, 15,267 and 14,457 lot audits, about 1,190 rebased lots each, 0 mismatches, no rebuild; with a cut after every write and no pads (`RF_CUTALL`, `RF_NOPAD`) seeds 1-4 pass too (62,189 and 50,219 lot audits). The other sections pass (SNAP seed 4: §16.2).
- `node tools/hook-sites.ts --check`: 0 missing (docs/68 row added; no new hook site). `snap-audit-report.ts --self-check` (replay rows and the P3-B verdict), `queue.ts tools/harness/queues/snap-p3b.json --dry-run`, `node --check tools/probe/agent.js`.

### 16.4 Run

asi parked at `game-copy/ts3native.asi.snapp3b` (sha256 `3e43929053ef5da326f3d27610bcad8c1d4fa37ed3e9ee87cb0229917bd34dc8`). Audit only, no timing claim, daytime OK: `node tools/harness/queue.ts tools/harness/queues/snap-p3b.json` (jobs `bp-snap-p3b`, `ip-snap-p3b`: the `snap-p3` settings plus `Lots=replay`, `ReplayAuditEvery=4`, `Prebuild=1`; 10 min each, `minCounters` 49). Then `node tools/harness/snap-audit-report.ts probe-out/queue/snap-p3b-<date>-<job>-native.json --log <that job's ts3native.log>`: P3-B PASS = clone held, 0 lot mismatches in at least 200 lot audits, no divergence / fault / dropped record, footprint copies + rebases at most 1 ms/s of sim time, clone at most 128 MB; and G3 as in §14 (now with `tune` fixed and IP's tile cost).

**Cost [inferred, I-94-86]:** sim: one footprint copy per insert record (P1b measured 418 records/s mean on BP; a copy is ~1-5 µs with the forced build mostly a no-op) ~0.2-0.8 ms/s; rebases near 0 with `Prebuild=1`, each a live map walk plus the lot copy (1-3 ms) when they happen; live lot hashing at audits (all lots, ~1/s with `ReplayAuditEvery=4`) a few ms/s in the audit run only. Consumer: ~1-3 µs per record under `+0x918`, in holds of at most ~1 ms. Memory: footprint blocks ~150-400 bytes each over 100k-250k footprints plus tree and map nodes, ~20-60 MB [inferred], plus the prebuilt lot graphs (`rpPrebuildKB`); against docs/66 (largest free block 1.3-1.5 GB on BP with DXVK) this is small, the run logs both.

### 16.5 What P4 still needs

- A `P4CloneProvider` (P4 part A, branch `worktree-agent-a131459ff8a9ef04e`): `cut()` = publish and return the ring position; `acquire(ver)` = wait until the consumer has applied up to `ver`, then hand out a routing world in game layout: a copy of the world object with `+0x95C` = the clone's P, `+0x54` / `+0x8C` / grid / blend from the P3 version of the same cut, `+0x960` W; `release(dirty)` = rebase the lots the clone run wrote (or the whole clone on `P4REL_DISCARD`). Estimated 1.5-2.5 h.
- Private copies of what a search reads beyond this audit: footprint lock-key sets `fp+0x20` (docs/101 §1), the lot graph's room vector `+0x90` and lot-edge data, P's grid `+0xDC` and pending maps, so no clone pointer reaches live memory (K4).
- §8.5 steps 2-4 at the async START (first use of start/goal lots is already covered by `Prebuild=1` for lots in the table), `ApplyPendingUpdates`, deferred flushes.
- The world manager's active lot is read live by `LotTable_Contains` (`0xC88FD0`, I-94-87); a clone run must see the value of its cut.

**Effort (hours, Claude with Rodney):** this build ~6 h of session time (the game-layout reading, three replay bugs found by the offline checks: child footprint keys, shared footprint counters, map chain order). Left in P3-B: the two audit jobs (2 x 10 min) and their report; P4 as above.

### 16.6 Pool locking (I-106-6)

> **Changes 2026-10-18:** new subsection. Static only, on the Steam 1.67 exe (capstone over every `functions.csv` function, direct `E8` call graph, names from `tools/ghidra/symbols/ts3w-1.67.symbols.csv`). No game run, no code change. Ledger: docs/51 §84 (I-106-20 to I-106-29).

**Question.** §16.1 makes the "snap replay" consumer call `ApplyInsert 0x665C50` / `ApplyRemove 0x666750` on the clone while it holds `+0x918`. It assumes that every other user of the same pools also holds `+0x918` (I-106-6). **Verdict: refuted.** The pools have no lock. The routing lock covers only the `RoutingWorld_*` writers and the planner. Lazy lot builds, lot rebuilds and loads, the portal ICs and reader flushes all pop and push the same free lists without it, mostly on the sim thread and in one case on the main thread. `PathPlanner_Reset` also frees the pools outright, so even a perfect lock would leave the clone's nodes in freed memory.

**Pools the replay touches** (forward closure of `0x665C50` + `0x666750`, every direct call followed) [verified static]:

| Pool | Pop / push | Lock | Shared with the clone how |
|---|---|---|---|
| Leaf node pool `[0x11CF42C]` (0x14 bytes) | pop `0x667920` (only caller `0x627470`, the leaf constructor wrapper); push inline at `0x668962` in the leaf deleting destructor `0x668920` (vtable `0xFEE0B4`, reached only through the node release `jmp [vt]` when the refcount byte `+7` reaches 0) | none | the global itself |
| Inner node pool `[0x11CF430]` (0x1C bytes) | pop `0x667990` (only caller `0x628B70`); push `0x6679D0` (only caller the inner deleting destructor `0x628A40`, vtable `0xFEC0C0`) | none | the global itself |
| Footprint map node pool `[P+0x28]` (0x18 bytes) | map allocator `0x624A10` / `0x624AB0` with `this = M+0x1C` (`[this+0]` = the pool; other sizes go to `EA_AllocTagged`); node free `0x6281A0` uses `[M+0x1C]` | none | `RpBuild` copies M with `memcpy`, so clone `M+0x1C` holds the **live** planner's pool. `PathPlanner_Reset` → `0x62D710` creates this pool and its allocator `P+0x2C`, which M copies at `0x62D7AE` |
| FootprintMapEntry pool `[0x11581DC]` | `0x61ED80` (refill `0xC37710`), freed by `0x61ED10` | lock `0x11CEFA8` | safe |
| EA heap `[0x11CB864]` (leaf arrays, buckets, polygons) | `EA_AllocTagged 0x4E3F90` / `EA_Free 0x4E3F70` → `0x4E5920` | the heap's critical section (`[0xF9512C]` / `[0xF95130]` around `0x4E51B0`) | safe |
| Mask table `0x11CF180` (flag byte `0x11CF428`) | `0x667740`, read by `0x667BA0` / `0x668F20` | none | written once (lazy init), constant afterwards: benign [inferred] |

The pool refill `0x4E42F0` and carve `0x4E4290` take no lock either. `ApplyInsert` and `ApplyRemove` do not reach the pending maps `P+0x30` / `P+0x3C` (pools `[P+0x34]` / `[P+0x40]`) or the A\* and cell pools (`[0x11CEF50]`, `[0x11CEF68]`, `[0x11CEF90]`, `[0x11CF448]`).

**Lock coverage.** There are 30 `Lock_Acquire 0x4E16F0` sites whose `ecx` is built from `+0x918` within the 8 preceding instructions. A reverse walk from every pool pop, push and node-release function stops at those holders. 22 holders cover part of the closure: `Route_PlanLocked`, `UpdateObjectFootprintCore 0x8321F0`, `AddPrivateFootprint 0x831BA0`, `UpdateTerrainFootprints 0x831710` (lazy terrain footprints), `RemoveFootprintLocked 0x82A0C0`, `UpdateLotWalls 0x830940`, `UpdateLotFloorFootprints 0x8336F0`, `RemoveDiscourageFootprint 0x834860`, `LockedLotUpdate 0x82B450`, `RemoveLot 0x829D50`, `UpdateLotLocked 0x82C120`, `ObstacleQuery 0x82EDB0`, `GoalFootprintGather 0x82F0B0`, `PortalCheckLocked 0x82F470`, `RouteToObjectCheck 0x831530`, load/save lot data, `DestroyPlanners 0x8299E0`, `Clear 0x82D140`, `LockedOp_WorldInit 0x829410` and the debug frame update. The analysis works per function: a holder is assumed to make its calls inside the hold. The tree closure (327 functions) and the map closure (298) still reach **72 and 67 roots without a holder** on the path. These are the writer families below, all of which touch both node pools and the map pool.

| # | Unlocked writer family (entry roots) | Pool work | Thread | Rate |
|---|---|---|---|---|
| U1 | **Lazy lot build:** `RoomGraph_FirstUse 0x63D2F0` → `LotGraph_Build 0x63CB90` → `QuadTreeBuild 0x62F8A0` and `RemoveObjectFootprints 0x635700`. Reached from the four route ICs through `Route_GoalStep 0x75C2D0` → `0x63F490`, from `IC_World_GetConnectedRoomsImpl 0x7929F0`, `IC_World_FindPlacesOnShoreline 0x78C440` (`LotSearch_Entry 0x640E00`) and `0x655EE0` (`0x63D880`) | pops (build), pops and pushes (remove-all), map inserts and frees | sim | 0.12 (BP) / 0.18 (IP) lot builds/s (P1, §11.1). `Prebuild=1` removes most of them for lots in the table, but not for lots added later or not in the table (I-94-99) |
| U2 | **Lot rebuild and load:** `IC_RouteManager_OnExitBuildBuy` → `0x835240`; `RebuildLotRouting 0x835110` (bulldoze `0x7868E0`, houseboat create/delete `0x792CA0`/`0x788800`, `Lot_Save 0xACB8A0` via `0x8361B0`, `ImportLotContents 0x997540`) → `AddLotObjectPortals 0x832890` → `0x63A1C0`; `IC_World_LotSetEntranceByTargetPointImpl` → `0x63D720` → `FinishBuild 0x63CAF0`; `Lot_Load 0xACF520` → `Lot_FinishLoad` → `PathPlanner_AddFootprint 0x6376D0` | as U1 | sim | rare: build/buy exit, lot load or add, bulldoze, save |
| U3 | **Portal ICs:** `IC_RouteManager_Add{DivingBoard,WaterSlide,Platform,Stair}Portals 0x74B3B0`-`0x74B440` → `AddObjectPortals 0x82D2E0`; `AddPortal 0x757E10`, `AddPortalLocationVariation 0x74D3F0`, `RemovePortals 0x74D6B0`; native `DoorRouting_AddDoorPortals 0x80CB40` and `0x830250`. All of these go through `RemoveObjectFootprints 0x635700` → `LotQuadTree_Remove 0x666E30` → `ApplyRemove` | pushes (node merges), map node frees | sim | per portal object placed or loaded; not separated in P1 [open] |
| U4 | **Reader flushes:** `LotQuadTree_FlushDeferred 0x666A40` from `QueryPoint 0x667480` (`FootprintsNearPoint 0x631F10`, `FootprintsAtPointNoLock 0x631FD0`: `IsPointRoutable`, `FindGoodLocation*`, `TestObjectPlacement*`, `Get{Terrain,Floor}SurfaceType`, `GetInformationAboutRoom`, `CanAttachToSlot*`, `FindPlace(s)OnRoad*`, user tools, footsteps `0x86C000` → `0x8693E0`), from `QuerySegment 0x667400` (`BlockerCheck2d 0x82E340` from `IC_RouteManager_RoutingBlockerCheck2d` and **camera `0x970200`**, `PlaceGroupSocial 0x764910`), from `0x6672E0` (`SmoothenSubPathConnections 0x761950`) and from `Pin 0x666F70` | applies queued inserts and removes: pops, pushes, map inserts and frees. It works only when `Q+0x4C` is set, which happens when `LotQuadTree_Insert 0x666C50` or `Remove 0x666E30` ran while the pin count `Q+0x48` was above 0 | sim; **main** for the camera (I-86-5); footsteps sim [inferred: `vfRtGateOffSim` 0 in `bp-env-on`, and that path passes gate site 0] | unknown: P1b's "reader flush" frame (§15) counts it |
| U5 | **Pool teardown:** `PathPlanner_Reset 0x635B70` frees and recreates the leaf and inner pools (`0x667B70`, `0x6687F0`, then `0x667A90`, `0x667A30`), the A\*, goal and cell pools, and P's map pools (`0x62E290`, then `0x62D710`). Unlocked callers: `0x829C40` (when `world+0x97A` is set) from `Save_WritePackage 0xAAC110`, from the world manager (`0xC6B090` via `0xC6CC40`, and `0xC6BCC0` from `IC_World_BuildRoutingDataImpl`) and from `0x829CC9`; also `PathPlanner_dtor 0x637520` and `Setup 0x637650`. `DestroyPlanners 0x8299E0` and `WorldInit 0x829410` hold `+0x918` but free the pools all the same | `0x4E4250` hands every pool block back through the pool's free callback | sim (save, world manager) and world load/unload | rare, but **fatal**: the clone's nodes lie in the freed blocks, and `RpFreeClone` at the next epoch would push them onto the new pools |
| U6 | Roots with no direct caller (vtable or jump entries, or a mid-function `functions.csv` entry), lock not proven: `0x627100` (→ `Pin`), `0x639B40` / `0x63AFD0` (terrain footprint helpers → `0x637900` / `AddFootprint`), `0x63DBDC` (→ `RoomGraph_FirstUse`), the Q deleting destructor `0x666A20` → `LotQuadTree_dtor 0x666350` (a Q's last release: lot graph reset `0x62E420`, lot-table eviction `LotGraph_dtor 0x62B930` [inferred]) | pops and pushes | sim [inferred] | open |

The route worker (vanilla job, our async job) and the sim's footprint ICs and object events (`0x8321F0` family) are covered, which is why the static map of §9.5 looked safe for **routing data**. For **allocator state**, the unlocked readers count too, because a flush is a write.

**Why `[RouteGate]` does not close it.** `RgEnter` takes `+0x918` at a gate site only while `g_async.state == A_RUNNING` (our async route job). The consumer's hold is not a job. Gate sites also cover only U1 and part of U2 (`0x63D2F0`, `0x63CB90`, `0x63D7B0`, `0x63D860`, `0x835240`, `0x835110`, `0x62EAB0`), not U3, U4 or U5. Gating every root (about 70 entries, one on the main thread) to pause the consumer would cost more than taking the pools away from the game.

**Required change (before the P3-B audit jobs are trusted, and before P4):** give the clone private pools. **Built 2026-10-19: §16.7.** With those, the consumer no longer shares allocator state with any game thread.

1. **Map pool, no detour:** after the `memcpy` of M, set clone `M+0x1C` to our own pool object (built like `0x62D710` does: `0x4E43D0` with node size 0x18 and the `0x624590` / `0x6245E0` callbacks), and keep `+4..+0xC` as copied. `0x624A10`, `0x624AB0` and `0x6281A0` then use it on any thread.
2. **Tree pools, 4 sites, selected by a global owner tid** like the T-thunks of §12.2. Every clone operation runs under `+0x918` (`RpBuild`, rebase and batch on the sim; drain on the consumer), so one `g_rpOpTid`, set inside the hold, is enough. The sites: pop `0x667920` and `0x667990` (whole body), push `0x6679D0` (whole body) and the inline push at `0x668962` (call-site redirect). Our own direct pops (`g_rpLeafPool` / `g_rpInnerPool` in `RpBuild` and the rebase) call the private pools directly. docs/68 rows and `hook-sites.ts --check` are needed for the 4 sites.
3. **Teardown (U5):** with private pools the clone's memory is no longer in the game's blocks, so `PathPlanner_Reset` cannot free it. Still treat any change of the live `[P+0x28]`, `[0x11CF42C]` or `[0x11CF430]` against the values seen at the clone's build as an epoch, checked at each cut and drain. The clone's P copy still points at the old live P's pending maps and lot graphs.
4. **Keep the `+0x918` hold** for now. It still serialises the consumer with the sim's cut and builder, which also write the clone, but its comment must stop saying "pools".
5. **Count it:** a pop or push on the live pools from the consumer thread while `g_rpOpTid` is set is a bug counter (`rpLivePool`), and a P3-B PASS needs it at 0.

Without the change, a U1-U4 write on the sim during a drain can corrupt a free list: the same node goes to two owners, or a node is lost. That shows up later as a crash in an unrelated quadtree or footprint map, not as an audit mismatch. U5 is a use-after-free at the first save or world change after the clone exists. I-94-81's live check (`rpFaults` 0, no crash) would read a race-free run as a pass. It cannot prove the pools safe.

**P4 note (the original I-106-6).** The A\* node, goal node and cell pools (`0x61AC90` / `0x61AD00`, `0x61AE80` / `0x61B520`, `0x61EB90` / `0x61EBD0`, `0x66BB50` / `0x66BF60`) have the same unlocked writers: U1, U2 and U5 run room-to-room A\* inside `LotGraph_Build` (`InRoomPlan`, `InRoomPlanToPoint`, `RoomToRoomAStar`; 20 roots, of which only `Route_PlanLocked` and `SaveLotData` hold `+0x918`). A P4 clone search on the worker must take these from per-job pools too, through the same tid selector.

**Effort (hours, Claude with Rodney):** private map pool ~0.5 h. Four tree pool redirects with selftest, steerro-test REPLAY on the redirected pools, docs/68 and the hook check ~2-3 h. The epoch check and counter ~0.5 h. P4's A\* and cell pool redirects (6 sites) ~2 h when P4 starts.

### 16.7 Private pools built (counters v53)

> **Decision 2026-10-19 (Rodney):** one worker keeps one 96 MB region (a reservation, committed only as used; the most used live so far is 19.9 MB, 0.30.1 BP). When P4/P5 gets 2-3 route workers, each worker gets at least 64 MB: 128-288 MB reserved against a live largest free block of ~1.25-1.5 GB (docs/66).

> **Changes 2026-10-19:** new subsection. Build only; the game was not run. Implements §16.6 steps 1-5 and the P4 note in a new `native/ts3native/pools.cpp`, with small changes in `replay.cpp`. Ledger: docs/51 §87 (I-106-40 to I-106-47). Reuses the design of the earlier P4-B WIP commit `8f4d437` (never merged), with its own owner switch for P4 jobs and the counters as their own block.

**What is built** [verified static for the site bytes, offline tests for the rest]:

| Part | What it does | Where |
|---|---|---|
| Sites (step 2, P4 note) | every pool's pop and push reads the pool pointer with one `mov eax, [global]` (`A1 imm32`, 5 bytes), so each becomes a `call` to a stub that returns the pool in eax: leaf `0x11CF42C` pop `0x667920`, push `0x668962` (inline in `0x668920`); inner `0x11CF430` pop `0x667990`, push `0x6679D8` (in `0x6679D0`); A\* `0x11CEF50` `0x61AC90` / `0x61AD13`; goal `0x11CEF68` `0x61AE80` / `0x61B533`; cell `0x11CEF90` `0x61EB90` / `0x61EBE5`; quadtree cell `0x11CF448` `0x66BB50` / `0x66BFAE`. Push sites hold the node in `esi`, except `0x6679D8` (`ecx`). The next instruction at every site writes the flags; the stubs change only eax. The bytes of a group are checked first, all or none; a mismatch logs the bytes and patches nothing. | `PlPatch` |
| Selection | pop: private when the thread id (TEB `fs:[24h]`) is the replay op thread `g_rpOpTid` (tree pools only) or the P4 job thread `g_plJobTid` (every pool), else the game's (one TEB read, two compares). push: by node address: a node in our region goes to the private pool on any thread, else to the game's. | `PlPop<i>`, `PlPush<i>` |
| Private pools | game-layout pool objects (size, alignment and nodes per block copied from the live pool object, or the known size 0x14 / 0x1C / 0x18 when it is not there yet), blocks from one reserved region of 96 MB (smaller when the address space has no such block), committed in 64 KB steps, never handed back (the free lists recycle it). The game's own refill `0x4E42F0` works on them through the block callback. | `PlPrivate`, `PlBlockAlloc` |
| Map pool (step 1) | after the `memcpy` of M, clone `M+0x1C` (pool pointer at `+0` of the inline allocator object) = the private map pool; `+4` (bucket sub-allocator, the locked EA heap) stays as copied. `0x624A10`, `0x624AB0` and `0x6281A0` then use it on any thread, no detour. | `RpBuild` |
| Direct pops (step 3 of the brief) | `RpTree` (clone build and lot rebase) takes inner and leaf nodes from the private pools with a C copy of the game's pop and refill (`PlAlloc`), not through the game's pop. | `RpTree` |
| Owner switch | `g_rpOpTid` is set inside the `+0x918` hold: the whole clone build and its push (`RpEpoch`), the rebase and its push, each consumer hold, the consumer's switch-off drop. | `RpOpEnter` / `RpOpLeave` |
| Epoch (§16.6 step 3) | each clone keeps the live `[0x11CF42C]`, `[0x11CF430]` and `[P+0x28]` of its build. The cut compares them with the live values: a change counts `plEpochs` and rebuilds the clone. The drain compares them with its clone at every hold: a change drops that clone at once (private memory only, so freeing it after `PathPlanner_Reset` is safe) and skips records until the cut's new EPOCH arrives. | `RpCut`, `RpDrainBody` |
| P4 jobs (P4 note) | `PoolsEnterJob()` / `PoolsLeaveJob()`: the worker's pops of all six pools are private between them. `PlInstall` sets p4.cpp's `g_p4PoolsEnterJob` / `g_p4PoolsLeaveJob` (called around every clone run) when the A\* family sites are in place; else they stay NULL and the run keeps the game's A\* pools as before. The replay op and a P4 job share one private pool set; p4clone's `g_rpUse` lock already keeps the consumer's drain out of a clone run. | `pools.cpp` |
| Counters (§16.6 step 5) | block v53 (8 int32 at `0x2AB4` in this build; after design G's v52 when that merges first): `plReady`, `rpLivePool` (an owner thread popped or pushed a game pool), `plForeign` (a thread that owns nothing pushed a private node), `plOverlap`, `plEpochs`, `plKB`, `plFull`, `plJobs`. `snap-audit-report.ts` has a "private pools" gate: PASS needs the sites in place and `rpLivePool`, `plForeign`, `plOverlap` at 0; a pre-v53 asi is OPEN. | `ts3native.cpp`, agent.js |

Install: `[RouteSnap] Lots=replay` runs `PlInstall` before the consumer thread starts; without the tree sites the replay is skipped (`SKIP route snapshot replay: no private pools`). The `+0x918` hold stays (§16.6 step 4): it still serialises the consumer with the sim's cut and builder.

**Found on the way (fixed):** a rebased lot was linked at its bucket head in the clone's lot table, while the live table may hold it further down the same chain. The audit hashes lots one by one and missed it; P4's end-to-end selftest (a fake planner that walks the table in order) caught it once the pools changed the random stream of the fake world. The rebase batch now carries the live lot order of the cut and the consumer re-links its table to it (`RpBatch::lotKeys`). Shortcut: a live lot table rehash (bucket count change) is still not followed. The same stream change made the P4 M1 selftest insert a no-op (that footprint was already in the Q); it now inserts with flag 1.

**Checks [offline]:**

- selftest `TestPools`: the 12 stubs on dummy code shaped like the sites (one differing byte: nothing patched); pops by thread (no owner: the game's; replay op thread: tree pools private, A\* family the game's; P4 job: all private; another thread while this one holds a switch: the game's); pushes by address; `rpLivePool`, `plForeign`, `plOverlap` counted; `PoolsEnterJob` refused without the sites; map pool; a pool-object change detected for each of the three values. Race: two threads, 200,000 pops and pushes each, one on a game-layout "game" pool, one as the op thread on the private pool, each node marked by its thread: 0 foreign nodes, free lists without loops, every node back in its own pool. Epoch: the replay on its fake world, the game's leaf pool object replaced between cuts: `plEpochs` +1, one rebuild, the drain drops the old clone, 150 more steps with audits at 0 mismatches, every clone tree and map node private and every live one the game's.
- selftest `TestSnapReplay` and the P4-B end to end now run on private pools (the stand-ins call the stubs as the patched sites would). `selftest ok`.
- steerro-test REPLAY K1 on the mapped Steam exe, seeds 1-2 x 3000: the FootprintMapEntry pool and general new / free still on random-pad allocators; the tree and map node pools now run the game's own pool code on real pool objects, with all 12 sites patched in the image. 1,471 cuts, 11,980 lot audits, 1,224 rebased lots, clone == live at every cut; 19,460 tree and map nodes checked (clone private, live the game's); `rpLivePool` 0, `plForeign` 0, region 320 KB. The other sections pass.
- `node tools/hook-sites.ts --check`: 0 missing (docs/68 row). `snap-audit-report.ts --self-check`, `node --check tools/probe/agent.js`.

**Not checked:** a live game run (the P3-B audit jobs and the P4 shadow runs must be redone on this asi); whether a P4 clone run frees A\* nodes on another thread after `PoolsLeaveJob` (`plForeign` shows it); how much of the 96 MB the clone uses on BP / IP (`plKB`).

**Effort (hours, Claude with Rodney):** ~5 h of session time (port of the WIP onto the merged P4-B code, fakes moved onto pool objects, the lot table order bug, tests, docs). Left: the P3-B audit jobs and the P4 shadow jobs on this asi (10 min each).

### 16.8 P3-B on the pools build: middle class 0x1020AE8 unknown (0.29.1)

> **Changes 2026-10-19:** new subsection. Live result of `bp-snap-p3b` on ts3native 0.29.0 (counters v53), cause, fix built (0.29.1, counters unchanged). Ledger: docs/51 §90 (I-94-148 to I-94-151). The fix was not run in game.

**Live result (BP, 10 min, 2026-10-18 20:44 run; the 14:50 run on the pre-pools build failed the same way)** [verified, `snap-audit-report.ts` on `snap-p3b-2026-10-18-bp-snap-p3b-native.json`]: the replay clone never built (60 builds failed, max 163.1 ms, 0 lot audits); the log names `footprint class 0x01020AE8 unknown` and 8 `clone build failed` lines; sim side 3,774,454 refused footprint copies (1.34 ms/s). P3-B: FAIL (clone none, sim cost 1.34 ms/s). G3 on the same run: 0 mismatches in 40,014 image audits, but cut cost 10.77 ms/s (gate 2).

**Cause [verified, disassembly of the Steam 1.67 exe].** `0x1020AE8` is the vtable the middle constructor `0x80EED0` stores; two callers keep it, because no derived constructor runs after it: `0x63A1C0` (allocator tag "Routing/LotEdgeFootprint", every lot's edge) and the footprint factory `0x62CD40` (tag "Routing/PolygonFootprint"). Both allocate 0x40 bytes through `0x4E3F90` and pass 1 level. Layout: the base fields up to `+0x37`, the level array at `+0x38`, the level count at `+0x3C`; slot 0 is `0x619EF0` (returns 1), slot `+0x70` is `Footprint_EnsureAllPolygons 0x80E610`. So it is the same shape as `0xFEB5F8` / `0xFEB720` (0x40 bytes, one cached level). The copier's class table in `replay.cpp` listed the 8 derived classes, the box and the child class, but not the middle class itself. Every lot holds a lot-edge footprint, so more than 64 lots were left out (or a refusal met only in a tree leaf) and each build failed as a whole.

**Why the cut cost was 10.8 ms/s [verified from the counters].** The cut runs the replay's begin (`RpCut`) inside `spCutUs`. Of 6.46 s in cuts, 4.81 s were the 60 failed clone builds (`rpEpochUs`, ~80 ms each). The 10 s back-off of 0.29.0 was active (60 builds in 600 s; 0.28.0 had 1,978). Each build refused the same footprints again for every FME and leaf entry that held them: 3.77 M refusals / 60 builds = ~63,000 per build. Without the builds the cut is 0.80 ms (2.75 ms/s at 3.42 cuts/s), against 0.50 ms in `bp-snap-p3` (v47). The difference follows the tile rebuilds: 19,413 Gtiles rebuilt (9.5 per cut) against 7,756 (3.3 per cut), both with 64-cell tiles; bnm and grid are rebuilt at every cut in both runs [inferred: more high-cost polygon writes in this session, not a code change; `spKeyMapFull` was 0].

**Fix (0.29.1)** [offline]:

| Part | Change |
|---|---|
| Class table | `{0x1020AE8, 0x40, cache, not child}` added to the copier's table; the copy forces the cache with slot `+0x70` and copies its level array as for the other cached classes |
| Refused once | a build or rebase batch remembers the live footprints whose copy it refused (`RpCtx::bad`): one refusal per object per build, not one per FME or leaf entry |
| Back-off | the wait after a failed build doubles on the same world: 10, 20, 40, 80, 160 s, reset by a good build or another world |

**Checks [offline]:** selftest: the unknown-class test now puts the odd footprint in three Qs of one lot and asserts one refusal for the build; the game table must hold `0x1020AE8` as 0x40 bytes with a cache. steerro-test REPLAY K1 (game code on the mapped exe, including `0x80E610` on the copies) now builds middle-class footprints too: seeds 1-2 and 2-3 x 3000, 1,536 / 1,572 cuts, 12,246 / 11,953 lot audits, clone == live at every cut, no copy refused, `rpExclLots` 0, 10 / 7 middle-class blocks in the final clones. `node tools/hook-sites.ts --check` (0 not in docs/68), `snap-audit-report.ts --self-check`.

**Expected on the next run [inferred]:** the clone builds once per epoch (one build of ~80-160 ms at load instead of one every 10 s); BP cut cost about 2.75 ms/s plus the replay's own cut work (rebases, SYNC, audits), so G3's 2 ms/s cut gate likely still fails on tile rebuilds alone. Options if it does: rebuild dirty tiles lazily (only at armed P4 cuts, §21.5), or a longer `CutMs`. P3-B's sim cost gate (copies + rebases <= 1 ms/s) is then measured for the first time.

**Effort (hours, Claude with Rodney):** ~1.5 h (static check, fix, tests, docs). Left: rerun `bp-snap-p3b` (10 min) on 0.29.1, then IP.


**IP on 0.29.0 (`ip-snap-p3b`, 2026-10-19 04:56 PHT, queue PASS 11.9 min):** same shape as BP. Clone builds 0 (59 failed, max 150 ms), 0 lot audits, sim cost 1.56 ms/s, G3 image audits 0 mismatches in 34,008 but cut cost 11.98 ms/s (1,742 cuts, 74 skipped for a busy async job). Private pools gate PASS in both worlds (sites in place, `rpLivePool`, `plForeign`, `plOverlap` 0, region 1.3 / 2.7 MB). Reruns of BP and IP on 0.29.1 are queued (chain30, `game-copy/ts3native.asi.snapp3b291`), then snap-p4 on the same build; the night snap-p4 run on 0.29.0 has no clone to plan on.

### 16.9 P3-B rerun on 0.29.1: builds still fail, cause now logged (0.29.2)

> **Changes 2026-10-19:** new subsection. Live rerun of `bp-snap-p3b` on 0.29.1 (log of 2026-10-19 05:45), what the counters rule out, the 0.29.2 build (exact failure reasons, leaf-only and footprint-less FMEs), offline tests. Ledger: docs/51 §92 (I-94-152 to I-94-155). 0.29.2 was not run in game; counters unchanged (v53).

**Live result (BP, 10 min)** [verified, report and native dump]: the class fix of §16.8 works: 0 refused copies, `rpUnknownVt` 0, footprint copies 0.225 ms/s (P3-B sim cost PASS). The clone still never built: 6 failed builds in the window (8 in the session), max 162.6 ms, `rpFaults` 0, and the log line of 0.29.1 named no cause ("class 0x00000000"). G3: 0 mismatches in 39,780 image audits, cut cost 3.93 ms/s over 2,037 cuts. Prebuild 36 lot graphs (82 lots in the table), pools gate PASS.

**Cut cost split** [verified, counter deltas]: 2.36 s in cuts, of which 0.66 s were the 6 failed builds inside the cut (1.10 ms/s); the rest is 1.70 s = 0.83 ms per cut (2.83 ms/s), with 20,173 Gtiles rebuilt (9.9 per cut). So even with no failed build, G3's 2 ms/s gate fails on the tiles alone in this session (§16.8, §21.5 for the options).

**What the counters rule out** [verified]: not a fault in the build (`rpFaults` 0; the build's own exception handler counts it), not a refused footprint copy (`rpCopyFail` 0), not the 1,024-lot or 128 MB caps (82 lots, 22 MB), not the private pools (`rpLivePool` 0, `plFull` 0). The builds ran for about 110 ms each, so they got past the lot shells and the map walk. What is left: an allocation, a shape check (lot with more than 16 Qs, a one-bucket map, tree depth, leaf list length), more than 64 lots left out, or a lot left out from a tree leaf only, which 0.29.1 turned into a failed build.

**Most likely cause [inferred, I-94-152].** An FME whose footprint pointer `+8` is 0. The copier looked the footprint up in its live-to-copy tables with key 0, and those tables use 0 for an empty slot, so the lookup "found" the empty slot and returned no copy, without counting a refused copy or a fault. In the map walk that left the lot out; in a tree leaf only (an FME that no map node holds), it failed the whole build. A leaf-only FME whose footprint copy is refused fails the build the same way (that one would show in `rpCopyFail`, which was 0 here). The fake world and steerro-test K1 never make such FMEs. Whether the live game has them is not known: the 0.29.2 log answers it.

**0.29.2** [offline]:

| Part | Change |
|---|---|
| Failure reason | the build records its first cause (21 codes: fault with the exception code, allocation site, no private map pool, lot table walk, more than 16 Qs, room vectors, one-bucket map, more than 64 lots left out, leaf-only refusal, tree depth, leaf list length, FME on another lot's Q, and for a refused copy: unknown class, level count or cache pointer, level not valid after the forced build, polygon or vertex vector shape, child list, child alone, child not in its parent's list) with the lot id (from the Q), footprint address, class and two values. Log: `snap replay: clone build failed: <cause> (lot ..., footprint ..., class ..., a .., b ..)` for the first 8 failures and whenever the cause changes, plus `first lot left out: <cause> ...` for left-out lots. No new counters. |
| Footprint-less FME | copied as it is (`+8` = 0), no lot left out; the table lookup is never made with key 0 |
| Leaf-only FMEs | before the lots are filled, every FME in the live trees gets its footprint copy (`RpPreTree`), so a refusal met only in a leaf leaves its lot out like one met in the map, instead of failing the build |
| Refused copies | the per-build refused table keeps the reason per footprint, so a repeat reports the same cause |

**Checks [offline]:** selftest: (a) a leaf-only FME on lot 1 whose footprint has an unknown class: the build succeeds with that lot left out, the cause is "unknown footprint class" with lot 1's id and the class; 100 random steps after it, audits equal (on 0.29.1 this build fails); (b) a leaf-only FME without a footprint on lot 2: the clone builds with every lot, the next cut audits every lot equal. steerro-test K1 seeds 1-2 and 2-3 x 3000: as in §16.8 (1,536 / 1,572 cuts, 12,246 / 11,953 audits, no copy refused). `hook-sites.ts --check` (0 not in docs/68), `snap-audit-report.ts --self-check`, `selftest ok`.

**Next:** rerun `bp-snap-p3b` on 0.29.2 (10 min). If the clone builds, P3-B gets its first lot audits; if not, the log names the cause, lot and footprint. Cut cost stays about 2.8 ms/s from tiles until the lazy tile rebuild of §21.5 is built.

**Effort (hours, Claude with Rodney):** ~1.5 h (counter reading, static candidates, diagnostics, two fixes, tests, docs). Left: one 10-min run.

### 16.10 P3-B on 0.29.2: children outside their parent's list, FMEs without a Q (0.29.3)

> **Changes 2026-10-19:** new subsection. The 0.29.2 rerun (log of 2026-10-19 06:09) named both causes. This section verifies them in the exe and describes the 0.29.3 model fix and its offline tests. Ledger: docs/51 §94 (I-94-162 to I-94-166). Built into ts3native 0.30.1 together with H20 (counters v54, §21.8); not run in game.

**Live result (BP, 10 min)** [verified, log]: still no clone (6 failed builds, max 188.5 ms, 0 lot audits); sim cost 0.24 ms/s (PASS), cut cost 3.81 ms/s, pools PASS. Causes logged: 8x `first lot left out: child not in its parent's list` (class `0xFEBF90`), 6x `clone build failed: FME of a rebase leaf on another lot's Q (lot 0, ...)`, 2x `more than 64 lots left out (a 209)`.

**Cause 1, FMEs without a Q [verified disassembly + code].** `0x6376D0` (the hanging-footprint path for a footprint with no lot, lot id 0) creates an FME at `0x637809`, sets its Q `+0xC` to 0 at `0x637830` and puts it in the planner's map. So map M holds FMEs whose Q is 0. The copier looked the Q up in its live-to-clone Q table with key 0. That table uses 0 for an empty slot, so the lookup "found" an empty slot with value 0, and the copy got Q 0. The check meant for "a rebase leaf on another lot's Q" fired and failed the build. This is the same key-0 slip as the footprint-less FME of §16.9; that FME shape is still unproven live.

**Cause 2, child footprints outside their parent's list [verified disassembly; how many objects take each path is inferred].** The 0x28-byte class `0xFEBF90` ("Routing/ExtensionFootprint") is made in two ways:
- by `0x807400` on a parent, which sets `+0xC` = the parent and links the child into the parent's `+0x24` list (`0x8075AB..0x8075B8`);
- alone, by `0x6261F0` from the type factory at `0x62CD1B` (the load path), with `+0xC` = 0.

A loaded child gets its parent later, in its own post-load fix-up `0x806ED0` (slot `+0xA4`, step 2), which sets `+0xC` from an id lookup (`0x628C50`). The parent's list is filled in a separate step: `0x807990` (base slot `+0xA4`, step 1) looks up child ids and links whatever it finds via `0x8073A0`. Nothing makes the two agree: a child's `+0xC` parent need not list that child. All 22 of the child's slots that use `+0xC` forward to the parent without a null check (slot 0 `0x626210`). So the game treats `+0xC` as the owner, and the list is only the set of children that the parent's insert recurses into. The 209 left-out lots of one build show that this is systematic, not rare. A likely source is lots loaded from the save, but that is inferred.

**Fix (0.29.3)** [offline]:

| Part | Change |
|---|---|
| Table keys | the copier's open-address tables never store or look up keys 0 and 1 (empty and erased slots) |
| FME without a Q | copied with Q 0, as live (counted in the `clone built` log line) |
| Child outside its parent's list | copied in a block of its own: flat 0x28 bytes, `+0xC` = the parent's clone copy, which it pins (`+8` + 1, so the GC and the record path never free a parent that a child still forwards to); `+0xC` = 0 stays 0. Freeing the child block unpins, except in whole-clone and whole-batch frees (a per-thread flag, so no write goes into a parent freed first). When a rebase batch replaces a parent, the clone's own-block children are re-pointed to the fresh parent and the pin moves with them, so the old parent block is freed, not leaked. |
| Diagnostics | `RW_NOPARENT` is now only "the `+0xC` parent is itself a child" (a = 1, b = its class); the build log adds the counts of own-block children and Q-less FMEs |

**Checks [offline]:** selftest (c) and (d), in one world:
- a child-class footprint whose `+0xC` parent does not list it, inserted on its own into lot 1;
- a map FME without a Q.

The clone builds with every lot, one own-block child and one Q-less FME, and the map counts are equal. The child copy's `+0xC` is the parent's copy, with the parent pinned. After that, 200 random steps (rebases, GC, re-inserts) and cuts run with audits equal, and memory and `rpFps` are back to 0 at teardown. A first try without the re-pointing leaked a parent block, which this test caught.

Earlier tests still pass: (a)/(b) of §16.9, middle class, unknown class. steerro-test K1 seeds 1-2 and 2-3 x 3000 give the same numbers as §16.8. Also `hook-sites.ts --check` (0 not in docs/68), `snap-audit-report.ts --self-check` and `selftest ok`.

**Not covered:** whether a live parent can be freed while a child that is not in its list still forwards to it. The clone pins its copy, so the clone stays safe either way. Whether the next run finds a further shape: the reason log of §16.9 stays on.

**Cut cost:** unchanged from §16.9 (3.81 ms/s with 6 failed builds; about 2.8 ms/s of it is tile rebuilds).

**Effort (hours, Claude with Rodney):** ~1.5 h (static reads, model fix, pin handling, tests, docs). Left: rerun `bp-snap-p3b` on 0.29.3 (10 min).

### 16.11 P3-B on 0.30.1: the clone builds, but rebuilds every 1.2 s (0.30.2)

> **Changes 2026-10-19:** new subsection. Live run of `bp-snap-p3b` on 0.30.1 (log of 2026-10-19 06:35), the causes of the rebuilds and of the cost, the 0.30.2 fixes and their offline tests. Ledger: docs/51 §95 (I-94-167 to I-94-172). 0.30.2 was not run in game; counters unchanged (v54); new ini key `ReplayAuditLots`.

**Live result (BP, 10 min)** [verified, report + log]:
- **Clone:** built, 82 lots, 74,406 footprint blocks, max 42.3 MB. Each build counts about 5,783 children outside their parent's list and 0 to 38 FMEs without a Q.
- **Audits:** 19,188 lot audits, 0 mismatches (PASS).
- **Rebuilds:** 486 builds in 600 s, max 258 ms; 872 divergences in 949 syncs.
- **Records:** STALE 11,712, LOTS (rebase batches) 919; 21,103 records skipped "Q not in the clone", 16,826 applied to a stale lot.
- **Cost:** cut cost 224 ms/s; P3-B sim cost 55.6 ms/s.

**Where the 134.4 s of cut time went** [verified, counter deltas]:

| Part | Time | ms/s |
|---|---|---|
| 486 clone builds | 92.1 s | 153 |
| lot audits: all 82 lots hashed on the sim every 4th cut, ~97 ms each | 22.8 s | 38 |
| 919 rebase batches, ~20 ms each, each walking the whole live map for the batch's map order | 18.4 s | 31 |
| the rest | ~1.1 s | 2 |

Footprint copies (15.0 s) are mostly inside the builds.

**Cause 1, divergence and rebuild: Q-less FMEs had no record** [verified disassembly, matches the log]:
- **Adds:** a footprint with no lot reaches map M straight from `0x6376D0`. It calls `PathPlanner_AddHangingFootprint 0x636BF0` with lot pointer 0, makes the FME at `0x637809` and inserts it into the map at `0x63787E`.
- **Removes:** they leave through `LotRouting_RemoveObjectFootprints 0x635700` with lot id 0, called from `0x637931`.
- **No record:** neither path runs W1 or W2, so the clone never saw these changes. The map count drifted by 1 to 3 (log: entries 126,755 live 126,756, and so on), the next SYNC called it a divergence and the clone was rebuilt. The Q-less count in the build log grows from 0 to 38 over the run, which fits Sims and objects moving off lots.

**Cause 2, STALE storm: W3 is get-or-create** [verified `0x62F8B5..0x62F901`]:
- **What the function does:** `LotRouting_QuadTreeBuild 0x62F8A0` (lot lo, lot hi, level, create) returns the existing Q of that level. It builds one only when the Q is missing and create is not 0.
- **Why it fired so often:** `0x6376D0` calls it at `0x637713` with create 1 for every footprint add. 0.30.1 treated each call as a rebuilt tree: STALE, lot marked stale, rebase at the next cut.
- **Effect:** 11,712 STALE records, 919 batches and the 16,826 "applied to a stale lot" records come from this.

**Cause 3, "Q not in the clone"** [not explained; the next run will log it]. Inserts and removes on a Q that no clone lot holds. The writer also turns each such record into a footprint refresh at the next cut, which forces a batch, and each batch walks the whole map. One explained part: a Q that the create path of `0x62F8A0` really made is unknown until the rebase. Whether the W3 fix removes most of these is not known. 0.30.2 logs the first 8 such records with the Q, its lot id and whether the clone has that lot.

**Fix (0.30.2)** [offline]:

| Part | Change |
|---|---|
| W3 | the pre-hook reads the live lot table (bucket `lot % count`, chain `+0x190`) and the lot's Q vector (`+0x74`, level base `+0x40`); only a missing Q with create != 0 on a lot in the table is marked stale |
| Q-less records | `0x636BF0` with lot pointer 0 (key from the footprint's id slot: `0x806FE0` = `+0x14/+0x18`, `0x6262B0` = ~ the parent's) and `0x635700` with lot id 0 note the key. At the cut, before any batch (a batch re-chains the map to live order), each noted key's live Q-less nodes go to the consumer in chain order with fresh footprint copies (record type 0, `RP_NOQ`, counted in `rpRec[0]` / `rpApplied[0]`). The consumer swaps its Q-less nodes of that key for them. A footprint whose id slot is neither target resyncs every Q-less node once. Shortcut: equal-key order within a bucket follows `RpMapAdd`, not the game's insert. The SYNC count is exact. |
| Audit cost | `[RouteSnap] ReplayAuditLots` (default 2): lots hashed per audit cut, rotating through the table (0 = all, the old way); the consumer checks the live lot count separately. At 2 lots and every 4th cut, a 10-min BP run still gets ~700 lot audits (gate >= 200). |
| Diagnostics | first 8 "Q not in the clone" records logged (Q, lot id, whether the clone has the lot) |

**Checks [offline]:**
- **selftest (e):** a W3 get of an existing Q, a missing Q without create, a lot not in the table and an out-of-range level each give no STALE; a missing Q with create gives one.
- **selftest (f):** 400 steps mixed with the random writer steps; 206 Q-less adds and 171 removes through the two sites. 368 `RP_NOQ` records, 0 divergences, 0 rebuilds, map counts equal.
- **selftest (g):** 2 lots per audit cut, rotating, 80 audits in 40 cuts, equal.
- **Fake world W3 step:** now models get-or-create (a get, or Q removed then created). The main replay test still sees STALE records, rebases and skips.
- **Other checks:** steerro-test K1 seeds 1-2 and 2-3 x 3000 equal (1,507 / 1,478 cuts); `hook-sites.ts --check` (0 not in docs/68, the two id-slot constants added to the P3-B row); `snap-audit-report.ts --self-check`; `selftest ok`.

**Expected on the next run [inferred]:**
- **Builds:** one at load, plus one per world change.
- **Batches:** STALE and batches only where a level Q is really created or a lot graph is built.
- **Cut cost:** about 0.8 ms per cut plus ~2.4 ms per audit cut, so roughly 3 ms/s at BP's 2.4 cuts/s, still over G3's 2 ms/s. The tiles are ~2.8 ms/s of the old figure; with `ReplayAuditLots=1` and the lazy tile rebuild (§21.5) it would fit.
- **Sim cost:** copies at INS (~0.24 ms/s) plus rebases.
- **Open:** if "Q not in the clone" stays high, the batches stay too (each one a whole-map walk); the new log lines say which Qs.

**Effort (hours, Claude with Rodney):** ~2 h (counter split, static reads of `0x62F8A0` / `0x6376D0` / `0x637900` / `0x635700`, three fixes, tests, docs). Left: one 10-min run.

### 16.12 P3-B on 0.31.6: rebase batches fail the map resync (0.32.1)

> **Changes 2026-10-19:** new subsection. Live run of `bp-snap-p3b` on 0.31.6 (log of 2026-10-19 09:43), the two causes, the 0.32.1 fixes and offline tests. Ledger: docs/51 §109 (I-94-232 to I-94-236). 0.32.1 was not run in game; counters unchanged (v54).

**Live result (BP, 10 min)** [verified, report + log]:
- **Clone:** correct, 0 mismatches in 798 lot audits.
- **Rebuilds:** 114 builds (max 272 ms) and 116 divergences. Of the rebuilds, 112 were requested from `RpMapResync` failing at the end of a rebase batch.
- **Records:** INS 34,145 and REM 34,077; of these, 34,086 were skipped "Q not in the clone". LOTS 1,543.
- **Cost:** sim cost 39.8 ms/s (rebases 34.8), cut cost 71 ms/s.
- **The 0.30.2 diagnostic lines** name one Q, `0x7B404EC0`, with lot id 0 that no clone lot holds; it is both inserted into and removed from.

**Cause 1, the consumer recorded its own replay [verified: code path; the counts match].**
- **The loop:** the consumer replays INS and REM with the game's own `0x665C50` / `0x666750`. Those entries carry P1's W1/W2 stubs, so every applied record came back as a new record on a clone Q.
- **The counts:** 17,072 + 17,037 applied ≈ 34,086 skipped.
- **The cost:** each such record also queued a footprint refresh for its key, so nearly every cut sent a rebase batch (1,543), and each batch walks the whole 126k-node live map.
- **Thread-safety:** the recorder also ran on the consumer thread against sim-owned tables (`g_rpKnownQ`), which was not safe.

**Cause 2, the rebase dropped live map nodes [verified offline; whether BP hit it is inferred].**
- **What the apply did:** `RpApplyBatch` dropped every clone map node on the old lot's Qs and re-added only the batch's nodes, which are those on the lot's current Qs.
- **What it lost:** a node whose FME is still in the live map on a Q the lot no longer holds. That happens when a level Q was replaced, or when a removed lot's Q still has footprints nobody removed.
- **Result:** the clone count fell one short and the resync failed.
- **Offline reproduction:** the selftest world of §16.10 (a child outside its parent's list, inserted on its own) with 200 random steps: `map resync failed (clone 67 entries): live node 67 of 68 has no clone partner (key 0x3997, Q 0, footprint = the child)`, 2 divergences, 1 rebuild.

**Fix (0.32.1)** [offline]:

| Part | Change |
|---|---|
| No self-records | `RpDrain` sets a thread flag around the apply; P1's `SnEnter` returns at once on that thread, so the consumer's own game calls are neither counted nor recorded |
| Rebase apply | an old Q of a rebased lot that the new lot does not hold, and every Q of a removed lot, keeps its map nodes; their FMEs move to the clone's dummy Q (as the clone build treats FMEs on a Q no lot holds). Only Qs the lot still holds have their nodes dropped and re-added from the batch. |
| Diagnostics | the first 8 resync failures are logged with the first node that has no partner (key, live Q, `+0x10`, footprint) or with the counts |

Shortcut: later records on such an orphaned live Q are still skipped as "Q not in the clone". If the game removes footprints from a Q no lot holds, the counts drift again, and the next run's resync line names it.

**Checks [offline]:**
- **selftest (h):** the stand-ins run behind a P1 stub, as the patched entries do in the game, so the consumer's applies reach the recorder. The same seed and steps give identical replay counters with and without the stub: 308 INS, 4,603 REM, 59 batches, 0 divergences. 0.32.0 would add a record per applied one.
- **selftest (c):** now asserts 0 divergences and 0 rebuilds over its 200 steps with rebases (it failed before the rebase fix).
- **steerro-test K1 seeds 1-2 and 2-3 x 3000:** 16,172 / 15,924 lot audits, clone equal to live at every cut, 1,235 / 1,239 rebased lots; no K3/K6 WARNING.
- **Other checks:** `hook-sites.ts --check` (430 addresses, 0 not in docs/68), `snap-audit-report.ts --self-check`, `selftest ok`.

**Expected on the next run [inferred]:**
- **Records:** about half as many INS/REM, and "Q not in the clone" near 0.
- **Batches:** near the STALE and W4 count (119), not 1,543.
- **Rebuilds:** near 1 per load.
- **Sim cost:** footprint copies (~5 ms/s on 0.31.6, two thirds of them for the self-records) plus a few rebases.
- **Cut cost:** tiles and audit hashing.

**Effort (hours, Claude with Rodney):** ~1.5 h (log reading, the stub loop, offline reproduction of the resync failure, fixes, tests, docs). Left: one 10-min run.

### 16.13 P3-B on 0.32.1: lot mismatches, child FMEs without a partner (0.32.4)

> **Changes 2026-10-19:** new subsection. Live run of `bp-snap-p3b` on 0.32.1 (log of 2026-10-19 10:27), the causes, the 0.32.4 fixes and offline tests. Ledger: docs/51 §112 (I-94-240 to I-94-244). 0.32.4 was not run in game; counters unchanged (v54).

**Live result (BP, 10 min)** [verified, report + log]:
- **Fixed by 0.32.1:** "Q not in the clone" 0 (was 34k), 244 rebase batches (was 1,543), sim cost 14.9 ms/s (was 39.8).
- **New:** 5 lot mismatches in 906 lot audits; the clone has fewer tree entries than live (for example 15,956 against 16,032).
- **Still:** 198 builds and 200 divergences.
  - 189 rebuilds come from the map resync after a batch, with equal counts but a live node with no clone partner. Every logged one is a child FME: `+0x10` = `0x600` (the child-insert flag), key = ~ the parent's key, footprint = the child.
  - The SYNC divergences show the clone holding 6 entries more than live.
- **Records:** 23,331 records applied to a stale lot.

**Cause 1, one live footprint, two clone copies [verified offline; whether BP hit it is inferred].**
- **When it happens:** an insert record brings a fresh copy of the footprint. When FMEs in other lots still held the old copy, `RpFpUse` kept the old one and dropped the record's copy, even when the parent's child list had changed since.
- **Effect on the audit:** the replayed insert then put the old children into the Q, not the live ones. That is the audit difference.
- **Effect on the resync:** the live child FMEs had no clone partner. That is the resync failure.
- **Batches had the same flaw:** they paired old and fresh children by list position and asked for a rebuild when the lists differed.
- **Offline reproduction, selftest (i):** a parent is in two lots, is removed from one, gets a new child object with another key, and is inserted again. Once the swap was in, a child copied both inside an old block and again on its own still left two copies whose insert counters drifted apart.

**Cause 2, the 0.32.1 orphaned-Q keep was wrong [verified from the log].**
- **What 0.32.1 did:** it kept map nodes on Qs a rebased lot no longer holds (§16.12).
- **What BP shows:** the SYNC lines (clone 126,828 against live 126,822, the same +6 every time) show the game had removed those nodes.
- **Why selftest (c) failed instead:** the fake world's lot removal and Q replacement removed only its own footprint list, not every FME on the dropped Q.

**Fix (0.32.4)** [offline]:

| Part | Change |
|---|---|
| Rebase apply | back to dropping every clone node on the rebased lot's old Qs |
| One copy per live footprint | when a fresh copy replaces an old one, in an insert whose old copy has a different child list, or in a batch, the old block is retired (`c->old`, with the live footprints it copies in `c->oldLive`). Every clone FME on any copy of a live footprint that the fresh block holds, top level or child (matched by the live child, list node `+12`), moves to the fresh copy (`RpUnify`, one map walk per batch or per such insert). The same happens when a fresh copy names a footprint that a retired block still copies. A retired block is freed when no FME holds it, or with the clone. The resync's clone-to-live table includes retired blocks. |
| Insert with the same children | unchanged: the old copy is reused (no map walk) |
| Fake world | dropping a Q (replaced level Q, removed lot) removes every FME on it through W2 (`RfRemAll`) |

**"Applied to a stale lot" (23,331)** [code reading]:
- **What it is:** these records were applied as usual. The counter only marks records that reached a lot between its STALE record and its rebase batch.
- **Why they are correct:** the batch then replaces the lot with its state at the cut, which already contains them.
- **Why the number is high:** it scales with STALE events times the records per cut interval. I made no change; with fewer rebuilds it should fall.

**Checks [offline]:**
- **selftest (i):** changed child list, then 300 random steps: 0 mismatches, 0 divergences, 0 rebuilds, memory back to 0.
- **selftest (c):** 0 divergences and 0 rebuilds with the fake world's Q drop fixed.
- **selftest (h):** hooked-stub counters equal; 0 divergences.
- **steerro-test K1 seeds 1-2 and 2-3 x 3000:** 17,399 / 16,605 lot audits, clone equal to live at every cut, no K3/K6 WARNING.
- **Other checks:** `hook-sites.ts --check` (446, 0 not in docs/68), `snap-audit-report.ts --self-check`, `selftest ok`.

**Expected on the next run [inferred]:**
- 0 lot mismatches.
- No resync failures on child FMEs.
- The SYNC count matches.
- About one build per load.
- Batches cost one extra map walk each (already the case for the resync).

**Effort (hours, Claude with Rodney):** ~2 h. Left: one 10-min run.

### 16.14 P3-B on 0.32.4: stale shared footprint copies, clone memory (0.32.8)

> **Changes 2026-10-19:** new subsection. Live run of `bp-snap-p3b` on 0.32.4 (log of 2026-10-19 10:57), the likely cause of the remaining mismatches, the memory growth, the 0.32.8 changes and their offline tests. Ledger: docs/51 §115 (I-94-260 to I-94-264). 0.32.8 was not run in game; counters unchanged (v54).

**Live result (BP, 10 min)** [verified, report + log]:
- **Better:** sim cost 6.95 ms/s, builds 99, LOTS 121, stale-lot applies 7,121.
- **Mismatches:** 6 lot mismatches in 620 audits. Every one has the clone tree holding fewer entries than live (for example 11,196 against 11,280), with equal map counts.
- **Resync failures:** 97 rebuilds from the batch resync. The logged nodes are child FMEs (`+0x10` `0x600`) whose live footprint no clone FME names.
- **Memory:** clone 126.1 MB (cap 128), private pool region 59.7 MB.

**Cause of the mismatches [inferred; selftest (j) reproduces the shape].**
- **Fewer tree entries with equal map counts** means the clone inserted the same FMEs into fewer cells: its copy of a footprint had smaller or stale bounds.
- **Where the stale copy comes from:** `RpFpUse` reuses the clone's existing copy when other lots' FMEs still hold it and the child list is the same. Before 0.32.1, the consumer's own records triggered a refresh of such copies at nearly every cut (§16.12). Since then nothing refreshed them, so a footprint that changed between its remove and its re-insert (moved, re-shaped, its type bytes or counters set) was re-inserted with its old state.
- **The resync failures on children** fit the same picture: an old parent copy keeps old children while the live parent's children have moved on. This one is not proven.

**Cause of the memory [inferred].** Each BP clone is about 40 MB. 0.30.x had at most two alive (41 MB peak). With rebuilds asked while the previous EPOCH still sat unapplied in the ring, up to three were alive (126 MB). Retired blocks (§16.13) are freed once no FME holds them. The 20,000-step test below shows no growth from them.

**0.32.8** [offline]:

| Part | Change |
|---|---|
| Refresh in place | when the existing copy is reused for an insert record, it takes the record's state (`RpFpRefreshIn`): every field except its reference count, child list head, level array pointer and (child class) parent pointer. The polygon vectors of each level are swapped with the record copy's, so freeing the record copy frees the old arrays. Same for each child (matched by live object). Used when class, live children and level counts match; otherwise the retire + unify path of §16.13. |
| One pending epoch | a rebuild waits while the last EPOCH record is still unapplied in the ring |
| Mismatch detail | an audit mismatch logs the first Q (level index) whose tree entry count differs, live against clone |
| Resync detail | a resync failure logs the live footprint's class, whether it is a child, and which clone copy names it (top level, own block, in a parent's block, retired, none) |

**Checks [offline]:**
- **selftest (j):** a footprint held by two lots changes `+0x34` between its remove from one lot and its re-insert. 0 mismatches; with the refresh disabled the same test gives 8 mismatches.
- **selftest (k):** 20,000 random steps with a child list change every 400. The clone memory goes from 67 KB after the warm-up to a 100 KB peak (flat), with audits equal.
- **Earlier tests:** (c), (h), (i) still pass.
- **steerro-test K1 seeds 1-2 and 2-3 x 3000 on the merged build (0.32.7 crash H + this):** 17,419 / 16,625 lot audits, clone equal to live at every cut, no K3/K6 WARNING.
- **Other checks:** `hook-sites.ts --check` (446, 0 not in docs/68), `snap-audit-report.ts --self-check`, `selftest ok`.

**Not covered:** the threaded consumer lag behind the one-pending-epoch rule (tests drain synchronously). If mismatches remain, the new lines name the Q and the footprint.

**Effort (hours, Claude with Rodney):** ~1.5 h. Left: one 10-min run.

### 18.7 Door replay key and capture checks (2026-10-18)

> **Changes 2026-10-18:** new subsection of §18 (P4 part A; §18.1 to §18.6 come with the P4 part A commit `4879cba`). Static only: capstone over `game-copy/bin/TS3W.exe` (Steam 1.67) and a read of `p4.cpp` at `4879cba`. No game run, no code change. Answers §18.5 risk 1 (I-94-103) and checks I-94-100 to I-94-102. Ledger: docs/51 §78 (I-94-140 to I-94-147).

**The 9 values at `0x64F4D3`** [verified static: `Portal_LockState 0x64F2C0` builds them, `World_FirePortalLockedQuery 0x791C00` reads them]. `0x64F2C0` is `thiscall(portal)(lotState, direction)` (docs/92 §3.2). It asks only on a miss of its per-search answer cache. Arguments are numbered in cdecl order (arg 1 = last push).

| Arg | Pushed from | What it is | How `0x791C00` reads it | Same on a second run of the same route? | Match on |
|---|---|---|---|---|---|
| 1, 2 | `edi`, `ebx` = component `+0x08/+0x0C`; the component comes from `Object_GetComponent 0x935770` with mask `[0x11ECF08]` on the portal owner, found by `ObjectService_FindById 0x939560` | **lot id** (u64) of the lot the portal object is on; the same value is the key of `LotTable_GetIfPresent 0x62FB60` | 8 bytes from the argument's address (`0x4F5E60`, type `0xC`) | yes: an object id is the hash key for the object's lifetime (docs/45). The clone run reads it through the same live object service | full dwords |
| 3, 4 | `[lotState+0x40]` `+0x08/+0x0C` | **Sim (router) id** (u64): the agent record's object id | 8 bytes (`0x4F5E60`) | yes: the same Sim | full dwords |
| 5, 6 | `portal+0x08/+0x0C` | **portal owner object id** (u64), e.g. the door | 8 bytes (`0x4F5E60`) | yes, while the door exists | full dwords |
| 7 | `ebp` = `0x6240C0(word)`: the word minus `0x10`, or 0 when the word is `0x10` or less | **room index**: `portal+0x4A` when `direction` ≠ 0, else `portal+0x48` | low 16 bits (`0x4F5C60`, type 7) | yes, unless the lot's rooms were rebuilt in between (then the paths differ anyway) | low 16 bits (the high 16 are always 0, `movzx`) |
| 8 | `eax` = `0x6240C0(word)` of the other word | **room index** of the other end. Args 7 and 8 swap with `direction`, so their order is the direction | low 16 bits (`0x4F5C60`) | as arg 7 | low 16 bits |
| 9 | `ecx` after `sete cl` (the native lock state == 1) | **initialLocked** (bool): the native answer before the script is asked | **low byte only** (`mov cl, [esp+0x13C]` at `0x791E10`) | low byte: yes, when cost, AGS, forbidden list and route options are the same. **Bits 8-31: no** (below) | **low byte only** |

None of the 9 is a pointer, so the I-94-103 worry (a pointer into routing data that differs in the copy) does not apply and the key needs no clone id table [verified static].

**The trap in arg 9** [leftover verified static; the effect on the key inferred]. Only `cl` is set before the push; the upper 24 bits of `ecx` are whatever the register held:

- `direction` ≠ 0: `ecx` is the zero-extended word `portal+0x48`, so bits 8-15 are that word's high byte. Stable.
- `direction` = 0: nothing writes `ecx` between `LotTable_GetIfPresent 0x62FB60` (`0x64F459`) and the push (`0x6240C0` uses `ax` only). So `ecx` is what `0x62FB60` → `0x62EAB0` (lot table window) left: on a window hit the table's current slot index (`[table+0x50]`), on a miss whatever the destructor and heap free (`0x62B930`, `0x4E3F70` → `0x4E5920`) left. The clone run uses the clone's lot table (`[lotState+0x44]`), whose window state is not the live one, so the same question can carry different upper bits in the live and the clone runs.

`P4DoorEnter` (p4.cpp at `4879cba`) matches with `memcmp` over all 36 bytes. A difference in those dead bits turns a correct replay into `door-miss`, which aborts the shadow and reads like a path difference. The window index is usually below 256, which hides the bug: one run can pass and a later one fail.

**Recommended replay key:** args 1-6 as full dwords (lot id, Sim id, portal id), args 7 and 8 masked to `0xFFFF` and kept in order (the order is the direction), arg 9 masked to `0xFF`. Mask at record time and at lookup. Keep "first unused entry with an equal key" (§18.1), so repeated asks with one key get the live answers in the live order. Print the masked key in the `door-miss` log line. Nothing else belongs in the key: the answer comes from the managed handlers, and the replay supplies their live answers. Selftest: record an ask with garbage in bits 8-31 of arg 9 and replay it with other garbage; it must hit.

**Capture checks (I-94-100 to I-94-102).**

| Row | What was read | Result |
|---|---|---|
| I-94-100 options copy | ctors `0x81CB60` / `0x81CC40`, dtor `0x81CBE0`, assignment `0x81D090`; scan of `0x81C800..0x81D460` for non-stack displacements `+0x80..+0x9B` (none) | **Refuted.** The object is **0x80 bytes** (`+0x00..+0x7C`) and owns **five** heap vectors, not four: `+0x08` (a sorted u64 set: begin/end/capacity `+0x08..+0x10`, allocator `+0x14`, compare byte `+0x18`; filled by `0x81D010` in the assignment, freed by the dtor; the id set of I-98-17) plus `+0x38`, `+0x48`, `+0x58`, `+0x68`. P4 copies 0x9C bytes and deep-copies four, so the private copy's `+0x08` points at the live route's buffer, and the clone job's `RoutingJob_ctor 0x819D50` → `0x81D440` → `0x81D090` reads it on the worker. If the sim thread changes that set meanwhile, the read can hit freed memory. Fix: add `0x08` to `kVec` (same 8-byte elements and layout). The 0x9C size is a harmless over-read of `route+0x1D8..+0x1F3`, which no options code reads |
| I-94-101 start/goal records | vector relocate `0x651350` (from `0x7564D0`), both goal pushes in `0x75C2D0` (`0x75CD9B`, `0x75D0F7`), field reads in that function | **Supported.** Records copy member by member with no AddRef and no deep copy: 16-byte vectors `+0x00`/`+0x10`, float `+0x20`, dwords `+0x24..+0x30`; `+0x34..+0x3F` is never copied (padding). `+0x24` is read as a 16-bit value (`0x75CAD5`) and compared signed (`0x75C6D5`), `+0x28` is the slot hash, `+0x2C` the tag, `+0x30` a small integer. Copy semantics verified; "no raw pointer in `+0x24..+0x30`" inferred from how the fields are read |
| I-94-102 out-list head words | `Route_PlanLocked 0x82C6E0`, `RoutingJob_Execute 0x81B2A0`, route list resets `0x759510`, `0x756840` | **Wording refuted, conclusion holds.** `Route_PlanLocked` reads only `head+0` (`0x82C7BB`), but `RoutingJob_Execute` reads `head+0x08` at `0x81B318` and `0x81C139` and passes it as the name argument of the allocator `0x4E3F90` for every 12-byte node it appends (the same argument slot gets the string `Routing/RoutingPathImp` at `0x81B2B7`). So `route+0xE8` is the list's allocator member and the private head must carry the live value, which P4 does (`head[2] = outTail[0]`). `route+0xEC` is the route's refcounted current path (released at `0x756855`, `0x759534`), not a list field; neither function reads `head+0x0C`, so P4's copy without an AddRef is fine. Deeper closure not scanned |

**Effort (hours, Claude with Rodney):** masked door key, its selftest case and the log line ~0.5; `+0x08` in `kVec` with a `TestP4` check that all five private vectors are private ~0.5.

## 21. P4 part B status: the replay clone as P4's clone provider (0.29.0, counters v51)

> **Changes 2026-10-18:** new section. Build only; the game was not run. Code: `native/ts3native/p4clone.cpp` (new), `replay.cpp`, `p4.cpp`, `snap.cpp`, `rtsites.cpp`, `ts3native.cpp`, `selftest.cpp`, `steerro-test.cpp`, `tools/harness/queue.ts`, `tools/harness/queues/snap-p4.json`. P4 part A (§18) is merged on P3-B (§16): ts3native **0.29.0**, counters v49 (P3-B's real fields replace part A's placeholder), v50 unchanged at `0x2968`, v51 new. Ledger: docs/51 §83 (I-94-130 to I-94-139). **Private pools (§16.6) are not in this build**: a separate agent builds them (`pools.cpp`, counters v53); this build must not run in game before that merge (§21.6 risk 1).

### 21.1 What is built [verified offline]

| Part | What it does | Counters |
|---|---|---|
| P3-B fixes from `bp-snap-p3b` | every clone build failed on footprint vtable `0xFEBF90` (1,978 builds, up to 10.5 ms each): it is a 0x28-byte **child** sub-footprint (`0x807400`, pool `0x1165B80`, `+0xC` the parent, no child list; I-94-130); now copied flat inside the parent's block with `+0xC` re-pointed, never alone; the lot hash reads `+0x34` only for classes that long. An unknown class leaves its lots out of the clone (SYNC, audit and map order skip them; a refused insert copy on a cloned lot rebuilds before that cut's SYNC/audit) instead of failing the build. A failed build backs off 10 s on the same world (0.28.0 compared against a world it never stored, so it rebuilt at every cut). High-cost tiles back to 64 cells (§21.5) | v49 `rpExclLots`, `rpUnkClsVt[4]`, `rpUnkClsN[4]` |
| Door key, options (§18.7) | replay key = args 1-6 whole, 7-8 `& 0xFFFF`, 9 `& 0xFF`, masked at record and lookup, masked key in the miss log; the options copy is 0x80 bytes with the fifth vector `+0x08` deep-copied | (v50) |
| Provider `cut` (sim, armed async START) | refused while an async job runs (the lock must be free); takes `+0x918`; §8.5 steps 2-4 with the game's own writers so P1's leaves record them: `ApplyPendingUpdates 0x82C420` when `P+0x10E`, `FlushDeferred 0x666A40` on each lot Q with `+0x4C`, first use (`RoomGraph_FirstUse 0x63D2F0`) of unbuilt lots `LotTable_Contains` accepts; a forced P3 cut (images + the replay cut, which publishes the ring position); then a snapshot: world bytes (0xA00, I-94-135), P bytes (0x110), the A\* stamp word, the active lot id, the live high-cost map headers and the blockedNodeMap end value, a deep copy of P's footprint grid `+0xDC` when P3's grid image changed (I-94-131), copies of every lock-key set reachable from P's map when a lock-key IC ran or the epoch moved. The consumer is held at the published position (`g_rpHoldAt`, 3 s) | `snPcCuts`, `snPcCutUs`, `snPcCutMaxUs`, `snPcPending`, `snPcFlushed`, `snPcFirstUse`, `snPcRefused_0/1` |
| Provider `acquire` (worker) | waits up to 50 ms until the consumer reached the position, then takes the clone exclusively (`g_rpUse`; the consumer drains under it); refuses `epoch` for an older cut, a passed position, a moved epoch or **a moved active lot (I-94-87: refused, not copied)**, `mat` on a timeout or a failed copy. Working copy: the world bytes with a private unlocked `+0x918` (I-94-136), `+0x95C` = the clone's P with the cut's P bytes over everything the clone does not own (map `+0x24`, lot table `+0x48..+0x67`), P's grid → the private copy, `P+0xBC` and every clone Q's `+0x28` → a private cAStarSearch object (`0x61BF60` on a 0x9C90 block; I-94-134), R (`+0x54`) from the P3 R image, the high-cost maps (`G+0x7C0`) from the P3 tiles (only changed tiles copied), blockedNodeMap rebuilt from the P3 image (`key % count`, I-94-138), every clone footprint's `fp+0x20` → the private lock-key set of its live set (our copies carry their origin). A new A\* object starts the per-copy stamp at the cut's live stamp (`fresh`) | `snPcAcquired`, `snPcMatUs`, `snPcOddQ`, `snPcRefused_2..6` |
| Provider `release` (worker) | the lots the clone run wrote are forced into the next cut's rebase (every lot on `-1` or a fault); `DISCARD` also rebuilds the clone and drops the A\* object, `WRAP` drops it (fresh stamps next time); hold and clone lock released | `snPcDirtyLots`, `snPcDiscard` |
| Rooms | each cloned lot's room records `+0x90` (0x44 bytes) with their `+0x24` and `+0x34` vectors are copied at the clone build and every rebase (flat; I-94-133) | |
| `Los` refusal (§17.9) | async START refuses a route whose option word has `ForcePhysicsBasedRaycast` (`0x2000000`, route `+0x158+0x28`, as `RoutingOptions_Test 0x81C880` at `0x75AB9C`); those plans stay on the sim thread | `arLosRefused`, refusal name `Los` |
| N15 (§17.9) | D5 family 8 "display level": count-only detours on `Lot_SetDisplayLevel 0xAC0570`, `Lot_RoofUp 0xAC2190`, `0xAC5C90`; counted only when the plan ran `0x6583E0` (reader bit set in the `[RouteGate]` #1 stub); a write in the window = M5 (`nr` bit 128); a writer call from a clone run is the tripwire | `snNrBitDl`, `snDlOnClone` |
| Pools hook | `p4.cpp` calls `g_p4PoolsEnterJob()` / `g_p4PoolsLeaveJob()` around each clone run when set (NULL here) | |

### 21.2 Private and live in a clone run

| Data | In the working copy | Evidence |
|---|---|---|
| Lot planner P: map, lot table, lot graphs, Qs, trees, FMEs, footprints with polygon caches | the replay clone (§16) | audited (P3-B) |
| Room records, grid, A\* object, lock-key sets, R, high-cost maps, blockedNodeMap, `+0x918` | private copies (§21.1) | offline only |
| G cells, passability maps, body table, lot-edge data, `+0x964` | **live**: load-time state, rebuilt only by a G build (I-94-137) | inferred (corrected 2026-10-19, §13.3 K6: `+0x960` is the world planner W, not a water planner, and it is not load-time state: it points at the live P, R and G and holds the world A\* container and per-plan caches, so a clone run through it reads live R/G/P and writes live W, I-94-220 [verified]; the G trees cannot be byte-copied, I-94-221) |
| World planner `+0x960` (W') and G's water-link trees `+0x30` / `+0x4C` | private since 0.32.0 (§21.13): W' on the clone's P and the copy's R / G, own container and caches, group hash copied at the cut; the trees re-made under the copy's anchors | offline (selftest, steerro K6 with guarded live pages) |
| Tree, map node, A\*, goal and cell pools | **live** (the game's unlocked pools): the separate pools build makes them private | §16.6 |
| Non-routing roots (world manager, object service, physics, terrain) | live, guarded by D1-D5 (§17) | §17 |

### 21.3 Checks [offline]

- `build.cmd` selftest: `TestSnapReplay` child class (copied in its parent's block, `+0xC` re-pointed, 300 steps 0 mismatches) and left-out lot (unknown class: lot out, per-vtable count, 300 steps 0 mismatches and no divergence); **P4 part B end to end** in `TestP4`: replay-fake.h's world, its replay clone registered as the provider, a fake planner that reads only the routing world it is handed (P's lot table and every lot's trees via the audit hash, the lock-key sets through P's map, one world byte as the status): **M0** on an unchanged world and again after 40 recorded writes, **M1** for an unrecorded tree insert after the cut (only the inner node's y differs), **M3** for a world byte written after the cut (the copy has the cut's), lock-key sets private, the copy's `+0x918` unlocked, an older cut refused `epoch`; door key with register junk in args 7-9; options `+0x08` private; N15: M5 with `nr` 128 when the plan ran the vertical ray, M1 without; the three writer stubs on dummy prologues (counted, tripwire from a clone run); `Los` refusal. `shadow-compare-report.ts` on the selftest records gives the same classes.
- `steerro-test` seeds 1 and 2 x 3000: ok (REPLAY 1,479 / 1,537 cuts, 0 mismatches); new line "P4 part B: pending / flush callees, 3 display level writer prologues and the Los option test match".
- `node tools/hook-sites.ts --check`: 0 missing (docs/68 row for P4 part B); `node tools/check-docs-code.ts`; `node --check tools/probe/agent.js`; `shadow-compare-report.ts --self-check`.

### 21.4 Run

asi parked at `game-copy/ts3native.asi.snapp4` (sha256 `dd2477dce5f69d20148c28ffae79921b6fa7339e5eab8148f0872c412bd6eb60`, built at `c609218`). **Not before the private pools build is merged and the asi rebuilt with it.** Then: `node tools/harness/queue.ts tools/harness/queues/snap-p4.json` (jobs `bp-snap-p4`, `ip-snap-p4`: env-on async + `[RouteSnap] Enabled=1 Lots=replay Prebuild=1 Mode=1 ShadowEvery=1 Kinds=15`, 10 min each, `minCounters` 51, daytime OK: shadow only). `queue.ts` now copies `Bin/ts3native-shadow.jsonl` per job (`row.shadowLog`). After: `node tools/harness/shadow-compare-report.ts <row.shadowLog>` and `node tools/harness/snap-audit-report.ts <row.nativeDump> --log <row.nativeLog>`. First-run pass: no crash, `snShadowFault` 0, tripwires 0 (`snCloneManaged`, `snCloneEvent`, live-lock aborts, `snDeadStamp`, `snDlOnClone`), `rpMis` 0, `snPcAcquired` > 0; M2/M3 are findings to triage (G4 needs 0 over 10k compares per world).

### 21.5 Cut cost

The P3-B BP run spent 3.37 s in cuts over 10 min (5.5 ms/s): 1.67 s were the failing clone builds, the rest 0.86 ms per cut against 0.50 in `bp-snap-p3`, with 57,892 32-cell tiles rebuilt against 7,756 64-cell ones (I-94-139). Expected with this build [inferred]: BP world cuts back to ~1.9 ms/s; each armed P4 START adds a forced cut plus the snapshot (world 2.5 KB, P, headers: µs; grid and lock-key copies only when changed), so at `ShadowEvery=1` the cut count follows the async START rate instead of `CutMs`. If G3's 2 ms/s is exceeded, raise `ShadowEvery` or rebuild dirty tiles lazily at armed cuts only.

### 21.6 Risks

1. **No private pools in this build** (§16.6): the replay consumer and a clone run pop and push the game's unlocked tree, map and A\* pools. Do not run `snap-p4` (or `snap-p3b`) with it; merge the pools build first and fill the `g_p4PoolsEnterJob/LeaveJob` hook.
2. **Live G and water planner** (I-94-137): a G build inside a clone window would free what the copy points at (caught as a fault: P4 off).
3. **Shared footprint state in the copy**: a clone run that writes footprints (lazy polygon rebuild, D4) writes the clone's copies; release rebases those lots only when the writer leaves named them (`snPcDirtyLots`).
4. **Inferred layouts**: grid record size (I-94-131), room `+0x34` (I-94-133), world size (I-94-135), Q `+0x28` (I-94-134, counter `snPcOddQ`). A wrong one shows as M2 noise or a fault, not silent success.
5. **Consumer hold**: the consumer stops at the armed cut for up to 3 s; a long job lets the ring fill (65,536 records), which rebuilds the clone (`rpDrop`).

### 21.7 Effort (hours, Claude with Rodney)

| Work | Hours |
|---|---|
| Merge P4 part A on P3-B (0.29.0, v49/v50) | ~0.5 |
| P3-B live fixes (class `0xFEBF90`, left-out lots, back-off, tiles) | ~1.5 |
| Private pools (built here, then handed to the separate build: removed) | ~1.5 |
| Provider (cut, acquire, release, working copy parts, rooms), selftest end to end | ~3 |
| §18.7 door key and options, §17.9 `Los` and N15, docs, queue | ~1.5 |
| Left for G4: pools merge and rebuild, F-7 tie set, K3/K4/K5 on the game image, the two shadow runs and fix rounds | ~6-10 |

### 21.8 P4 portal references H20 (0.30.0, counters v54)

> **Changes 2026-10-19:** new subsection. Build and offline checks only; the game was not run. Code: `p4.cpp`, `replay.cpp`, `p4clone.cpp`, `ts3native.cpp`, `selftest.cpp`, `steerro-test.cpp`, `replay-fake.h`. Source of the items: docs/109 §8.9 (probe pass 3, H20 in docs/101 §2.3). Ledger: docs/51 §93 (I-94-156 to I-94-161).

**Layout checks on the Steam 1.67 exe** (capstone 5, and `steerro-test` asserts on the mapped image; all **[verified]** unless marked):

- Portal vtable `0xFED048`: slot 0 `0x64E8E0` (plain `add [ecx+0x70],1`, returns the new count), slot `+4` `0x64E8F0` (count <= 1: calls slot `+8` with 1 and returns 0, else a plain decrement), slot `+8` `0x64F1A0` (deleting destructor). No `E8`/`E9` in `.text` targets either function and the two vtable slots are their only data references, so the slot swap reaches every AddRef and Release made through a call. The vtable address is stored only by the two constructors (`0x64EEF9`, `0x64EF8F`) and the destructor (`0x64F1A5`). Inline writes of `+0x70` elsewhere were not searched **[inferred: none, I-94-157]**.
- Room record (0x44 bytes; copy `0x6223C0`, destroy `0x621D20`): `+0` a byte, then four 16-byte vectors: `+4` and `+0x14` of 4-byte counted pointers (the copy AddRefs each element through `0x9EC420`, which calls slot 0; the destroy releases each through `0x5BF1E0`, which calls slot `+4`, then EA-frees the buffer), `+0x24` of 2-byte and `+0x34` of 16-byte elements (copied by `0x89D600`).
- Lot graph (lot node `+0x10`): the portal list `+0x44` and the pending adds `+0x54` hold 4-byte counted portal pointers; the **pending removes `+0x64` hold 8-byte portal ids**, not pointers (`0x639A80` walks them with `sar 3` and passes each id to `0x635EE0`). This closes the open `+0x64` side of I-109-37: there is no reference to own there, only the emptiness check (I-94-158).
- `LotRouting_AddPortal 0x6379E0` pushes into `+0x54` only when `P+0xC8` is non-zero (`cmp dword [edi+0xC8],0` at `0x637BAF`), else into `+0x44`.
- `LotRouting_AddPortalVariation 0x637C30` pushes into a vector at `+0x5C` of the object it found (`0x637E85`, call `0x62A830`) **[inferred: that object is the portal, whose destructor frees `+0x5C`; I-94-161]**.

**What is built:**

| Item | What | Counters (v54) |
|---|---|---|
| P4-H20a | `ApplyP4` (`[RouteSnap] Mode=1`) calls `P4PortalRefs`: design SH's `InstallPortalRefX` puts the interlocked `PortalAddRefX`/`PortalReleaseX` in vtable `0xFED048` (or behind P1b's counting thunks), sets `slRefSwap` and turns the clone's references on. Slots holding anything else skip P4 (the log line names H20a). For the whole session, as SH | `slRefSwap` (existing) |
| P4-H20b | `RpLotShell` also copies each room record's `+4` and `+0x14` vectors (the clone reads no live room buffer), and with the pair installed takes one reference per non-null element of `+0x44`, `+0x54` and every room's `+4`/`+0x14` through the element's own vtable (as `0x9EC420` does). The pointers are kept per lot copy (`RpLot.prefs`) and released through slot `+4` in `RpLotFree` (rebase, lot removal, left-out lot, clone free, dropped batch) on whichever thread frees the copy. A sim-side Release (`RemovePortals`, a lot rebuild) then cannot delete a portal the clone holds: docs/88 design G's "park a reference" rule applied to portals. A copy whose portal vectors are not all private takes none (a live vector is never ours to count) | `rpPortalRefs` (gauge) |
| P4-H20c | At the armed cut (`PcPrepare`, after the pending-update apply, the flushes and first use) every live lot is checked: `+0x54` or `+0x64` not empty refuses the cut (no version: the shadow is `nover`). At acquire every clone lot is checked again (what the run reads): not empty refuses with `mat`. Refused, not rebased: a rebase would copy the same non-empty live vectors. D4 (§17.4) changes: a lazy `LotGraph_Build` (gate site 3) or `LotTable_Insert` (`PV_LAZY0`) in a clone run now raises our exception `0xE0503401` **before** the call; `P4Guarded` catches it, the record says `lazy`, the clone is discarded (`P4REL_DISCARD`: rebuilt at the next cut, A\* object dropped) and P4 stays on (not a fault) | `snPcPortalPend[0]` (cut), `[1]` (acquire); `snCloneLazy`, `snAbort` `lazy` |
| P4-H20d | D5 family 9 "portal ICs": the sum of `[RouteSnap]` IC slot counts 4-14 (`AddPortal`, `AddPortalLocationVariation`, the five `Add*Portals`, `RemovePortals`, `SetPortalCost`, `SetPortalAgeGenderFlags`, `SetPortalLockStatus`), always counted (no reader stub: every lot search reads portals). A change in the window sets `nr` bit 256 (M5). No new hook: the IC shims exist since P1 | `snNrBitPortal` |

**Checks [offline]:**

- `selftest`: H20b on the fake world with fake portals (interlocked pair, a deleting slot that only counts): each lot copy holds exactly 9 references; after 600 writes with cuts (rebases, lot adds and removals) raced by a second thread doing AddRef/Release pairs (1.2-1.5 M pairs over seeds 21 and 22), every portal's count equals the live holds plus the clone's; 0 deletes; all released at the teardown (`rpPortalRefs` 0). P4 part B: a live lot with a pending add refuses the cut (`nover`, `snPcPortalPend[0]`), a clone lot with a pending remove refuses the acquire (`mat`, `[1]`). P4 part A: the lazy stop from gate site 3 and from `PV_LAZY0` (record `lazy`, the code after the call not reached, clone discarded, `snShadowFault` unchanged, P4 still on); `SetPortalCost` in the window gives M5 with `nr` 256.
- `steerro-test` seeds 1 and 2 x 3000: ok. New lines: the layout checks above on the mapped image and `P4PortalRefs` installing the pair; REPLAY H20b with portal objects of the game's vtable `0xFED048` (interlocked pair) in every lot and room, ~12.3 M raced pairs per seed, counts exact, all released.
- `node tools/hook-sites.ts --check` (421 addresses, 0 missing; no new hook site), `snap-audit-report.ts --self-check`, `shadow-compare-report.ts --self-check`, `node tools/check-docs-code.ts`.

**Risks:**

1. The portal's variation vector `+0x5C`, cost `+0x2C` and flags `+0x78/+0x7C` stay live. H20d makes a write in the window M5, but `AddPortalLocationVariation` can grow `+0x5C` (EA free of the old buffer) while a clone run reads it: a use after free on the worker, caught as a fault (P4 off for the session). If shadow runs show `snNrBitPortal` together with faults, put the D2 handshake on that IC slot, or copy portals as plain records (docs/92 §1).
2. The lazy stop unwinds the game's frames with SEH. Locals that hold references (a room copy, a local portal vector) may leak a portal count (never freed, no crash), and a `catch (...)` built with `/EHa` in those frames would swallow the stop [inferred: not looked for]. Expected 0 stops (I-94-97, I-94-159).
3. Interlocked counts cover calls through the vtable only; an inline `+0x70` write outside the constructors would race (I-94-157).
4. While P4 is armed each lot copy pays 9-30 interlocked AddRefs at the copy and the same Releases at the free (a few lots per cut); not measured (I-94-160).

**Effort (hours, Claude with Rodney):** layouts ~0.5, H20a-d code ~1.5, tests (fake portals, race, cut and acquire refusals, lazy stop, D5 bit, steerro on the image) ~1, docs ~0.5: ~3.5 h. No game run of its own: it rides on the `snap-p4` shadow jobs (§21.4) with this asi (`ts3native.asi` sha256 `e275dbba916902ceadba9f5a37ce8be1c67988394ec09d021b45b437e4ee94cb`; `snap-p4.json` now needs `minCounters` 54). Pass for H20 in those runs: `snPcPortalPend` 0/0, `snShadowFault` 0, `rpPortalRefs` back near 0 after the clone is dropped, `lazy` records without faults.

#### 21.8.1 Follow-up: the three open H20 risks settled (2026-10-19, static)

> Static reads only (capstone 5 linear sweep of the whole `.text` of the Steam 1.67 `TS3W.exe`, 4.14 M instructions, independent of `functions.csv`; direct-call graph from that sweep; `tools/managed-callgraph.ts callers`; our source). No game run, no code change. Ledger: docs/51 §99 (I-94-177 to I-94-182). Closes I-94-157 and I-94-159, narrows I-94-161.

**Risk 3 of §21.8 (inline `+0x70` writes): none on portals. No fix [verified].**

- The portal vtable `0xFED048` is 4 slots: AddRef `0x64E8E0`, Release `0x64E8F0`, deleting destructor `0x64F1A0`, and a type test `0x64E8B0` (compares two 32-bit type ids). The vtable address appears in code only at the two constructors (`0x64EEF7`, `0x64EF8D`) and the destructor (`0x64F1A3`), and the constructors are called once each: `0x62CA3F` (in `0x62C920`, from `0x6236D0`) and `0x637B46` (in `LotRouting_AddPortal 0x6379E0`). No inlined constructor and no by-value portal copy that stores the vtable exist; every holder found keeps pointers [verified for the vtable stores; "no memcpy copy of a whole portal" inferred from the holders].
- Both construction sites take the first reference **through the vtable** (`mov edx,[esi]; mov eax,[edx]; call eax` at `0x62CA4A`, and the same at `0x637B59`), right after `new`, where the type is known. The compiler did not devirtualise even there, so it never inlines portal AddRef/Release anywhere.
- All 809 stores with a `[reg+0x70]` destination in the sweep (not `esp`/`ebp`): 35 are integer read-modify-writes (`add`, or `mov` after a load of the same `[reg+0x70]`). Apart from `0x64E8E0` and the Release store `0x64E907`, they are other classes: 64-bit accumulators (`add`/`adc` pairs at `0x4CD98F`, `0x4CDDC1`...), byte-stream and buffer cursors (`0x9DAFF8`-`0x9DB551`, `0x7308C4`, `0xE22B8B`, `0xE3B704`), counters in `0x593600`, `0x5FDEF0`, `0x6DD220`/`0x6DD6D0`, `0xF3A360`, none of them in the routing ranges and none called from portal code. In the routing ranges (`0x620000`-`0x660000`, `0x740000`-`0x770000`, `0x820000`-`0x840000`) the `+0x70` stores are the two constructors (init 0), AddRef, Release and objects of other layouts (`0x62AAC7` a vector name pointer, `0x62E8D6` and `0x635DF8` lot table / hash fields, byte flags at `0x642xxx`-`0x646xxx`, floats).
- So the only writers of a live portal's count are the constructors (before the portal is published) and slots 0/`+4`. H20a's interlocked pair covers every write after construction. Nothing for P4.

**Risk 1 of §21.8 (variation vector `+0x5C`, cost, flags, lock word): no use-after-free path for a clone-held portal; accept with the existing fault counter plus one tripwire [verified writers; frequencies inferred].**

Portal layout used below (from the two constructors): `+0x2C` cost (float), `+0x58` flag word, `+0x5C..+0x6C` the variation vector (begin, end, capacity, allocator name `0xFED028` = "RoutingPortalLocationVariants", flags), `+0x70` count, `+0x78/+0x7C` age/gender flags (64-bit). The destructor frees `+0x5C` only at the last Release, which H20b's clone reference prevents while a clone holds the portal.

| Field | Writers (static, whole exe) | Portal written | In a clone window? | Verdict |
|---|---|---|---|---|
| `+0x5C` vector grow (`0x637C30` -> `0x62A830`; the portal is the caller's 4th argument, `ebp` at `0x637E82`) | (a) `IC_RouteManager_AddPortalLocationVariation 0x74D3F0`: script callers are only `BoxStallPortalComponent.AddPortals`, `NonAnimatedDoorPortalComponent.AddPortals`, `StaircaseSpiral.AddPortals`, each passing the handle that `Route.AddPortal` returned a line earlier; (b) builders `0x637EF0`, `0x6383C0`, `0x6387B0` from `RoutingWorld_AddObjectPortals 0x82D2E0` (the four `Add*Portals` ICs), called after its `LotRouting_AddPortal` at `0x82DAD2`; (c) `0x638C20`, `0x639010` from `DoorRouting_AddDoorPortals 0x80CB40` (vtable `0xFEB948`); (d) the same builders from `0x63AB60` <- `0x63AFD0` <- gate site 14 `0x835240` <- `IC_RouteManager_OnExitBuildBuy 0x74B6B0`, on existing portals (`edi`, whose `+0x58`/`+0x6C` it reads) | (a)-(c) a portal created in the same sim-thread call; (d) existing portals | (a)-(c) yes, but the new portal is not in any clone copy: it was made after the cut, and a pending add (`+0x54`) refuses the cut and the acquire (H20c); (d) no: gate 14 is a D2 site, it waits for the window | no UAF on a clone-held portal [verified call order and C# callers; "no cut between `Route.AddPortal` and the variation call" inferred: both run in one script method on the sim thread, cuts happen at route STARTs] |
| `+0x2C` cost | `IC_RouteManager_SetPortalCost 0x758110` (one aligned `movss` per portal of the object, `0x7581C8`); script: `Door.SetPortalCost` from `Door.OnLoad`, `EnablePrivacy`/`DisablePrivacy` (`Lot.UpdateDoorPrivacy`), `OnBuildBuyExit`; `AddPortals` of velvet ropes and the giant boulder | existing portals | yes (privacy toggles in play) | atomic 4-byte store: the worker reads the old or the new cost, never a fault; M5 through H20d (`nr` 256) |
| `+0x78/+0x7C` flags | `IC_RouteManager_SetPortalAgeGenderFlags 0x758220` (two plain stores, `0x7582CB`/`0x7582CE`; script: `Door.SetPortalAgeGenderFlags`, door lock settings); `0x82DB4C` in `0x82D2E0` (new portal); `0x63AE3D`-`0x63AF09` in `0x63AB60` (D2, gate 14) | existing (IC), new, existing under D2 | IC only: user action, rare | a torn pair is possible (new `+0x78`, old `+0x7C`): a wrong answer for one plan, M5 through H20d; no fault |
| `+0x58` flags | `0x637B83`/`0x637B8A` in `0x6379E0` and `0x64F590` (from `0x62C920`) | new portals before publication | no | none |
| lock word (lot entry `+0x8F`, not the portal) | `IC_RouteManager_SetPortalLockStatus 0x74B490` (`0x74B4BD`); the planner's clear in `Portal_LockState 0x64F2C0` (`0x64F4EE`) | live lot table; in a clone run the clear writes the clone's table | the IC: lot load and privacy handler add/remove | the clone reads its own lot table copy (§21.2): stale by design, M5 through H20d [inferred from §21.2] |

Other native callers of `LotRouting_AddPortal 0x6379E0` (`RoutingWorld_AddLotObjectPortals 0x832890`, also from `0xAC79E0` outside D2) make new portals and Release old ones; they write no field of an existing portal [verified store scan].

**Recommendation for risk 1:** neither a D2 handshake on the portal ICs nor plain-record copies of portals: the one writer that reallocates `+0x5C` of an existing portal (`OnExitBuildBuy`) is already behind D2, and the cost/flag writes cannot fault. Keep `snShadowFault` + `snNrBitPortal` and add a count-only tripwire in the existing `[RouteSnap]` slot shim of `AddPortalLocationVariation`: when `SnLive()` and the portal argument is in the acquired clone's `prefs`, count it (new counter, docs/registry.md) and log the first 20. Expected 0; a non-zero count is a mod or a script path we did not see, and then D2 on that slot (~0.5 h more). **Effort: ~0.5 h** (shim branch, selftest line, counter slot, docs). Copying portals as plain records (docs/92 §1) would cost ~4-6 h and is not needed.

**Risk 2 of §21.8 (lazy-stop SEH unwind): nothing in the game swallows the stop; it leaks memory and some portal counts per stop; one log fix [verified frames, leaks inferred].**

- The whole exe registers an `fs:[0]` frame in only ~25 functions (64 stores): CRT start-up and thread code (`0x4089B0`, `0x40A420`, `0x40A4A0`, `0x40E700`, `__SEH_prolog4` `0xF7F3B0` with 5 callers, `0xF7DE60`, `0xF7E0F0`), `__try` blocks with `_except_handler4` (`0xF7EFAA`) in `0x4D6320`, `0x4D6DF0`, `0x4D7E90`, `0x4E2B70`, `0x4E2E30`, `0x4E30A0`, `0x6157A0`, `0x615830`, `0x619540`, `0x6CF5A0`, `0x723F50`, `0xE4D460`, `0xF23BB0`, `0xF34070`, and three tiny C++ `Catch@` blocks at `0x40A4xx`/`0x40E8xx`. Several `__try` filters return `EXCEPTION_EXECUTE_HANDLER` unconditionally (a catch-all), but **none of these functions is in the 1,322 functions reachable by direct calls from `Route_PlanLocked 0x82C6E0`, and none reaches `0x63CB90`, `0x62E680` or `0x62F8A0` through its own direct closure**. The game code is built without C++ exception handling: no `__CxxFrameHandler` frame, so no `catch (...)` (with or without `/EHa`) and no destructor runs during the unwind.
- Direct chains to the stops: `Route_PlanLocked` -> `RoutingWorld_ApplyPendingUpdates 0x82C420` -> `0x82B590` -> `0x63F450` -> `RoomGraph_FirstUse 0x63D2F0` -> `LotGraph_Build 0x63CB90`, and `0x82C420` -> `0x631A60` -> `LotTable_GetOrInsert 0x62EAB0` -> `LotTable_Insert 0x62E680`; 107 functions lie on some direct path. `0x62F8A0` (W3) is reached from the entry only through `0x63CB90`, which stops first. Paths through indirect calls were not enumerated [inferred: no frame of the 25 above can be on them, since none reaches the stops].
- So the first frame handler the dispatcher reaches is `P4Guarded`'s `__except` (our code), and the stop lands there every time. Our own frames are cleaned by `RgDrop` in `P4RunClone` (gate and reader holds), the path list by `P4FreeList`, x87/MXCSR and the pools hook run after `P4Guarded`.
- **What the unwind skips (no destructors):** (1) the `+0x918` lock taken at `0x82C733` and the steering acquire in `0x82EDB0` (on a path via `0x631F10`): in a clone run both are the working copy's lock, which `PcAcquire` overwrites with a fresh unlocked `CRITICAL_SECTION` image and zero count at the next acquire (`p4clone.cpp`, the `+0x918` block) [verified source]; (2) counted portal references in game locals: `0x633FA0` holds a room record copy (`0x6223C0` at `0x633FF6`, released through `0x5BF1E0` at `0x63443F`/`0x63444B` after its call to `0x632E40` at `0x6343AB`, which can reach `0x62EAB0`), `LotPath_AddPortalNodes 0x62FBE0` holds a local portal vector across its `0x62ED40` calls (released at `0x63040F`) [inferred which ones are filled at the stop]; each leaked count pins one portal (0x80 bytes plus its `+0x5C` buffer) for the session, no crash; (3) EA heap buffers of locals (`LotPortalSearch 0x63EC40`'s portal-answer hash map, `LotPlan_Inner 0x63F6E0`, `Route_SearchAStar 0x81B2A0`, `RoutingJob_Init 0x661B50`): a few KB per stop. Bounded by the stop count, which is expected to be 0 (I-94-97).
- **Found on the way:** our crash logger `XcptLog` (ts3native.cpp, a vectored handler that logs the first 16 first-chance exceptions) does not skip `0xE0503401`, so each lazy stop uses one of the 16 crash-log slots and prints an exception line that looks like a crash. Fix: skip `0xE0503401` there (one condition, ~0.1 h). Third-party vectored handlers (S3SS, S3PP, DXVK) were not checked; the usual ones return `EXCEPTION_CONTINUE_SEARCH`.

**Effort for all three (hours, Claude with Rodney):** this study ~1.5; fixes ~0.6 (risk 1 tripwire ~0.5, `XcptLog` skip ~0.1); risks 2 and 3 need no other fix. Pass rule added to the `snap-p4` runs: the new tripwire 0, `lazy` stops (if any) without crash-log lines once the `XcptLog` fix is in.

**Built in 0.31.3 (counters v56, 2026-10-19, offline only; ledger docs/51 §102):**

- **H20 tripwire** (`p4VarTrip`, +0x2AF8): the `[RouteSnap]` slot shim of `AddPortalLocationVariation` (IC slot 5, `routesnap.cpp` `SnIcEnter`) calls `P4VarTrip` (p4.cpp) when `SnLive()`. Its argument 3 is the portal handle, not a pointer [verified, `0x74D432`-`0x74D46E`]: the IC checks the handle type (top byte `0x28`), resolves it through the script host `0x11D4BBC` slot `+0xCC` (`ScriptHandles_HandleToPtr 0x76A520`, under the handle lock) and the object's type test `+0xC` with id `0xF0464184` (`0x64E8B0` returns the portal or NULL), and passes that portal as argument 4 of `LotRouting_AddPortalVariation 0x637C30`. `P4VarTrip` does the same lookup (only while a clone run is live and a replay clone exists), then looks for the portal in every clone lot's `prefs` (fault-guarded: the run holds `g_rpUse`, but the consumer may free the clone after the run ends). A hit is counted and the first 20 are logged (`P4 H20 tripwire: ...`); the IC runs as before. The lookup is the IC's own first step, run once more on the same thread. `snap-audit-report.ts` prints `H20 tripwire: ... N (expected 0; non-zero = put D2 on that IC slot)`; `agent.js` reads it from v56.
- **`XcptLog` skips `0xE0503401`**: a lazy stop no longer uses one of the 16 first-chance slots or writes an exception line.
- Checks: selftest (the replay H20b run: no count outside a run, +1 through `SnIcEnter(5)` on a portal the clone holds during a run, no count for another portal or an unknown handle; the D4 lazy stops with `XcptLog` installed as a vectored handler leave its slot count unchanged, and fail that assert without the skip), `steerro-test` seeds 1 and 2 x 3000 ok (the same tripwire check on game portal objects), `hook-sites.ts --check` (422 addresses, 0 not in docs/68), `snap-audit-report.ts --self-check`.
- Effort: ~0.75 h (tripwire, logger skip, tests, docs).

### 21.9 Lazy Gtiles (0.31.0, counters v55)

Built 2026-10-19, offline only; not run in the game. Code: `native/ts3native/snap.cpp` (`SpBuildVersion`, `SpTilesFill`, `SpTilesAll`, `SpCut`, `SpAudit`), one call in `p4clone.cpp` (`PcCutFn`). No switch: it replaces the eager tile rebuild.

**Problem [verified, counters, §16.9-§16.10]:** the G3 cut cost on BP is about 2.8 ms/s without failed clone builds (gate 2 ms/s): ~0.8 ms per cut at ~3.3 cuts/s, with ~9.9 dirty Gtiles rebuilt per cut. Most cuts have no reader: in a P3 / P3-B run (`Mode=0`) only the audit reads the version, and in a P4 run (`Mode=1`) only the armed START's cut (`PcCutFn`) hands a version to the clone; `SpStart`'s periodic cuts publish versions nobody takes.

**Design:**

- At a cut, a tile that is dirty (its bit, `SPD_TILES`, `SPD_G`, epoch or a new shape) is not rebuilt. The new version does not carry it (null slot). A tile the old version carried and no mark has hit since is shared, as before. So every tile a version carries equals live at its cut (invariant S on what can be read), and an uncarried tile is never a stale image.
- The marks need no state of their own between cuts: "uncarried in the current version" is the pending set. A tile stays uncarried over unread cuts until a reader builds it once, however many marks it collected.
- Readers: (1) `PcCutFn` calls `SpCut(world, true)`: every uncarried tile is built inside the cut (the cut's own time, `spTileFill[0]`), and the cut is refused (`snPcRefused[1]`) if a tile is still missing after a fault (`SpTilesAll`), because `PcHighCost` copies every tile and skips null ones. (2) `SpAudit`, always called right after its cut under the same `+0x918` hold, first builds the uncarried tiles (`spTileFill[1]`, audit time) and then checks every tile, as before.
- A build fault leaves the tile uncarried (before: the old, possibly stale image was kept).
- Not done: building pending tiles in batches off the sim thread. A tile has to be read while live equals the cut, which only holds under the cut's `+0x918` hold on the sim thread; a worker copy outside it would need its own change signal per cell (inferred, not designed further).

**Counters v55** (`+0x2AE4..0x2AF7`, docs/registry.md): `spTileFill[2]` (tiles built after a cut left them out: 0 for a reader, 1 for the audit), `spTileFillUs[2]` (their time; `[0]` is inside `spCutUs`, `[1]` in neither `spCutUs` nor `spAuditUs`), `spTileOut` (tiles the current version does not carry, gauge). `spCopies[SP_GHC]` still counts every tile built.

**G3 cut cost, meaning from v55:** the formula is unchanged (`spCutUs` per second, gate 2 ms/s), but from v55 it holds the cut work plus the tiles a reader needs, and no longer the tiles only the audit needs. `snap-audit-report.ts` adds those to the audit cost and prints a `Lazy tiles:` line (reader and audit builds, ms/s, µs per tile, tiles not carried now). In a `Mode=0` run the gate therefore measures a cut with no reader; a P4 run (`snap-p4`) measures the real armed share. Pre-v55 dumps report as before.

**Checks [offline]:**

- `build.cmd` selftest: K1 (3 seeds x 300), K2, K5 as before, plus LAZY (seed 5, 400 writes, a cut after every write): a reader every 8 cuts builds fewer tiles than eager cuts; with a reader at every cut the tiles built equal the dirty tiles exactly; every cut: each carried tile equals a fresh build from live, a cut without a reader builds no tile; reader cuts: every tile carried, audit 0 mismatches, version == full rebuild. `selftest ok`.
- `steerro-test` new section SNAP LAZY, game rasteriser `WaterGrid_MarkB 0x670750` for the high-cost writes, 3000 cuts, a reader every 16 cuts: seed 1: 1,404 tiles built (0.47 per cut, 7.5 per reader) against 2,864 eager (0.95 per cut); seed 2: 1,453 against 3,006. Carried tiles == live at every cut, audits 0 mismatches. With a reader at every cut: built == dirty (2,864 / 3,006). The fake G has only 9 tiles, so a reader rebuilds at most 9; BP has 72. Other sections pass (`steerro-test ok`, seeds 1-2 x 3000).
- **Fake fix found by this test [verified, docs/100 §12.1]:** the fake's G build (case 8 in `snap-fake.h`) kept its polygon list, so a later remove of a polygon stamped before the build still cleared its cells, which the game never does (the build frees the records; a missing record writes nothing). With a key reused after the build, the snapshot's record held only the new polygon's box and missed those cells (seed 1 step 2122, seed 2 step 2201, also with a reader at every cut, so not a lazy-tile fault). The fake now forgets its polygons at a G build. Not a live gap: the game's remove of such a key clears only the new polygon's record (I-94-175).
- `node tools/hook-sites.ts --check` (0 not in docs/68, no new site), `snap-audit-report.ts --self-check` (v55 case: audit-only builds go to the audit cost), `node tools/check-docs-code.ts`.

**Expected cut cost [inferred, I-94-173, I-94-174]:** from §16.8 the cut went from 0.50 ms (3.3 tiles per cut) to 0.80 ms (9.5 tiles), about 50 µs per 64-cell tile (copy of 10 strided 64-byte rows per map plus the byte-wise FNV hash of 40 KB). With 9.9 tiles that is ~0.5 ms of the 0.83 ms cut, leaving ~0.35 ms, so a `Mode=0` BP run should show about 1.1-1.2 ms/s cut cost (G3 PASS) plus the replay's own cut work if `Lots=replay` (not split out here). In `Mode=1` the armed cuts pay the union of the tiles dirtied since the last reader, at most 72 x ~50 µs; with ShadowEvery=1 on BP's async START rate that is likely the larger share, so G3 there depends on the armed rate (`spTileFillUs[0]` gives it directly). The audit cuts pay more (union of `AuditEvery` cuts' tiles), counted as audit cost.

**Run:** none of its own. The next `bp-snap-p3b` / `snap-p4` jobs on 0.31.0 read the `Lazy tiles:` line and G3 cut cost. asi: `native/ts3native/out/ts3native.asi` of the worktree build, sha256 `fef3bd0312157f55fe40ac01ff95be3f5898d79136d8821c0ca95f43e9201706`.

**Effort (hours, Claude with Rodney):** design and code ~0.5, tests and the fake fix ~1, report and docs ~0.5: ~2 h. Game runs: rides on the next P3-B / P4 jobs (10 min each).

### 21.10 P4 clone-run fault at `0x651374` (live 0.30.1, fixed in 0.31.2)

> **Changes 2026-10-19:** new subsection. Logs and static reads only (capstone 5 on `game-copy/bin/TS3W.exe`, Steam 1.67, raw `E8` caller scans); the game was not run. Ledger: docs/51 §101 (I-94-196, I-94-197). Later the same day (0.31.3): I-94-197 checked statically and verified (no growth possible), docs/51 §102.

**Live result [verified, logs].** Both `snap-p4` jobs on 0.30.1 (BP `2259`, IP `2311`, 2026-10-18 queue) logged `P4 FAULT in a clone run: exception C0000005 at 0x00651374 (plan 2, kind 0); P4 off for this session` on the first plan that reached a clone run (IP plan 1 was refused `mat`, before any clone run). The BP record has start == goal; the IP record does not (start (862.3, 51.7, 1075.3), goal (723.9, 28.5, 886.0)), so start == goal is not the cause.

**Cause [verified static; the alignment of the faulting block inferred].** `0x651350` is the 64-byte record copy loop; its first source read is `movaps xmm0, [ecx]` at `0x651374`, which needs a 16-aligned source. In a clone run its caller chain is `Route_PlanLocked` → `RoutingJob_ctor 0x819D50` → vector assignment `0x758760` (called at `0x819DDE` for job `+0x18` from the starts argument and at `0x819DEA` for job `+0x28` from the goals argument) → allocate-and-copy `0x7564D0` (allocates with alignment `0x10`) → `0x651350`. The source is P4's private copy of the live starts/goals vectors (`P4CopyVec` → `P4Alloc`), which came from `HeapAlloc` on P4's private heap: 8-byte alignment on x86. A block at 8 mod 16 makes the `movaps` raise a general-protection fault, which Windows reports as `C0000005`. The live run never faults because the game's own vectors come from its allocator with alignment 16. The source, not the destination, is ours, so this is P4's capture code, not the clone.

**Not the I-94-193 clone tree links [verified static].** The fault is in the job constructor, before the search reads any tree, and the vectors are P4's capture buffers, which the replay clone never touches.

**Fix (0.31.2, counters unchanged at v55).** `P4Alloc` allocates 15 bytes more, keeps the raw block in `bufs[]` for `P4JobFree` and returns it rounded up to 16. All P4 capture buffers (starts, goals, the five option vectors) are now 16-aligned.

**Checks [offline].**

- selftest `TestP4`: (1) `P4Alloc` for 25 sizes 0..192 returns 16-aligned blocks; (2) the fake planner's clone branch reads every start and goal record with `_mm_load_ps` (the `movaps` of `0x651350`) and asserts alignment. Before the fix the selftest stops at that assert on the first clone run (reproduced); after it `selftest ok`.
- `steerro-test` seeds 1 and 2 x 3000: `steerro-test ok`, no `K3 WARNING`.
- `node tools/hook-sites.ts --check` (422 addresses, 0 not in docs/68), `node tools/harness/shadow-compare-report.ts --self-check` ok, `node tools/check-docs-code.ts`.

**Can game code grow P4's copies? No [verified static, 2026-10-19, I-94-197; docs/51 §102].** P4's copies have capacity == end, so a growth would EA-free our heap block; nothing in a clone run can reach them:

- `Route_PlanLocked 0x82C6E0` reads its start and goal arguments only for the two emptiness checks (`0x82C708`-`0x82C71F`) and passes them to `RoutingJob_ctor 0x819D50` (pushed at `0x82C79B`/`0x82C79C`); it keeps no other copy of the pointers. After the constructor it calls only the search `0x81B2A0` and the job destructor `0x819AE0` on the job.
- The constructor uses them only as the sources of its two vector assignments `0x758760` (`0x819DDE`, `0x819DEA`), which read the source's begin and end and write only the destination (job `+0x18`/`+0x28`). The job stores no pointer to them: its stored arguments are the out list (`+0xC`), argument 2 (`+0x14`), the two out pointers (`+0x38`/`+0x3C`), the agent (`+0xC0`) and the guid (`+0xC8`/`+0xCC`). The options object (argument 6) only feeds `0x81D440` → `0x81D090`, which reads the five source vectors and inserts into the job's own. So P4's five option vector copies are read-only too.
- The goal step `0x75C2D0` (only direct caller `Route_PlanCommon 0x7606E0`, at `0x760BFA`) reserves (`0x758700`) its arguments 3 and 4, vectors of `Route_PlanCommon`, before that function's own `Route_PlanLocked` call at `0x760DE1`. These are the live, game-allocated vectors, on the sim thread, before P4's hook copies them at the `Route_PlanLocked` entry. A clone run enters at `Route_PlanLocked` (`g_planOrig`) and never runs the goal step. The other two callers of `Route_PlanLocked` (`0xC7C6E3`, `0xC7C9D5`) also hand over their vectors at the hooked entry.
- No fix: `P4Alloc` keeps capacity == end. Paths through indirect calls were not walked; none can reach the copies, since no pointer to them is ever stored.

**Run:** the next `snap-p4` BP and IP jobs on 0.31.2 (10 min each). Expected: no `P4 FAULT` line and shadow records past plan 2.

**Effort (hours, Claude with Rodney):** logs and disassembly ~0.5, fix and selftest ~0.25, tests and docs ~0.5: ~1.25 h.

### 21.11 `bp-snap-p4` on 0.31.2 crashed at `0x63576A` (fixed in 0.31.4, counters v57)

> **Changes 2026-10-19:** new subsection. Logs, EA's crash report and static reads only (capstone 5 on `game-copy/bin/TS3W.exe`, Steam 1.67; a map file of an identical 0.31.2 rebuild, `.text` byte-equal to `game-copy/ts3native.asi.snap0312`, sha256 `a3260bd7…`); the game was not run. Ledger: docs/51 §104 (I-94-200 to I-94-206). Crash row: docs/67 §6.

**Live result [verified, logs].** Job `bp-snap-p4`, ts3native 0.31.2, 2026-10-19 08:16-08:21 PHT (log `snap-p4-2026-10-19-bp-snap-p4-0016-ts3native.log`, report `xcpt LAPTOP-M15 26-10-19 08.21.02.txt`). The game died after 5.1 min with `ACCESS_VIOLATION reading 0x00000007 at 0x0063576A`. Before that:

- **P4:** 83 plans got a clone run. Plan 84 faulted at `0x7CEF3688` (eip in heap, not in any module) and turned P4 off. There was no `0x651374` fault: that line comes from the 0.31.1 log of the queue before (`…-2344-ts3native.log`, first line `0.31.1 07:44`). So the §21.10 alignment fix works.
- **Clone:** 36 builds in 5 min, 1 divergence (live map 6 entries ahead).
- **First-chance AVs:** 11 inside ts3native at load (below). They used up the 16 first-chance log lines, so neither the P4 fault nor the crash got a line of its own.

**Cause 1, the crash: the game's lot-0 footprint remove walks past its range [mechanism verified; what set it up inferred].**

- **Path [verified, report stack and our map file]:** the managed `RouteManager.RemoveDiscourageFootprint` IC (our count stub `SnIc19`) → `DiscRemoveHook` (after its `DiscDrain`) → `RoutingWorld_RemoveDiscourageFootprint 0x834860` → `LotRouting_RemoveObjectFootprints 0x635700` with lot 0 (call at `0x83495F`, return `0x834964` on the stack) → fault.
- **Our detour at `0x635700` is not the cause [verified]:** the 7 stolen bytes are whole instructions with no relative operand. The stub only counts and records (`RpNoQNote`); the return slot still holds `0x834964`, and the loop ran several steps with the right arguments.
- **What the loop does:** with lot 0, the function walks map M's equal range for the object id. For each FME it first steps the iterator once for every pending remove of the same id and Q in `P+0x3C` (`0x635794..0x6357A8`). Then it asks `Q_FindFootprint 0x6649C0`, which answers 0 for an id whose remove is pending. On that 0 it steps again (`0x63580B`) without testing the range end.
- **How it runs off:** when the FME with the pending remove is the last one of the range, the first step lands on the end node and the second steps past it. The walk then goes through other ids' nodes to the bucket sentinel. `esi` becomes `0xFFFFFFFF`, which is not the end node, and `[esi+8]` reads `0x7`.
- **The report matches exactly:** `esi = 0xFFFFFFFF`; `edi = 0x9AFA2E9C` is the bucket array end (the range began at bucket `0x9AF9F600`, its end node `0x79B304D8` sat at bucket `0x9AF9F618`); `ebx` = P. The last FME handled (`0x7A490690`) had a Q.
- **Reproduced on the game's code:** `steerro-test` G2 builds one id with one FME, the next id's node after it, and that id's pending remove. The game's `0x635700` then faults reading `0x00000007` at `0x0063576A`.
- **What left the remove pending [inferred]:** a remove deferred by `LotQuadTree_Remove 0x666E30` while its Q was being iterated (`+0x48 > 0`) and not yet flushed when the lot-0 remove ran. Candidates: (a) the game's own window between a remove inside a query callback and the next touch of that Q; (b) the iteration counter raised by another thread, since `+0x48` is a plain unlocked counter (async job vs. sim); (c) Cause 3. The next run counts which (below).

**Cause 2, first-chance AVs inside ts3native [verified].** All 11 per load are `SnCloneProbe` (P1b's clone-cost probe on sim W1 hits; `SnScratch` → CRT memcpy) reading `0xBF000000`. The probe followed `[fp+0x38]` as a polygon cache for every footprint class. The box class `0xFEAE08` keeps box floats there (`-0.5f` = `0xBF000000`), and the 0x28-byte child class ends before `+0x38` (replay.cpp class table). `__try` caught them, so they were harmless, but they have happened since 0.29.0 and hid later exceptions from the log. Fix: follow `+0x38` only for classes with a cache, and only when level 0 is valid (`+0x20`).

**Cause 3, P4 fault at `0x7CEF3688` [not found; one hazard fixed].** No context was logged. Found by reading code:

- **The hazard [verified static]:** the replay clone's P is a byte copy of the live P. So its pending-insert and pending-remove maps (`P+0x30`, `P+0x3C`) and their node allocators are the live ones; P4's acquire copies the cut's P bytes again, apart from the map at `+0x24` and the lot table. `LotQuadTree_Insert 0x666C50` and `LotQuadTree_Remove 0x666E30` defer into `[Q+0x20]+0x30` / `+0x3C` when `Q+0x48 > 0`, and a later `LotQuadTree_FlushDeferred 0x666A40` on that Q erases nodes from those maps. On a clone Q in a clone run, all of this would happen on the worker, against the live maps, unlocked against the sim.
- **Not shown [inferred]:** that a clone run reaches an iterated clone Q. If one does, a freed and reused node handed to a footprint call fits an eip in heap. If it does not, the cause is still open.

**Fixes (0.31.4, counters v57).**

| Part | Change | Counter |
|---|---|---|
| Lot-0 remove guard (`routesnap.cpp` `SnLotRemovePending`) | in the `[RouteSnap]` stub at `0x635700`, before a lot-0 call: finds the id's pending removes in `P+0x3C` and flushes each of their Qs with the game's `0x666A40`. The game's own remove does the same whenever the Q is not iterated, and its leaves (W2) are recorded as usual. An iterated Q is left alone and counted (logged the first 8 times) | `lrPendFlush`, `lrPendBusy` |
| P4 deferral stop (`p4clone.cpp`) | entry detours on `0x666C50` and `0x666E30` (5-byte prologues, no branch into them). In a clone run on a Q with `+0x48 > 0`, the run stops as a D4 lazy stop (clone discarded, no fault) before the original writes the live maps. Every other call passes through | `pcDeferStop` |
| Probe | `SnCloneProbe` class and valid-level checks | (`snCloneFault`) |
| Fault context | `P4 FAULT context:` line with fault info, thread, registers and 12 stack code refs; `XcptRefs` is shared with `XcptLog` | |
| Rebuild cause | each `clone built` line names the request: `asked by replay.cpp:<line>` (`p4clone.cpp` for a P4 discard) | |

**`0x651374` audit [verified code read].** Every buffer a clone run hands to the game comes from `P4Alloc` (16-aligned since 0.31.2), `RpAlloc` (16-aligned header), `PcAlloc` (on `RpAlloc`) or the private pools' `PlBlockAlloc` (16-aligned bumps). P3 images are copied into those buffers, never handed over in place. No other source was found. The 0.31.2 run had no `0x651374` fault in 83 clone runs.

**Clone rebuilds (item 4) [open].** 36 builds against 1 divergence: the others come from other requests (world events 5, 9, `0x0A`, P4 discards, failed cut steps). 0.31.4 logs the requesting line; read it after the next run.

**Checks [offline].**

- `build.cmd` selftest `selftest ok`, including:
  - the SnCloneProbe cases: box class, child class and an invalid level give no fault and no copy past `0x44`;
  - `TestP4DeferStop`: an iterated clone Q stops the run with the lazy code, counted; live calls and non-iterated calls pass;
  - the v57 `static_assert`.
- `steerro-test` seeds 1 and 2 x 3000: `steerro-test ok`, no `K3 WARNING`. New section G2: the crash reproduced on the game's `0x635700` (reads `0x00000007` at `0x0063576A`); after `SnLotRemovePending` (flush swapped for a fake that does what the flush does to those maps) the call returns; an iterated Q is counted and the walk still faults.
- `node tools/hook-sites.ts --check` (424 addresses, 0 not in docs/68; new row), `snap-audit-report.ts --self-check`, `node --check tools/probe/agent.js`, `node tools/check-docs-code.ts`.

**Run:** `snap-p4` BP and IP on 0.31.4 (`minCounters` 57). Pass:

- no crash;
- `lrPendBusy` 0 and `pcDeferStop` 0, or a logged stop instead of a fault;
- a `P4 FAULT context` line if P4 faults again;
- the `asked by` causes of the clone builds.

`lrPendFlush` > 0 shows how often the crash precondition happens in a run.

**Not done.** The guard needs `[RouteSnap]` on: the game's own window (a) is not covered in other bundles. Not checked whether (b) happens; `lrPendBusy` will show it.

**Effort (hours, Claude with Rodney):** logs, map rebuild and disassembly ~1.5, fixes and tests ~1, docs ~0.5: ~3 h. One 10-min game run per world.

### 21.12 Who else can hit the `0x63576A` walk: the guard on every build (0.31.5)

> **Decision 2026-10-19 (Rodney):** keep `[LotRemoveGuard] Enabled=1` on by default as insurance against the game's own `0x63576A` walk, in the release build and in every test build from 0.31.5 on.

> **Changes 2026-10-19:** new subsection. Static only (capstone 5 on `game-copy/bin/TS3W.exe`, Steam 1.67; direct-call closures, no vtable or register-indirect calls), our source, offline tests; the game was not run. Ledger: docs/51 §105 (I-94-207 to I-94-211). Crash row: docs/67 §6.

The 0.31.4 guard (§21.11) lives in the `[RouteSnap]` stub, so builds without `[RouteSnap]` had none. This subsection asks whether those builds can reach the crash.

**When a remove stays pending [verified disassembly].**

- `LotQuadTree_Remove 0x666E30` and `LotQuadTree_Insert 0x666C50` queue into `P+0x3C` / `P+0x30` only while `Q+0x48 > 0`. Otherwise they flush (`0x666A40`) and apply at once.
- `Q+0x48` is raised by the six query wrappers (`0x6672E0` … `0x667560`; `+1` before the walk, `-1` after, plain `add`) and by the lot pin. `LotRouting_PinLotQuadTrees 0x631BF0` → `0x62FB90` → `0x666F70` pins every level of the lot. `LotRouting_UnpinLotQuadTrees 0x63C5B0` → `0x662CF0` unpins. `LotPlan_Inner 0x63F6E0` holds the pin for the whole lot plan. `0x627100` pins and unpins every Q in a row, which flushes all of them.
- **Ending an iteration flushes nothing.** A pending remove stays until the next pin, query, insert or remove on that Q while it is not iterated. The lot-0 walk in `0x635700` touches the Q only through `Q_FindFootprint 0x6649C0`, and that call does not flush. So a remove left pending from an earlier iteration is still there when a later lot-0 remove of the same id runs.
- **An insert cancels the remove.** A deferred insert erases the id's pending remove (`0x666D2C..0x666D55`, found by id). A deferred remove cancels the id's pending inserts on that Q. A remove followed by a re-insert of the same id therefore leaves no pending remove.

**Stock game [inferred: not shown reachable].**

- Inside the plan pin, the direct-call closure of `LotPlan_Inner` (8 hops) reaches only two removers:
  - the portal refresh `0x632460`: remove, re-flag, re-insert (docs/81);
  - `LotGraph_Build 0x63CB90`: a lot-specific `0x635700` at `0x63D02D`, then a re-insert of the new footprint at `0x63D133`.
- Both re-insert the id, which cancels the remove. Excluding those two and the unpin, the closure reaches no `0x637900`, `UpdateLotWalls 0x830940` or `0x635700` [verified direct calls].
- The unpin path `0x63C5B0` → `0x63AF30` → `0x639A80` → `0x637900` runs only after the lot counter `P+0xC8` is back to 0.
- **Not covered:** query visitors and other indirect calls; and the case where `LotGraph_Build` skips its re-insert (lot id 0, or `QuadTreeBuild 0x62F8A0` returning NULL at `0x63D102` / `0x63D12E`).
- So the double-step is a latent game bug (verified mechanism). No stock sequence was found that sets it up.

**Shipped build [verified ini; exposure inferred as stock].** `ts3native.ini` ships with `[RouteAsync]`, `[RouteGate]`, `[Discourage]` and `[RouteSnap]` all off, and `install-fixes.ts` does not override them. Plans therefore run on the sim thread as in the stock game, so the exposure is the stock one.

**Design D [inferred: does not create the state].**

- Before applying, `DiscDrain` and `DiscOnDestroy` wait for the running job (`WaitAsyncDone`). They block new job starts (`g_rgOffSimOpen`), hold `+0x918` and run at managed IC points, never inside a native quadtree query [verified source].
- With no job, nothing pins a lot. The drained adds and removes therefore apply directly and queue nothing (`Q+0x48 == 0` unless the counter was corrupted, see below).
- D reorders calls but never leaves a deferral in `P+0x3C`.
- D's own lot-0 calls would still fault on such a state if something else made it: the dead-id sweep (`DiscDeadSweep` → `0x635700`) and `0x834860` → `0x635700`. Those are the frames of the 0.31.2 crash.

**RouteAsync + RouteGate [inferred: possible only through a corrupted counter].**

- The worker pins the job's lot for the whole job. Its own removes are re-inserted as in the stock game. With `Enforce=1`, sim-side footprint writers wait for the job on `+0x918`.
- The remaining risk is a lost update on the plain `Q+0x48` (docs/83 §4). Any sim-side query of a Q that runs without `+0x918` while a job runs can leave the counter stuck above 0. After that, every remove on that Q is queued and never flushed.
- No such ungated query is known. The counter `lrPendBusy` shows it if it happens, and the guard cannot fix that case: it never flushes an iterated Q.

**What set up the 0.31.2 crash [open].** None of the paths above was shown to leave a remove pending. The P4 clone-run deferral (I-94-204) is still the only concrete candidate, and 0.31.4 stops it (`pcDeferStop`).

**Decision: (b), guard every build.**

- The precondition is the game's own (a deferral not yet flushed when a later lot-0 walk runs), so the fix goes into the always-on path.
- The guard is cheap. It reads the pending-remove map's size and returns when it is 0. On a hit it calls the game's own flush, which the game's `0x666E30` would run on that same Q a few instructions later if it got that far.

| Part | Change | Counter |
|---|---|---|
| `[LotRemoveGuard] Enabled=1` (default 1; `routesnap.cpp` `InstallLotRemoveGuard`, `LrGuardHook`) | entry detour on `0x635700` (7 bytes `83 EC 34 8B 44 24 38`); before a lot-0 call it runs `SnLotRemovePending`, then the original. Installed after `[RouteSnap]` and skipped when that stub is in (it already runs the guard). Covers the D frames (`DiscDeadSweep`, `0x834860`), the async worker and the stock callers | `lrPendFlush`, `lrPendBusy` (v57, unchanged) |

**Checks [offline].**

- `build.cmd`: `selftest ok`.
- `steerro-test` seeds 1 and 2 x 3000: `steerro-test ok`, no `K3 WARNING`.
- New case G2/D on the G2 state (X's last FME with its remove pending on Q1):
  1. a D Remove of the dead object X is deferred during a job;
  2. at `DiscPoll` the dead-id sweep calls `0x635700` (lot 0) through `LrGuardHook`;
  3. the hook flushes Q1, and the game's walk returns, where without the guard G2 reads `0x7` at `0x63576A`;
  4. the lock is balanced.
- `node tools/hook-sites.ts --check` (new docs/68 row); `node tools/check-docs-code.ts`.

**Not done.**

- No test of the full `0x834860` path with a footprint component; G2/D uses the sweep's own lot-0 call.
- A stuck `Q+0x48` (lost update) is still only counted.
- Indirect callers inside query visitors were not followed.

**Run:** any bundle on 0.31.5. The log line `OK   detour LotRouting_RemoveObjectFootprints (lot-0 guard)` should appear, or `inside the [RouteSnap] stub` when `[RouteSnap]` is on. `lrPendFlush` > 0 outside `[RouteSnap]` would show that the state also arises without P4. `lrPendBusy` should stay 0.

**Effort (hours, Claude):** static reads ~1, fix and test ~0.5, docs ~0.5: ~2 h. No game run needed for the fix itself.

### 21.13 P4's private world planner W' and the copy's G trees (0.32.0, counters v57, I-94-220 and I-94-221 fixed)

> **Changes 2026-10-19:** new subsection. Built in `native/ts3native/p4clone.cpp` (`PcSnap`, `PcWxGather`, `PcWp`, `PcWxApply`, `PcWpDrop`), selftest and `steerro-test` K6; ts3native **0.32.0**, counters v57 (no new counter). Static facts: capstone 5 on `game-copy/bin/TS3W.exe` (Steam 1.67). The game was not run. Ledger: docs/51 §108 (I-94-225 to I-94-231, I-67-11).

**What changed.** The acquire now gives the working copy its own world planner: `[copy+0x960]` = W', so `RoutingJob_Execute` (W through `0x829C00` at `0x81B3E7`) and the hierarchical planner `0x65E0D0` run on the clone's P, the copy's R and G and a private container. G's two water-link trees are re-made node by node under the copy's anchors. Before 0.32.0 the copy kept the live W (§13.3 K6 finding 1).

**What W' holds** (W = `0x198` bytes: allocated with that size at `0x82998B`, ctor `0x657C50`, init `0x654060`, dtor `0x657A80` [verified]):

| W' field | Source | Evidence |
|---|---|---|
| `+0` vtable, `+0xC` `[world+0x964]` (live object, docs/99 §5) | the cut's W bytes, every acquire | verified (init `0x654060`) |
| `+4` reference count | `RP_BIAS` (no release deletes W'); nothing in the job path takes a reference on W (`0x829C00` returns it raw) | verified (`0x829C00..0x829C3D`) |
| `+8` P | the clone's P (raw, no reference) | verified (init stores arg 1; the planner loads it at `0x65F0EA` for `LotPlan_Inner`) |
| `+0x10` R, `+0x14` G | `copy+0x54`, `copy+0x8C` | verified (init `0x6540AD..0x6540B3`) |
| `+0x18` container | the live container's vtable, name and tuning (`+0x24..+0x6F`) from the cut; closed list built by the game's `0x6735C0` on the copy's R (again whenever P3's R image changes); its own node pool and free list (empty at first). Not the container ctor/dtor (`0x673C70`, `0x674010`): they register and unregister tuning variables by name through `0x5A00A0` | verified (`0x673C70`, `0x674010`; `0x6735C0` -> `0x673500` frees and reallocates, R at `+4`, `ret 8`) |
| `+0x88..+0x9F` | the cut's: R-usable byte, tuning floats, **the RNG word `+0x9C`** (seeded by `0x4FA800` from RDTSC) | verified (ctor `0x657C88`, `0x4FA800`); who reads `+0x9C` not followed (inferred: a plan-time random choice) |
| `+0xA0` lot-edge group hash | a private copy taken at the cut (buckets, chain order, end bucket value); its only writers are `ApplyLotUpdate 0x82B590` (`0x656120` at `0x82B703`) and `LoadLotData 0x82CA10` (`0x656150` at `0x82CBAA`) on the sim thread; the planner only finds in it (`0xD38B00` from `0x653214`, `0x65694F`, `0x6574EA`) | verified (xrefs; node key / value / next `+8`) |
| `+0xC0` "ObjectFootprints" hash, `+0xFC` "GoalPtSet" hash | empty as the ctor leaves them (buckets `0x114C900`, count 1); `+0xC0` is filled lazily per chunk from R (`0x6580F0`), `+0xFC` is cleared per plan (`0x65FBD6`) | verified layout; "`+0xC0` depends only on R's static fields" inferred |
| `+0xE0` FindClosest object | an empty list, then the game's own init `0x652C50` with W', the clone's P, `[world+0x964]` and the copy's R; `+0xEC` / `+0xF0` are set to that P and W' first, so the init takes no reference (`0x652C66`, `0x652C8E`) and appends its 10 blocks | verified |
| `+0x11C..+0x127` | the cut's (lot-exit masks, rebuilt per plan) | verified (ctor) |
| `+0x128..+0x197` (two BestLotEdgePortals sets) | vectors and per-plan words zero as the ctor leaves them, floats from the cut | verified (ctor, reset `0x657EA0`) |

The copy's G: `G+0x30` and `G+0x4C` hold 0x20-byte nodes (value at `+0x10`) in a balanced tree whose root's parent is the copy's anchor; anchor right / left / parent / size set as EASTL keeps them. Values are read in key order at the cut (the walk must end at the live anchor after exactly `size` nodes, or the cut is refused) and shared between cuts while unchanged. The copy is never inserted into, so colours are not kept [inferred: only a G build inserts].

**When W' is made and freed.** Made at the first acquire from the cut's W bytes, kept across acquires (the per-acquire fields above are set each time), made again when the live W differs (a world load) and dropped on a `DISCARD` release. Dropping uses the game's own clear functions for what the game allocated in it: FindClosest reset `0x654110`, the cache clears `0x657650` / `0x7F3790` (as the dtor calls them), `EA_Free` of the buckets and vectors, container clear `0x6741D0`; then our block. An exception while freeing leaks instead of freeing twice (`snPcFaults`). No live W, no W' (`[copy+0x960]` stays the cut's NULL).

**Checks [offline].**
- selftest (P4 part B on replay-fake.h's world with a fake W, group hash and two 3-node trees): after an acquire `[copy+0x960]` = W' != live W, its P / R / G / FindClosest pointers are the copy's, the RNG word is the cut's, every group-hash key is found in private nodes with its value, both copy trees walk in key order and end at the copy's anchor; W' is kept across acquires and made again for another live W. `selftest ok`.
- `steerro-test` K6, seeds 1-2 and 2-3 x 3000: K6 now uses the DLL's path, not its own copy: `PcSnap` (what `PcCutFn` takes at the START) and `PcAcquire` on a lot-less replay clone, then W' from `0x829C00` on the copy. Live W, R's table and records, G's tree nodes, the group hash and the blockedNodeMap sit on pages set to `PAGE_NOACCESS` during the acquire and every copy run; any read or write of them fails K6 (`K6 FAIL`). Result: 1,664 / 1,664 plans equal, 576 / 576 lattice ties equal, K4 741 / 634 copy plans unchanged by uncut writes, 26 acquires each returning W', 52 copy trees ending at the copy's anchor (`0x4E0B20`), 2,981 / 2,874 guarded copy runs with no access. No `K3 WARNING` and no `K6 WARNING` line (the warnings are now failures).
- `node tools/hook-sites.ts --check`: 0 missing (docs/68 row for W', calls only); `node tools/check-docs-code.ts`.

**Crash F and I-94-220.** I-94-220 gives a direct path to crash F's stack (docs/67 §8). In a clone run the planner calls `0x6410B0` with `ecx` = `[W+8]` (`0x65F0EA` -> `0x65F11C`), which runs `LotPlan_Inner 0x63F6E0` (`0x6410FF`) -> `InRoomPlan 0x632E40` (`0x640754`, return `0x640759`) -> the in-room A\* `0x61E500` (`0x633594`, return `0x633599`) [verified call chain]. Crash F's frames are exactly `0x61E6E0`, `0x633599`, `0x640759`. Before 0.32.0 `[W+8]` in a clone run was the **live** P, so the worker ran the in-room A\* on the live P's `cAStarSearch` (`P+0xBC`: its open list and node map) without `+0x918`, while the sim thread could be planning on the same object. A node that one thread frees while the other still holds it in the open list is crash F's "node on a free list". So I-94-220 is a stronger candidate than the two pool pushes 0.31.5 sinks: the sink stops a foreign push, not two threads sharing one open list [inferred: what the worker ran at the crash was not recorded]. 0.32.0 removes that path: `[W+8]` is the clone's P, whose `+0xBC` is the private A\* object.

**Run.** Rodney parks the build: copy `native/ts3native/out/ts3native.asi` of this build to `game-copy/ts3native.asi.snap0320`, point `snap-p4.json` there and run BP then IP, 2x each. Pass: no crash, `snShadowFault` 0, tripwires 0, `snPcAcquired` > 0. If crash F does not come back, I-67-11 holds.

**Risks.**
1. `+0xC0` filled from the copy's R at another time than live's: if it depends on blocked bits it can differ from live (a shadow mismatch, not a crash) [inferred].
2. The RNG word `+0x9C` is copied at the cut: if live plans move it before the live plan for the same job draws, live and copy draw different numbers (shadow mismatch, not a crash) [inferred].
3. Other self-linked containers in the copied world bytes (empty trees or lists whose anchors point at the live world) are still byte copies; the world A\* reads only the two trees (I-94-222), the rest of the planner was not swept for them (I-94-231). **Swept in §21.13.1 (0.32.3):** four (c) containers found (G's highCostFootprints tree, P's hanging-footprint index, and our own grid and blockedNodeMap memory under the game's free), all reached only through the H20c-refused unpin path; fixed by a lazy stop at the world-level writer leaves and an empty copy tree.
4. Game allocator calls from the worker (FindClosest blocks, closed list, node pool growth), as the clone run already makes for its A\* object [inferred thread-safe].

**Effort (hours, Claude):** static reads of W, its ctor/dtor/init, the group-hash writers and the crash F chain ~1.25; code ~0.75; selftest and K6 on the DLL's acquire with guard pages ~0.75; docs ~0.5: **~3.25 h**. Left: the `snap-p4` runs on 0.32.0 (BP, IP; ~13 min each).

**Crash G on 0.32.0 (2026-10-19 10:10 PHT, fixed in 0.32.2; docs/67 §9, ledger docs/51 §110).** `bp-snap-p4` crashed 2 min after load. Plan 3, the first clone run with a real search, faulted on the worker inside EA's heap free, and in the same second the main thread faulted in an empty hash's lookup on the shared empty bucket array `0x114C900`.
- **Cause [mechanism verified offline on the game's code]:** the table above says W' caches start "empty as the ctor leaves them", but `PcWp` kept the live next-resize words `+0xD8` (`+0xC0` hash) and `+0x114` (`+0xFC` hash) from the cut's W bytes. The insert `0x657800` rehashes only when the new size passes that word (`0x4E09B0`). With the live value the first W' insert skipped the rehash and linked its node into bucket 0 of `0x114C900`, which every empty EASTL hash in the game shares.
- **Second finding [verified code path]:** the DISCARD / WRAP teardown `PcAstarDrop` ran the private A\* dtor after the run left the pool job, so its private nodes went to the sink (the 8 `leaked to the sink` lines of thread 40660).
- **0.32.2:** W' starts with both words 0; `PcAstarDrop` frees as P4 pool job work; `RpQKey` checks readability first (the replay consumer's 8 caught AVs on a freed Q).
- **Tests:** K6 inserts through the game's `0x657BC0` into W'+0xC0 after every acquire (a live W with grown caches) and drops W' on another thread; on 0.32.0 code K6 fails at the first insert. selftest `PcCheckWp` and `TestPools` cover the two fixes.
- **What K6 did not cover before:** it runs the world A\* `0x676260` only, not the planner `0x65E0D0` that fills the caches, and its fake live W had both words 0. I-94-231 (other copied containers in W' and the planner above the world A\*) stays open.

#### 21.13.1 Sweep of the byte-copied containers (I-94-231, 0.32.3)

> **Changes 2026-10-19:** new subsection. Static sweep on `game-copy/bin/TS3W.exe` (Steam 1.67, capstone 5), fixes in `routesnap.cpp` (`SnEnter`) and `p4clone.cpp` (`PcWxApply`), K6 extended in `steerro-test.cpp`; ts3native **0.32.3**, counters v57 (no new counter). The game was not run. Ledger: docs/51 §113.

**Method.** A clone run enters at `Route_PlanLocked 0x82C6E0` on the working copy (P4's `P4Guarded`) and reaches `RoutingJob_Execute 0x81B2A0`, `PathPlan_WithRetries 0x661B50` and the planner `0x65E0D0`. Closure: direct calls and tail jumps from `0x82C6E0`, stopped at `Lock_Acquire/Release`, EA alloc/free, `Job_Release 0x59A990`, `LotGraph_Build 0x63CB90` (D4 stops a clone run before it) and `ApplyPendingUpdates 0x82C420` (gated on `P+0x10E`, which the cut clears in `PcPrepare` before the P bytes are taken) = **1,107 functions**; with every resolved target of docs/data/routing-indirect-sites.csv added (an upper bound, like docs/101 D+V) = **2,065**. The container fields come from the constructors: world `0x82F910` (0xA00), G `0x671E30`, W `0x657C50` / dtor `0x657A80`, P `0x62E860`; each container is named by its allocator tag. Each byte-copied container was then checked for (1) any instruction in the closure with its displacement, (2) any call in the closure with its address as `this` (`lea` scan), (3) its writer functions and whether they are in the closure. Classes: **(a)** private to the copy, **(b)** shared and only read (or not reached) in a clone run, **(c)** a live or shared container the clone run can write, grow or free.

| Object, field | What it is | Class | Evidence |
|---|---|---|---|
| world `+0x00..+0x53`, `+0x968..+0x983` | tuning floats, flag bytes | a (bytes) | ctor; closure reads `+0x96C`, `+0x974..+0x97E`, `+0x980`, `+0x988/+0x98C` only [verified scan] |
| world `+0x54` R | table and records from the P3 image; the rest of R (component data) byte copy | a / b | P3 image (§14); no write to R's other fields in the closure [inferred] |
| world `+0x878`, `+0x898`, `+0x8B8`, `+0x8E8` hashes; `+0x8D8`, `+0x908` vectors; `+0x948..+0x958`; object `+0x990` | PersistentLotRoutingData, mLotDirtyStateMap, FootprintsBeingEdited (the lock-key IC's map, docs/101 §6), TerrainPaintBrush..., TerrainTypeTraversalCost, mTerrainTypeNameMap | b (not reached) | no instruction with these displacements in either closure [verified scan]; writers `0x829D50`, `0x82B590`, `0x82CA10` not in the closure [verified] |
| world `+0x918` lock, `+0x95C` P, `+0x960` W' | | a | §21.1, §21.13 |
| world `+0x964` (= W `+0xC`, FindClosest `+0xF4`) | live world-manager-like object (world origin `+0xB4/+0xB8`) | b | read by `0x66D850`, `0x656550`, `0x6580F0`; `Route_PlanLocked` hands it to the job ctor `0x819D50`, which stores it raw (`0x819D61`, no AddRef) [verified]; no write found [inferred] |
| G `+0x1C` cells, `+0x39C` body table, `+0x7B0` passability maps | load-time state | b | written only by a G build (`0x6734A0`, `0x82A030`: not in the closure [verified]) |
| G `+0x2C`, `+0x48` shoreline trees | | a | re-made per acquire (0.32.0) |
| G `+0x64` lotInternalShorelineMaps tree | byte copy: anchor points at live nodes | b (not reached) | no reader in the closure [verified scan of the water-grid functions]; the copy must re-make it if a reader joins |
| G `+0x80`, `+0x174`, `+0x268` fixed vectors | byte copies pointing into the **live** world's inline buffers | b (not reached) | read by the G builder `0x672480` only (docs/100 §2), not in the closure [verified] |
| G `+0x35C` blockedNodeMap | private buckets and nodes (RpAlloc), next-resize word `+0x374` from live | a, **c for our memory** | erase `0x66F6D0` (from `0x62D9F0`) EA-frees a node out of our RpAlloc block; insert `0x636BF0` may rehash and EA-free our buckets [verified disassembly] |
| G `+0x79C` | the **live** P | b (not reached) | no `+0x79C` access in the closure [verified scan] |
| G `+0x7C0` high-cost maps | | a | §21.1 |
| G `+0x7D0` highCostFootprints tree | byte copy: the anchor's root is a **live** node | **c** | its only closure reader `0x670510` finds the (owner, footprint) node through `0x66F390`, clears its cells, unlinks it with the game's `0x4E0E20` and EA-frees the node and its cell vector [verified]: on the copy that is a live node freed by the worker |
| W' `+0` vtable, allocator tags, container name | static | b | ctor |
| W' `+4`, `+8`, `+0x10`, `+0x14`, `+0x18`, `+0x88..+0x9F`, `+0xC0`, `+0xE0`, `+0xFC`, `+0x11C..+0x197` | | a | §21.13 (0.32.0, 0.32.2) |
| W' `+0xA0` group hash | private (RpAlloc) | a | writers `0x656120` / `0x656150` only from `ApplyLotUpdate 0x82B590` / `LoadLotData 0x82CA10`, not in the closure; its clear `0x7D3AF0` is in the closure only on other objects (`0x62B930`, locals of `0x63E340`, `0x63EC40`) [verified call sites]; readers `0x653200` |
| P `+0x24` map, `+0x48` mLotRoutingDataMap, `+0xBC` mpSearch | | a | §21.1 |
| P `+0x30`, `+0x3C` pending insert / remove maps | live | c, fixed in 0.31.4 | deferral stop (§21.11) |
| P `+0x68` mLevelDefaultsMap | byte copy: live nodes | b (not reached) | read by `QuadTreeBuild` inside `LotGraph_Build` (D4 stop); no `+0x68` container call in the closure [verified `lea` scan] |
| P `+0xCC` string tagged "Routing/PathPlanner"; `+0x88..+0xA4`, `+0xC0..+0xC8` | byte copies | b [inferred] | no container call on them in the closure [verified `lea` scan]; what the words hold not followed |
| P `+0xDC` mHangingFootprintMapGrid | private deep copy (RpAlloc records) | a, **c for our memory** | `0x62D9F0` erases records (`0x62C1C0`, EA free), `0x636BF0` inserts [verified] |
| P `+0xEC` mHangingFootprintIndexLookup | byte copy: **live** nodes | **c** | `0x62D9F0` finds its key (`0x6643E0`) and erases the entries (`0xA7E3B0`, EA free); `0x636BF0` inserts [verified calls; `ebx` = `P+0xEC` from `0x62DA2D`] |

**How a clone run could reach the (c) rows.** `0x62D9F0` and `0x670510` are in the closure through one chain only: `LotPlan_Inner` → unpin `0x63AF30` → `0x639A80` → `0x635EE0` (once per 8-byte id in the lot graph's pending removes `+0x64`) → `LotRouting_RemoveObjectFootprints 0x635700` → `0x62D9F0` → `0x670510` [verified chain, both closures]. The acquire refuses a clone lot whose `+0x64` is not empty (H20c), and no closure function appends to `+0x64` (its filler `LotRouting_RemovePortals 0x6399E0` is not in either closure) [inferred]. So the four (c) rows were latent, not the cause of a seen crash. The writers `0x636BF0`, `0x6733C0`, `0x82B590`, `0x829D50` and the G builds are not in either closure.

**Fixes (0.32.3).**
1. **Lazy stop on the world-level writer leaves.** P1's stubs already sit at the entry of every one of them (`kSn`: `RemoveLot 0x829D50`, `ApplyLotUpdate 0x82B590`, `AddHangingFootprint 0x636BF0`, grid remove `0x62D9F0`, `MarkFootprintPolygon 0x6733C0`, water grid mark `0x670510`, the five G-build call sites), and P4 needs `[RouteSnap]`, which installs them. In a clone run `SnEnter` now calls `P4Lazy()` before the original runs (the D4 stop: the run ends as "lazy", the clone is discarded, P4 stays on; first 8 logged with the site name). This covers every (c) row above, ours and live, and any future path into them. No new hook site.
2. **The copy's highCostFootprints tree is empty.** `PcWxApply` self-links the copy's anchor `G+0x7D4` and sets the size `+0x7E4` to 0 at every acquire, so no byte-copied pointer into the live tree is left in the copy even if a stub is missing. Cost: a removal the clone run would apply is not applied to the copy's high-cost cells (a shadow difference, not a crash); with fix 1 such a run stops first anyway.

**Checks [offline].**
- `steerro-test` K6, seeds 1-2 and 2-3 x 3000, new step after every acquire, with the live pages `PAGE_NOACCESS`: the lot-exit masks `0x64FEA0` on W' with `RoutingWorld_Get` = the copy (masks and `+0x124` as the world bytes give them), the ObjectFootprints fill `0x6580F0` on W' for every chunk whose type-0x0E first-neighbour chains close (325 / 364 fills, 52 / 130 points, each list starting at a type-0x0E waypoint of the chunk with its chain length), the highCostFootprints erase `0x670510` on the copy's G with the key of a node the live tree holds (3 live nodes on guarded pages: the live tree keeps 3, the copy's stays empty), and `SnEnter` in a clone run on all 11 world-level leaf sites (each raises the lazy stop): no access, 286 stops per seed pair. **Negative check:** without fix 2 the erase reads the live node and K6 fails (`K6 FAIL (I-94-231): highCostFootprints erase 0x670510 on the working copy touched live memory`). The earlier K6 lines are unchanged (1,664 / 1,664 plans, 576 / 576 ties, 2,981 / 2,874 guarded runs); no `K3 WARNING` or `K6 WARNING` line.
- `build.cmd` selftest ok; `node tools/hook-sites.ts --check` 0 missing; `node tools/check-docs-code.ts`.

**Still not run offline.** The planner `0x65E0D0` itself and the parts of it that need the world manager, terrain or lots: lot lookups `0xC68990` and terrain heights `0xC6A540` / `0xC6A250` at its start, the closest waypoints `0x65BB90` (through `0x6595B0`: 306 functions with physics and lot queries), the lot legs (`LotPlan_Inner`, `LotSearch_Entry 0x640E00`), the BestLotEdgePortals sets (`0x65BC20`, `0x6552D0`), lot exits `0x654CC0` and the water path `0x671930`. The steerro fake world has no world manager (`[0x11ECBC4]` = 0) and no terrain; those are covered by the static sweep above and the live `snap-p4` runs.

**Run.** As for 0.32.2: park this build as `game-copy/ts3native.asi.snap0323`, point `snap-p4.json` at it, BP then IP 2x each. New pass item: `P4: ... in a clone run (byte-copied world containers): run stopped` lines should be 0 (each one is a path the sweep says is unreachable; the run is safe either way).

**Effort (hours, Claude):** closure and scans ~1.5, container layouts and writer reads ~0.75, fixes and K6 step ~1, docs ~0.5: **~3.75 h**. Left: the `snap-p4` runs (BP, IP; ~13 min each).

#### 21.13.2 Room lists in a clone run: crash H (0.32.7)

> **Changes 2026-10-19:** new subsection. Crash H (docs/67 §10, ledger docs/51 §114): `bp-snap-p4` on 0.32.4 faulted in EA's free at plan 5 and then hung. Fixes in `replay.cpp` (`RpRoomListsCopy`) and `p4.cpp` (`P4EaHeapUnlock`), steerro-test K7; ts3native **0.32.7**, counters v57. Not run.

The §21.13.1 sweep counted the clone's lot records as private (class a). Two lists of a room record are not, because the clone run writes them: `RoomGraph_FirstUse 0x63D2F0` builds any room whose built byte is 0 (never built, or reset by `0x630F70`), and the cut (`PcPrepare`) builds only each lot's outside room. The build empties `+0x24` (u16 portal indices) and pushes into it (`0x5D1D60`), frees each `+0x34` element's buffer (`0x61EE20`; `+0x34` is a vector of 16-byte vectors of 8-byte entries, I-94-133 refuted), resizes `+0x34` (`0x622A30`) and pushes into its elements (`0x6202E0`) [verified disassembly]. With the 0.29.0 flat copies the grow EA-freed our `RpAlloc` block (crash H) and the clear EA-freed the live room's inner buffers. Since 0.32.7 both levels are the clone's own EA blocks (class a again), freed with EA's free in `RpLotFree`. `LotGraph_Build` on a clone lot stays a D4 stop (gate site 3); the room portal vectors `+4` / `+0x14` stay `RpAlloc` copies, written only there (I-94-251). Also from crash H: a fault inside EA's alloc or free leaves its heap lock held after `P4Guarded`'s unwind; `P4EaHeapUnlock` releases it.

### 21.14 First G compares on 0.32.8, the `0x7CDAA8` clone-run fault and the refusals (0.33.1)

> **Changes 2026-10-19:** new subsection. Source: `bp-snap-p4` on 0.32.8, run of 11:47 PHT (`probe-out/queue/snap-p4-2026-10-19-bp-snap-p4-0347-*`; the queue's `-native.json` is the 12:02 run's, with no `after` block, so no counter split for this run). Code: `p4clone.cpp`, `p4.cpp`, `replay.cpp`, `ts3native.cpp` (`AsyncJob::p4Why`), `selftest.cpp`, `tools/harness/shadow-compare-report.ts`; ts3native **0.33.1**, counters v61 (no new field). Ledger docs/51 §118. Offline only; not run.

**First compares [measured].** 4,001 records (BP, search G, all IC `Plan`, epoch 2 throughout): **1,931 compares, all M0** (no M1, M2, M3, M5); job time 3,187 ms against the game's 4,357 ms for the same plans (p50 324 / 324 us, p95 7,090 / 11,190 us). G4 fails on two counts only: 1,931 compares (< 10k) and M4 51.7%.

#### 21.14.1 The fault at `0x7CDAA8` (plan 4924): a freed polygon set behind the grid copy

Read of address `0xC` at `0x7CDAA8`, the first load of the segment-intersect helper `0x7CDAA0` [verified disassembly]. Its caller `PolySet_SegmentIntersects 0x67B190` walks a polygon set (16-byte polygons, each `{begin, end, cap, allocator}` of 8-byte points) and passes `begin + i*8` of the current polygon; the fault registers say that polygon (at `esi = 0x9AD2C000`, page aligned) had begin 0 and an end giving `ebx = 0xF5159732` points, i.e. not a polygon. The set came from `RouteCost_Dispatch 0x627780` (return `0x627B91`; `this` = P, the clone's), which walks P's footprint grid `+0xDC` and hands each record's `+8` to `0x67B190`; the stack (`0x67484E` -> `0x627780`, `0x6762B9` world A\*, `0x674250` cost mode, `0x65F80E` planner) is the world search's cost function on the working copy [verified static].

Cause: `PcGridCopy` copied each grid record flat (0x50 bytes, I-94-131) and so kept the record's `+8` polygon set, an owned vector in the record, pointing at live memory. The sim frees that set with its record (footprint remove / re-add, which the clone run does not stop: those writers take the live `+0x918`, not the copy's) [record ownership inferred; the fault values fit a freed and reused block]. Offline the segment test never reached a polygon (docs/94 §13.3 K6: `[0x11ECBC4]` = 0 answers "clear"), so neither K6 nor selftest could see it. The world manager the test reads (`[0x11ECBC4]`, terrain and sea level `0xC6A250` / `0xC61670`) stays live by design (§21, load-time state).

Fix (0.33.1): `PcPolyCopy` deep-copies both levels of every record's polygon set into the grid's arena at the cut (sim, `+0x918` held); a set with a broken header (end before begin, odd sizes, > 4,096 polygons or > 65,536 points) fails the copy, so the cut is refused (`nover`, sub `copy`) and never half live. Selftest `TestPcGridPoly`: live sets scribbled after the copy, the copy intact; a broken set refuses. Not a lazy stop: with the copy there is nothing absent to stop on.

#### 21.14.2 Refusals by kind [measured, our code]

| Kind | Records | What triggers it (code) | Read of the run | 0.33.1 | Answer could differ? |
|---|---|---|---|---|---|
| `nover` | 873 | `PcCutFn` at the job's START returns 0: (a) `AsyncBusy()`, a job queued or running; (b) no clone (`!g_rpHave`, `g_rpNeedEpoch`, nothing published); (c) pending portal changes (H20c); (d) a P3 cut or snapshot copy failed | streaks up to 41; 60 clone rebuilds asked by `replay.cpp` line "map resync" (60 of 63 builds), each ~170 ms on the sim; 8 logged misses, all a child footprint `0xFEBF90` whose live FME now points at a footprint the clone never copied ("clone copy: none") on a lot no batch rebased | (b): **soft resync**, below; (a) kept; `sub` names which | (a) yes: the cut would wait for the running job's `+0x918` on the sim and its lazy writes land between START and its plan; (b) no once rebased |
| `mat` | 620 | `PcAcquire`: (a) no clone or `g_rpNeedEpoch`; (b) the consumer did not reach the cut's position within 50 ms; (c) H20c on a clone lot; (d) the working copy failed | 420 of 620 followed by a newer cut, streaks up to 17, clustered with `nover` around rebuilds (consumer busy freeing a ~40 MB clone and applying the new one) | (a) fewer rebuilds; (b) a Mode=1 shadow waits up to 250 ms, ending early when a live job queues; P5 keeps 50 ms (its wait is inside the live job) | no: the same exact position is required |
| `epoch` | 409 | `P4Shadow`: epoch moved, `rtBusy` / `rtClosing`; `PcAcquire`: the cut was replaced by a newer one, the consumer passed it, or the epoch / active lot moved (I-94-87) | epoch was 2 in every record; 276 + 2 followed by a newer cut on the next plan: the next job's START cut replaced this job's cut before its shadow acquired (every cut pushes SYNC / AUDIT records, so versions always differ) | **two cut slots**: the newer cut goes to the other slot, the hold stays on the older one until its shadow ends (release, refusal or `drop`), then moves on; an older hold its job never reached (> 1 s) is replaced as before | no for "replaced" (each job compares at its own cut); yes for moved epoch / active lot: kept |
| `capture` | 166 | `P4CaptureAnswerRaw` past `kP4Paths` = 16 (all 166 had exactly 16 paths in the game's answer) | long multi-portal plans (median game time 18 ms) | `kP4Paths` 64 | no (capture size only) |
| `door-over` | 1 | more than 128 door answers in one live plan | — | `kP4Doors` 512 | no |
| `fault` | 1 | §21.14.1 | — | fixed | — |

`capture` records with `ver` 0 (35) were also cut refusals; the first reason wins.

**Soft resync (`replay.cpp`).** `RpMapResync` used to stop at the first live map node without a clone partner and ask for a whole rebuild. Now it goes on to collect the clone lots that hold every unmatched node's Q (up to 16; equal entry counts only). If each miss has such a lot, the consumer forces those lots (the same `g_rpForce` list `PcRelease` uses for dirty lots) and marks the clone stale; P4's acquire refuses while stale (`mat`, sub `stale`, `snPcRefused[7]`). The next cut's batch rebases the forced lots from live, and a resync that then matches every node clears the flag. A miss on a node of no clone lot, a clone with extra nodes, or the fourth soft try in a row rebuilds as before; a new clone (RP_EPOCH) clears it. Selftest: an unrecorded footprint swap on a lot-0 FME, then a lot-1 change: one `mat`/`stale` record, no rebuild, the next job M0. The root cause (which writer re-points a child FME's footprint without a record) is open (I-94-302).

**Kept on purpose.** `nover`/`busy`: a cut on the worker while a job runs would read non-routing state the sim writes at the same time (the D2 handshake only covers clone runs), and a sim cut would wait for the job's `+0x918`. P4Shadow's dropped shadows (`snShadowBusy`, no record) stay: the shadow never delays a queued live job.

**Record field `sub` (v3, additive).** For `nover`, `mat` and `epoch`, `"sub"` names the check: `busy`, `off`, `portal`, `noclone`, `p3`, `copy`, `timeout`, `stale`, `passed`, `replaced`, `moved`, `shadow`. `shadow-compare-report.ts` prints an "M4 by refusal" line (kind/sub, most first). The 0.32.8 run has no `sub`, so the split above is read from record order and the log.

**Expected next run [inferred].** `capture`, `door-over`, `fault` near 0; `epoch` down to the moved-epoch share; `nover` / `mat` down by the rebuild share if most misses are soft. Left: `nover`/`busy` (back-to-back jobs). Whether M4 drops under 5% depends on that share, which the new `sub` field measures; if `busy` dominates, the next step is a worker-side cut under the D2 handshake (design, not built).

**Checks [offline].** selftest ok (`TestPcGridPoly`, `TestPcTwoSlots`: two slots, drop, stale hold replaced, soft resync; H20c records carry `sub` `portal`); steerro-test seeds 1-2 x 3000 ok, no K3/K6/K7 WARNING; `hook-sites.ts --check` 0 missing; `check-docs-code` ok; report self-check ok.

**Run.** Park `out/ts3native.asi` as `game-copy/ts3native.asi.snap0331`, point `snap-p4.json` at it, BP then IP. Pass: no `P4 FAULT`, `map resync: ... forced` lines with few `clone built ... asked by replay.cpp` lines, "M4 by refusal" without `capture`.

**Effort (hours, Claude):** fault read and fix ~1, refusal analysis ~1, two slots + wait + sub ~1, soft resync + tests ~1, docs ~0.5: **~4.5 h**. Left: one `snap-p4` BP run (~13 min) and IP.

### 21.15 `bp-snap-p4` on 0.33.1: a routing-lock hang, the first M2, `mat`/`timeout` (0.33.2)

> **Changes 2026-10-19:** new subsection. Source: `bp-snap-p4` on 0.33.1 (log first line `ts3native 0.33.1 2026-10-19 12:56:59`, `probe-out/queue/snap-p4-2026-10-19-bp-snap-p4-0456-*`). The harness killed the game after 4.6 min (heartbeat frozen, no xcpt). Code: `p4.cpp`, `p4clone.cpp`, `replay.cpp`, `snap.cpp`, `ts3native.cpp`, `selftest.cpp` (`TestPcThreaded`), `shadow-compare-report.ts`; ts3native **0.33.2**, counters v61 (no new field). Ledger docs/51 §119. Offline only; not run.

**Records [measured].** 96 records, 58 compares: M0 57, **M2 1**; M4 38 (`mat`/`timeout` 24, `nover`/`busy` 13, `nover`/`noclone` 1). The log has 2 clone rebuilds right before the hang, both requested by the "map resync" fallback. 8 logged resync misses are all child footprints `0xFEBF90` with "clone copy: none". Then the lines `route async: lock 1FFD9298 busy for 2 .. 62 s during the job of route 254B12BF, still waiting`. The sim thread waits in `LockAcquireAsync` for the routing lock `+0x918` while a job is queued or running.

#### 21.15.1 The hang: who could hold `+0x918`

The log does not name the holder: the 0.33.1 watchdog line printed no owner. Read of our source [verified]:

- The threads that take `+0x918` in our code are the route worker (the job, from `LockAcquireHook` to the release before J_DONE), the sim (its own work, `PcCutFn` at START) and the replay consumer (`RpDrainBody`, per apply round).
- The shadow runs after the job's release and takes no game lock. Neither the two-slot hold nor the soft resync's stale flag nor the 250 ms acquire wait holds a game lock. Each is a flag or a bounded wait.
- One wait could combine with a game lock. The consumer held `g_rpUse` while it waited, with no limit, for `+0x918`. `PcAcquire` then waited for `g_rpUse` with no limit. If a thread held `+0x918` while it waited for `g_rpUse`, neither lock would ever be released. P5 is such a thread, because it acquires inside its job with the lock held. A worker that leaves a job with the lock still held is another.

Offline reproduction (`TestPcThreaded`, new): real threads for the sim, the worker and the replay consumer, with `+0x918` as a real CRITICAL_SECTION inside the fake world. The test runs 400 jobs with sim writes during each job, and every 7th job keeps the lock through its shadow.

- 0.33.1's locking (patched back for one build) did **not** hang. The shadow's wait for the consumer timed out first, because the consumer cannot advance while the job's lock is held.
- So the 0.33.1 hang is **not reproduced offline** with our locks alone. The holder is a thread or a game lock outside the fake world [open, I-94-310].

Changes:

1. The consumer only tries `+0x918` (deadline 0) while it holds `g_rpUse`. If the lock is busy it lets go of `g_rpUse`, sleeps 1 ms and retries. The "switched off" clone drop does the same.
2. `PcAcquire` tries `g_rpUse` and the cut lock until the same deadline as the consumer wait: 250 ms for a shadow, 50 ms for P5. At the deadline it refuses `mat` with sub `lock`. No wait in a P4 acquire is now unbounded.
3. Watchdog: `P4Shadow` refuses (`other`, sub `held`, logged 8 times) when the worker still owns the live routing lock. The CRITICAL_SECTION owner at `+0x918` is read through `0x11D9128`. So a shadow never runs with the game's lock held.
4. Diagnostics: the 2-second "lock busy" line now names the lock's owner thread, the worker's and the consumer's thread ids, the last gate acquirer (`rgOwnerTid`), the async state, a worker phase (1 job, 2 shadow, 3 consumer wait, 4 lock tries, 5 clone run, 6 release) and a consumer phase (1 `g_rpUse`, 2 applying, with the record type in bits 8-15). The next hang names its holder.

Not done: a timed abort of a clone run that is already running. It is game code, has no wait of ours in it, and cannot be stopped safely from outside.

#### 21.15.2 The M2 (plan 78): a stale copy, not a clone fault

- The first 10 subpaths of the two answers are equal (types, objects, lengths, nodes).
- From subpath 10 on, the game goes through door `0x285900362D9533C0`; the copy goes through door `0x6C1100337D22F4D0`, which is 1.27 shorter (42.88 against 41.61).
- `nr` is 0, so no non-routing family wrote in the window.

The clone is exact at the cut, but the job's live plan runs later: queued behind the sim, after `LockAcquireHook`. Routing writes between the START and the live plan are in the live world and not in the copy. Examples: a footprint added in the doorway, a lot or tree update. The copy then plans on an older world. 0.33.1 had no marker for this window, and the record's `"stale"` was always false. The cause is inferred: the run kept no write count. The threaded test shows the shape: with sim writes between START and the live plan, the mismatches appear, and each one is marked stale (138 of 400 jobs), with M1-M3 at 0.

Fix (0.33.2):

- `snap.cpp` counts every recorded routing write (`g_spWrites`: writer leaves and lot / epoch world events). Clone runs and the replay consumer are not counted.
- The START stores the count after the cut (`AsyncJob::p4W`). `P4LivePlan` compares it when the job holds the lock. A difference sets `"stale": true`.
- A mismatch with stale is M5 (time skew, as with `nr`), not M1-M3. Equal answers stay M0.
- `shadow-compare-report.ts` now classifies the same way: stale only turns a mismatch into M5.
- P5 keeps its own `m2Stale` fallback.

#### 21.15.3 `mat`/`timeout` (24)

These are not the hang's kin [measured]:

- Each one is a bounded wait in `PcAcquire`: 250 ms, or the early end when a live job queues.
- They fall in plans 27 to 120, around the clone rebuilds, before the hang. No record was written during the hang.
- 18 of 24 are followed by a record of the next plan, so a job queued during the wait. Most are the queued early end, the case the shadow gives up for a live job.

0.33.2 splits the sub-check into `queued`, `timeout` and `lock`. The queued case stays refused, because a shadow never delays a live job. The consumer no longer holds `g_rpUse` while it waits for the routing lock, which removes one source of acquire delay. The rest needs the split from the next run.

**Checks [offline].** selftest ok (`TestPcThreaded`: 400 threaded jobs, no hang, M1-M3 0, stale M5, held refusals); steerro-test seeds 1-2 x 3000 ok, no K3/K6/K7 WARNING; `hook-sites.ts --check` 0 missing; `check-docs-code` ok; report self-check ok.

**Run.** Park `out/ts3native.asi` as `game-copy/ts3native.asi.snap0332`, run `snap-p4.json` BP. Pass: no hang. If the game hangs, the lock-busy lines name the holder and the phases. The `"stale"` field marks M5 instead of M2. Read the "M4 by refusal" line for `mat`/`queued` against `mat`/`timeout`.

**Effort (hours, Claude):** log and record reads ~1, lock analysis ~1.5, threaded test ~1, fixes and diagnostics ~1, docs ~0.5: **~5 h**. Left: one `snap-p4` BP run (~13 min).

#### 21.15.4 Flaky `TestPcThreaded` and the live watchdog (0.33.3)

On master af8b44c, `TestPcThreaded` failed 2 of 4 runs with about 2-3 shadows per job and almost all of them refused "held" (e.g. 1,346 shadows, 1,344 held, M0 0).

**Cause: a bug in the test [verified].** An earlier replay test closed `g_rpEvent` and left the old value in the variable. `TestPcThreaded` kept that value and created its own `g_stGo`, and Windows recycled the closed handle value for it. So the consumer and the test worker shared one auto-reset event:

- Every consumer wake-up (`PcAcquire`'s `SetEvent`) ran the last job again on the worker.
- Its job number was the same each time. When that number was a multiple of 7 (a "keeps the lock" job), every repeat was a "held" refusal.
- The main thread's go signal could reach the consumer instead of the worker.

**Fixes (selftest only):**

- The earlier test sets `g_rpEvent` back to NULL after closing it.
- `TestPcThreaded` makes two separate events of its own and restores the old value at the end.
- The test worker runs only when a job is queued.
- The asserts are exact: one shadow per job, and as many "held" refusals as jobs that kept the lock.

Result: 42 runs passed, each with 400 shadows and 57 "held".

**Separate, not reproduced:** 4 of 12 runs started right after the 0.33.3 build exited `C0000005` before printing anything. The next 30 runs did not reproduce it [open, I-94-315].

**The live watchdog does not starve [verified, our source].** `ServeAsync` releases the job's routing lock (`LockReleaseHook(j->lock)`) before it sets J_DONE and calls `P4Shadow`. The IC's own nested takes of that lock are balanced inside the job. So in play the worker owns `+0x918` at shadow time only after a real leak. That is the case the watchdog exists to refuse, and the sim would hang on that lock anyway. The lock is the game's critical section at `+0x918`, the same object `PcAcquire` replaces in the copy.

ts3native **0.33.3** (only the version string changes in the DLL). Checks: selftest 42 passing runs (the 4 early exits above aside); steerro-test seeds 1-2 x 3000 ok, no K3/K6/K7 WARNING; `hook-sites.ts --check` 0 missing. **Effort:** ~1 h.

### 21.16 The replay consumer's long `+0x918` holds, the repeated M2, parked shadows (0.34.3)

> **Changes 2026-10-19:** new subsection. Source: `bp-snap-p4` on 0.33.3 (log first line `ts3native 0.33.3 2026-10-19 14:08:21`, `probe-out/queue/snap-p4-2026-10-19-bp-snap-p4-0608-*`) and `ip-snap-p4` on 0.33.3 (14:20:37, `...-ip-snap-p4-0620-*`), as forwarded. Code: `replay.cpp`, `p4.cpp`, `p4clone.cpp`, `ts3native.cpp` (`ServeAsync` idle hook), `optsinit.cpp` (new), `ts3native.ini`, `selftest.cpp`, `steerro-test.cpp`; ts3native **0.34.3** on master 0.34.2 (P5b gates). Counters unchanged (v63). Ledger docs/51 §124. Offline only; not run.

**Results [measured].**

| World | Compares | M0 | M2 | M5 | M4 | M4 by refusal | End |
|---|---|---|---|---|---|---|---|
| BP | 1,621 | 1,620 | 1 | 0 | 39.6% | `mat`/`queued` 689, `nover`/`busy` 234, `nover`/`noclone` 88, `mat`/`timeout` 49, `mat`/`stale` 2, `mat`/`noclone` 1 | recovered after a 28 s routing-lock hold |
| IP | 585 | 585 | 0 | 1 | 42% | `mat`/`queued` 322, `mat`/`timeout` 68, `nover`/`busy` 38, `mat`/`stale` 3, `epoch`/`replaced` 1, `lazy` 1 | killed at 9.7 min during a routing-lock hold (no xcpt) |

There were 0 P4 faults. These are the first IP compares.

#### 21.16.1 The consumer's long holds: a quadratic batch apply

The 0.33.2 lock-busy line named the holder in both worlds: `owner thread` = `replay consumer`, `last gate acquirer` the same, `replay phase 0x402`. Phase 0x402 means applying a record of type 4, `RP_LOTS`: a lot rebase batch (`RpApplyBatch`) under `+0x918`. Both holds (BP 28 s, IP 8 s and more) came right after a clone rebuild or a soft resync that forced whole lots (BP: "5 lot(s) forced", IP: "1 lot(s) forced ... try 2").

Cause [verified, our source]:

- For every footprint copy the batch replaces, `RpApplyBatch` calls `RpRetire`, and `RpRetire` calls `RpRepin`. `RpRepin` walks every slot of the clone's footprint table (~130k on BP, about 74k footprints) to re-point own-block children.
- A batch with F replaced footprints therefore walked F x ~130k slots, holding the routing lock. Forced lots bring thousands of footprints each.
- The same batch has already re-pointed those children in one pass before that loop, keyed by the batch's own table. The per-footprint walk found nothing to do.

Fix:

- The batch passes `repin = false` to `RpRetire`. The single-record path (`RpFpUse`, one insert) keeps the walk.
- selftest asserts that a forced-lot batch makes no `RpRepin` walk (`g_rpRepinScans`).
- Watchdog: any record whose apply takes over 100 ms is logged (16 lines) with its type and batch size.

Not built: slicing one batch over several holds. With the quadratic walk gone, a batch is one table pass plus the lots' own copies, which is milliseconds on BP sizes [inferred from the code; the next run's 100 ms lines will show it].

**The consumer's lock order (0.34.3).** 0.33.2 made the consumer only try `+0x918` while holding `g_rpUse`. The sim and the jobs hold `+0x918` most of the time, so the consumer fell behind. The threaded selftest shows the effect with back-to-back jobs on 0.33.2's order: almost every shadow found the consumer short of its cut, giving `mat`/`queued` and `timeout`, the 0.33.3 refusal pattern. Now the consumer lets go of `g_rpUse`, waits for `+0x918` holding nothing of ours, then tries `g_rpUse`. If a clone run took `g_rpUse` meanwhile, the consumer releases `+0x918` again and waits for that run to end. No thread waits for a lock while holding another of these two in the opposite order:

- the shadow acquire only tries both locks;
- P5 acquires inside its job and only tries `g_rpUse`.

So the no-hang guarantee of §21.15 stands. In the same test the consumer now keeps up: 400 of 400 back-to-back jobs give records, all M0.

#### 21.16.2 The M2 (BP plan 55): the same answer pair as 0.33.1's plan 78

Plan 55 on 0.33.3 has the same goal point (1261.20, 68.38, 1758.27) as plan 78 on 0.33.1:

- The game goes through door `0x285900362D9533C0` (lot `0x28590036...`).
- The copy goes through door `0x6C1100337D22F4D0` (lot `0x6C110033...`), 1.82 shorter (33.29 against 31.47), and ends at goal record 16 instead of 15.
- `"stale": false`, `nr` 0.

The same pair in two runs, with no routing write in the window, is not copy staleness. §21.15.2's reading of plan 78 is withdrawn (I-94-312 refuted). It matches I-94-322 [inferred]: the world A\* costs read the options' goal hub `+0x34`, unset for an open-ground goal. The job's live plan (from `CallIc`) and the shadow's clone run (from `P4Shadow`) run on the same worker with different stack histories. Not verified: whether this goal record is on open ground.

Fix, built and **off by default** (`[OptsInit] Enabled=0`, for a decision):

- `optsinit.cpp` detours the options ctor `0x652BF0` (5 bytes `xorps xmm0,xmm0; mov eax,ecx`; docs/68 row) and sets `+4` and `+0x34` to 0 before it runs. 0 is what K8's cleared stack gives, where all plans matched live against copy. The ctor and the planner still set both references for a start or goal on a lot.
- This is a real uninitialised read in the game, so the patch can change the game's own path where the stack held a hub. Right before the ctor call, the planner sets four local word pairs to 0 (`0x65E82F`..`0x65E83E`); that these are hub references is inferred. `0xFFFFFFFF` (the ledger's first idea) could equal a "no hub" node id, so it was not used.
- steerro-test K8 now also runs every request with the copy side keeping its stack history and the live side cleared, without and then with the patch. With the patch, 0 of 640 plans per seed differ (asserted). Without it, also 0 here: the fake world's histories did not reproduce the shape this time.
- **Decision for Rodney:** run `bp-snap-p4` with `[OptsInit] Enabled=1`. If the plan-55 pair goes away, I-94-322 is the cause. Then decide whether to ship the patch on.

#### 21.16.3 `mat`/`queued`: parked shadows

The shadow gives way when a live job queues: at J_DONE, or while its acquire waits for the consumer. Two changes:

1. **The consumer keeps up** (§21.16.1). Most `queued` refusals were the acquire waiting for a consumer that could not get `+0x918` in time.
2. **Parking.** If a live job is queued, one shadow is parked instead of dropped: the job's captured state (arguments, door answers, live answer, its private buffers) moves aside and its cut stays held. It runs before the next job's own shadow, or from `ServeAsync` when nothing is queued. The compare is unchanged: the copy at the job's cut against that job's live answer. A newer job that needs to park displaces the older parked one (dropped, no record), because the older one's held cut would keep the consumer behind the newer one.

Cut slots go from 2 to 3. The hold is on the oldest pending cut (ordered by a cut sequence, since `GetTickCount64` has 15 ms steps). A cut older than `kPcPendMs` (1 s) no longer counts as pending.

Shadows still never delay a queued live job. A parked shadow runs only when nothing is queued. Every 500th parked run logs "P4: N shadows parked ..., M run later".

**Checks [offline].**

- **selftest:** 5 of 5 runs ok, via `Start-Process` (the 0.33.3 early-exit open item, I-94-315, did not recur).
- **`TestPcThreaded`:** the serial phase ran 400 jobs, 57 refused "held". The back-to-back phase ran 400 jobs: 400 records, 0 busy drops, 1-8 parked and all run later, all M0, M1-M3 0, no hang.
- **steerro-test seeds 1-2 x 3000:** ok, no K3/K6/K7/K8 WARNING. One of five runs crashed after section H (`C0000005` in the test image) while two seeds ran at once. 3 separate reruns passed.
- **`hook-sites.ts --check`:** 0 missing (453 addresses).
- **`check-docs-code`:** ok.

**Run.** Park `out/ts3native.asi` as `game-copy/ts3native.asi.snap0343`, run `snap-p4.json` BP and IP. Pass:

- no lock-busy lines owned by the replay consumer;
- no "applied in ... ms under the routing lock" lines above a few hundred ms;
- "M4 by refusal" with `mat`/`queued` and `mat`/`timeout` far below 0.33.3's.

Then one BP run with `[OptsInit] Enabled=1` for the M2.

**Effort (hours, Claude):** log reads and the holder ~0.75, the quadratic walk and fix ~0.5, consumer lock order ~0.75, parked shadows and three slots ~1.5, OptsInit and K8 ~1, threaded tests ~1, docs ~0.5: **~6 h**. Left: `snap-p4` BP and IP (~13 min each) and the OptsInit BP run.

### 21.17 Toward G4: the two M2s, the refusals, the P3-B cut cost (0.35.2, counters v67)

> **Changes 2026-10-19:** new subsection. Sources: `bp-snap-p4` on 0.34.3 (`probe-out/queue/snap-p4-2026-10-19-bp-snap-p4-0744-*`), the `[OptsInit] Enabled=1` BP run (`snap-p4-optsinit-2026-10-19-bp-snap-p4-optsinit-0731-*`), every `snap-p4` BP shadow file of 2026-10-19 (0.31.2 to 0.34.3), `bp-snap-p3b` / `ip-snap-p3b` on 0.33.1 and 0.34.3 (logs and `-native.json`). Code: `optsinit.cpp`, `p4clone.cpp`, `replay.cpp`, `ts3native.cpp`, `ts3native.ini`, `selftest.cpp`, `steerro-test.cpp`, `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts`. Ledger docs/51 §126 (I-94-380 to I-94-386). Offline only; the game was not run.

#### 21.17.1 M2 plan 71 (BP): the copy's stack, I-94-322 [verified by measurement]

Plan 71 (start 1242.12, 72.62, 1754.48, goal 1261.20, 68.38, 1758.27) is the same request as 0.33.1's plan 78 and 0.33.3's plan 55: the goal point recurs in every BP run. All records with that goal across the day's runs:

| Build | Records (goal 1261.20 / 1758.27) | Game | Copy |
|---|---|---|---|
| 0.31.2, 0.31.4 | 2 compares | door `...2D9533C0`, 42.878 | the same (M0) |
| 0.33.1, 0.33.3, 0.34.3 (no OptsInit) | 4 compares (plans 78, 55, 61, 71) | `...2D9533C0` every time | `...7D22F4D0` every time, 1.2-1.9 shorter (M2, or M5 when `nr` was set) |
| 0.34.3, `[OptsInit] Enabled=1` | 1 compare (plan 90) | `...2D9533C0` | the same (M0; the record is `stale`, the answers are equal anyway) |

The game's answer is the same in all 8 runs, with and without the options ctor patch; only the copy changes, and only on builds whose shadow path changed (0.33.1 two slots, 0.34.1 parked shadows run from `ServeAsync`). So the copy side's stack held a hub id in options `+4`/`+0x34` and the live side's did not (I-94-322, now verified for this request). Not a clone input and not a race.

Fix: `[OptsInit] Enabled=2` zeroes `+4`/`+0x34` only when the ctor runs inside a clone run (`t_snapRun`, P4 shadows and P5 runs). The game's own plans are untouched; the copy gets what the game's stack gave in every run. `Enabled=1` (both sides) stays the stricter choice and the one that removes the game's own uninitialised read; the decision between them is Rodney's. Counter `oiClone`. Risk: a live stack that does hold a hub would now give an M2 that Enabled=1 would not; none was seen for this goal.

#### 21.17.2 M2 plan 2337 (BP, OptsInit run): open [inferred]

Short in-room path (one subpath, flags 8, `status` 2, goal tie set `[0,1]`, both answers goal index 1): game 19 nodes 2.460, copy 17 nodes 2.591. Both curve round the same obstacle near (1250.2, 1732.4) with radius ~0.4 m, on different polygon vertices from the second node on. `stale` false, `nr` 0; the request occurs once in all runs. The shape fits a dynamic obstacle that moved between the cut and the live plan without a recorded write (a Sim's private footprint or a footprint polygon refreshed in place), or a polygon cache state that differs between the copy and live. OptsInit does not touch in-room plans. The record has no obstacle data, so neither K3-K8 nor the record can reproduce it (I-94-381). Kept as one open M2 for G4; the next occurrence needs a record field with the start lot's footprint hash at the cut and at the live plan (not built).

#### 21.17.3 Refusals [measured, our code]

`nover`/`busy` (BP 842, IP 170) is `PcCutFn` at a START while any job is queued or running. In Mode=1 the worker runs each shadow after the job (state `J_DONE`), so the next STARTs queue behind it. 0.35.2 cuts when jobs are only queued (none `J_RUNNING`, the worker holds no `+0x918`): one `+0x918` try (deadline 0, no sim wait), else `busy` as before (`p4QCutMiss`). The queued jobs' writes before this job's live plan count in `g_spWrites` after the cut, so such a record is `stale` (M5), never an M1-M3. A running job and P5 (Mode=2) keep the old refusal. Counter `p4QCut`. The sim's cut cost per cut is unchanged; the number of cuts rises with the share of queued STARTs.

`mat`/`timeout` (BP 149, IP 224) is the shadow's acquire giving up after 250 ms while the consumer had not reached the cut. The P3-B logs show why: consumer holds of 100-190 ms per record (`record type 5 applied in 102-149 ms`, i.e. freeing a replaced clone, and `type 4` lot batches) after each clone rebuild. 0.35.2 lets a shadow wait until 900 ms after its cut (the hold lasts `kPcPendMs` = 1 s) while nothing is queued; the worker is idle and holds no game lock there, and a queued job still ends the wait (park). Counter `p4WaitExt`. `nover`/`noclone` and `mat`/`stale` fall with fewer rebuilds (§21.17.4).

#### 21.17.4 P3-B cut cost: more clone rebuilds, not a slower path [measured; cause inferred]

| Run | Build | Clone rebuilds (by `replay.cpp` resync failure) | Soft resyncs logged |
|---|---|---|---|
| BP 13:43 | 0.33.1 | 11 (9) | 2 |
| BP 16:09 | 0.34.3 | 51 (49) | 1 |
| IP 13:55 | 0.33.1 | 6 (4) | 1 |
| IP 16:22 (quiet machine) | 0.34.3 | 23 (21) | 0 |

Each rebuild is 165-277 ms inside a sim cut: 49 x ~190 ms over 10 min is ~15 ms/s of BP's 30.7 ms/s, and the forced and stale lots then rebase (11 ms/s, max 54.8 / 106.9 ms for a multi-lot batch). The quiet IP run (22.1 ms/s, 21 rebuilds) shows it is not machine noise. The failure is the same in both builds: a live child footprint `0xFEBF90` whose clone copy is missing ("clone copy: none"), so the rate changed, not the kind. Read of the 0.33.1 to 0.34.3 diff of `replay.cpp` [verified source]: the batch's own child re-pointing pass replaces `RpRepin` for every parent the batch replaces (same result, keyed by the parent's live object), and the consumer's lock order lets the sim cut while the consumer waits for `+0x918` between records. Neither changes the miss path; which one raises the rate is not shown by the logs, which print only the first 8 misses (I-94-384). 0.35.2 counts why each miss rebuilt instead of forcing lots: `rpHard[4]` (no clone lot holds the missed node's Q, soft tries used up, counts differ or > 16 lots, other), printed by `snap-audit-report.ts`. The next P3-B pair names the branch to fix; no behaviour change here.

#### 21.17.5 Checks [offline]

- selftest 3 of 3 ok. `TestPcThreaded`'s new queued-START phase (200 jobs, the next START waits only for a free slot) made 11-15 cuts behind a queued job per run, with 1-2 tries missed. Every job ended in a record or a busy drop (2-8 records, 192-198 busy drops: the shadow gives way to the queued job). M1-M3 stayed 0 and nothing hung.
- `steerro-test` ok. K8 `[OptsInit]` ran 180 dirty-stack plans: 0 differ without the patch, 0 with `Enabled=1`, and 0 with `Enabled=2` (copy side as a clone run, zeroings counted).
- `check-docs-code`, `snap-audit-report.ts --self-check` and `node --check tools/probe/agent.js` all ok.

#### 21.17.6 Run

Park the build as `game-copy/ts3native.asi.snap0352`. `snap-p4.json` BP and IP with `[OptsInit] Enabled=2` (or 1); `snap-p3b.json` BP and IP for `rpHard`. Pass: plan 71's goal M0; "M4 by refusal" with `nover`/`busy` and `mat`/`timeout` well below 0.34.3's; `p4QCut` > 0 and no new M1-M3; no lock-busy line naming the sim.

**Effort (hours, Claude):** M2 triage ~1, refusal changes ~1, P3-B diff and counters ~0.75, tests and docs ~1: **~3.75 h**. Left: `snap-p4` BP + IP and `snap-p3b` BP + IP (~13 min each).

### 21.18 The refusals 0.35.2 left: `noclone`, `stale`, `lock`, `lazy` (0.35.3, counters v68)

> **Changes 2026-10-19:** new subsection (lane B of three parallel lanes; lane A works on the P3-B rebuild path, lane C on obstacle data in the record). Sources: `snap-p4-2026-10-19-bp-snap-p4-0744-*` and `ip-snap-p4-0757-*` (shadow files and logs, 0.34.4). Code: `replay.cpp` (`RpAskEpoch`, the `RP_EPOCH` apply), `p4clone.cpp` (acquire, discard), `ts3native.cpp` (v68), `selftest.cpp`, `replay-fake.h`, `steerro-test.cpp`, `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts`. Ledger docs/51 §127 (I-94-395 to I-94-398). Offline only.

#### 21.18.1 The kinds on 0.34.4 [measured]

| Kind | BP | IP | Cause | Here |
|---|---|---|---|---|
| `nover`/`noclone` | 184 | 0 | a rebuild ask pending at the cut, the rebuild put off because the consumer has not applied the last EPOCH (`replay.cpp` "a rebuild waits while the last EPOCH is not applied yet") [verified source; which share inferred] | fixed (§21.18.2) |
| `mat`/`noclone` | 3 | 9 | the same ask pending at the acquire | the same fix; plus a missed-clone accept closed (§21.18.3) |
| `mat`/`stale` | 14 | 43 | a soft map resync forced lots that the shadow's cut does not rebase yet (consumer lag: the force list misses the next cut, so 1-2 cuts per soft miss, the `SS` pairs in the record order) | kept: the clone really differs from live there; fewer with lane A's resync fix |
| `mat`/`lock` | 0 | 3 | the shadow's `g_rpUse` / cut-lock tries reach the acquire deadline | 0.35.2's longer deadline (900 ms after the cut) already applies to both loops [verified source] |
| `lazy` | 1 | 3 | a lazy lot graph build or quadtree deferral inside a clone run (D4 stop) | not changed (0.05%); the discard now also marks the clone bad (§21.18.3) |
| `nover`/`busy`, job running | ? | ? | START while a job's live plan holds `+0x918` | not changed: live plans take 0.1-0.6 ms (`gameUs`), so the share is small next to 0.35.2's queued case [inferred]; the 0.35.2 run's `p4QCutMiss` and `busy` remainder say how many |

In BP the `noclone` refusals come in bursts (31 runs in plan order, up to 25 long) right after `busy`/`timeout` clusters, and the log shows clone rebuilds in back-to-back pairs (all asked by the hard resync miss).

#### 21.18.2 Second rebuilds for a clone already replaced [verified source; effect inferred]

The consumer applies the ring in order. When a batch fails the map resync hard, it asks a rebuild (`g_rpNeedEpoch`). The sim's next cut builds a new clone from live and clears the ask, then pushes its EPOCH. If the consumer was more than one cut behind (holds at pending cuts last up to 1 s), it then applies the older batches to the old, already diverged clone; they fail too and set the ask again. Result: the cuts until the consumer reaches the EPOCH are refused `nover`/`noclone` (the rebuild is put off), and once it has, the sim rebuilds a second time for nothing (~200 ms in a sim cut plus ~110 ms of clone free on the consumer). The new clone was built from live after all those records, so their miss says nothing about it.

Fix (`RpAskEpoch`, behind every `RP_NEED_EPOCH()`): on the consumer (`t_rpReplay`), a miss marks the clone it applies to bad (`g_rpBad`); it asks the rebuild only when no newer EPOCH is in the ring (the record is at or after `g_rpEpochAt`). Skipped asks count `rpOldAsk`. Sim-side asks (world events, pool reset, writer faults, P4's discard) are unchanged. The consumer's EPOCH apply clears `g_rpBad`. No sim-thread work is added; the sim saves the second rebuild. Misses on the newest clone still rebuild as before, and its SYNC and audit records still check it. The window between the sim clearing the ask and setting `g_rpEpochAt` (a few instructions in `RpEpochBody`) still asks as before.

#### 21.18.3 A shadow could run on a missed clone [verified source]

Before 0.35.3 the acquire refused on `g_rpNeedEpoch`, a sim-wide flag. A shadow whose cut is older than a rebuild found the ask already cleared by that rebuild while the consumer, held at the shadow's cut, still had the old clone that missed a record: the run went on and compared a diverged clone (M2 risk; plan 2337 of §21.17.2 fits that shape but is not shown to be one). Now the acquire also refuses on `g_rpBad` (`mat`/`noclone`, counted in `p4AcqBad` when no ask is pending), and P4's lazy-stop discard sets `g_rpBad` too (a half-written clone). P5 (`Mode=2`) uses the same acquire, so it falls back to the game's plan there. This adds a few refusals; it never turns a refusal into an answer.

Switch: none. The change only stops a duplicate rebuild and closes an accept of a clone known to be wrong; with no lag and no miss it does nothing.

#### 21.18.4 Checks [offline]

- selftest 3 of 3: the 0.33.1 soft-resync block gains a consumer miss before a queued EPOCH (no ask, `g_rpBad`, `rpOldAsk` +1), a miss after it (ask as before), an acquire on a bad clone with no ask pending (`noclone`, `p4AcqBad` +1), then the same job answered again once the EPOCH cleared it.
- `steerro-test` ok on the Steam 1.67 image; `snap-audit-report.ts --self-check`, `node --check tools/probe/agent.js`, `check-docs-code` ok.
- Of 20 selftest runs on this build, 1 stopped with 0xC0000409 (output not kept). The 0.35.2 base built from the same commit failed 1 of 19 the same way, at `p5c-test.h` 315 (`P5c FAIL: bad 1`): an existing P5c test flake, not this change [measured]. The new block does not move `g_rpTail` (a consumer thread may read it).

#### 21.18.5 Run

Park as `game-copy/ts3native.asi.laneB` (or merged into the next snap build). `snap-p4.json` BP and IP: pass = `nover`/`noclone` near 0 in BP, `rpOldAsk` > 0 where 0.34.4 had rebuild pairs, clone rebuilds (`rpEpochs`) down, no new M1-M3. `p4AcqBad` is the count of shadows that 0.35.2 would have run on a missed clone.

**Effort (hours, Claude):** data and cause ~0.75, fix + counters + test ~0.5, docs ~0.5: **~1.75 h**. Left: one `snap-p4` BP + IP pair (~13 min each).
### 21.19 In-room M2s made diagnosable: obstacle sets in the record; plan 2337 (0.35.4, counters v69)

> **Changes 2026-10-19:** new subsection (lane C of three parallel lanes; numbered 21.19 so a parallel 21.18 does not clash). Sources: the OptsInit BP shadow file (`snap-p4-optsinit-2026-10-19-bp-snap-p4-optsinit-0731-shadow.jsonl`, plan 2337) and its `-native.json`; a direct-call scan of the Steam 1.67 `TS3W.exe` (`E8`/`E9` targets, capstone around each site); docs/76, 79, 83, 89, §11; our source (`replay.cpp`, `snap.cpp`, `p4clone.cpp`). Code: `p4.cpp` (obstacle capture and record field), `ts3native.cpp` (v69, version), `ts3native.ini` (`ShadowObst`), `selftest.cpp` (`TestP4Obst`, layout asserts), `hitchattr-test.h` / `p5b-test.h` / `p5c-test.h` (size asserts), `tools/probe/agent.js`, `tools/harness/shadow-compare-report.ts`. Ledger docs/51 §128 (I-94-390 to I-94-393). The game was not run.

#### 21.19.1 Writer coverage for in-room obstacles

An in-room search reads footprints through the lot quadtrees and the planner map M. The clone holds a copy of each footprint made when its INS record was taken (polygon caches forced valid first), so a live footprint whose polygons change while it stays inserted is a change the clone never sees.

| Writer of footprint polygons | Callers | Covered by |
|---|---|---|
| `Footprint_SetLevelPolygons 0x80F6A0` (W6) | 6 direct sites: `0x831A8D` (new private footprint, then the insert `0x6376D0`), `0x8320E8` and `0x8327B1` (new object footprints in the `UpdateObjectFootprintCore` family, then the insert `0x6376D0` or the park `0x82DC70`), `0x63A0D2`, `0x63A9F0`, `0x63D0EF` (lot build code) | the INS record of the insert that follows (copy made after the polygons are set); lot builds by the cut's signature rebase [verified call sites; the lot-build three inferred from their address range] |
| footprint `+0xF0` in-place transform `0x80EC30` (W6d) | no direct caller; through the vtable from `0x80E0E0` / `0x80E130` (inside W1 / W2) and `PathPlanner_AddHangingFootprint 0x636BF0` | W1 / W2 (fresh copies of shared footprints at the cut, §16 deviations); `0x636BF0` runs under the insert path [verified: no `E8`/`E9` to `0x80EC30`; vtable callers from docs/data/routing-indirect-sites.csv] |
| invalidate `+0x18` `0x80E0B0` (W6e), then a lazy refill | no direct caller; vtable callers not resolved (one heuristic site, `0x958643`) | **not recorded** (W6 is not in the ring, §11.6), and the lot audit hash (`RpLotHash`) covers tree shape, entries, class, id and `+0x34`, not polygon points |
| `UpdateObjectFootprintCore 0x8321F0`, `Footprint_SetEnabled` path `0x833560`, remove leaves | sim and job | leaf hits bump `g_spWrites`, so between the cut and the live plan they make the record `stale` (M5) |

Verdict: **no direct writer moves an inserted obstacle without a record** [verified for the direct callers above]. One path stays open [inferred]: a live cache invalidated and refilled from changed source data (object transform, terrain height) while the footprint stays inserted. Neither the ring nor the 2,852 lot audits of the OptsInit run (0 mismatches) could see it, because the audit hash has no polygon points. Not fixed here: the fix depends on what the next live M2 shows. Options would be a point hash in `RpLotHash` (lane A's file) or recording W6e as a footprint refresh.

#### 21.19.2 Plan 2337 from the data [inferred from node geometry]

Both answers start at (1250.480, 1731.797) and touch the same tangent on the west side of the obstacle, x 1249.797 at z 1732.31-1732.36 (vertex (1249.797, 1732.359) is in both). They differ at both ends. Near the start the copy goes further south (z 1731.743 against 1731.831), and near the goal it goes further out (1250.117, 1733.184 against 1250.190, 1733.053). So the west obstacle agrees, and the copy sees something larger or extra close to the start and the goal. Possible causes: a footprint the live plan no longer has, or one whose live polygons were refilled (§21.19.1 open row). The routing Sim's own footprint is not a candidate: the options' ignore set (`+0x08`) is copied. The record cannot say more. The next occurrence will.

#### 21.19.3 What the record now carries [verified offline]

`[RouteSnap] ShadowObst=1` (default 1). On a **final** M2 or M3 (after the `nr` and `stale` rules, so not on M5), while the clone is still held, `P4ObCapture` on the worker:

1. builds a box around every node of both answers, plus 1 m;
2. walks map M of the clone planner (`clone world +0x95C`) and the live one, the live map under **one** `+0x918` try (no wait; on a miss `liveState` = `busy` and `p4ObstBusy` counts it);
3. keeps every cache-class footprint whose valid polygon points reach the box: id `+0x14/+0x18`, vtable, `+0x34` word, FME `+0x10`, level count, invalid-level mask, an FNV hash of every valid level's points, and the xz point bounds. At most 48 per side; `cloneMore` / `liveMore` count the rest (-1 no map, -2 fault in the walk). Entries are deduplicated per footprint;
4. records `liveW`, the recorded writes since the live plan began (> 0: the live set may be newer than what the live plan saw), and the capture time `us`.

The record stays v3; `"obst"` is an optional key after `"copy"` (~10 KB at most). `shadow-compare-report.ts` prints, under each listed mismatch, the obstacle count per side and every footprint that only one side has or whose points differ, with its xz bounds and invalid levels. Cost: nothing on M0/M1/M4/M5. On an M2/M3 it is one map walk per side on the worker plus a short live `+0x918` hold while the live map is walked (the sim waits at most that long, and only on such a record). Counters v69: `p4Obst`, `p4ObstBusy` (offsets assume v68 unused; they move after v68's fields when v68 merges first).

#### 21.19.4 Checks [offline]

- selftest 3 of 3 ok. `TestP4Obst` on replay-fake.h's world: after a cut, clone and live sets agree (48 footprints in the whole-world box; the fake world reuses ids, so they match by id and hash). One live polygon point moved in place, with no record, shows as that footprint's hash differing. The capture builds the box (nodes 10..12, so 9..13), reads the live set under the fake lock (36 per side) and writes one `"obst"` block. The next record has none. v69 layout asserts. `TestP4` runs with `ShadowObst` off: its fake clone worlds have no planner at `+0x95C`. A first build without that switch faulted reading `+0x95C` of such a world, so the planner read is now inside the walk's `__try` as well. One extra debug-build run hit `TestPcThreaded`'s "M1-M3 = 0" assert once (capture off there; the only shared change is the `wPlan` read). It did not repeat in 4 runs. This is a timing flake of that threaded test [inferred], noted for lane B.
- `steerro-test` ok (K8 unchanged).
- `shadow-compare-report.ts --self-check` (only-clone / only-live / differs lines, the busy line, and the block under an M2 in the report); `node --check tools/probe/agent.js`; `check-docs-code`.

#### 21.19.5 Run

No dedicated run. Any `snap-p4` BP run with this build makes the next in-room M2 name its obstacle. Read it with `shadow-compare-report.ts <shadow.jsonl>`. If a footprint differs with `liveW` 0, the open row of §21.19.1 is real: the fix is a polygon refresh record, and the audit hash gets the points. If none differs, the cause is outside the footprints (I-94-393).

**Effort (hours, Claude):** coverage scan ~0.75, capture + record ~0.75, report ~0.25, tests and docs ~0.75: **~2.5 h**. Left: one `snap-p4` BP run (~13 min) that hits an in-room M2.
### 21.20 P3-B soft resync: count repairs, not batches (0.35.5, counters v70)

> **Changes 2026-10-19:** new subsection (lane A; lanes B and C take §21.18 and §21.19). Sources: `bp-snap-p3b` and `ip-snap-p3b` on 0.35.2 (`probe-out/queue/snap-p3b-2026-10-19-*-snap-p3b-native.json`, BP log `...-bp-snap-p3b-0916-ts3native.log`, timing noisy, counts valid), our source (`replay.cpp`), the Steam 1.67 exe. Code: `replay.cpp`, `ts3native.cpp`, `selftest.cpp` (+ layout asserts in `hitchattr-test.h`, `p5b-test.h`, `p5c-test.h`), `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts`. Ledger docs/51 §129 (I-94-400 to I-94-404). Offline only; not run.

**What 0.35.2's `rpHard` showed [measured].** Every resync rebuild came from one branch: soft tries used up (BP 76, plus 4 "counts differ"; IP 21 and 0). BP rebased 1,272 lots in 365 batches (12.6 ms/s on the sim, max 92.5 ms) and built the clone 62 times; 0 mismatches in 37,908 image and 932 lot audits (IP: 656 lots, 9.6 ms/s, 0 in 32,370 / 818). The logged misses are all child footprints (`0xFEBF90`, "clone copy: none") on one Q (`0x984206B0`, lot `0xF590003595C3CD20`) at two keys (`...9183393F`, `...91833A3F`), the node's footprint changing between two child objects while the entry counts stay equal. Both soft lines logged say "try 1": a forced rebase did repair the map in between.

**Why the tries ran out [inferred from our source and the counts].** `kRpSoftMax` (3) counted failed batches. A force only reaches the batch of the cut after the consumer applied the failing batch. Batches cut before that (the consumer is behind: lag up to 756 records, 26 s of `+0x918` waits in 10 min) miss the same lot again, and each of them used a try. A new unrecorded change on a lot rebased since also used one, although the force before it had worked. Three in a row meant a whole rebuild (~170 ms in a sim cut).

**Why 0.34.3 raised the rate [inferred, not measured].** 0.34.3's consumer waits for `+0x918` holding nothing and lets cuts in between its holds (§21.16.1), so more batches are cut while a failing one waits to be applied: more misses in flight, the same miss kind (I-94-384). The batch child re-pointing pass does not change the map (I-94-385).

**Where the miss comes from [partly verified].** Static check of the exe: the live map's insert `0x628220` is called only from ApplyInsert `0x665C50` (P1's W1), the Q-less hanging-footprint add `0x63787E`, the Q stream load `0x6671A6`, and two functions that fill a local map copy. ApplyInsert's child recursion (return `0x665F87`) enumerates the children through footprint slot `+0x58` (`0x8075F0` for every parent class), which walks the `+0x24` list only. No other code swaps an FME's footprint with the `+0x90`/`+0x94` reference pair [verified disassembly, direct calls only]. Which write puts a child that the clone never copied on a known Q stays open (I-94-401).

**Fix (0.35.5, no switch: the soft path is the existing one).** Each lot of a resync miss is classed:

| Kind | Meaning | Action | Counted against |
|---|---|---|---|
| real | the lot is in this very batch (just copied from live; should not happen) | forced again | `kRpSoftMax` (3 batches), then the rebuild as before |
| in flight | its soft force is still pending (`g_rpSoftPend`: forced, no applied batch carried it yet) | not forced again | `kRpSoftFreshMax` (32 failed batches in a row) |
| fresh | anything else | forced, put in `g_rpSoftPend` | `kRpSoftFreshMax` |

A batch's lots leave `g_rpSoftPend` when it is applied; an applied EPOCH clears it. The clone stays stale (P4 refuses "mat"/"stale") until a whole-map resync matches, as before. Nothing on the sim changes except the rebase reason counters at the cut. Expected: the 76 / 21 rebuilds become one rebase of the missed lot each (BP average ~6 ms per lot: 7.54 s over 1,272 lots) [inferred].

**Rebased lots in a window without build/buy.** 0.35.2 cannot split the 1,272: 190 STALE marks (W3 tree rebuilds, W4 lot graph builds) and at least 228 soft forces explain about a third; the rest are signature changes or new lots. New counters split them, and `rpRebaseQSame` counts signature changes with an unchanged Q list: those lots would only need their shell (lot graph, rooms, portal vectors) refreshed, not their trees and footprints. That shell-only rebase is not built; the next P3-B pair sizes it (I-94-404).

**Counters v70** (offsets written as if v68 / v69 were unused; they move after lanes B and C when those merge first): `rpSoftReal` (+0x310C), `rpSoftFresh` (+0x3110), `rpSoftInFlight` (+0x3114), `rpRebaseWhy[4]` (+0x3118; 0 forced by a write, 1 soft resync force, 2 signature, 3 new or gone), `rpRebaseQSame` (+0x3128). `snap-audit-report.ts` prints them on a "soft resync misses" line.

**Checks [offline].** selftest 3 of 3 ok: `TestPcTwoSlots` (c) cuts two batches before the consumer sees the first one's miss (1 fresh, 1 in flight, one force, no rebuild, the next batch matches), then 5 failed batches in a row with fresh misses (0.35.2 rebuilt at the 4th): no rebuild, `rpHard[1]` unchanged, the clone matches again. steerro-test ok. `check-docs-code`, `snap-audit-report.ts --self-check`, `node --check tools/probe/agent.js` ok.

**Run.** Parked as `game-copy/ts3native.asi.laneA`. `snap-p3b` BP and IP. Pass: `rpHard[1]` near 0 and far fewer clone builds than 0.35.2's (BP 62); `rpSoftInFlight` > 0 (I-94-400); 0 image and lot audit mismatches; sim cost and cut cost below 0.35.2's. Read `rpRebaseWhy` and `rpRebaseQSame` for the shell-only rebase.

**Effort (hours, Claude):** log and counter reads ~0.5, exe check of the insert paths ~0.75, fix and counters ~0.5, test ~0.25, docs ~0.5: **~2.5 h**. Left: `snap-p3b` BP + IP (~13 min each).

### 21.21 `nover`/`busy`: a START during a running job shares the pending cut (0.35.6, counters v71)

> **Changes 2026-10-19:** new subsection (lane D; another lane works on the P5c hand-over test). Sources: `bp-snap-p4` on 0.35.2 (`snap-p4-2026-10-19-bp-snap-p4-0940-shadow.jsonl` and `-native.json`), `ip-snap-p4` on 0.35.2 (`...-ip-snap-p4-0952-shadow.jsonl`, refusal counts only). Code: `p4clone.cpp` (`PcBorrow`, cut slot `w` / `dirtied`, hold count), `p4.cpp` (`P4OnStart`), `ts3native.cpp` (v71), `selftest.cpp`, layout asserts in `hitchattr-test.h`, `p5b-test.h`, `p5c-test.h`, `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts`. Ledger docs/51 §130 (I-94-410 to I-94-413). Offline only; the game was not run.

#### 21.21.1 What `nover`/`busy` is on 0.35.2 [measured; cause verified in source]

BP: 5,507 compares, 0 mismatches, M4 16.4%, of which `nover`/`busy` 708 (the largest kind). IP: 2,479 compares, 0 mismatches, M4 10.0%, `nover`/`busy` 140. The BP counters: `p4QCut` 395, `p4QCutMiss` 0, `snPcRefused[0]` 754. So every `busy` refusal is the branch 0.35.2 kept: `PcCutFn` at a START while a job is `J_RUNNING` (the worker holds `+0x918` for the whole IC call). A sim cut there would wait for the job; a worker cut would read state the sim writes at the same time (§21.16).

#### 21.21.2 The fix: share the newest pending cut [verified offline]

The job that is running took its own cut at its START (or shares one). That cut is a copy of live at a known point, with a known count of recorded routing writes (`g_spWrites`). The new job's live plan comes later. If no recorded write lands between that cut and the new job's live plan, the clone at that cut is what the live plan reads. That is the same rule every P4 record already uses (`stale` = `g_spWrites` at the live plan differs from the count at the cut; a stale mismatch is M5, never M1-M3), and the same reasoning as 0.35.2's cut behind queued jobs.

So in `Mode=1`, where 0.35.2 returned `busy` (a job running, or the one `+0x918` try behind a queued job missed), `PcBorrow` now gives the START the newest cut slot that is still pending (its shadow has not ended), `ok`, younger than `kPcPendMs`, and not dirtied. The job gets that slot's version and that slot's write count as `w0`. No sim wait, no new cut, no `+0x918` touch. If no slot qualifies, the START is refused `busy` as before (`p4BorrowMiss`).

What keeps a shared cut correct:

| Risk | Handling |
|---|---|
| Writes after the shared cut (the running job's own leaf writes, the sim's) | `w0` is the cut's count, so they make the record stale (M5) |
| The first shadow ends and the consumer moves past the cut | the slot's `pend` is now a count; each shadow's end (release, refusal, drop) takes one off, and the hold stays until both end |
| The first shadow's clone run wrote clone lots (`PcRelease` with dirty lots or a discard) | those lots wait for a rebase at the next cut, so the second shadow on the same version would read them: the slot is marked `dirtied` and the second acquire is refused `mat`/`stale` (`p4BorrowDirty`). A `dirtied` slot is never shared again |
| An epoch or active-lot change after the shared cut | the acquire's existing `moved` check compares the slot with the state at acquire time |
| `Mode=2` (P5) | not shared: P5 keeps one cut at a time and still refuses |

Also fixed: `P4OnStart` read `g_spWrites` for `w0` after the cut had released `+0x918`. With jobs queued (0.35.2's path), a worker that started one in that gap could write before the read, and that write would not have marked the record stale. `w0` is now read inside the cut's hold (`PcCut.w`, `g_pcCutW`) [verified source; how often it happened is not known].

`snPcRefused[0]` still counts every START with no cut of its own, shared or not; `p4Borrow` is the shared share.

#### 21.21.3 What it does not cover

`mat`/`stale` (IP 68, BP 33) is the acquire finding `g_rpStale`: a lot the consumer forced is not rebased yet. That is a different case (the clone itself lags) and this change leaves it alone. A shared cut can add to it only through `p4BorrowDirty`, which is counted on its own. A shared cut keeps the consumer at the older version a little longer, so `mat`/`timeout` and `epoch`/`replaced` may rise slightly [inferred].

#### 21.21.4 Checks [offline]

- selftest 3 of 3 ok. `TestPcTwoSlots` (a2): a START with a job `J_RUNNING` gets the pending cut's version and its write count (a write after the cut does not change `w0`); the hold stays after the first release and ends after the second; with nothing pending, the START is refused `busy` (`p4BorrowMiss`); a release with a dirty lot refuses the second shadow (`mat`/`stale`, `p4BorrowDirty`) and ends the hold; a new cut is clean again. In `TestPcThreaded`'s queued-START phase, 184-185 STARTs per run shared a cut (0 with nothing to share, 0 dirty), and the threaded M1-M3 assert stayed at 0 / 0 / 0 (M5 154-161, M0 593-602). Most of those shared jobs ended as busy drops, because that phase queues the next job at once and a shadow gives way to a queued job. The game has gaps between jobs.
- `steerro-test` ok on the Steam 1.67 image.
- `snap-audit-report.ts --self-check`, `node --check tools/probe/agent.js`, `check-docs-code` ok.

#### 21.21.5 Run

Park as `game-copy/ts3native.asi.laneD`. `snap-p4.json` BP and IP. Pass: `nover`/`busy` far below 708 / 140, `p4Borrow` > 0, M4 down by most of that share, still 0 M1-M3. Read the share of stale (M5) records among shared cuts against the share of `p4BorrowDirty`: many M5 would mean the running job's own writes usually touch routing state (I-94-411).

**Effort (hours, Claude):** data and source read ~0.5, fix ~0.5, tests ~0.5, docs ~0.5: **~2 h**. Left: one `snap-p4` BP + IP pair (~13 min each).

### 21.22 `mat`/`copy` from the 64th lock-key table in a clone's life (0.35.7, no counter)

> **Changes 2026-10-19:** new subsection (lane F). Sources: IP `snap-p4` on 0.35.5 (`snap-p4-2026-10-19-ip-snap-p4-1018-shadow.jsonl`, native dump), our source (`p4clone.cpp` `PcAcquire`), selftest.

#### 21.22.1 What happened [measured; cause verified offline]

IP on 0.35.5: from record 1104 to the end every shadow was refused `mat`/`copy` (1,317 of 2,582 records; 0 M0 after it). The native dump shows 0 clone rebuilds (epochs 0): since 0.35.5 (§21.20) a soft resync repairs the clone instead of rebuilding it, so one clone lives the whole session.

`PcAcquire` kept every lock-key table (`PcKeys`, a new one per cut after a lock-key IC or an epoch) in `PcWork.keysAll` for the clone's whole life, because clone footprints could still point into an older table's private sets. At 64 tables it refused (`if (w.nKeys == 64) ok = false;`, a shortcut "until the next epoch"). With no epochs that never reset. The selftest below reproduced it on 0.35.6: run 63 of 70 refused `"refused":"mat","sub":"copy"`.

#### 21.22.2 The fix [verified offline]

`PcKeysApply` re-points every non-child footprint set in the clone's `fps` and `kids` tables into the newest table, and fails if the table lacks a set's origin (so a footprint is never left on the live set or an unknown one). After a full apply of both tables no clone footprint points into an older table, so `PcAcquire` now releases all older tables and keeps only `c.keys`. A partial (failed) apply keeps them all, as before, because pointers are mixed; the next full apply releases them. The 64 cap now only trips after 64 failed applies in a row in one clone's life. Shadows still read exactly the cut's lock-key state: the apply itself is unchanged.

#### 21.22.3 Checks [offline]

- selftest 3 of 3 ok. New in P4 part B: 70 lock-key tables in one clone's life (no epoch, recorded writes between): every run M0, the clone unchanged, `PcWork.nKeys == 1` at the end. Before the fix the same test failed at run 63 with `mat`/`copy`.
- `steerro-test` ok on the Steam 1.67 image.

#### 21.22.4 Run

Park as `game-copy/ts3native.asi.laneF`. `snap-p4` IP (and BP). Pass: no run of `mat`/`copy` to the end of the session, still 0 M1-M3.

**Effort (hours, Claude):** cause ~0.3, fix and test ~0.3, docs ~0.2: **~1 h**. Left: one `snap-p4` IP run (~13 min).

### 21.23 Soft resync misses on child footprints: our child table, not a game writer (0.35.8, counters v72)

> **Changes 2026-10-19:** new subsection (lane G). Sources: `bp-snap-p3b` on 0.35.6 (`probe-out/queue/snap-p3b-2026-10-19-bp-snap-p3b-1030-ts3native.log`, `-native.json`; noisy machine, counts valid), `ip-snap-p3b` on 0.35.6 (coordinator's report of `...-ip-snap-p3b-native.json`), the Steam 1.67 exe, our source (`replay.cpp`). Code: `replay.cpp` (`RpKids`), `ts3native.cpp` (v72), `selftest.cpp` (i2), size/version asserts in `hitchattr-test.h`, `p5b-test.h`, `p5c-test.h`, `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts`. Ledger docs/51 §132 (I-94-440 to I-94-443). Offline only; the game was not run.

#### 21.23.1 What 0.35.6 showed [measured]

| | BP | IP |
|---|---|---|
| Audit mismatches | 0 | 0 (32,292 image, 818 lot) |
| Clone rebuilds | 5 | 1 (counts differ) |
| Soft misses fresh / in flight | 692 / 344 | 474 / 11 |
| Rebased lots | 865, 13.8 ms/s (max 125 ms) | 654, 11.1 ms/s (max 50 ms) |
| ... forced by a write / soft resync / signature (Q list unchanged) | 93 / 693 / 79 (79) | 106 / 473 / 75 (75) |

Every logged miss is a live map node whose footprint is a child (`0xFEBF90`) that the clone has in neither table ("clone copy: none"); one child shows up with flags `0x600`, `0x402` and `0x401` (one child insert of ApplyInsert's per-level loop).

#### 21.23.2 No unrecorded game writer [verified disassembly, direct calls and constant pointers]

A scan of the whole exe for rel32 calls and for the address as a data word: the map insert `0x628220` has the five direct callers of §21.20 and no pointer to it anywhere (no vtable or table can reach it). ApplyInsert `0x665C50` is called from `0x665F82` (its own child recursion, flag 1), `0x666B15` and `0x666C75`, again with no pointer to it; P1 hooks its entry, so every insert is seen. Because neither function's address exists as data, an indirect or virtual call cannot reach them except through those direct callers: whatever the child-attach slot `0x807400` (vtable `+0x50` of every parent class; its own virtual calls not resolved here) or animation, slot and attachment updates do, a map insert on a known Q passes the hooked ApplyInsert. So a child reaches the map only through ApplyInsert (recorded, or the recursion of a recorded parent), the Q load or the Q-less add, and I-94-401's "unrecorded write" does not exist as a game path.

#### 21.23.3 The cause: a deleted child table entry [verified offline]

The clone keeps `kids`: live child pointer -> its copy inside a parent's block. `RpKids(..., false)`, called when a block is retired (`RpRetire`: an insert or batch with a changed child list) or freed (`RpGc`), deleted the entry of every live child the old block listed, keyed by address only. Children are 0x28-byte objects from the pool `0x1165B80`; when one is freed its address is soon reused by a new child, often of another parent. Sequence:

1. parent 1's copy O1 lists child X; live parent 1 drops X (X freed); O1 stays while other FMEs hold it;
2. a new child of parent 2 gets the address X; parent 2's insert brings a fresh copy, so `kids[X]` = parent 2's new child copy (correct);
3. parent 1 is inserted again (or its last FME goes): O1 is retired or freed and deletes `kids[X]`.

Parent 2's child FMEs still point at the right clone child, so audits stay equal, but the next batch's map resync finds no clone object for live X ("clone copy: none"), forces the lot and rebases it. The forced lot's rebase restores the entry until the next reuse: a steady stream of fresh misses, all on child footprints.

**Fix (0.35.8, no switch: a table bookkeeping fix, no new path).** `RpKids` deletes an entry only when it maps to this block's own child; otherwise it keeps it and counts `rpKidsKept`. `RpTabDel` (its only caller) is gone. Nothing runs on the sim thread; the consumer's work is the same lookups as before.

#### 21.23.4 Not done: the shell-only lot refresh

`rpRebaseQSame` = `rpRebaseWhy[2]` in both runs (79 / 75): every signature rebase keeps its Q list, so a shell-only refresh would cover all of them (I-94-404 confirmed). It is not built: it needs a new batch kind that copies the lot graph, rooms and portal vectors and re-points them at the clone's existing Qs, with the portal hold accounting of a full rebase, for about 9-11% of the rebased lots. The soft resync forces (73-80%) come first; build it if they fall as expected.

#### 21.23.5 Checks [offline]

- selftest 3 of 3 ok. New (i2): parent 1 in two lots drops child X, X becomes parent 2's child (new keys), parent 2 then parent 1 inserted again: `kids[X]` kept (`rpKidsKept` 1), then 300 random steps with cuts: 0 divergences, 0 rebuilds, memory back to 0. With the old delete the same test loses `kids[X]` and the next batches log `has no clone partner (... clone copy: none)` and `1 fresh, forced to rebase`, the live lines.
- `steerro-test` ok on the Steam 1.67 image; `node --check tools/probe/agent.js`; `snap-audit-report.ts --self-check`.

#### 21.23.6 Run

Parked as `game-copy/ts3native.asi.laneG`. `snap-p3b` BP and IP. Pass: 0 image and lot mismatches; `rpSoftFresh` + `rpSoftInFlight` and `rpRebaseWhy[1]` near 0 (from 1,036 / 693 BP, 485 / 473 IP); `rpKidsKept` > 0; rebase cost well below 13.8 / 11.1 ms/s. If misses remain, their log lines name a different shape.

**Effort (hours, Claude):** log and exe scan ~0.5, source trace ~0.5, fix, counter and test ~0.5, docs ~0.4: **~2 h**. Left: `snap-p3b` BP + IP (~13 min each).

## 22. P5 status: answers taken, `Mode=2` (0.33.0, counters v61)

> **Changes 2026-10-19:** new section. Build only; the game was not run and no asi is parked in `game-copy/`. Code: `native/ts3native/p5.cpp` (new), `p4.cpp`, `ts3native.cpp`, `snap.cpp`, `selftest.cpp` (`TestP5`), `steerro-test.cpp`, `ts3native.ini`, `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts`, `shadow-compare-report.ts` (record v3), `profile-world.ts` (switch `routesnap`), `queues/snap-p5.json` (new), `queues/snap-release.json` (`Kinds` 15, `minCounters` 61). Design inputs: §12.5, §12.6, §13, §17.4, §19, §20, §21. Ledger: docs/51 §117 (I-94-280 to I-94-288; ids start at 280 to stay clear of rows a parallel §116 may add).

### 22.1 What is built [verified offline]

Switch `[RouteSnap] Enabled=1 Mode=2` (default `Mode=0`; everything `Mode=1` needs, §18.1, §21). For an async `ReplanFromPosition` job (A10 kind 3; `[RouteSnap] Kinds` bit 8, `[RouteAsync] Kinds` bit 4) the game takes the clone run's answer instead of running its own plan. Every other plan runs as A10 does today; `Mode=2` runs no shadow.

| Part | What it does | Counters (v61) |
|---|---|---|
| Arm (sim, START) | `P5OnStart` from `P4OnStart`: only kind 3, only while `m2Take` (runtime switch, `--ab routesnap`) and `Mode=2` is on; M2-1 site check first; the L2 read once per world; every `VerifyEvery`-th armed job is a verify job; the provider cuts the version as in P4 | `m2Armed`, `m2SiteAt` |
| Take (worker, the job's `Route_PlanLocked`) | `P4LivePlan` captures the private arguments as in P4, then `P5Plan`: refusal checks, acquire, the clone run into a private list (`P4RunClone` with `keep`), the checks after the run, then the clone run's list **nodes are moved** into the route's out list `route+0xE0` (empty at entry, allocator words untouched) and `out1`/`out2`/the return value are the clone run's. These are the nodes `P4CaptureAnswerRaw` read for the §13 `copy` answer, so the taken answer is byte for byte what the shadow compare compares (selftest compares the §13 answer JSON of both) | `m2Plans`, `m2Taken`, `m2JobUs` |
| Door asks (§19.1 (b)) | in a `Mode=2` clone run the stub at `0x64F4D3` calls the game's `0x791C00` (9 dwords, answer in eax). The ask runs **disarmed** (§22.2): pools handed back, thread selection off, then re-armed. Its managed call goes to the sim thread through `HostCallHook`/`ForCaller` exactly as in any A10 job | `m2DoorAsk`, `m2DoorHist[5]`, `m2DoorWaitUs` |
| Verify | 1 job in `VerifyEvery` (default 10) runs the clone, then the game's own plan; the **game's answer is kept**; `P4Classify` classes the pair and one §13 record (v3, `"m2":1`) is written to `ts3native-shadow.jsonl`, so `shadow-compare-report.ts` applies the G4 classes to exactly what `Mode=2` would have taken. A verify M2/M3 is logged (`P5 verify: plan n Mk`, first 20) and counted | `m2Verify`, `m2VerM[6]`, `m2VerBad` |
| Fallbacks | §22.3: the game's own plan (`PlanLockedBody`) for that request, so no request is left without a route | `m2Fb[16]`, `m2FbList`, `m2FbNr` |
| Mod guard (§19.2) | M2-1: the first 5 code bytes of every site the clone run passes that we own (P4's five sites, the door call, `Route_PlanLocked`, the RFP collect detour `0x765550`, the deferral stops `0x666C50`/`0x666E30`, every installed `[RouteGate]`, `rtsites` and `[RouteSnap]` P1 site, the D5 writer stubs; up to 160, the count is `m2Sites`) are snapshotted after the last install in DllMain and compared at every armed START: a change means a hook installed after us (S3SS and S3PP install after DllMain, docs/68 §5) and turns `Mode=2` off for the session with `RouteSnap: Mode=2 off: site 0x... owned by unknown hook`. M2-2: 3 clone-run tripwires (managed call or world event outside an ask) turn it off. M2-3: MonoPatcher's L2 bytes (`0xD7E560`, vanilla `51`; `0xE5CA90`, `0xE59218`, `0xE5637D`, `0xE648DC`, docs/107 §2.2) compared once per world, one `ModGuard:` line per finding, no fallback | `m2Off`, `m2Sites`, `m2Trips`, `m2Guard` |
| Staleness measure | taken and verified runs whose cut had replay records after it (the world changed between START and the job) | `m2Stale`, `m2StaleRecs` |

### 22.2 Door asks: disarmed, not exempt (deviation from §19.1 item 2)

§19.1 planned a thread-local "door ask" flag that exempts the event `0x3B` and the managed call from the tripwires while the clone run stays armed. Built instead: the ask leaves the clone run for its duration (`P4Disarm`, `g_p4PoolsLeaveJob`), then re-arms (`P4Arm` without the D2 wait, `g_p4PoolsEnterJob`). Reasons [verified in our source]:

- A plan nested in the managed handler (`RunPlan` on the owner with `g_inInvoke`) is sent back to the worker, which serves it inside `Proxy`. Armed, that nested plan would read the working copy through T4 and trip the live-lock check on its own `+0x918` acquire; disarmed, it plans on the live world under the job's lock, as in A10.
- The private pools are keyed by the job thread (`g_plJobTid`): a nested live plan would pop private nodes into live structures (the E8 deferred flush) while armed.
- The tripwires stay armed for everything outside an ask, so M2-2 keeps its meaning without an exemption list.

The D2 handshake needs no pump: while an ask is open nothing is live (`SnLive()` false), so a D2 writer on the sim goes on to its job wait (`RtWaitJob` serves invokes) instead of spinning. The re-arm does not wait for writers in flight (I-94-284).

### 22.3 Fallbacks

Every row answers the request with the game's own plan, on the worker, under the job's `+0x918`, as A10 does today.

| Condition | Where | Reason (`m2Fb`) |
|---|---|---|
| no clone provider, no version, provider refusal (older cut, moved epoch or active lot, timeout, copy failed) | acquire | `clone`, `nover`, `epoch`, `mat` |
| argument capture failed, or the route's out list not empty at entry (the nodes go into an empty list only) | entry | `capture` (+ `m2FbList`) |
| `rtClosing` / `rtBusy` at entry, or the P3 epoch / `rtClosing` / `rtBusy` changed during the run (**stale cut**) | entry, after the run | `epoch` |
| cold statics | entry | `cold` |
| lazy stop (D4, world-level writer leaf) | clone run | `lazy` (copy discarded) |
| tripwire: managed call, world event, live `+0x918` acquire | clone run | `managed`, `event`, `livelock` (3 managed/event = M2-2: `Mode=2` off) |
| fault in the clone run | `__try` | `fault`: P4 and `Mode=2` off for the session (crash-cause rule) |
| a non-routing family the plan read changed in the window (`nr` ≠ 0, the M5 skew of §17.4 D5) | after the run | `m2FbNr` |
| M2-1 site changed | START | not armed: `Mode=2` off, the job runs as A10 |

Not a per-request fallback: a verify M2/M3 (the game's answer is already the one kept; logged and counted, judged by G5).

### 22.4 Not built, and why

1. **The live `+0x918` stays held through the clone run.** A10's `ServeAsync` holds it for the whole job; `P5Plan` runs inside it. So P5 as built removes the game's search from the job, not the job's lock. Dropping the lock around the clone run (§12.5's "no live `+0x918` held") is a separate step, **P5b**, blocked by A10's job-live invariant (I-94-287): `g_async.state == A_RUNNING` means "the worker holds the lock" to every closure. Keeping `A_RUNNING` while the lock is released lets the sim own `+0x918` inside a job, which `RtWaitJob` reads as "the worker is outside its job body" and lets destroys through while the worker's IC frame is suspended; setting `A_IDLE` instead lets every destroy, save and gate run with no wait at all under that frame. P5b needs: what the IC frame holds across `Route_PlanLocked` (start points, goal records, the Sim), docs/88 design G (§17.4 D6: park a reference instead of waiting), and a reacquire that cannot deadlock against a sim holder waiting for the job. Estimate in §22.8. **Update 0.34.0:** the steering slice is built (§22.9): `A_RUNNING` is kept, and the lock is lent only to the sim's steering calls, so no destroy or job wait changes. **Update 0.35.0:** P5c (§22.11, `FreeLock=1`) frees the lock during the search for every plain sim acquire, parks destroys (design G) and refuses answers with a routing write after the cut.
2. **L1** (the 10 EA image GUIDs) is not built: log only under (b) (§19.2) and it needs a managed class lookup; it comes with docs/104's guard for option (a).
3. **Staleness by lot.** The clone answers the world as of the START cut; routing writes between START and the job are not refused, only counted (`m2Stale`, I-94-285). A10 has the same kind of skew (START to collect); a sync plan at the IC call would have seen the START state.
4. **E1 and E2 of docs/93 §5** run only in the game's own plan: pending routing updates are applied at the cut (§21.1), later ones by the next sim plan; the one-byte E2 write lands on W' (§21.13) [inferred harmless, reader not traced].
5. **Kinds:** only bit 8 is taken; bits 1, 2, 4 are logged and ignored (P6 widens).
6. `profile-world.ts` gets the `routesnap` counter switch (`m2Take`, +0x2F74) the release queue's A/B jobs need (§20.4).

### 22.5 What only a live run can prove

- The moved list is owned and freed by the route like its own (route reset, replan, destroy): no fault, no leak (I-94-280).
- Paths built in a clone run hold no pointer into the working copy or our private argument buffers after release (I-94-281; §17.5 and K5 cover the routing fields).
- Door asks: the game's chain answers from the clone run as it does from A10's live search (Sims stop at locked doors, households pass, `LockedDoorsDuringPlan` filled), and the ask wait (`m2DoorWaitUs / m2JobUs`) against §19.1's rule for building (a) (I-94-288).
- Verify records: M2 = M3 = 0 and real M1 = 0 over enough jobs per world; goal ties as live F-7.
- No `RouteSnap: Mode=2 off` line on a vanilla install (M2-1 snapshot stable, no false site change).
- Coverage: `m2Taken / m2Armed`. The cut is refused while another async job runs (§21.1), so with jobs queued back to back many armed jobs fall back `nover` [inferred]; the run says how many.

### 22.6 Checks [offline]

- `build.cmd` selftest `TestP5`: v61 layout; a taken answer (no game plan, one door ask through the game's chain while disarmed, pools left and re-entered twice, the route's list holds the clone run's nodes and the §13 answer JSON of the list equals `g_p4Copy`'s, head allocator words untouched); verify jobs (game's answer kept, record v3 `"m2":1`, an M2 counted and Mode=2 kept on); fallbacks no provider, list not empty, `rtBusy`, stale cut (epoch moved during the run, private list released), `nr` 4, lazy stop, cold statics, three managed tripwires (then off, jobs plain A10), the `m2Take` switch, an M2-1 site change (off, address recorded), M2-3 bytes (log only, bits 0 and 2), a fault (P4 and Mode=2 off, the EA heap lock released, the request answered by the game). `TestP4` unchanged except the record version.
- `steerro-test` seeds 1 and 2 x 3000: ok; new line "P5: the 5 MonoPatcher L2 sites hold the vanilla bytes" on the Steam 1.67 image.
- `snap-audit-report.ts --self-check` (P5 lines and the P5 first-run verdict), `shadow-compare-report.ts --self-check` (v3 line, P5 verify line), `node --check tools/probe/agent.js`, `node tools/hook-sites.ts --check` (0 missing; docs/68 row for P5), `node tools/check-docs-code.ts`, `node tools/harness/queue.ts tools/harness/queues/snap-p5.json --dry-run` (2 jobs parse; the asi is not parked yet).

### 22.7 Run and the G5 plan

1. Park the build as `game-copy/ts3native.asi.snap0330`, then **one clean night**: `node tools/harness/queue.ts tools/harness/queues/snap-p5.json` (`bp-snap-p5`, `ip-snap-p5`, 10 min each, `Mode=2 Kinds=8 VerifyEvery=10`, `RouteAsync.Kinds=4`). It is not part of any running chain. After each job: `snap-audit-report.ts <row.nativeDump> --log <row.nativeLog>` (P5 first run PASS: Mode=2 on at the end, answers taken, verify M2/M3 0, no fault) and `shadow-compare-report.ts <row.shadowLog>` (P5 verify line). First-run pass also: no crash, no watchdog line, `rpMis` 0, stuck Sims logged only.
2. **G5** (§5, docs/116 §4) after that: in-load A/B with `--ab routesnap` (switch `m2Take`, ABBA slices, seed 12345, BP and IP, clean night, machine load line ok): it/s with take on ≥ off − 2%, sim keyed waits on ≤ off per site (`wait-ab.ts`), 0 new sim-thread waits, 0 audit mismatches, verify M2/M3 0. Expected [inferred]: about neutral, because the job still holds `+0x918` (§22.4 item 1); the timing gain is P5b's. The door rule of §19.1 (I-94-112) is read from the same runs.
3. Then P6 (§20) or P5b, whichever G5 points to.

### 22.8 Effort (hours, Claude with Rodney)

| Work | Hours |
|---|---|
| This build (p5.cpp, P4 hooks for take / keep / disarmed asks, counters v61, reports, switch, queue, selftest, steerro line, docs) | ~3 |
| `snap-p5` clean night + reading the two reports | ~0.5 + 1 clean night |
| Fix rounds after the first run | ~1-3 |
| G5 in-load A/B (BP, IP) + reading | ~0.5 + 1 clean night |
| P5b: release `+0x918` around the clone run (IC frame audit, design G of docs/88, a reacquire that cannot deadlock, selftests) | ~4-7 [inferred] + 1 clean night; the steering slice is built in 0.34.0 (§22.9, ~4.5 h) |

### 22.9 P5b: `+0x918` lent to the sim's steering during the clone run (0.34.0, counters v62)

> **Changes 2026-10-19:** new subsection (numbered 22.9 because §22.5 to §22.8 already exist). Build only; the game was not run and no asi is parked. Code: `native/ts3native/p5b.cpp` (new), `p5b-test.h` (new, `TestP5b`), hooks in `p5.cpp` (`P5Plan` around `P4RunClone`, `ApplyP5`), `p4.cpp` (`P4Abort`, the `Mode=2` branch of `P4DoorEnter`), `ts3native.cpp` (`LockAcquireAsync`, counters v62, include), `selftest.cpp` (`TestP5` layout line, include, call), `ts3native.ini` (`ReleaseLock`), `tools/probe/agent.js`, `tools/harness/snap-audit-report.ts` (P5b line), `profile-world.ts` (switch `routesnaprel`), `queues/snap-p5b.json` (new). Ledger docs/51 §121 (I-94-340 to I-94-346). Offline only.

This is the smallest safe slice of the P5b step of §22.4 item 1. It does not change A10's job-live invariant. It hands the routing lock to one known, bounded caller (the steering pair) while the worker runs only on the clone.

#### 22.9.1 What is built [verified offline]

Switch `[RouteSnap] ReleaseLock=1` (default 0), only with `Mode=2`; needs `[RouteGate] Enabled=1 Sites=1 Enforce=1` (the gate's `Lock_Release` trampoline and the two `RT_STEER` frames), else `FAIL route snapshot P5b` and P5 as before. Runtime switch `p5bRelease` (`--ab routesnaprel`).

| Part | What it does | Counters (v62) |
|---|---|---|
| Lend (worker, `P5Plan` after the clone acquire, before `P4RunClone`) | taken jobs only (a verify job keeps the hold: G4 compares against the held run). Checks that the lock is the job's (`g_async.lock`, `g_rgLock`, `A_RUNNING`), that the worker owns the CRITICAL_SECTION and that its recursion count equals the game's own count at `+0x20` (1 to 16). Then publishes `g_p5bWin`, waits up to 200 us until no disallowed acquire is inside the game's `Lock_Acquire` (else no window: such a waiter would get the lock the moment the worker lets go), and releases every level with the game's `Lock_Release`. `rgOwnerTid` is cleared | `p5bWins`, `p5bRefused[4]` (switch or verify, owner or count, waiter, other), `p5bRecMax` |
| Admission (`P5bLock`, every game `Lock_Acquire` call in `LockAcquireAsync`) | while lent, only two kinds of acquire reach the real lock: a recursive acquire of the current holder, and the sim thread inside an `RT_STEER` frame (`0x82EDB0` / `0x82F0B0`, `t_steerRet` set) outside a gate wait (`t_waitKey`) and outside a job callback (`g_inInvoke`). Every other acquire sees the worker's hold, as before: a try fails (-2), a wait sleeps until the window closes and then goes on as today (for the owner: the pump loop until the job ends). Disallowed callers count themselves in `g_p5bIn` before they read `g_p5bWin` (Dekker with the lend step, as `g_rgOffSimOpen` with `ServeAsync`) | `p5bSimAcq` (outermost acquires granted while lent), `p5bHeldOut` |
| Retake (worker) | the lock back, all levels, with tries in a loop (`SwitchToThread`, a log line every 2 s naming the owner), then `rgOwnerTid` = worker and `g_p5bWin` = 0. The window closes only after the worker owns the lock again, so no disallowed acquirer can slip into the gap. Three places: after `P4RunClone` (before the post-run checks, the answer move and any fallback plan); before a `Mode=2` door ask (`P4DoorEnter`; lent again after the ask); at any tripwire (`P4Abort`: managed call, world event, live `+0x918` acquire, lazy stop; not lent again in that run) | `p5bWinUs`, `p5bRetakeUs`, `p5bRetakeMaxUs`, `p5bRetakeAsk`, `p5bRetakeTrip`, `p5bWatchdog` |

Shared lines touched outside the new files: `p4.cpp` 3 lines (`P5bAbort()` first in `P4Abort`; `P5bAsk(true)` before the pools leave and `P5bAsk(false)` after they re-enter in the `Mode=2` ask branch), `p5.cpp` 8 lines (3 forward declarations, `P5bBegin` / `P5bEnd` around `P4RunClone`, `ApplyP5b` at the end of `ApplyP5`, the header comment), `ts3native.cpp` (5 `g_lockOrig` calls in `LockAcquireAsync` now `P5bLock`, 3 forward declarations, the v62 fields, version, include), `selftest.cpp` (`TestP5`'s layout line now 3098 int32 and v62, one include, one call).

#### 22.9.2 Why A10's assumptions still hold [verified in our source unless marked]

A10's invariant is "`A_RUNNING` = the worker holds the job's lock" (I-94-287). P5b keeps the first half and narrows the second:

1. **`g_async.state` stays `A_RUNNING` for the whole job.** Every closure that waits for a job keeps waiting, unchanged: destroys (closure #4, `RtWaitJob`), saves, BuildRoutingData, lot saves, travel and quit drains, D drains (`WaitAsyncDone`), the collect (`WaitJobDone`), a sync plan on the owner (`RunPlan`), the D2 writers (`RtWaitJob` or their gate wait). So no object the suspended IC frame holds is destroyed or freed while the lock is lent, and no world closes under it. docs/88 design G (park a reference, destroy now) is **not needed** for this slice, because no destroy runs early. It stays the way to let destroys through (§22.9.4).
2. **Who can hold the lock while it is lent: only a steering call.** Its `+0x918` closure has no managed call, remote call, world event or object destroy within 5 hops, and its events fire after it releases the lock (docs/83 §1, docs/82 §1, [verified there]). It waits for no job, so it always returns the lock. Neither of A10's two hazards can arise: the sim never owns the lock while it waits for the job, and no destroy runs because the sim holds the lock (`RtWaitJob`'s owner shortcut needs the sim to hold `+0x918` at a destroy; steering does not destroy [inferred from the same closure], I-94-342).
3. **No deadlock at the retake.** The worker waits only for a steering holder. That holder waits for nothing the worker holds at a retake point: after the clone run the worker holds only `g_rpUse` (ours), and steering takes none of our locks. The replay consumer cannot be inside its `+0x918` try, because it needs `g_rpUse` first. Other threads' blocking waits refuse the window (`p5bRefused[2]`). One case remains open [inferred, I-94-343]: a tripwire retake inside clone-run code that holds a game lock which steering also takes (footprint registry `0x11D9068`, `0x11D8F90`, `X+0xA0`, docs/82 §1). That would be a lock-order inversion. The livelock tripwire has been 0 in every P4 run so far, and the watchdog line names the holder.
4. **The suspended frame reads nothing that the steering call could free.** Start and goal records are plain 64-byte values (I-94-101). The route is AddRef'd by the IC (a10.cpp header). The options object belongs to the route. Steering writes the lot quadtree's query counter (balanced), the deferred flush (only when no pin is held), footprint refcounts (balanced) and polygon caches (docs/81 §1, docs/82 §1). The clone run reads none of these: it reads the copy, exactly as P4's shadow already does with the lock free and the whole sim running (§21). The frame resumes under the lock and reads the world as a sync plan would after a steering call [inferred, I-94-341].
5. **Door asks and tripwires run under the job's hold.** The ask's managed call goes to the sim, and the sim's callbacks borrow the job's hold (the H6 borrow rule). Nested plans served in `Proxy` take the lock recursively on the worker. Both assume that the worker holds the lock, so the worker takes it back first.
6. **H2 and the gates.** No job starts during a window (this job is running), so `[LocoWindow]`'s "no queued start inside `Locomotion_Update`" and the `g_rgOffSimOpen` start rule are untouched. Gate entries other than steering keep their `+0x918` wait. With `[SteerRO]` on, steering during a job already runs read-only without `+0x918`, so P5b helps only the calls that fall back (gains do not add).

#### 22.9.3 Offline proof (`TestP5b`, selftest)

The test thread is the sim (the jobs' owner) and a second thread is the route worker. The worker runs each `ReplanFromPosition` job the way `ServeAsync` does: the job's hold, `A_RUNNING`, `PlanLockedHook -> P4LivePlan -> P5Plan`, then the IC's tail under the hold again. `+0x918` is a real CRITICAL_SECTION in a fake routing world, with the game's count at `+0x20`. Each fake clone run spins 3 ms, asks one door through `P4DoorStub` and spins 3 ms. During each job the sim makes steering calls (`t_steerRet` set, `LockAcquireHook`, a nested acquire, a plain +1/-1 counter and a cache freed and allocated again), tries without a steering frame, gate waits, and one destroy of the object the job's IC frame holds. That object is a page the worker reads after `Route_PlanLocked`; the destroy runs `RtWaitJob`, then `VirtualFree`, so a use after free faults the test. Every 8th lent job's clone run takes the live lock (the livelock tripwire).

Results (one build run; ranges over 12 recorded runs):

| Check | 40 jobs held (`p5bRelease` 0) | 160 jobs lent |
|---|---|---|
| steering calls started inside a job body that got the lock inside it | 0 of 21 (0 in every run) | 654 of 676 (85-97% over the runs) |
| their mean wait | 5.95 ms (until the job ends) | 0.23 ms (0.19-0.94) |
| lock lent / job body time | 0 | 93.2% (93.1-93.3%) |
| a non-steering holder, or a steering holder without a window, during a job body | 0 | 0 |
| destroys of the frame's object | all waited for the job | all waited (34 started while lent); 0 faults |
| answers (§13 answer JSON of the route's list) | equal to the first | equal to the first: 180 taken; 20 livelock tripwires retaken and answered by the game's plan |
| door asks | 200, every one with the worker owning the lock and the window closed | (same) |
| hangs | none (5 s watchdog per job) | none |

Also covered: refusals for the switch off, a verify job, no job, not the owner, and a waiter in flight; a recursive hold of 2 lent and both levels taken back; a try without a steering frame refused while lent.

Other checks: `build.cmd` selftest ok. Of 12 more runs on this base, 10 passed and 2 stopped in `TestPcThreaded` (hang at job 0, `selftest.cpp` 7490), which runs before `TestP5b`. That is the 0.33.2 flake that master's 0.33.3 fixed (`cff7b2f`, recycled `g_rpEvent` handle). With that commit's `selftest.cpp` diff applied on top (not committed here), the build run and 10 of 10 more runs passed. `TestP5b` passed in all 23 runs that reached it. steerro-test seeds 1 and 2 x 3000: ok, 0 WARNING. `node tools/hook-sites.ts --check`: 451 addresses, 0 not in docs/68 (P5b hooks no new site; it calls the game's `Lock_Acquire` / `Lock_Release` through the existing trampolines). `snap-audit-report.ts --self-check` ok, `node --check tools/probe/agent.js` ok, `queue.ts queues/snap-p5b.json --dry-run` ok.

#### 22.9.4 What remains (not built)

1. **Wider admission.** Read-only gate leaves (`LotTable_Contains` site 12, lot-table hits at gate 0, docs/86, docs/90) and the sim-thread quadtree readers. Each needs its closure shown free of destroys, job waits and writes that the frame reads; then add it to `P5bAllowed`.
2. **Destroys while lent:** docs/88 design G (park one reference with `FindByIdAddRef`, destroy now, release at a no-job IC point). Gain cap 8.8 ms/s BP. With G, `RtWaitJob` could let the sim through during a window instead of waiting for the whole job.
3. **Sync plans and G10-C frames on the sim during a window** still wait. Admitting them needs the shared lot-planner and goal-step state the frame consumed before `Route_PlanLocked` (docs/87) to be private or re-checked after the retake.
4. **Verify jobs** keep the hold. Lending there too would move the G4 baseline, so it waits for G5.
5. **Live-only facts:** that the game's count at `+0x20` equals the CRITICAL_SECTION's recursion count on every lend (`p5bRefused[1]` = 0, I-94-340), and the steering share of the sim's waits during P5 jobs (docs/81 §6 put steering at 2-7 ms/s). The livelock and lock-order risk of item 3 in §22.9.2 is read from `p5bRetakeTrip` / `p5bWatchdog`.

#### 22.9.5 Run and the G5 plan

1. After `snap-p5.json` has passed (P5 correctness first): park the build as `game-copy/ts3native.asi.snap0340`, then **one clean night** of `node tools/harness/queue.ts tools/harness/queues/snap-p5b.json` (BP + IP, 10 min, `ReleaseLock=1`). Pass: no crash or hang, no `P5b: worker waited` line, `p5bWins` > 0, `p5bRefused[1]` 0, `p5bWatchdog` 0, `p5bSimAcq` > 0, verify M2/M3 0, Mode=2 still on (snap-audit-report P5 and P5b lines).
2. **G5 for P5b**, in one load with `--ab routesnaprel` (switch `p5bRelease`, ABBA slices, seed 12345, BP and IP, clean night, machine load line ok). Pass: it/s with the switch on ≥ off − 2%, the sim's keyed waits at the steering keys (`blockKey` `0x82EDB0` / `0x82F0B0` callers, `wait-ab.ts`) lower with it on, 0 new sim-thread waits, verify M2/M3 0, `p5bWatchdog` 0. Expected [inferred]: the steering share of the waits during P5 jobs moves (docs/81 cap ~6-7 ms/s BP for all jobs; only ReplanFromPosition jobs lend here, so less). The `routesnap` A/B of §22.7 stays the P5-vs-A10 comparison.
3. Then widen admission (§22.9.4 items 1-2) by what G5 shows as the next closer.

| Work | Hours |
|---|---|
| This slice (p5b.cpp, hooks, counters v62, threaded selftest, report line, switch, queue, docs) | ~4.5 |
| `snap-p5b` clean night + reading | ~0.5 + 1 clean night |
| G5 A/B for P5b + reading | ~0.5 + 1 clean night |
| Admission for read-only gate leaves (closure read, selftest) | ~2-3 [inferred] |
| docs/88 design G in the window | ~3-5 [inferred] + 1 clean night |

### 22.10 P5b gates: the lent lock also goes to the sim's read-only gate leaves (0.34.2, counters v63)

> **Changes 2026-10-19:** new subsection. Build only; the game was not run and no asi is parked. Code: `native/ts3native/p5b.cpp` (`P5bGate`, `P5bGate0Hit`, `P5bAllowed` returns the class, `P5bLock` counts it and gives a gate-0 miss back, `ApplyP5b` reads `ReleaseGates`), `p5b-test.h` (`TestP5b` extended). Shared lines touched: `routegate.cpp` 4 lines (2 thread-local declarations next to `SlGate`'s, the two existing `t_waitKey` lines in `RgEnter` now also set and clear `t_p5bSite` / `t_p5bSlot`), `ts3native.cpp` (v63 fields, version 0.34.2, counters version 63), `selftest.cpp` (`TestP5`'s layout line: 3102 int32, v63), `ts3native.ini` (`ReleaseGates`), `tools/probe/agent.js` (v63 fields), `tools/harness/profile-world.ts` (switch `routesnapgate`), `snap-audit-report.ts` (P5b gates line), docs/68 (P5b row). `p4.cpp`, `p4clone.cpp`, `p5.cpp` and `replay.cpp` are not touched. Ledger docs/51 §123 (I-94-350 to I-94-355). Offline only.

#### 22.10.1 Who waits for `+0x918` on the sim during jobs, and what each one does

Shares are the sim's keyed waits during jobs in the clean-night `bp-env-on` run (async + queue + D, BP, 10 min, sim wait 57.3 s = 95.5 ms/s) unless another run is named. Sources: docs/84 §1 and §4.1, docs/86 §1, docs/87 §1, docs/88 §1, docs/89 §1, docs/90 §1. "Admitted" = may take the lent lock while a P5 clone run runs.

| Sim acquirer (wait key) | What it does under `+0x918` | ms/s BP (share of sim wait) | Class | P5b |
|---|---|---|---|---|
| Steering, locomotion obstacle query `0x85FE10` (`RoutingWorld_ObstacleQuery 0x82EDB0`) | point queries, quadtree query counter (balanced), polygon caches | 19.7 (21%) | read (docs/83 §1) | admitted, 0.34.0 |
| Steering, avoidance `0x846D21` / `0x85B50C` (`0x82EDB0` from `RouteFollow_A` / `_B`) and the goal footprint gather `0x82F0B0` | same pair | 8.9 (9%) | read | admitted, 0.34.0 |
| Gate 0 `0x62EF7A` (`LotTable_GetOrInsert 0x62EAB0` from the transform wrapper `0x62EF30`; G-a after a steering release, G-b first touch) | a hit writes only its stack; a miss inserts (and may rehash) | 11.7 (12%); IP 5.3-6.2 | read on a hit, writer on a miss | **hits admitted, 0.34.2**; a miss waits |
| Gate 12 F-B `0x62F782` with second frame `0x76F15D` (slot position helper `0x76F0A0`) | `LotTable_Contains`: table read | 12.7 (`bp-p1b`; 69% of gate 12) | read | **admitted, 0.34.2** |
| Gate 12 F-C `0x631814` (front door, `IC_World_GetLotFrontDoorImpl`) | table read | 2.0 (14% of gate 12) | read | **admitted, 0.34.2** |
| Gate 12 F-G `0x631F40` (placement, `FootprintsNearPoint`) | table read | 0.8 (5% of gate 12) | read | **admitted, 0.34.2** |
| Gate 12 rest of `0x62F782` (F-A footprint level rebuild, F-D portal writer ICs, F-E) and `0x62FB74` (`GetIfPresent`: F-A, F-D, F-F) | the leaf reads, but the caller rebuilds footprint levels or writes the live portal objects the clone holds (cost, flags) | `0x62FB74` 2.4; F-A/F-D part of `0x62F782` not split | writer families | wait |
| Gate 10 `0x760BFF` (goal step of a sync plan) | lot planner Q, lazy lot and room graphs, lot table insert, footprint refcounts; then `Route_PlanLocked` | 3.6 (4%) | writer | wait (A10 `Replan`, docs/87) |
| `UpdateSimFootprint 0x833593` | footprint remove-all and re-insert, lot quadtree, lot table, portals | 8.3 (9%) | writer | wait (design U, docs/89) |
| `ObjectFootprintFromTool 0x8334CC`, `UpdateObjectLot 0x82D296`, `RemovePrivateFootprint 0x82A0F6` | same family | 2.0-6.8, 0.8-3.5, 0.2-0.8 | writers | wait (U phase 2) |
| Discourage remove / add `0x834890` / `0x8343B9` | footprint add/remove | 21.4 at P0; ~0 with D on | writer | deferred by D, not a wait now |
| Destroy, key `0x2000003` (`RtWaitJob`, not a `+0x918` acquire) | object lifetime: the job's `FindById` pointers | 8.8 (9%); IP 3.1-4.3 | lifetime | wait (design G, docs/88) |

So the read-only part that 0.34.0 left waiting is gate 0 (hits) and gate 12's read families: about **27 ms/s BP** (11.7 + 12.7 + 2.0 + 0.8), against the steering pair's 28.6 ms/s that 0.34.0 already admits. The writers (gate 10, the footprint writers, the gate-12 writer families) are about 18-27 ms/s and destroys 8.8 ms/s; they keep waiting.

#### 22.10.2 What is built [verified offline]

Switch `[RouteSnap] ReleaseGates=1` (default 0), only with `ReleaseLock=1`; runtime switch `p5bGates` (`--ab routesnapgate`, +0x3068). `RgEnter` marks its own `+0x918` wait (outermost non-worker gate entry, enforced) with the site and the gate's return slot. While the lock is lent, `P5bAllowed` admits, besides the holder's recursion and the steering frames, the sim thread (the jobs' owner, outside a job callback) in such a wait when:

1. **gate 12** (`LotTable_Contains`) and the wait key is `0x631814` (F-C) or `0x631F40` (F-G), or the key is `0x62F782` and `PortalsForObject`'s own return (P1b's second-frame offset, `slot[7]`) is `0x76F15D` (F-B). Every other gate-12 caller waits as before;
2. **gate 0** (`GetOrInsert`): the sim takes the lent lock, then checks with `LtFind` (our walk of the table, the one SH and L1 use) that the key is in the table. A hit keeps the lock (the game's `GetOrInsert` then takes its hit path and writes nothing). A miss gives the lock back with the game's `Lock_Release`, clears its mark and waits for the job as before (`p5bGateMiss`). The check runs while the sim owns the lock, so neither the worker (it would first have to take the lock back) nor any other sim holder can change the table meanwhile.

Nothing else changes: the window, the retake points, `A_RUNNING`, the job-start rules (`g_rgOffSimOpen`, H2) and every other acquirer are as in §22.9. Counters v63: `p5bGateAcq[2]` (gate 12, gate-0 hits granted while lent), `p5bGateMiss`.

**Why these may run inside the window** [verified in our source and docs/84, docs/86, docs/90 unless marked]:
- The admitted leaves read only the lot table (and, for gate 0, nothing else under the lock). They call no managed code, fire no event, destroy nothing and wait for no job, so the sim never owns the lock while it waits for the job (A10's hazard) and the worker's retake always gets it back (the same argument as steering, §22.9.2 items 2-3).
- The clone run reads only the copy (§22.9.2 item 4), so a sim read of the live table cannot change its answer. The suspended IC frame keeps no lot-table pointer that a read could invalidate.
- The admitted callers' work after the gate leaves (`PortalsForObject`'s portal AddRef/Release, the slot position helper's reads, the transform's matrix reads) runs beside the clone run. The portal counts are interlocked while P4 is armed (H20a, `slRefSwap`), and the clone holds its own reference per portal (H20b), so a sim Release cannot delete a portal the clone uses. The excluded families are the ones that write what the clone reads: F-D writes the live portal objects (cost `+0x2C`, flags `+0x78/+0x7C`, docs/94 H20d), F-A rebuilds footprint levels.
- One gap is not new but gets wider [inferred, I-94-352]: an admitted caller's unlocked tail can still be running when the worker takes the lock back and, on a fallback (tripwire or refused answer), runs the game's own plan on live state. This is the same overlap as a queued job that starts in the gap after a sim release (docs/86 §1 side finding, docs/84 §7 item 6). 0.34.0 already had it for the steering callers' tails. With the answer taken (the normal case), the worker moves only the route's own list nodes. Live: fallbacks after a granted window are bounded by `m2Fb` and must show no new crash class.

#### 22.10.3 Offline proof (`TestP5b`, selftest)

The §22.9.3 test, extended. Jobs 0-39 keep the hold, 40-199 lend to steering only, 200-359 lend with `p5bGates` on. During each job the sim makes steering calls, tries, gate waits as `RgEnter` makes them on a fake stack frame (gate-12 reads F-B / F-C / F-G; gate-12 writer families: `0x62F782` with an F-A/F-D second frame, and `0x62FB74`; gate-0 hits and misses in a fake lot table read by the real `LtFind`), writer acquires (a plain acquire and the goal step's gate) that write the live word under the lock, and one destroy of the IC frame's object. New single-thread checks: the gate classes with the switch off and on (8 cases), and with a lent lock a gate-0 hit that keeps the lock and a miss that gives it back.

Results (build run with the full table; ranges over 7 passing runs: 2 build runs and 5 more):

| Sim acquires started during a job body: got the lock inside the job / all (mean wait) | held (40 jobs) | lent, steering only (160) | lent with gates (160) |
|---|---|---|---|
| steering | 0/11 (5.9 ms) | 79/96 (1.5 ms) | 149/174 (0.95 ms) |
| gate-12 reads | 0/3 (6.0 ms) | 0/21 (6.0 ms) | 40/46 (0.79 ms) |
| gate-0 hits | 0/1 | 0/21 (5.6 ms) | 22/25 (1.1 ms); over the runs 14-29 of 19-36, 0.55-2.4 ms |
| gate-12 writer families | 0/3 | 0/17 | 0/25 (5.2 ms) |
| gate-0 misses | 0/2 | 0/10 | 0/12 (5.6 ms; each got the lent lock, found no entry and gave it back) |
| writers | 0/3 | 0/43 | 0/58 (5.4 ms) |

- **Share admitted:** in the steering-only phase the gate reads are 31-40% of the sim's wait time during job bodies (this test's mix, not the game's). With the gates admitted their own wait per job drops by 49-80% over the runs; the total wait per job stays about the same (3.1-4.6 vs 3.9-4.9 ms), because the sim then reaches more writer waits in the same job. That is the docs/84 §1 rule ("gains do not add") in miniature.
- No holder other than an admitted class during a job body, no writer or destroy inside a window, no gate-12 writer family or gate-0 miss inside a job, frame objects intact (no use after free: the page is freed by the destroy after `RtWaitJob`), the live word balanced at the IC's tail, answers equal to the held baseline (320 taken; 40 livelock tripwires answered by the game's plan), door asks under the hold, no hang, watchdog 0. Lent share of job time 92.9-93.2%.

Other checks: `build.cmd` selftest ok (twice) and 5 more selftest runs ok; `steerro-test` seeds 1 and 2 x 3000: ok, 0 WARNING; `node tools/hook-sites.ts --check`: 452 addresses, 0 not in docs/68 (new P5b row; no new site); `node tools/check-docs-code.ts` ok; `snap-audit-report.ts --self-check` ok; `node --check tools/probe/agent.js` ok. DLL: `native/ts3native/out/ts3native.asi` in the build worktree, sha256 in the commit message of this change (not parked in `game-copy/`).

#### 22.10.4 Expected live gain [inferred]

Let *f* be the share of the sim's job-time waits that falls inside a lent window: the share of job time that is a taken `ReplanFromPosition` clone run, times 0.93 (lent share of those). *f* is not measured yet; the `snap-p5b` night gives it as `p5bWinUs` over `asyncUs`.

| Step | Cap (BP, all job time lent) | Realistic [inferred] |
|---|---|---|
| 0.34.0 steering (docs/81 §6 cap for a steering-only change) | 28.6 ms/s keyed; ~6-7 ms/s by docs/81 | 2-7 ms/s x *f* |
| **0.34.2 gates** (gate 0 hits 11.7, gate-12 F-B 12.7, F-C 2.0, F-G 0.8) | ~27 ms/s (IP: gate 0 5.3-6.2 plus its gate-12 share) | **~5-9 ms/s x *f*** (about a third of the cap, as for H2 and U: a removed wait meets the next writer or destroy wait in the same iteration) |
| Both together | ~55 ms/s keyed | ~8-14 ms/s x *f* |

Overlaps: with `[SlotEnabledRO]` (SH) on, F-B already passes its gates without the lock, so the gates step adds only SH's fall-backs (`slFb`). With `[SteerRO]` on, steering runs read-only and the 0.34.0 part adds little (§22.9.2 item 6). With H2 on, part of the gate-0 G-a waits is already gone (docs/86 §5).

**What design G (docs/88) adds on top:** destroys are 8.8 ms/s BP (3.1-4.3 IP), realistic 3-6 ms/s BP. G does not depend on lending: it parks one reference and lets the destroy run during any job, so its gain is not scaled by *f*. Inside a window it also removes the last non-writer reason for the sim to wait on a lent job; the writers (~18-27 ms/s) then remain, and they need design U and A10 `Replan`, not admission.

#### 22.10.5 Run and the G5 plan

1. After `snap-p5b.json` passes: park as `game-copy/ts3native.asi.snap0342` and run the same queue with `"RouteSnap.ReleaseGates": 1` (BP + IP, 10 min, clean night). Pass: as §22.9.5 item 1, plus the P5b gates line shows grants > 0, `p5bGateMiss` small, 0 new crash class, 0 `P5b: worker waited` lines.
2. G5 in one load with `--ab routesnapgate` (ReleaseLock on in both halves). Pass: it/s on ≥ off - 2%, keyed waits at `0x62EF7A`, `0x631814`, `0x631F40` and the F-B key (P1b second frame) lower with the switch on, 0 new sim waits, verify M2/M3 0.

| Work | Hours |
|---|---|
| This slice (wait-site table, gate admission, counters v63, threaded selftest, switch, report line, docs) | ~2.5 |
| Gates night + reading | ~0.5 + 1 clean night |
| G5 A/B for the gates + reading | ~0.5 + 1 clean night |
| docs/88 design G (independent of P5b) | ~3-5 [inferred] + 1 clean night |

### 22.11 P5c: the routing lock free during the clone search (0.35.0, counters v65)

> **Changes 2026-10-19:** new subsection. Build only; the game was not run and no asi is parked. Code: `native/ts3native/p5c.cpp` (new), `p5c-test.h` (new, `TestP5cIn`, run from `TestP5b`), hook lines in `p5b.cpp` (`P5B_FREE` admission and count, `g_p5cJob`, `ApplyP5c` call, FreeLock FAIL line), `p5.cpp` (`P5cOnStart` after the cut, `P5cLend` / `P5cTake` in place of `P5bBegin` / `P5bEnd`, the stale line, 4 declarations), `rtsites.cpp` (`RtWaitJob` lent-owner test, `RT_DESTROY` park, `P5cNrEnter` for D2, the flush at destroy / save / closing / teardown entries), `routegate.cpp` (coarse-gate D2 through `P5cNrEnter`), `ts3native.cpp` (declarations, `RunPlan`, `WaitAsyncDone` / `WaitJobDone` hand-over brackets, two `P5cFlush` calls in `GetOptionHook`, counters v65, version 0.35.0, include), `selftest.cpp` / `p5b-test.h` (layout lines, include, `g_p5bTailW`, call), `ts3native.ini` (`FreeLock`), `tools/probe/agent.js`, `tools/harness/profile-world.ts` (`routesnapfree`), `snap-audit-report.ts` (P5c line, T-G1 / hand-over gate), `queues/snap-p5c.json` (new), docs/68 (P5c row). `p4.cpp`, `p4clone.cpp` and `replay.cpp` are not touched. Ledger docs/51 §125 (I-94-370 to I-94-378). Based on master 0.34.3.

P5b keeps A10's rule "a job is live, so the worker holds `+0x918`" and lends the lock to two bounded caller classes. P5c drops the rule for the clone search: the worker holds `+0x918` only at the cut (START, unchanged) and from the retake to the end of the job (the answer or the fallback plan, the IC's tail). Every sim acquire that is not a gate wait may take the lock during the search, and destroys run in it.

#### 22.11.1 What is built [verified offline]

Switch `[RouteSnap] FreeLock=1` (default 0), only with `ReleaseLock=1` (P5b's window, its retake points and its prerequisites), else `FAIL route snapshot P5c`. Runtime switch `p5cFree` (`--ab routesnapfree`, +0x307C). A verify job keeps the hold, as in P5b.

| Part | What it does | Counters (v65) |
|---|---|---|
| Window (worker, `P5Plan`) | `P5cLend` publishes `g_p5cJob`, then opens P5b's window; `P5cTake` takes the lock back (P5b's retake), then clears `g_p5cJob`. The door-ask and tripwire retakes are P5b's | `p5cJobs` |
| Admission (`P5bAllowed`) | while `g_p5cJob`, a sim-thread acquire outside a job callback with no gate wait open (`t_waitKey` 0, or the C-A rebuild's own key `0x80E5B0`) gets the lent lock: writers (`UpdateSimFootprint`, footprint tool, lot update, private footprint, discourage, C-A), steering, the plain acquires of any other caller. Gate waits keep P5b's rules: gate-12 read families and gate-0 hits with `ReleaseGates`; site 10 (sync plans' goal step, or `Route_PlanCommon` with G10-C), sites 1-9 and 11 (lot planner, Q, lazy graphs), gate-0 misses, the coarse rebuilds 13-14 and the gate-12 writer families wait for the job as before. A gate-0 miss given back keeps its key, so its retries are not taken for plain acquires (the first offline run caught that case) | `p5cAcq` |
| Stale answers (`P5cStale`, after the run) | the START cut records `g_spWrites` per job (`P5cOnStart`). At the retake, any recorded routing write since the cut (writer leaves W1-W6, footprint core and private, lot removes, grid, lot / epoch world events: §21.15.2) refuses the clone answer with reason `epoch`, and the game's own plan answers under the retaken lock, as every P5 fallback. Split by when the writes landed | `p5cStale[2]` (0 only before the window, 1 inside it) |
| Destroys (design G, docs/88 §5.1) | `RT_DESTROY` while a P5c window is open, on the sim outside a job callback, with no D-X record for the id and room in the graveyard (512): `ObjectService_FindByIdAddRef 0x9395A0` parks one reference, and the destroy runs at once, without D2's clone-run wait and without the job wait. The non-routing family count (`g_nrN[2]`) still counts it, so a plan that saw it falls back (`m2FbNr`). Otherwise today's path | `p5cParked`, `p5cKeptWait[4]` |
| Flush | on a non-worker thread outside a job callback, with `g_rgOffSimOpen` raised and no job running (else refused and kept): the parked list is taken under an SRW lock and each object released with the game's `0x7460F0`, oldest first. Points: the end of every destroy, save, travel / quit and world init / teardown entry (`RtEnter`), and the START / READY polls (`GetOptionHook`, next to `DiscPoll`). T-G1: an object whose count at `+4` is below 1 is left unreleased | `p5cFlushed`, `p5cFlushRefused`, `p5cPendMax`, `p5cAgeMaxUs`, `p5cCountLow` |
| No wait under the lent lock | `RunPlan` on the owner with the lent lock held plans on the sim thread without waiting for the job (`P5cPlanHere`). `WaitAsyncDone`, `WaitJobDone` and the D2 entries (`P5cNrEnter`) hand the lock back when the waiting sim owns it: every level released, the whole job waited for (so a D2 writer cannot write into a re-armed clone run), the levels taken again through the pump. A hand-over is a tripwire: logged, and `FreeLock` is off for the rest of the session | `p5cPlanHere`, `p5cHandOver`, `p5cOff` |

#### 22.11.2 What the suspended IC frame holds, and how each object can go [verified where a source is given]

| Object | How the frame (or the clone run) holds it | How it is freed | P5c |
|---|---|---|---|
| The route | the IC's own AddRef / Release (vtable `+0x10` / `+0x14`) around its work (a10.cpp header, docs/87 §2) | last Release | safe without a park |
| The options object, the out list `route+0xE0` | owned by the route (§22.9.2 item 4) | with the route | safe |
| Start and goal records | plain 64-byte values in the IC's vectors (I-94-101) | not objects | safe |
| The routing object (the Sim) and its components | `Route_PlanCommon` and helpers look it up with `FindById` (no AddRef) before `Route_PlanLocked` (docs/88 §3.2) | `DestroyById`, then the last Release (docs/88 §3.1) | a destroy in the window parks a reference: the block stays until a no-job flush (H-b, H-c removed) |
| Goal footprint owners, ignore-list ids, portal owners | looked up by id inside the plan, mostly with AddRef / Release pairs (docs/88 §3.2) | as above | in a taken job the live plan does not run in the window; the fallback runs after the retake and sees a parked object as gone (H-d, [inferred]) |
| Live portal objects in the clone | the clone's own reference per portal (H20b), interlocked counts while armed (H20a) | last Release | unchanged |
| Lot planner Q, lazy lot and room graphs, lot table | shared state, not held by pointer across `Route_PlanLocked` [inferred]: `Route_PlanLocked` takes `+0x918` itself and applies pending updates first (docs/87 §2, `0x82C733`), and A10 without G10-C already runs a whole job between a sim goal step and its `Route_PlanLocked` | writers rebuild or invalidate | gates 1-11 kept out; nested writes under an admitted hold remain (§22.11.6 R3) |

#### 22.11.3 Every site that read "job running = the worker holds `+0x918`" [verified in our source]

| Site (file) | What it assumed | P5c |
|---|---|---|
| `RtWaitJob` owner shortcut (rtsites.cpp) | a thread owning `+0x918` means the worker is outside its job body | **changed**: an owner of the lent lock waits (and hands it back); other owners as before |
| `RT_DESTROY`, closure #4 | wait for the job (lifetime) | **changed**: parked in a window; kept waits for D-X ids, full graveyard, off sim, callbacks |
| `RT_SAVE` / `RT_BRD` / `RT_LOTSAVE` (#6), `RT_CLOSING` | wait for the job, `rtBusy`, starts held | unchanged: still wait (rare; a save while a route's plan is outstanding is not proven safe) |
| `RT_TEARDOWN` | clear the lock with no job | unchanged; flushes first when no job runs |
| D2 `P4NrEnter` (destroy, save, BRD, lot save, closing, coarse gates 13-14) | the writer waits for the clone run | unchanged, except parked destroys skip it; entered through `P5cNrEnter` (hand-over if the lent lock is held) |
| D3 physics mutators (`g_qtCs`) | the clone run's physics reads serialized | unchanged |
| `WaitAsyncDone` (`RunPlan`, `RtWaitJob`, `DiscDrain`), `WaitJobDone` (collect, `DropJob`) | the owner pumps until the job ends | unchanged, plus the hand-over bracket |
| `RunPlan` (a sync plan on the owner) | wait for the job | **changed**: with the lent lock held, plan here; otherwise wait (site 10 keeps sync plans out of the window) |
| H6 borrow (`LockAcquireHook`, `RgEnter`, `CaEnter` in callbacks) | the worker holds the lock while it waits in a callback | unchanged: windows close before door asks and tripwires; `P5B_FREE` is never granted inside a callback |
| `LockAcquireAsync` pump, `g_rgOffSimOpen`, `ServeAsync` start | no job starts while a guarded call is open | unchanged; the flush raises `g_rgOffSimOpen` too |
| `RgEnter` gate waits | wait for `+0x918` while a job runs | admitted per P5b; others wait; a gate nested under the sim's lent hold runs (the sim is the owner) |
| G10-C, H2 (`locowin.cpp`), `G0wDrop` | job starts and sync plans | unchanged: no job starts inside a running job, site 10 is kept out |
| Discourage D (`DiscDefer`, `DiscDrain(!force)`), D-X (`DiscOnDestroy`) | defer while a job runs; D-X relies on the destroy wait | unchanged; D-X ids keep the wait |
| Design U (`UpdateSimFootprint`) | not built | its acquire is a plain writer acquire: admitted |
| Read-only shadows (`lotfd`, `obstructro`, `slotro`, `steerro` S2) | answer from a shadow while a job runs | unchanged; S2 gives up on a sim write beside it (its tripwire), which is now more frequent |
| steerro QL tripwires (`steerSimTreeWrite`, `steerSimCacheWrite`) | a sim tree write during a job races the job's readers | counts rise (sim writers now run in jobs); the job reads the clone, not the live tree |
| `RtM1Allows` (refuse START while the sim owns the lock) | | unchanged |
| Replay consumer (non-sim) | | not admitted; while it waits inside `Lock_Acquire` a window is refused (`p5bRefused[2]`), more often since 0.34.3's consumer order |

#### 22.11.4 Offline proof (`TestP5cIn`, selftest)

Single-thread: park refused without a window, inside a callback, for a D-X id, with a full graveyard and for an unknown id; a parked object survives the game's destroy and is freed by the flush only when no job runs; T-G1 keeps an object with count 0. Threaded, in TestP5b's fake world (real CRITICAL_SECTION for `+0x918` with the game's count, the worker thread running each job as `ServeAsync`): 30 held jobs, 120 P5b jobs with the gates, 240 FreeLock jobs. The fake clone run answers the cut's write count, the game's plan the live count, so an answer older than the IC's tail is visible. The sim mixes steering, gate-12 reads, gate-0 hits and misses, gates kept out (sites 3 and 10), writers (1 in 16 a recorded routing write), saves, sync plans under a lent lock (`RunPlan`) and one destroy of the frame's object (a page freed by its last Release). From job 380 the sim makes one save while holding a lent lock (the hand-over tripwire); the next jobs run as P5b.

Results, one run (ranges over 6 passing runs: the build run and 5 more):

| Sim calls started in a job body: got the lock (destroys, saves: finished) inside the job / all (mean wait ms) | held (30) | P5b + gates (120) | P5c (240) |
|---|---|---|---|
| steering | 0/2 (6.1) | 29/36 (1.5) | 283/305 (0.60) |
| gate-12 reads | 0/2 | 10/14 (2.0) | 111/119 (0.50) |
| gate-0 hits | 0/2 | 7/10 (2.1) | 93/100 (0.43) |
| writers | 0/9 (6.1) | 0/34 (5.9) | **260/279 (0.61)** |
| sync plan acquires (then `RunPlan` on the sim) | 0/0 | 0/7 (5.3) | 25/27 (0.74) |
| destroys of the frame's object | 0/6 (6.0) | 0/33 (5.8) | **88/113 (1.35)**, all parked |
| gate-0 misses, gates kept out, saves | 0/1-2 | 0/3-7 | 0/26, 0/67, 0/29 (4.5-5.0) |
| acquires that no longer wait (all acquire classes) | 0% | 41% (20-49%) | **84% (82-86%)** |

- **Never a stale answer:** every FreeLock job's answer equals the live world at its tail (asserted). Of 231-233 windows, 65-198 answers were taken and 42-175 refused stale (18-76%), 11-22 with writes inside the window and the rest with writes only between START and the window (52-606 recorded writes per 240 jobs, by timing). P5 as built takes those pre-window answers: in the P5b phase 17-95 of 120 answers were older than the tail.
- **No use after free, no deadlock:** 0 faults (freed pages), 0 bad holders, 0 frame objects freed under a live frame, no hang (5 s watchdog per job), 1 hand-over that waited for the job, took the lock back and turned FreeLock off (the next job opened no P5c window), graveyard empty after each job, T-G1 0.
- **Sim wait per job did not drop in this mix** (4.2-5.4 ms in all phases): each wait that remains (a save, a kept gate, a gate-0 miss, a destroy outside the window) lasts the rest of the job, and with most calls no longer blocked the sim reaches one of them in nearly every job. That is docs/84 §1 ("gains do not add") again; the game's mix is the §22.10.1 table, where the remaining waits are gate 10 (3.6 ms/s), gate-0 misses and the gate-12 writer families.
- Not covered offline: `RtEnter` itself (the test calls `P5cPark`, `P5cNrEnter`, `RtWaitJob` and `P5cFlush` in its order), the `nr` refusal of a parked destroy, door asks with a managed call.

Other checks: `build.cmd` (selftest) ok and selftest 5 more runs ok; `steerro-test` seeds 1 and 2 x 3000 ok, 0 WARNING; `node tools/hook-sites.ts --check`: 453 addresses, 0 not in docs/68 (P5c hooks no new site); `node tools/check-docs-code.ts` ok; `snap-audit-report.ts --self-check` ok; `node --check tools/probe/agent.js` ok; `queue.ts queues/snap-p5c.json --dry-run` ok.

#### 22.11.5 What only a live run can prove

1. T-G1 0, `p5cFlushed` = `p5cParked` at the end, `p5cAgeMaxUs` under ~100 ms, 0 hand-overs, no `FreeLock off` line.
2. Destroys parked beside a clone run cause no fault: the clone run does not read what `DestroyById` writes (owner maps, lot per-cell vectors, update list; docs/88 §3.3 is the live plan's direct closure, the same code) [inferred, I-94-372]; any crash in `0x939xxx`, `0x935xxx` or `0x64xxxx` stops the run.
3. Fallback plans after writes inside the window do not crash and give normal routes (R3 below).
4. The stale-refusal rate: `p5cStale` over `p5cJobs`. If the pre-window part dominates, a window-based rule (refuse only writes after the window opened, the skew P5 already accepts before it) is the next decision (~1 h).
5. Door-ask wait (`m2DoorWaitUs`): the sim now blocks less often, so it may reach the pump later when an ask's managed call waits for it.
6. The keyed sim waits at the writer keys (`0x833593`, `0x8334CC`, `0x82D296`, `0x82A0F6`) and the destroy key `0x2000003` inside P5c jobs drop.

#### 22.11.6 Risks

| # | Risk | Handling | Tag |
|---|---|---|---|
| R1 | A tripwire retake inside clone-run code that holds a game lock which an admitted sim writer waits for while holding `+0x918` (I-94-343, now with writers admitted) | P5b's retake watchdog names the owner; livelock tripwire 0 in every P4 run | inferred, open |
| R2 | A parked destroy beside the clone run (no D2 wait) | object memory parked; its family count refuses the answer; live proof item 2 | inferred |
| R3 | A writer admitted in the window nests lot planner / lot table / lazy graph work (gates under the sim's own hold), then a stale fallback runs the game's `Route_PlanLocked` after it | the fallback is a fresh `Route_PlanLocked` (own `+0x918`, pending updates applied); A10 already interleaves a job between a goal step and `Route_PlanLocked` | inferred, live item 3 |
| R4 | A wait for the job under the lent lock that our brackets miss | every job wait we own is bracketed; an unknown one would hang with the 2 s lock-busy line naming the sim | inferred |
| R5 | Hand-over itself: the worker runs the answer and the IC's tail while the sim's own `+0x918` section is suspended | tripwire, FreeLock off after the first; expected 0 | design |
| R6 | High stale-refusal rate turns gains into fallback plans on the worker under the lock | measured by `p5cStale`; window-based rule ready to decide | measured offline only |
| R7 | Visible lag of the free (render node, physics shape, managed release) until the next flush point | same tick usually; `p5cAgeMaxUs` | inferred |

#### 22.11.7 Run and the G5 plan

1. After `snap-p5b.json` (and its gates night) passed: park the build as `game-copy/ts3native.asi.snap0350`, one clean night `node tools/harness/queue.ts tools/harness/queues/snap-p5c.json` (BP + IP, 10 min, `ReleaseLock=1 ReleaseGates=1 FreeLock=1`). Pass: §22.11.5 items 1-3, the P5 / P5b / P5c lines of `snap-audit-report.ts`, verify M2/M3 0, no crash or hang.
2. **G5 for P5c** in one load with `--ab routesnapfree` (ReleaseLock and ReleaseGates on in both halves, ABBA, seed 12345, BP and IP, clean night, machine load line ok). Pass: it/s on ≥ off - 2%, keyed waits at the writer keys and `0x2000003` lower with it on, 0 new sim waits, verify M2/M3 0, T-G1 0, 0 hand-overs. Expected [inferred]: the writers (~17-25 ms/s BP) and destroys (~9 ms/s) times *f* (§22.10.4), about a third of it after the next waits take their share, minus the fallback plans the stale rule causes.

| Work | Hours |
|---|---|
| This build (p5c.cpp, hooks, counters v65, threaded selftest, report line, switch, queue, docs) | ~6 |
| `snap-p5c` clean night + reading | ~0.5 + 1 clean night |
| G5 A/B for P5c + reading | ~0.5 + 1 clean night |
| Window-based stale rule, if item 4 asks for it | ~1 |
| Retry once on a fresh cut instead of the fallback (not built: needs a worker-side cut in p4.cpp) | ~2-3 [inferred] |

### 22.13 P5 / P5b / P5c after one clone per session (0.35.9, lane H, no counter)

Lanes A (0.35.5, soft resync instead of rebuilds), B (0.35.3, a replaced clone marked bad), D (0.35.6, shared cuts), F (0.35.7, the 64-table cap) and G (0.35.8, child table) changed the replay clone's life and were checked only in P4 shadow mode (`Mode=1`). Before live nights on `Mode=2`, an offline audit of `p5.cpp`, `p5b.cpp`, `p5c.cpp` and the provider calls they make (`p4clone.cpp` cut / acquire / release, `replay.cpp` epoch state). No game run.

#### 22.13.1 Findings

| # | What | Verdict | Change |
|---|---|---|---|
| 1 | A lock-key apply that keeps failing (an origin no later table has, or 64 partial applies) refused every acquire, so every `Mode=2` job fell back to the game's plan, until a clone rebuild. Since 0.35.5 no rebuild comes, so that was the rest of the session (the same class as lane F's cap, on the failure path) | verified (source `PcAcquireBody`; selftest (d) fails on 0.35.8: no rebuild asked after 8 failures) | 8 failed applies in a row (`kPcKeyFailMax`) ask one rebuild (`g_rpNeedEpoch`, the build log names `p4clone.cpp`); the new clone's footprints hold live sets only. Both modes: a shadow and a P5 job use the same acquire |
| 2 | `Mode=2` and a bad clone (lane B `g_rpBad`): `PcAcquireBody` refuses it (`mat`, sub `noclone`), `P5Plan` runs the game's plan (`m2Fb[mat]`), no window is lent | verified (source; selftest (b)) | none |
| 3 | Shared cuts (lane D) in `Mode=2`: `PcBorrow` returns 0 unless `snP4Mode == 1`, `PcCutFn` clears pending slots when the mode is not 1, `P4ParkCur` is `Mode=1` only. A P5 START during a running job gets no cut and plans as A10 | verified (source; selftest (c)) | none |
| 4 | Lane F's fix covers `Mode=2`: 70 taken jobs with a new lock-key table each keep one table, every answer the clone's, the P5b/P5c window lent each time | verified (selftest (a)) | none |
| 5 | Nothing in P5, P5b or P5c is reset at a clone epoch: they read `g_spWrites`, `g_async`, the lock and their own cut table (`g_p5cCut[seq & 15]`); `m2Trips` (3 = off) and `p5cOff` are per session by design | verified (source) | none |
| 6 | P5c parked destroys hold game object references, not clone memory; the graveyard (512) is flushed at no-job points (destroy, save, closing, teardown entries; START/READY polls), never at a clone build. The destroy itself runs in the window, so its footprint removals are recorded then (lane G's child table sees them as before) | verified (source); no interaction with lane G inferred | none |
| 7 | Growth over a long clone life: the grid and key copies are refcounted and replaced on change, the working copy reuses its buffers, the A* object is dropped only on discard or stamp wrap (as before lane A), `g_rpForce` / `g_rpBadQ` / `g_rpUnk` reset at every cut. Open: `g_rpSoftPend` (64) entries of a lot that never reaches a batch (a lot left out of the clone) are cleared only at an epoch; such a lot is then never forced again and its misses end in the fresh-count rebuild (32 batches) as before. Replay layer, not a P5 path | inferred | none |

#### 22.13.2 Checks [offline]

`TestPcMode2` (selftest, P4 part B world, the test thread as the worker, `world+0x918` the game's lock through P5b's lock fakes, `ReleaseLock=1 FreeLock=1`): (a)-(d) above. Selftest 9 runs: 8 ok, 1 at the P5c hand-over assert (`p5c-test.h` ~315, the known flake another lane owns); steerro-test ok.

#### 22.13.3 Run

No new run of its own: the first `snap-p5*` night on 0.35.9 (`game-copy/ts3native.asi.laneH`) carries it. Pass: no session-long `mat`/`copy` run in `m2Fb`, and a clone build log "asked by p4clone.cpp" only after a run of key refusals.
### 22.12 The `TestP5cIn` flake: a test race, not P5c (0.35.7, no counter change)

`TestP5cIn` failed in about 1 run in 20. Two asserts were reported: line 315 (bad flags) on 0.35.2, and line 316 (count low, one hand-over, hand-over job, no P5c job after it) on 0.35.4.

#### 22.12.1 What fails, and why [verified in our source, reproduced offline]

- **Reproduced:** `P5c FAIL: bad 1 (at 7:1)`: a save in the test finished while a job body ran. This happened in 1 of 14 serial runs on master 0.35.5 and in 2 of 100 runs (4 parallel lanes) of master's test with the P4 assert at selftest.cpp:7599 disabled.
- **Cause (test):** the test's worker (`P5bWorker`, p5b-test.h) published `A_RUNNING` with no check of `g_rgOffSimOpen`, and the test's save and destroy left out the `g_rgOffSimOpen` hold that `RtEnter` takes. In the game, `RT_SAVE` (#6: `rtBusy` + `g_rgOffSimOpen`, then `RtWaitJob`) and `RT_DESTROY` (`g_rgOffSimOpen`, then the wait) publish the hold first. ServeAsync starts a job only after its Dekker check (`A_RUNNING`, then `g_rgOffSimOpen` read again, back off if set). So the game never starts a job between a save's "no job runs" check and the save's end. The test could: the worker held `+0x918` but had not yet published `A_RUNNING`, so `RtWaitJob` returned at once and the job body then ran during the "save". A destroy outside the window had the same gap (`P5cBadAt(6)`, or a frame object freed before the job's tail).
- **Line 316 (hand-over):** not reproduced in about 400 runs: 160 runs of the fixed test with 0 P5c failures, plus the master runs above. The test now prints the four values (`count low +N, hand-overs +N, hand at i, P5c jobs after it`) before the assert, so the next hit names the failing sub-condition. Reading the code (§22.11.3) found no path to a second hand-over, a P5c window after `p5cOff`, or a parked count below 1 [inferred]. The likely gap is a tripwire that never fires in jobs 380-388, which fails `handAt < kN - 1`. That is a test-timing outcome and would show as `hand at -1` or `389` [inferred, unconfirmed].

#### 22.12.2 Fix

- Test: `P5bWorker` now runs ServeAsync's start loop (waits while `g_rgOffSimOpen`, takes `+0x918`, publishes `A_RUNNING`, reads the hold again, backs off). `TestP5cIn`'s save and destroy hold `g_rgOffSimOpen` around the wait and the flush, as `RtEnter` does. What the test proves is unchanged: saves and destroys outside the window still never finish inside a job body.
- Product (ts3native.cpp ServeAsync): a back-off now also calls `SetEvent(g_asyncDone)`. An owner that saw the brief `A_RUNNING` and entered `WaitAsyncDone` used to sleep until its 2 s timeout (one `watchdogs` count and a sim hitch up to 2 s). Every waiter loops on the state, so the extra signal is harmless [verified in our source; the stall itself was not seen in game].

#### 22.12.3 Other selftest flakes seen in these loops (not P5c, not fixed here)

- selftest.cpp:7599, P4 threaded: `snM[1]` (M1) = 1 in about 8% of runs, serial and parallel. This is the P4 lane's area (another agent owns p4.cpp). It blocks a run of 50 clean selftests in a row until fixed.
- selftest.cpp:1099 (save fallback counts) and 2184 (`LsOpenLog`): only with 4 lanes in parallel, likely files that two lanes share [inferred].
- Master with the 7599 assert disabled hung twice (CPU-bound, more than 25 min) in about 60 runs under 4-lane load. A rerun with a hang watchdog did not reproduce it, so where it hangs is unknown.
- The final 50-run loop on 0.35.7 was stopped by the host because memory was low, before it reported.

### 22.14 Selftest flakes behind the 50-clean gate (0.35.11, tests only, no counter change)

Goal: 50 clean selftest runs in a row, the gate for P5c going live (§22.12). Loops ran with 4 parallel lanes while a live game queue ran on the same machine (CPU load from the game plus the lanes). Master 0.35.10 failed in most such runs. Every failure below was in the test, not in shipped code. `ts3native.cpp` changes only its version string.

#### 22.14.1 Causes and fixes [verified: cause read in the source, failure values seen, gone after the fix]

- **P4 threaded M1 (was selftest.cpp:7599, now the M1-M3 assert at the end of `TestPcThreaded`), about 8%:** a test race. The queued-STARTs phase (0.35.2) ran `RfStep()` before each START while the other job could still be queued or running. `RfStep`'s unrecorded kinds (portal list IC, lot table, polygon cache) then landed between that job's cut and its live plan, or before a START that shares its cut (`PcBorrow`, 0.35.6). The live plan saw the write and the clone did not, and the fake world does not count these kinds as nr bits, so the record was M1 instead of M5. The two earlier phases already keep these writes out of a job's window. Fix: with the other job queued or running, the phase now makes recorded writes only (they make the record stale, M5), as phase 1 does. The phase also prints its own M0-M5 classes. P4 shipped code is unchanged: in the game these families are D5 nr bits (§17).
- **Queued-STARTs coverage (`k.p4QCut + k.p4QCutMiss > q0 + qm0`):** under load every START found the other job already running (0 queued-job cuts, 190 shared). Fix: every 4th job is queued without a wake-up. The worker's 20 ms poll still takes it, so the next START finds it queued and takes the queued-job cut.
- **`TestP5cIn` hand-over (old line 316, now p5c-test.h ~327):** reproduced once under load with `hand at -1, hand-overs +0, count low +0`. That is the tripwire never firing in jobs 380-389 (no lent window was seen while a body ran), as I-94-421 predicted. No hand-over was attempted, so P5c had no fault. Fix: the job loop goes on past 390 (cap 1000) until the hand-over has happened and one job ran after it.
- **P5b steering ratio (p5b-test.h ~426, most loaded runs, e.g. steering 38 of 76):** the assert wanted more than half of all steering waits that start during a job body to be granted inside it. Waits that start in the held parts of the body (before the window opens, after the retake) can only be granted after the job, and under load those parts stretch. Fix: the ratio now counts only waits that start while the window is open (more than half of those granted inside it). Both old counts are printed with any failure.
- **P5b class coverage (`all[p][c] > 0`):** under load few sim steps land in bodies, and the rare classes (1-2 acts in 32) sometimes had none in a phase. Fix: a class with no start in a body yet in this phase goes first.
- **Parallel lanes only (`LsOpenLog`, line 2184):** the lot-stream, verify, LotSinCos and IdCache test files and the P4 jsonl had fixed names in `%TEMP%`, shared by parallel runs. They are now per process (the P4 jsonl is also deleted at the end).

#### 22.14.2 Runs [offline]

- Master 0.35.10 (with this load): 9 failures in about 28 runs (7 P5b ratio, 1 hand-over `hand at -1`, 1 `LsOpenLog`), then 6 in 48 (2 P4 M1, 2 `LsOpenLog`, 1 P5b ratio, 1 P5b gate-acquire coverage at p5b-test.h:414).
- 0.35.11 with only the P4 change switched off: M1 in 4 of 40 runs, each time in the queued-STARTs phase (its classes print `M0 1, M1 1`); nothing else failed. That pins the M1 to that phase.
- With the P4, hand-over, ratio and temp-file fixes: 32 of 32 clean (4 lanes). With the class-coverage fix too (0.35.11): 60 of 60 clean in a row (4 lanes), then 90 of 90 (6 lanes): 150 clean in a row, the gate met. `build.cmd` (all targets, `/W4 /WX`, its own selftest run) passes.
- The CPU-bound hang (§22.12.3) was not reproduced in these runs; see §22.14.3.

#### 22.14.3 Hang under load

Not reproduced: 0 hangs in 150 runs of 0.35.11 (4 and 6 lanes) and 0 in about 76 runs of master 0.35.10 (4 lanes, 240-300 s per-run limit, hung processes kept for a thread sample). Every failure seen ended at once (assert, exit 0xC0000409). Where the two earlier hangs spun is still unknown (I-94-427). Next hit: keep the process, sample its threads (EIP and stack per thread), and match the last printed test line.

### 22.15 Replay memory, consumer holds and the pool set over a long run (0.35.12, no counter change)

Input: `snap-p4-long` on 0.35.9 (2026-10-19 12:18-13:02 UTC, BP + IP, OptsInit=1). Correctness was clean (BP 7622 / IP 2777 compares, 0 M1-M3, 0 audit or lot mismatches, 0 faults). Every G3 / G4 / P3-B failure was cost or memory: the replay clone switched off at `ReplayCapMB` 128 (max 131.2 / 133.7 MB, BP at ~13 min), after which every shadow was M4 `nover/off`; cut cost 23.4 / 24.2 ms/s; consumer applying under `+0x918` 199 / 304 ms/s (longest hold 108 / 153 ms); sim cost 4.6 / 11.6 ms/s; `plOverlap` 2 / 4; `mat/timeout` 25 / 126. The selftest lanes ran beside both runs, so the ms/s numbers carry outside load; memory and `plOverlap` do not.

#### 22.15.1 Causes and fixes

| # | What | Verdict | Change |
|---|---|---|---|
| 1a | `RpTab` (replay.cpp's pointer tables) counted erased slots in `used`, and every grow doubled the capacity however few entries were live. Keys churn (live footprint addresses; BP freed 233k blocks, IP 540k), so the clone's `fps` / `old` tables grew for the whole session and every scan with them: `RpGc` after each hold, `RpRepin`, `RpOldGc` per insert, `RpUnify` and the map resync (both built reverse tables of every copy under `+0x918`) | verified offline (fake world: `fps` 1024 -> 4096 slots in 50k steps with ~45 live blocks on 0.35.11; 1024 throughout on 0.35.12); its share of the live 131 MB inferred | the rehash drops erased slots and sizes the table to its live entries (4x, at least 1024 slots; it may shrink) (I-94-458) |
| 1b | Queued `RP_LOTS` batches. Each carries the whole live map order (BP: 126k nodes x 20 bytes = 2.5 MB) plus its lot copies, and costs the consumer a whole-map resync under `+0x918`. With the consumer behind (lag max 7131 / 4966 records, 179 / 419 batches) the batches waiting in the ring are the bulk of the growth (about one batch per 150 records, so ~40 batches at that lag, ~100 MB) | inferred (sizes from source and the live counts; no memory breakdown counter) | one batch in flight: while the last `RP_LOTS` is not applied, a cut's rebase waits (forces and unknown keys put back, signature changes found again) and goes in one later batch; that cut publishes its records but no SYNC / AUDIT, and P4 refuses it (`noclone`). Log "rebase of N lot(s) waits for the batch in flight" (first 8, then every 1024th). Only with the consumer thread (I-94-459) |
| 3 | Long consumer holds: `RpUnify` built a reverse table of every clone copy per call (~130k puts on BP) and `RpMapResync` grew its three tables from 1024 slots by doubling (a rehash chain), both while holding `+0x918`; `RpGc` scanned every footprint slot after every ~1 ms hold | verified (source); the share of each in the 108 / 153 ms holds inferred | `RpUnify` puts only the copies of the footprints it moves; the resync tables are sized once; the GC runs every 16th hold or when caught up; fewer batches (1b) means fewer whole-map resyncs (I-94-459) |
| 5 | `plOverlap`: the sim's cut (rebase, clone build: tree and map pool pops, `RpOpEnter` under `+0x918`) ran while a `Mode=1` shadow on the worker (no `+0x918`, private pools by `g_plJobTid`) popped and pushed the same unlocked free lists. The counter saw only the job-enters-second order | verified (source: `P4ShadowRun` refuses to run while holding `+0x918`; `PcCutFn` takes it only for the cut); which live events were counted inferred (BP's 2 coincide with `snPcDiscard` 2) | one owner of the private pool set (`g_plSet`): the sim's cut and clone build only try it (`RpOpTry`; busy = the cut is deferred: nothing taken or published, P4's cut refused `noclone`, log "cut deferred, a P4 run owns the private pools"); the consumer tries too (busy = retry); a P4 run waits for it in `PoolsEnterJob` (the sim and the consumer hold it only inside `+0x918`, so a run that holds `+0x918` never waits on it) (I-94-460) |
| 2 | Cut cost counted the replay's audit hashing (`ReplayAuditEvery`; BP 10.1 of 23.4 ms/s): audit work, which the G3 gate leaves out | verified (source: `RpCut` runs inside `SpCut`'s timed span) | `spCutUs` excludes the `rpAuditUs` spent inside the cut (still reported as P3-B "live lot hashing"). The rest (P3 images, reader tiles 1.6 ms/s, rebases) is unchanged apart from 4 (I-94-461) |
| 4 | Sim cost: a rebase walked the whole live map three times per batch (pre-parent, FME copy, order) | verified (source) | the FME pass walks the nodes the first walk kept; with 1b, batches merge while one is in flight (I-94-461) |
| 6 | `mat/timeout`: the shadow's acquire waits (bounded) for the consumer to reach the cut; it timed out behind the lag | inferred (lag and timeouts both highest on IP) | nothing of its own: 1a, 1b and 3 (I-94-462) |

#### 22.15.2 Checks [offline]

Selftest `TestReplayLongRun`: (a0) one table, 1M distinct keys with at most 64 live: 1024 slots at the end; (a) the fake world for 60k steps and 12k cuts: largest clone table 1024 slots (0.35.11: 4096 by 30k steps and growing), replay memory flat after 20k steps (75 -> max 80 KB), 0 mismatches; (b) threaded mode with nobody draining between cuts: 1192 of 1200 cuts deferred, never more than one `RP_LOTS` in the ring, 7 batches, audits equal after the drain. `TestPools`: a job waits while the replay op owns the set, the replay op is refused while a job owns it, `plOverlap` stays 0. Selftest ok; steerro-test ok (K1-K8 on the game image).

#### 22.15.3 Run

`snap-p4-long` BP + IP on `game-copy/ts3native.asi.snap03512`, on a quiet machine. Pass: replay memory well under 128 MB for 20+ min (no cap switch-off), "waits for the batch in flight" lines while the consumer is behind, `plOverlap` 0, few "cut deferred" lines, consumer longest hold and `mat/timeout` down, 0 M1-M3. Not fixed here, so the G3 / P3-B cost gates may still fail: the whole-map order in each batch and its resync on the consumer (a delta format is the next step), P3 image builds in the cut.

### 22.16 `snap-p4-long` on 0.35.12: the IP lot mismatch, the BP M2, `noclone` and the long holds (0.35.13, no counter change)

Input: `snap-p4-long` on 0.35.12 (2026-10-19 18:40-19:18 UTC, BP + IP, quiet machine, `[OptsInit] Enabled=1`) and the 0.35.9 `snap-p3b` IP runs. Memory was fixed (BP max 62.7 MB, IP 76.8 MB, no switch-off; BP 10,092 compares). Still open: IP lot audit mismatches 3 in 3,824 plus 1 divergence (0.35.9 `snap-p3b` IP: 2 in 868), BP M2 plan 43, M4 9.93 / 12.61% (`nover/noclone` 997 / 638), consumer holds 206 ms/s (longest 186-206 ms), cut cost 17.7 / 23.3 ms/s, sim cost 6.2 / 11.0 ms/s. Code: `replay.cpp`, `pools.cpp` (`RpOpEnter` inline), `selftest.cpp`. Ledger docs/51 §137 (I-94-463 to I-94-467). Offline only; the game was not run.

#### 22.16.1 IP lot mismatch: lot `0x08F300536B484DF0`, Q 1

| Run | Log lines | Live / clone entries (Q 1) | Lot total |
|---|---|---|---|
| 0.35.12 IP 18:56 | 334, 345, 358 | 13,590 / 13,599 | 14,061 / 14,070 |
| 0.35.9 `snap-p3b` IP 13:14 | 282, 294 | 13,590 / 13,599 | 14,061 / 14,070 |

Two runs on two builds show the same lot, the same Q and the same counts, and the map totals are equal (122,891 / 122,891). So the clone holds 9 Q 1 leaf entries that live no longer has, while the map itself agrees [measured]. Each time, the lot stayed wrong until the next whole clone build (0.35.12: the build at line 361 after a P4 discard, then no more mismatches) [measured]. The other two 0.35.9 mismatches (`...84FC9A50` clone 4 fewer, `...956C2AB0` clone 36 fewer) are different lots and shapes, each seen once [measured].

**Why it persisted [verified, source]:** `RpAudit` only counted and logged a mismatch. Nothing forced the lot to rebase, so the wrong copy fed every P4 shadow on that lot until a whole rebuild.

**Which game write leaves 9 entries behind: not found.** The writers that reach a lot Q are hooked (W1 `0x665C50` and W2 `0x666750`; deferred removes reach W2 through the flush `0x666A40`, I-94-207). So the gap is either a remove path that does not end in W2, or a replayed remove that the clone's tree resolves differently. A stable count across two runs points at a deterministic sim action on that lot (inferred). The audit record holds only counts, so the entries cannot be named offline.

**Fix (0.35.13, I-94-463).** (a) An audited mismatch forces that lot to rebase at the next cut (`RpAuditForce`: the same force list as a write or a soft resync; log "forced to rebase at the next cut", first 16). The gate still counts the mismatch. (b) The first 4 mismatches per session with a known Q are named. The consumer's next hold (`+0x918` held, so live trees are stable) lists that Q's leaf entries on both sides (footprint key, class, FME `+0x10`, entry `+4` / `+8`), sorts and merges them, and logs the entries only one side has (first 12) plus a total line, before the forced rebase arrives. The next run therefore names the 9 entries by class and flags, which points at the writer.

#### 22.16.2 BP M2 plan 43: the stack theory does not explain it

Plan 43 matches 0.33.3 plan 55 and 0.33.1 plan 78 (§21.15, §21.16) in every field: start, goal, costs (33.2857 / 31.4671), goal records (15 / 16) and door pair (game `0x285900362D9533C0`, copy `0x6C1100337D22F4D0`) [measured]. 0.35.12 ran with `[OptsInit] Enabled=1`, which zeroes the options' hub references `+4` / `+0x34` on both sides before the ctor, and the M2 is still there [measured]. Static reads this round [verified disassembly]: the ctor `0x652BF0` writes only `+0x1C..+0x30`, `+0x4C..+0x60` and `+0xA0`. The hub compare `0x64FCE0` (called from `0x674F5D` and `0x674F7F`) reads only the two words at `+4` / `+0x34`. So with Enabled=1 both sides compare equal hubs, and I-94-380 (the copy's stack hub) does not cover this plan. I-94-380's single matching record with Enabled=2 was luck or a different stack (I-94-464).

The two doors are on different lots (`0x28590036...` and `0x6C110033...`). In every run the game pays 1.82 more to avoid the other lot's door. So something the live search sees and the copy does not makes door `...7D22F4D0` or lot `0x6C110033` more expensive or unusable for this Sim (inferred). Candidates:

- a lot or door permission read outside the door query. Door answers are replayed by key, and a key the live run never asked would have stopped the copy with `door-miss`;
- that lot's copy (rooms, portal costs) differing from live.

Not fixed. Next: a P4 option that dumps, for this goal, the door answers the live run recorded and the copy's lot `0x6C110033` portal records next to live (I-94-362's test).

#### 22.16.3 `nover/noclone`: the pool set taken for every cut

0.35.12's `RpCut` took the private pool set before anything else. When a P4 run owned the set, it deferred the whole cut: nothing published, P4 refused `noclone` [verified, source]. Only a rebase (13,086 BP cuts: 576 rebased lots) and a clone build need the pools. A cut that only publishes records, SYNC and AUDIT does not, and the sim's W1 hook already pushes records without the set.

**Fix (0.35.13, I-94-465).** `RpCut` no longer takes the set. `RpEpoch` tries it as before. The rebase tries it and, when busy, waits as for a batch in flight: forces and unknown keys are put back, P4 refuses that cut, and the log says "rebase of N lot(s) waits, a P4 run owns the private pools". A fault inside the cut still releases the set. The batch-in-flight deferral is unchanged (I-94-459): letting a cut through while lots it needs wait would need a per-lot stop in the clone run, which is not built. The log does not say how much of the 997 / 638 was pool contention (both causes stayed under 1,024 lines); the next run's two log lines split them.

#### 22.16.4 Consumer holds: the frees of replaced clone memory

The logged long records were `RP_EPOCH` (115-130 ms: freeing the old clone, `RpFreeClone`) and full `RP_LOTS` batches (119 lots, 122k map nodes, 81k footprints: 182-206 ms, which include freeing 119 old lots) [measured, log lines "record type N applied in M ms"]. Both freed inside one `+0x918` hold [verified, source].

**Fix (0.35.13, I-94-466).** A grave. The EPOCH and the batch move the replaced clone or lots there, dropping their portal references at once (those are live objects). Each consumer hold frees at most about 1 ms of it, in RpFreeClone's order (trees, map nodes 512 buckets at a time, lots, blocks 1,024 slots at a time, tables), with `+0x918` and the pool set held as before. The consumer also takes holds for the grave alone, except while a P4 hold is armed. A pool epoch and the switch-off free the grave first. Expected: the EPOCH record drops to near 0 ms, and a full batch by its free share (not measured offline).

**Not fixed:** the rest of a full batch (map drop, unify, the whole-map resync) and the cause of 119-lot batches (`g_rpForceAll` from a P4 release with an unknown dirty set). **Diagnostic (I-94-467):** every 5 minutes the consumer logs its time under the lock by record type and for the grave, so the next run splits the 206 ms/s into INS / REM / LOTS / EPOCH / SYNC / grave.

#### 22.16.5 Cut and sim cost

`snap-audit-report.ts` on the BP run: cut cost 17.7 ms/s (max 184.9 ms), of which reader tile builds 2.1, rebases 5.4 (max 184.7 ms, a forced all-lot rebase) and footprint copies 0.8; the rest is P3 image builds (bnm / grid 11,463 rebuilds each, R 578) [measured]. Nothing changed here this round. The all-lot rebase after a P4 release with an unknown dirty set (`nDirty < 0`) is the largest single item, and the P3 image builds are the largest share. Item 6 (IP compare rate) needs no fix.

#### 22.16.6 Checks [offline]

- Selftest ok. New, per seed: after the negative control (an insert with no record) the mismatched lot is forced (`g_rpAuditForced`), the next hold names the live-only entry (`g_rpDiffOnly[0]`), and two cuts later there is no new mismatch (before, the same lot mismatched at every audit). Seed 1: an EPOCH applied while a P4 hold is armed leaves the old clone in the grave; after the hold the grave is empty and audits stay equal. `TestReplayLongRun`, `TestPools` and the teardown memory checks pass with the grave.
- `steerro-test` ok on the Steam 1.67 image (K1-K8).

#### 22.16.7 Run

`snap-p4-long` BP + IP and `snap-p3b` IP on 0.35.13. Pass:

- lot mismatches are followed by "forced to rebase", and the same lot does not repeat;
- "audit diff" lines name the entries;
- fewer `nover/noclone` (the "waits, a P4 run owns the private pools" lines are the pool share);
- no "record type 5 applied in" lines;
- the 5-minute "consumer time under the routing lock by record" lines pick the next cut.

BP M2 plan 43 is expected to remain.

**Effort (hours, Claude):** logs and reports ~0.5, source trace ~1, disassembly ~0.25, fixes and tests ~1.25, docs ~0.5: **~3.5 h**. Left: the runs (~40 min per BP + IP pair).

### 22.17 `snap-p4-long` on 0.35.13: the lot mismatch named, a stale grid row, consumer INS time, P4-release rebases (0.35.14, no counter change)

Sources: `snap-p4-long` BP + IP on 0.35.13 (2026-10-20 00:01-00:38 UTC, quiet machine), `snap-p3b` IP on 0.35.13 (PASS: 0 lot and 0 image mismatches, so items 1-2 show only with P4 shadows on), the Steam 1.67 exe (capstone), our source. BP 10,177 compares, M4 4.00%, 0 lot mismatches; IP 5,501 compares, M4 5.73%, 0 M1-M3.

#### 22.17.1 IP lot mismatch: a replayed remove that keeps leaves [mechanism verified, trigger inferred]

The 0.35.13 "audit diff" named the 9 clone-only Q 1 entries of lot `0x08F300536B484DF0`: 3 footprints x 3 entries, classes `0xFEBF90` (child), `0xFEBD10` (lot floor) and `0xFEAE08` (box, id = the lot id), all FME `+0x10` `0x200` (level 0), entry `+4` / `+8` `0xFFFFFFFF`. The forced rebase fixed it at the next cut (one "forced" line, no repeat) [measured].

`LotQuadTree_ApplyRemove 0x666750` (W2) erases every map node of the id and of `~id` (the children; the child class `+0x7C` is `0x6262B0` = ~parent's id) on its Q, but calls the leaf remove `0x666010` only when the footprint's bounds for the FME's level (vtable `+0x2C`, level = FME `+0x10` byte) are not flat (`ucomiss` / `lahf` / `test ah,44h` / `jnp` at `0x666858..0x666873` and `0x666972..0x66698D`: min x == max x or min z == max z skips it); `0x666010` itself returns without removing when those bounds do not reach the Q's rect (`0x6660CF..0x6660FC`) [verified disassembly]. The map node is erased either way. So the clone keeps leaves the live Q lost, with equal map totals, exactly when the clone's copy answers bounds the live footprint did not: the shape of this mismatch. No other path reaches the leaf erase: `0x666010` (callers `0x66687F`, `0x666999`, its own `0x66620B`), `0x6657E0` and `0x668820` (only from `0x666010`) [verified xrefs]; the deferral wrappers `0x666C50` / `0x666E30` only queue or cancel and end in W1 / W2 through the flush `0x666A40` [verified]. Which write leaves the clone copies of those three lot footprints with other bounds than live is not found (copies are refreshed only by INS records; W6 polygon changes are not records) [inferred].

**Fix (0.35.14, I-94-470).** Before a replayed REM, the consumer asks the clone copy's `+0x2C` for each FME of the id / `~id` on that Q (the game asks it next anyway); a flat answer forces that lot to rebase at the next cut and logs the copy's bounds ("replayed remove ... keeps leaves", first 8). The lot is repaired one cut after the remove instead of at the next sampled audit. The non-reaching case (`0x6660FC`) is not checked; if mismatches recur without that line, it is the one.

#### 22.17.2 IP G3 grid mismatches: one stale row [cause inferred]

The 8 mismatches are all the whole-grid image (key 0) in versions 272-300: the image has one 56-byte row (`SpRow`) more than live; the first difference is in the row's lot id (+0x855 = row 38, byte 5). `snap.cpp` did not change between 0.35.12 and 0.35.13 (`git diff 9a28257 ec7faab`: replay.cpp, pools.cpp, selftest, version only) [verified], and `snap-p3b` IP on 0.35.13 had 0 image mismatches, so a row removal under P4 shadows went unmarked (a grid remove whose lot argument is not the row's lot, or a removal on a path P1 does not mark) [inferred]. The image kept the row until something marked the whole grid.

**Fix (0.35.14, I-94-472).** A grid audit mismatch marks the whole grid for the next cut (heals at the next version) and logs the image and live rows at the first difference (lot, cell, key), so the next run names the footprint and then its writer.

#### 22.17.3 Consumer time: INS records walked the whole clone map [verified source; gain inferred]

The 5-minute by-record lines (I-94-467) settle the consumer time: INS 17.7-41.4 s per 300 s (59-138 ms/s, ~1.5-3.2 ms per record, max 19 ms), LOTS 1.6-6.9 s, REM 0.2 s, grave 0.2-0.75 s [measured, BP + IP]. An INS whose footprint had an older clone copy ran `RpUnify`, which walked every map node (~122k) under `+0x918`. The map is keyed by footprint vtable `+0x7C`: `+0x14/+0x18` for all 10 parent classes (`0x806FE0`) and ~parent's id for the child class (`0x6262B0`) [verified on the 11 vtables], bucket = key lo % bucket count (`0x6643E0`) [verified]. **Fix (I-94-473):** an INS unify walks only the two buckets of the copy's id and `~id`; batch unifies keep the whole walk. Expected: INS time down to the copy / refresh cost (not measured offline).

#### 22.17.4 P4-release rebases: writes with no lot [verified source]

A clone run's writer leaf with no lot made `P4WorkerDirty(false)` set `nDirty = -1`, so the release forced every lot to rebase (`g_rpForceAll`; BP 572 / IP 1,134 rebased lots, 4.9 / 10.8 ms/s). W1 / W2 (`kSn` lot field 0) and W4 had no lot although it is at hand. **Fix (I-94-471):** in a clone run W1 / W2 take the lot id from Q `+0x18/+0x1C`, W4 from the lot graph `+0/+4` (as `RpPreBody`); every remaining kind logs "clone run write with no lot" at counts 1, 10, 100, ... per site, so the next run lists what still forces all-lot rebases (W6 polygon caches, footprint leaves and `FPCORE` are the candidates).

#### 22.17.5 Not done this round

- BP M2 goal 1261.20/1758.27 (last door `0x285900362D9533C0` vs `0x6C1100337D22F4D0`): no change; a door-answer dump needs the P5 door channel and was too large for this round.
- Hold length: the full-batch `RP_LOTS` (36-119 lots, 119-161 ms) still applies in one hold; split or delta format open. INS was the larger share of lock time (§22.17.3).
- P3 image tile builds in the cut. Footprint copies (BP 0.91, IP 1.11 ms/s, ~34 INS/s, ~25-30 us each): `RpFpCopy` copies the block, its children, the level array and every polygon and vertex array, after forcing `EnsureAllPolygons` on live; a copy limited to what the search reads is possible but not designed.
- IP M4 5.73%: not touched.

#### 22.17.6 Checks [offline]

Selftest ok, including a new case: a replayed remove whose copy answers flat bounds is counted and its lot forced, audits stay equal. `steerro-test` ok on the Steam 1.67 image.

#### 22.17.7 Run

`snap-p4-long` BP + IP and `snap-p3b` IP on 0.35.14. Pass: no lot mismatch without a preceding "keeps leaves" or "forced" line; grid mismatches, if any, followed by the row lines and not repeated in the next version; INS time per 5 min well under 0.35.13's 17-41 s; fewer all-lot rebases, and the "clone run write with no lot" lines name the rest.

**Effort (hours, Claude):** logs ~0.5, disassembly ~1, fixes and tests ~1, docs ~0.5: **~3 h**. Left: the runs (~40 min per BP + IP pair, ~20 min `snap-p3b`).

### 22.18 P3 image cost in the cut (0.35.15, no counter change)

Sources: `snap-p4-long` BP + IP on 0.35.13 (2026-10-20) and `snap-p3b` IP on 0.35.13, counter deltas from their `native.json`; our source; the selftest micro-benchmark below. Lane A of the stage-1 cost goal (cut + sim <= 5 ms/s per world): the image side only. The replay side (rebases, footprint copies, `RP_LOTS`) is separate work.

#### 22.18.1 Where the image time went [split inferred from counters, per-op cost measured offline]

BP 0.35.13: `spCutUs` 10.52 s in 600 s (17.5 ms/s, 12,206 cuts, 11,543 of them P4 cuts with a reader). Out of it: rebases 2.92 s, footprint copies 0.55 s, reader tile builds 1.16 s (22,649 tiles, 51 us/tile). That leaves 5.9 s (9.8 ms/s) for the world images: R rebuilt 484 times, bnm and grid 10,541 times each (86% of cuts), tune at every cut. IP: 14.37 s (23.9 ms/s, 8,234 cuts), rebases 6.5 s, copies 0.66 s, reader tiles 1.01 s; ~6.2 s (10.3 ms/s) for R (695), bnm and grid (7,867 each). `snap-p3b` IP gives the same per-build figure: ~0.5 ms per bnm + grid rebuild.

Gtiles were already lazy (0.31.0): outside a reader cut a dirty tile is not built. With P4 on, nearly every cut has a reader, so lazy tiles barely help there.

Selftest micro-benchmark (`TestSnapCost`, this machine, 0.35.15 build): FNV-1a over a 40 KB tile 38.6 us vs memcpy 0.8 us; over a 1 MB R 1,013 us vs memcpy 84 us; bnm 4,096 entries `qsort` 441 us vs radix 92 us; grid 800 rows full `qsort` 21 us vs sort-the-fresh-rows-and-merge 10 us. So the byte-serial FNV hash taken on every new image was ~75% of a live tile build (38.6 of 51 us), ~1 ms of each R rebuild and ~40 us of each grid image (IP grid image 44-46 KB, from the 0.35.13 grid mismatch lines). The bnm `qsort` with a comparator call per compare is the rest of the ~0.5 ms per bnm + grid rebuild, assuming a few thousand blocked nodes [inferred: the live entry count is not logged; the split line below measures it].

#### 22.18.2 What changed (snap.cpp)

1. **No image hash.** `SpImg` keeps no content hash; `SpImgNew` copies only. The audit and the tune compare use size + `memcmp` (`SpImgEq`). The hash was only a fast reject before the same `memcmp`. The fake-world test that checks an image stayed unchanged while held hashes it in the test (`SpHash` moved to `snap-fake.h`).
2. **bnm radix sort.** `SpSortU64`: LSD radix, 8-bit digits, a digit that every key shares is skipped (bnm keys use 5 of 8). The order is the same as `qsort` + `SpCmpU64` (selftest compares on random sets, n = 0 to 40,000).
3. **Grid merge.** An incremental grid build keeps the old image's rows of clean lots, which are already in order, and sorts only the dirty lots' live rows, then merges. A full build still sorts everything. The live grid walk is unchanged (it reads every record to pick the dirty lots' rows; no lot index exists).
4. **Share equal images.** A rebuilt R or bnm image equal to the old one is dropped and the old one shared, so P4's `PcR` / `PcBnm` (keyed on the image pointer, worker side) skip their rebuild. Not the grid: P4's `PcGridCopy` copies live record bytes and polygon sets the image leaves out, and keys its recopy on a new grid image, so a grid image is never shared after a mark. Equal grid rebuilds are only counted.
5. **Split log** (no counters): every 5 min, `snap cut split (... s, N cuts, X ms/s): R n (same) ms/s, bnm .., grid .., Gcore .., blend .., reader tiles n ms/s, lots (<strategy>) ms/s, rest ms/s`. "lots" is the strategy's begin (Lots=replay: `RpCut`, its rebases and copies) without the replay audit hashing; "rest" is lot-table walks, tune and version bookkeeping.

Not done here: building dirty tiles on the worker under a shared hold, or skipping tiles no reader touches. Both change P4's reader (`p4clone.cpp`: `SpTilesAll` at the cut, `PcHighCost` reads every tile), and after change 1 the reader tile builds are ~13 us/tile [inferred] (~0.5 ms/s BP). Patching images per write from the hooks is not needed for the world images at these sizes.

#### 22.18.3 Expected [inferred, I-94-474]

From the 0.35.13 counts x the benchmark: reader tiles -1.5 ms/s BP (-1.3 IP), R -0.8 (-1.2), grid hash and sort -0.95 (-0.7), bnm sort and hash -4 to -7 ms/s per world if the blocked-node count is in the thousands. Images then ~1-3 ms/s per world, down from ~11.7 (BP, reader tiles included). The audit cost (test only) drops too: an audit hashed ~10 MB (Gcore, blend, R, 72 tiles). The cut's remaining cost is the replay side (rebases, copies).

#### 22.18.4 Checks [offline]

`build.cmd`: selftest ok (K1 203 cuts, 0 mismatches, incremental == full at each cut, so the grid merge equals a full sort; `TestSnapCost` sort equality and the benchmark). `steerro-test` on the game image ok: SNAP K1 97 cuts audit 0 mismatches, unsignalled writes found; LAZY 400 cuts 0 mismatches; K6 348 plans equal with copy == live at 26 reader cuts. No new hook site, no counter change.

#### 22.18.5 Run

Rerun `snap-p3b` IP and `snap-p4-long` BP + IP on 0.35.15 (or the merge with lane B's 0.35.16). Pass: G3 0 image mismatches; the "snap cut split" lines put R + bnm + grid + reader tiles at <= 3 ms/s per world; "same" counts show how often bnm/R marks changed nothing.

**Effort (hours, Claude):** logs and counters ~0.5, code and benchmark ~1, docs ~0.3: **~2 h**. Left: the runs.

### 22.19 `snap-p4-long` BP on 0.35.14: 15k forced rebases from a false "keeps leaves" trigger (0.35.16, no counter change)

Sources: `snap-p4-long` BP on 0.35.14 (2026-10-20, chain stopped after BP), the Steam 1.67 exe, our source, selftest. 0.35.15 is a parallel lane (P3 image tiles).

#### 22.19.1 What the run showed [measured]

Correct (10,083 compares, 0 M1-M3, 0 lot mismatches), but 15,294 rebased lots (0.35.13: 572), `rpRebaseWhy[0]` (forced) 15,232, sim cost 150 ms/s, cut cost 153.7 ms/s, consumer 709 ms/s under `+0x918` (LOTS records 81-95 s per 5 min, ~1,700 batches; INS fell to 9.5-10.7 s from 17.7 s), M4 10.76% (`nover/noclone` 1,082). The P4 release was not the source: `snWorkerDirty` 6, `snPcDirtyLots` 1, one "clone run write with no lot" (W6b). The 8 "keeps leaves" lines are only the log cap: all class `0xFEB848`, FME `+0x10` 1 or 2 (levels 1-2, **no `0x200`**), copy bounds 0,0,0,0.

#### 22.19.2 Cause [verified disassembly and source]

W1 `0x665C50` asks the same `+0x2C` bounds before inserting leaves: max x > min x and max z > min z (`0x665E19..0x665E31`), else no leaf insert; and it sets FME `+0x10` bit `0x200` only when the leaf insert `0x6653A0` succeeded (`0x665E7B`). An FME inserted with flat bounds has no leaves on either side, and removing it flat is correct. 0.35.14's check (§22.17.1) tested every FME of the id on the Q, so each remove of such an FME (objects with empty upper levels are common) forced its lot: thousands of forced rebases, each a LOTS batch, the consumer behind, and the rebases waiting for the batch in flight or the pool owner (`noclone`). The IP case that motivated the check had `0x200` on all 9 entries.

**Fix (0.35.16, I-94-475).** Only FMEs with `0x200` (they hold leaves) are tested. Selftest: the fake insert sets `0x200` as W1 does; 50 insert / remove pairs of a flat-inserted footprint force nothing and rebase no lot (0.35.14's code forces each), the flat remove of a footprint with leaves still forces its lot. `steerro-test` ok.

#### 22.19.3 Run

`snap-p4-long` BP + IP and `snap-p3b` IP on 0.35.16. Pass: rebased lots and rebase / cut cost back at or below 0.35.13 (572 lots BP), consumer LOTS time near 0.35.13's 1.6-2.4 s per 5 min, INS time below 0.35.13's, "keeps leaves" lines (if any) show FME `+0x10` with `0x200`, 0 M1-M3.

**Effort (hours, Claude):** logs and counters ~0.25, disassembly ~0.1, fix and test ~0.25, docs ~0.15: **~0.75 h**.

### 22.20 `snap-p4-long` on 0.35.16: what forces the rebases, shell refresh for lot graph builds (0.35.17, no counter change)

Sources: `snap-p4-long` BP (0155) and IP (0210, 0235) on 0.35.16 (2026-10-20), their `native.json` counter deltas and logs, the Steam 1.67 exe (capstone), our source, selftest, `steerro-test`. Stage-1 goal: cut + sim cost <= 5 ms/s per world.

#### 22.20.1 Which writes force the rebases [measured]

| run | rebased lots | forced by a write | signature (Q list unchanged) | W4 calls on the sim (`snLeaf[3][0]`) | of them from P4's `PcPrepare` first use (`snPcFirstUse`) | STALE records | rebase time per batch |
|---|---|---|---|---|---|---|---|
| BP 0155 | 446 | 389 | 57 (57) | 441 | 399 | 441 | 3.34 s / 297 batches = 11.2 ms |
| IP 0210 | 638 | 573 | 65 (65) | 643 | 563 | 643 | 6.11 s / 523 = 11.7 ms |
| IP 0235 | 580 | 526 | 54 (54) | 567 | 493 | 569 | 6.24 s / 503 = 12.4 ms |

STALE records equal the W4 count (BP, IP 0210) or W4 + 2 W3 builds (IP 0235), so the "forced by a write" lots are `LotGraph_Build 0x63CB90` (W4), ~89% of them run by `PcPrepare` at a P4 START on a lot whose built byte `+0x8C` a footprint change cleared (`0x630F70`, I-94-250); every lot was prebuilt at load (BP 36 + 46 already built, IP 16 + 103). The P4 release, audits and soft resyncs forced nothing. Every signature rebase had the Q list unchanged (`rpRebaseQSame` = signature count).

Each rebase recopied the whole lot (Q shells, trees, every FME and footprint of the lot), walked the whole live map (~123-127k nodes) to find its nodes and sent the whole map order; the consumer re-chained its map to that order under `+0x918` (LOTS 2.2-7.5 s per 5 min, holds up to 122 ms).

#### 22.20.2 What a lot graph build changes [verified disassembly]

`LotGraph_Build` returns at once when `+0x8C` is set; otherwise it resizes the room vector `+0x90` (`0x6234D0`), rebuilds rooms and portals (`0x636330`; sets `+0x8E` and `P+0x10E`), removes object footprints through `LotRouting_RemoveObjectFootprints 0x635700`, gets each footprint's Q with `QuadTreeBuild 0x62F8A0` (W3, get-or-create) and queues its insert with `0x666C50` (flushed through W1), updates the footprint grid `0x636BF0` and room membership `0x635440`, and ends in `LotRouting_FinishBuild 0x63CAF0`. Quadtree changes reach the trees only through W1 / W2 (§22.17.1), which are recorded and replayed (records on a stale lot are applied anyway, `rpSkip[RPS_STALE]`); a new Q is a W3 build. So with the lot's Q list unchanged, the clone needs only the lot node, its portal vectors, rooms and hashes.

#### 22.20.3 Fix (replay.cpp, I-94-476)

- W4 notes its lot in a shell list (W3 builds stay full forces). At the cut, a lot from the shell list or one whose signature moved gets a **shell refresh** when the mirror's Q list hash still matches live; any other force, a new lot or a changed Q list is a full rebase as before.
- `RpLotShell(..., qs = false)` copies node, portals, rooms and hashes, no Qs. A batch of shells only walks no map and carries no map order and no footprint copies.
- Consumer `RpApplyShells`: the clone's Qs of that lot (same live Q pointers) move into the new shell's Q vector, the old shell goes to the grave without its trees, the lot keeps its slot. A lot whose Qs differ is not taken, logged ("shell of lot ... not taken") and forced to a full rebase. Map drop, footprint re-pointing and the map resync are skipped when the batch has no map work.
- Log every 5 min (no counter): `snap replay rebases, last N s: with map work n batches, n lots, x ms/s; shells only n batches, n lots, x ms/s`. `rpRebaseLots` / `rpRebaseWhy` count shells too.

Lost: a shells-only batch no longer resyncs the map, so an unrecorded footprint swap is found by the sampled audits and the SYNC count instead of the next batch (live: 0 divergences and 0 soft misses in all three runs). Risk [inferred]: footprint state that a W4 changes in place without a record was refreshed by the old full rebase; the lot audits and P4 shadow compares watch for it.

#### 22.20.4 Expected [inferred, I-94-477]

~90% of rebases become shells (well under 1 ms each instead of ~11-12 ms per batch). Rebases BP 5.6 -> < 0.5 ms/s, IP 10.2-10.4 -> < 1; cut BP 9.1 -> ~3.5, IP 8-14 -> ~3.5; cut + sim ~4.5 ms/s per world. Consumer LOTS time and the longest holds (122 / 94 ms) fall with the full batches; INS stays the largest share (13-21 s per 5 min). Fewer "rebase waits" deferrals should lower `nover/noclone` (IP 0235 M4 5.64%: noclone 157, mat/timeout 106).

#### 22.20.5 Not done this round

- `RP_LOTS` split across bounded holds: not built. With W4 and signature lots as shells, full batches are left for W3 builds, audit and keeps-leaves forces, P4 dirty lots and new or gone lots (BP ~0, IP ~2-3 per run); measure the holds first.
- IP lot mismatch `0x08F300536B484DF0` Q 1 (0210, I-94-463): the same 9 clone-only entries (classes `0xFEBF90`, `0xFEBD10`, `0xFEAE08`, all `0x200`) with **no** "keeps leaves" line before it, so the flat-copy case is out. Left: the non-reaching case of `0x666010` (copy bounds outside the cursor rect from `0x662F00`, `0x6660CF..0x6660FC`), i.e. a clone copy whose bounds differ from live at the remove (I-94-478). The three footprints are the ones `LotGraph_Build` queues for the lot itself. IP 0235 had no lot mismatch (3,774 audits). Not fixed; next step: carry the live bounds of the removed id's `0x200` FMEs in the REM record and compare with the copy.
- bnm incremental: not done (BP 1.0-1.1, IP 0.4 ms/s).

#### 22.20.6 Checks [offline]

`build.cmd`: selftest ok, with a new case in `TestSnapReplay`: 40 cuts of W4 builds (one or two lots per cut) give 60+ shell refreshes, no batch walks the map, every lot audit equal, no shell refused; a W4 plus a W3 build of the same lot is one full batch. `RfStep` gained a W4 step (RNG streams moved). Two P4 tests used a portal list change to make a batch resync the map; they now force the lot (a full batch), since that change alone is a shell. `steerro-test` ok on the game image (same audit / divergence control lines as 0.35.16: 26 vs 27).

#### 22.20.7 Run

`snap-p4-long` BP + IP on `game-copy/ts3native.asi.snap03517`. Pass: the 5-min rebase lines show most lots as shells; rebase cost BP < 0.5, IP < 1 ms/s; cut + sim <= 5 ms/s per world; no repeated "shell ... not taken"; 0 M1-M3, 0 lot audit mismatches; consumer LOTS time and longest hold down.

**Effort (hours, Claude):** logs and counters ~0.5, disassembly ~0.3, code and tests ~1.2, docs ~0.3: **~2.3 h**. Left: the runs (~40 min per BP + IP pair).

### 22.21 IP lot mismatch `0x08F300536B484DF0` Q 1: live bounds in REM records (0.35.18, no counter change)

#### 22.21.1 When it starts [measured, logs]

The mismatch (9 clone-only Q 1 entries, I-94-463) first shows right after a whole clone rebuild that follows a P4 discard "RoutingWorld_ApplyLotUpdate in a clone run (byte-copied world containers): run stopped": IP 1856 on 0.35.12 (stop line 322, build 323 "asked by p4clone.cpp:954", mismatch 334) and IP 0210 on 0.35.16 (stop 309, build 311, mismatch 313; the build had 122,883 map nodes, the audit 122,929, so few records lie between). Other such rebuilds (0210: 6 more; 0235: 5) show no mismatch, and IP 0235 had none. A fresh build copies the live trees under `+0x918`, so the 9 entries come from records replayed after it: a remove that erased the map nodes on both sides but the leaves only on live (I-94-480, link inferred). The worker's "unlocked entry Q reset (clear path)" `0x61E420` near those lines is a destructor (vtable `0xFEA5C0` / `0x107396C`, frees its two arrays), not a quadtree writer [verified disassembly].

#### 22.21.2 What the bounds come from [verified disassembly; difference source inferred]

`0x666010` takes its rect from `0x662F00` (cell `+0x18` / `+0x1A` masked `0xFFF`, level `+0x1C`, cell size `+0x14`, origin floats through the pointer at `+4`), widens it by the constant at `0xFED9D0` and returns without a leaf erase when the FME's `+0x2C` answer misses it (`0x6660CF..0x6660FC`). The three classes answer:

| class | `+0x2C` | answer |
|---|---|---|
| `0xFEAE08` (box, id = the lot) | `0x620E90` | the floats at `+0x38..+0x44`, copied flat |
| `0xFEBD10` (lot floor) | `0x80EF80` | the level cache entry `+0x10..+0x1C` (`+0x38` + level x `0x24`); an invalid level (`+0x20` = 0) is rebuilt first by `0x80E5B0`; with `+0x34` bit `0x2000000` and `0x807310` true, widened by the vtable `+0x40` value |
| `0xFEBF90` (child) | `0x806C50` | its parent's (`+0xC`) `+0x2C` with the child's level float `+0x10` |

So every answer is stored state of the box and the floor (the child follows its parent's copy). A clone copy changes only through INS records (refresh in place or a fresh block) and LOTS rebases; a live change of the box floats or a floor level rebuild that no W1 follows (W6 polygon work is not a record) leaves the copy with other bounds, as does a child in its own block that pins an older parent copy (`RpFpCopyChild`, `hdr.pad` 1) [inferred]. Which one it is here is what the new log line names. The kept leaf entries may point at FMEs the map erase released (I-94-481, open).

#### 22.21.3 Fix (replay.cpp, I-94-479)

The W2 pre-hook asks the live footprint's `+0x2C` for each `0x200` FME of the id and `~id` on that Q (the game asks the same next, same thread, same lock) and puts up to 16 answers (class, footprint id, level, 4 floats) in the REM record (`RpRemLiveTake`; walks the two map buckets only). At replay, `RpRemFlat` compares each non-flat copy answer with the live one of the same class / id / level (`RpRemDiff`): a difference logs both rects ("replayed remove on Q ... copy bounds ... live ...", first 8, then at powers of two with the count) and forces the lot to rebase at the next cut, as the flat case does. Payloads are freed after the apply, on a skipped record and on a ring drop. Replaying the remove with the live bounds instead was not done: it would need the game's leaf walk with our rect, and the rebase repairs every shape.

#### 22.21.4 Checks [offline]

Selftest `TestSnapReplay` (4 seeds): the stand-in remove now skips an FME's leaves when its bounds miss the unit rect, as `0x666010` does. A 3-level footprint whose clone copy answers bounds outside it while live's reach it leaves exactly 3 clone-only entries with equal maps (the I-94-463 shape, one footprint); one difference is logged, the lot is rebased and the Q is equal again two cuts later (at most one audit mismatch inside that window, none after). Over the 600 random steps, the W4 cases and the 50 flat insert / remove pairs no difference fires (no false forces). Selftest and `steerro-test` (the game's own ApplyInsert / ApplyRemove, K8) pass.

#### 22.21.5 Run

`snap-p4-long` IP (and BP for cost) on the 0.35.18 asi. Pass: on the mismatch lot a difference line before or instead of the audit mismatch, and no repeat; BP / IP difference lines rare (a high count with rebase cost up = bounds jitter: then compare against the widened rect instead of exact floats).

**Effort (hours, Claude):** logs ~0.3, disassembly ~0.4, code and tests ~0.8, docs ~0.3: **~1.8 h**. Left: one IP run (~20 min).

### 22.22 P5 / P5b / P5c before the first live jobs: audit against 0.35.12-0.35.18, pre-lock, live checklist (0.35.19, no counter change)

P5 (§22), P5b (§22.9-§22.10) and P5c (§22.11) were last audited on 0.35.9 (§22.13). `p4.cpp`, `p5*.cpp` and `rtsites.cpp` did not change since; the replay layer, the pool set and the cut did (0.35.12-0.35.18). Nothing of P5 has run in game yet.

#### 22.22.1 Audit [verified source unless marked]

| change | what P5 / P5b / P5c relies on | verdict |
|---|---|---|
| 0.35.12 one `RP_LOTS` batch in flight (`g_rpCutDeferred`) | a Mode=2 START cut | a deferred cut returns 0; `P5OnStart` still arms the job, `P5Plan` falls back `nover` (the game's plan). Correct; more `nover` while the consumer lags |
| 0.35.12 pool set owner `g_plSet` | `PoolsEnterJob` now waits for `g_plSet` (around the clone run and after each door ask) | the other holders are the sim's cut (only at a START with no job: `PcCutFn` refuses Mode=2 while `AsyncBusy`, `SpStart` skips) and the consumer (holds `g_rpUse`, which the clone run holds). A door ask gives `g_plSet` back; its sim callbacks cannot cut. The sim with the lent lock (P5b/P5c window) never takes it. No deadlock |
| 0.35.12 consumer: GC every 16th hold or when caught up | the acquire's `TryAcquire(g_rpUse)` | `RpGc` runs holding `g_rpUse` exactly when the consumer reaches the job's cut: the acquire waits for it (covered by the pre-lock below) |
| 0.35.13 clone grave, sliced frees | the clone the run reads | frees run only in consumer holds (`g_rpUse`), never while a P4 hold is armed. OK |
| 0.35.13 forced rebase on an audit mismatch (`g_rpStale`) | acquire | refused `mat` (`PS_STALE`), the game plans. OK |
| 0.35.14 two-bucket unify; clone-run lot attribution | `P4CloneRelease(c.dirty)` | `P5Plan` passes the same dirty set as Mode=1; W1 / W2 / W4 in a Mode=2 clone run name their lot. A door ask runs disarmed, so a live write it makes counts in `g_spWrites` (P5c: answer refused as stale; conservative). OK |
| 0.35.16 flat-bounds check; 0.35.18 live bounds in REM records (§22.21) | none (consumer side) | OK |
| 0.35.17 shell refresh | lot shells the clone run reads | shells are replaced in consumer holds, old shells go to the grave; the acquire's portal-pending check walks the new shells. No P5-specific dependency; correctness is `snap-p4-long`'s (BP passes on 0.35.17) |
| 0.35.12 ServeAsync back-off wakes `WaitAsyncDone` | `P5cHandEnd` | wakes sooner. OK |
| `P5cOnStart` reads `g_spWrites` after the cut released `+0x918` (the 0.35.6 Mode=1 race) | P5c stale check | Mode=2 cuts only with no job queued or running, so no worker write lands in between. Left as is |

**Broken assumption, fixed (I-94-482):** Mode=2 acquires the clone inside the job's `+0x918` hold (`P5Plan` -> `PcAcquire`), and `PcAcquire` waits up to `kPcWaitMs` (50 ms) for the consumer to reach the job's cut (`g_rpTail == ver`). The consumer applies records only under `+0x918` (`RpDrainBody`: a try, then a blocking wait with `g_rpUse` released). So a consumer that is not at the cut when ServeAsync takes the lock can never get there: the acquire spins 50 ms holding the lock the sim waits for, refuses `mat` (`PS_TIMEOUT`) and the game plans anyway. Since 0.35.12-0.35.17 nearly every START cut publishes a batch the consumer must apply after the cut (one batch in flight; W4 shells), in a race with ServeAsync's acquire. A consumer blocked inside `Lock_Acquire` is also counted by `P5bOpen` (`g_p5bIn`) and refuses the window (`p5bRefused[2]`) [inferred frequency]. Fix: `P5PreLock` (`p5.cpp`), called by ServeAsync before it takes `+0x918`: for a Mode=2 job with a cut and the consumer thread, wait holding nothing until the consumer is at the cut and idle (`g_rpPhase` 0: its `RpGc` holds `g_rpUse`), the cut is passed, or `kPcWaitMs` ran out. The worker holds no lock there, so the sim waits for it only where it waits for the job anyway (a queued-job wait), and then at most 50 ms instead of 50 ms plus the game's plan under the lock. Expected [inferred]: Mode=2 `mat/timeout` near 0, no 50 ms acquire holds.

Not changed: P5's verify sample consumes a slot on a job whose cut was refused (it records `nover`, no compare); a stale `g_rpSoftPend` (I-94-452) stays open.

#### 22.22.2 Checks [offline]

`build.cmd`: selftest ok with `TestP5PreLock` (a fake consumer reaches the cut and idles: the job starts then; never reached: the 50 ms bound; Mode=1, no cut, a passed cut or no consumer thread: no wait). Selftest 50x (4 lanes, 240 s timeout, runs 33-35 s) on the rebased build (master 0.35.18 + this change): 50 / 50 ok, no flake, no hang; 50 / 50 also on the 0.35.17 base before the rebase. `steerro-test` not run (worker-side change only, no game image path touched).

#### 22.22.3 Queue files (all on `game-copy/ts3native.asi.snapp5` = 0.35.19, `minCounters` 72, env-on + `[OptsInit] Enabled=1` + `[HitchAttr] Enabled=1`, BP + IP, 10 min, seeded)

| queue | settings | what it proves |
|---|---|---|
| `snap-p5-shadow.json` | Mode=2, `VerifyEvery=1`, trip shortcuts off | every armed job runs the P5 path (clone run, door asks proxied, then the game's plan) and keeps the game's answer: Mode=2 code live with nothing taken |
| `snap-p5.json` | Mode=2, `VerifyEvery=10`, trip shortcuts off | answers taken; 1 in 10 verified |
| `snap-p5b.json` | + `ReleaseLock=1 ReleaseGates=1` | the lent lock for steering and read-only gate leaves |
| `snap-p5c.json` | + `FreeLock=1`, no fixes off (hitch-attr env) | every plain sim acquire in the window, parked destroys, stale refusals |
| `snap-p5c-ab.json` | `snap-p5c` + `--ab routesnap`, 2-min ABBA slices | G5: P5c on vs Mode=2 as A10, one load; clean night only |

#### 22.22.4 Live checklist

Order: `snap-p5-shadow` -> `snap-p5` -> `snap-p5b` -> `snap-p5c` (daytime correctness runs are fine; no timing claims from them) -> `snap-p5c-ab` (clean night). Each step only after the previous passed on both worlds. One run per world per step; rerun a step after any code change.

Stop the queue (crash-cause rule, AGENTS.md) on: a crash or hang (fault in `0x939xxx`, `0x935xxx`, `0x64xxxx` or our module: capture, disassemble, cause before fix), a `RouteSnap: Mode=2 off` line, `P4 FAULT in a clone run`, `P5b: worker waited`, `P5c: thread ... handed back` or `lock ... busy` lines.

Gates (every step): no crash / hang / watchdog; `snap-audit-report.ts` P5 gates all PASS: Mode=2 on at the end, verify M2 / M3 = 0, faults 0 (`snShadowFault`), tripwires 0 (`m2Trips`; nonzero = OPEN, triage); `rpMis` 0, replay lot mismatches 0; fallback `mat` <= 5% of `m2Plans` (0.35.19 pre-lock; above that, read `snPcRefused` and the acquire reason); 0 stuck Sims (log only). Per step: shadow: verify jobs = armed jobs, `m2Taken` 0; p5: answers taken > 0; p5b: windows > 0, refused owner 0 and waiter low (the pre-lock), retake watchdog 0, steering and gate grants > 0; p5c: P5c windows > 0, plain grants > 0, parked = released, T-G1 / hand-over 0 / 0; ab: the ship rule (Rodney): ~20 ms/s less sim wait for the job (on vs off) or a measurable drop in >= 50 ms hitches.

What to read:
- `node tools/harness/snap-audit-report.ts <row.nativeDump> --log <row.nativeLog>`: the P5 block (plans, armed, taken, fallbacks by reason `nover` / `mat` / `epoch` / `lazy` / ..., nr skew, verify M classes, door asks per plan, `m2Stale` records), the P5b and P5c lines (windows, refusals by reason, grants, retake time, parked / flushed, `p5cStale` before vs inside the window), the gates; the replay and P3 gates as in `snap-p4-long`.
- `node tools/harness/shadow-compare-report.ts <row.shadowLog>`: the P5 verify line (`"m2":1` records): M0 share, any M2 / M3 with its plan.
- `node tools/harness/hitch-attr-report.ts <row tag>`: sim waits for the job in ms/s (`rtLock` by key, `rtJob`, `rtPlanWait`), >= 50 / 100 ms hitches and those the waits explain; compare with 0.34.10 env-on BP 68 / IP 73 ms/s (§9 of docs/96).
- `node tools/harness/wait-ab.ts <row tag>` (A/B only): the waits per side.

**Effort (hours, Claude):** audit ~1.2, code and test ~0.4, selftest runs and queues ~0.4, docs ~0.3: **~2.3 h**. Left: the runs (~25-30 min per BP + IP pair, five pairs; the A/B on a clean night).

### 22.23 Where the replay's cut cost goes, and the signature scan (0.35.20, no counter change)

Rodney: "little progress on cut cost". Stage 1 (PLAN.md "Snapshot cost goal") is cut + sim <= 5 ms/s per world. 0.35.17 BP `snap-p4-long-0303` (the last clean run; later runs share the workstation, timing unreliable): sim cost 1.8 ms/s, cut 9.2-9.3 ms/s, of which "lots (replay)" 6.7-6.8 ms/s, while the rebase log shows only 0.1-1.3 ms/s.

**22.23.1 Breakdown from the 0303 log and counters [verified from the log; per-step split inferred until the 0.35.20 line runs].** Whole run (`native.json` after - before, 12,335 cuts): `spCutUs` 7.96 s, of it `rpEpochUs` 2.76 s (35%, 15 clone builds of 150-219 ms) and `rpRebaseUs` 0.51 s (6%). The 15 builds equal `snPcDiscard` 15: every one in steady play was asked by `p4clone.cpp` `PcRelease` on `P4REL_DISCARD` (log "asked by p4clone.cpp:954"), i.e. a P4 clone run stopped lazily (8 logged "RoutingWorld_ApplyLotUpdate in a clone run", 2 "quadtree deferral on clone Q") and the whole clone was thrown away. Per 5-min window: window 1 lots 6.69 = builds ~3.8 (7, incl. 2 at load) + shells 0.12 + rest ~2.7 ms/s; window 2 lots 6.82 = builds 1.97 (3) + rebases 1.22 (2 force-all batches after a W6b "write with no lot") + shells 0.07 + rest ~3.6 ms/s. The rest, ~0.6-0.7 ms per cut at ~17 cuts/s, is the per-cut scan.

**22.23.2 Per-cut steps of `RpCutBody` (replay.cpp), cost and what they need.**

| step | cost per cut (BP, 82 lots) | must run per cut? |
|---|---|---|
| cap / epoch checks, `PlMoved` | < 1 us [inferred] | yes (cheap) |
| `RpLiveLots` (lot table walk) | few us [inferred] | yes: the live table is the input of everything below |
| ring-lock copy of forces / shells / unknown / bad Qs, `RpNoQCut` | ~1 us + one bucket walk per noted Q-less key (~1 record/cut) [inferred] | event-driven already (writer notes) |
| bad-Q scan of every lot's Q list | only when `nBad` > 0 | event-driven already |
| `RpExQs` + exNodes whole-map walk (lead b) | 0: `rpExclLots` 0 on BP and IP, `exLive` empty, the walk never runs [verified, counters] | left as is; cache it if a run ever leaves lots out |
| signatures: `RpSig` + `RpQSig` per lot (lead a) | **72-325 us** by portal count (bench, this machine, RpMix byte-wise 64-bit FNV ~13 ns per DWORD) [verified bench; the share of the live residual is I-94-483] | yes: it is the only catch for node changes no hook sees (BP 0303: 58 rebases `why` = signature, all Q-same) |
| `RpMirrorFind` + "gone" search (linear per lot) | ~5-10 us [inferred] | no: the mirror keeps the live order |
| deferred-cut bookkeeping | ~1 us | only on a wait |
| rebase (`RpMirrorSet` + `RpRebase` + lot keys) | 0.07-1.22 ms/s in the log | event-driven (forces, signatures) |
| epoch build (`RpEpoch`) | 150-219 ms each, 15 per run | only on discard / divergence: the largest single item (22.23.4) |
| SYNC record, publish | ~1-2 us | yes (consumer check) |
| AUDIT hashing (`ReplayAuditEvery` 4, 2 lots) | 1.23 ms per audit cut | excluded from the cut cost via `rpAuditUs` [verified snap.cpp `SpCut`]; it is still sim time: 7.2 s in the BP run (lead d). Audit-only; production runs should set `ReplayAuditEvery=0` |

**22.23.3 Changes (0.35.20).** (1) `RpSig` / `RpQSig` use `RpSigMix`: two 32-bit lanes, one multiply each per DWORD. Each lane step is a bijection of the lane for a fixed input, so one changed input DWORD always changes the signature; only the sim's mirror compares these values. Bench (82 lots, 16 / 64 / 256 portals; 119 lots, 64): old 72 / 111 / 306 / 167 us warm (91 / 131 / 325 / 200 cold), new 17 / 27 / 61 / 35 warm (34 / 42 / 84 / 60 cold). (2) `RpQSig` only for a lot that rebases (it was computed for every lot every cut; same classification). (3) The mirror is found by index while the live order equals the mirror's (the usual cut); the "gone" search runs only when it does not. (4) A 5-min log line splits the cut: `snap replay cut split, last N s, C cuts (Q quiet: no record since the last cut), L lots/cut: pre, live lots, records/noq, signatures, epoch builds, rebases, deferred, ex nodes, sync, audit` (count and ms/s each; log only, no counters). Selftest `TestReplaySigMix`: 20,000 random node mutations (transforms, built byte, level, portals, Q pointers, vector lengths, plus fields outside the signature): the 0.35.19 signature and the new one agree on "changed" every time (10,917 changed, 9,083 not); 20 hook-less node changes (transform or portal) rebase their lot at the next cut with every-cut audits of all lots equal; the existing random replay runs (lot adds / removes: the not-in-place path) pass unchanged.

**Expected:** BP -1 to -4 ms/s of the ~3.6 ms/s per-cut rest (the portal count per lot is unknown; the new line gives it), so BP cut ~9.3 -> ~6-8 ms/s. That alone does not reach stage 1.

**22.23.4 What remains for stage 1 (not changed here).** (a) P4 discard rebuilds: BP 2.76 s per run (~3.7 ms/s of the ~12-min run, inferred from ~17 cuts/s; about 35% of all cut time). A lazy stop is raised at `SnEnter` before the world-level writer runs, and every clone write before it went through a writer leaf that marks its lot worker-dirty, so a lazy stop may be releasable like a normal dirty release (force those lots) instead of a whole rebuild; the open question is whether the game function that called the stopped writer left half-done writes in clone memory outside those leaves (I-94-484). Or refuse such runs at acquire. P4 lane. (b) Force-all rebases after a W6b "write with no lot" cost a whole-clone rebase (~180 ms each, BP window 2: 1.22 ms/s): a W6b with its lot named would be a shell or one-lot rebase. (c) Cut sharing: 66% of cuts carry no grid / bnm change (split "same" counts); whether the replay part also had no record is now counted ("quiet"); a quiet cut still needs the signature scan for unhooked node changes unless its version is reused whole (PcBorrow), I-94-485.

**Run:** `snap-p4-long` BP on the 0.35.20 asi (pass: cut + sim <= 5 ms/s; read the new split line for the signatures share and the quiet share). Timing only on a clean machine.

**Effort (hours, Claude):** log and counter analysis ~0.6, bench ~0.3, code and test ~0.5, docs ~0.3: **~1.7 h**. Left: one BP run (~15 min) on a clean machine.

### 22.24 Cut cost round: P4 lazy keep, lot-named W6b / W3, quiet-cut reuse, REM bounds patch, cycle costs (0.35.21, no counter change)

Inputs: BP 0303 (0.35.17, clean; the only timing source) and IP 0341 (0.35.18, noisy: counts and correctness only). Stage 1 (PLAN.md "Snapshot cost goal") is cut + sim <= 5 ms/s per world; 0.35.20 was expected at BP cut ~6-8 ms/s.

**22.24.1 P4 discard without a whole-clone rebuild (I-94-484, I-94-486).** A lazy stop raised at `SnEnter` released `P4REL_DISCARD`, which rebuilt the whole clone (BP 0303: 15 builds of 150-219 ms, 2.76 s, ~35% of all cut time). Which game code runs before the stop [verified disassembly, Steam 1.67]:

| stop | callers up to the call | writes before the stop |
|---|---|---|
| `RoutingWorld_ApplyLotUpdate 0x82B590` | `ApplyPendingUpdates 0x82C420` (from the plan entry `0x82C6E0` after its copy `+0x918`, and `0x8361E7`) | none: `0x631A60` is a lot table lookup (`0x62EAB0` hit cache only) |
| same | `0x82B810` (from the planner `0x656A70` at `0x657423`, lot code `0x63C769`, `0x82C8C0`, `0xC6BEDB`) | on the same lot only: `+0x8D` set (`0x631AA0`), `+0x8C` and every room record's first byte cleared (`0x630F10`), `+0x8D` cleared (`0x631AF0`), then `0x63D7B0`: W4 `LotGraph_Build` (a leaf: marks the lot) and first use of each room |
| quadtree insert `0x666C50` / remove `0x666E30` on an iterated clone Q (`PcDeferStop`) | 6 insert callers (`0x62FAE8` W3's own build, `0x632595`, `0x637724` footprint add, `0x63A10E`, `0x63AA34`, `0x63D133` lot-edge rebuilds), 2 remove callers (`0x6675C6`, `0x830A5B`) | hooked leaves (W3, W6f, lot-0 remove), new footprint objects, or that Q's lot |

So I-94-484 as stated is false (the `0x82B810` path writes `+0x8C` and room bytes outside any leaf), but per stop kind the writes are on one known lot. 0.35.21: those two stop kinds put their lot in the run's dirty list first (`SnEnter`: the ApplyLotUpdate lot argument; `PcDeferStop`: Q `+0x18/+0x1C`) and stop through `P4LazyKeep`; `P4RunClone` returns the new `P4REL_LAZY`; `PcRelease` drops the A* object and W' (the search was mid-plan) and, with `g_rpUse` held, clears every clone Q `+0x48` the unwind left (the iterating / pinning frames never ran their ends; a non-zero count would make the consumer's next apply on that Q defer into the live pending maps P+0x30 / +0x3C) and adds those lots (and any with pending portal changes) to the dirty list; the forced lots are fully rebased at the next cut. Every other stop kind (grid add / remove, high-cost marks, remove lot, G build, lazy LotGraph_Build gate 3, LotTable_Insert) keeps `P4REL_DISCARD`. Log: "P4: lazy stop released without a clone rebuild ..." at 1, 10, 100, ... (no counter).

**22.24.2 W6b and W3 name their lot.** A W6b (`Footprint_EnsureAllPolygons 0x80E610`, ecx = the footprint) in a clone run made the release rebase every lot (BP 0303 window 2: 2 force-all batches, 1.22 ms/s). `RpCloneFpLots` finds the footprint's FMEs in the clone map (its key, `RpFpKey`; bucket `lo % n`) and names each FME's Q lot; a footprint the map does not hold (a live one) keeps the all-lot rebase. W3 (`QuadTreeBuild`, lot id arguments 1-2) names its lot too (before, also "no lot").

**22.24.3 Quiet-cut reuse (I-94-485, I-94-489), `[RouteSnap] ReplayQuietMs`, default 0 (off).** A cut with no ring record, no recorded routing write (`g_spWrites`) and no routing IC (new `g_spIcN`) since the last full cut, no pending force / shell / unknown / Q-less / bad-Q note and no audit due skips the live lot walk, the signature scan and the mirror; it still pushes a SYNC (each P4 cut needs its own position: two cut slots with one version would mix up). The signature scan is the only catch for node changes no hook sees (BP 0303: 58 signature rebases in ~12 min, all Q-same), so a full cut runs once `ReplayQuietMs` passed since the last one; such a change waits at most that long, and a P4 / P5 run in that window reads the old lot. The split line counts the exposure: "full scans after a reuse N, lots they rebased by signature L". Saving: the signature step (17-61 us per cut on 0.35.20) on quiet cuts [inferred: ~0.2-0.5 ms/s at 17 cuts/s and a 30-50% quiet share]. Trial value 250 ms.

**22.24.4 Noise-resistant costs.** Live runs now share the PC. The timed sections also sum their thread CPU cycles (`QueryThreadCycleTime` on the measuring thread): sim cut (`SpCut`, minus the replay audit, like `spCutUs`), footprint copies (any thread), rebases, the replay cut, consumer holds. New 5-min lines, log only: "snap cut cost (N s): wall cut A + sim (copies + rebases) B = C ms/s; thread CPU (QueryThreadCycleTime / 2.3 GHz nominal) cut a + sim b = c cyc-ms/s"; the "snap replay cut split" line ends with "thread CPU (2.3 GHz nominal) replay cut x, rebases y cyc-ms/s"; the consumer's by-record line ends with "holds: wall W ms/s, thread CPU (2.3 GHz nominal) w cyc-ms/s". The cycle count ticks at the invariant TSC rate [inferred; selftest: a 20 ms busy loop counted 2.25 GHz], so cycle-ms/s is the thread's own run time and compares with clean wall ms/s; preemption adds wall time but no cycles. Cost: 276 ns per read (selftest), 2 reads per section (copies ~40/s on BP: ~0.02 ms/s). Gates on noisy runs: use the cyc-ms/s numbers; `snap-audit-report.ts` does not parse them yet.

**22.24.5 REM bounds patch (IP 0341, I-94-490).** The 0.35.18 REM check fired 256 times (13 logged): 9 child footprints (class `0xFEBF90`, id `0x0000078000000000`) whose copy bounds were live's widened by 2.0 (once 0.214) on all four sides, 4 of class `0xFEB848` off by ~0.001. Both classes answer through the level-box function `0x80EF80` [verified]: the level entry's box `+0x10..+0x1C`, widened when `+0x34` bit `0x2000000` is set by `+0x30` if the child list is empty (`0x8072F0` / `0x807310`), else by the `z` argument; the child (`0x806C50`) asks its parent with `z` = its own `+0x10`. A symmetric widening that varies (2.0, 0.214) is a `z` difference: the child's `+0x10` changed in live after the copy (no record); a 0.001 box difference is an unrecorded transform (W6 is not a record). 0.35.21: the REM record also carries these live inputs (box, `+0x30`, the bit, list empty or not, the child's `z`); on a difference the consumer writes them into the copy (the child and its parent copy) and asks again; equal = no forced lot ("... patched to live ..." log). A copy parent whose child list is empty while live's is not (or the reverse) is not patched and stays forced ("not patchable" log).

**22.24.6 Not done.** Item 4 (bounded `RP_LOTS` slices for the 180 ms consumer holds): the holds come from force-all batches (W6b, now named) and whole-map resyncs; splitting a batch needs the map resync split too: not cheap, left. Other stop kinds keep the rebuild until their callers are read the same way. The quiet reuse stays off until a run measures its exposure.

**22.24.7 Checks [offline].** Selftest: `TestPcLazyKeep` (ApplyLotUpdate stop names its lot and keeps the clone, a grid-remove stop does not; W6b on a clone footprint names its lots, on a non-clone object all; W3 names its lot; a keep release after unhooked clone writes on lot A plus a pin on a lot-B Q: no rebuild, pin cleared, A and B rebased, every-lot audits equal, the same clone acquired again; contrast: the same write with A missing from the list is found by the audit), `TestP4DeferStop` extended (the Q's lot in the list, keep flag), `TestReplayQuiet` (7 reused cuts with a SYNC each; a recorded write and a routing IC force a full cut; a hook-less change rebased at the next full scan and counted late; audits equal), `TestRemPatch` (stand-ins with `0x80EF80` / `0x806C50` logic: stale child `z` and a 0.001 box drift patched, no force; a differing child-list state still forced), `TestCycles` (conversion; read cost; busy-loop rate). selftest ok; steerro-test ok (game image: prologues, world-level stops, K8).

**Expected [inferred], BP:** P4 discard builds -2.4 to -2.8 s per run (10+ of 15 were ApplyLotUpdate / deferral stops; the log capped at 8 lines) = about -3 to -3.7 ms/s; W6b force-all about -0.5 ms/s averaged; quiet reuse (if on) -0.2 to -0.5 ms/s. From 0.35.20's ~6-8 ms/s cut: BP cut ~3-5 ms/s, cut + sim ~4-6 ms/s: at the stage-1 edge. IP: most REM-forced rebases gone.

**Run:** `snap-p4-long` BP + IP on the 0.35.21 asi; correctness on a noisy machine (0 lot mismatches, 0 M1-M3, keep lines vs build lines, W6b no-lot lines, patched vs not-patchable lines); cost from the new cyc-ms/s lines (or wall on a clean night). Then one BP with `ReplayQuietMs=250` for the exposure line.

**Effort (hours, Claude):** disassembly ~0.8, code ~1.2, tests ~0.8, docs ~0.4: **~3.2 h**. Left: BP + IP runs (~30 min), one quiet-reuse BP (~15 min).

### 22.25 The 0.35.21 crash after the first lazy keep: freed A* object on the clone's Qs, and older cuts (0.35.22, no counter change)

**What happened [measured, `snap-p4-long-...-bp-snap-p4-long-0419` log, 0.35.21, noisy machine, 3.4 min in].** Line 212-213: a quadtree-deferral stop, released as a lazy keep (1 lot, 5 pins cleared). Lines 222-229 and 232: every later cut deferred its rebase ("waits for the batch in flight", then "a P4 run owns the private pools"), so every P4 cut made after the release was refused. Yet a clone run ran at line 230-231 (stopped at ApplyLotUpdate) and another at 236 (deferral stop), then line 237: C0000005 at `0x664396` on the worker in a clone run (P4 off), line 240 the clone rebuilt, line 248: C0000005 writing `0x0E00000C` at `0x4E5EC6` on the worker, then a jump to 0 (process gone).

**Cause [verified disassembly + source].** `0x664396` is the lookup of `0x664370`, called at `0x6645F1` with `ecx = Q + 0x28`: the Q's A\* search object's 10,007-bucket node hash (`div 0x2717`), and the bucket held a garbage pointer (`eax` `0xBF60E876`). `PcRelease` on `P4REL_LAZY` dropped the A\* object (`PcAstarDrop`, the game's deleting destructor: the block goes back to the EA heap), but the clone stayed, and every clone Q's `+0x28` still named the freed object. The next acquire re-points a Q's `+0x28` only when it holds the live P's object or the current one (`PcAcquireBody`), so the Qs kept the freed one ("odd Q") and the next runs searched in, and wrote to, freed EA heap memory. `0x4E5EC6` is the EA allocator unlinking a free block (`mov [edx+0xC], eax` with `edx` from the block's own links): heap links overwritten, consistent with those writes [link inferred]. Before 0.35.21 a lazy stop discarded and rebuilt the clone (new Qs, live `+0x28`), so only `P4REL_WRAP` (stamp wrap, since 0.29) had the same shape, and it has not been seen live.

Second hole, same release [verified log + source]: the runs at lines 230 and 236 used cuts made before the release (a parked shadow's cut or the second slot): `PcRelease` marked only the released cut's slot `dirtied`, so an older pending cut acquired a clone whose stopped lot was not rebased yet.

**Fix (0.35.22).** (1) `PcAstarDrop` remembers the dropped object (`g_pcAstarDead`); the acquire re-points every clone Q that holds it to the new object (also fixes WRAP). (2) A lazy-keep release marks every pending cut slot `dirtied`: their shadows are refused "mat"/"stale" until a cut made after the rebase. (3) `[RouteSnap] LazyKeep` (default 0): lazy keep only with `LazyKeep=1`; 0 = every lazy stop discards and rebuilds as before 0.35.21, until a run shows the keep is clean.

**Checks [offline].** `TestPcLazyKeep` (d): an A\* stand-in with the game's deleting-destructor slot (frees and fills the block); after a keep release and a blocker allocation the next acquire gets another object and every clone Q points at it, no odd Q; a second-slot cut made before the release is refused "stale". Negative control: with the dead-object test removed the assertion "every clone Q points at the new object" fails. `LazyKeep=0` makes the ApplyLotUpdate stop discard. selftest ok, `hook-sites.ts --check` ok (docs/68 row for `0x80EF80`, a compared slot value only).

**Run:** `snap-p4-long` BP with `LazyKeep=1` (and the 0.35.21 checks of §22.24); pass = no fault, no "odd Q" growth, "lazy stop released without a clone rebuild" lines followed by clean audits. Then two clean runs before calling it fixed (crash-cause rule).

**Effort (hours, Claude):** log + disassembly ~0.5, fix + test ~0.6, docs ~0.2: **~1.3 h**.

### 22.26 `snap-p4-long` BP on 0.35.22: the BP M2, consumer holds, `noclone`, the rest of the cut (0.35.23, no counter change)

Inputs: `snap-p4-long` BP 0444 and 0458 on 0.35.22 (2026-10-20, `LazyKeep=1`, silent window but agent builds on the PC: costs from the cyc-ms/s lines), their shadow jsonl (`shadow-compare-report.ts`) and logs, the Steam 1.67 exe (capstone), our source. Both runs: no fault after 10+ lazy-keep releases each (0444: 10, 0458: 10+), so the 0.35.22 fix has its two clean runs (I-94-492).

| run | compares | M2 | M4 | `nover/noclone` | cut + sim, cyc-ms/s (window 1 / 2) | longest consumer hold |
|---|---|---|---|---|---|---|
| BP 0444 | 10,621 | 1 | 5.32% | 450 | 5.27 / 5.96 | 181 ms (an 82-lot batch) |
| BP 0458 | 10,067 | 0 | 4.76% | 363 | 6.37 / 4.32 | 157 ms (an 82-lot batch) |

#### 22.26.0 The 0444 M2 is the recurring door, not the lazy keep [measured]

Plan 66 (start 1242.12, 72.62, 1754.48, goal 1261.20, 68.38, 1758.27, cost game 43.02 / copy 41.61) has the door pair of every earlier BP M2 with this goal (§21.15-§21.17, §22.16.2): from subpath 10 the game goes through door `0x285900362D9533C0`, the copy through `0x6C1100337D22F4D0`. It is shadow record 53 (ring position 732); the first lazy refusal is record 64 (position 926) and the first "lazy stop released" line comes after it, so no keep release came before it. The same request later in the run (plan 6511) matched. So it is I-94-464 (state the live search sees on lot `0x6C110033...` that the copy does not), unchanged, with `[OptsInit] Enabled=1`; not fixed this round (needs the door-answer dump of §22.16.2).

#### 22.26.1 Consumer holds: rebase batches outside the lock (`[RouteSnap] LotsUnlocked`, default 0)

**Where the holds come from [measured].** By record type (5-min lines): INS 9.8-19.3 s per 5 min but at most 5.5-10.7 ms per record (holds already end after 1 ms of records); LOTS 86 + 49 / 86 + 64 batches with max 45.8 / 181 / 157 / 54.7 ms. Every hold over ~11 ms was one RP_LOTS record: a batch with map work (whole-map resync, ~126k nodes: 45-55 ms) or the force-all batch (82 lots, 74k footprints: 157-181 ms, §22.26.2).

**What a batch apply touches [verified source].** `RpApplyBatch` and its callees (`RpApplyShells`, `RpMapDrop` / `RpMapAdd` on the clone map with its private node pool at `M+0x1C` (pools.cpp), `RpRetire`, `RpUnify`, `RpOldGc`, `RpMapResync`, `RpGraveLot` (a queue)) write only clone memory, the private pool set and EA heap blocks (map buckets through the map's EA sub-allocator, `0x4E3F70` frees), and read live addresses only as table keys (the one live read, the vtable in the resync's failure log, is under `__try`). The clone is guarded by `g_rpUse`, not by `+0x918`: `RpAudit` and `RpGc` (which also frees EA blocks) already run outside the lock. Not moved: the batch free (`RpBatchFree`: FME destructors and portal releases of untaken shells), the grave and INS / REM (the game's quadtree code on clone Qs).

**Change (replay.cpp).** With `LotsUnlocked=1` the consumer applies an RP_LOTS record holding `g_rpUse` and the pool set (`RpOpTry`; busy = retry as for a hold) but not `+0x918` (phase bit `0x10000`); the batch's leftovers are freed at the start of the next locked hold (`RpLotsFreePend`, also on switch-off). A hold stops before an RP_LOTS record. While the consumer holds the pool set, a sim cut that needs map work defers (as while a P4 run holds it) instead of the sim waiting on `+0x918`. The by-record line gains "lots outside the lock". Default 0 (new switch rule).

**Expected [inferred]:** longest hold = the longest INS / NOQ / grave step, ~5-11 ms (0444 / 0458 maxima), under the 20 ms target; LOTS time leaves the hold sum (0.3-0.4 s per 5 min). Not built: slicing one INS (the 10.7 ms one) or the whole-map resync itself.

#### 22.26.2 W6b on a live footprint: no all-lot rebase [verified source; which footprint inferred]

Both runs logged exactly one "clone run write with no lot ... W6b" and right after it an 82-lot batch (0444: 181 ms hold, 0458: 157 ms; the cut's rebase share 1.0 / 0.95 ms/s in that window, plus deferred cuts while it was in flight). `RpCloneFpLots` returns 0 for any footprint the clone map does not hold under that pointer, and the caller then rebases every lot. A clone copy always carries `RP_BIAS` (`0x20000000`) in its refcount `+8` (`RpFpCopyInto`, `RpFpCopyChild`; children too); a live footprint's count is small. A W6b (`Footprint_EnsureAllPolygons`, ecx = the footprint) on a live footprint writes only that live footprint's polygon cache, so no clone lot changed. Since `PcGridCopy` copies grid records and polygons but no footprints, the live footprint most likely comes from a live object the request names (the Sim's own or a goal object) [inferred; the new log line names it].

**Change.** `RpCloneFpLots` returns -1 for a footprint whose `+8` is below `RP_BIAS / 2`: SnEnter logs "W6b on a live footprint in a clone run ... no clone lot written" (first 8, then at powers of two) and marks nothing. A clone copy the map does not hold under that pointer (an older copy) is named by its key (every FME with that key, second pass) instead of all lots. Left as is: the worker writing a live footprint's cache during a clone run while the sim may read it (pre-existing, not changed here).

**Expected [inferred]:** no 82-lot batch (the 157-181 ms holds), the window's rebase cost -0.6 to -0.9 ms/s, and most of the `noclone` burst after it.

#### 22.26.3 `noclone`: shells-only rebases no longer wait

`nover/noclone` is the cut-level refusal: `!g_rpHave || g_rpNeedEpoch || !g_rpPub || g_rpCutDeferred`. Where the 450 (0444) / 363 (0458) sit [measured]: 52 / 34 at load (first builds), the rest in bursts (0444: 327 in shadow records 9000-10000, ring positions ~70k-107k, interleaved with "lazy" refusals and the W6b force-all; 0458: bursts of 50-132). Deferred cuts (logged as "deferred" in the split line): 136 + 37 / 129 + 77. A deferral came from any rebase need, even shells only: one map batch in flight (`g_rpLotsAt`) or a P4 run holding the pool set.

**Change (replay.cpp `RpCutBody`).** A cut whose rebase is shells only (W4 / signature lots with the Q list unchanged: `RpLotShell(qs = false)`, no Q, tree or map node; no map order) is published even with a map batch in flight or the pool set busy, and does not take the pool set; the in-flight rule follows map batches only (`g_rpLotsAt` set only for them). Shells made 149 + 84 / 81 + 67 of the batches per 5 min.

**Expected [inferred]:** `noclone` falls to the load share plus map-work deferrals (lazy-keep forced lots, W3 builds): M4 ~2.5-4% (from 4.8-5.3%). Not built: letting a cut with a deferred map rebase through for plans that do not touch that lot (needs the plan's lot set before the run).

#### 22.26.4 Signature scan at most every N ms (`[RouteSnap] ReplaySigMs`, default 0)

The split lines: signatures 1.04-1.19 ms/s (~60-66 us per cut at ~16-18 cuts/s, 82 lots), the largest steady replay step; rebases 0.34-1.01 (with the force-all), epoch 0-0.67. `ReplayQuietMs` (§22.24.3) helps only on quiet cuts: 22-24% of cuts had no record (0444: 1291 / 5400, 1089 / 4795; 0458: 1079 / 4890, 1051 / 4684), so 250 ms would save ~0.25 ms/s [inferred from those counts].

**Change.** `ReplaySigMs` = N: the per-lot signature compare runs at most every N ms; forces, shells, new and gone lots stay per cut. A rebase on a cut without a scan sets the mirror (`RpMirrorSet` keep mode) with the old signatures of every lot it did not rebase, so a node change no hook saw stays a difference until the next scan. A deferred cut that scanned clears the timer (the next cut scans again). The split line's second half moved to its own line "snap replay cut split (2)" (Log cuts at ~510 characters: the 0.35.21 tail never reached the log), with "ReplaySigMs N: signature scans S, lots rebased late by signature L" (the exposure).

**Expected [inferred]:** N = 250 at ~17 cuts/s: ~4 scans/s instead of ~17, signatures ~1.1 -> ~0.25 ms/s. Exposure: BP 0303 had 58 signature rebases in ~12 min; each such change is read by P4 / P5 runs up to 250 ms later.

#### 22.26.5 bnm: an unchanged map is shared without the sort

`bnm` cost 1.0-1.14 ms/s at ~14-15 builds/s, 64-67% of them equal to the old image ("same" 3,097 / 4,621, 2,678 / 4,110, 2,755 / 4,229, 2,592 / 4,026). Every grid add / remove (`0x636BF0` / `0x62D9F0`) sets the bnm mark, but only footprints of shape kind 4 whose owner is not a Sim (flag test against `[0x11E90FC]`) with an all-ones mask reach the writer `0x66FB40` (`0x63716C`), and the remove side the matching records reach `0x66F6D0` (docs/100 §6) [verified disassembly `0x6370BA..0x63716C`]. Replicating that test at the mark needs the object lookup (`0x938B50` / `0x939560`) on the sim's entry hook: not done.

**Change (snap.cpp `SpBnmCut`).** The cut keeps the last walk in hash order next to the image it gave (`g_spBnmFor`); a marked build walks the hash again and, when the walk is byte-equal and the old image is that image, shares it without the sort, the image copy and the compare. Equal walk means equal pairs; a re-chained but equal map is rebuilt and still shared by `put` (content compare). The audit keeps its own fresh build. Bench (selftest, this machine): an unchanged build 173 -> 40 us (4,096 entries), 750 -> 147 us (16,384).

**Expected [inferred]:** bnm 1.0-1.1 -> ~0.45-0.55 ms/s (the walk stays on every marked cut; changed builds pay one more copy of the walk).

#### 22.26.6 Expected cost [inferred]

From 0458 window 2 (no force-all: cut 3.82 + sim 0.50 = 4.32 cyc-ms/s) and 0444 window 1 (5.27): W6b fix -0.6 to -0.9 in windows with a W6b; bnm -0.5; defaults otherwise unchanged. With `ReplaySigMs=250` another -0.8. So BP cut + sim ~3.7-4.4 cyc-ms/s on the defaults (every window, not only the quiet one), ~3.0-3.6 with `ReplaySigMs=250`: stage 1 (< 5) with margin. Consumer: longest hold ~11 ms with `LotsUnlocked=1` (~55 ms without, now that the force-all is gone).

#### 22.26.7 Checks [offline]

`build.cmd`: selftest ok. New: `TestBnmShare` (a mark with no bnm change shares the image, a count change and an erase rebuild it equal to a fresh build, a re-chained equal map is shared by content and its walk kept, a cleared kept walk rebuilds; the audit equal; bench above). `TestReplay03523`: (a) with the consumer not draining, a W4 shell batch goes out behind a map batch in flight and while another owner holds the pool set, a W3 (full) rebase still waits; audits of every lot equal; (b) `ReplaySigMs=250`: a hook-less transform change plus a W4 shell rebase in the same unscanned cut, no signature rebase until the timer passes, then one, counted late; negative control: the same change followed by 0.35.22's plain mirror set is never found by the scan, only by the audit; (c) `LotsUnlocked=1`: 400 random steps with W3 / W4 rebases, 73 batches applied outside the lock, leftovers freed in the next hold, every-lot audits equal, no fault, no rebuild. `TestPcLazyKeep`: a W6b on a live footprint marks nothing; negative control: a clone-biased object the map cannot name still rebases every lot; an older clone copy is named by its key. `TestReplayLongRun` (b) now counts map batches in the ring (at most 1). `steerro-test` ok on the game image (K6, K8, world-level stops). `hook-sites.ts --check` ok (no new site).

**Run:** `snap-p4-long` BP (+ IP) on the 0.35.23 asi with `LazyKeep=1`. Correctness: 0 M1/M3, lot audits 0, "W6b on a live footprint" lines instead of "write with no lot ... W6b", no 82-lot batch. Cost: the "snap cut cost" cyc-ms/s lines (pass < 5 with margin), bnm in the cut split. Then one BP with `ReplaySigMs=250` (exposure line "lots rebased late by signature", M2 unchanged) and one with `LotsUnlocked=1` (consumer max hold < 20 ms, no fault, "lots outside the lock" in the by-record line).

**Effort (hours, Claude):** logs and shadow analysis ~0.6, source reading and disassembly ~0.6, code ~0.8, tests and runs ~0.5, docs ~0.4: **~2.9 h**. Left: three BP runs (~15 min each), one IP.

### 22.27 The recurring BP door M2: door dump (`[RouteSnap] DoorDump`, default 0) and the lot `+0x8F` suspect (no counter change)

Inputs: the 0444 shadow record of plan 66 (§22.26.0), capstone reads of the Steam 1.67 exe, our source. Offline; not run.

#### 22.27.0 What a door answer reads [verified disassembly]

`Portal_LockState 0x64F2C0` (portal in ecx, search context arg 1): the per-search answer cache `0x64F1E0` first; then L0 from the portal's cost `+0x2C` (`>= [0xFED008]` = locked), the router's AGS mask (`0x624180` / `0x55DA60` on `[ctx+0x40]`) against the portal's `+0x78/+0x7C` and every variation (`+0x5C` vector, 0x38-byte entries, mask `+0x30/+0x34`), and the route's forbidden list (`0x8292D0` -> `0x8294E0` -> `0x81C9B0` on the owner id `+8/+0xC`). Then the owner object (`0x938B50` / `0x939560`), its lot (`0x935770`), and that lot's graph through `LotTable_GetIfPresent 0x62FB60` on the search's lot table `[ctx+0x44]`. **Only if that lot graph's byte `+0x8F` is set** does it call `World_FirePortalLockedQuery 0x791C00` at `0x64F4D3` (our P4 door stub); an answer of 0 or > 3 clears `+0x8F` (`0x64F4EE`) and keeps L0. `RouteManager_SetPortalLockStatus 0x74B490` is the other writer (`mov [eax+0x8F], cl`).

#### 22.27.1 Why the clone can skip the ask [verified source; the case inferred]

The clone's lot graphs are byte copies of the live node made at the lot's last rebase (`RpLotShell`, `memcpy` of the 0x194-byte node). What forces a rebase is the lot signature `RpSig` (built byte `+0x8C`, `+0x40`, transforms, portal and Q vectors): **`+0x8F` is not in it**, and the P3 lot image leaves it out on purpose (snap.cpp header: "the planner-cleared lock byte"). So a clone lot keeps the `+0x8F` of its last rebase: a later `SetPortalLockStatus(lot, true)` (in `nr` bit 8 only if it falls inside the plan's window) or a live 0-answer clear is not seen.

With clone `+0x8F` = 0 and live = 1 on lot `0x6C110033...`: the live search asks script about door `...7D22F4D0`, gets Locked and pays 1.82 more through `...2D9533C0`; the clone run never asks (no `door-miss`; the recorded answer stays unused), keeps L0 = unlocked and walks the door. That fits the recurring pair (same costs every run, `stale` false, `nr` 0, OptsInit on). The other direction (clone 1, live 0) makes the clone ask a key the live run did not record: a `door-miss` refusal, never an M2. Why the copy would hold 0 on that lot is not known (candidates: its first copy taken before the lot's first `PortalPathPlan` handler set the byte at load and no rebase since; or a 0 answer replayed in a clone run, which clears the shared clone copy) [inferred].

#### 22.27.2 The dump (`native/ts3native/p4door.h`, included by p4.cpp)

`[RouteSnap] DoorDump=1` (default 0), `DoorDumpMax` (default 32 dumps), `DoorBox=x0,z0,x1,z1` (optional: also any compared plan whose goal x/z lies in the box, matched or not; for this goal `1260,1757,1262,1759`). Log-only, no counter. Taken in `P4ShadowRun` on an M2/M3 (or a box goal) while the clone is still held; a `"doors"` block after `"copy"` / `"obst"`:

- `ids`: the path owner ids the two answers do not share (all of them when they share every one; at most 8). Plan 66: `...2D9533C0`, `...7D22F4D0`;
- `asks`: the job's live door asks (lot, portal owner, rooms, initialLocked, answer, `used` by the clone run, at most 96), `asksN`, `unused`;
- `f8fDiff`: every lot whose `+0x8F` in the clone differs from live **at the plan** (all lots read right after the live `Route_PlanLocked`, still under the job's `+0x918`; DoorDump only) or live now, as `[lot, clone, plan, now]`, with `f8fDiffN`;
- `clone` / `live`: each lot holding a portal of `ids`, with `+0x8F`, `+0x8C` and the portal (pointer, cost `+0x2C`, rooms `+0x48/+0x4A`, AGS mask, variation count). The clone holds live portal objects (H20b), so a different pointer = a replaced portal. Live read under one `+0x918` try, as the obstacle sets;
- `mirror`: ts3fixes' door mirror record of each id (lock type, owner, household, one-way, rooms), when it has one.

One log line per dump ("P4 door dump plan N ... lots with +0x8F clone != live: K") and up to 4 "lot ... +0x8F clone c, live at the plan p, live now n" lines.

**Reading the next run:** `f8fDiff` names lot `0x6C110033...` as `[lot, 0, 1, 1]` and the `...7D22F4D0` ask has answer 1 and `used` 0 = I-94-499 confirmed: build the fix below. `f8fDiff` empty and the portal records equal on both sides = the per-Sim inputs (AGS mask, forbidden list) are next.

#### 22.27.3 Proposed fix (not built: replay.cpp belongs to the next round)

`RpSig` mixes `g[0x8F]` next to `g[0x8C]` (one line). A `+0x8F` change then shows as a signature difference at the next scan and that lot is rebased (the shell copy carries the byte). Cost: `+0x8F` changes only at handler add/remove and 0 answers, so a few rebases per load [inferred]. With `ReplaySigMs` > 0 a change waits up to N ms, like any other signature change. Not chosen: copying live `+0x8F` into clone nodes at the cut (writes a node that older versions share while a clone run may read it).

#### 22.27.4 Checks [offline]

`build.cmd`: selftest ok. New `TestP4DoorDump`: fake live and clone lot tables (two lots, one portal each, clone lot B `+0x8F` = 0): ids = the two unshared doors, the unused live ask, `f8fDiff` = `[lotB, 0, 1, 1]`, portal records on both sides, the mirror record, the `DoorDumpMax` cap, box mode (a matched plan in the box is dumped, one outside is not), off = never, a broken bucket pointer = `cloneState` "fault" with no crash.

**Run:** the next `snap-p4-long` BP with `[RouteSnap] DoorDump=1 DoorBox=1260,1757,1262,1759` (the M2 does not come every run; the box also dumps the matched requests at that goal).

**Effort (hours, Claude):** record and disassembly reading ~0.5, code ~0.5, test and build ~0.3, docs ~0.2: **~1.5 h**. Left: one BP run (~15 min), then the one-line fix and one BP to confirm.

### 22.28 Lot `+0x8F` in the replay signature (0.35.24, no counter change)

Built from §22.27.3 (I-94-499 / I-94-500). `RpSig` (replay.cpp) now mixes `g[0x8C] | g[0x8F] << 8` in the slot that held `g[0x8C]` alone. A `+0x8F` flip with no other node change is a signature difference at the next scan; the Q list is unchanged, so the lot goes out as a shell refresh (`rpRebaseWhy[2]`). `RpLotShell` copies the whole node (`memcpy` of `kRpNodeSz`), so the clone lot then holds the live byte [verified source + selftest].

**Event-driven mark: not built.** `RouteManager_SetPortalLockStatus 0x74B490` is already an IC slot swap in routesnap.cpp (E11), but it carries a portal, not a lot key, and snap.cpp already re-images every lot from it; the clearing write `0x64F4EE` sits inside `Portal_LockState` (a mid-function patch on the planner path). With `ReplaySigMs` = 0 (the default) every cut scans signatures anyway; with `ReplaySigMs` > 0 the flip waits up to N ms like any other hook-less change. Add the mark only if a BP run shows an M2 inside that window.

**Cost [inferred]:** `+0x8F` changes at handler add/remove, `SetPortalLockStatus` and 0 / > 3 answers, so a few extra shell refreshes per load; the scan itself is unchanged (one more byte in a DWORD already mixed). Watch `rpRebaseWhy[2]` in the next BP against 0.35.23.

**Checks [offline]:** selftest ok: `TestReplaySigMix` adds 6 lone `+0x8F` flips: the 0.35.23 signature (`RsOldSig`) is unchanged on each (the stale shape: no rebase, the clone keeps the old byte); with 0.35.24 the next cut rebases that lot once, the clone lot's `+0x8F` equals the live byte, audits equal, and a second cut rebases nothing. steerro-test ok on the game image.

**Run:** the next `snap-p4-long` BP with `[RouteSnap] DoorDump=1 DoorBox=1260,1757,1262,1759`: expected no M2 at goal 1261.20 / 1758.27 and an empty `f8fDiff` in any door dump.

### 22.29 Why `snap-p5c` waited more than no snapshot at all, and the INS retire scan (0.35.25, no counter change)

Inputs: `snap-p5c` BP 0657 and IP 0709 (0.35.19, `FreeLock=1`, 2026-10-20, noise "medium": ~8% other apps on the game CPUs, so ms/s differences under ~5 are not resolved), their profiles (`hitches.jsonl`, `seconds.csv`), logs and `native.json`; baselines `hitch-attr` BP (0.34.10, 2026-10-19) and IP (2026-10-20), env-on, no snapshot; the consumer lines of the later `snap-p4-long` runs on 0.35.22-0.35.24; our source.

#### 22.29.1 Breakdown [measured]

| | BP base | BP P5c | IP base | IP P5c |
|---|---|---|---|---|
| sim waits on `+0x918`, all frames (ms/s) | 68.0 | 87.5 | 73.1 | 98.8 |
| of it in frames >= 50 ms / below | 50.4 / 17.6 | 57.3 / 30.2 | 51.1 / 22.0 | 76.8 / 22.0 |
| waits/s, ms per wait | 16.6, 4.09 | 22.9, 3.82 | 9.1 | 11.3 |
| replay consumer under `+0x918` (snap-audit-report) | - | 66.6 (INS ~97%) | - | 64.8 (INS ~87%, LOTS ~6 ms/s) |
| P5 plans / taken / refused stale | - | 830 / 144 / 491 | - | 568 / 106 / 322 |

`+0x918` wait (ms/s, frames >= 50 ms) by the frame's longest-wait key, base -> P5c. BP: steering obstacle query `0x85FE10` 12.7 -> 10.2, gate 0 `0x62EF7A` 7.2 -> 7.2, gate 12 Contains `0x62F782` 5.3 -> 5.9, UpdateSimFootprint `0x833593` 5.6 -> 5.2, steering avoidance `0x846D21` 4.8 -> 4.5, ObjectFootprintFromTool `0x8334CC` 2.6 -> 3.9, gate 10 goal step `0x760BFF` 2.3 -> 3.7, gate 12 GetIfPresent `0x62FB74` 1.4 -> 4.3. IP: `0x85FE10` 20.7 -> 27.8, `0x62FB74` 2.4 -> 8.1, `0x833593` 3.4 -> 6.0, `0x8334CC` 3.9 -> 5.2, `0x62EF7A` 3.2 -> 5.5, `0x846D21` 2.3 -> 3.4. No single key carries the increase: it spreads over every sim-side acquirer, as an extra holder of the lock would. BP's paired minutes are higher in 10 of 10 (mean +21.6 ms/s).

The key only names where the sim waited, not who held the lock. `HaNote` counts a wait whenever a job is queued or running and the sim's try fails (ts3native.cpp `LockAcquireAsync`), whoever holds `+0x918`: the job worker or the replay consumer [verified source]. Consumer holds while no job is busy go uncounted, so the measured share is a lower bound.

#### 22.29.2 Verdicts

- **(a) The replay consumer holds `+0x918`: verified, the main cause, but not the record type assumed.** 66.6 (BP) / 64.8 (IP) ms/s of consumer time under the lock, against none in the baselines. By record (5-min lines): INS 9.9-28.0 s per 5 min (BP), 13.5-19.6 (IP); LOTS 0.15-0.28 (BP), 1.7 (IP). 0.35.23's `LotsUnlocked=1` moves only LOTS: `snap-p4-long` on 0.35.23 / 0.35.24 still holds 49-115 ms/s (INS 14-34 s per 5 min; 0615 with `LotsUnlocked=1`: 50 / 105 ms/s). It fixed the longest hold (49 -> ~6.6 ms), not the sum. Share of the excess: most of BP +19.5 and IP +25.7 ms/s [inferred: the excess is spread over all keys, waits/s up 38% at the same ms per wait, the consumer is the only new holder; P5 jobs lend rather than add].
- **(b) P5c covers only async ReplanFromPosition: verified.** `RouteSnap.Kinds=8`; BP 830 P5 plans in ~10.5 min (~1.3/s of ~16.7 routes/s), 144 answers taken, 491 refused stale (59%; 297 by writes before the window, 194 inside). P5 job time 5.5 s, lent 4.2 s (76%) = ~7 ms/s of lock the sim may share. The other ~60 ms/s of job-held lock (Route.Plan jobs, the sync plans' gates, destroys, UpdateSimFootprint) is out of P5c's reach. Share of the 87.5: P5c can remove at most ~7-9 ms/s on BP in this form.
- **(c) P5c's own acquire / flush / park adds waits: refuted as a cause.** Retake 23 ms in the run (BP and IP), door-ask retakes inside that; parked destroys do not wait (that is the point of parking): `p5cFlushRefused` (BP 235, IP 433) counts flush tries made while a job runs, `p5cAgeMaxUs` 99 ms (IP 457 ms) is how long a parked reference waited, not the sim. Sim acquires the P5b / P5c windows granted instead of waiting: BP 17,026 steering + 13,863 gate-0 hits + 297 gate 12 + 1,160 plain; IP 24,027 steering + 1,783 plain. Net effect of (c) ~0 to slightly negative [inferred from the counters].

#### 22.29.3 What an INS costs, and why [verified source; per-path share inferred]

INS records cost 1.1-1.6 ms each under `+0x918` on BP in every run since 0.35.14 (the 0.35.14 bucket fix took 1.5-3.2 down to that). The game's `ApplyInsert 0x665C50` on a clone Q is a tree insert (microseconds). The rest is `RpFpUse`: a footprint whose old clone copy nothing holds any more (a moved object: its REM came first and dropped the last FME) goes to `RpRetire`, which runs `RpRepin` (walks every clone footprint and reads each block's header), puts the old copy into `c->old` / `oldLive`, so the unify check then finds the footprint's own live key in `oldLive` and runs `RpUnify` (walks `fps`, `kids` and `old`), and `RpOldGc` then frees the old copy and rebuilds `oldLive`. All of it for a copy no FME and no child pin refers to: `RpRepin` can only move pins (`old+8` counts them, so `RpFpRefs(old) <= 0` means none), and `RpUnify` moves FMEs off copies no FME holds. Measured offline: one `RpRepin` over 74,000 scattered clone footprints (BP's clone size) 270-430 us; the three `RpUnify` table walks and the `oldLive` rebuild come on top.

#### 22.29.4 Change (replay.cpp, `[RouteSnap] InsFreeInPlace`, default 0)

With `InsFreeInPlace=1`, `RpFpUse` frees an old copy with `RpFpRefs(old) <= 0` at once (`RpKids` out, `RpFpFree`, as `RpOldGc` would a moment later) and treats the insert as a first copy: no repin, no `oldLive` entry, no unify unless another retired copy of that footprint is still held. A copy still held (refs > 0, shape changed) is retired as before. New 5-min log line: "old footprint copies at an insert, last N s: freed in place F, retired R (whole-clone repin scans S)". Off = 0.35.24 behaviour.

**Checks [offline].** selftest ok (3 more runs ok). `TestInsFreeInPlace`: the same 8,000-step random replay (inserts, removes, replaced footprints, W3 / W4, lot adds and removes, cuts every 5 steps, every-lot audits every 400) off and on: audits equal both ways, same clone footprint count at the end, off retires 30 (30 repin scans), on frees the same 30 in place (0 scans); bench above. Not run: steerro-test (no game image path changed).

#### 22.29.5 Expected [inferred, I-94-501]

If most INS take the freed path (the log line tells): consumer holds BP 50-115 -> ~5-15 ms/s, IP similar plus LOTS (~6 ms/s, gone with `LotsUnlocked=1`). Sim waits on `+0x918` with P5c on: back to about the no-snapshot level (BP ~68, IP ~73) or below by P5c's lent share (~5-9 ms/s): BP ~60-70, IP ~65-75. If retired dominates instead, nothing changes and the INS time is elsewhere (`RpFpRefreshIn`, the game insert).

#### 22.29.6 Next steps

1. **Run `snap-p5c.json` on 0.35.25** (`game-copy/ts3native.asi.snapp5-03525`, settings `InsFreeInPlace=1 LotsUnlocked=1 ReplaySigMs=250 LazyKeep=1`), BP + IP. Read the new log line and the consumer ms/s first.
2. **Widen what P5 takes, Plan first (P6).** `snap-p4-long` on 0.35.24 BP: 10,075 Route.Plan compares, M2 0, M3 0 (one run; 0.35.23 runs had 3-5 M2, all the door fixed in 0.35.24); Plan jobs hold most of the job lock time. Gate: the same on IP and a second BP before the take path for Plan is built. Replan / PlanFromPoint have no shadow compares yet (`RouteAsync.Kinds` bits 1 / 2 never ran with P4): shadow them first.
3. **Stale refusals (59% BP, 66% IP of P5c answers):** 297 / 118 come from writes between the cut and the window (job queue latency). A cut at the window start, or a per-lot stale test against the plan's lots, would raise the take rate; design only.

### 22.30 `snap-p5c-ab` on 0.35.25: what limits the gain, the P5 copy under the job's hold, P6 plan (0.35.26, no counter change)

Inputs: `snap-p5c-ab` BP run 1 (`snap-p5c-ab-2026-10-20-bp-first-ab`), BP repeat (`...-bp-rep-ab`) and IP (`...-ip-snap-p5c-ab`), all on `game-copy/ts3native.asi.snapp5-03525` (0.35.25, `InsFreeInPlace=1 LotsUnlocked=1 ReplaySigMs=250 LazyKeep=1`, P5c `FreeLock=1`, `Kinds=8`), 2-min slices NFNNF after the warm-up; the counter snapshots per side (`-ab-native.jsonl`), `wait-ab.ts`, the IP `ts3native.log`; our source.

#### 22.30.1 Per side [measured]

| per s (on / off) | BP run 1 | BP repeat | IP |
|---|---|---|---|
| steering S2 `0x85FE10` wait (ms/s) | 33.1 / 21.6 | 23.6 / 22.2 | 34.9 / 33.2 |
| all `+0x918` waits `haUs[0]` (ms/s) | 100.7 / 93.9 | 90.7 / 91.9 | 84.8 / 89.2 |
| async jobs started | 21.2 / 26.8 | 21.5 / 26.3 | 10.0 / 10.7 |
| job time under `+0x918` (ms/s), of it ReplanFromPosition | 169 / 159, 42.6 / 35.5 | 154 / 154, 43.8 / 28.4 | 121 / 130, 22.8 / 23.8 |
| Route.Plan job time (the rest, ms/s) | 127 / 123 | 110 / 125 | 98 / 106 |
| P5 plans / taken / refused stale (per run side, ~240 s) | 340 / 67 / 184 | 354 / 58 / 214 | **0** (Mode=2 off, below) |
| lent window (ms/s) | 9.0 | 9.1 | - |
| P5 copy (`snMatUs`, ms/s; 5.7 ms per acquire) | 7.2 | 7.5 | - |
| Mode=2 START cut on the sim (`snPcCutUs`, ms/s; ms per cut) | 12.9 (9.1) | 15.7 | - |
| door asks per P5 plan | 20.5 | - | - |

Steering S2 on vs off: +11.5 (run 1), +1.4 (repeat), +1.7 (IP): run 1's increase is run-to-run variance (same build, same settings), not a P5 effect [measured]. All `+0x918` waits on vs off: +6.8, -1.2, -4.4 ms/s: neutral within noise.

**The IP A/B did not measure P5.** Its log has `P4 FAULT in a clone run: exception C0000005 at 0x3D95D666 (plan 318, kind 3)` during the warm-up slice (eip in heap, stack `0x668654 0x66C291 0x61C2B2 ...`), then `RouteSnap: Mode=2 off: P4 fault`; `m2Plans` 0 in every counted slice, `snP4Ready` 0. Before it, two `P5 verify ... M2` lines (plans 81, 110) and, after it, a replay audit mismatch on lot `0x08F30052BF12F5B0` and `snap replay: fault applying record 25766`. Its "on" side is the snapshot (cuts, consumer) with no P5 at all. Our build faulted: our bug until proven (crash-cause rule); triage before any IP timing claim [measured; cause not analysed].

#### 22.30.2 What limits the gain [measured unless marked]

1. **Coverage.** P5 takes only async ReplanFromPosition: 1.6-1.7 jobs/s of 21-27, 23-29% of the job lock time. Route.Plan jobs hold 110-127 ms/s on BP, out of P5's reach.
2. **Take rate.** 17-20% of P5 plans are taken; 54-60% are refused stale (a recorded routing write since the START cut), the rest nover / verify / nr. A refused job ran the copy (under the hold) and the clone run (lent) and then the game's plan: ReplanFromPosition job time under the lock is up +7 to +15 ms/s on the on side.
3. **The copy under the job's hold [verified source].** `P5Plan` called `P4CloneAcquire` before `P5cLend`: the copy (5.7 ms per acquire, `snPcMatUs` 7.1 ms/s) ran with `+0x918` held, about as long as the lent window itself (9.0 ms/s). It reads only the cut's copies and P3 images and writes only the worker's copy and the clone under `g_rpUse`; game code runs in it only when a new cAStarSearch, W', FindClosest block list or closed list is made (`PcAstar`, `PcWp`, `g_pcClosedInit` on a new R image).
4. **The START cut on the sim [measured; split not measured].** `PcCutFn` holds `+0x918` on the sim thread 9-10 ms per Mode=2 START (12.9-15.7 ms/s). The snapshot's own cut split puts `SpCut` at ~0.5 ms per cut, so most of it is `PcPrepare` (pending lot updates, quadtree flushes, lazy lot graph first use: the game's writers, moved from the plan [inferred]), `PcSnap` / `PcWxGather`, `PcGridCopy` / `PcKeysCopy`. It is sim time, not a wait, so `wait-ab` does not show it. With one cut per START it is the blocker for P6 (below).
5. **Pre-acquire refusals kept the consumer at the cut [verified source].** `P5Plan` never dropped the cut's hold when it refused before the acquire (capture, rtBusy, cold), so the replay consumer stayed at that cut until `kPcPendMs` (1 s) or the next cut; P4's shadow path drops it (`P4CloneDrop`).

#### 22.30.3 Change (0.35.26: p5.cpp, p5c.cpp, p4clone.cpp)

- `PcAcquireOwnOnly(ver)`: the acquire for this cut makes no game call (A* object and W' exist, W' from the same live W, closed list built for the R image the cut carries). Then `P5Plan` opens the window (`P5cLend`) before the acquire, so the copy runs with the lock lent; a refused acquire retakes before the game's plan. Otherwise the order is as before. Verify jobs unchanged (they keep the hold).
- `P5cStaleEarly`: a recorded routing write since the START cut (the P5c stale test, known before the acquire) skips the acquire and the clone run; the game's plan answers at once (counted `p5cStale[0]`, fallback epoch). Only with P5c on; a window `P5bOpen` would have refused could have taken such an answer (conservative).
- A refusal before the acquire drops the cut's hold (`P4CloneDrop`).
- Log every 5 min: "P5: last N s: acquires inside the lent window E (of A acquired since start), stale before the acquire S (skipped acquire and run), cut holds dropped before the acquire D".

Expected [inferred, I-94-504]: job time under `+0x918` -5 to -8 ms/s on BP (the copy lent; ~half the stale jobs, 0.4/s, skip ~5.7 ms held plus their clone run); `m2JobUs` and `p5bWinUs` drop with the skipped runs; taken answers unchanged. Not a ship-level gain: the ship rule (~20 ms/s) needs P6.

**Checks [offline].** `build.cmd` selftest ok. `TestPcMode2` (e): with A* and W' made, the copy runs inside the window (one window per job, taken); a write after the START cut: `p5cStale[0]` +1, no acquire, no window, fallback epoch, the cut's hold dropped (`g_rpHoldAt` 0), the next job taken; (b) a bad clone after an early window: the window closes before the game's plan (retaken every level). `TestP5cIn`: recorded writes before a window are 4x rarer (one there now skips the window, which made its in-window counts flaky: 2 of 10 runs failed with the code change before this test change); 20 more runs: 19 ok, 1 failure in the lazy-keep W6b fixture (`selftest.cpp` "W6b lots", `PcCloneFme` / `SnEnter`, code this change does not touch; flake not seen before in this session's runs, not triaged). Not run: steerro-test (no game image path).

#### 22.30.4 P6: the smallest safe step to Route.Plan answers (design, not built)

What P6 needs, in order (each a gate for the next):

1. **IP fault triage first (G0).** The 0.35.25 IP clone-run fault (§22.30.1): capture, disassemble `0x668654` / `0x66C291` / `0x61C2B2` (the A* expand path into a heap eip: a stale vtable or function pointer in the clone), cause before fix; then 2 clean IP runs of `snap-p5c` with Mode=2 on to the end. No P6 work is valid while Mode=2 turns itself off on IP.
2. **Plan compares on both worlds (G1).** `snap-p4-long` on 0.35.24 BP gave 10,075 Route.Plan shadow compares, M2 0, M3 0 (one run). Need: the same on IP and a second BP, on the build with the IP fix (`Kinds=1` shadow, Mode=1).
3. **Cut cost per START (G2, the real blocker).** Route.Plan STARTs come at ~20/s on BP. One Mode=2 cut per START at 9-10 ms on the sim under `+0x918` would cost ~200 ms/s; and Mode=2 refuses a cut while any job is queued or running (`PS_BUSY`), so with back-to-back Plan jobs most STARTs would get no cut (nover). Needed before P6: (a) the `PcCutFn` split (prepare / P3 cut / snapshot / grid / keys, 5-min log, no counter change); (b) Mode=2 cut sharing as Mode=1 has it (`PcBorrow`: a START while a job is queued or running borrows the newest pending cut; the P5c stale test then refuses any answer with a routing write since that cut, so correctness rests on the same rule P5c already uses). Gate: cut ms/s at P6 job rates under ~5 ms/s on BP.
4. **Take switch (the code step itself, small).** `[RouteSnap] TakeKinds` (default 8 = ReplanFromPosition): `P5OnStart` arms kind 0 jobs when bit 1 is set; `P5Plan`, the window, the stale test, the door proxy and the answer move are kind-independent (same `Route_PlanLocked` capture the shadow compares). Verify 1 in 10 as now. Gates live: `snap-p5c` with `TakeKinds=9`, verify M2 / M3 0, Mode=2 on to the end on both worlds, then the A/B with the ship rule.

Effort (Claude, wall clock): G0 triage ~1-3 h plus 2 IP runs; G2 split log ~30 min + 1 BP run; cut sharing ~1.5-2 h + selftest; TakeKinds ~30 min; runs: ~4 BP + IP pairs (~25-30 min each), the A/B on a clean night.

### 22.31 G0: the IP clone-run faults on 0.35.24 / 0.35.25: clone leaf entries that outlive their FME (0.36.2, no counter change)

Inputs: `snap-p4-long-2026-10-20-ip-snap-p4-03524-0847` (0.35.24, Mode=1, `LazyKeep=1 LotsUnlocked=1 ReplaySigMs=250`) and `snap-p5c-ab-2026-10-20-ip-snap-p5c-ab-0813` (0.35.25, Mode=2, `InsFreeInPlace=1` as well) `ts3native.log`; capstone reads of the Steam 1.67 exe; our source.

#### 22.31.1 The two faults [verified: log context + disassembly]

| run | fault | stack top | what the game did |
|---|---|---|---|
| 0.35.24 IP, plan 422, kind 0 | eip `0x3DFBE76D`; `esi` 3DA63CE8, `ecx` 99EC26A0, `edx` 7A4C5BE0 | `0x667F0F` in `0x667DB0` (from `0x66B0DD`) | `0x667F04..0x667F0D`: leaf entry `[ebx]` = FME (`esi`), `ecx` = FME `+8` (the footprint), `edx` = its vtable, `call [edx+0x60]` |
| 0.35.25 IP, plan 318, kind 3 | eip `0x3D95D666`; `esi` 41E706D4, `ecx` 9A7B5018, `edx` 9A7B5338 | `0x668654` in `0x6685B0` (from `0x66C291`) | `0x668636..0x668652`: same walk, `call [edx+0x84]` |

Both walk a quadtree leaf's 12-byte entries {FME, mask} and call through the entry's FME `+8` footprint. The "vtable" word is a heap address (in the second, 0x320 bytes after the object itself), so the footprint object is freed memory: a clone footprint copy (our `RpAlloc` heap) whose block was released and reused.

#### 22.31.2 Why a clone leaf can name a freed FME [verified disassembly; I-94-481 closed]

- Leaf entries hold no FME reference: the leaf insert `0x6653A0` (called from ApplyInsert at `0x665E72`) takes none; ApplyInsert's `+4` increments are its own temporary hold (`0x665D84`).
- ApplyRemove `0x666750` per map node of the id / ~id on the Q: asks the footprint's `+0x2C` for the FME's level, skips the leaf erase when the answer is flat (`0x66683C..0x666873`), else `0x666010` erases the FME's entries only in nodes whose rect the answer reaches (`0x6660CF..0x6660FC`, then recursion); then `0x628F00` unlinks the map node and the FME's `+4` drops to 0: deleting destructor (`0x6668A4..0x6668BE`), which releases the footprint (`+8`).
- So any replayed remove whose copy answers other bounds than the clone's insert used leaves entries pointing at a freed FME; the copy itself goes when its references reach 0 (`RpGc` / `RpOldGc`, or at once with `InsFreeInPlace`). The next walk of that Q, in a P4 clone run (`0x667DB0`, `0x6685B0`) or a later replayed insert / remove, reads the freed FME and copy.

#### 22.31.3 Which removes did it [verified log order; share inferred]

Both logs show the 0.35.21 REM patch firing on child footprints (class `0xFEBF90`, id `0x0000078000000000`) before the fault: "replayed remove on Q ...: copy bounds 0.100 4.405 25.902 35.148 patched to live 2.100 6.405 23.902 33.148" (128 by 0.35.24's fault, lines 200-209 on 0.35.25 ahead of the fault at 252). The copy is 2.0 to 4.5 wider than live on every side. Since 0.35.21 the patch writes live's inputs into the copy and the remove then erases only inside live's rect, but the clone inserted that child with the copy's wider rect: the cells between the two rects keep their entries, the map erase frees the FME, and no lot is forced (patched = "equal"). 0.35.24's audit then found exactly that shape: lot `0x08F3005353628460` Q 1, "only in the clone" child `0xFEBF90` entries, 1,348 and then 5,155 more than live, the rebase "waits, a P4 run owns the private pools", and plan 422 faulted in that window. The flat and unpatchable cases (forced since 0.35.14 / 0.35.18) leave the same dangling entries until their rebase, which P4 runs can precede.

Not the cause: `LazyKeep` (no "lazy stop released" line in either log), `LotsUnlocked` (LOTS batches, not REM), `InsFreeInPlace` (only on 0.35.25; it frees a copy no FME references sooner, the dangling entries hold none either way), the A* object of §22.25 (re-pointed since 0.35.22; this fault is in the leaf walk, not the node hash), houseboats / water (no water code on either stack).

#### 22.31.4 Fix (0.36.2: replay.cpp `RpRemFlat`, `RpRemCovered`)

`RpRemFlat` now collects every copy whose answer is flat or differs from the REM record's live answer (patched or not; up to 16 copies per remove, deduplicated) instead of stopping at the first. The consumer then runs the game's ApplyRemove with those copies' vtables swapped for a private copy of their class table (`RpCoverVtFor`, 0x200 bytes, one per class) whose `+0x2C` answers -1e9..1e9: `0x666010` visits every node and erases every entry of those FMEs, as the map erase drops every node of the id. The tables go back in a `__finally`. Forcing is unchanged (flat and unpatched differences still rebase the lot; patched ones do not). A remove past 16 copies forces its lot as before. Log: "snap replay: removes erased with a cover rect ...: N so far" at 1, 10, 100, ... Cost: one walk of that Q's tree per such remove (0.35.24 IP: 128 patched removes logged before its fault, a few minutes in).

Residual [inferred]: a remove where the copy answers live's bounds but the clone's insert used others (a copy refreshed in place between the two) is not detected and can still keep entries; the audit names it ("only in the clone") and forces the lot. Watch for "only in the clone" lines with no preceding difference line.

#### 22.31.5 Checks [offline]

- selftest `TestSnapReplay` (4 seeds), the 0.35.18 far-copy block now runs twice: pass 0 = negative control (`g_rpRemCoverOff`): the remove keeps the copy's 3 entries and all 3 are orphans (FME held by no map node, `RfOrphans`; the game frees them, the stand-in pins them); pass 1: 0 clone-only entries, 0 orphans, one difference logged and the lot still forced, equal after the rebase, no window mismatch. The flat block passes with the cover. `TestRemPatch` uses the 0/1/2 answer. selftest ok.
- steerro-test (game image): `RkCoverRemove` inserts game footprints with the game's ApplyInsert, makes their `+0x2C` answer a rect outside every Q (the drifted-copy shape), and removes them through `RpRemCovered` with the game's ApplyRemove: 8 footprints, no entry and no orphan left, the table put back; REPLAY K1 clone == live at every cut (the random steps took the cover path too). steerro-test ok.

#### 22.31.6 Run

`snap-p4-long.json` jobs `ip-snap-p4-0362-1` and `-2` (asi `game-copy/ts3native.asi.snap0362`, the 0.35.24 IP settings). Pass (both runs, crash rule): no "P4 FAULT", no "fault applying record", cover lines present, "only in the clone" child-entry mismatches gone or rare. Then G1 (§22.30.4).

**Effort (hours, Claude):** logs + disassembly ~0.8, fix + tests ~0.8, docs ~0.3: **~1.9 h**. Left: 2 IP runs (~25 min each).

### 22.32 P5 / P5b / P5c ready for the first live correctness run, bundled with every current feature (0.36.23, no counter change)

Ledger docs/51 §221. Last audit was §22.22 (0.35.19). Since then: 0.35.20-0.36.2 replay work (§22.23-§22.31), DestroyPark (design G standalone, 0.36.11, release points narrowed in 0.36.19), the Apex stand-down (0.36.20 tree, `apex.cpp`), H2 `[LocoWindow]` holding job starts, the FallbackAsync job cap rework (0.36.20) and the RO pieces (S2, `[AvoidRO]`, `[SlotEnabledRO]`, `[ObstructedRO]`, `[LotFrontDoorRO]`). Nothing of Mode=2 has run with VerifyEvery=1 yet. Sources: our source, the §22 ledger rows, docs/data/apex-sites.csv. No game run.

#### 22.32.1 Bugs found and fixed [verified source + selftest]

| # | What | Change |
|---|---|---|
| 1 | `P5OnStart` never set the job's cut write count `j->p4W` (P4OnStart does since 0.35.6). `P4LiveBegin` then took the slot's last value as `c.w0`, so `c.stale` of a Mode=2 job was noise, and `P5Plan`'s verify branch called `P4Classify` without `stale` at all. A recorded routing write between the START cut and the job's live plan (the job's queue time, `P5PreLock`'s wait, a held H2 start) makes the live plan see a newer world than the clone: such a difference was counted M2 ("would-be wrong") instead of M5 (time skew). At ~1,600 recorded writes/s on BP, a VerifyEvery=1 run would have failed its M2 gate on skew alone [frequency inferred] | `P5OnStart` keeps `g_pcCutW` / `p4W` / `p4Why` as `P4OnStart`; the verify branch reads `c.stale = g_spWrites != c.w0` right after the game's plan and passes it to `P4Classify` (selftest: the same goal-index difference is M2 without a write, M5 and `"stale":true` with one write after the cut) |
| 2 | Verify's non-routing window ended at `nr1`, taken after the clone run but before the game's plan, which runs later in verify; physics / destroy / lot-index writes during the game's plan (they do not need `+0x918`) were outside the window | verify takes `nr1` again after the game's plan, with the plan's own reader bits (`t_p4Read`) |
| 3 | Verify jobs never lent `+0x918` (P5b `p5bRefused[0]`, P5c not armed), so a verify run could not show that answers stay equal under a lent window | `[RouteSnap] VerifyLend=1` (default 0): verify jobs open the P5b / P5c window like taken ones; a P5c stale answer is compared (M5 through `c.stale`) instead of refused. `P5cStale` now runs for every job (it also clears the worker's `t_p5cRan`) |
| 4 | A final M2 / M3 of a Mode=2 verify job carried no `obst` block (only `P4ShadowRun` called `P4ObCapture`), so an in-room M2 like plan 2337 (I-94-381 / I-94-391) could not be named in a P5 run | verify calls `P4ObCapture` on M2 / M3 while the clone is held (`ShadowObst=1`, the default) |

#### 22.32.2 Open items

| item | cause | verdict | this build |
|---|---|---|---|
| I-94-322 options hub `+0x34` (`[OptsInit]`) | the game's own uninitialised read; with `Enabled=1` (default since 2026-10-19) both live and clone start at 0 | verified (I-94-380, 9 records); closed for P5 when `Enabled=1` | `ApplyP5` logs a warning when VerifyEvery > 0 and `[OptsInit] Enabled` is not 1 (Enabled=2 leaves the game's stack in the live plan: door-pair M2s that are the game's). The recurring BP door M2 that was not the hub (I-94-464) is lot `+0x8F` (I-94-499, fixed 0.35.24 in `RpSig`) |
| I-94-381 in-room M2, plan 2337 | 5 hops from the differing read (in-room A\* -> lot quadtree leaf walk `0x667DB0` -> FME `+8` footprint -> polygon cache `+0x38` -> `Footprint_EnsureLevelPolygons 0x80E5B0` refill): the only unrecorded path is a polygon cache invalidated (`0x80E0B0`, vtable callers only) and refilled from changed object / terrain data while the footprint stays inserted (§21.19.1); not reproduced since 0.35.4 | inferred (open) | the P5 verify record now carries `obst` (#4); a footprint with the same id and a different point hash, `liveW` 0, names it |
| I-94-510 residual | a remove whose copy answers live's bounds while the clone's insert used other ones (copy refreshed in place in between) keeps leaf entries on an FME the map erase freed | inferred (open; 0 seen in 2 IP runs on 0.36.2) | `RpAuditDiff` counts clone-only entries whose FME no clone map node holds (id or ~id) and prints them on the summary line ("I-94-510 shape", with the covered-remove count so far); the audit still forces the lot |
| I-94-452 stale `g_rpSoftPend` | a soft force on a lot the epoch build left out (`RpIsEx`) or that is no longer live reaches no batch, so its entry stayed until an epoch; later misses there counted "in flight" until 32 failed batches asked for a rebuild (`kRpSoftFreshMax`, line `tries`). Correctness was never at risk (the clone stays stale, the acquire refuses `mat` / `PS_STALE`) | verified (source) | the cut drops such entries (`RpSoftPendPrune`, ring lock held; log "dropped from the pending forces", first 16); selftest `TestSoftPendPrune` |

#### 22.32.3 Interactions with the features merged since 0.35.19 [verified source unless marked]

- **DestroyPark (0.36.19) and P5c's flush path.** One graveyard, one park per destroy: `P5cPark` counts `p5cParked` for every park and `dpParked` only outside a P5c window (`alone`). A parked destroy skips D2 (no wait for the clone run) but still counts `g_nrN[2]`, so a P5 answer whose window saw it is refused as nr skew (taken) or M5 (verify). Flushes run on the owner only, never while `A_RUNNING` (a window implies it), at save / closing / teardown, the START / READY polls and, since 0.36.19, at a destroy entry only while the world closes. No double release and no release inside a window. The P5c gate "parked = released" must read `p5cParked` against `p5cFlushed` plus the graveyard still pending at the end (DestroyPark parks outside windows too).
- **Apex stand-down.** Of the 25 addresses Apex also names, the P5 M2-1 snapshot (P4 sites, door, `0x82C6E0`, `0x765550`, RG / RT / SN / DL sites) shares only the RT save site `0xAAC110` (Apex wraps its caller `0xAB12AF`, not the site: class C1) [verified docs/data/apex-sites.csv]; the late stand-down gives back only `0xAB12AF`. So Apex does not flip Mode=2 off through M2-1; if a future Apex build hooks a P5 site, M2-1 turns Mode=2 off by design and names the site.
- **H2 `[LocoWindow]`.** H2 holds job starts only; a running P5 job and its window are untouched (no `A_RUNNING` change). P5c's hand-over waits (`WaitAsyncDone`) wait for a running job, which H2 never holds; H2's own drops (`WaitJobDone`, sync worker plan) are before sim waits for unstarted jobs. Order note [inferred, cost only]: `P5PreLock` runs before ServeAsync's start loop, so an H2 hold (up to 250 ms) comes after the pre-lock wait and the consumer may start `RpGc` meanwhile; the acquire then waits under the job's hold (`snMatUs`, `mat/timeout`). Not changed here (the H2 lane owns that loop); move `P5PreLock` behind the hold wait if `mat/timeout` shows up with H2 on.
- **FallbackAsync job cap (0.36.20).** Foreign STARTs are kind 0 only (`AsyncStart(handle, 0, NULL, true)`), P5 arms kind 3 only, so no Mode=2 job ever has a deadline (`t_fbDeadline` 0); the clone run calls `g_planOrig` directly (`P4Guarded`), outside `CallPlanBudget`, so no budget applies inside it; a P5c sync plan on the sim (`P5cPlanHere`) gets SyncCapMs as any sim sync plan. M1Retry parks a START before `JobQueue`, so its cut is taken when it queues.
- **RO pieces under the lent lock.** S2, `[AvoidRO]`, `[ObstructedRO]`, `[LotFrontDoorRO]` only try QL shared; the worker takes QL exclusive only in W1-W6 outside clone runs (`QlEnterBody` returns on `t_snapRun`), so it never holds QL in a window. `[SlotEnabledRO]` drops QL before any `Lock_Acquire` (`QlSharedTrip`) and C-A never waits holding QL, so no sim holder of QL waits on the lent lock. Effects to expect in reports: with SteerRO / AvoidRO on, steering reaches the lent lock less often (fewer `p5bSimAcq`); with P5c the sim's own W writes under the lent lock raise `steerSimTreeWrite` / `steerSimCacheWrite` (A_RUNNING on the sim) without touching an RO answer (`t_inRo` is only set inside the RO call).

#### 22.32.4 Selftest flakes (TestP5cIn hand-over, P4 threaded M1)

Both were fixed in the tests in 0.35.11 (§22.14: the P4 M1 = `RfStep`'s unrecorded kinds written into a queued job's window, the hand-over = the tripwire not firing before job 390). This build, 4 parallel lanes of the whole selftest (each run executes both), 5 loops of 50: `TestP5cIn` and the P4 threaded M1 check 0 failures in about 240 runs that reached them (the 0.35.11 fixes hold; nothing in P5c or P4 is racy here). Other failures seen in the same loops, all test bugs, none in P5 code: (a) a copied `selftest-a.exe` fails `crashreport-test.h:90` every run (the signature names the module; harness artefact, loops rerun as `selftest.exe`); (b) FbJobCapMs 4c (`selftest.cpp`, 0.36.20) 4 of 50 under load: 25 ms Sleep steps overshoot, the cap fires past 220 ms (counted late by design) or 300 ms; bounds now < 400 ms (the old clock cannot fire before node 16 = 400 ms) with `fbjcCapLate` matching, and the next case reads the late count relative; (c) `autshadow-test.h` jsonl had a fixed `%TEMP%` name shared by parallel lanes (1 of 50): now per process; (d) the D2 handshake (TestP4, 1 of 50): the writer thread could start more than 50 ms late, then ran after the disarm without waiting; the test now waits for the thread to start; (e) `TestInsFreeInPlace` (1 of 50) and the lazy-keep W6b lot naming (`TestPcLazyKeep`, 1 of 50): replay tests with time-sliced grave frees / hold deadlines [inferred: load timing, not reproduced], the first now prints its counts on failure. Final loop on this build: 49 of 50 (the W6b one).

#### 22.32.5 Checks and build [offline]

`build.cmd` (all targets, `/W4 /WX`, its selftest) ok; selftest loops as §22.32.4; `steerro-test` seed 1 x 3000 ok. **Seed 2 x 3000 crashes in about half the runs on master 0.36.20 too** (master 3 of 7, this build 4 of 9, alone and in parallel; never in seed 1): C0000005 at `0x80ED25` / `0x80ED32` from `0x6669B2` (the game's ApplyRemove leaf erase calling a footprint's bounds slot on a freed clone copy) in the REPLAY K1 block on the game image, a few records after an epoch rebuild ("clone built ... asked by replay.cpp:1995"). It is timing dependent (`RpGraveStep` frees the old clone in time-sliced steps, `g_rpMassFree` without unpinning): the I-94-508 shape again, now with a whole-clone rebuild in between [mechanism inferred, ledger I-94-519]. Not caused by this change (same rate on master); not fixed here. In the game the grave and drain run under `__try` (`rpFaults`), but a freed copy left in the new clone would fault a P5 clone run ("P4 FAULT", Mode=2 off): the live queue stops on that line. `node tools/hook-sites.ts --check` exits 1 on 7 addresses missing from docs/68 that master already had (`0x4E2E30 0x4E30A0 0x76B470 0x82D296 0x83156D 0x8334CC 0xE78610`, none added here); `check-docs-code.ts` ok. asi `game-copy/ts3native.asi.p5bundle`, sha256 `7810b7299166a988fa9dd73bf5fc4aeb9529225c53a64042daac7e008ac3a718`.

#### 22.32.6 Run

`tools/harness/queues/p5-bundle-verify.json`: `bp-p5-mode2-verify` (Mode=2, VerifyEvery=1, no lend), `bp-p5b-verify` (+ ReleaseLock, ReleaseGates, VerifyLend), `bp-p5c-verify` (+ FreeLock), `ip-p5-mode2-verify`; 5 min each, day jobs, correctness only. Every job carries the bundle (FallbackAsync + SyncCapMs + M1Retry + FbJobCapMs, SlotEnabledRO, DeferFootprint, DestroyPark, AvoidRO, UnseenThrottle, LocoWindow Mode 1, OptsInit, HitchAttr, the snap-p5c replay settings). Pass rules per job in the queue notes: 0 verify M1-M3 (M5 allowed), refusals by kind, no crash / trip / Mode=2 off; P5b: windows and steering grants inside them > 0; P5c: + plain grants, parked = released (+ pending), `p5cStale` counted, T-G1 / hand-over 0 / 0.

**Effort (hours, Claude):** audit ~1.0, fixes + tests ~0.7, flake loops + steerro ~0.5 (wall), queue + docs ~0.5: **~2.7 h**. Left: 4 day jobs (~10 min each).

## 23. Measuring the sim-thread record cost live (G1 check 3; 2026-10-24, static note, nothing run)

PLAN "After the release" item 3 (e). G1 check 3 (§11.5) asks for the sim thread's record cost (records x per-record time on the sim) to stay <= 1 ms/s. It was left "needs P1b" and is still not measured. What exists today and what is missing [verified in source, ts3native 0.36.38]:

| what | where | thread | gives |
|---|---|---|---|
| records per kind, records per 1-s bucket, max per second | `snRec[]`, `snRecSec[8]`, `snRecMaxSec` (`routesnap.cpp` `SnRecord`) | all writers | the record *rate* (G1 check 2) |
| P1 record bookkeeping time | `snRecUs` (+0x241C) | **all threads summed** | lock + bucket only, not the copy |
| INS-record footprint copies (and clone builds) | `rpCopyUs` (+0x27B4), `rpFps`, `rpCopyFail`; cycles `g_cyCopy` | **all threads summed** (the writing thread: sim, route worker, loader) | copy time, mixed with build copies |
| rebases | `rpRebaseUs` (+0x2804), `g_cyRebase` | sim | rebase copy time |
| cut | `spCutUs`, `spCutMaxUs`, log `snap cut split` / `snap replay cut split` every 300 s | sim | cut cost by part (records/noq inside the cut, signatures, rebases, audit) |
| stage-1 sum | log `snap cut cost (300 s): wall cut + sim (copies + rebases) ... ; thread CPU ... cyc-ms/s` | sim + whoever copied | an upper bound: `copies` include the worker's |
| audit hashing | `rpAuditUs` (subtracted from the cut) | sim | correctness tool cost (PLAN rule (iii)) |
| whole sim iteration | `sim-budget.json` + `tools/harness/sim-budget-report.ts` (docs/160) | sim | ms/s per bucket; a replay on/off pair gives the total |

**Missing P1b piece:** a sim-thread-only split of the record path. `rpCopyUs` / `g_cyCopy` and `snRecUs` add every thread's records, and the route worker writes W1/W2 too (its own job's footprint work, P5c recorded writes), so the "sim (copies + rebases)" number in `snap cut cost` is an upper bound. The writer-side push itself (`RpPush` ring spin, `RpAlloc` of the payload, `RpRemLiveTake` for REM bounds) is not timed apart from the copy. To build it: per-record time on the sim only (`RgIsSim(tid)`, as the P1 leaf hook already asks) for `SnRecord` + `RpFpCopy` + `RpPush` / `RpRemLiveTake`, as a microsecond sum, a count and a cycle sum (the cycle sum because the machine is noisy). That needs a counter slot reserved in docs/registry.md and a counters version bump with the `k.version ==` asserts (about 30-45 min, one selftest).

**How to read it from a run with no new code (approximation):** one cost pair, same save / seed / build, `[RouteSnap] Lots=replay` vs `Lots=none` (Mode=0, so no P4 or P5 work in either arm), ABBA, `sim-budget.json`. Δ sim ms/s (on - off) = cut + records + rebases + audit on the sim. Take off `snap cut split`'s cut and rebase parts and `rpAuditUs`; what is left is the record path on the sim plus noise. Cross-check with `snap cut cost`'s cycle line (`sim` cyc-ms/s minus rebases = the copies' upper bound) and `rpCopyUs / (rpFps + rpCopyFail)` (mean per copy, all threads). If the upper bound is already <= 1 ms/s, G1 check 3 passes without the split. Turn audits off (`ReplayAuditEvery=0`) for the cost arms (PLAN rule (iii)).

## 24. P6 widening: own Route.Plan answers and Mode=2 cut sharing (0.36.41, counters v112; built, not run)

§22.30.4 steps 3 (b) and 4. Off by default; nothing changes unless `[RouteSnap] TakeKinds` has bit 1 or `ShareCuts=1`. Gain model: docs/158 §3-§4 (own START Route.Plan jobs are 86-100% of the release hold; the widening pays only if Plan jobs reach dT <= 0). Prerequisites unchanged: G0 (IP clone-run fault, fixed 0.36.2, §22.31) and G1 (Route.Plan shadow compares on both worlds) must pass before any P6 run is read for gain. Sources: our source; no game run.

### 24.1 The take path [verified source + selftest]

| step | before (P5, Kinds=8) | P6 |
|---|---|---|
| `P5OnStart` (sim, START) | arms kind 3 only | arms kind 0 and/or 3 by `TakeKinds & Kinds`: bit 8 = ReplanFromPosition (INI), bit 1 = Route.Plan (runtime switch `p6Plan`, `--ab routesnapplan`). A FallbackAsync foreign Route.Plan START (`j->fb`) is never armed: it keeps its `FbJobCapMs` path, so §22.32.3's "no Mode=2 job has a deadline" still holds |
| START cut | `PcCutFn`: a Mode=2 START with a job queued or running gets no cut (`PS_BUSY`, the job then plans with the game) | with `ShareCuts=1` (`p6Share`, `--ab routesnapshare`) it borrows the newest pending cut (`PcBorrow`), but only if the cut's write count equals `g_spWrites` now (no recorded routing write since it) and the live P has no lot updates pending (`P[0x10E]`, which a fresh cut's `PcPrepare` would apply first); else no cut, counted `p6BorrowMiss[0..2]` |
| the job's write count | `P5cOnStart` stored `g_spWrites` read after the cut | stores `j->p4W` (the cut's own count; for a fresh cut the same value, for a borrowed one the borrowed cut's) |
| `P5Plan`, window, stale test, door proxy, answer move | kind-independent already (the same `Route_PlanLocked` capture the Mode=1 Route.Plan shadow compares used: 10,075 compares, M2 0, M3 0 on 0.35.24 BP, §22.30.4 G1) | unchanged; per-kind counters only. Only the first `Route_PlanLocked` of a job is captured (`t_p4Cap`): an IC that plans again (goal candidates) runs those plans live, as kind 3 did |
| M2-1 site guard | P4 sites, `0x82C6E0`, `0x765550` | + `0x765160` (IC_Route_Plan, the async START detour) when `p6Plan` is on at install |

Why the borrow test keeps an answer correct: a borrowed cut with no recorded write since it and no pending lot update describes the same routing world as a fresh cut at this START would (the replay consumer is held at that cut for every job on it, `pend` counts them). From there the job is a plain Mode=2 job: with P5c, any recorded write after the cut refuses the answer (`P5cStaleEarly` before the acquire, `P5cStale` at the retake); without P5c, writes after the START are accepted as for every P5 job since 0.33.0 (the answer is the START-time world). The lock model shows the write test is what makes P5b-only sharing correct (`mut-p6-share-now`).

### 24.2 Cut sharing and the dT condition

Copy per job. `PcAcquire` copies only what changed since the worker's last acquire: R, the high-cost tiles and the blockedNodeMap are keyed by the P3 image pointer (`PcR`, `PcHighCost`, `PcBnm`), so a second job on the same cut copies none of them and re-applies only the world bytes, P bytes and the lock-key table. Its acquire is also `PcAcquireOwnOnly` (same R image, W' and A* object exist), so since 0.35.26 it runs inside the lent window, not under the job's hold. Sharing therefore cuts two costs at once: the sim's START cut (9-10 ms each under `+0x918`, §22.30.2 item 4) is made only by a START with no job queued or running, and the copy of every job behind it is the small same-cut copy. Measured by `p6ReAcq` / `p6ReAcqUs` (same-cut acquires and their copy time) against `snPcAcquired` / `snPcMatUs` (all). Not built: skipping the lock-key re-apply for a same-cut acquire (only worth it if `p6ReAcqUs / p6ReAcq` stays above ~1 ms).

dT for Route.Plan jobs (docs/158 §3.1: the whole hold change of an eligible job), read from one on-run, kind 0 split `[0]`:

- T_p6 = `p6PlanUs[0] / p6Plans[0]`: the job's `Route_PlanLocked` with P5 (acquire + clone run + retakes + the game's plan when refused);
- g = `p6GameUs[0] / (p6Plans[0] - p6Taken[0])`: the game's plan where it ran (fallbacks and verify jobs; VerifyEvery=10 keeps g defined even at a full take rate);
- dT = T_p6 - g. **Ship condition: dT <= 0 on BP and IP**, with the cut cost `snPcCutUs` <= ~5 ms/s on BP at P6 job rates (§22.30.4 G2). The held part (dT minus the lent window `p5bWinUs` per plan) is what the sim waits through; docs/158 §3 gives the wait change s x (N dT - q L).

Inputs today [measured, §22.30.1]: copy 5.7 ms per acquire (a fresh cut, BP), Plan job ~5 ms, clone run ~7 ms per RFP plan with ~20 door-ask retakes. So a Plan job with a fresh-cut copy can not reach dT <= 0; a same-cut copy plus a high take rate can [inferred]. That is the measurement the first run must make.

### 24.3 Failure modes added (docs/157 §1 style)

| # | Failure mode | Detection point | Recovery | Test before | Test after |
|---|---|---|---|---|---|
| P6-1 | A borrowed cut older than the START's world (a recorded routing write between the borrowed cut and this START) | `PcBorrow` (p4clone.cpp) compares the cut's `w` with `g_spWrites` under `g_pcCutLock` | no borrow, no cut (`p6BorrowMiss[1]`); the job plans with the game | `TestP6` (f2); lock model `mut-p6-share-now` (the test removed: violation) | `p6-share-p5b` / `p6-share-p5c` clean |
| P6-2 | Lot updates queued on the live world after the borrowed cut (a fresh cut applies them in `PcPrepare`) | `PcBorrow` reads `P[0x10E]` (unlocked byte: a stale 1 only misses) | no borrow (`p6BorrowMiss[2]`) | `TestP6` (f2) | same |
| P6-3 | An unrecorded input change between the borrowed cut and the START (non-routing state, a portal or polygon cache refill without a record): the clone answers an older world | none at the take; verify jobs compare | the game's answer only on verify jobs; counted `p6BorrowVerBad` (also `m2VerBad`). Rule: `p6BorrowVerBad` > 0 turns `ShareCuts` off until named. Same class as a fresh cut's queue-time skew, accepted since P5, but the window is up to `kPcPendMs` (1 s) instead of the queue time [inferred] | `TestP6` counts only | correctness run with VerifyEvery=1 |
| P6-4 | The first job on a shared cut wrote clone lots (lazy stop, dirty lots), the second reads them half-written | `PcAcquire`: `dirtied` -> `PS_STALE` (`p4BorrowDirty`), as Mode=1 sharing since 0.35.6 | the game's plan | P4 lane D (Mode=1) | `TestP6` (3 jobs on one cut, all taken: no false refusal) |
| P6-5 | The consumer is held at a shared cut while every borrower runs: replay backlog, `mat/timeout` refusals behind it | `PcHoldPick` drops a pending cut after `kPcPendMs`; `PcHoldEnd` per job (release, refusal, drop, unseen job) | records apply when the last borrower ends; acquires past the deadline refuse `mat` (storm breaker `StormRefusals` applies across kinds) | `TestP6` (`!g_rpHoldAt` after the three releases and after a stale refusal) | `p6-share-rp` (RecsUnlocked) clean |
| P6-6 | A Route.Plan IC that plans more than once, or a list shape kind 3 never had | only the first `Route_PlanLocked` is captured (`t_p4Cap`); `P5Plan` refuses a non-empty out list (`m2FbList`) | later plans of the IC run live; refusal = the game's plan | Mode=1 Route.Plan shadow compares (G1) | verify M2 / M3 0 per kind |
| P6-7 | A FallbackAsync foreign Route.Plan job armed with its `FbJobCapMs` deadline | `P5OnStart` skips `j->fb` | n/a (never armed) | `TestP6` (f1) | same |
| P6-8 | The sim's START cut cost at Route.Plan rates (~20 STARTs/s BP) | `snPcCutUs`, `snPcRefused[0]` | `--ab routesnapshare 0` / `--ab routesnapplan 0`; the `PcCutFn` split log (§22.30.4 3a) is not built: build it only if `snPcCutUs` misses the gate | - | first BP run |

The M2-2 tripwires, the fault switch-off, the storm breaker and the M2-1 site guard cover both kinds unchanged (one session-wide Mode=2).

### 24.4 Counters v112 (docs/registry.md)

At +0x4660 (after master's v111 watchpoint / rebase-hold range 0x4648-0x465F), 55 int32, total 4559 (the phase split of §24.7 at +0x46B0-0x473B): `p6Plan`, `p6Share` (switches), `p6Armed[2]`, `p6Plans[2]`, `p6Taken[2]`, `p6Borrowed[2]` ([0] Route.Plan, [1] ReplanFromPosition), `p6BorrowMiss[3]` (no pending cut / write since / lot updates pending), `p6PlanUs[2]`, `p6GameUs[2]`, `p6BorrowVerBad`, `p6ReAcq`, `p6ReAcqUs`. `p4Borrow` / `p4BorrowMiss` now count Mode=2 borrows too. agent.js `>= 112`; `native-switches.ts` `routesnapplan` (+0x4660), `routesnapshare` (+0x4664).

### 24.5 Checks [offline]

`build.cmd out-p6` (all targets, `/W4 /WX`) and its selftest ok: `TestP6` inside `TestPcMode2`'s clone life: (f1) a Route.Plan START is not armed with `p6Plan` 0, armed and taken with 1; a FallbackAsync foreign START and a `Kinds` without bit 1 are not armed; (f2) `ShareCuts` 0: a START behind a running job gets no cut; 1: a Route.Plan and a ReplanFromPosition START borrow the pending cut (same version, same write count), a recorded write since the cut or `P[0x10E]` set refuses the borrow, three jobs on the one cut are all taken with two same-cut acquires and the hold ends; no pending cut = miss 0; (f3) a write between a borrowed job's borrow and its plan refuses it as stale before the acquire (P5c), the hold ends, the next fresh cut is taken. `node tools/model/p5-lock-model.ts --self-check` ok with `p6-share-p5c`, `p6-share-p5b`, `p6-share-rp` clean and `mut-p6-share-now` (borrow without the write test) violating. `release-features.ts`, `release-check.ts`, `native-switches.ts` self-checks ok; `check-docs-code.ts` ok. Not run: steerro-test (game image), any game run.

### 24.6 Run (not queued)

Feature `routesnapplan` (needs `routesnap`) in `release-features.ts` / `feature-repros.json`, forced repro `route-queuefull-replan-loop` (30+ own Go Here STARTs per firing, back to back: arms and borrows). After G0 / G1:

1. Correctness, BP then IP, 5-10 min, the routesnap stack + `TakeKinds=9 ShareCuts=1 VerifyEvery=2 VerifyLend=1` (not 1: VerifyEvery=1 verifies every job and takes none, §24.8): pass = `p6Armed_0`, `p6Taken_0`, `p6Borrowed_0` > 0; `m2VerBad` 0, `p6BorrowVerBad` 0, `m2Off` 0, `m2Trips` <= 2; no "P4 FAULT" / "fault applying record"; `p6BorrowMiss` split logged.
2. Cost read on the same run (VerifyEvery back to 10 for the numbers): `snPcCutUs` <= ~5 ms/s (BP), `p6ReAcqUs / p6ReAcq` vs `snPcMatUs / snPcAcquired`, dT (§24.2) for kind 0. dT > 0 = stop: the widening does not pay (docs/158 §4).
3. Only then the A/B (`--ab routesnapplan` with `routesnapshare` on both arms, or `native_set` both), clean night, hitch metrics.

**Effort (Claude, wall clock):** reading ~0.5 h, code + counters ~0.7 h, selftest + model ~0.6 h, release wiring + docs ~0.5 h: **~2.3 h**. Left: the 2 correctness jobs (~10 min each), the A/B on a clean night.

### 24.7 Per-job phase split of Route.Plan jobs (0.36.41, counters v112 part 2; count / log only)

So that a dT > 0 result names the phase that lost. Every armed Route.Plan job (Mode=2, `p6Plan` on) gets one record on the worker from `P4LiveBegin` to `P4LiveEnd` (p5.cpp `P6JobBegin` / `P6JobEnd`), summed into slot 0 (the clone answer was taken) or slot 1 (the game's plan answered: fallback, stale refusal, verify). No behaviour change: timestamps and counts only.

| counter (`p6j*[2]`) | what | in the sum |
|---|---|---|
| `TotUs` | START (sim, `P5OnStart`) to the job's end | = the sum |
| `QueueUs` | START to worker pickup (`P5PreLock` entry) | yes |
| `StartUs` | pickup to the IC call: H2 hold, the `+0x918` acquire, back-offs (less `P5PreLock`'s wait) | yes |
| `RpWaitUs` | waits for the replay consumer / `g_rpUse`: `P5PreLock` + the acquire minus its copy | yes |
| `CopyUs` | the acquire's copy (`g_pcLastCopyUs`) | yes |
| `CloneUs` | the clone run (`c.jobUs`: search + its door asks) | yes |
| `GameUs` | the game's plan inside `P5Plan` | yes |
| `OtherUs` | the rest: the IC outside `Route_PlanLocked`, other planner calls of the IC, retakes, bookkeeping | remainder |
| `CutAgeUs` | the cut's age at `P5Plan` entry (borrowed cuts are older) | no |
| `DoorN` / `DoorUs` | door asks of the clone run (`P4DoorEnter`) + host calls of the job's game plans (`Proxy`), counted once | no (inside clone / game / other) |
| `LazyN` / `LazyUs` | `LotGraph_Build` entries and self time in the job (the `[RouteJobPhases]` row `RJP_LOTGRAPH`; 0 when that probe is off) | no |
| `Plans` | `Route_PlanLocked` entries (planner calls per job) | no |

`p6jOut[4]`: taken, stale-refused (P5c, before the acquire or at the retake), verify M2 / M3, other fallback (any other refusal, or an IC that never reached `Route_PlanLocked`). Borrow misses stay in `p6BorrowMiss`. `[RouteSnap] P6LogMs` (default 20, 0 = off): one line per job at least that slow, 20 a minute at most (as `JobLongNote`): `P6 job N us (outcome): queue, start, rpwait, copy, clone, game, other; cut age; door asks us; lazy builds us; plans`.

Not split: the W6 polygon-cache fills (no per-call timer exists; they fall in clone / game / other), and the `+0x918` acquire apart from the H2 hold (both in `StartUs`).

**Read-out: which phase to fix when it dominates dT** (per job = counter / `p6jN`, slot 0 against slot 1 and against the off arm's plain Route.Plan job):

| dominant phase | fix |
|---|---|
| `CopyUs` | skip unchanged lots and the lock-key re-apply on a same-cut acquire (§24.2) |
| `DoorUs` (clone side) | door answers without the round trip: DoorMemo / the within-job answer memo (docs/159 H2, docs/105 native answers) |
| `RpWaitUs` | the consumer behind the cut: RecsUnlocked / LotsUnlocked (docs/182), fewer forced rebases |
| `QueueUs` or `StartUs` | not P6's: job queue depth and H2 holds (the plain arm has the same) |
| `CutAgeUs` large with `p6jOut[1]` high | stale refusals from sharing: share less (shorter borrow window than `kPcPendMs`, or `ShareCuts=0`) |
| `snPcCutUs` (the sim's cut, outside the job) | the `PcCutFn` timing split (§22.30.4 3a), then the part it names |
| `LazyUs` | warm the clone at the cut (first use of the lot graphs before the run, as `Prebuild` does for live) |
| `CloneUs` > the game's plan with few door asks | the clone search itself is slower (cache misses on the copy): compare `Plans` per job; not fixable by P6 wiring |

Check [offline]: selftest `TestP6` runs one taken Route.Plan job with `P6LogMs` forced to 1 us: one slot-0 record, outcome taken, queue + start + rpWait + copy + clone + game + other = total exactly, other >= -50 us, planner entries >= 1, clone time > 0, one log line.

### 24.8 G1 BP on 0.36.43: the one M2 is the recurring in-room pair of plan 2337, not staleness (static triage, no code change)

Inputs: `bp-p6-g1-compares` (queue `night-1024-p6.json`, asi `game-copy/ts3native.asi.p6f` 0.36.43, Mode=1, Kinds=1, ShadowEvery=1, LazyKeep=1, ReplaySigMs=250, LotsUnlocked=1, seed 12345): shadow jsonl (10,299 records: M0 10,176, M2 1, M4 107, M5 15), its ts3native log and `-native.json`; every other `*-shadow.jsonl` in `probe-out/queue` (612 files) searched for the same request; our source (`p4.cpp`, `replay.cpp`, `shadow-compare-report.ts`). No game run. Ledger docs/51 §332.

#### 24.8.1 What the record says [measured]

Plan 5849, `Plan`, search G, epoch 2, ver 39947, start (1250.48047, 69.6178, 1731.79663), goal (1250.58398, 69.6178, 1733.54614), tie set [0, 1], both answers goal index 1, one subpath each (`0xC6600B67`, object 0: in-room, no portal, no door), `stale` false, `nr` 0, `m2` 0. Game 19 nodes, length 2.45990; copy 17 nodes, length 2.59120. The M2 is real, not a report artifact: path 0 is the whole route, `len` equals both the sum of the node `+0x20` fields and the xz polyline length on each side, the end points agree within the report's tolerance, and the class comes from cost (5.3% apart) and node count, not from a field mix-up [verified: recomputed from the record].

`liveW` 10 counts recorded writes from the **start of the live plan** to the obstacle read after the shadow (`g_p4ObW = g_spWrites - c.wPlan`, p4.cpp). The live plan holds `+0x918` from `wPlan` on, so these writes cannot have changed what it read; they only make the live obstacle set newer than the plan. The cut-to-plan window is `stale` (`c.stale = c.wPlan != c.w0`): false, so no recorded routing write landed between the cut and the live plan [verified source].

#### 24.8.2 The same request in every run that has it [measured]

| run | plan | class | `stale` / `nr` | game | copy |
|---|---|---|---|---|---|
| `snap-p4-optsinit` 2026-10-19 0731 (0.35.x) | 2337 | M2 | false / 0 | 2.4599, 19 nodes | 2.5912, 17 nodes |
| `snap-p4-03524` 2026-10-20 0643 | 9073 | M0 | true / 0 | 2.4599, 19 | 2.4599, 19 |
| `snap-p4-long` 2026-10-20 0102 | 9478 | M0 | false / 0 | 2.5912, 17 | 2.5912, 17 |
| `night-1024-p6` G1 2026-10-24 1445 (0.36.43) | 5849 | M2 | false / 0 | 2.4599, 19 | 2.5912, 17 |

So this request has exactly two answers, A = 2.4599 / 19 nodes and B = 2.5912 / 17 nodes, bit-identical across runs five days and many builds apart, and **both are the game's own answers** in some run (0643 live A, 0102 live B). Both M2s are live A against copy B, with the same first nodes (game (1250.210, 1731.831), copy (1250.191, 1731.743)) and the shared vertex (1249.797, 1732.359) of §21.19.2. B is the route around a larger or extra obstacle near the start and the goal (I-94-392).

#### 24.8.3 Verdicts on the three candidates

- **(a) Snapshot staleness: rejected** [measured + verified source]. `stale` false (no recorded write between cut and plan), `nr` 0 (no non-routing writer family changed inside the window the plan read), `liveW` is after the plan (§24.8.1). Time skew from moving Sims would not give the same two float-exact answers in two runs. The `ReplaySigMs` 250 window (§22.26.4, hook-less lot changes reach the clone up to 250 ms late without marking `stale`) is not it either: the 0731 M2 ran before `ReplaySigMs` existed (0.35.23), and the G1 run's second 300-s window, where record 4,827 of 10,299 falls (the first window has 4,199 cuts), logged "lots rebased late by signature 0". The design accepts stale answers only as M5 (`stale` or `nr` set); this record is neither, so G1 counts it.
- **(c) Compare-tool artifact: rejected for the M2, confirmed for the obstacle block** [measured]. The class is right (§24.8.1). But the `obst` block's "clone 0, live 0" says nothing: all 17 `obst` blocks ever written by live runs (8 shadow files, 2026-10-19 to 10-24, including 9- to 16-subpath routes across furnished lots) have 0 footprints on both sides, `cloneMore` 0, while the same walk found 48 in `TestP4Obst`'s fake world. The walk sees nothing in the game. Cause not verified: the walk's world-xz box against polygon points held in another frame (lot-local, as the in-room search's points are, docs/98 §2) is the likely one [inferred, I-94-521]. The §21.19 diagnostic has never worked live; I-94-391 and I-94-392 stayed open because of it.
- **(b) Clone defect: the remaining class** [inferred from the above]. A persistent clone/live difference in some input of this in-room search near (1250.2, 1731.8) and (1250.2, 1733.1) that no recorded write and no lot audit sees. Candidates, in order:
  1. **Lock-key set pointer `fp+0x20` (docs/156 U1).** A footprint with a set can be passable for the routing Sim (`0x807090` allow/deny lists, docs/98 §5.1); a clone copy that kept NULL blocks it, giving the longer B on the copy side, the observed direction. 0.36.35's F1 cover hooks the IC path at `0x82B3A1` on the sim thread only; the other writer, slot `+0xA8` `0x80C8C0` from the lot rebuild path (I-156-6), is not covered, and `PcKeysApply` skips NULL sets. In this run the lock-key IC slot 1 ran 197 times during play with 0 forced rebases and 0 no-lot notes (`snIc_1` 672 -> 869, `rpLockKeyForce` 672 -> 672), so either every in-play call kept the set or the change came another way [measured counts; reading inferred].
  2. **Q-leaf entries the clone lacks.** The run logged 9 lot audit mismatches on 5 lots (`rpMis` 9), all "only live" (lot `0x6C11003475C24E60` Q 1: 603 child entries `0xFEBF90` of key `0xFFFFFFFF00000000`, never equal, three forced rebases did not clear it; lot `0x6C1100342B1C14A0` Q 1: 30, incl. object footprints `0x1401605`, `0x6911605`). Fewer obstacles in the clone would make the copy shorter, not longer, so as blockers they fit the wrong direction; as cell subdivision they could change an in-room quadtree path either way (docs/98 §3.1-§3.2, §5.2) [inferred]. Which lot holds the route is not in the record.
  3. **Polygon cache refill (I-94-391):** docs/156 §1 found no static caller of `0x80E0B0` on an inserted footprint, so last [verified there].

Not decided: the existing data names no footprint, flag or cell. **G1 BP: not passed** (M1 + M2 + M3 = 1). The M2 is the known open pair (I-94-381 / I-94-392), not a P6 regression: the same pair predates P5/P6 by five days.

#### 24.8.4 What the next G1 run needs to decide it (design; built in 0.36.50, §24.8.5)

`[RouteSnap] M2LotDump=1` (log-only, off by default), plus `M2Box=x0,z0,x1,z1` in the style of `DoorBox` (§22.27.2) so matched compares of the same request are dumped too (for this one `1250.0,1731.3,1251.0,1734.0`; the request came in 4 of the searched runs, 2 of them M2, so one BP run on seed 12345 is ~50% to show it):

1. **Fix or prove the obstacle frame first.** In `P4ObWalk`, also log, once per dump, the total footprints walked and the bounds of the 4 nearest by centre (no box filter). Lot-local bounds there confirm I-94-521; then transform the box with the start lot's world-to-lot transform (lot graph `+0xA0`, the one `0x62ECD0` inverts) before the filter.
2. **Per-entry dump of the start lot's Q** (clone and live, live under one `+0x918` try as now): for every leaf entry whose cell touches the box, FME, footprint id, class, `+0x34`, FME `+0x10`, entry masks, `fp+0x20` (NULL or the set pointer and its key count), the point hash of each valid level, and the leaf cell rectangle. A diff line per entry that differs. This names U1 (pointer NULL vs set), a missing entry (Q-leaf), or a cell split difference in one run.
3. The record keeps v3; a `"lotdump"` key after `"obst"`. Counters: none (log-only), so no registry slot.

Effort (Claude, wall clock): code ~1-1.5 h (the walk exists twice already: `P4ObWalk` and the audit diff in replay.cpp), selftest on replay-fake.h ~0.5 h, docs ~15 min: **~2-2.5 h**, then one BP job (~25 min, the G1 settings plus the two switches). If the dump shows U1: extend F1 to `0x80C8C0`'s write and make `PcKeysApply` apply NULL-to-set (docs/156 F1 second half), then G1 again on BP and IP.

#### 24.8.5 Built: `M2LotDump`, `M2Box`, the obstacle frame fix and `fp+0x20` per footprint (0.36.50, counters v121, offline, not run)

Branch `worktree-agent-a131b4dc80c22a225` (master 0.36.49 merged: P6, T6, IdleCheckRO, MovedWaits, CrashForensics), built as `native/ts3native/out-g1dump` for `game-copy/ts3native.asi.g1dump`. Log-only: nothing hooked, no lock order change (the new live reads take `+0x918` with the same single try, no wait, as `obst` and the door dump do). Ledger docs/51 §334.

- **Obstacle frame (step 1, I-94-521).** `P4ObWalk` now lists a footprint when its polygon points reach the world box (`"w"`) **or** the same box taken into the frame of the lot that holds the box centre (`"l"`). `P4LotAt` picks the lot whose level-0 quadtree bounds hold the point deepest (world-to-lot rows `g+0xA0`, translation row `g+0xD0`, as `0x62ED40`); `P4BoxToLot` maps the 4 corners. The walk finds the obstacles whichever frame the polygon cache uses, and each entry says which one listed it. Added to `obst` (appended, nothing replaced): per entry the frame and the lock-key set (below); `walkC` / `walkL` = footprints walked, the lot, its box, and the 4 nearest footprints by centre with no box filter. One `P4 obst plan N:` log line per capture (walked, frames) plus up to 4 nearest per side (first 16 captures). Counters `ldObW` / `ldObL` count listed entries by frame on every capture (`ShadowObst` is on by default). Read: `ldObL > 0` with `ldObW = 0` confirms lot-local polygon caches; `walked = 0` would be a map-walk bug instead.
- **`fp+0x20` per footprint (I-94-522).** `P4KeyOf`: set pointer, its origin (our copy's 16-byte header names the live set it stood for at the cut, `kPcKeyMagic`), key counts of both id lists (`+0x08`, `+0x1C`) and a hash of the ids. In `obst` and in every lot-dump entry, clone and live.
- **`[RouteSnap] M2LotDump=1`** (`p4lotdump.h`, default 0, `M2LotDumpMax` 16): on an M2/M3 (P4 shadow and P5 verify), the start lot (by the start point) and each of its Qs (`g+0x74`, up to 8) walked from the root (bounds `Q+4..+0x10`, root side `+0x38`, children `+0xC + 4k`, dx = k & 1, dz = k >> 1) into the cells that touch the route box (both answers' nodes + 1 m, in the lot's frame). Per leaf entry: FME, footprint id, class, `+0x34`, FME `+0x10`, entry masks `+4` / `+8`, the lock-key set, the point hash of each valid level and the leaf cell rectangle; clone first, then live under one `+0x918` try. Entries pair by (Q, id, class, FME `+0x10`, cell). Diff bits: 1 lock keys (NULL vs set, counts, ids), 2 key origin (the clone's copy stands for another live set than live holds now: U1 by a writer F1 does not cover), 4 masks, 8 points, 16 `+0x34`; unpaired = only live / only clone (Q-leaf candidate; when both sides list the footprint in other cells, a cell split). Record key `"lotdump"` after `"obst"` (v3 kept); log `P4 lot dump plan N (m2|box): ...` plus one line per differing entry (first 12). `shadow-compare-report.ts` prints the lot-dump diff and the key / frame on `obst` lines.
- **`M2Box=x0,z0,x1,z1`**: also dumps compares (matched or not) whose start or goal (x, z) is in the box, as `DoorBox` does. For plan 5849: `1250.0,1731.3,1251.0,1734.0`.
- Counters v121 (`ld*`, 16 int32 at `0x4B3C`, 6 spare): `ldDumps`, `ldBox`, `ldBusy`, `ldNoLot`, `ldEnts`, `ldDiff`, `ldKeyDiff`, `ldKeyOrigin`, `ldObW`, `ldObL`.
- **Check [offline]:** selftest `TestP4LotDump` builds one lot at world (1200, 1700) whose footprint polygons are lot-local near world (1250.2, 1731.8), as the request. The world box misses the points (what 0.35.4 compared: the block stayed empty); the lot box lists the footprint as `"l"`, walked 2, nearest first; live set vs clone NULL in `obst`. The lot dump finds the entry in cell [30, 62]² on both sides with one diff, bit 1; a clone copy standing for an older live set with the same ids gives bit 2 only; a clone leaf without the entry gives "only live"; box mode dumps a matched compare in the box and not one outside; the cap holds; a broken lot table is a `fault` state. `shadow-compare-report.ts --self-check` covers the new fields.
- **Not verified:** the world-to-lot rows' rotation terms. Only translation is exercised (K8 and this selftest use axis-aligned lots); a rotated lot would give a wrong lot box, while the world box is still checked [inferred from `0x62ED40`'s use, docs/98 §10.2].
- **Queue:** `tools/harness/queues/night-1024-g1dump.json`, job `bp-g1-m2dump` (bp-p6-g1-compares settings + `M2LotDump=1`, `M2LotDumpMax=64`, `M2Box` above). Pass: no crash or fault, dump armed. Read: the `P4 lot dump` / `P4 obst` lines. ~50% to meet the request on seed 12345 (§24.8.4).

### 24.9 Night 2026-10-24: both verify jobs took nothing by construction (static triage of the run data)

`bp-p6-verify` and `ip-p6-verify` (queue `night-1024-p6.json`, asi `ts3native.asi.p6f` = 0.36.43) FAILed `p6Taken_0=0`. Cause [verified, source + counters]: the queue set `VerifyEvery=1` as §24.6 step 1 said, so `P5OnStart` gave every armed START `j->p4 = 3` (`++g_p5N % 1 == 0`), and `P5Plan` takes an answer only when `!verify`. The ini was right (log: `Kinds=0x9`, "Route.Plan (own) and ReplanFromPosition jobs take the clone answer; ShareCuts=1; VerifyEvery=1"); P5 armed (`m2Off` 0, M2-1 91 sites, provider registered); the repro's STARTs were own and armed.

| counter (after) | BP | IP |
|---|---|---|
| `p6Armed_0` / `p6Armed_1` | 4,059 / 355 | 2,017 / 424 |
| `p6Plans_0` / `p6Plans_1` | 3,820 / 351 | 1,894 / 310 |
| `m2Plans` / `m2Verify` | 4,171 / 4,171 | 2,204 / 2,203 |
| `m2VerM` 0 / 4 / 5, `m2VerBad` | 3,175 / 982 / 14, 0 | 1,844 / 346 / 13, 0 |
| `p6Borrowed_0`, `p6BorrowVerBad` | 679, 0 | 254, 0 |
| `p6BorrowMiss` 0 / 1 / 2 | 74 / 967 / 1 | 39 / 363 / 0 |
| `m2Fb` NOVER (1), `m2Trips` | 979, 0 | 344, 0 |
| `p6jOut` taken / game's plan | 0 / 4,018 | 0 / 1,991 |

So the verify half of step 1 passed on both worlds (6,374 compares, M1-M3 0, borrowed cuts included); only the take half was never exercised. Fix: queue `night-1024-p6-fix.json` (`bp-p6-verify2`, `ip-p6-verify2`), same asi, ini, repro and pass rule with `VerifyEvery=2` (odd armed STARTs take, even ones verify). No native change. Ledger docs/51 §333.

### 24.10 G1 dump run (`night-1024-g1dump`, 0.36.50): every lot dump says "no lot" (run data, static check, logging round 2 built)

Run `night-1024-g1dump` / job `bp-g1-m2dump` (asi `ts3native.asi.g1dump` = 0.36.50, seed 12345, §24.8.5 settings) PASS: no crash, no `P4 FAULT` / `fault applying record`, dump armed. Log `night-1024-g1dump-2026-10-24-bp-g1-m2dump-1746-ts3native.log` and its shadow jsonl.

- **Lot dumps [measured]:** 37 `P4 lot dump plan` lines, all `lot 0x0000000000000000 ... nolot` on both clone and live, including the `M2Box` dumps of in-room starts at (1250.48, 1731.80) that are certainly on a lot. So `P4LotAt` returned no lot for every point; the lot dump and the `"l"` frame of the obstacle walk (§24.8.5) have not run on real data yet, and I-94-524 to I-94-526 stay open.
- **The recurring in-room pair [measured]:** the request of plan 2337 / 5849 (§24.8.2) came up and matched (M0) this run.
- **The one M2 [measured]:** another request, plan 12979, open ground: start (294.7, 1249.5), goal (311.2, 1267.2), copy cost 32.91 vs game 31.15. Its `P4 obst` line: clone walked 81,909 footprints, live busy (the one `+0x918` try failed), lot 0 (no lot), nothing listed in the box; the nearest clone footprints have bounds in world coordinates (68.5 m and 94.3 m away). So at least these polygon caches are world-frame [measured on 2 entries], which weakens the I-94-521 cause (lot-local caches) for open-ground routes; the in-room case is still unread.
- **Replay audit [measured]:** one MISMATCH, lot `0x6C11003475223B90` Q1 live 12,575 vs clone 12,245 entries (clone short by 330, 725 records since the last equal ring), the same class as the `unknown` P6 audit mismatches (clone has fewer entries than live, diff list empty; PLAN.md, `night-1024-p6-fix`).
- **Static check [verified, Ghidra]:** the game's lot lookup (`0x62ED40`, world-to-lot rows, and the lot-table walk at `0x62EAB0`) matches `P4LotAt`'s walk: lot table from the routing world's lot set, lot graph at node `+0x10`, rows `g+0xA0` / `g+0xC0` / `g+0xD0`. So the table layout is not the obvious fault. Open suspects: (a) the Q bounds `q+4..+0x10` are world-frame, not lot-frame as docs/98 §15.7 says, so the lot-frame point is tested against world bounds and never fits; (b) the lot table (or every lot's Q vector `g+0x74`/`+0x78`) is empty on these worlds when the dump runs.
- **Logging round 2 built (0.36.51, log only, no counter change):** `P4LotAt` records why it found no lot (`g_p4LaWhy`): status (1 no lot table, 2 no buckets, 3 no lot holds the point), lots walked, lots with a Q, the nearest lot by the lot-frame test with its signed inside distance, the lot-frame point, its Q bounds and root side `+0x38`, and how many lots would hold the point if the Q bounds were world coordinates. `p4lotdump.h` keeps it per side and logs `P4 lot lookup plan N clone|live: no lot (why S): ...`. Built as `native/ts3native/out-g1dump2` (selftest PASS) for `game-copy/ts3native.asi.g1dump2`.
- **Next:** queue `tools/harness/queues/night-1025-g1dump2.json` (job `bp-g1-m2dump2`, same settings as `bp-g1-m2dump`), chained after `night-1025-jobyield`. Read the `P4 lot lookup` lines: why 1/2 = table pointer wrong for this world state; why 3 with world hits > 0 = suspect (a), fix `P4LotAt` to test world-frame bounds (and the lot dump's cell walk with it); why 3 with lots walked > 0, world hits 0 and lot-frame point far outside = another frame or wrong rows. Ledger docs/51 §335.
- **Round 2 result (`night-1025-g1dump2`, 0.36.51, PASS in 15.7 min, no crash or fault) [measured]:** all 32 lot dumps still `nolot`; all 57 `P4 lot lookup` lines (32 clone, 25 live) say why 3 with lots walked 82, lots with a Q 26, world-frame hits 0. The Q bounds read `[-2, -2, 42, 42]`, root side 64: lot-frame, as docs/98 §15.7 says, so suspect (a) is refuted (I-94-527). For the in-room start (1250.480, 1731.797) the nearest lot with a Q is always `0xF590003344965800`, and the start lands 58.7 m outside it (lot-frame point (-60.742, -11.342)). New suspect: the lot that holds the start is one of the 56 whose Q vector `g+0x74`/`+0x78` reads empty (Q kept elsewhere, built lazily, another node layout, or another table). 20 replay-audit MISMATCH lines of the same clone-short class, e.g. lot `0xF5900033BA9E8C60` Q1 live 7,441 / clone 7,387 and lot `0xF5900033449658C0` Q1 live 5,817 / clone 5,559, both "last equal ring none"; the logs do not say whether those lots are among the 26 with a Q (round 3 logs it).

### 24.11 Does a P6-taken job still hold `+0x918`? Parts only, and its `A_RUNNING` span stays (static + `night-1024-p6-fix` run data)

Question: P6's gain path needs taken jobs to stop holding the live routing lock `world+0x918`. Each live async job holds it for its whole search, and covering single takers read-only only moved the wait (IdleCheckRO's skips moved to `0x755990`, T6 net ~0, docs/178 §8-§9). Sources: `ts3native.cpp` (ServeAsync), `p5.cpp` (P5PreLock, P5Plan), `p5b.cpp`, `p5c.cpp`, `p4clone.cpp` (`PcAcquireOwnOnly`), `p4.cpp` (P4DoorEnter). Run data: counters of `night-1024-p6-fix` (`bp-p6-verify2`, `ip-p6-verify2`; 0.36.43; `TakeKinds=9 ShareCuts=1 VerifyEvery=2 VerifyLend=1`; ReleaseLock, ReleaseGates and FreeLock on). The no-take arm is `night-1024-p6` (`bp-p6-verify`, `ip-p6-verify`): same asi, ini and repro, but `VerifyEvery=1`, so every armed job ran the clone in the lent window and then the game's plan. No run exists with P6 off and the routesnap stack on for `route-queuefull-replan-loop`: the `route-hitch-loops` and `repro-check-route` runs use other asis and settings.

#### 24.11.1 Lock timeline of a taken job [verified source]

| # | where (file:line) | thread | `+0x918` | `g_async.state` | what |
|---|---|---|---|---|---|
| 1 | `ts3native.cpp:2749` P5PreLock | worker | not held | idle | waits (bounded by `kPcWaitMs`) for the replay consumer to reach the job's cut |
| 2 | `ts3native.cpp:2757` `LockAcquireHook(j->lock)` | worker | **acquired**: the job hold, one level (`p5bRecMax` 1 in both runs) | `A_RUNNING` from `:2761` | back-off loop: on `g_rgOffSimOpen` or H2 it releases and retries (`:2769`) |
| 3 | `ts3native.cpp:2809` CallIc: the Route.Plan IC body before and after `Route_PlanLocked` | worker | held | `A_RUNNING` | live IC code (part of `p6jOtherUs`) |
| 4 | `p5.cpp:270-271` early lend, only if `PcAcquireOwnOnly` (`p4clone.cpp:799`: same R image, W' and A* already made, so the acquire calls no game code) | worker | **released** (`p5b.cpp:162`: every recursion level, `g_rgRelOrig`) | `A_RUNNING` | the acquire's consumer wait and copy (`p5.cpp:277`) run lent |
| 5 | `p5.cpp:293-294` lend (if step 4 did not), then P4RunClone | worker | lent | `A_RUNNING` | the clone search |
| 6 | `p4.cpp:442` / `:458` P5bAsk (`p5b.cpp:214` retake, `:216` reopen) | worker | **retaken** for each door ask, lent again after it | `A_RUNNING` | the event-59 door ask runs on the sim (host call `0xD75FA0`) under the job's hold, as in A10 |
| 7 | `p5.cpp:295` P5cTake (`p5b.cpp:169` retake loop) | worker | **retaken** | `A_RUNNING` | before the answer is moved or any game plan runs |
| 8 | `p5.cpp:300-313` stale test, then the answer move (taken) or `PlanLockedBody` at `:335` (refused or verify) | worker | held | `A_RUNNING` | a refused or verify job runs the game's whole plan here, under the hold |
| 9 | `ts3native.cpp:2811-2832` LendBackstop, P4LiveEnd, `LockReleaseHook` | worker | **released** | `A_IDLE` after | job end |

**Sim side while the lock is lent** [verified source: `p5b.cpp` header, `p5c.cpp:1-24`]. These get the lent lock:
- steering frames (`0x82EDB0` / `0x82F0B0`);
- the read-only gate leaves (with ReleaseGates: gate-12 F-B / F-C, gate-0 hits);
- with FreeLock, every plain sim acquire outside a gate wait and outside a job callback. That includes the IC-level `0x82EDB0` call at `0x75598B` (key `0x755990`).

Destroys park a reference and run. These still wait **for the whole job**, because they wait on `A_RUNNING`, not on the lock:
- gate waits at sites 1-11 (lot planner, Q, goal step: gate 10 `0x760BFF`), the coarse gates 13-14 and gate-0 misses;
- the gate-12 writer families (F-A, F-D, F-E, F-F, and F-G placement `0x631F40`, counted in `p5bFgHeldOut`);
- saves, BuildRoutingData, closing, D drains, collects, and the job waits of sync plans (RtWaitJob / WaitAsyncDone).

The run counts these as `p5bHeldOut` (BP 3,518, IP 5,042 in verify2).

**So (a):** a taken job holds `+0x918` for **parts** of its life:
- the IC body before and after the planner, and the bookkeeping;
- every door ask (retake, ask, reopen);
- the final retake;
- the acquire, but only when it is not own-only.

The search and, usually, the copy run lent. But the job stays `A_RUNNING` from step 2 to step 9, and every waiter in the list above also waits through the lent parts.

#### 24.11.2 Measured hold per job [measured counters; attribution inferred]

Per-job means from `p6j*`, in ms. Slot 0 = taken. Slot 1 = the game's plan answered (verify, stale refusal, fallback).

| | BP taken (311) | BP game's plan (4,113) | IP taken (308) | IP game's plan (1,783) |
|---|---|---|---|---|
| total (START to end) | 17.96 | 29.09 | 13.70 | 38.92 |
| queue | 3.02 | 12.00 | 2.51 | 15.27 |
| start (H2, the `+0x918` acquire) | 0.63 | 0.17 | 0.29 | 0.69 |
| rpwait (P5PreLock + acquire wait) | 5.27 | 3.96 | 1.88 | 2.03 |
| copy | 5.84 | 3.86 | 3.83 | 3.00 |
| clone run (its door asks) | 2.07 (0.78, 6.7 asks) | 2.82 | 3.57 (0.83, 8.6 asks) | 6.93 |
| game's plan | 0 | 4.24 | 0 | 7.59 |
| other (IC outside the planner, retakes, bookkeeping) | 1.12 | 2.04 | 1.61 | 3.42 |

- **The copy is mostly lent [inferred from sums].** On BP the lent time `p5bWinUs` is 26.49 s. Take away the clone time without door asks (6.49 s) and 20.0 s remain for lent acquires, against 17.7 s of copy plus the acquire waits. IP: 22.84 - 10.86 = 12.0 s, against 6.5 s of copy and 4.2 s of waits. So nearly all acquires were own-only. Caveat: `p6jDoorUs` also counts the host calls of game plans, which makes this an upper bound on the copy's lent share. `PcAcquireOwnOnly` is false after any R image change, because a fresh R copy needs a game call; the copy is then held.
- **Held part of a taken job:** other + door asks = **~1.9 ms BP, ~2.4 ms IP**. Add the copy (5.8 / 3.8 ms) when the acquire is not own-only.
- **Held part of the same job without P5** (the game's plan inside the IC): g + other = 4.49 + 1.12 = **~5.6 ms BP**, 8.10 + 1.61 = **~9.7 ms IP**, with g = `p6GameUs[0] / (p6Plans[0] - p6Taken[0])`.
- **`A_RUNNING` span of a taken job** (acquire to release, without the queue and P5PreLock): ~9-14 ms BP (copy + acquire waits + clone + other), ~9-11 ms IP. A plain job's span equals its hold, ~5.6 / ~9.7 ms. On BP, the taken job's span is **longer** than the plain job's.
- **Take rate on this repro [measured].** BP: of ~2,212 non-verify Route.Plan jobs, 311 were taken (14%) and P5c refused 1,480 as stale (67%; `p5cStale` 2,048 early + 961 at the retake, both kinds). IP: 308 of ~1,046 taken (29%), 524 stale (50%). A stale-refused job holds what a plain job holds: its game plan runs under the hold after the lent clone run.
- **Sim `+0x918` waits** (`haUs[0]`): BP 24.79 s (verify2) vs 22.08 s (verify, no take); IP 26.02 vs 27.14 s. The 311 / 308 taken jobs should save only ~0.75 / ~1.9 s, which is inside the noise of one short loop run (2.6-2.8 min, noise medium, timing marked invalid by the harness). 0.36.43 cannot attribute waits per job: `haUs` has no split by job outcome, and `[MovedWaits]` (0.36.49, docs/178 §9) was not in this build.

#### 24.11.3 Expected reduction with release settings (VerifyEvery off) [inferred]

- **Per taken job:** held time drops by 3.7 ms on BP (5.6 -> 1.9) and 7.3 ms on IP (9.7 -> 2.4). The measured sim wait per held ms is `haUs[0]` / (`asyncUs` - `p5bWinUs`): BP 24.79 / 38.02 = 0.65, IP 26.02 / 31.10 = 0.84. That gives **~2.4 ms (BP) and ~6.1 ms (IP) less sim `+0x918` wait per taken job**, before moved waits.
- **Per second at the measured take rate:** with VerifyEvery off, the non-verify jobs double, so ~620 jobs per loop run are taken on either world. Over the ~3-4 min counter window that is **~2.5-3.5 taken/s, ~6-8 ms/s less wait on BP and ~16-21 ms/s on IP, gross**. That is about 6% (BP) and 15% (IP) of the runs' sim `+0x918` wait. Stale refusals cap it: at a 100% take rate the same arithmetic gives ~7x that on BP and ~3x on IP.
- **Net after moved waits: probably less [inferred].** Waiters on `A_RUNNING` still wait for the whole span, and on BP a taken job makes that span longer: copy + clone take ~8-11 ms, against ~4.5 ms for the game's plan.

#### 24.11.4 What takes the wait next, and the design changes (c)

Ranked by expected size [inferred; measure first with `[MovedWaits]` on a P6 run]:

1. **`A_RUNNING` waiters:** gate 10 `0x760BFF`, gate-0 misses, the gate-12 writers incl. F-G `0x631F40`, the coarse gates, sync-plan job waits and collects. They ignore the lent lock, and on BP the span they wait for gets longer. Two designs:
   - (i) Move the own-only acquire and copy before step 2, into P5PreLock time (no hold, no `A_RUNNING`). This shrinks the span to clone + other. It needs `PcAcquireOwnOnly` judged before the IC and the cut known at pickup; both are true today.
   - (ii) For a taken job, admit gate waits whose shared state the suspended IC frame does not read after `Route_PlanLocked`. This needs docs/87's gate-10 state list per IC and is not safe before that closure is read.
2. **Stale refusals** (67% of take attempts on BP, 50% on IP). Each one runs the game's plan under the hold after a wasted lent clone run. Design: rebase the clone to the newest cut and rerun once (cheap with the same-cut copy) instead of refusing, or make every stale refusal an early one.
3. **Door-ask retakes** (~0.8 ms in 7-9 asks per job, held while the sim serves them). docs/159 H2 (the within-job memo) or H4 (native answers) removes the retake.
4. **IC body outside the planner** (~1.1-1.6 ms per job). It stays held; only a clone answer for the whole IC (not planned) removes it.
5. **Acquires that are not own-only** (4-6 ms of copy held after an R change). Rare in these runs. Fix: warm W' and A* at the cut, so the next acquire is own-only.

#### 24.11.5 Confidence (d)

- **Lock timeline: high.** From source; every site above was read.
- **Held split per job: medium.** Counter means from one short run per world; the lent share of the copy is inferred from sums, not counted per job.
- **Sim-wait gain: low.** One run, too few taken jobs to stand out of the noise, no moved-wait data.

Next run to settle it: the same repro with VerifyEvery off and `[MovedWaits] Enabled=1` (0.36.49 or later) against `--ab routesnapplan 0` in one load. Read `haUs[0]`, the `ntKey` list and `p5bHeldOut`. Ledger docs/51 §336.

### 24.12 Why 56 of 82 lots had "no Q": the Q vector is indexed by level (static, fix + lot table log built in 0.36.54, not run)

- **How the planner gets a lot's Q [verified, Ghidra on `0x6320D0`, `0x62EAB0`, `0x630CF0`, `0x835110`, `0x62E680`]:** the in-room code is handed the lot key (it does not look the lot up by point in this table). `RoomGraph_NodeFor 0x6320D0` checks the lot has routing (`0x628A90`), takes the lot graph from the lot table (`0x62EAB0`), then indexes the Q vector `g+0x74`/`+0x78` by **level − `g+0x40`**, bounds-checks the index and skips a NULL slot. `0x62EAB0` inserts a missing key (the hash insert `0x62E680`, chain `+0x190`), and `0x630CF0` (from `RoutingSystem_RebuildLotRouting 0x835110`) fills the lot graph's matrices `g+0xA0..+0x11C`; the translation scale constant at `0x107A538` is 1.0. So the vector holds one slot per level from the lot's lowest level, and a slot can be NULL.
- **Cause of the 0.36.51 "no lot" [inferred]:** `P4LotAt` took slot 0 only. A lot whose lowest slot (`g+0x40` < 0, a level with no tree, e.g. no basement) is NULL read as "no Q" and was skipped, so 56 of 82 lots never got the bounds test and the in-room start's lot was among them. Support: the replay-audit mismatches of both G1 runs are on "Q 1 (level index)", so those lots have a tree in slot 1; whether their slot 0 is NULL is not in the logs (the lot table below answers it).
- **Fix (0.36.54, `P4LotQ`):** `P4LotAt` takes the slot for level 0 (index −`g+0x40`, as `0x6320D0`), else the first non-NULL slot. The lot dump already walks every slot (NULL ones skipped), and the obstacle walk's lot box uses `P4LotAt`, so both follow. The why line gains "lots with slot 0 NULL".
- **Lot table log (0.36.54):** once per side, `P4 lot table plan N clone|live` plus one line per lot: key, base `g+0x40`, slots, non-NULL mask, raw `+0x74`/`+0x78`, byte `+0x8C`, world-to-lot translation `g+0xD0`/`+0xD8` and the start point in that lot's frame. Joining the replay-audit MISMATCH keys with it says whether clone-short lots are base-shifted lots (a level tree that appeared after the cut would explain clone-short).
- **Check [offline]:** `TestP4LotDump` adds a lot with base −1, slot 0 NULL and the tree in slot 1: found, slot 1 picked, `slot0Null` 1, lot table base −1 / 2 slots / mask 2. Build `out-g1dump3` (master 0.36.53 + this), selftest PASS.
- **Queue:** `tools/harness/queues/night-1025-g1dump3.json` (job `bp-g1-m2dump3`, round 2 settings). Pass: no crash or fault. Read: the lot dumps should now name a lot for the in-room starts, with entries and diffs for the recurring pair (I-94-524 to I-94-526 finally testable). Ledger docs/51 §338.

### 24.13 G1 gate v2 (tiered) and the re-score of the three G1 runs (rule change 2026-10-25, report only, no native change)

Decision (Rodney, 2026-10-25): G1 (§22.30.4 step 2) changes from "M1 + M2 + M3 = 0" to three tiers. Rationale: the game itself is not deterministic for some requests. The in-room request of plans 2337 / 5849 has two game answers, A and B, bit-identical across runs five days apart (§24.8.2); a copy that answers B where the live plan answered A gives a route the game also takes, not a clone defect. Under the old rule that pair would fail G1 forever. Ledger docs/51 §339.

#### 24.13.1 The rule

| tier | verdict | condition |
|---|---|---|
| 1 | PASS, "known alternative" | an M2 (or a path tie) whose copy answer equals, node for node and float-exact (all six node fields, same subpath types and objects, same result), an answer the **game** produced for the same request (same IC, world, search kind, start and goal float-exact) in any shadow file of any run. The report names the run and plan |
| 2 | PASS-FLAGGED | not tier 1, but: same path / no-path status (an M2 has it by definition), copy route valid against the live world at compare time (no copy segment crosses a live obstacle footprint), copy cost within 10% of the game's, and tier-2 count <= 1 per 10,000 compares. Logged for investigation. If the record lacks the data to decide validity, the verdict is **undecided = FAIL** until the native check of §24.13.4 exists |
| 3 | FAIL | M3, a real M1 (not a tie), a copy route crossing a live obstacle or undecided, cost over 10%, tier 2 over the rate cap, or replay-audit drift not repaired at the next cut |

Unchanged: >= 10,000 compares per run, goal ties pass (as in G4), M4 / M5 are not compares.

#### 24.13.2 Tool: `shadow-compare-report.ts --g1 [--history <glob>]`

Output without the flag is unchanged. With it, the report:

- builds a request index over every shadow file (default `probe-out/**/*-shadow.jsonl`, plus the inputs). Only the requests of the inputs' M2s and path ties are wanted: each line's request is read from its head with one regex, and only matching lines are parsed. 652 files (5.2 GB) take ~20 s;
- scores each input file as one run, with that run's `<run>-ts3native.log` for the audit check;
- decides tier-2 validity from the `obst` block. The record holds footprint bounds, not polygons, so it can prove "crosses nothing" (no copy segment meets any live bounds box) but never "crosses one". Undecided when: no `obst`, live read not `ok`, walk before 0.36.50 (its sets were always empty, §24.8.3 (c)), no lot frame (`walkL.lot` 0, §24.10-§24.12), truncated live list, a live entry in the lot frame (no transform in the record), or a copy segment meets a live bounds box;
- checks replay-audit drift. The native log has **no per-lot "rebased" line** (`RpAuditForce` only schedules the rebase; equal audits are not logged) [verified source, `replay.cpp`]. So a MISMATCH of lot X counts as repaired only when a later MISMATCH line of X names a "last equal ring" after it; "recurred" = a later line of X names none or an older ring; "timeout" = the AuditHoldRebase hold of X released by timeout; else "unconfirmed". Anything but repaired fails, as the rule says (parse what exists). The per-lot equal slots are lossy (one lot per hash slot), so "recurred" can also be a lost equal record [inferred].

Self-check: one fixture history file and records for each tier (tier 1 hit, tier 2 valid, undecided busy, cost over 10%, M3, real M1, segment in a live bounds box, old walk), the rate cap (1 in 10,000 = PASS-FLAGGED, 1 in 9,999 = FAIL) and the four audit fates.

#### 24.13.3 Re-score [measured, `--g1` over all 652 shadow files]

| run (asi) | compares | M2 | tier 1 | tier 2 | tier 3 | audit MISMATCH events (lots): repaired / recurred / unconfirmed | G1 v2 |
|---|---|---|---|---|---|---|---|
| `night-1024-p6` `bp-p6-g1-compares` (0.36.43) | 10,177 | 1 | 1 (plan 5849) | 0 | 0 | 9 (5): 1 / 3 / 5 | FAIL (audit only) |
| `night-1024-g1dump` `bp-g1-m2dump` (0.36.50) | 10,196 | 1 | 0 | 0 | 1 (plan 12979, undecided) | 7 (5): 1 / 1 / 5 | FAIL |
| `night-1025-g1dump2` `bp-g1-m2dump2` (0.36.51) | 10,296 | 0 | 0 | 0 | 0 | 10 (5): 0 / 5 / 5 | FAIL (audit only) |

- **Plan 5849 = tier 1** [verified by the tool]: its copy answer (B, 2.5912, 17 nodes) equals the game's answer of `snap-p4-long-2026-10-20-bp-snap-p4-long-0102` plan 9478 node for node, as §24.8.2 said from the costs.
- **Plan 12979 = tier 3; tier 1 does not apply** [measured]. The request (`Plan`, G, start (294.701355, 15.8745117, 1249.53662), goal (311.196045, 15.1245117, 1267.18066)) is in 11 shadow files (8 `night-1024-ab` jobs, `night-1024-g1dump`, 2 `night-1025-jobyield` jobs), always as plan 12979, and is an **M2 in all 11**: game 31.1497 every time, copy 32.9114 every time. The game is deterministic here; the copy's answer was never a game answer. Cost is within 10% (5.7%), but validity is undecided (live read `busy`). It is not open ground, as §24.10 read it: subpaths 0-1 go through portal object `0x6C110033BAC40790`, the answers part in the in-room subpath 2 (game 5 nodes, 1.45 m to (295.68, 1247.54); copy 10 nodes, 3.42 m to (296.20, 1246.98)) and meet the next portal (`0x50660D52`, object `0x9F630035CF44E4B0`) at another point; subpath 4 is equal. Same direction as plan 5849: the copy's in-room leg is longer. Reproducible on seed 12345 in every run, it is the better debug target for the clone input difference (§24.8.3 (b)): next lot-dump run with `M2Box=294.0,1246.0,297.5,1250.0` (I-94-538).
- **The audit check fails every run** because repair is not visible in the log, not because drift is shown to persist: 15 of the 26 events have no later line for their lot at all. The clone-short class (§24.10) does recur on the same lots (e.g. `0xF5900033BA9E8C60` in `g1dump2`). Fix the evidence first: §24.13.5.

#### 24.13.4 Design: native live-validity check for tier 2 (not built)

Goal: the record says whether the copy route crosses a live obstacle, decided by the game's own blocker logic against the live quadtree, so tier 2 never depends on bounds boxes.

- **Where:** only on a final M2 / path tie / M3 (rare: ~1 per 10,000 compares), on the worker. P5 verify jobs (Mode=2: clone first, then the live plan): right after the live `Route_PlanLocked` returns, still inside the job's `+0x918` hold, before the answer collect. P4 Mode=1 (the clone runs after the live job, in `P4ShadowRun`): the copy answer exists only after the hold ended, so queue one small check job on the A10 channel (kind "validity", the same acquire as a normal job, no new lock order); the result goes into the record at the next collect. Today's single try (`liveState` busy in `g1dump`) is why the data is missing; a job-style acquire waits like any job.
- **What:** for each copy subpath of type `0xC6600B67` (in-room / open ground) and each segment from node i to node i+1, run the segment gather `0x631E20` with BlockerCheck2d `0x82E340`'s record (option word, the routing Sim as ignore id, option bit 4 forced as `0x81C810` sets it on the copy) and its per-footprint rules (the pure helpers docs/140 §3.1 lists), against the **live** world, as the `[RouteToObjRO]` clone design does (docs/140 step 7 and build steps 4-5). Not `0x82E340` itself: its tail reads the physics world, which the sim writes without `+0x918` (docs/140 state table), so calling it off the sim thread is a race [inferred from docs/140]. Portal subpaths (`0x50660D52`, `0x443F45CE`) are skipped: their geometry is the portal's own.
- **Record:** `"valid": { "state": "ok" | "busy" | "skip", "segs": n, "us": n, "hit": [[path, seg, "0xFOOTPRINT"]] }` after `"obst"` (v3 kept). `liveValidity` reads it first: `ok` with no hit = valid, any hit = crossing (tier 3), else undecided.
- **Files:** the `p4.cpp` / `p5.cpp` collect paths (another agent works on the p4 files now: build after that lands), the gather clone shared with `[RouteToObjRO]` if that is built first, selftest on the fake world of `TestP4Obst` (a footprint on a copy segment = hit; off the route = none; held lock = busy).
- **Effort (Claude, wall clock):** ~3-5 h code + selftest (less if the `[RouteToObjRO]` gather clone exists), ~15 min report change, then one BP G1 job (~25 min) on seed 12345, which meets plan 12979 in every run.

#### 24.13.5 Design: per-lot rebase evidence for the audit check (log lines built in 0.36.55, no counter)

One log line in `replay.cpp` when a lot that `RpAuditForce` marked is rebased at a cut (lot, cut, ring) and one counter of forced rebases done (registry slot first). Then "repaired" = a rebase line of X after the MISMATCH and no MISMATCH of X with the same entry deficit at its next audit; the report change is one regex. Optional: log the first equal audit of a lot after a forced rebase, so repair is shown, not inferred. ~30-45 min + selftest; not in the p4 files.

**Built (0.36.55, `replay.cpp`, log only):** `RpAuditForce` keeps the lot in a 32-entry list (ring lock). When a cut pushes the rebase batch that holds it: `snap replay audit: lot X rebased at cut N (ring R, full|shell), entries live E (the clone copies them)`; an epoch build repairs every pending one: `snap replay audit: K audit-forced lot(s) rebuilt by an epoch build at cut N`; the first equal audit after that: `snap replay audit: lot X equal again at ring R, cut N (first audit after its forced rebase), entries E` (entry dropped). At most 128 such lines. No counter slot taken (the registry slot of the design stays open). Selftest: the replay audit negative control now also asserts rebased then equal again. Rides in `game-copy/ts3native.asi.g1dump3` (queue `night-1025-g1dump3.json`, `M2Box` moved to plan 12979: `294.0,1246.0,297.5,1250.0`).

### 24.14 The two §24.11.4 fixes: early copy built (0.36.56, counters v122), rebase-and-rerun stopped statically

§24.11 found two costs on taken P6 jobs: (1) stale refusals are 67% (BP) / 50% (IP) of take attempts, each a wasted lent clone run followed by the game's plan under the hold; (2) the job's `A_RUNNING` span (what gate 10 `0x760BFF`, gate-0 misses, the gate-12 writers incl. F-G `0x631F40`, the coarse gates and job / collect waits wait on) holds the copy, so on BP a taken job's span (~9-14 ms) is longer than a live job's (~5.6 ms). Rodney approved building both fixes (A rebase-and-rerun, B early copy) behind switches, safety first. Sources: `p5.cpp`, `p5c.cpp`, `p4clone.cpp`, `p4.cpp`, `replay.cpp` (consumer), `snap.cpp` (write count), `ts3native.cpp` (ServeAsync). Ledger docs/51 §340.

#### 24.14.1 B: the own-only copy before the job's `+0x918` (`[RouteSnap] P6EarlyCopy`, built)

| step | before | with `P6EarlyCopy=1` |
|---|---|---|
| pickup (`ts3native.cpp:2767` `P5PreLock`) | consumer wait only | consumer wait, then `P5EarlyCopy` (`p5.cpp:207`): for an armed Mode=2 job (any kind, verify jobs too) on the replay provider, not already stale (`P5cStaleNow`, the P5c test without its count), no storm pause, and `PcAcquireOwnOnly`: `P4CloneAcquire` here, holding no game lock. Its result (clone held, or a refusal) is kept for this job (`g_p5e`, worker only) |
| `LockAcquireHook` + `A_RUNNING` (`:2775`) | unchanged | unchanged (the worker now holds `g_rpUse` while it waits) |
| `P5Plan` acquire (`p5.cpp:333`) | own-only acquire inside the lent window, else under the hold | claims the early result: a held clone is re-checked under the job's hold (`P5EarlyRecheck`: the cut epoch and active lot against live, and `g_rpClone` / `g_rpNeedEpoch` / `g_rpBad` / `g_rpStale`), then run as if just acquired; an early refusal is the acquire's refusal (no second try, no `P4CloneDrop`: the hold ended in `PcAcquire`). A job P5Plan refuses before the acquire (capture, rtClosing / rtBusy, cold, P5c stale, storm) releases the early clone instead of dropping the cut |
| IC end (`ts3native.cpp:2834`) and the back-out path (`:2794`) | - | `P5EarlyEnd`: an early clone no plan claimed (the IC never reached `Route_PlanLocked`, or the job backed out) is released: `g_rpUse` and the cut's hold |
| not own-only (a new R image, no A* object or W', a W' for another world) | under the hold | unchanged (`p6eSkip_0`): game calls stay under `+0x918` |

The phase split books the early copy as `copy` and its waits as `rpwait` (`P6JobBegin`), so `p6jStartUs` stays pickup to the IC call. Runtime switch `p6Early` (`native_set routesnapearly`, `--ab routesnapearly`, +0x4B7C); ini `[RouteSnap] P6EarlyCopy` (default 0).

#### 24.14.2 Safety of B [verified source unless marked]

1. **What the early copy reads and writes.** `PcAcquireOwnOnly` is true only when the acquire makes no game call (same R image, A* object and W' made for this live W, closed list for this R). Then `PcAcquireBody` reads the cut slot (private copies made under `+0x918` at the cut: world / P / W bytes, grid, key tables, wx), the P3 images (refcounted versions), the clone (private memory) and one live value, `PcActiveLot` (fault-guarded); it writes `g_pcWork` and the clone (P bytes, Q `+0x28`, footprint `+0x20` key pointers) under `g_rpUse`. `PcWp` on the own-only path copies only from `c.wb` / `c.wx`, never from the live W. This is the same work 0.35.26 already runs in the lent window, where the sim is as free as before the hold.
2. **What can change between the copy and the acquire, and who checks it.**
   - The clone: only the consumer applies to it or frees it (`RpDrainBody`, `RpLotsUnlocked`, `RpRecsUnlocked`, the switch-off drop), always holding `g_rpUse`; the sim's epoch builds a new clone and hands it over as a record (`RpEpoch`), it never frees `g_rpClone`. So the clone stays at the cut position until the job's release.
   - The cut slot: a Mode=2 fresh cut (the only writer that resets slots) needs `!AsyncBusy()`, and the job is `J_RUNNING` from pickup; after the acquire nothing reads the slot except `PcHoldEnd` at release.
   - The live world: the job answers its cut, as every P5 job (§22.11). Recorded routing writes after the cut are caught exactly as before: `P5cStaleEarly` at plan entry (the early clone is then released) and `P5cStale` at the retake; the epoch after the run (`c.epoch` vs `g_spEpoch`, unchanged).
   - The live-state tests `PcAcquire` made at copy time (epoch, active lot, clone flags) run again at plan entry under the job's hold, where today's held acquire would run them, so no test is made earlier than before. Today's lent acquire already made them before a lent run; the recheck is stricter than that.
3. **No new lock-order cycle.** New: the worker waits for `+0x918` (and the H2 / `g_rgOffSimOpen` back-offs) holding `g_rpUse`. `g_rpUse` takers: `PcAcquire` (worker) and the consumer. The consumer never blocks on `g_rpUse` while holding `+0x918`, and never on `+0x918` while holding `g_rpUse` (`replay.cpp:3610`: try, else release `g_rpUse`, wait `+0x918`, try `g_rpUse`, else release `+0x918` and wait `g_rpUse` holding nothing). The sim never takes `g_rpUse` (grep of every `g_rpUse` site), and no sim path waits for the consumer (no loop on `g_rpTail` outside `P5PreLock`). The cut lock `g_pcCutLock` is shared only inside the acquire. The pool set is taken by the clone run, not the acquire. So every chain ends at a thread that holds nothing of ours.
4. **Lifetime.** One record, worker only; claimed by `P5Plan` (keyed by job seq and cut version) or released by `P5EarlyEnd` before `LockReleaseHook` / on the back-out; a refusal record owns nothing. Travel / quit (CE-1): the early copy reads only private memory, so a teardown in the pickup gap (the gap `P5PreLock` already has) reaches nothing it reads; the job then backs out (`late`) and releases.
5. **Cost moved, not added.** The consumer is blocked from the early copy to the job's release instead of from the in-plan acquire; it is held at this cut by `g_rpHoldAt` for the job anyway (only idle `RpGc` / grave steps wait longer) [inferred].
6. **Not covered by the P5 fault harness.** `p5fault-test.h` drives a fake provider with no own-only acquire, so the early path cannot run there. `FI_OOM` is applied to a claimed early clone in `P5Plan` (as `P4CloneAcquire` applies it) and tested in `TestP6Early` (g7).

#### 24.14.3 A: rebase-and-rerun of a stale job: not built (static stop)

Design asked: when the take check finds the clone stale, bring it up to date and run the job on it, within a hold budget no larger than the live plan's. Every way to do that fails a rule, so per the brief it is reported, not built:

- **Records only is not a rebase.** A recorded write (`snap.cpp` `SpNote`) also changes cut-side state the clone does not hold: R (`SL_APPLYLOT` / `SL_RESTORE`), the footprint grid and blockedNodeMap (`SL_GRIDADD` / `SL_GRIDREMOVE`), the high-cost tiles (`SL_HIGHCOST`), and world events 5/7/9/0x0A/0x0D-0x10. Applying the ring past the cut to the clone leaves the job's world bytes, P bytes, grid copy, key tables and P3 images at the old cut: an answer from a mixed world, which P5c exists to prevent.
- **A real rebase is a new cut, and a cut belongs to the sim.** `PcCutFn` runs `PcPrepare` (game writers), `SpCut` / `RpCut` (publishes the ring position) and the snapshot under `+0x918`, and writes sim-only globals (`g_pcCutW`, `g_pcCutQpc`, `g_pcBorrowed`, `g_pcGridLast`, `g_pcKeysLast`). The sim writes the same globals in `PcBorrow` **without** `+0x918` (it runs exactly when a job is busy), so a worker cut would race a START's write count: a job armed with a newer `w` than its cut would take a stale answer. Fixable only by moving those globals per caller (a cut-path refactor).
- **The consumer cannot catch up inside the job's hold.** It applies EPOCH, AUDIT, the grave and (without `LotsUnlocked`) RP_LOTS under `+0x918`; a stale job's rebase batch (dirty lots of earlier runs) is RP_LOTS / forced lots. With the job holding `+0x918` the drain waits (that is why `P5PreLock` exists); lending the lock to the consumer is a new admission rule in P5b / P5c (today: sim acquires only), i.e. a lock-protocol change the lock model (`tools/model/p5-lock-model.ts`) has not checked.
- **It cannot fit the budget [inferred from measured means].** A cut costs 9.1 ms on the sim (§22.30, `snPcCutUs / snPcCuts`, split unmeasured), plus the drain, plus a copy that is not own-only when the rebase brings a new R image (4-6 ms held). The budget is the game's plan: g = 4.24 ms (BP) / 7.59 ms (IP) (§24.11.2). So on BP the fallback would fire on nearly every attempt; on IP only cheap cuts could pass.

What would make A possible (next steps, not started): (1) the `PcCutFn` split (§22.30.4 3a, log only) to see whether a cut after a few lot writes is cheap; (2) a worker-owned cut that keeps the sim-only globals untouched and returns its own write count; (3) consumer admission into the lent window, proved in the lock model; (4) only then the rerun, behind `P6Rebase=0`. The cheap half of §24.11.4 item 2 (every stale refusal early) is already true for writes before the plan (`P5cStaleEarly`); B does not change the take rate.

#### 24.14.4 Counters v122, checks, run

Counters v122 (+0x4B7C, 16 int32, docs/registry.md): `p6Early` (switch), `p6eCopies`, `p6eRefused`, `p6eUsed`, `p6eRel[3]` (0 plan refused before the acquire, 1 plan-entry recheck, 2 unused), `p6eSkip[3]` (0 not own-only, 1 stale / storm, 2 no cut / provider / Mode=2 off), `p6eUs`, `p6eCopyUs`, `p6eSpare[4]`. agent.js `>= 122`; `native-switches.ts` `routesnapearly`.

Checks [offline]: `build.cmd out-p6fix` (all targets, `/W4 /WX`) and its selftest pass. `TestP6Early` on the TestPcMode2 clone life: (g1) fresh-cut job copied early, its plan runs that clone (no in-plan acquire, `snPcAcquired` +1), taken, phase split adds up, hold and `g_rpUse` free after; (g2) a Route.Plan and a ReplanFromPosition job on one shared cut, both early, both taken, one same-cut copy; (g3) copy then a recorded write before the hold: stale refusal before the acquire, early clone released (`p6eRel_0`), hold ended, next job taken; (g4) write before the copy: no copy (`p6eSkip_1`), stale as before; (g5) copy then `g_rpBad` before the hold: recheck refuses (mat, `p6eRel_1`); (g6) IC never plans: `P5EarlyEnd` releases once (`p6eRel_2`); (g7) `FI_OOM` on the early clone: refused mat, released; (g8) switch off: the plan's lent acquire as before. `selftest-all.ts`, `hook-sites.ts --check` (no new site) ok.

Run: queue `tools/harness/queues/p6fix-verify.json` (asi `game-copy/ts3native.asi.p6fix`, not run). Jobs 1-2 correctness, BP then IP, `night-1024-p6-fix` settings + `P6EarlyCopy=1`, `VerifyEvery=2` (verify jobs take the early path too, so `m2VerBad` checks early clones), 10 min each; pass = no crash, `p6eCopies` / `p6eUsed` / `p6Taken_0` > 0, `m2VerBad` 0, `p6BorrowVerBad` 0, no P4 FAULT. Job 3 timing, IP, one load, in-load ABBA on `routesnapplan` + `routesnapearly` via repro `route-queuefull-p6-loop` (new: the replan loop with the arm switch moved to the P6 pair), `VerifyEvery=0`, `[MovedWaits]` on, 16 firings per arm, cap 22 min. Read `wait-ab.ts` and `hitch-ab.ts`. Total ~55 min with loads.

Expected [inferred]: B leaves the take rate as it is (14% BP / 29% IP of non-verify jobs on this repro) and shortens every early-copied job's `A_RUNNING` span by its copy plus the acquire's waits: ~5.8 ms + part of 5.3 ms (BP) and ~3.8 ms + part of 1.9 ms (IP) per taken job (§24.11.2), and the same for stale and verify jobs that copied. The `+0x918` hold does not change (the copy was already lent), so the sim `+0x918` wait gain stays §24.11.3's ~6-8 ms/s (BP) / ~16-21 ms/s (IP) gross; the new part is the `A_RUNNING`-keyed waits (gate 10, gate-0 misses, gate-12 writers, job waits), not measured per job yet: the ABBA reads them by key. Risk: `g_rpUse` held across the `+0x918` wait delays the consumer's idle work; a long H2 back-off with many queued jobs could push later acquires to `mat/timeout` (watch `snPcRefused_4`).

**Effort (Claude, wall clock):** reading ~1 h, code + counters ~40 min, selftest ~30 min, queue + repro + docs ~40 min: ~3 h. Left: the queue (~55 min, job 3 on a clean machine).

### 24.15 Phase 1 of docs/189: re-keyed gate waits admitted to the lent lock (0.36.58, counters v124, built, not run)

`[RouteGate] HoldKeyed` (runtime `holdkeyed`, needs FreeLock=1, latched per job) lets the sim's gate waits of sites 0, 3, 4 and 6-9 take the P5c-lent `+0x918` (`P5bAllowed` class `P5B_HOLD`), so they wait for the worker's hold (A_RUNNING outside a window: IC prefix / tail, door asks, retakes, a refused job's game plan), not for the whole job. Sites 1, 2, 10, 11, 15 stay on A_RUNNING until the lazy room-record fill under `0x63D2F0` is closed (docs/189 §8.2 Q1); 5, 12's writer families, F-G, 13 and 14 stay. Safety: the admitted entry holds the real lock, the clone reads only private copies (§12, §16.6, H20b), recorded writes in the window are refused by `P5cStale`, the fallback is a fresh `Route_PlanLocked` (§22.11.6 R3); retake tripwire `hgTrip`. Selftest `TestP5cIn` phase 3. Per-site table and the `p5bHeldOut` per-try note: docs/189 §9. Ledger docs/51 §342.
### 24.16 Per-lot staleness: `[RouteSnap] StaleLot` built (0.36.59, counters v125, docs/189 phase 2), read set not proven

Record (design and evidence plan in docs/189 §8; ledger docs/51 §343). P5c refuses any answer with a recorded write since its cut (`g_spWrites`). StaleLot judges the same window per lot:

- **Write ring [verified source + selftest].** Every `SpNote` increment (always under `SpLockD`) stores (seq, lot key or world kind) in a 1024-slot seqlock ring. Lot-keyed only where the lot is an argument or the Q's own key: W1 / W2 (Q `+0x18/+0x1C`, as `RpQKey`), W3 (args 1-2), W4 (lot graph key), LOTREMOVEFP. World-level: epoch events 5/7/9/0x0A, lot events 0x0D-0x10, R (APPLYLOT / RESTORE), grid and blocked-node map, high-cost tiles, G build / blend, footprint objects (FPCORE / PRIVATE / FPREMOVE), W6 polygon caches, lot table (W5, REMOVELOT), lot key 0. Any increment outside `SpNote` (replay.cpp lock-key cover, fault injection) has no ring entry and reads as "unknown" = stale.
- **Read set [verified hook, completeness NOT proven].** Keys passed to `LotTable_Find 0x627E00` on the route worker during P5Plan's clone run (entry detour, 5-byte prologue `83 EC 08 53 56`, raw branch scan: nothing jumps into `0x627E01..04`; its 4 callers are `LotTable_Contains` (2), `LotGraph_Reset`, `LotTable_GetOrInsert` [verified, raw call scan]), plus the active lot always. Not seen: lots reached without a key lookup (portal / R hub lot graph pointers, Qs through the footprint map `world+0x95C`, inline table walks). So the acting arm is guarded, not proven.
- **Arms (runtime `stlMode`, `--ab routesnapstalelot`, read once per plan):** 2 shadow: both verdicts counted (`stlMat[0][*]`), the global rule acts; 1 acting: lot-keyed-only windows skip P5c's early refusal and are judged after the run; a job whose written lots miss the read set is taken (`stlActTaken`); world / unknown / ring overflow / set cap / no detour stay stale. A deferred job whose P5c window did not open is judged by the per-lot verdict, never taken unjudged.
- **Tripwire:** a verify job that is per-lot-only and whose clone answer is M2 / M3 against the game's (raw class, tie counter untouched) sets `stlActOff`: acting runs as shadow for the session.
- **Hook-less lot changes** (`ReplaySigMs` window, §22.26.4) raise no write under either rule: exposure unchanged.

Checks [offline]: `build.cmd out-p6p2` (all targets, `/W4 /WX`) and selftest pass: `TestStaleLot` (unit: unread lot clean, read and active lot stale, window edges, world kinds, lot 0, unknown, in-flight slot, ring overflow, set cap, no set, ring off, classifier on fake slots, `SpNote` wiring, read-set note; P5 fake world: acting takes an unread-lot write, refuses world / unknown / no set, shadow acts as the global rule, verify per-lot-only equal, tripwire to shadow, off = no verdicts). `hook-sites.ts --check` ok.
### 24.17 Door asks with the lock lent and a cross-job door memo (docs/189 phase 3, 0.36.60, counters v126, NOT run)

Short record; the design, the Q2 proof and the tests are in docs/189 §8. `[RouteSnap] AskLent` (`--ab asklent`): in a P5c window, a clone job's door ask goes out with `+0x918` still lent (no retake / reopen pair). The ask's callback takes the real lock (no borrow) and plans nested in it plan on the sim. Every recorded routing write meanwhile refuses the answer at the final retake (`auStaleAfter`). `[RouteSnap] DoorMemoX` (`--ab doormemox`, 0 / 1 / 2 shadow): "unlocked" answers reused across jobs while no portal IC, epoch / lot world event or event 59 delegate change happened and the row is younger than `DoorMemoXMs` (250). Both are runtime switches, off. Lock model `ask-unheld` clean, `mut-ask-unheld-noadmit` deadlocks; selftest `TestAskLent`. Ledger §344.

### 24.18 docs/189 integration build (2026-10-25, 0.36.63, counters v129, branch `p6/integration`, NOT run)

Every docs/189 phase (P6Waits, HoldKeyed 1 / 2, StaleLot, StaleLotFp, AskLent, DoorMemoX, TakeKindsAll, TakeForeign) in one build on top of §24.14 P6EarlyCopy, every switch default off and runtime-flippable; review findings, the final switch and counter map and the combined queue `p6-integration.json` are in docs/189 §15. Fixes made while merging: HoldKeyed latch re-read after the acquire (TOCTOU across a job end), a retake that waits `RetakeEscalateMs` on an admitted gate frame turns HoldKeyed off instead of lending (`hgLongHold`), DoorMemoX needs routesnap's event hook + IC slots and self-checks mode 1 every 8th hit, StaleLotFp keeps W6g (`DoorRouting_AddDoorPortals`) world-level and its grid tripwire cannot be blinded by a nested leaf, a foreign job verifies when `FbJobCapMs=0`. Counters: v123-v129 at +0x4BBC-+0x517B (5215 int32).

### 24.19 G1 dump round 3 (`night-1025-g1dump3`, 0.36.55): lot lookup fixed, every audit drift repaired, no M2 (run data)

Job `bp-g1-m2dump3` PASS in 14.2 min (no crash, no fault). Log `night-1025-g1dump3-2026-10-25-bp-g1-m2dump3-0125-ts3native.log`, shadow jsonl same prefix.

- **Lot lookup [measured]:** `P4 lot table`: 82 lots, all 82 with a Q, 56 of them with slot 0 NULL; the picked slot is 1 (level 0 with `g+0x40` = −1). I-94-535 verified: the 0.36.51 "no lot" was the slot-0 read (§24.12). All 84 lot dumps found their lot (0 `nolot`).
- **Compares [measured]:** 10,078 BP compares, M0 98.99%, M1-M3 0, M4 92, M5 11. The plan 12979 request (§24.13: an M2 in all 11 earlier runs) did not come up in this run (0 records with that start and goal), so its entry diff is still unread. 84 box dumps (start inside `M2Box` round (295, 1249)): 81 with 0 differences, 3 with paired "only live"/"only clone" entries that are artifacts of the 128-entry cap (both sides "capped", different subsets listed; same footprints, no key, mask or point bits).
- **Replay audit [measured]:** 11 MISMATCH events on 7 lots, all "Q 1 (level index)" (slot 1 = level 0 on base −1 lots) and clone short; every one followed by `rebased at cut N (full)` and `equal again at ring R` (§24.13.5 lines). `shadow-compare-report.ts --g1` now reads the "equal again" line: 11 of 11 repaired, **G1 PASS** on this run. Recurring same-deficit drift: lot `0x6C11003475C24E60` live 13,210 / clone 12,607 at cut 587 and again at cut 8,951 (repaired in between), `0xF590003344965800` deficit 243 at cuts 3,419 and 8,503, `0x6C1100337657B720` 141 then 135. Only 2 clone builds, both before cut 587, so the recurrences are replay drift, not an epoch build. Same deficit after a repair = the same entries go missing again (one footprint's re-insert the clone does not see, or live leftovers of docs/157 I-157-12) [inferred].
- **Next:** queue `night-1025-g1dump4.json` (same asi and settings + `AuditHoldRebase=1`, existing knob): the diff of the first 4 mismatches names the only-live entries and their owners. Ledger docs/51 §349.

## 25. SkipDeadCuts: no image build while nothing reads the images (2026-12-09, built, not run)

Source: the own-heap audit (docs/66 §8.2 on branch `docs/heap-audit-1209` @17e2f8db3): with the release `[RouteSnap]` section (`Enabled=1 Mode=0 AuditEvery=0 Lots=none`, kept for the door-mirror channel) `SpStart` built an image version at every route START (at most one per `CutMs` = 250 ms) on the sim thread under the world lock `+0x918`, and nothing read it. Counters of the 66 queue jobs since 2026-11-25: ~640 cuts per job, 0.2 ms median, worst cut 9.4 ms median / 40 ms max per job, 6.5-28 MB of images [verified counters].

**Image readers (every one outside the selftests) [verified source, f726afe15]:**

| Reader | Where | Live gate |
|---|---|---|
| P4/P5 clone cut: `SpCut(world, true)` + `SpTilesAll(g_spCur)`, grid image, `SpVerRef(g_spCur)` into the job | `p4clone.cpp` 443, 465, 479 | `snP4Mode` 1/2 (needs `Mode` 1/2), `g_rpOn` |
| clone build from the version: tiles (`PcHighCost`), R (`PcR`), bnm (`PcBnm`) | `p4clone.cpp` 592, 809, 939 | same job (`c.v`) |
| audit: every image against live | `snap.cpp` `SpAudit` (called from `SpCut` when `AuditEvery > 0`) | `AuditEvery` |
| lot strategy inside the cut: `g_spLot->begin` (`Lots=replay`: `RpBegin` -> `RpCut`, `replay.cpp` 3778) and `g_spLot->image` (audit) | `snap.cpp` `SpBuildVersion`, `SpAudit` | `g_spLot != &kSpLotNone` |
| mismatch log names `g_spCur->id` | `snap.cpp` `SpLogMis` | audit only |

Not readers: `doorfast.cpp` 103 and `snap.cpp` `SpDoorFind` / `SpDoorMsg` (door tables + `g_spEpoch`), `p4door.h` (door tables, `g_spEpoch`, the lock for its own read), `autshadow*.cpp` (no snap symbol; the managed door mirror goes through `SpDoorMsg`), `stalelot` (`SpNote` change signals), `SpProbeLotCopy` (own throw-away image). So `[DoorFast]` and `[AutShadow]` see only the door tables and the epoch, which the skip keeps.

**Switch:** `[RouteSnap] SkipDeadCuts` (default **1**: exact, no behaviour change; clear-gain rule). At each START, after the `CutMs`, async-busy and world checks, `SpHasReader()` = `spMode || snP4Mode || AuditEvery || g_spLot != none`, read live. No reader: `SpSkipCut` takes no `+0x918` hold and builds nothing, but does what a cut does for the other code: copies and clears the dirty set (key records cleared on a G build or epoch, as `SpCut`), a new routing world or `SPD_EPOCH` moves `g_spEpoch` (+ `spEpochs`), invalidates every door table and sets `g_spKeysDirty`. It frees `g_spCur` and the build scratch (`g_spB`, `g_spBnmRaw`, `g_spBnmFor` reset), so the first cut after a reader turns on has no old version: a full build. `0` = the old path. Diagnostics (log only, no counter layout change): read-back `route snapshot SkipDeadCuts=N (image reader at start: ...)` at install and `routesnap cuts built=N skipped=M (...)` every 5 min while skipping. Version `0.36.323-skipcuts1209`.

**Selftest** (`TestSnapSkipDead`, in `TestSnapImages`): the same fake-world sequence (new world, 30 writer steps with 10 STARTs, an epoch mark) with skip off and on: equal epoch moves, door invalidations, door-table valid flags, key records (byte equal), `g_spKeysDirty` and dirty set; off builds 12 versions under 12 lock holds, on builds 0 and takes 0 holds. Each reader alone (`spMode`, `snP4Mode`, a lot strategy, `AuditEvery`) turns the build back on; the first cut after skips is a full build with 0 audit mismatches; reader off frees the version (`spVersionsLive` -1, scratch freed); `SkipDeadCuts=0` builds again.

**Mutation check (2026-12-09):** 14 mutants of `snap.cpp` (each reader term dropped x4, `SpKeysClear`, dirty-set reset, world-change epoch, epoch flag, `SpDoorInvalidateAll`, `g_spKeysDirty`, `SpVerRel` of the version, scratch free, the gate itself, the ini default 1 to 0), each built into `selftest.exe` and run with `--snapskip`: 14/14 killed (baseline passes). The ini default was the one survivor until `SpSkipDeadIni` was split out of `ApplySnapImages` and tested with a temp ini (no key = 1, 0 = 0, 1 = 1). Build `native.routesnap-skipcuts-1209` sha 3403fe4d (same version string).

**Queue (correctness, not chained):** `tools/harness/queues/routesnap-skipcuts-correct-1209.json`: SV 10 min ON vs OFF (same seed) + BP 10 min ON on `native.routesnap-skipcuts-1209` with the `clouded-cost-1208o` ini/ts3fixes/ts3agent. Checks: read-back, `built=0 skipped>0` and `spCuts` 0 / no live version (ON), `spCuts` > 0 (OFF), door mirror filled and DoorFast shadow never contradicted in every arm, no audit mismatch, `scriptErrorsMax` 0. Expected gain [inferred, ledger §750]: the sim-thread cut time (~0.13 s per 10 min, 9-40 ms worst cut) and 6.5-13 MB. A verify mode (build and compare in the same run) was not added: the images feed no route search in these sets, so there is nothing a same-run compare could differ on; the ON/OFF counters and the static reader list are the proof.

## §30 P5b/P5c selftest reliability (2026-12-30, tests only, not run in game)
No product code changed. TestP5b sets up its own state (run-alone crash was test setup). p5fault F5/F6 repeat the job until the lent lock was really held (20 tries, then fail). P5b and P5c job watchdogs report every 5 s with worker step, EIP and CPU time and fail at 60 s. The FreeLock comparison is not judged when the sim and worker threads got under 0.8 of the wall time in cycles (idle PC: 1.02), and it prints so.

**Static review** (diff against this design): the changes sit in p5b-test.h, p5c-test.h and p5fault-test.h; asserts are kept; mutants (watchdog count removed, escalation count removed, phase 2 waits x20) each fail.

**Pre-mortem**
- A loaded PC skips the FreeLock comparison often, so a FreeLock regression shows only on a free PC (the line "not judged, CPU starved" says when).
- A hang that ends between 5 s and 60 s passes; it is printed as LATE.
- The P5c hang (job running, window 1, owner 0, waiters 0) is OPEN for [RouteSnap] with FreeLock, which is opt-in. Unread: P4CloneAcquire with the test provider and the rest of P4RunClone, auMode AskLent, P5c pool hooks.

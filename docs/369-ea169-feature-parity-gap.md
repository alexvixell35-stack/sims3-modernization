# 369. EA app 1.69 feature parity: gap table (2026-12-03)

2026-12-03, branch `bugfix/ea-ini-sections-refresh-1203` (from dev/master 110b6ac8e), static only, no game run, no address filled.
Goal (Rodney, relayed 2026-12-03): "We need feature parity": every ts3native feature the Steam 1.67 asi has must work on EA app
1.69.47. This doc is the gap list only; mapping is the next step (`[SwarmGuard]` and `[YieldRefuseDiag]` are being mapped in
another lane right now). Ledger §649.

Sources: `native/ts3native/ts3native.ini` (Steam defaults), `tools/ea-ini.ts` + the refreshed `tools/ini-sections.json` (EA rc ini),
`native/ts3native/ts3addr-ea169.h` (134 zero rows), `ts3bytes-ea169.h` (0 `// bytes-bad` rows), every `#ifdef TS3A_TABLE` /
`#ifndef TS3A_TABLE` block and every EA SKIP line in `native/ts3native/*.cpp`. Difficulty: a quick `tools/sigmap.ts gen` (Steam
TS3W.exe) + `match` (the decrypted EA memory image from 2026-11-02) over the 134 zero rows and the 12 Steam-only literals
(results in the session scratchpad only, never committed: they hold EA bytes positions). "unique" = the masked signature has one
hit in the EA image, a candidate, not a mapping [inferred until port-run / patch-bytes-check confirms it].

Difficulty scale: **easy** = function prologue or call site with a unique masked signature (port-run row + bytes check);
**medium** = mid-function site, return address, call offset, struct offset, or a data global reachable by xref from mapped code;
**hard** = no signature hit ("none"), a whole Steam-only code block (`#ifndef TS3A_TABLE` literals), or a raw site table.
Estimates are wall-clock agent time (CLAUDE.md), mapping + EA build + selftest, without the EA smoke run (one ~8-15 min job each,
they can share one queue).

## 1. Totals

- Steam ON features with an EA gap: **6** (2 full: `[SwarmGuard]`, `[YieldRefuseDiag]`; 1 full but silent: `[Fixes] ExitHookDiag`;
  3 partial: `[Crash] HeapCall`, `[S3SSCompat] StaleWriteGuard`, `[AutShadow] Satb` cold park). 16 of the 134 zero rows, plus 7
  Steam-only literals and 1 struct offset. Estimate ~5-8 h (of which ~1.5-3 h are the other lane's two).
- Steam default-off features with an EA gap: **24** (rows 7-30 in §3). 118 of the 134 zero rows plus ~16 Steam-only literals and
  the `[ProbeSnap]` site tables. Estimate ~18-24 h, ~4 h of it `[WaterGrid]`, ~2-3 h `[Fgl*]`, `[ProbeSnap]` not worth it.
- Everything else: 115 of 129 ini sections keep their Steam values in the EA rc ini (§6); `[ThreadStack] Skip` differs on purpose
  (EA sim thread entry, `EA_SET`).

## 2. Gap table: features ON on Steam

| # | feature (section / key) | Steam | EA rc | EA asi | zero rows | owner file | difficulty | estimate |
|---|---|---|---|---|---|---|---|---|
| 1 | `[SwarmGuard] Enabled` | 1 | zeroed (section) | SKIP (ts3a_noaddr) | 6: 0x91A8CC, 0x91BC0A, 0x92E0C0 (unique); 0x1042520, 0x1042528, 0x1042570 (data) | swarmguard.cpp | medium (3 data globals) | 1-2 h (other lane) |
| 2 | `[YieldRefuseDiag] Enabled` | 1 | key forced 0 (EA SKIP line) | SKIP (bytes checked on 1.67 only) | 1: 0xE593B7 (unique) | yieldrefuse.cpp | medium (mid-function block; its `push` operand is a per-build data address) | 30-60 min (other lane) |
| 3 | `[Fixes] ExitHookDiag` (and ExitStaleHooks, off) | 1 | **kept 1** (silent: EA asi has no code) | SKIP, whole file `#ifndef TS3A_TABLE` | 0 rows: 7 Steam literals, no TS3A: 0x7F10B0, 0x7F0EF0, 0x77CC00 (unique), call sites 0x7797A0, 0x7F10EF (none), IC slots 0x101E5F0, 0x1161FF8 (data) | exithooks.cpp | medium-hard (literals to TS3A first, 2 call sites without a signature) | 1.5-2 h |
| 4 | `[S3SSCompat] StaleWriteGuard` | 1 | kept | partial: stale write skipped, not redirected (`kS3cRedirect` false on EA) | 0 rows: WorldManager+0xEC not verified on 1.69 | s3sscompat.cpp:38 | medium (struct offset) | 30-60 min |
| 5 | `[Crash] HeapCall` | 1 | kept | partial: no "in GC heap sect N" tag, Apex lamp AV site not counted | 3: 0x656277 (unique); 0x11F2FC0, 0x122D714 (data: GC_n_heap_sects, GC_heap_sects) | heapcall.cpp:33-35 | medium (Boehm globals by xref) | 45 min |
| 6 | `[AutShadow] Satb` (=2) cold park | 1 (Satb 2) | kept | partial: cold park SKIPs, cold call runs unparked as before docs/206 §18 | 6: 0xD79EF0, 0xD79F50 (unique); 0x11F4130, 0x11F43E4, 0x11F4574, 0x11F45A0 (data: Mono locks) | satb.cpp:1477, 1913 | medium (Mono lock globals by xref) | 1 h |

Not gaps (checked): `[EaCrashFixes] SlaveUnlink` / `DeadSlaveTrip` / `VbFreeDelayMs` / `VbOwnerDelay` run on EA (rows mapped since
ea169-parity-a; their `EA_SKIP_KEYS` texts are gone from the sources, so the rc ini keeps them on) [verified eafix.cpp:955, 1002-1006,
1123-1151]. `[MonoThread]`, `[MonoJit]`, `[SaveWrite]`, `[GC]` have EA-only branches that do the same job with the build's own bytes
(monothread-m5.cpp:321, 545; monojit.cpp:32; savewrite.cpp:546; gcgrow.cpp:255). Apex FastMemory bit cleared on EA (userdiag.cpp:984)
is Apex's own Steam-only patch, not ours.

## 3. Gap table: features default off on Steam

| # | feature (section / key) | Steam | EA rc | zero rows | owner file | difficulty | estimate |
|---|---|---|---|---|---|---|---|
| 7 | `[StallWatch] Enabled` | 0 | zeroed | 1: 0xD82110 (unique; end of MonoScriptHost_Simulate, start 0xD81840 mapped) | stallwatch.cpp:31 | easy | 20 min |
| 8 | `[Diag] TaskSeam` (+ NonSimSplit, needs it) | 0 | key forced 0 (KEY_ADDRS) | 4: 0xD748C2, 0xD80D14, 0xE6F720, 0xEA1090 (unique) | taskseam.cpp:23, 259 | easy | 30 min |
| 9 | `[MonoDiag] YieldDiag` | 0 | zeroed | 2: 0xE535E0, 0xE5404D (unique) | yielddiag.cpp:20 | easy | 30 min |
| 10 | `[Startup] DxDiagCache` | 0 | zeroed | 1: 0x612640 (unique) | dxdiagcache.cpp:63 | easy | 20 min |
| 11 | `[RouteSpeed] NeighbourMemo(All)` | 0 | zeroed | 2: 0x61BCE0, 0x66B9C0 (unique) | routespeed.cpp:175 | easy | 30 min |
| 12 | `[ConnRoomsRO] Enabled` | 0 | zeroed | 2: 0x63DCB0, 0x792A55 (unique) | connro.cpp:48 | easy | 30 min |
| 13 | `[EditPathRO] Enabled` | 0 | zeroed | 2: 0x85F5A0, 0x85FFC2 (unique) | epro.cpp:262 | easy | 30 min |
| 14 | `[RouteAsync] PlanEndLend` | 0 | kept 0 (silent SKIP) | 1: 0x760DE6 (unique; return address in Route_PlanCommon) | tailunlock.cpp:165 | easy | 20 min |
| 15 | `[EaCrashFixes] KeepOptionsOnGpuChange` | 0 | kept 0 (silent SKIP) | 0 rows: `TS3A_PICK` EA value 0, site 0x58E4AF (unique) | keepopts.cpp:92 | easy | 20 min |
| 16 | `[WorldPrecompute] SmoothCut` | 0 | kept 0 (silent SKIP) | 0: both rows mapped (0x64E380, 0x663B20); the `ts3a_noaddr` stand-down is stale [inferred] | smoothcut.cpp:165 | easy (bytes check, drop stand-down) | 20-30 min |
| 17 | `[Rewind] PoolPark` (test-only) | 0 | kept 0 (silent SKIP) | 0: 0x4E1DF0 mapped, site +0xFE (0x4E1EEE unique) not checked | ts3native.cpp:6958 | easy | 20 min |
| 18 | `[ResourceCache] TrimAfterCleanup / TrimEveryMin` | 0 | keys forced 0 (KEY_ADDRS) | 1: 0xFFE2F0 (data) | rctrim.cpp:121 | medium | 30-60 min |
| 19 | `[EaCrashFixes] LotLevelPastEnd` | 0 | key forced 0 | 2: 0xAB70B0 (unique); 0x10652D4 (data) | eafix.cpp:534 | medium | 45 min |
| 20 | `[EaCrashFixes] FglStaleObject` | 0 | key forced 0 | 3: 0xB11A95, 0xB11A9C (unique); 0xB11ABF (none) | wastar.cpp:594 | medium | 45 min |
| 21 | `[RouteAsync] FbApplyLog` | 0 | key forced 0 | 2: 0xC68960 (unique); 0x631A60 (none) | ts3native.cpp:6597 | medium | 45-60 min |
| 22 | `[RouteAsync] CandidateCut / WaterGoalCheck`, `[RouteJobPhases] CandidateSplit` | 0 | kept 0 (silent SKIP) | 12 (no trailer): 0x6443A0, 0x650D80, 0x65BC20, 0x65DF90, 0x65EF77, 0x65F3DF, 0x65F420, 0x65F736, 0x65FA13, 0x65FB5A, 0x65FC9C (unique); 0x654CC0 (none) | plancand.cpp:66, 95, 552 | medium (return addresses) | 1-2 h |
| 23 | `[PlaceTestRO] Enabled` | 0 | zeroed | 8: 0x669BE0, 0x669C30, 0x669CB0, 0x66A040, 0x67C070, 0xB41120 (unique); 0xFEE118, 0xFEE3C0 (data) | placero.cpp:256 | medium | 1 h |
| 24 | `[CrashForensics] VbGuard` | 0 | key forced 0 (EA_SKIP_KEYS) | 0 rows: `#ifndef` literals 0x60F020 (mapped), 0x619E10 (unique), 0x619F10 (none), 0xA84D2E, 0xA891CA (mapped); vtable 0xFF39F8 (data) | crashfx.cpp:545, 732 | medium | 1 h |
| 25 | `[CrashForensics] Enabled / Light`: pure-call dump, known-vtable list | 0 | kept | 2: 0x58D996 (unique, no trailer, ts3native.cpp:559), 0x847503 (unique, no trailer, crashfx.cpp:239); `kCfKnownVt` 8 Steam vtables (`#ifndef`, data) | ts3native.cpp, crashfx.cpp:1361 | medium | 45 min |
| 26 | `[Crash2Diag] Enabled` | 0 | zeroed | 12: 0x74FC30, 0x750400, 0x751450, 0x756EAE, 0x7646F8 (unique); 0x74A830, 0x756FB8 (none); 0x1004148, 0x10041C8, 0x100421C, 0x100423C, 0x100425C (data) | c2diag.cpp:17-23, 119 | hard (2 none, 5 data) | 2 h |
| 27 | `[FglProf]`, `[FglFacing]`, `[FglMemo]`, `[FglInside]` | 0 | zeroed (4 sections) | 30: 23 unique, 6 none (0xB4617F, 0xB461BE, 0xB4620A, 0xB46249, 0xB462B7, 0xB4756D), 1 data (0x11835D4); 0x869360 has an inferred EA candidate (docs/51 I-604-8) | fglprof.cpp:34 | hard (many mid-function sites) | 2-3 h |
| 28 | `[WaterGrid] Prof / Diff / Par / ParWorkers` | 0 | zeroed | 30: 26 unique, 2 none (0x672440, 0x673316), 2 data (0x1183538, 0x118353C); plus the `#ifndef TS3A_TABLE` block (watergrid.cpp:36) | watergrid.cpp | hard (whole Steam-only block, inner call sites) | 3-4 h |
| 29 | `[HostMapIterFix] TestRehash` (repro only) | 0 | kept 0 (runtime 0 check) | 1: 0xD72170 (none, no trailer) | hostmapiter.cpp:23 | medium | 30 min |
| 30 | `[ProbeSnap] Enabled / CallSites` | 0 | kept 0 (SKIP) | raw Steam site tables (vcallsites*.h), not TS3A | vcall.cpp:412 | hard | not worth it (diagnostic) |

Rows 7-30 hold the 118 default-off zero rows. The `[Fixes] ExitStaleHooks` fix (default 0)
comes with row 3.

## 4. The 134 zero rows

114 carry a `// unresolved:` trailer; one of them (0x869360) has a note before the kind; `tools/ea-ini.ts` reads that form too since 2026-12-03 (self-check case). 20 have no trailer, so `badFiles` cannot see them: every one sits
behind a run-time check (0 = skip) or a `ts3a_noaddr` stand-down, so no section is wrongly kept on [verified at the lines named]:

| file | rows without trailer | what reads them |
|---|---|---|
| plancand.cpp | 0x6443A0, 0x650D80, 0x654CC0, 0x65BC20, 0x65DF90, 0x65EF77, 0x65F3DF, 0x65F420, 0x65F736, 0x65FA13, 0x65FB5A, 0x65FC9C | candidate cut / split sites (row 22) |
| heapcall.cpp | 0x656277, 0x11F2FC0, 0x122D714 | `[Crash] HeapCall` tags (row 5) |
| ts3native.cpp | 0x58D996 | pure-call handler eip (row 25) |
| crashfx.cpp | 0x847503 | pure-call frame label (row 25) |
| tailunlock.cpp | 0x760DE6 | PlanEndLend (row 14) |
| hostmapiter.cpp | 0xD72170 | TestRehash (row 29) |
| yieldrefuse.cpp | 0xE593B7 | `[YieldRefuseDiag]` (row 2) |

Signature probe over all 134: 99 unique, 14 none, 21 in data (no signature), 0 ambiguous. By file: c2diag 5/2/5, connro 2/0/0,
crashfx 1/0/0, dxdiagcache 1/0/0, eafix 1/0/1, epro 2/0/0, fglprof 23/6/1, heapcall 1/0/2, hostmapiter 0/1/0, placero 6/0/2,
plancand 11/1/0, rctrim 0/0/1, routespeed 2/0/0, satb 2/0/4, stallwatch 1/0/0, swarmguard 3/0/3, tailunlock 1/0/0, taskseam 4/0/0,
ts3native 2/1/0, wastar 2/1/0, watergrid 26/2/2, yielddiag 2/0/0, yieldrefuse 1/0/0 (unique / none / data). The 12 Steam-only literals
(rows 3, 15, 17, 24): 9 unique, 3 none.

## 5. EA code paths that stand down (all found)

`ts3a_noaddr` is constant true in the EA asi (ts3addr.h:37), so each `if (ts3a_noaddr)` is a permanent EA stand-down, not a check:
c2diag.cpp:228, connro.cpp:236, dxdiagcache.cpp:63, eafix.cpp:534, epro.cpp:262, fglprof.cpp:554, placero.cpp:256, plancand.cpp:552,
routespeed.cpp:175, satb.cpp:1503, smoothcut.cpp:165, stallwatch.cpp:387, swarmguard.cpp:189, wastar.cpp:594. Compile-time
Steam-only blocks: crashfx.cpp:545 (VbGuard), crashfx.cpp:1361 (known vtables), exithooks.cpp:20, watergrid.cpp:36, 828, 841,
yieldrefuse.cpp:101, vcall.cpp:412, ts3native.cpp:6958 (PoolPark), ts3native.cpp:6596 (FbApplyLog), rctrim.cpp:120,
s3sscompat.cpp:38. Value 0 on EA: keepopts.cpp:92 (`TS3A_PICK`), tailunlock.cpp:269, hostmapiter.cpp:23, eafix.cpp:1138 (VbOwnerDelay
owner dtor, mapped: runs). `tools/ea-ini.ts` zeroes a key only when the SKIP text has the `([Section] Key)` form (eaSkipKeys) or is in
`EA_SKIP_KEYS`; rows 3, 14, 15, 16, 17, 22 SKIP silently (all but row 3 default 0, so the rc ini value is already 0).

## 6. ini-sections.json refresh and the rc ini diff

`tools/ini-sections.json` rebuilt from the sources (every `*.cpp` but selftest.cpp / `*-test.cpp` that names `L"<Section>"`): 15 new
sections (Crash, YieldRefuseDiag, Fixes, PkgProbe, AudioStateDup, LotHub, LaneA, WaterGrid, DoorFast, InstProbe, AnimPhase, StallWatch,
MonoDiag, Rewind, PcCheck); changed file lists: GC (+gcgate, gcmark), Compat (+s3mm), CrashForensics (+cullrace), RouteAsync (+rtsites,
taskserve), RouteEarlyOut (+lanea), MemDiag (+memaccess), GoalValidRO (-gvhits), MonoThread (+gcmark), UnseenProbe (+unseenanim,
unseenband), UnseenRootMotion (+unseenanim), MonoFast (+mintpairs), EaCrashFixes (+cullrace, keepopts, saveframes), Diag (+nonsim).
AdaptDiag (no ini section) and ImageGuard (EA_ADD) stay. False-positive review: every new file in a section's list was checked against
the flagged files; only two needed a rule:
- `IGNORE_FILE Rewind: dxdiagcache.cpp`: that file reads only `[Rewind] Park` (dxdiagcache.cpp:60, test-only); its unresolved row
  0x612640 is `[Startup] DxDiagCache`'s.
- `KEY_ADDRS "Diag.TaskSeam"` (taskseam.cpp's 4 rows): they serve TaskSeam only; `[Diag] ModTime` (modtime.cpp, clean) no longer
  loses its values, NonSimSplit SKIPs by itself without TaskSeam (nonsim.cpp:265).
`tools/ea-ini.ts` now throws when an ini section (EA_ADD included) has no map entry (except EA_ONLY), with a self-check case.

rc ini diff vs dev/master (`ALLOW="Decompress OptsInit WaterJps HostMapIterFix" ALLOW_ON="FootprintIndex LotSinCos ImageGuard"`; the
test ini has the same lines, the minimal ini is unchanged):
- `[StallWatch]` StallS 5->0, EveryS 10->0, Lines 6->0, StackKB 8->0, Frames 24->0: section now mapped, stallwatch.cpp has unresolved
  row 0xD82110 (the EA asi SKIPs it anyway; Enabled was 0 already).
- `[Diag]` no change: the section is no longer zeroed for taskseam.cpp (only TaskSeam, 0 anyway), but ModTimeHz is held 0 by
  `RC_ZERO_KEYS` (2026-12-03) until an EA run covers `[Diag] ModTime`; that run lifts the hold (ships the Steam 10).
- `[WaterGrid]`, `[MonoDiag]` now zeroed (all keys 0 in the Steam ini: no line changes). `[Rewind]` kept (IGNORE_FILE).
Before the refresh the 15 unmapped sections counted as clean; only these four had a flagged file, so no other EA value changes.
rc ini sha256 after the refresh: e35b1366d81d4dbd54ebe36b3679a5125a429f5cd38a37873b7109f3d8a95c71 (dev/master 110b6ac8e: 2ee69766...4fbd71).

## 7. Open questions

- Row 16 (`[WorldPrecompute] SmoothCut`): is the stand-down stale or deliberate (no EA byte check yet)? docs/676 does not say.
- Rows 3, 22, 25, 29: should `tools/ea-ini.ts` also read silent SKIPs (no `([Section] Key)` text)? Only row 3 changes a shipped value.
- Row 4: WorldManager+0xEC on 1.69 needs a static read of the EA WorldManager layout (S3SS writes it on both builds?).
- Whether parity needs the diagnostics in §3 (rows 7-13, 25-30) at all, or only the fixes (rows 15, 19, 20) and the routing ones.

## 8. Every ini section (generated)

Steam = `native/ts3native/ts3native.ini` with `EA_ADD`; EA rc = `node tools/ea-ini.ts` with the build.yml ALLOW / ALLOW_ON lists.

| section | Steam Enabled | EA rc | keys that differ on EA (Steam -> EA) | why |
|---|---|---|---|---|
| [GC] | 1 | kept | - | - |
| [Compat] | - | kept | - | - |
| [ThreadStack] | 1 | kept, key(s) changed | Skip 0x76B470->0x76C360 | Skip: EA_SET |
| [Watchpoint] | 0 | kept | - | - |
| [Crash] | - | kept | - | - |
| [CrashForensics] | 0 | kept | - | - |
| [RouteCache] | 0 | kept | - | - |
| [RouteWorker] | 0 | kept | - | - |
| [RouteAsync] | 1 | kept | - | - |
| [RouteBudget] | 0 | kept | - | - |
| [RouteJobPhases] | 0 | kept | - | - |
| [GoalGen] | - | kept | - | - |
| [CellMemoProbe] | 0 | kept | - | - |
| [RouteSpeed] | - | zeroed | - | routespeed.cpp (unresolved row) |
| [WorldPrecompute] | - | kept | - | - |
| [RouteEarlyOut] | 0 | kept | - | - |
| [SaveWrite] | 1 | kept | - | - |
| [Decompress] | 1 | kept | - | - |
| [Alloc] | 0 | kept | - | - |
| [WaterJps] | 1 | kept | - | - |
| [SaveFlush] | 0 | kept | - | - |
| [SaveSlim] | 0 | kept | - | - |
| [UserDiag] | 1 | kept | - | - |
| [MemDiag] | 0 | kept | - | - |
| [CasTrim] | - | kept | - | - |
| [UafCheck] | 0 | kept | - | - |
| [SlotGuard] | 0 | kept | - | - |
| [Float5Free] | 0 | kept | - | - |
| [Float5Sticky] | 0 | kept | - | - |
| [Float5Watch] | 0 | kept | - | - |
| [Crash2Diag] | 0 | zeroed | MaxLines 200->0 | c2diag.cpp (unresolved row) |
| [YieldRefuseDiag] | 1 | kept, key(s) changed | Enabled 1->0 | Enabled: EA SKIP line |
| [MonoSigGuard] | 1 | kept | - | - |
| [Fixes] | - | kept | - | - |
| [HostMapIterFix] | 1 | kept | - | - |
| [S3SSCompat] | - | kept | - | - |
| [PkgLock] | - | kept | - | - |
| [PkgProbe] | 0 | kept | - | - |
| [AudioStateDup] | 0 | kept | - | - |
| [LotPool] | - | kept | - | - |
| [Compaction] | 0 | kept | - | - |
| [SaveCompress] | 0 | kept | - | - |
| [FootprintIndex] | 0 | kept | - | - |
| [HeightCache] | 0 | kept | - | - |
| [TerrainGrave] | 0 | kept | - | - |
| [GcThreadCheck] | 0 | kept | - | - |
| [GcRootCheck] | 0 | kept | - | - |
| [ArenaGuard] | 0 | kept | - | - |
| [IcLockCheck] | 0 | kept | - | - |
| [EqualsFast] | 1 | kept | - | - |
| [RouteGate] | 1 | kept | - | - |
| [Discourage] | 1 | kept | - | - |
| [LotRemoveGuard] | 1 | kept | - | - |
| [SteerRO] | 1 | kept | - | - |
| [FpRebuildLock] | 0 | kept | - | - |
| [LotFrontDoorRO] | 1 | kept | - | - |
| [ObstructedRO] | 1 | kept | - | - |
| [AvoidRO] | 1 | kept | - | - |
| [RouteToObjRO] | 1 | kept | - | - |
| [PlacementRO] | 1 | kept | - | - |
| [FootstepRO] | 1 | kept | - | - |
| [PlaceTestRO] | 0 | zeroed | Mode 1->0 | placero.cpp (unresolved row) |
| [FglProf] | 0 | zeroed | LogMs 50->0, LinesPerMin 30->0, Frames 8->0 | fglprof.cpp (unresolved row) |
| [FglFacing] | 0 | zeroed | Mode 1->0 | fglprof.cpp (unresolved row) |
| [FglMemo] | 0 | zeroed | Mode 1->0, GapMs 20->0, MaxMs 3000->0 | fglprof.cpp (unresolved row) |
| [FglInside] | 0 | zeroed | Mode 1->0 | fglprof.cpp (unresolved row) |
| [EditPathRO] | 0 | zeroed | Mode 1->0 | epro.cpp (unresolved row) |
| [ConnRoomsRO] | 0 | zeroed | Mode 1->0 | connro.cpp (unresolved row) |
| [GoalValidRO] | 1 | kept | - | - |
| [IdleCheckRO] | 1 | kept | - | - |
| [MovedWaits] | 0 | kept | - | - |
| [SlotEnabledRO] | 1 | kept | - | - |
| [Gate0RO] | 1 | kept | - | - |
| [ProbeP1b] | 0 | kept | - | - |
| [LocoWindow] | 0 | kept | - | - |
| [ProbeP10] | 0 | kept | - | - |
| [MonoThread] | 1 | kept | - | - |
| [LotHub] | 1 | kept | - | - |
| [LaneA] | - | kept | - | - |
| [LotStream] | 0 | kept | - | - |
| [Verify] | 0 | kept | - | - |
| [JobQueue] | 0 | kept | - | - |
| [D3DMultithreaded] | 0 | kept | - | - |
| [LotSinCos] | 0 | kept | - | - |
| [IdCache] | 0 | kept | - | - |
| [ProbeSnap] | 0 | kept | - | - |
| [ProbeValues] | 0 | kept | - | - |
| [LoadProf] | 0 | kept | - | - |
| [WaterGrid] | - | zeroed | - | watergrid.cpp (unresolved row) |
| [RouteSnap] | 1 | kept | - | - |
| [DoorFast] | - | kept | - | - |
| [OptsInit] | 1 | kept | - | - |
| [HitchAttr] | 0 | kept | - | - |
| [InstProbe] | 0 | kept | - | - |
| [UnseenProbe] | 0 | kept | - | - |
| [UnseenThrottle] | 0 | kept | - | - |
| [UnseenFallback] | 1 | kept | - | - |
| [UnseenGhost] | 0 | kept | - | - |
| [UnseenAnim] | 1 | kept | - | - |
| [AnimPhase] | 0 | kept | - | - |
| [StallWatch] | 0 | zeroed | StallS 5->0, EveryS 10->0, Lines 6->0, StackKB 8->0, Frames 24->0 | stallwatch.cpp (unresolved row) |
| [UnseenRootMotion] | 0 | kept | - | - |
| [UnseenTable] | 1 | kept | - | - |
| [UnseenCost] | 0 | kept | - | - |
| [PlanRepeat] | 0 | kept | - | - |
| [MintFuse] | - | kept | - | - |
| [MonoFast] | - | kept | - | - |
| [MonoDiag] | - | zeroed | - | yielddiag.cpp (unresolved row) |
| [MonoJit] | 1 | kept | - | - |
| [Binder] | - | kept | - | - |
| [AutShadow] | 1 | kept | - | - |
| [WorldImage] | 0 | kept | - | - |
| [CrashReport] | 0 | kept | - | - |
| [P6Waits] | 0 | kept | - | - |
| [ResourceCache] | - | kept | - | - |
| [EaCrashFixes] | - | kept | - | - |
| [IlPatch] | 1 | kept | - | - |
| [GcGrowLog] | 0 | kept | - | - |
| [LauncherFix] | 1 | kept | - | - |
| [ThumbStall] | 1 | kept | - | - |
| [OutfitFirst] | 1 | kept | - | - |
| [ThumbCallers] | 0 | kept | - | - |
| [SwarmGuard] | 1 | zeroed | Enabled 1->0 | swarmguard.cpp (unresolved row) |
| [Rewind] | - | kept | - | - |
| [Startup] | - | zeroed | - | dxdiagcache.cpp (unresolved row) |
| [Experimental] | - | kept | - | - |
| [Diag] | - | kept, key(s) changed | ModTimeHz 10->0 | ModTimeHz: RC_ZERO_KEYS hold until an EA run covers ModTime |
| [PcCheck] | 1 | kept | - | - |
| [ImageGuard] | 0 | kept | - | - |

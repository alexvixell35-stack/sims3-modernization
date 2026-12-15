# 393. Clouding test audit: mutation kill rate per module (2026-12-08)

Goal (Rodney 2026-12-08): more unit tests for clouding, judged by **mutation kill rate** instead of line coverage. This doc is part A: the compile gate, the inventory and the kill-rate baseline. No lane code was edited. Part B (new tests) belongs to the parallel test agents.

## 1. Compile gate (done)

`node tools/selftest-all.ts` now starts with a compile gate (default on, `--no-compile` skips it, `--ci` and `--list` skip it):
- ts3fixes: `tools/setup/build-fixes.ts` with `TS3_BUILD_DIR` = a temp dir (15-25 s). Nothing is written to `build/` and nothing is registered in `builds.json`.
- ts3native: `cl /c ts3native.cpp` and `cl /c selftest.cpp` into the same temp dir (about 10 + 30 s). `selftest.cpp` is in the gate on purpose, see 1.1.
- A compiler error prints its last 40 lines, the run exits 1, and no self-check runs. Without `game-copy/assemblies` or Visual Studio the matching step prints SKIP.

Why: lane S1b passed its selftests (they compile a `*Core.cs` copy, not the whole DLL) but did not compile (CS1503 in TripStage.cs).

### 1.1 First catch [verified]
At the integration tip `test/clouding-census-cache-1208` (33ecfec73) `native/ts3native/selftest.cpp` does **not compile**: the merge of `perf/s2-scans-1208` (a42daea72) dropped the closing `    }` of the docs/384 4.1 r2k "destroy ring" block in `clouded-test.h` (after `g_clDrOn = false, g_clDrOrig = NULL, g_clLive = live0;`). Every later block nests inside it, cl reports C2267 at `modtime-test.h(4)`. Both parent branches balance (42/42 and 29/29 braces). The merger must restore the line; I patched it only in my scratch tree to be able to run the native mutants.

## 2. Method

Tools (new, `tools/`):
- `mutate-clouding.ts`: mutates one `mods/ts3fixes/src/*.cs` file at a time, runs every selftest that compiles that file (`tools/selftest/<dir>/run.ts`) and counts a mutant killed when one fails. Mutants: comparison flip, `&&`/`||` swap, `return true/false` flip, off-by-one on an int literal in a condition, and `drop-hh-branch` (an `if` whose condition mentions household / selected / exempt / unknown becomes `if (false)`). Seeded sample (one per operator first), mutants that do not compile or time out count as neither killed nor survived. `--maxtests k` cuts a file shared by many tests to k (assert-rich census / identity / recloud first): a lower bound.
- `mutate-clouding-native.ts`: the same for `native/ts3native/clouded*.cpp/.inl`; builds `selftest.cpp` (about 40 s) and runs `selftest.exe --clouded`.
- Runs were done on scratch trees at the tips below, not on master.

Tips read (base of the inventory; master has none of the clouding lanes, every branch is 300-400 commits ahead):

| Branch | Tip | In the integration tip? |
|---|---|---|
| test/clouding-census-cache-1208 (integration of S1a, S2, S3 r2, N1, identity, fx-onlist, slice-outside, create-slice, far-desim swap) | 33ecfec73 | base |
| test/clouding-gates-1208 | dfa605681 | no: adds CloudedTeleportGate(+Core), tests `tpgate`, `cloudinggates` (mutated on its own tree) |
| bugfix/bp-recloud-start-1208 | 75d84c4e0 | no: edits Born / Core / Fingerprint / Recloud / Replay |
| feature/saveload-born-cloud-1208 | 914b04e98 | no: adds CloudedSaveLoad.cs (no selftest) |
| feature/clouded-teleport-gate-1207 | da373cfeb | no (older copy of the gates lane) |
| feature/farsim-mod-compat-1207 | 87ec33652 | no |

## 3. Inventory and kill-rate baseline

Columns: lines; number of household / IsActive / Selected mentions (hh); selftests that compile the file; kill rate (killed / valid mutants sampled). `*Core.cs` = pure logic compiled by a selftest. The other files are the shells: they call the game and are compiled by tests only as part of a source-shape check, and none of them can run offline.

| Module | Lines | hh | Selftests compiling it | Killed |
|---|---|---|---|---|
| CloudedBorn.cs | 2094 | 73 | cloudedcensus | 0/4 (0%) |
| CloudedBornScript.cs | 215 | 1 | none | n/a |
| CloudedBornUrn.cs | 324 | 5 | none | n/a |
| CloudedCatchUp.cs | 245 | 13 | cloudedcensus | 0/5 (0%) |
| CloudedCensus.cs | 446 | 22 | cloudedcensus | 0/4 (0%) |
| CloudedCore.cs | 1676 | 89 | cloudedcensus, rhhousehold, rhlive | 5/5 (100%) |
| CloudedCreate.cs | 232 | 2 | cloudedspawngate | 0/5 (0%) |
| CloudedDayReplay.cs | 182 | 12 | cloudedcensus | 3/5 (60%) |
| CloudedFingerprint.cs | 195 | 0 | cloudeds2 | 0/5 (0%) |
| CloudedGeneric.cs | 300 | 9 | cloudedcensus | 1/5 (20%) |
| CloudedHouseboats.cs | 195 | 21 | cloudedcensus, cloudedhouseboats | 0/5 (0%) |
| CloudedHouseboatsCore.cs | 85 | 15 | cloudedcensus, cloudedhouseboats | 5/5 (100%) |
| CloudedHousehold.cs | 317 | 51 | cloudedhousehold, cloudedsliced | 0/5 (0%) |
| CloudedHouseholdCore.cs | 54 | 13 | cloudedhousehold | 3/5 (60%) |
| CloudedIdentity.cs | 537 | 9 | cloudedcensus | 0/4 (0%) |
| CloudedIdentityCore.cs | 342 | 18 | none | n/a |
| CloudedIdentityUrn.cs | 439 | 14 | none | n/a |
| CloudedMapTag.cs | 752 | 7 | cloudeds2, maptag | 0/5 (0%) |
| CloudedMapTagCore.cs | 80 | 1 | maptag | 5/5 (100%) |
| CloudedModPlaced.cs | 209 | 16 | cloudedmodplaced | 1/5 (20%) |
| CloudedModPlacedCore.cs | 64 | 11 | cloudedmodplaced | 4/5 (80%) |
| CloudedPageInSeam.cs | 51 | 0 | cloudedpreload | 0/5 (0%) |
| CloudedPreload.cs | 285 | 8 | cloudedpreload | 2/5 (40%) |
| CloudedPreloadCore.cs | 57 | 4 | cloudedpreload | 3/5 (60%) |
| CloudedProxy.cs | 314 | 22 | rhhousehold, rhlive | 0/5 (0%) |
| CloudedRabbitHoleHousehold.cs | 1286 | 48 | rhhousehold | 0/5 (0%) |
| CloudedRabbitHoleLive.cs | 358 | 19 | maptag, rhhousehold, rhlive | 0/5 (0%) |
| CloudedRecloud.cs | 2194 | 75 | cloudedcensus | 0/4 (0%) |
| CloudedRecloudUnit.cs | 217 | 21 | cloudedhouseboats | 0/5 (0%) |
| CloudedReplay.cs | 721 | 19 | cloudedcensus | 0/4 (0%) |
| CloudedRhAway.cs | 121 | 10 | rhquery | 0/5 (0%) |
| CloudedRhHhProSports.cs | 109 | 5 | rhhousehold | 0/5 (0%) |
| CloudedRhHouseholdCore.cs | 139 | 18 | rhhousehold | 4/5 (80%) |
| CloudedRhLiveCore.cs | 62 | 8 | rhlive | 3/5 (60%) |
| CloudedRhQuery.cs | 541 | 2 | maptag, rhquery | 0/5 (0%) |
| CloudedRhQueryCore.cs | 124 | 1 | rhquery | 5/5 (100%) |
| CloudedSaveAll.cs | 143 | 1 | savecomplete | 0/5 (0%) |
| CloudedSliced.cs | 546 | 21 | cloudedsliced | 0/5 (0%) |
| CloudedSlicedCore.cs | 118 | 6 | cloudedsliced | 3/5 (60%) |
| CloudedSpawnGate.cs | 319 | 5 | cloudedspawngate | 0/5 (0%) |
| CloudedSpawnGateCheck.cs | 230 | 14 | cloudedspawngate | 0/5 (0%) |
| CloudedSpawnGateCore.cs | 90 | 5 | cloudedspawngate | 5/5 (100%) |
| CloudedSpecial.cs | 391 | 3 | cloudedcensus | 0/5 (0%) |
| CloudedTeleportGate.cs |  |  | cloudinggates, tpgate | 2/6 (33%) |
| CloudedTeleportGateCore.cs |  |  | cloudinggates, tpgate | 5/6 (83%) |
| CloudedTimeStatue.cs | 331 | 2 | cloudedtimestatue | 0/5 (0%) |
| CloudedTimeStatueCore.cs | 55 | 1 | cloudedtimestatue | 5/5 (100%) |
| CloudedTomb.cs | 153 | 6 | cloudedcensus | 0/5 (0%) |
| CloudedVenueType.cs | 121 | 0 | cloudedcensus | 2/5 (40%) |
| CloudedVenues.cs | 263 | 13 | cloudedcensus, cloudedsliced, cloudedspawngate | 0/5 (0%) |
| CloudedWorldTypes.cs | 397 | 7 | cloudedcensus, cloudedtimestatue, cloudedworldtypes | 0/5 (0%) |
| CloudedWorldTypesCore.cs | 92 | 1 | cloudedcensus, cloudedtimestatue, cloudedworldtypes | 5/5 (100%) |
| FarSimLiveCore.cs | 68 | 0 | farsimlive | 4/5 (80%) |
| FarSimModel.cs | 885 | 11 | farreplay, farsim, farsimlive | 4/5 (80%) |
| FarSimNraasCore.cs | 54 | 3 | farsimnraas | 5/5 (100%) |
| FarSimOwnCore.cs | 112 | 2 | farsimown, farsimpark, farsimring | 4/5 (80%) |
| FarSimPark.cs | 497 | 4 | unloaddesim | 0/5 (0%) |
| FarSimParkCore.cs | 189 | 1 | farsimpark | 3/5 (60%) |
| FarSimRecord.cs | 411 | 0 | farreplay | 2/5 (40%) |
| FarSimRingCore.cs | 178 | 0 | farsimring | 4/5 (80%) |
| FarSimT4.cs | 377 | 18 | farsimt4 | 0/5 (0%) |
| FarSimT4Core.cs | 120 | 5 | farsimt4 | 4/5 (80%) |
| FarSimVisitCore.cs | 86 | 1 | farsimvisit | 5/5 (100%) |
| RecloudCore.cs | 647 | 19 | recloud | 4/5 (80%) |
| TripStageCore.cs | 101 | 1 | tripstage | 4/6 (67%) |
| UnloadDesim.cs | 342 | 13 | unloaddesim | 0/5 (0%) |
| UnloadDesimCore.cs | 92 | 13 | rhhousehold, rhlive, unloaddesim | 6/6 (100%) |

Total sampled: 120/314; Core 103/123; shell 17/191

Reading it:
- **Core files (pure logic): about 80% killed.** The tests that compile them are real behaviour tests (asserts on decisions).
- **Shell files (the game-facing half, where the household and Sim handling is): about 10% killed.** Their tests are "rules + source shape": a regex over the code checks that a call is present, not what it decides. A mutant that flips a comparison or removes a household branch inside a shell passes every selftest.
- `CloudedBorn`, `CloudedCensus`, `CloudedRecloud`, `CloudedReplay`, `CloudedIdentity` (7000+ lines together, the state machine and the census) show 0 kills with the one census test that was run for them (`--maxtests 1`); more tests exist (identity, recloud, spawngate, sliced) and would raise it, but none checks these files' behaviour offline.
- Native (`selftest.exe --clouded`, 4 valid mutants sampled per file): see 3.1.

### 3.1 Native clouded units

| Unit | Killed | Surviving mutants (line: kind) |
|---|---|---|
| clouded.cpp | 1/4 | 1366:off-by-one: ClImpDone(id, !(rc == 0 // now != 0));; 1796:cmp!=: if (op == 8 && (!g_clMarkRhN // g_clMarkRh[g_clMarkRhN - 1; 1972:cmp<: static int __cdecl ClIcAdvKeyChar(int i, int j) { return i  |
| clouded-recskip.inl | 0/4 | 149:cmp==: if (RkHashAt(ctx, row->start, row->len, &h) && h == row->ha; 175:off-by-one: if (g_rkMode == 2 && created && RkHas(g_rkWant, g_rkWa; 66:cmp<: return i < 0 ? NULL : &g_rkRow[i];; 180:cmp!=: if (!g_rkMeasure // g_rkMode != 1 // g_rkBad) return; |
| clouded-recskip-ops.inl | 0/4 | 132:and-or: if (take && n > 0) {; 62:or-and: if (!wm // !Readable((const void*)(uintptr_t)wm, 0xB4) // C; 90:off-by-one: DWORD r = 0;; 52:cmp==: if (p[i] == 'c' && sscanf_s((const char*)p + i + 1, "%I64x % |
| clouded-sliced.inl | 2/4 | 186:off-by-one: s.onFiber = 0;; 171:or-and: if (!s.live // s.inSlice // GetCurrentFiber() != s.main) r |
| clouded-sliced-ops.inl | 0/4 | 235:off-by-one: if (AbnormalTermination()) ClLayerTeardown(s), g_clInP; 187:ret-true: return true;; 272:or-and: if ((L.on // L.rcReady) && L.id != id) return -50;; 30:cmp<=: static bool ClSlLogOk(int code) { return code == CL_SLL_BEGI |
| clouded-destroyrec.inl | 2/4 | 42:or-and: if (seq < 0 // seq >= g_clDrHead) return -1;; 42:cmp>=: if (seq < 0 // seq >= g_clDrHead) return -1; |
| clouded-stubs.inl | 0/1 | 43:or-and: if (g_clStubsOk // !g_asAddIc) return; |

Native total 5/25. Earlier mutants of the same files failed to build or hung; a hung mutant locks selftest.exe, which the tool now frees.


### 3.2 Household branch drop (targeted, `--op drop-hh-branch`)

`if (<condition naming household / selected / exempt / unknown>)` became `if (false)`. Only 4 files hold such a one-line `if`; **all 4 survive every selftest that compiles the file** [verified, mutant run]:

| File | Line | Dropped branch |
|---|---|---|
| CloudedCore.cs | 422 | `if (f.HouseholdKnown != kYes) { r.Add(... kNoHousehold : kUnknownFac...` (the must-load reasons for an unknown / non-household lot) |
| CloudedHousehold.cs | 74 | `if (CloudedHouseholdCore.SegHitsBox(...))` (household route segment crosses the lot box) |
| CloudedRabbitHoleHousehold.cs | 231 | `if (RhHhParkedOcc(c) && CloudedRhHouseholdCore.InWindow(...))` (household Sim parked in a rabbit hole in the work window) |
| FarSimT4.cs | 357 | `if (mode == "household")` |

The sampler found no other single-line household `if`: the other exemptions are inside `&&` / `||` chains and helper calls, where the generic comparison and `&&` / `||` mutants apply (shell files: 17 of 191 killed).

## 4. Inventory by family (pure vs game-needed)

| Family | Files | Pure / extractable (has a Core) | Needs the game | Offline test |
|---|---|---|---|---|
| Born, census, replay | CloudedBorn (2094 lines, 134 methods), CloudedCensus, CloudedReplay, CloudedDayReplay, CloudedCatchUp, CloudedGeneric, CloudedSpecial, CloudedTomb, CloudedVenueType, CloudedAlarmPark | CloudedCore (must-load rules, 130 methods), CloudedIdentityCore, CloudedWorldTypesCore | object / lot walks, map tags, saves | `cloudedcensus` (535-line harness), `cloudedidentity`, `cloudedindex` (pasted copy of CbIndex), `cloudeds2` |
| Re-cloud / page-in | CloudedRecloud (2194), CloudedRecloudUnit, CloudedRecloudState, CloudedSliced, CloudedPreload, CloudedPageInSeam, CloudedPageInCost, CloudedCreate | RecloudCore (57 methods), CloudedSlicedCore, CloudedPreloadCore | fibers, lot load, Mono | `recloud` (has in-test mutations), `cloudedsliced`, `cloudedpreload` |
| Household / rabbit holes | CloudedHousehold, CloudedRabbitHoleHousehold (1286), CloudedRabbitHoleLive, CloudedProxy, CloudedRhAway, CloudedRhQuery | CloudedHouseholdCore, CloudedRhHouseholdCore, CloudedRhLiveCore, CloudedRhQueryCore | Sim, household, venue objects | `cloudedhousehold`, `rhhousehold`, `rhlive`, `rhquery` |
| Spawn / venue gates | CloudedSpawnGate, CloudedSpawnGateCheck, CloudedSpawnerSweep, CloudedVenues, CloudedTeleportGate | CloudedSpawnGateCore, CloudedTeleportGateCore | spawners, lots | `cloudedspawngate`, `tpgate`, `cloudinggates` (gates branch only) |
| Far-Sim / desim | FarSimShadow (927), FarSimPark, FarSimT4, FarSimVisit, FarSimRing, FarSimLive, FarSimOwn, FarSimCorrect, UnloadDesim | FarSimModel (885 lines, game-independent), FarSim*Core, UnloadDesimCore | Sim, routing | `farsim`, `farsim*`, `unloaddesim`; FarSimShadow, FarSimCorrect, FarSimNraas: none |
| Trips | TripStage, CarTrip, BoatTrip, FieldTripAdult, UnseenVisitTrip | TripStageCore, CarTripCore, FieldTripAdultChecks | Sim, vehicles | `tripstage`, `cartrip`; BoatTrip, FieldTripAdult, UnseenVisitTrip: none |
| Houseboats, time statue, map tag, world types | CloudedHouseboats, CloudedTimeStatue, CloudedMapTag, CloudedWorldTypes, CloudedModPlaced | the matching `*Core` | game objects | the matching selftest (`cloudedhouseboats`, ...) |
| Native | clouded.cpp (2375 lines), clouded-recskip(.ops).inl, clouded-sliced(.ops).inl, clouded-destroyrec.inl, clouded-stubs.inl | list / manifest parse, skip decision on synthetic lot memory, id draw | game memory, fibers | `clouded-test.h` (`selftest.exe --clouded`) + `clouded-sliced-test.h` |
| No selftest at all | CloudedSaveLoad (saveload branch), CloudedSaveAll (shape only), CloudedHolderCheck, CloudedCost, CloudedTimePortal, CloudedWeatherStone, CloudedShell, CloudedSpawnerSweep, FarSimShadow, FarSimCorrect, BoatTrip, FieldTripAdult, UnseenVisitTrip | | | |

## 5. Top gaps, ranked by risk

Totals [verified, mutant run on the tips above, 5-6 valid mutants per file]: Core files 103 of 123 killed (84%); shell files 17 of 191 (9%); native 5 of 25 (20%).

1. **Household / selected-Sim exemptions in the shells are unguarded** (risk: a household Sim changed). Dropping the household branch survives in CloudedCore.cs:422, CloudedHousehold.cs:74, CloudedRabbitHoleHousehold.cs:231, FarSimT4.cs:357; the shells CloudedHousehold, CloudedHouseboats, CloudedRecloudUnit, CloudedRabbitHoleHousehold, CloudedRabbitHoleLive, CloudedProxy, FarSimT4, UnloadDesim, FarSimPark all show 0 kills. Fix: move each exemption decision into a Core (inputs: household / selected / scope enum, unknown = household) and assert the table, including unknown scope.
2. **State transitions of the page-in / re-cloud machine**: CloudedRecloud.cs (2194 lines), CloudedRecloudUnit, CloudedBorn.cs (2094), CloudedReplay 0 kills; RecloudCore 4/5 (survivor: the array element-type filter `||` chain at line 614). The `recloud` harness mutates its own core only. Fix: a transition table test (state x event -> state) over RecloudCore, and a retry / abort path test (`sRcRetries`, poseEq at CloudedRecloud:1454, slice loop `&&` at 1247 survive).
3. **Census / diff**: CloudedCensus.cs (0/4: `f.ActiveLot`, `TombOrShell`, list null check survive), CloudedIdentity (0/4), CloudedDayReplay (3/5), CloudedGeneric (1/5), CloudedAlarmPark (1/5), CloudedSpecial, CloudedTomb (0/5). The 535-line census harness checks must-load rules in CloudedCore (5/5) but not the code that feeds them (the active-lot flag, the tomb flag).
4. **Caches vs full scan**: `cloudedindex` and `cloudeds2` compare a pasted copy of CbIndex / MtSweep with the old loop (good), but CloudedBorn (0/4), CloudedMapTag (0/5), CloudedFingerprint (0/5) and CloudedCreate (0/5) as shipped are not compiled by them; a broken cache key or generation compare in the shipped file passes. Fix: compile the shipped function bodies (source extraction at test time) and run the cache against the full scan on random inputs.
5. **Save / load**: CloudedSaveAll 0/5 (shape only); CloudedSaveLoad (saveload branch) has no selftest; the seam of born-skip list vs save guid (CloudedBorn:1843 `g != sCbSaveGuid`) survives.
6. **Teleport and spawn gates**: TeleportGate shell 2/6 (survivors: the far-first `&&` at line 121, the `FarState` early return at 196, the destroyed-Sim `||` at 308); TeleportGateCore 5/6 (the clamp 1..120 at line 70 and `kFarFirst` constants); CloudedSpawnGate / SpawnGateCheck / Venues / Create 0 kills while SpawnGateCore is 5/5.
7. **Pure cores with boundary survivors** (cheap, add one assert each): SlicedCore:40 (forced budget `> 0`) and :44 (`t <= frameMs`); FarSimParkCore:47 / :120 (`WakeAt >= 0` boundary); FarSimLiveCore:51 (replay day loop bound); FarSimRingCore:88 (clamp at 1); FarSimOwnCore:41 (`return true`); FarSimT4Core:87 (`ok && HasSim`); TripStageCore:30 (`kStageMaxEntry`) and :95 (`w > sumW`); UnloadDesimCore is 6/6 with its own test `unloaddesim` and only 1/5 when that test is left out (a `--maxtests` run), so keep it in every chain.
8. **Far-Sim shells with no selftest**: FarSimShadow (927 lines, 51 household mentions), FarSimCorrect (28), BoatTrip, FieldTripAdult, UnseenVisitTrip, CloudedHolderCheck, CloudedTimePortal (13 household mentions), CloudedSpawnerSweep.
9. **Native clouded.cpp / recskip / sliced-ops**: 5 of 25 killed. Survivors include the re-cloud veto (`ClImpDone` argument, line 1366), the rabbit-hole mark guard (1796), the recskip hash match (149), the want-list guard (175), the sliced teardown (`g_clInPageIn = 0` after an abnormal end, sliced-ops:235) and the `-50` busy refusal (272). `selftest.exe --clouded` checks the happy paths.
10. **The integration tip did not compile its native tests** (section 1.1): no test ran for native at that tip. The gate now compiles `selftest.cpp`.

Caveats: files shared by many tests were run with `--maxtests` 1-3 (census, identity, recloud first), so their rates are lower bounds; a kill by a source-shape regex counts like a behaviour kill (the harnesses `cloudedhousehold`, `cloudedpreload`, `unloaddesim` print "rules + source shape"; the kill list per test was not recorded); mutant text is sampled, not exhaustive.

## 6. Next (part B hand-off)
1. Merger: restore the lost `}` in `clouded-test.h`; run `node tools/selftest-all.ts` (gate on) on the merged tree.
2. Test agents: extract the household / selected / unknown-scope decisions of the shells into `*Core.cs` (the pattern of CloudedHouseholdCore) and test them with the mutants listed in 3.2 and 5 as the acceptance bar: re-run `node tools/mutate-clouding.ts --tree <tree> --only <file>`, target a kill rate of 80% or more on every file that holds a household exemption.
3. Native: the `--clouded` check kills about a third of the mutants of `clouded.cpp`; add decision-table checks for the recskip hash / want-list path and the sliced fiber teardown.

## 7. Bugs found by part B (test agent, 2026-12-08)
1. **CloudedSaveAll refused lots never counted or logged** [verified, read in CloudedSaveAll.cs `ScStep`]: the `else { sScRefused++; DiagLine("clouded-savecomplete: stays in lot=...") }` branch sat after a `//` comment on the same line, so it was comment text. A lot whose re-cloud after a save was refused or failed was not counted in `refused=` and had no `stays in` line; the summary line under-reported. Fixed by moving the branch to its own line; diagnostics only (no game state changed). Pinned in `tools/selftest/savecomplete`.
2. **Houseboat unit re-cloud paged the houseboat lot out and in for up to 60 s** [verified, read in CloudedRecloudUnit.cs and CloudedRecloud.cs; not seen in a run]. Behaviour change without a switch, waits for Rodney's review. *Old:* both unit halves treated only `desim in flight` as a retry. When the port lot's `RcOut` answered `route cancel in flight N (retry)` (docs/370 §11.9, an NPC route over the port lot being cancelled), the unit read it as a refusal: it paged the houseboat lot back in (`CbPageIn(.., "unit port refused")`), counted `kRcUnitRefused` and returned a line that still held `in flight`, so `RcStep` reran the whole op one retry gap later: the houseboat lot went out again, the port refused again, the houseboat lot came back in, until the 60 s window ended. A route cancel on the houseboat lot itself was also counted as a refused unit on every retry. *New:* both halves retry on any ` in flight` answer (the rule `RcStep` uses): the houseboat lot stays out while the port retries, and is paged back in only when the port refuses for another reason or the unit retry window (`kUnitRetryUs`, 55 s) ends; retries are not counted as refusals. Household, selected-Sim and unknown-scope rules are untouched (they live in `RcOut` / `RecloudDecide`). Pinned in `tools/selftest/recloud` (state test + call-site pin). Needs a correctness queue on a houseboat world before merge.

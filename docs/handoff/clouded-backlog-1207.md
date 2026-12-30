# Handoff: clouded backlog, what is really still open (2026-12-07)

Rodney 12-07: build every parked or unbuilt clouding item, except the Apex settings PR (docs/381). This sorts the 12-05 items by code, not by what PLAN.md says (many PLAN lines are stale: "NOT BUILT" / "not on master" for work that has since landed).

## How it was checked
- Item list: `node tools/open-items.ts --topic "cloud|page-in|spawn|sliced|holder|born|reader proxy|recloud|re-cloud|venue|rabbit" --status "NOT-BUILT|PARKED|NOT-RUN|OPEN"` gave 49 hits (33 NOT-RUN, 10 NOT-BUILT, 5 PARKED, 1 OPEN).
- New flag `--branch-state [--base <ref>]` (branch `feature/orchestrator-code-tools-1207` @ ac746d9f2, self-tested): for every branch named in an item it prints tip, `MERGED` (ancestor of base) or `UNMERGED+<ahead>`, or `MISSING`. Run with `--base merge/clouded-1207` it shows what the merge round already holds.
- Code presence: `git grep` for the switch or symbol on `master` and on `merge/clouded-1207`; `git log --grep`; `git merge-base --is-ancestor`.
- Findings that change the picture:
  - **master is not the clouding line.** `merge/clouded-1207` @ bc17340cc (12-07 14:32, in worktree `.claude/worktrees/merge-clouded-1207`) holds every 12-07 branch (recloud-sliced, bp-tree-drop-who, bp-tree-watch, pagein-cost, cleanup-rules, reap-watchers-flake, selftest-flakes, clouded-integ-1205, d4-sv-s9) and is 296 commits ahead, 0 behind master. Lane E (GC-9, GC-10, GC-12), kCloudedGenericClass and kCloudedAlarmPark are on it, not on master.
  - The 12-05 `gaps/*` branches are ancestors of both (MERGED), so their code is in. Their PLAN lines ("NOT BUILT", "not merged") are stale.
  - Left-over tips, not ancestors of the merge: `gaps/f2-recloud-desim-1205` @ 40d17f023 (WIP: one result doc), `feature/recloud-1204` @ e7245dd40 (queue rc1i-rerun1, repro retry), `gaps/create-detector-1205` @ bcaf79326 (queue createdetect-ip-r1, repro retry). None carries unmerged logic.
  - Native selftest and every game run are still outstanding for the "built, not run" rows. Nothing here was run (no game, no queue.ts).

Status codes: **done-master**, **done-unmerged** (run or proven in game, branch not on master), **superseded**, **to-build**, **built-not-run**. Base for every branch column is `merge/clouded-1207` unless a gaps branch is named.

## Table

| # | Item | Doc § | Status | Branch @ commit | Next action | Model | Estimate |
|---|---|---|---|---|---|---|---|
| 1 | Reader proxy: core, per-family sources (rabbit holes, role givers, resident vehicles, shells) | 370 §52 | built-not-run | gaps/reader-proxy-1205 @ 79c8d1455 (on master + merge) | Native selftest on a quiet machine, then queue `clouded-proxy-1205` (SV + BP) | sonnet | 20 min + 2 game jobs |
| 2 | Reader proxy live rules `kCloudedReaderProxy`, `kCloudedRabbitHoleHold` (default off) | 370 §52.5 | built-not-run | same, commit 1606defa3 | Same queue. Rodney must OK `kCloudedRabbitHoleHold` (rabbit-hole lots page in at live start: gain is world-load time only) | sonnet | decision + 1 game job |
| 3 | Reader proxy leftovers: BuildableShell, time statue, chests, chips, wildflowers, small replays | 370 §52.5, §47 | superseded | holders-r2 (kCloudedShellRecord, kCloudedSmallReplays, kCloudedWildflowerSkip), time-statue (kCloudedTimeStatue, §72), holders-epB @ ed927a4c1 | None; confirm in the proxy and holder runs. Based on switch names, not on a read of each hook [inferred] | - | - |
| 4 | Household job / school lots clouded between commutes `kCloudedRabbitHoleHousehold` | 370 §56 (§74 after renumber) | built-not-run | gaps/rh-household-1205 @ ec4edfc17 | Arm `clouded-rhhh-1205` (73 of 73 guards built, census 90 = 90) | sonnet | 1 game job |
| 5 | ProSports readers, then drop `RhHhNoPark` and its selftest must; add queue steps (leave job, car menu, rabbit-hole visit by a parked Sim, ProSports Sim, save + reload) | 370 §56.7 | to-build | gaps/rh-household-1205 @ ec4edfc17 | Readers (PlayGame push, `ScheduleGameDayCarpool`, `GamesTillSeasonEnds`, `GameDayEndAlarmHandler`, `Stadium.PlayerWinPercentage`): lend or serve from a record; unknown readers page in. Queue steps are L4 (queue steps built 12-07, L4: repro clouded-rhhh-bp extended + clouded-rhhh-bp-save, queue `clouded-rhhh-steps-1207`, dry-run clean, NOT RUN; readers + RhHhNoPark drop still open) | opus (readers), sonnet (steps) | 2 h + 30 min |
| 6 | Born cemeteries `kCloudedBornUrns` | 370 §60 / §71 | built-not-run | gaps/born-urn-1205 @ e034317aa | Queue `clouded-bornurn-1205` (MF + SV). Rodney: is `BornDescPlayer` acceptable? | sonnet | 1-2 game jobs |
| 7 | Born script state (stranded script state of every object) `kCloudedBornScriptState` | 370 §64.5 | built-not-run | gaps/born-script-1205 @ 75e35cc80 | Run the born script repros (commit 9ee7c588a); read the `other` count of the world-load line | sonnet | 1 game job |
| 8 | Lever 1 venues `kCloudedVenues`, G5-G8 (world-start caches, 3:00 cleanup, bar lights, horse jumps), G9 own sim time | 370 §43, §54 | built-not-run | in the gaps/clouded-integ-1205 line, merge/clouded-1207 @ bc17340cc | Queue `clouded-lever1-1205` (clouded-venue-sv/bp/ip) | sonnet | 3 game jobs |
| 9 | Lever 1 G2 (role givers on a venue) | 370 §43.3 | superseded | by reader proxy role-giver rule, §52.5 (commit 1606defa3) | None [inferred: the page-in-by-window rule covers it; confirm in the proxy run] | - | - |
| 10 | Lever 1 H3 route-to-lot hook (H1/H2/H5-H10 built; H8 counts misses) | 370 §43.5 | to-build | merge/clouded-1207 | Build only if the H8 backstop counts a miss in the lever1 run (measure first) | opus | 1 h after the run |
| 11 | Lever 2 houseboat units `kCloudedHouseboats` | 370 §44 | built-not-run | merge/clouded-1207 | Fold into the lever 1 queue run | sonnet | 1 game job |
| 12 | Lever 3b world types (future-world pick from the mark record) | 370 §46 | built-not-run | gaps/lever3-worldtypes-1205 @ 7fa827682 | Run with the d4 census | sonnet | 1 game job |
| 13 | Lever 3c: pick record survives to the born game (Oasis Landing, 1 lot) | 370 §47 | to-build | none | Check its stated dependency on the lever 3b branch (now merged), then build | opus | 1 h |
| 14 | Re-cloud merge (`gaps/f2-recloud-desim-1205`, page row bit 23, CiOutGate in page-out) | 370 §58.6 | done-master | merged by b076ebf3a; branch tip 40d17f023 is a result doc only | None. Delete the branch tip when the merge round lands | - | - |
| 15 | Urnstone release at re-cloud | 370 §58.7 | to-build | none (no `UrnRelease`-like symbol on master or merge) | RE the release path, then build behind the identity switch | opus | RE 30 min + 1 h |
| 16 | Collision remap core and the `0x939680` reserve hook (ClDrawHook) | 370 §58.8 | built-not-run | native/ts3native/clouded.cpp:1763,1812 on merge/clouded-1207 | Needs the re-cloud rc1k/rc1l runs; PLAN "static only NOT built" is stale | sonnet | in the re-cloud queue |
| 17 | Map tags design C (+ step 2: born records carry EA's draw point) `kCloudedMapTags` | 370 §62 | built-not-run | gaps/maptag-c-1205 @ f3a591fc7 | Run `clouded-maptag` queue | sonnet | 1 game job |
| 18 | Deferred rabbit-hole queries `kCloudedRabbitHoleDeferredQuery` (26 random-pick sites) | 370 §69 | built-not-run | merge/clouded-1207 | Queue `clouded-rhquery-1205`; read `rhqstats lookups` | sonnet | 1 game job |
| 19 | Deferred queries: 48 of 95 sites still page in (class 1 not built, 5-6 sites) | 370 §69 | to-build | none | Measure first: per-caller flags only if `lookups` costs ms/s (rule measure-before-build). Build then | opus | 1-2 h after the run |
| 20 | Holder round 2b (spawners without the keep, weather stone, shell record, small replays) | 370 §63 | built-not-run | gaps/holders-r2-1205 @ 6d5ea3981 | Queue with the integ run | sonnet | 1 game job |
| 21 | EP-A / EP-B holders follow-ups | 370 §60.1, §48.1 | built-not-run | holders-epA @ 31cdcee86, holders-epB @ ed927a4c1 | Queue with the integ run | sonnet | 1 game job |
| 22 | Holders still pinned: B1 (waited on rh-roleskip, now merged), SlidingBookcase, SculptingStation (gap E3), `SeasonalLotMarker` pin lift | 370 §60 | to-build | none | Per-lot replays per the §60 table | opus | 2 h |
| 23 | Sweep: per-lot stuck-Sim check | handoff clouded-sweep-rewind-1205 | built-not-run (L4 12-07) | feature/clouded-sweep-rewind-1205 @ 45595e2e2 (merged) | Add the check to `tools/harness/clouded-sweep.ts` (the sweep moves no Sim; read Sim states per lot before and after) Built on feature/clouded-l4-1207: `simCheck` + `simSettleS` sweep args (on in every clouded_sweep repro), `stuckSims()` in clouded-sweep.ts; non-household Sims on the lot unchanged across the cycle and `mayBeStuck` = FAIL `stuck Sims on the lot`; N/A when nothing else in the world moved (paused). Lot match by name (duplicate names skipped) [inferred]. | sonnet | 45 min |
| 24 | Sweep + rewind on the player baseline | 370 §81 | done-master | feature/clouded-sweep-rewind-1205 @ 45595e2e2 | None (PLAN "not on master" is stale; OL 28/28 ran on it) | - | - |
| 25 | "Clouded = away" rule | 376 §11 | done-master | docs/clouded-away-1205 @ 15492666c | None (docs rule) | - | - |
| 26 | Generic classifier GC-1..GC-3 (`BehaviourOf`, fact collector, `kCloudedGenericClass`, M3/M4) | 376 §11.5 | built-not-run | merge/clouded-1207 (not on master) | Short census queue GC-8 (3 jobs) then the 11-world census | sonnet | 3 jobs x 25-40 min |
| 27 | GC-9 alarm end or park + once catch-up `kCloudedAlarmPark`; D1 (period floor 6 h, decided 12-05) | 376 §11.2, D1 | built-not-run | commit 426195862, on merge/clouded-1207 | Run in the GC-8 / census queue | sonnet | in row 26 |
| 28 | GC-10 household wish forget, GC-12 NPC car cleanup `kCloudedHouseholdPlan` | 376 §11.5 | built-not-run | commit 8446a89ec / 1481f7227, on merge/clouded-1207 | Queue `clouded-hhplan-1205` | sonnet | 1 game job |
| 29 | GC-4 / GC-5 (M2 reader proxy generic, M1 deadline page-in) | 376 §11.5 | superseded | dropped by §11 (readers get not-there; M1 replaced by GC-9) | None | - | - |
| 30 | GC-6 offline behaviour scan for S3SA into `clouded-world-scan.ts` | 376 §11.5 | built-not-run (L4 12-07) | feature/clouded-l4-1207 | `tools/clouded-asm-behaviour.ts` (extract S3SA, ilspycmd, per-class registry counts + bucket, self-check) and `clouded-world-scan.ts --behaviour <csv>` (beh_buckets, beh_unscanned per lot). Run on the store DCCache + Mods folder (offline, no game): `node tools/clouded-asm-behaviour.ts --packages <dirs> --out <csv>` | sonnet | 45 min |
| 31 | GC-7 generic re-cloud capture (M5) | 376 §11.5 | to-build | none | Design doc first, then build | opus | 3-4 h |
| 32 | GC-11 NRaas tick-spreading: page-in exposes a lot's objects to bulk walks over several ticks | 376 §11.5 | to-build | none | RE which event or query NRaas walks on lot load, then spread. Sequence after row 36 (shares the page-in step) | opus + sonnet | RE 45 min + 1-1.5 h |
| 33 | Spawn gate (clear + block spawns, pre-create block) | 370 §106, §111, §116 | done-unmerged | feature/spawngate-repro-1207 @ 302dcfbab + bugfix/recloud-sliced-1207 @ 73c702443 (in merge) | Proven in SV (`cleared=1`, `blocked-delta=2`, `world-delta=0`). Run rerun4 for the full repro | sonnet | 1 game job |
| 34 | Sliced re-cloud drop, in-census diff rows, MoonDial / AlchemyStation restarts | 370 §114, §117 | built-not-run | bugfix/recloud-sliced-1207 @ 73c702443 | Queue `clouded-spawngate-repro-rerun4-1207` | sonnet | 1 game job |
| 35 | BP tree merge census rule (EA tree merge at save) | 370 §117 (renumber) | built-not-run | bugfix/bp-tree-drop-who-1207 @ 87bc3ed99 | Queue `clouded-bp-treededupe-1207`; arm A shows if kept and removed trees share a position, if not design the EA bug fix (rule fix-ea-bugs-too) | sonnet, then opus if a fix is needed | 1 game job + 1-2 h |
| 36 | Sliced page-in in the travel window: P1 freeze (state Loading), P3 ETA + 5 s edge wait (option B), P4 preload ring (60 m in, 120 m out, <= 8 lots / 64 MB) | docs/384 | to-build | docs on master (f3fba3961); M0 timers on bugfix/pagein-cost-1207 @ 8c24f38e7 | Run M0 OL resume (`--from pagein-cost-ol-1207`), then P1, P3, P4 | opus | 3-4 h |
| 37 | Native create loop (own create loop, N per frame; port of build A A1) | docs/384 P2 | to-build | none | Required for big lots: Central Park 761 ms in one call | opus | 4-6 h |
| 38 | Native stubs for `CloudedNative` icalls (follow-up of the Born=0 crash guard) | 370 §113 | to-build | bugfix/clouded-native-guard-1207 @ a2d23a515 (in merge) | Add stubs behind the CbLive wrappers | sonnet | 45 min |
| 39 | M0 page-in cost, The Campus / OL | 370 §112 | built-not-run | bugfix/pagein-cost-1207 @ 8c24f38e7 | Resume job (SV M0 FAILed its own step, not triaged; likely fixed by rerun4 causes, M0 base 096ef38a9 lacks them [inferred]) | sonnet | 1 game job |
| 40 | Root creation detector `kCloudedCreateDetect` | 370 §49 | built-not-run | gaps/create-detector-1205 @ bcaf79326 (code merged; tip holds only a queue) | Port queue `clouded-createdetect-ip-r1-1205` to the merge line, then run (L4 12-07: both createdetect queues are already on the merge line and dry-run clean; the merger repins them, nothing else to port) | sonnet | 20 min + 1 game job |
| 41 | Re-cloud RC1 queue rc1i rerun | 370 §36, §40 | superseded | feature/recloud-1204 @ e7245dd40 (UNMERGED+2) | None: later rc1k / rc1l queues replace it. Drop the tip [inferred] | - | - |
| 42 | World-start pins on 76 lots, exact replay of `IHasWorldBuilderData` | 370 §23 O3 | superseded | by gap E / E2 gates and `CbWbdSweep` (§41) | None [inferred; confirm with BP round trip 50/50] | - | - |
| 43 | Spawn fix import `import/dalexlol-490-1120` (spawnfix ON, spawnoffworld off) | docs/853 | built-not-run | import/dalexlol-490-1120 @ f271182dd (merged by e71cdd4a5; build `ts3fixes.package.import-490-1120` exists) | PLAN "NOT BUILT here yet" is stale. Forced repro, then keep ON | sonnet | 1 game job |
| 44 | Import `import/dalexlol-507-1120` (rabbit-hole fix) | PLAN l.167 | built-not-run | import/dalexlol-507-1120 @ 6e04e7c2b (merged) | Forced repro | sonnet | 1 game job |
| 45 | Sarcophagus mummy spawn pick repro | PLAN l.157 | built-not-run | bugfix/sarcmummy-spawn-pick-1119 @ b7f6a7115 (merged) | Rerun after the fog fix | sonnet | 1 game job |
| 46 | d4 integ rerun1 on the other 11 worlds (19 jobs) | handoff 12-07 | built-not-run | merge/clouded-1207 | After the queues above are green: repin, run | sonnet | 19 jobs x 25-40 min |

Out of scope: Apex settings PR (docs/381); Atlas items (parked since 12-05, e.g. `feature/atlas-born-paged-1126`); PLAN l.1915 "M11 spawn sims" (not clouding).

## Counts

| Status | Rows | Count |
|---|---|---|
| done-master | 14, 24, 25 | 3 |
| done-unmerged | 33 | 1 |
| superseded | 3, 9, 29, 41, 42 | 5 |
| to-build | 5, 10, 13, 15, 19, 22, 23, 30, 31, 32, 36, 37, 38 | 13 |
| built-not-run | 1, 2, 4, 6, 7, 8, 11, 12, 16, 17, 18, 20, 21, 26, 27, 28, 34, 35, 39, 40, 43, 44, 45, 46 | 24 |

Total 46 rows. Of the 13 to-build rows, 2 are gated on a run first (10, 19); the rest can start now.

## Build lanes (max 4, no shared files)

Base branch for all four: `merge/clouded-1207` @ bc17340cc (not master: master lacks the 12-07 line and GC-9, lane E, `kCloudedGenericClass`). Branch each lane from it as `feature/<lane>-1207`. Shared register files (`Instantiator.cs` tunables, `tools/setup/build-fixes.ts`, `docs/data/builds.json`, docs/370 section numbers) are touched by every lane: reserve versions and § numbers first with `ts3-agent-merge` (note §117 is already used on two branches).

| Lane | Rows | Files owned | Model | Estimate |
|---|---|---|---|---|
| L1 household / venue / holders (managed) | 5, 10 (after run), 13, 19 (after run), 22 | `CloudedRhHousehold*.cs` and its selftest, `CloudedVenues.cs`, `CloudedHolderCheck.cs`, `CloudedReplay.cs`, `CloudedRabbitHole*.cs`, lever 3 files | opus | about 7-8 h |
| L2 sliced page-in (managed + native) | 36 (P1, P3, P4), 37 (P2), 38, then 32 | `native/ts3native/clouded.cpp`, `CloudedBorn.cs` (`CbPageIn`, `CbStep`, `CbFinish`), `CloudedIc*.cs`, new NRaas spread file | opus (row 38 sonnet) | about 10-14 h, sequential: 36, 37, 38, 32 |
| L3 identity / re-cloud / generic | 15, 31, 35 (EA fix, only if arm A shows a visible loss) | `CloudedIdentity*.cs`, `CloudedRecloud*.cs`, `CloudedCore.cs` generic classifier | opus | about 5-7 h |
| L4 tools and queues (sonnet, harness only) | 23, 30, queue steps of row 5, row 40 queue port, repin queues for rows 1-12, 17-21, 26-28 | `tools/harness/clouded-sweep.ts`, `tools/clouded-world-scan.ts`, `tools/harness/queues/*.json` | sonnet | about 2.5 h |

Collision notes: row 15 (urnstone release) is assumed managed. If its RE finds a native need, move that part to L2 (the only lane that owns `clouded.cpp`). Row 32 follows row 36 in L2 for the same reason (it hooks the page-in step).

## Game runs and nights (listed apart from build time)
1. Without agents, in order: `clouded-spawngate-repro-rerun4-1207`, `clouded-bp-treededupe-1207`, M0 OL resume (`pagein-cost-ol-1207`). Read with `triage-diff.ts` first.
2. One suite queue for the built-not-run rows (fold smokes into one suite): proxy, rhhh, bornurn, born script, lever1 (+houseboats), maptag, rhquery, holders r2/epA/epB, hhplan, GC-8 census, createdetect.
3. d4 rerun1 on the 11 worlds, after row 2 is green and the rows 5-13 lanes are merged.
4. Nothing was run for this doc. Usage is capped until Thu 12-10 14:00 PHT (`ai-pause-pct`): lanes start after the reset or on Rodney's go.

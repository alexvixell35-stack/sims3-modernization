# 657. Route worker busy: SafeSpot defers its first search, sync plans cut the closest-waypoint rays (2026-12-10)

Branch `post/routebusy-1210`. Two default-off changes from the 12-07 / 12-09 Isla Paradiso stall-watch logs (log leads 1209b
lead 5, 1210a lead 1). Built from code, **not run in game**. Native code is built by CI (MSVC), never locally.

Tags: [verified] = disassembly or a run's log; [inferred] = reasoning, not probed.

## 1. Short answer

| Change | Switch | Where | What it does |
|---|---|---|---|
| ROUTEBUSY query | none (read only) | `jobyield.cpp` `RouteLockBusy`, `GetOptionHook` | GetOption2 `0x8500000000000005` (op 3 is readyowndone's): 1 = the route worker holds +0x918 now |
| SafeSpot defer | ts3fixes `safespotdefer` (`kSafeSpotDefer`, off) | `Fixes.cs` `SafeSpotDefer` | the first search of a SafeSpot call sleeps up to 8 ticks while ROUTEBUSY says busy |
| Sync closest-waypoint cut | `[RouteAsync] ClosestWpsSyncCut` (0) | `plandeadline.cpp` `CwSkip`, `CwWpStub` | past a sim-thread sync plan's deadline, `ClosestWaypoints_Find` answers none and its per-waypoint test answers "not clear" |

## 2. SafeSpot's first search waits for the route worker

**Evidence** (1209b lead 5, 12-07 IP stall watch) [verified, log]: 24 stalls (5,090 ms) under
`World_FindGoodLocation < GlobalFunctions.FindGoodLocation < Fixes.SafeSpotBody`. 11 of them (2,772 ms) were waits on the
routing lock: the sim thread in `Lock_Acquire` under `LotRouting_FootprintsNearPoint`, the holder the route worker (`hitch ...
lock918 195 (n=2 max=185 ... holder route worker`). The repeat searches are already cut by `safespotnonestop`, which was on;
what is left is the first search of a call.

**Why native help is needed:** managed code could not tell whether the worker holds +0x918. JOBBUSY (docs/183) answers "a job
of this thread runs", but it parks the route's records, counts into the jobyield counters and needs `[RouteAsync] JobYield`.

**ROUTEBUSY** (`RouteLockBusy`, op 5 on the JOBBUSY option word): on the owner (sim) thread at the task's root state
(`CanYield`, as JOBBUSY), 1 when the owner of `g_rgLock` (world+0x918) is the route worker (`RgIsWorker(LockOwnerTid)`). When
busy it serves one pending managed call of the job (`ServeInvoke(HC_READY)`, as JOBBUSY), so the job keeps moving while the
asking task sleeps. No parking, no records, no counters. The game and an older ts3native answer false for op 3, so ts3fixes
then searches at once, as before.

**`safespotdefer`** (`SafeSpotBody`, before the first `GlobalFunctions.FindGoodLocation` of the call):
- Only in the Sim's own task where a sleep is safe (`MayYield`), only while the caller's gate holds (`TownieUnseen`,
  `FarFromViewers(near)`), never for household, selected or unknown-scope Sims (`HouseholdExempt`).
- While ROUTEBUSY says busy: `Simulator.Sleep(0)`, at most 8 ticks (`kSafeSpotDeferTicks`), then the search runs anyway.
- After each sleep the gate must still hold (Sim there, unseen, `near` away from viewers); else SafeSpot returns false and the
  caller runs the game's own trip, as `safespotyield` does. The Sim is never moved by the deferral itself.
- Counters 8790-8794 (docs/registry.md): deferred, ticks slept, given up after a sleep, searched at the cap, first searches asked.

## 3. Sync plans run past their deadline in the closest-waypoint search

**Evidence** (1210a lead 1) [verified, log s2784 L10630-10636]: `route deadline: sync plan 451 ms failed, 151 ms past its
deadline, entry Route_PlanLocked (no IC), ...; world A* capped 0, cell skipped 0, water skipped 0`: the session cut nothing.
The stall-watch samples of that plan (333, 394, 451 ms; `Route_Replan < RouteBackoffHook.ReplanAsync`) all show
`ClosestWaypoints_Find+0x63 < PathPlanner_PlanHierarchical+0x1BCC` with `ClosestWaypoints_Try+0x58E`, `0x6593DC`,
`Routing_SegmentClearOfRings+0x5C0`, `Routing_PhysicsRayVertical`, `World_GetHeightAt`, `WorldCellGrid_Raycast` and the
terrain ray code (`TerrainRay_A/B/C`, `RayTriangle_Int16`) on top.

`[RouteAsync] ClosestWpsCut` (contributor, ON) already answers "no waypoint" at the `0x65BB90` entry, but only for worker
jobs (its stub compares the thread id with `g_pdWkTid`). A sim-thread sync session (`PdSess`, `g_pdTid`) has exits only at the
cell A*, water and world A* cost stubs, and none inside the closest-waypoint search.

**Disassembly** (Steam 1.67 layout; the local repack exe has the same bytes at these addresses) [verified]:
- `0x65BB90` `ClosestWaypoints_Find`: up to 3 calls of `0x6595B0` (`ClosestWaypoints_Try`, thiscall, `ret 0x30`); AL 0 after 3
  failed tries (`0x65BBFF..0x65BC04`, `ret 0x2C`). The existing exit, verified for its 8 callers (docs/850).
- `0x6595B0` per-waypoint loop `0x659AD0..0x659B9B`: for each gathered waypoint, `call 0x659390` at `0x659B39`; `0x659B3E test
  al,al` / `0x659B40 je 0x659B91` = not clear: next waypoint, nothing written; clear: the waypoint is appended to the output
  vector (`[esp+0x50]`). The function returns `AL = (vector not empty)` (`0x659BA1..0x659BB4`).
- `0x659390`: thiscall wrapper, 7 stack args, `ret 0x1C`; calls `Routing_SegmentClearOfRings 0x658A00` (cdecl) and returns its
  AL. Callers: `0x659B39` (above), `0xC88D6D`, `0xC892E2` (not patched).

**`ClosestWpsSyncCut=1`:**
- Site 0: the `0x65BB90` stub also routes the sim thread (`g_pdTid`) to `CwSkip(0)`: past the session's deadline, AL 0.
- Site 1: the call at `0x659B39` is rewritten (`PatchCalls`, checked `E8` to `0x659390` first) to `CwWpStub`: past the
  deadline, AL 0 with `ret 0x1C` ("not clear"). The remaining waypoints of a running search cost no rays; waypoints that passed
  before the deadline stay (a shorter list, never a made-up one).
- The decision mirrors `PdSkip`: the sim thread's own open session (`t_pd.open`, `g_pdTid`), `pdMode` 1 or an unseen-fallback
  session, the deadline passed and `KdCamHold` not holding it. **Never on a ceiling session** (`t_pd.ceil`: seen, household and
  unknown-scope plans under `KdSeenCeilMs`), so those keep EA's search.
- The worker also takes site 1, with `CowFindSkip`'s own rule (`CowPast`): only where `ClosestWpsCut` mode 1 already cuts at the
  entry (unseen-scope job past its deadline) or a CutOnWait ask.
- With the switch off, the only change on the sim thread is one thread compare and a call that returns 0 at once in the
  `0x65BB90` stub (installed only with CutOnWait, ClosestWpsCut or ClosestWpsSyncCut).
- EA 1.69 and retail 1.67: no address for `0x659390` / `0x659B39` yet (0 rows), the call site is skipped (ready bit 1 clear).
- Counters (`ts3native_closestwps`, appended): `syncMode` (bit 0 entry detour, bit 1 call site), `syncCuts`, `wpCuts`,
  `wpCutsWk`; minute line `closest waypoint sync cut: ...`. Selftest block 11a3.

## 4. Checks run (offline)

ts3fixes build (`TS3_CSC` Roslyn) with refs-resolve-check, fix-repro-check (safespotdefer exempt: timing only), proven-fixes
self-check, swap-stack-audit, ea-ini self-check, interaction-sweep self-check, check-live-map, ts3addr-check, hook-sites
--check, registry check (no problem for 8790-8799), pr-preflight. Native: CI only.

## 5. Tests

**Windows PC, rewind paired A/B** (queue `tools/harness/queues/rewind-routebusy-1210.json`, shape of `rewind-paired-1207b`):
Isla Paradiso (`Baseline-IP-Spring`), the PR's CI asi + ini + ts3fixes package built `--on kSafeSpotDefer` (the switch is read
through `ShortcutOn`, so `repeat.ab` flips it per copy). `ClosestWpsSyncCut` is read at load: one job per arm, each with its
own snapshot (ini 0 / 1), 8 copies each.
- safespotdefer pass: `safespotdefer_deferred` > 0 in the on copies; per pair, stall ms under `SafeSpotBody` with a
  `lock918` cause lower on than off; `safespotdefer_gaveup` small; no new stuck Sims, script errors 0.
- ClosestWpsSyncCut pass: `closest waypoint sync cut: ready 3`; `syncCuts` or `wpCuts` > 0; the `route deadline: sync plan`
  late max (`pdLateMaxUs`) and the count of lines >= 100 ms past lower in the on arm; plans failed per minute not higher by
  more than the noise of the off arm; no crash.

**Deck, correctness (one full load, spool-run.sh)**: the CI asi with `[RouteAsync] ClosestWpsSyncCut=1`, the ts3fixes package
`--on kSafeSpotDefer`, Isla Paradiso, 20 sim-min at speed 3.
- must: `OK   closest waypoint sync cut: ClosestWpsSyncCut=1, ready 3` (the repack exe has the Steam bytes at both sites).
- must: `safespotdefer_asked` > 0 (the path is reached); report `safespotdefer_deferred`, `_ticks`, `_capped`, `_gaveup`.
- must not: a crash, a script error, a household Sim in a `safespotdefer` count (spot check with the counter lines).

**Forced repro: none (exempt, 2026-12-21).** `safespotdefer` acts only when ts3native's ROUTEBUSY (op 5, this PR's
CI-built native) says the route worker holds +0x918 at that tick. The harness's `tested` asi has no ROUTEBUSY, and no step
can make the worker hold the lock at a chosen tick. Read the counters instead: `SafeSpotDeferCheck("result")` writes
`ts3fixes: safespotdefer result (switch on|off): would 8795=.., fixed 8790=.., errors 8796=..`; `safespotdefer_would` counts
gated first searches with the switch off (ROUTEBUSY is not asked off: it serves a managed call). Built from code, not yet run in game.

## 6. Leads (same shape, not built here)

**Built since (branch `post/routebusyidle-1210`, on this branch; default off, NOT RUN in game; native built by CI).**
- **ROUTEHELD** (op 4 on the JOBBUSY option word, `RouteLockHeld` in jobyield.cpp): 1 when the route worker owns +0x918, on
  the owner thread outside a managed invoke. No `CanYield` test and nothing served (ROUTEBUSY serves one pending managed call,
  which must not run inside an alarm callback). Older ts3native: false.
- **`idlebusydefer` / `idlebusydeferhh`** (RouteBusyIdle.cs): `Sim.RunIdleLogic` is a one-shot alarm, so it cannot sleep.
  While ROUTEHELD says held, the alarm is skipped and re-armed with EA's own `QueueIdleLogic` (EA's delay), at most 3 in a row
  per Sim; a Sim with a queued interaction, one whose re-arm did not take, and household / selected Sims (without hh) run
  EA's body. Counters 9020-9022, 9027.
- **`carpoolbusydefer` / `carpoolbusydeferhh`** (RouteBusyIdle.cs): before the Run's first `CheckIfSimShouldSkipCarpool`
  (swapped; carpoolschoolskip's CsRun calls the same method), the driver's own task sleeps while ROUTEBUSY, at most 8 ticks,
  then EA's check runs. Riders are household as a rule, so a household rider needs the hh switch. carpoolskipmemo
  (post/searchstalls-1209) answers before this hook. Counters 9023-9027.
- Rule selftest: tools/selftest/routebusyidle. Judge: stall-watch ms of the two callers in an IP soak A/B.
- **`carpoolactornull`** (RouteBusyIdle.cs, default off, NOT RUN in game): the carpool Run's `lot == Sim.ActiveActor.LotHome`
  (building `GetInCarpool.Definition`, after the car reached the start lot) has no null check, the activeactornull shape
  (docs/746): with no active Sim (last household Sim died) the driver's Run throws and the driver is reset with the car
  parked. The read sits mid-Run, so the hook does not copy EA's body: a NullReferenceException out of the Run while the
  active Sim is null ends as EA's own no-riders exit (`DriveOffscreenAndRelease(start lot)`, Run false); otherwise EA's
  error is unchanged. No hh variant (no active household then). Counters 9080 exits, 9081 errors.
- **Forced repros: none (exempt, 2026-12-21).** `idlebusydefer(hh)` and `carpoolbusydefer(hh)` act only when this branch's
  CI-built ROUTEHELD / ROUTEBUSY answer held / busy; the harness's `tested` asi has neither, and no step makes the worker
  hold +0x918 on demand. `carpoolactornull` needs a carpool arrival with no active Sim (game over). Read
  `RouteBusyIdleCheck("result")`: one `ts3fixes: <sw> result (switch on|off): would .., fixed .., errors ..` line per fix
  (would 9028 / 9029 / 9082). Built from code, not yet run in game.

Original leads:

- EA `Sim.RunIdleLogic` -> `RouteManager.IsOkToIdleAtCurrentLocation` under +0x918 (1209b lead 9, 3 of 7 stalls were lock918
  waits): ROUTEBUSY lets a hook skip the check for one idle alarm while the worker holds the lock.
- `DoCarpoolPickupAndDropoff.CheckIfSimShouldSkipCarpool` -> `Terrain.ArePointsConnectedByLand` (1209b, 2 lock918 hitches):
  the carpool memo on `post/searchstalls-1209` removes the repeats; ROUTEBUSY could defer the first one.
- Sync plans with no session at all (own task, `PlanDeadlineOwnMs` 0) are not cut by design; 1210a lead 1's async Replan for
  marked unseen NPCs is the larger fix for those.

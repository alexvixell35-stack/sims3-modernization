# 717. Async-plan START: where the sim thread stands still, and StartPark

Branch `fix/asyncstart-1211` (off upstream/main 2a54c62ea). Native change, default off, **built from code, not yet run in
game**; ts3native is built only by CI (MSVC), the selftest case runs there.

## 1. Where START blocks [measured]

Data: 306 hitches (140.1 s) whose dominant sim-thread script frame is `Route.Route_GetOption`, from 1,302 ts3native logs
(11-19 .. 12-11). Each hitch was classed by the native stack of its `stall watch: sim thread` lines and by its `hitch:`
cause split. `GetOption` and `GetOption2` share the native IC, so the managed caller line decides START against READY:
in the caller-line era `PlanBackoffBody` 10.9 s and `AsyncKindStart` 1.1 s (both START) against `AsyncWait` 0.35 s (READY).

| # | what the sim thread does | all logs | since 12-05 | where (upstream/main 2a54c62ea) |
|---|---|---|---|---|
| A | waits for another route's running job | 71.5 s, 111 hitches, max 4.1 s | 9.7 s | `GetOptionHook` `DiscPoll(DS_START)` ts3native.cpp:6358 (A10 channel :6315) -> `DiscPoll` discourage.cpp:424 -> `DiscDrain(force)` -> `WaitAsyncDone(SW_DISC)` discourage.cpp:362 |
| B | runs EA's pending lot updates itself | 29.0 s, 79 hitches (+18.2 s, 72 with the same A* frames and a cut stack) | 25.0 s | `AsyncStartBody` `FbApplyPending()` ts3native.cpp:6045 -> `RoutingWorld_ApplyPendingUpdates 0x82C420` -> `ApplyLotUpdate 0x82B590` -> `RoomGraph_FirstUse` -> `RoomToRoomAStar` |
| C | waits on `+0x918` (`lock918`) | 5.9 s, 23 | 0.5 s | gate sites, not START's own code |

No sync fallback is inside these: the `hitch:` lines have `sync 0`.

**A, the job wait.** `DiscPoll` applies D's deferred footprint records at our script-IC points. With a record older than
`kDiscMaxAgeMs` (250 ms) it forces the drain, and the drain first waits for the one worker's running job. The log names it:
`route jobs: sim waited 1760 ms for a job at disc (route 251CC43D, foreign job, task could yield yes)`
(phase-20261206-0015 L7829, frame 1,775 ms; phase-20261210-2149 L2300, 1,734 ms). Every such line under these hitches says
`task could yield yes` (62.7 s: 41.3 s behind foreign jobs, 21.4 s behind own jobs); the waited job is usually a seen
NPC's plan running to its 2 s ceiling. The polling Sims are mostly unseen (`ufplan ... why 0` on 103 of 141 lines).
This is the unbuilt J1 of docs/247 §13.4.

**B, the lot update.** Sample (phase-20261210-0308 L1800, 437 ms): `AStarSearch_Run < RoomToRoomAStar+0x3F1 <
RoomGraph_FirstUse+0x297 < RoutingWorld_ApplyLotUpdate+0x93 < RoutingWorld_ApplyPendingUpdates+0x57 < ts3native`. EA's
sync plan pays the same work inside `Route_PlanLocked`; `FbApplyPending` moved it to START so the job finds a quiet world
(docs/134 §2.2, docs/247 §13.1). Every sample of a stall sits in one lot's `RoomGraph_FirstUse`, so splitting the apply by
lot (option S there) would not help; the worker must not apply it (H6 M1, docs/60 §2.4 row 5 is not built). **Not changed
here**: a lead, see §7.

## 2. Why own `ReplanFromPosition` plans stay synchronous [verified code]

- ts3fixes sends the own kind-3 START (`RouteBackoff.cs` `ReplanFromPointAsync` -> `AsyncKindStart(3)`). ts3native refuses
  it in `GetOptionHook` because the kind is not in `[RouteAsync] Kinds`: `!(g_arOwnKinds >> (idx - 1) & 1)` ->
  `RFB_NOSTART`, counted `arRf3[0][19]`. The ini has `Kinds=2` (own `PlanFromPoint` only) and `ForeignKinds=4`. The log
  then says `sync plan ... IC ReplanFromPosition, reason NoStart` (285 lines >= 150 ms in the December logs).
- Nothing else is missing. The kind-3 detour is installed (`hooked mask 6`: ForeignKinds needs it), the job path is the one
  foreign kind-3 STARTs already run (same IC on the worker, same collect; only the `af` flag differs), and `Kinds=6` puts
  own kind 3 behind the gate own kind 2 already has (`ArOwnGateOk`: route known unseen, H2Ic + RefcountGuard on). Household,
  selected, seen-NPC and unknown-scope routes stay synchronous. The job plans the same request (docs/176), so the result is
  the IC's own; the Sim starts its walk a few ticks later.
- Not covered by any START: a `ReplanFromPoint` inside `Route.PostPlanCallback` (houseboat gangway fixups, docs/247 §13.3
  path 2). The task cannot yield there, so no START is sent; these also log `NoStart`.
- So no code is needed: the switch exists (`Kinds` bit 4), was never queued (docs/288 §7) and was set aside on 11-08 for
  moved waits that were not re-measured. A held A/B arm `Kinds=6` is written (§6). No value is tuned.

## 3. StartPark (built)

`[RouteAsync] StartPark=1` (default 0), `StartParkHh=1` (default 0).

A START or READY poll that would force the drain behind a running job, from a task that can sleep (`CanYield`, not inside a
job callback), leaves the drain instead (`StpSkip`, rule in `startpark-core.h`):

1. **START** (`DS_START`, `DS_A10START`): only for a route known unseen (ts3fixes scope 2 or the UnseenFallback mark), or any
   route with `StartParkHh=1`. A START that passes every check parks (`J_PEND`, the slot RemovalFirst and M1Retry use) and
   answers 1; the task sleeps in `AsyncWait` as it does for its own job.
2. **READY**: any caller. READY's answer does not depend on the drain. A parked START of any kind stays parked while its
   poll leaves the drain.
3. **The hold**: a left drain holds the worker off its next job (`g_stpHold`, checked where `g_rgOffSimOpen` is), so the
   first poll after the running job drains with no wait, before any other job starts. The parked START's own READY then
   runs `FbRetry`: M1's checks again, pending lot updates after the records, queue.
4. **Refused START** (kind not in Kinds, LOS, followed route, queue full ...): `StpStartEnd` runs the forced drain there,
   with the wait, as before; the refused route's records are taken out of their single slots for the drain and put back.
5. CANCEL, the D1 / D2 hooks, readers, save and world close are untouched.

The hold is advisory: it lapses 250 ms after the last poll renewed it, and `WaitAsyncDone` / `WaitJobDone` drop it, so a
claimed job can always start. The exclusion itself is still `g_rgOffSimOpen` and `+0x918`.

Counts: minute log line `route start park: mode 1 hh 0; drains left at START n READY n, STARTs parked n, refused and
drained n, max ticks parked n, worker held n`. shortcut: no `Ts3nCounters` fields (the layout is reserved per version).

## 4. What stays the same, what changes

Same: the parked route's plan input (every record queued at its START is applied before it is queued; M1 checked again);
the order records -> pending lot updates; a refused START's sync plan; every caller's result code. No EA value changes.

Changes: the records land when the running job ends, not 250 ms after they were deferred, and the game keeps running
meanwhile. The parked Sim starts its plan when that job ends, which is when the blocked sim thread would have started it.

## 5. Pre-mortem and static review

| # | how it could go wrong | answer |
|---|---|---|
| P1 | the hold is never released (poller gone): no job ever starts | it lapses 250 ms after its last renewal; `StpRelease` in both sim waits; selftest case 6 |
| P2 | the sim waits for a job the hold keeps from starting (`DropJob`, collect) | `WaitJobDone` drops the hold first; the only loops on a job's state are these two waits (grep) |
| P3 | a sim-thread routing read between the job's end and the next poll sees the world without the overdue records | true, and true today for records younger than 250 ms. The window is one poll (each sleeping task polls every tick). D1 / D2 and the readers that need fresh footprints force the drain as before. Residual, to watch in the A/B (`routefail` rate, walk-arounds) |
| P4 | the parked START is queued with pending lot updates applied before the records | `AsyncStartBody` skips `FbApplyPending` when it parks; `FbRetry` waits while `DiscPending()` |
| P5 | a refused START's drain runs an Add's event handler that sends its own START and overwrites the refused route's reason / scope slots | `StpStartEnd` holds them in locals across the drain (the JySlots take / put pair); selftest case 5 |
| P6 | the worker spins on the hold | it waits in `RwStartWait` (Sleep(0), or the WorkerWait event with its 1 ms timeout), at most until the next poll or the lapse |
| P7 | the worker is saturated, the drain never finds a gap, the parked START starves | the hold is the gap; if it lapses in a long sim frame the START waits for the next job's end; ts3fixes' poll cap (`kAsyncMaxPolls`) ends in a CANCEL and the sync plan as today |
| P8 | household behaviour changes without the hh switch | START parks only for unseen routes; READY's answer is unchanged. A household START already parked by RemovalFirst / M1Retry stays parked while the drain is owed instead of the whole game waiting: timing only |
| P9 | CutOnWait no longer asks the running job to end (no wait at disc) | CutOnWait is off in the ini; with it on, the running job simply runs to its own deadline |
| P10 | M1Retry=0 (the ini's value): an sp-parked START that meets pending lot updates at READY waits up to 30 ticks for them, where START would have refused | as a RemovalFirst-parked START does today; the plan is the same |

Static review of the diff: `ArKindStart` is the A10 block moved out unchanged (one dead `!idx` test removed); with
`StartPark=0` `StpSkip` returns before reading anything, so every path is the old one; `AsyncJob.stp` is set on every slot
taken. CI (fork run 48762665731, commit ddd94f047) builds with `/W4 /WX` and `selftest.exe` passes `TestStartPark` (the rule; off =
the poll waits at disc; on = an unseen route's START parks with no wait, READY "not yet", drained by the first poll after
the job, queued by its own READY; household waits, parks with StartParkHh; a refused START drains with its records kept;
the hold lapses and a sim wait drops it; real worker). `ts3native.asi` sha256 `0149457b...782d7b`, 0.36.338-asyncstart1211.

## 6. Test (held, not run)

Isla Paradiso 38-min natural soak, one load per arm, same packages, native dirs differ only in the ini:
`asyncstart1211off` (StartPark=0, Kinds=2), `asyncstart1211on` (StartPark=1), `asyncstart1211k6` (Kinds=6).
Read: `hitch:` lines with `at disc` under `Route_GetOption` (on: none from START), the `route start park:` line (parked >=
1), `route jobs sim waits` at disc, `sync plan ... ReplanFromPosition ... NoStart` (k6: fewer), routefail and stuck counts
equal, no ScriptError.

## 7. Leads

- **B** (25 s since 12-05, the larger half of rank 5): EA's lazy lot-graph build at START. Needs either the worker-side
  `[WM+0x228]` holds of docs/60 §2.4 row 5 (then the job applies it) or a read of `RoomGraph_FirstUse` to see why one lot
  takes 250-450 ms. `[RouteAsync] FbApplyLog=1` names the lot; no run has had it on.
- The READY-site and D1 / D2 forced drains are not ranked here; `dsUs[site]` in the native json splits them.

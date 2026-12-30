# lot-race-1214 handoff

Nothing here was compiled or run (game tests ran beside it), point 5 included. Open: the distance decision below, then 6.

Done
- Earlier: G1, G3, G4, G5, G6, and a save with a half loaded lot is refused.
- 1 (G2): `PwAsk` / `PwLotIn` (PlayWait.cs). `WaitForLotHook` ends a running drop, pages the lot in and checks it, limit 15 s. It waits
  there and not in the Play click, because that is not sure to run in a task. `PwInFailed` is the one marked place for the retry and
  message of bugfix/playwait-1214 (`PwFlow.Retry`, `PwFlow.Tell`). A lot wait outside a loading screen is EA's own, as before.
- 2: `RecloudCore.AfterFlush.Next` moves an entry to the end; only `Done` (lot in) takes it out. Line `pagein-queued FAILED`.
- 3: slice budgets, table below.
- 4: `CloudedLimits` (RecloudCore.cs), line `lot-limit:`, counter 9379. Travel and save limits unchanged (CloudedCore).
  AW33 (2026-12-15): the 60 s queued take-out wait of a lot that save-complete (ScStep) or the ep-venue queue (EvrStep) hands
  to the re-cloud job counts from that lot's first try (`RcHand`, `CloudedLimits.HandT0`). Before, those hand-offs kept the
  start of the last harness / trigger begin, so the first "in flight" answer was refused at once as over the limit
  (sv-mbx-npchome-1215: `queued-take-out lot=0x0000000000000000 ms=192955` and `194078`, 1.1 s apart = one stale start). The
  `queued-take-out` line names the op's lot (`CloudedLimits.LimitLot`); `lot=0` was the trigger's pending lot, 0 for any other job.

| Slice | When | Old | New |
|---|---|---|---|
| page-in with a deadline (`kMaxMs`) | play | 2-10 ms | 2-8 ms |
| preload, fill | play, light frames | up to 10 ms | 2 ms, up to 8 if the work needs over 7.5 s |
| waiting household Sim (`kEdgeMs`, `kCeilingMs`) | play | 35 / 50 ms | 8 ms |
| take-out and id scan (`kSliceBudgetUs`) | play | 10 ms | 5 ms plus one object |
| frozen take-out steps (`kFBudgetUs`) | play | 10 ms | 5 ms plus one step |
| take-outs of the trigger (`kSliceUs`) | play | 1 ms | 1 ms, 5 ms after half of the limit |
| page-in in a player pause (`kPausedMs`) | pause | 25 ms | 25 ms, not decided |
| loading screen, save | - | whole | whole |

Not splittable below 8 ms, from 31 logs: the longest single step of a sliced page-in (p50 5.3, p90 48.9, max 154.3 ms; which native step is not
known) and one step of a take-out outside its slices, probably the end check (max 136 ms).

Longer totals [inferred, 60 fps]: at 8 ms a frame 1 s of native work takes about 3 s (35 ms: 1.5 s). A household Sim's 5 s therefore covers
about 1.7 s of work, before about 3.5 s; after it the Sim waits on, at most 30 s as before. A 726-object take-out (1.95 s of work) needs
about 6 to 8 s at 5 ms; the limit is 15 s since point 5 was built, full budget from 7.5 s.

## Point 5: the Sim check before a take-out (CloudedRecloudTrigger.cs, RecloudTriggerCore.cs)
- Group first: `RtScan` links each Sim with its `Parent` chain (8 levels), its `RoutingParent` (set by EA before `Parent` when a Sim gets into
  a vehicle [verified, EA 1.69 code]), its posture container (a rider's horse [verified]) and a stroller's pusher. One household, selected or
  unknown-scope member, or one link that cannot be read, makes the group household (`SimGroups`).
- Order: on the lot or mid-use; distance (`RtFar`, NPC groups only, route not read); box (`RoutePath.BoxFrees`); segments (`PathHolds`).
  Counters 9380 / 9381 / 9382 = Sims decided per stage, per Sim and lot.
- Positions, groups and routes once per scan. The pre-check goes on over several steps (2 ms goal, plus the rest of `RtPreRefusal`); the last
  check scans again and stops at 8 ms with "(retry)". `RtScan` itself is one step and not sliced; its time is in the step-max line (`scan-us=`), not sliced yet.
- The `RcReach` walk (5000 nodes) only runs with `cloudedrecloudroutecross` off, and stops at the same time limit.
- Switch `cloudedrecloudroutecross` (default on): off = a plain NPC holds only with a route end on the lot; household groups are checked either way.

**Distance limit, decided (1214, Rodney): `RtFar` = `kCldFarM` (250 m), a cost rule.** The old physical limit (`RouteLimitM`, 105 m per sim
minute x 15 sim minutes per second x 16 s = 25,200 m; a normal car 4,300 m) was larger than a world, so it freed nobody and one NPC with an
unreadable route, or one in a parked vehicle, held every lot. Now a plain NPC group 250 m or more from the lot holds nothing and its route is
not read. Safety = the fresh last check (a car that came within 250 m is read there; unreadable = holds) and the page-in on arrival.
Household groups are exempt from the distance rule (never far). `RouteLimitM` is deleted. Not compiled or run yet.

`kCloudedRecloudRouteCross` is **on** by default [verified]: `Instantiator.cs` and `build-fixes.ts` say true here and in dev/merge/fold-next-1214
(the "default off" in docs/416 sec. 8 and fix-repro-check.ts is stale). The household and group crossing check no longer hangs on it:
the pre-check asks `RtCrosses` when `RtCrossOn() || x.Hh`. In the last check (`RcRouteClear`) the switch off already holds every router.

Page-ins that do not pass `CbFirst` [verified by grep, not judged one by one]: they call `CbPageIn` directly, so `FpoFirst` (give a lot in F
back live) does not run: CbPageAll, must-load, fill, after-flush, harness pageinsave (CloudedBorn.cs); CatchupTimed; CloudedCarry; CloudedCreate;
CloudedHbSailLive; CloudedHolderCheck; CloudedHouseboats and Live; CloudedMapTag; CloudedPageInSeam (`PsStep`, preload); CloudedRabbitHoleLive;
CloudedRecloud (save, recloud-in x2); CloudedRecloudUnit (x2); CloudedRhQuery; CloudedSaveAll; CloudedSaveGuard (x2); CloudedSaveLoad (x2);
the sliced starts (`SpiFloorStart`, `SpiRequest`) end in `CbPageIn`. All end in `RtIn`. A lot in F is not clouded (`CbIndex` < 0), so most of
these skip it; whether any can meet an F lot is not checked.

Arrival of a far NPC: `VnSim.SetLotHook` (CloudedVenues.cs) calls `CaArrive` (CloudedArrive.cs), which pages the lot in with `CbFirst`; `CaStep`
tries again. During the frozen steps `FpoArriveCancel` keeps the lot in; during the drop `RcSliceFlushLot` ends it first. An unseen NPC with the
far switch on becomes a far Sim instead of paging the lot in.

## For the chain design (lots and far Sims), read from the code, nothing built
- Take-out: begin = `RcOutIter` after the last `RtNpcHold` (CloudedRecloud.cs, "F step 5"); done = `RcSliceEnd`, then `RtAfter`; not begun or
  rolled back = the refusal branch of `RcOutIter` and `FpoArriveCancel`.
- Page-in: begin = `CbFirst`; done = `RtIn` (called for every page-in, any cause); failed = the `pagein-queued FAILED` entry stays queued.
  Not checked: whether every page-in passes `CbFirst`.
- A lot step asks for a Sim in: `RtNpcHold`, `KoHold`, `ClearArea`, `RcRouteClear`, `FpoArriveCancel`, `FpoDropGate`, `CaArrive` / `CaStep` (far take).
  It waits for one only by "(retry)" / "in flight" answers that queue the job again (`RcStep`, at most 60 s). `ClearArea` was not read for this.
- The other way round, a Sim or Play waits for a lot: `WaitForLotHook` / `PwAsk` (15 s), the waiting household Sim of CloudedSliced.cs (30 s).
- Nothing in point 5 reserves a Sim. Order for the chain: the lot first, then Sims by rising id.

Open
- 6: forced steps for G1 and G2, the per-lot record.
- A reader of a lot whose take-out only waits for its retry does not cancel that job yet.
- `CloudedCensusTest.cs` line 1463 models the old 10 ms preload budget.

Must run: native build and selftest, ts3fixes build, selftests playwait, recloud, recloudtrigger, cloudedsliced, cloudedcensus, frozenpageout,
cloudinggates, householdexempt, saveguard, savebarrier, then selftest-all with the mutants; the save matrix (save path changed).

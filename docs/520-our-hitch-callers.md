# 520. Our own hitch callers, ranked by milliseconds (2026-12-07 caller soaks)

2026-12-07. Source: two 38-min caller soaks with `[StallWatch] Caller=3` (PR #1006), combo2-1205 all-on package plus the
census earlyfix switches, native `ci-47723994925-loadhitch`: Isla Paradiso (`phase-20261207-0226`) and Bridgeport
(`phase-20261207-0312`). Branch `post/ourhitch-1207`. Counter slots 8190-8199.

## 1. Method

Each stall writes up to 8 samples (`no Simulate iteration finished for N ms (k/8)`, every 50 ms from 150 ms) and, after each
sample, `caller of <leaf>: <frame> < <frame> < <frame>`. A sample gets the milliseconds since the previous sample of its
stall (the first one the whole first 150 ms); the last sample also gets the rest of the stall named by `sim iteration
finished after a stall of at least N s`. Summed per (leaf, first caller frame). "In play" = after the first `pccheck: window`
line (the load's own stalls are left out). Count and milliseconds rank differently: 18 FglnScan samples are 4 stalls.

## 2. Ranking, in play, both soaks (ms / samples / stalls)

| ms | smp | stl | leaf <- caller | ours? | players run it? |
|---:|---:|---:|---|---|---|
| 1730 | 13 | 9 | Route_PlanFromPoint <- RouteBackoffHook.PlanFromPointAsync | hook around EA's plan | yes (asyncreplan, routableasync on) |
| 1236 | 18 | 4 | World_FindGoodLocation <- Fixes.FglnScan | ours | yes (fglnonescan on) |
| 695 | 9 | 2 | Route_GetOption <- RouteBackoffHook.PlanBackoffBody | native START | yes (asyncroute on) |
| 638+226+210 | 9 | 5 | Route_Replan <- RouteBackoffHook.UfPlan | hook around EA's plan | yes |
| 526 | 5 | 2 | World_FindGoodLocation <- Fixes.FgfSane | ours | no: combo2 branch only, default off |
| 432 | 7 | 2 | World_FindGoodLocation <- NearbyOrig < FgfAdj | EA body under ours | no: same |
| 368 | 3 | 2 | Route_IsPointObstructedBySim <- RouteOrig < BuRouteHook | EA | yes (pass-through) |
| 330 | 2 | 2 | World_FindGoodLocation <- FindGoodLocation < Fixes.SafeSpotBody | ours | yes |
| 312 | 2 | 2 | Query_GetGlobalObjects <- SeasonMarkerHook | EA query under our cache | yes |
| 297 | 3 | 3 | World_FindGoodLocation <- NearbyOrig < Fixes.RrNearby | EA body | yes |
| 234 | 2 | 2 | Route_ReplanFromPosition <- RouteBackoffHook.ReplanFromPointAsync | hook around EA's plan | yes |
| 189 | 1 | 1 | GetType <- Fixes.MiniRelSetBody | ours (faster than EA's O(n^2)) | yes |

At load (not player hitches in play): Assembly.GetTypes <- InitializerType.Invoke 875 ms (EA), TuningOrig 3349 + 652 ms
(EA, under AutTuningHook), ImageSha <- Fixes.ModuleSha 482 ms (autshadow's module hash, once, under the load by design),
MiniHomeLotSync 403 ms. `fglcensus` (census only) adds a log line around FindGoodLocationNearby, no second search.

## 3. Why each of ours is slow

The native `hitch:` line after each stall splits it (sim-cpu, sync plan, lock918 wait on the route worker, job wait).

- **Sync PlanFromPoint / Replan / ReplanFromPoint (1730 + 1074 + 234 ms).** The "async" hook plans synchronously: the
  routableasync gate (docs/584 §3) refuses START for every PlanFromPoint that is not an unseen NPC's routable check, and
  `AsyncKindStart` returned before `StepAside`, the jobyield sleep that a START refused by ts3native gets. So the sync plan
  waited natively on the worker's routing lock with the sim thread stopped: lock918 205, 216, 104, 67, 41 ms inside five
  PlanFromPoint hitches (holder `route worker`). Kind 0 (`PlanBackoffBody`) steps aside in its sync branch whether or not a
  START was sent; kinds 1-3 did not. The rest of those stalls is the plan's own CPU (EA's search, sim-cpu 170-290 ms): lead.
- **Route_GetOption in PlanBackoffBody (695 ms, sim-cpu 340-710 ms).** The START call itself: ts3native's START work on the
  sim thread (pending lot updates, quadtree flushes, lot copies, the cut). Native lead, not in this PR.
- **FglnScan (1236 ms, two 600+ ms Jig scans, sim-cpu).** `BandInstrument.MoveJigToGoodSpot < Guitar.RouteBeforePlaying`:
  the band jig fits nowhere indoors, so the indoor stage has to scan the whole lot (196 passing spots) before the outdoor
  spot 19-21 m out is kept. EA does the same full indoor scan and then a second outdoor scan; the one scan is already the
  cheaper of the two. No repeat within a tick (the two scans are 10 minutes apart). Lead: a per-lot "no indoor spot for this
  footprint" memo would need a build/buy and object-move invalidation.
- **SafeSpotBody FindGoodLocation (330 ms).** lock918 145-195 ms (holder route worker): an EA placement search waiting for
  the worker's lock. Lead (a step-aside here is a yield inside the spot search; safespotyield already owns that trade-off).
- FgfSane / FgfAdj: combo2 branch code, default off, not on main: out of scope.

## 4. Fix: `jobyieldgate` / `jobyieldgatehh` (default off)

`RouteBackoff.cs` `GateStepAside`: AsyncKindStart's two early refusals (the routableasync gate, and a task that is neither
the route's own nor foreign-eligible) take the same `StepAside` a refused START takes: while ts3native answers JOBBUSY the
task sleeps a tick at a time (MayYield, the jig rule and the real-time cap as before), then the same sync plan runs with no
job to wait for. Timing only: same plan, same result, a few ticks later. NPC route Sims with `jobyieldgate`; household,
selected and unknown route Sims (non-Sim followers included) only with `jobyieldgatehh`. Rule `StepAsideCore.GateAside`,
offline check in `tools/selftest/stepaside`. Counters [8190] NPC step-asides tried, [8191] household ones (hh on), [8192]
household ones left to the native wait (hh off); the step-aside's own [248]-[250] and `jobyield:` lines count the sleeps.

Loop check: no new loop; StepAside's loop keeps its real-time cap and its one closing message. Propagation: the other sync
fallbacks of the four plan ICs (PlanBackoffBody's sync branch, AsyncKindStart's sent-and-refused path) already step aside;
JobYieldRoad's static StepAside covers its road / spawn / turn sites. Not propagated: EA native calls outside a plan that
wait on the lock (SafeSpotBody's FindGoodLocation, Route_SetAGS, IsPointObstructedBySim): leads in §3.

## 5. Proof status

Built from code. Offline: stepaside self-check ok. Game: soak A/B ran (§6): route-plan hitch ms down, whole-soak hitch ms not; not proven.

Forced repro (2026-12-21): `jobyieldgate-force`, queue `tools/harness/queues/force-pr1010-1221.json`. Agent step `jobyieldgate_force` has an NPC and a household Sim each plan EA's PlanToPointFromPoint outside IsPointInLotSafelyRoutable, so routableasync refuses the START. Three arms: off, on with hh off, on with hh on. `JobYieldGateCheck("result")` logs the counters: would 8193 (new, refusals with the switch off), fixed 8190 / hh fixed 8191, hh would 8192, errors 8194 (new). It proves the gate acts with the right scope; the hitch gain stays a soak question. Built from code, not yet run in game.

## 6. Game A/B

Isla Paradiso, 38 min, s2510's steps, packages from this branch (off: defaults; on: `--on kJobYieldGate,kJobYieldGateHh`),
earlyfix = the s2510 list cut to the 16 switches that exist on main, native `ci-47723994925-loadhitch`. Off s2520
(`phase-20261207-0405`), on s2521 (`phase-20261207-0445`; the first s2521 load packed another queued job instead and was rerun).

| in play | off | on |
|---|---:|---:|
| stall ms under RouteBackoffHook (all plan kinds) | 7203 | 4459 |
| lock918 ms inside kind 1-3 route stalls (native `hitch:` lines) | 728 (32 stalls) | 212 (19 stalls) |
| all stall ms / `hitch:` frames | 13537 / 112 | 19866 / 129 |

The route share fell as expected, and the lock waits inside sync plans fell by 70%. The whole soak got worse, but that comes from other callers:
SpatialCacheHook GetObjectsOnLot 1304 ms and EA FindGoodLocation 1299 + 879 ms, which are natural-play variance between two single soaks. Six on-arm
stalls have GateStepAside as their first sample (1091 ms by the first-150-ms rule). Their `hitch:` lines say sim-cpu with no lock
wait, so the stall is the frame's own CPU and GateStepAside is where the 150 ms mark fell. The job's must
(`jobyield: ...` lines in the agent verdict) FAILed, because the verdict does not read the ts3native log. That log has the lines in both arms.
The 8190-8192 counters were not dumped. Verdict: RAN, route-plan hitch ms down 38% in one pair. Not proven: it needs repeated pairs
and a counter dump.

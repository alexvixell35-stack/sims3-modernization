# 416. In-play re-cloud trigger (2026-12-11, built, NOT RUN)

Branch `feature/clouded-recloud-trigger-1211` (off `feature/far-clouding-1208y-1211` baa2c92e0). Switch `kCloudedRecloudAuto`
(default ON in the clouding line, needs `cloudedrecloud`). Counters 6265-6270 (scans, starts, outs, refused, cooldown waits,
tight starts). Ledger docs/51 §813. Files: `RecloudTriggerCore.cs` (pure), `CloudedRecloudTrigger.cs`, one call in `CbStep`.

## 1. Policy
- Every 10 s real time (not paused, live mode, no save, no re-cloud job / slice / freeze, world not damaged, active household and
  selected Sim known, no harness re-cloud op in the last 120 s) one scan of the loaded lots.
- Skip: `FarLotExempt` (household home, active lot, selected Sim's lot, a household-scope Sim on it, unknown scope), NPC homes
  (until far-Sim takeover, docs/410 S6), clouded or re-clouded lots, unreadable lots.
- Busy (idle clock restarts): held by the preload ring or a page-in check; seen (`UfLotSeen`); within the household
  distance (default 370 m) of a household-scope Sim or its route end, or within the camera distance (default 390 m) of the camera
  target or eye (both configurable, sec. 1c).
- Ready: idle 120 s (the ring's release hold), 30 s when memory is tight (native op 7, `HpTight`, docs/376 §11.8), no cooldown.
- The farthest ready lot goes to the existing job `recloud:<id>`: frozen sliced page-out (docs/399, docs/370 §114) with every
  never-re-cloud rule (RecloudDecide, object refusals, no de-sim, see below). Refused: 10 min cooldown; "(retry)": 30 s.
- Save while pending: the job waits (RecloudCore.StepRuns); docs/370 §67 save-complete pages in changed out lots.
- Harness (test only): `CloudedBornCheck("recloud-auto:off|on|now|status")`.

- No Sim on the lot and none heading there (queued target, exit slot, posture container, planned route): the trigger never de-sims,
  cancels or fades anyone. `RtNpcHold` reads this in the pre-check, before the facts act and in the same step as the commit (no yield
  up to the native write). An NPC that sets off in between keeps its action; the lot is given up and asked again after 30 s. The
  same holds for object users (`FpoResetScan`), routes (`RcRouteClear`) and arrivals (`FpoArriveCancel`) of a triggered job.
  Built 2026-12-12, trigger selftest green (83 mutants killed), ts3fixes NOT compiled with it yet, not run.

## 1b. Stutter design and the refusal-input stamp (c716db986, 5ae18a320)
- Pre-check first (cheap facts, no Sim walk), then the job walks in 1 ms slices (~700 steps, ~0.7 s of wall time spread over frames); one Destroy stays unsliced (counter 6280).
- Stale stamp = the INPUTS of the refusal rules, not 1 m position cells: per household-scope Sim (UdPlayer) one word (near band, route-end band, on lot, queued target on lot, posture container on lot); other Sims only while on the lot; camera band; the lot in-use set; object ids vs the census (RcStale). A stamp change aborts the walk and retries (never commits stale; counter 6284).
- Bands flip at the release radius minus kStampMarginM = 20 m (anchors 350 m, camera 370 m at the default distances of sec. 1c), so a Sim walking inside a band never aborts.
- Not stamped: NPC routes elsewhere, the refs the walk reads, the census, seed+write.
- Harness (test only): recloud-auto:stale-probe, recloud-auto:cam-home, status hh-out=; queue.ts cloudedrecloudauto is OFF per job except trigger jobs (recloudAuto true).
- Idle: 120 s, 30 s tight [inferred] (I-813-1: 30 s is enough relief without thrash; no data yet).

## 1c. Distance settings (2026-12-12, compiled, selftest cases written, NOT run)
- `kCloudedRecloudDistance` (370 m) and `kCloudedRecloudCamDistance` (390 m). In use: the larger of the setting and the page-in ring in
  force + 20 m, read at every use. Missing, NaN, infinite or <= 0 = the default; larger values are used as they are.
- Household ring 310 m (preload ring): bound 330 m. Camera ring: the larger of 330 m and `CldCamNearM` (docs/1007, 1.415 x Lot LOD
  distance + 32 m): bound 350 m, 476 m at Lot LOD 300. The fixed 390 m of before lay inside that 456 m ring.
- A lot the preload ring itself loaded stays held until 370 m (`PlHeld`), whatever the setting.
- `recloud-auto: distance household|camera set= used= page-in ring=` once per world and again when the value changes; `out-m= cam-m=`
  end the start and out lines and stand before ` round=` in the status.

## 6. NPC homes, minimum live time, cap (2026-12-12)
`kCloudedRecloudHomes` (default off, own -homes variant): an NPC home with no Sim on it and none heading there; gate, household-scope
resident, unknown scope and the live scan's own rule keep it in; nobody is de-simmed. A lot stays in 300 s after any page-in and goes
out at most 3 times per rolling real hour (ledger §843). Open game check: docs/handoff/integration-1212d.md, Homes.

## 8. Routes near the lot, and the summary line (2026-12-13, branch bugfix/recloud-route-refusal-1213, NOT RUN)
Run sv-rcauto-visits, 1212d, about 1229 s from the first start [counted in its log]: 127 starts, 29 outs, 97 retries "a Sim routes to the
lot", 1 stale walk. All 97 were `route=near`: a non-household Sim was routing within 250 m of the lot. None was `route=reach`.
38 named a wild animal, 59 one of 23 other NPCs. 13 waits ended in an out (median 107 s, longest 699 s, times interpolated between log anchors).
The near rule is asked only after the job's own walk, so each refusal also froze the lot for about 1.5 s.
- Needed for safety: a Sim on the lot, using it, with a queued target or route end on it (`RtNpcHold`), or whose planned route crosses it.
- `kCloudedRecloudRouteCross` (default off): `RtNpcHold` also refuses a planned route that meets the lot's box grown by 5 m (pre-check,
  facts, commit, every Sim), and `RcRouteClear` lets a non-household near router pass when its route does not. No route, a blind or
  unreadable route (since 2026-12-14 for an NPC: within 250 m), a rider, or a seated Sim in a standing vehicle holds the lot. A route longer than its segments holds only lots within
  its length + 5 m of the Sim (2026-12-13; before: every lot, 52 rounds refused in sv-rcauto-visits 1212e); a household, selected or
  unknown-scope Sim's route holds every lot as before. The refusal line names the branch: `held=<branch> segs=<n> len=<m>`.
  Household, selected and unknown-scope Sims block as before (`PendingRoutes`). Nobody is cancelled, faded or moved.
- Blind routes (2026-12-14, NOT RUN): a known NPC whose route (or whose vehicle's route) cannot be read holds only the lots within 250 m
  (`BlindHolds`), the near rule from before this switch; household, selected and unknown-scope Sims hold every lot as before. Runs
  sv-rcauto-hh and sv-rcauto-stale (set fold-mbx-1214b, EA) refused every ready lot in 17 of 18 rounds; 89 of the 130 refusals came
  from an NPC with a blind route (often one NPC for the whole round), mostly seated in a car that was not routing or had no readable segments.
- `recloud-auto: step max us=N at=<phase> route-walk-us=N` names the step behind each new maximum over 2 ms (round and job).
- Always: `recloud-auto: sum min=N out=N refused=N asks/lots: reason=asks/lots; ...`, at most one line per 10 minutes.
- Pre-mortem: segments that are not straight (length check, ledger §859); a Sim that replans across the lot after the commit meets an
  out lot as on any other day (`CaArrive`).
- Rabbit holes (design, not built): `RtNpcHold` counts every Sim with `LotCurrent == lot`, also NPC workers kept inside, so with
  RabbitHoleCloud=1 the trigger cannot take such a lot while one is inside. Fix: skip `RkStays` Sims at the facts and the commit and
  `RkHiddenOn` Sims in the pre-check; first prove that a worker who leaves between facts and commit (`RkExit`) stops the job.

## 2. Static review
Diff read against §1: every rule maps to one core line, each with a mutant (25 killed, 0 survived). Household-scope Sims are
only anchors; no household Sim is touched by the trigger itself.
Static review of c716db986 + 5ae18a320 against 1b: RcGen reads only UdPlayer/household words and writes nothing; stale abort leaves the lot loaded; the three test ops refuse household, selectable and unknown-scope Sims and are off unless a harness call; each core rule has a mutant (74/74 killed: core 47, wiring 27).

## 3. Pre-mortem
- Default ON: existing repros far from the household may see extra re-clouds after 120 s idle (mitigated: any harness re-cloud
  op quiets it 120 s; `recloud-auto:off` for repros that need a fixed world).
- Each refused ask walks Sim references on the sim thread (~0.7 s worst, docs/370 §29): cooldown 10 min bounds it.
- Stale rate now only on band crossings and camera moves: a camera pan near the lot aborts (retry 30 s); an NPC arriving on the lot aborts; walk ~700 steps at 1 ms.
- Walk longer than expected (I-813-4 ~0.7 s) would spread over more frames: queue c3 reports job-max-step-us (target under 2 ms).
- 370 m on small worlds may leave no candidate (no gain, no harm).

## 4. Tests
`node tools/selftest/recloudtrigger/run.ts [--mutate]` (74/74). Queues (dry-run, 0 reachability errors, not armed): recloud-trigger-c1-1211 (out + save/reload), c2 (household 15 min, hh-out=0), c3 (stale walk), hitch (timing ABBA ON/OFF on Baseline-BP-Spring, -pc package with kCloudedBornIdentity off, needs quiet machine; the Baseline-BP-Spring save must be in Saves/). Generator tools/harness/gen/recloud-trigger-1211.mjs. Counters 6279-6284.

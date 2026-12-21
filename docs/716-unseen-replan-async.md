# 716. Unseen NPCs' own Replan as a route job; boattrip's start plans through the async START

Written 2026-12-10. Static analysis of the IP soaks s2781-s2784 (log leads 1210a, leads 1 and 5) plus the existing docs; built
from code, **default off, not yet run in game**. Switches `replanasyncnpc` and `boattripasync` (ts3fixes), counters 8770-8774.

## 1. What the soaks show

- Hitches >= 100 ms whose stall stack is `Route_Replan < RouteBackoffHook.ReplanAsync < UfPlan`: 42 in four 38-min IP soaks,
  11.0 s in all, max 497 ms. `PlanFromPoint < PlanFromPointAsyncBody` adds 10 (2.6 s), `ReplanFromPointAsync` 3 (0.8 s).
  16 of the 21 hitches >= 250 ms name `kind 1 ... why 0 marked <npc> own task`: unseen NPCs, on their own task.
- The native route-kind line reads `own Replan 0/0/0` against `own Plan 5524/108/2`: no Replan ever ran as a route job.
- `RouteBackoffHook.BtStart` (boattrip, after a failed walking plan of a townie) plans again synchronously: 7 hitches, 1.9 s,
  max 380 ms.

## 2. Why Replan (kind 1) is still synchronous (the constraint)

- The managed side already sends the own kind-1 START (`AsyncKindStart(1)`, switch `asyncreplan`, default on). ts3native
  refuses it because the release ini has `[RouteAsync] Kinds=2`: only own PlanFromPoint is hooked (for routableasync).
- docs/136 §3.6 (2026-10-21): `Kinds=3` for **every** Sim was measured and dropped: the plan time came back as sim waits
  (keyed waits +7.4 ms/s, pump +9.0). That build had no scope gate, no kind deadlines and no JobYield.
- docs/250 §12.2 and docs/288 §4 rebuilt it for unseen routes only: `ArOwnGateOk` (always on with any Kinds bit) starts an own
  kind 1-3 START only for a route ts3fixes scoped unseen (scope 2, op 11, sent by `UfPlanBody` right before the START), and with
  `KindsMode=1` only while H2Ic (7 slots, Mode 1) and RefcountGuard (Mode 1) are on. Both guards are on in the release ini since
  2026-11-19. docs/288's decision rule (I-517-4: unseen own Replan sync time >= ~3 ms/s on BP or IP) and its correctness and
  timing queues (`offload-a2-kinds-correct-1118`, `-time-1118`) never ran. Kind 1 was **parked for lack of data, not rejected
  as unsafe**.
- Hard limits that stay: a route being followed (`Active`), a nested native->managed call (`NoYield`), M1 and a full queue are
  refused natively and plan synchronously; household, selected, seen-NPC and unknown-scope routes never start a job.
  An own Replan job is cut at `KdOwnReplanMs` (250): the failed replan then takes EA's own failure path (ReplanFailure /
  RouteFail, the interaction's retry), then backoff, as for any cut own job (docs/197 §3).

So the smallest change is turning on what exists for the Sims it was built for, and giving the A/B a runtime switch: `--ab
asyncreplan` (arMode) flips every kind, including the shipped kind-2 routableasync jobs, and `Kinds` is read only at load.

## 3. replanasyncnpc (RouteBackoff.cs `RpaKeepSync`)

In `AsyncKindStart`, before an own kind-1 START (not the watchdog's tagged one):
- ts3native's `Kinds` lacks bit 1 (q 11, asked once; the release ini): nothing changes, the START is sent and refused as today.
- `Kinds` has bit 1 and the switch is off: the START is not sent (no kind-1 job starts; the A/B's off arm), counted [8770].
- Switch on: the START goes out only when this plan's scope answer is unseen (op 11 for this route handle, the value
  ts3native's gate peeks) and the Sim is not a household Sim or a pet, counted [8771]; otherwise kept sync, [8772].
- A START kept here steps aside (`StepAside`, jobyield) exactly like a refused one, then the sync plan runs as today.

Rules: the plan is EA's own Replan, run on the worker while the Sim's task sleeps; no teleport, no clip, no path change.
Household and selected Sims keep EA's sync path (both here and in ts3native); no hh variant. Player orders are untouched (a
player-ordered Sim is household). Needs `[RouteAsync] Kinds=3` (ini, the A/B sets it in both arms); the release ini stays
`Kinds=2`.

## 4. boattripasync (BoatTrip.cs `BtPlanOrig`)

BtStart's two extra walking Plans (the on-foot retry with water and boat planning off, and the unseen Sim's plan from another
shore) go through the own kind-0 START that `PlanBackoffBody` sends (docs/18, shipped for every Sim's own task): the townie's task
sleeps while ts3native plans. `AsyncEligible` keeps it to the Sim's own yielding task; a refused START steps aside and plans sync
as before ([8773] started, [8774] refused). The route options BtStart changes stay set until the plan is collected (its finally
runs after the collect). BtStart already runs only for townies (`BtTownie`). The boat-start `PlanFromPoint` with `BeginAsBoat`
stays sync: an own kind-2 START is taken only for routableasync's checks, and BeginAsBoat in a job is untested.

## 5. Remainder (not built)

- Replans of a followed route (`Active`) and from portal or state-machine callbacks (`NoYield`) stay sync; the soak's split of
  `arRefusedReplan` reasons sizes them.
- The `sync plan 451 ms failed, 151 ms past its deadline, entry Route_PlanLocked (no IC)` overrun (terrain raycasts between
  deadline checks) is not touched. With `Kinds=3` the Replan IC is hooked, so a sync Replan then runs through A10's `SyncIc`
  (docs/176 §3: `SyncCapMs` and `PlanDeadlineMs` apply to non-own reasons).
- ReplanFromPosition own STARTs (Kinds bit 4): not included (docs/288 §7).

## 6. Tests

### 6.1 Offline (done)
build-fixes (refs-resolve 0), build-agent, registry check (8770-8774 clean), fix-repro-check, pr-preflight; queue dry-runs.

### 6.2 Correctness on the Deck: `tools/harness/queues/replanasync-soak-1210.json`
IP natural 38 min, one arm, `Kinds=3`, `replanasyncnpc` + `boattripasync` + `boattrip` on. Pass:
- ini read back: `route async A10: Kinds=3 ... hooked mask 7`, `OK H2 IC window: 7 of 7`, `OK refcount guard (Mode=1)`.
- `replanasyncnpc_sent >= 1`, `replanasyncnpc_notunseen >= 1`, `replanasyncnpc_keptoff < 1`; native `arStartedReplan >= 1`,
  `arCollectedReplan >= 1`, `arScopeRefused >= 1`, `arPrereqRefused < 1`, `hhTooLift < 1`, `arMismatch` and `arOrphan` 0.
- 0 script errors; `npcstallend`, `standwait ... end timeout` and stuck-Sim counts per hour not above s2781-s2784; no
  household Sim in any kind-1 job line; no Sim standing still with a failed `Replan` streak (routefail lines per Sim).
- Hitches with a `ReplanAsync` stall stack well below s2781-s2784's ~10 per run (read only as a hint; timing is §6.3).

### 6.3 Timing on the Windows PC: `tools/harness/queues/replanasync-1210.json`
Rewind-paired A/B (needs the `repeat` key of work/harness-1207 and Apex + the bridge, docs/270), IP, 8 copies per job, ABBA on
the runtime switch, `Kinds=3` and the guards in both arms. Job `ip-replanasyncnpc-ab` (replanasyncnpc) and
`ip-boattripasync-ab` (boattripasync, boattrip on in both arms). Pass, per job, from `arm-ms.ts --paired` and `hitch-ab.ts`:
1. Sim-thread route time plus every route wait (route + rtLock + rtOtherLock + rtJob, keyed sim waits) is down, paired
   interval below 0; the waits alone must not rise by more than the route time falls (docs/136 §3.6 is the failure to rule out).
2. Hitches >= 100 / >= 300 ms with a `ReplanAsync` (or `BtStart`) stack fall; p99, p99.9, max and counts >= 100 / 300 ms of all
   hitches no worse.
3. Correctness as §6.2 in every on copy; `replanasyncnpc_keptoff >= 1` and `arStartedReplan` 0 in off copies (the arms differ
   only in the switch).
Regression: both switches stay off; `Kinds` stays 2.

### 6.4 Counters and exemption (2026-12-21)
Both switches stay exempt from a forced repro: they are pure speedups (the same EA plan run as a route job), so there is no
wrong state to force. `ReplanAsyncCheck("replanasyncnpc"|"boattripasync", "result")` logs
`<sw> result (switch on|off): would ..., fixed ..., errors ...`. replanasyncnpc: would 8770 (now unseen NPCs only, switch off),
fixed 8771, errors 27310. boattripasync: would 27311 (switch off, yielding task), fixed 8773, errors 27312. Built from code,
not yet run in game.

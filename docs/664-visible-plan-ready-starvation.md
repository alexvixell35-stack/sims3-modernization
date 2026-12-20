# 664: visible Sims wait for a route job that is already done (readyowndone)

2026-12-10, static + one player log (build 0.36.310-m1203d, Isla Paradiso, ~2.7 h), built from code; A/B s2864/65 and s2868/69 (contributor); ON in v0.3.5 after its in-game proof on EA 1.69 (§8).
Switch `readyowndone` (ts3fixes, ON in v0.3.5, §8; needs `jobyieldready` and a ts3native with JOBBUSY op 3), counters
[6036-6038] ([6039] spare), native log line `route jobs ready own:`, native selftest `TestJobYield` case 7.

## 1. How an async plan runs [verified, code]

- ts3fixes `RouteBackoff.cs` `PlanBackoffBody` sends START (GetOption bit 58); ts3native `AsyncStart` puts the job in one of 32
  slots (`g_jobs`). **One worker thread** (`WorkerMain` -> `ServeAsync`) runs the jobs one at a time, each the game's own route IC
  under `+0x918`.
- Order: oldest START first (`seq`). `[RouteAsync] PlayerFirst=1` (docs/631, ON) serves a job ts3fixes `playerfirst` marked
  (household / selected Sim, UserDirected work) before older unmarked ones; an unmarked job is passed at most 8 times
  (`playerfirst-core.h`). On-screen NPCs (why 4 / 6) are not marked.
- The task waits in `AsyncWait`: `GetOption2(READY)`, else `Simulator.Sleep(0)`, i.e. **one poll per frame of that task**;
  `kAsyncMaxPolls` 1000. No other poll interval exists.
- `jobyieldready` (ON since 2026-11-19, docs/800): before each READY poll the task asks JOBBUSY (`jobyield.cpp` `JyBusy`, on
  the probe route, handle 0) and **skips the poll while any job runs**. Reason: READY's `DiscPoll` forces a footprint drain
  (waits for the running job with the sim thread stopped) once the oldest deferred record is >= 250 ms old.

## 2. Where the visible-plan time goes [measured, the log]

- The queue is almost never deep: PlayerFirst jumped **2 times** in the whole session (jobs passed 2); the worker ran 6,382
  jobs, 150 s of job time; per minute 1.5-7 s of job time (3-12% busy). Queue order is not the cause.
- But the worker runs in bursts: a seen NPC's `GoHome` replanned every few frames (jobs 1542-1580, 60-244 ms each, result 16),
  with foreign plans in between. George Felder (household, why 3) planned at 1219472328: his job (seq 1556) took **0 ms** and
  was done right after job 1555; his plan still took 1,328 ms, while jobs 1557-1563 (>= 918 ms of failed-job time alone)
  ran back to back. That is the JOBBUSY gate: his task skipped READY each frame because *another* job was running. Same
  window: Marlena Ladd 1,688 ms, Jiro Wang 1,922 ms, Nina Alvarez 1,047 ms, Petro Alvarez 1,156 ms, Yasmin Fuller 1,125 ms.
  Session: 6,155 JOBBUSY "busy" answers (each one frame of some task skipped; StepAside asks included).
- Not this mechanism: Michael Felder 495 s and George Felder 112 s (SimClock moved 58 and 8 ticks: game paused or the sim
  stalled; a 57 s sim stall is in the log), George Felder 6.8 s / Richie Ralston 7.0 s (SimClock at ~4 ticks/s: slow frames).
  The `tick` in `ufplan` lines is `SimClock.CurrentTicks` (game time), not frames, so it cannot show frame stalls. Cory
  Pierson 15.4 s had only ~9 jobs in the window: the log cannot tell why.
- What `ufplansplit` would show per slow plan: `pre` (before START), `wait` and `polls` (the frame polls), `maxPoll` (the
  longest frame slept through), the job's own time. Starvation reads as many polls, a short job and a short `maxPoll`; slow
  frames as few polls with a long `maxPoll`; a pause as one huge `maxPoll`.

## 3. Fix: readyowndone

JOBBUSY op 3 (`GetOption2` hi `0x85000000`, lo 3) asked on the plan's **own** route (`ReadyOwnBusy`). ts3native
(`JyReadyBusy`) answers as op 0, except "not busy" when that route's job is `J_DONE`, from the current routing epoch, and
`DiscDrainDue()` (the exact `DiscPoll` force test) is false. READY then finds the job done and arms the collect; `IcCollect`
copies the stored result with no wait.

- Exact: same planner, same options, same job, same stored result; only the frame it is collected on moves. READY's
  `DiscPoll` does nothing while a job runs unless a drain is due (that case stays busy); `P5cFlush` refuses while a job runs.
- Stays busy (unchanged): own job queued / running / parked / skipped / from an older epoch (their READY or collect would plan
  synchronously behind the running job), nested native->managed call, JobYield off (then never busy, as op 0).
- No Sim scope: every plan that waits benefits; visible Sims are the ones a player sees standing.
- Older ts3native (before op 3, e.g. 0.36.311-m1203m, 0.36.366-cc1216): op 3 falls through to EA's GetOption, which answers
  **busy** (corrected 2026-12-20, docs/2237; first written as "answers false"). Every async wait then skips READY up to the
  1000-poll cap. `readyownguard` (docs/2237) catches it; without it, use a ts3native with op 3 or turn `readyowndone` off.
- Risk: after the collect, EA's plan tail and the Sim's next routing calls may take `+0x918` while another job holds it (lock
  pump, `pump ... ms (n waits)` in the `route async:` line). That is what every collect did before `jobyieldready`; watch it.
- Not changed, same shape checked: `StepAside` and the JobYieldRoad sites ask JOBBUSY before a synchronous plan / footprint
  flush that really waits for the running job, so "any job runs" is the right test there.

Counters: [6036] asks, [6037] not busy (READY polled), [6038] busy (poll skipped). Native: `route jobs ready own: asks, own
job done and READY let through, of those with a footprint drain due (kept busy)` (sim thread statics, no counters layout
change).

## 4. Tests

- Native `TestJobYield` case 7 (real worker, two 300 ms jobs): kH1 done while kH2 runs -> op 3 not busy for kH1, busy for
  kH2; busy for kH1 with a drain due, with a bumped epoch; not busy nested and with JobYield off; kH1 collected with no wait.
  Compiled with clang-cl (`/Zs`, i686, xwin); runs in CI (MSVC).
- ts3fixes builds (Roslyn); `fix-repro-check` EXEMPT (timing only, judged by the A/B below).

## 5. A/B to run

Isla Paradiso, the s2852 / s2853 steps, two loads, `ufplansplit` on in both, `readyowndone` off / on, native from this
branch's CI. Metric: wall ms of `ufplan:` lines with why 3 / 4 / 6, p50 / p95 / max, plus `planwait:` polls; guards:
`route async:` pump ms and waits, hitch_watch over_200 / over_500, `route jobs ready own:` let-through > 0 in the on arm.

## 6. Pre-mortem

- Built from code, NOT RUN in game; the native part is built by CI only. The gain is inferred from one log (§2): it may be
  small if most slow visible plans are slow frames or pauses rather than skipped polls.
- After the earlier collect, EA's plan tail may take `+0x918` while another job holds it (§3 Risk): a pump wait moves from
  "skipped polls" into "lock wait". Watch `route async:` pump ms in the A/B; if it rises, the switch stays off.
- A drain-due answer stays busy, so a task can still wait behind a long run of jobs when footprint records age past 250 ms.
- An older ts3native answers op 3 as false (never busy), which is `jobyieldready` off for that task, not a crash.

## 7. Static review

Read the diff (RouteBackoff.cs AsyncWait, jobyield.cpp `JyReadyBusy`, discourage.cpp `DiscDrainDue`, ts3native.cpp
GetOptionHook) against §1-3. `DiscDrainDue` is `DiscPoll`'s own force test without the drain; `JyReadyBusy` keeps op 0's
early outs (not the owner thread, JobYield off, nested invoke, no running task, `CanYield`) and only adds the "own job done,
same epoch, no drain due" exit; otherwise it serves a pending invoke and answers busy as op 0. The switch read is behind
`jobyieldready`, so with either off the old path runs unchanged. Tidied a comment the edit had moved onto the wrong line
(ts3native.cpp `g_jyParkedN`).

Household (gate WARN): the flagged lines are the existing `skipped` poll flag in AsyncWait and the selftest's "deferred" /
"cap" words in jobyield-test.h. readyowndone is not a cap, skip, throttle or teleport on any Sim: it lets a plan collect
its own finished job sooner, with the same planner, job and result, so household Sims get the vanilla result with less
wait (CLAUDE.md: proven-exact speedups stay for controlled Sims). No exemption is needed.

## 8. In-game proof (2026-12-13, PASS in the 6th run: ON in v0.3.5)

Result: PASS on EA 1.69, queue `v035-proof-1213-ea`, job `bp-readyowndone-proof-ea`, 17:30 PHT, build b9cd21be7 (the corrected check).
Off arm: asks +0, native let through +0, 1785 polls skipped. On arm: asks +594, READY let through +380, native +89. All six route
hashes of the selected Sim are equal (CF5848C5, 3 off, 3 on). 0 script errors, 0 forbidden log lines. `verdict.ts` first called the row
HOLLOW because no counter family is named after the switch; it now reads the repro's own `value_check` marks (`STEP_PROOF`).
Not covered: a run on Steam 1.67 (same code path, offline selftest only).

### The five runs before it

The switch was off while no run had passed (Rodney's rule: on only with a passing fresh repro). The
fifth run (12:33 PHT, build a3d1955f5, EA 1.69) failed through a fault in the test, not in the switch. Its last check compares
six route hashes, but the pattern expects `}` right after `"sig"` while the agent's answer has `"paths"` there, so it cannot
match any answer. The answer itself is what the check was meant to accept: all six hashes are equal (CF5848C5, 3 off, 3 on).
The steps before it passed: off arm asks +0 and native +0 with 1544 polls skipped, on arm asks +611, let through +370, native
+71. This is not a PASS: the step after it (switch still on at the end) did not run, the 9 minutes of play were cut short,
and the run before it (10:22) had three different hashes in the on arm. That run was put down to the Sim's own route moving
her start point, which the last run supports but does not prove. Next: correct the pattern, with the real answer as its test
case, run once more, then decide for a later release. The two runs of 2026-12-12 (UTC) and the 10:05 run failed earlier, on the
household route itself.

Rodney 2026-12-13: the switch ships on only if a repro shows that it runs. Repro `readyowndone-crowd` (queue `v035-proof-1213-ea`, EA 1.69, Baseline-BP,
both arms in one load). It is forced stress: 20 spawned Sims get one Go Here in the same tick, several times per arm.

- Off arm: [1275] must rise (plans did wait behind other Sims' jobs), [6036] and the native let-through count must not.
- On arm: [6036] and [6037] rise, and the native `route jobs ready own:` line itself counts at least one own finished job let
  through while another job ran. Without that the run is hollow, not a pass.
- The native counts are not in `/native`. The steps `value_mark` / `value_check` (fixes-require.ts) read them from the once-a-minute log line
  and wait for the next `route jobs sim waits:` line, written just before it, so a value from before the window is never used.
- Household: one route of the selected Sim is planned again 3 times inside a wave of each arm (`route_replan`). Every on-arm
  route must equal one of the off-arm routes (hash of path points and destination).

The EA 1.69 address exists: `OK   detour Route_GetOption` is in EA logs of 0.36.338. Pre-mortem: the crowd may change the
household route between the arms (other Sims as obstacles); that fails the job although the switch is fine, so compare the six
`sig` values before switching it off. Off: `kReadyOwnDone` false in `Instantiator.cs` and `False` in `build-fixes.ts`.

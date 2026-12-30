# Far-Sim switched itself off in a real run (2026-12-13): detection, tests, candidate fix

Branch `bugfix/far-standdown-1213` on `feature/far-sim-1212e`. Built, tested offline, **not run in the game**.
The triage (cause not proven) is the second half of this file, unchanged but for its title.

## Done (one commit each)

| Commit | What |
|---|---|
| `bb99c8fce` | Stand-down log line. `farsim: stood down reason=<audit, clamp, nraas, caller> tick= householdInFar= hhCaught= drift= ownerConflict= sims= more=` and one `farsim: stood down sim: counted= id= state= scope= via= tick= name= fact= inPass= destroyed= desc= body= autonomy= household= active= parked= held=` line for each counted Sim. Written before the promote, no line cap, at most 32 Sims a world (`more=` counts the rest). The Sim's facts are read when it is counted, not at the stand-down. No behaviour change |
| `66be850aa` | `farsim: hour far= held= goFar= demotes= takes= stood=` once a sim hour and at the first far Sim of a world |
| `e3bed6fb2` | Candidate fix: `Ft4Demote` drops the record right after `s.Destroy()` (`sFsSims.Remove(id); FsOffHhLot(id); sFs.Gone(id);`) |
| `6067729fa` | Proof package in builds.json, queue `event-crowds-standdown-1213.json`, repro `far-standdown-clockjump-sv` |
| `951b8a1fc` | Tests notice a stand-down: queue.ts never-allowed line, far-arm queue rules, `liveness-ratio.ts --native`, docs/51 rows V-1213-20 to 26 (a follow-up commit kills one surviving mutant and updates this file) |

### The fix, checked in code first
- The record is not needed after the demote [verified in code, docs/51 V-1213-23]. The hold lives in `sFt4`: rebuild, wake-first, save and travel flush and the far career read that. `LgIdle` and `EcIdle` fall back to EA's own state for a hold with no row. The FS-16 harness check (`FarSimT4.cs:382`) already expects no record. `FsGonePoll` dropped the record one frame later anyway; the fix only moves that drop forward.
- `FpAbandon` is unchanged. The triage wanted a park-entry test there; it is not needed (with no record `Forced` does nothing) and it would change the unload take, which drops the park entry and relies on that `Forced`.
- Household protection is unchanged: unknown scope is not exempted, the limit stays 0, the machine does not come back by itself, `FsExcl` errors stay unknown scope. Tests: a record that still exists and answers household, selected or unknown scope stands the machine down through the drain, a forced event and the audit (9 cases in `FarSimTest.cs`).
- Still inferred: that this window is what fired on 12-13. The fix covers both ways a half-disposed Sim could be asked (a due entry or audit in the next frame, and the parked task's `finally`).

### How a stand-down is noticed now
- **Any job, any queue:** `farsim: stood down reason=audit` is in `NEVER_LOG` of `queue.ts`. Deliberate stand-downs (`reason=clamp` of repro `farsim-own-clamp`, `reason=nraas`) are not that line.
- **Far arms** of `event-crowds-1212`, `liveness-visible-1212`, `liveness-visible-1212-more`, `far-search-1212`, `far-smoke-1212` (Steam originals and EA copies): forbid every `farsim: stood down` line, `farsim: hour ... stood=1` and the older gate line; require a far Sim from the hour line (`far`, `held`, `goFar`, `demotes` or `takes` above 0). `far-newrepros-1212` and the `lvv-*-hk` arms: forbids only.
- A queue pinned to a build from before this branch has no `farsim: hour` line: its far arms FAIL on the missing far Sim. That is intended: repin to a set built from this branch.
- **`liveness-ratio.ts --main <job logs> --vanilla <job logs> --native <ts3native.log of each main run>`**: stand-down = FAIL, no far Sim or no log = HOLLOW, before the place rules and with `--stats` too. It also reads the lines of older builds. The five saved EA logs come out as the triage read them (docs/51 V-1213-26).
- Not done: the two liveness drafts in `docs/handoff` (`liveness-release-gate-1212`, `liveness-visible-1212-parts`) have no far read-back to tell their far arms by; the other far queues (`clouded-desimfar-*`, `far-career-step-*`) rely on the never-allowed line alone.

### Offline results
- Mutants [run, one at a time, `git diff` clean after each]: `FarSimModel.cs` 12 of 12 killed (check `node tools/selftest/farsim/run.ts`); `liveness-ratio.ts` 74 of 74 (21 new); `queue.ts` 19 killed, 5 survived. The two new `queue.ts` mutants are killed. The 5 survivors are older and not about this change (`audit failure ignored`, `missing pins waived without --no-preflight`, `missing pins never waived`, `--only not passed to the audit`, `audit exit override ignored`): the file's self-check does not reach them. Open for whoever owns the audit wiring; the record in `probe-out/mutation` of this worktree lists them as survivors.
- Both editions compile: `build-fixes.ts` with `TS3_REF_DIR` = `game-copy/assemblies-ea169` and = `game-copy/incoming-steam167/x/assemblies-steam167` [run].
- Selftests run one by one, all pass: farsim, farreplay (trace and replay equal), farsimshells (60 of 60 core mutations, 54 of 54 shape checks), farsimown, farsimlive, farsimpark, farsimring, farsimvisit, farsimt4, farsurface, liveness, queue.ts, liveness-ratio.ts. `selftest-all` and `gate-check.ts` were NOT run (brief).
- `queue.ts --self-check` fails on this laptop when `TS3_LAUNCH=ea` is set in the shell (its launch-direct case); run it with `env -u TS3_LAUNCH`. Older than this branch.

## Proof run (not started)

Package `game-copy/ts3fixes.package.far-standdown-1213-ea169-main-eventcrowd` (sha256 `e51bcd7fb7ca...`, tuning `6f3c88173342`), on this laptop only.
Managed build of `e3bed6fb2` for EA 1.69, tuning equal to `far-sim-1213-ea169-main-eventcrowd` (14 switches on) plus the new `kCloudedTravelHold=False`.
It runs with `ts3native.asi.far-sim-1213-ea169`: the native source differs only in the version string.
Not the same as the 02:44 run in one more way: the package also holds the managed clouding changes of 1212e (save guard, travel hold, re-cloud). The jobs do not save or travel.

Queue `tools/harness/queues/event-crowds-standdown-1213.json`, dry run rc 0, preflight ok (one WARN: `liveness hour:`, the same as the original queue):
1. `ev-on` (about 20 min): the far arm of `event-crowds-1212-far-sim-1213-ea169`, unchanged but the package.
2. `sd-clockjump` (about 12 min): repro `far-standdown-clockjump-sv`, the first ten steps of `event-festival-fall-sv` up to the 20 h fixed-time step, then 3 sim hours. Needs `demotes=` above 0.

`gateWaived` is set in the queue from the permission relayed in the brief (no-save proof runs). The older handoff said only Rodney sets it: he confirms by starting the run.

Start, from the main checkout:
```
TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/chain.ts start standdown-1213 --stop-on-fail .claude/worktrees/far-standdown-1213:tools/harness/queues/event-crowds-standdown-1213.json
```
Read it: `node tools/harness/chain.ts status standdown-1213`, then the job rows.
- PASS on both: a far Sim was held through the clock step and the machine stayed on. Two clean runs call it fixed (crash-cause rule); this is run one.
- FAIL with `farsim: stood down sim:` lines: they name the Sim and the cause. `body=0 held=1` = the demote window is not closed (wrong fix). `active=1`, or `fact=selected` / `activeHousehold` = the audit was right: stop, triage that path before any release. `fact=error:...` = `FsExcl` threw, the type and method are in the line.
- FAIL on the missing far Sim only: hollow, nobody was taken before the jump (timing); rerun.

## Left
- The proof run, and a second clean one.
- `selftest-all` and `gate-check.ts` on the branch head before any fold into `merge/integration-1212e` (not this lane's job).
- A full EA and Steam build set from this branch (native too) so the liveness, search and smoke queues can be repinned; Alienware builds the Steam side.
- The other open candidates of the triage (an NPC that really lost household or autonomy after the jump, an exception in `FqOppTie` / `FbClass`) need no code now: the new line tells them apart.

---

# Triage (2026-12-13, before the build)

Status: triage only. No code changed, nothing built or run. Line numbers: `mods/ts3fixes/src` at `bff4049bf` (the build of the run).
Run: queue `event-crowds-1212-far-sim-1213-ea169`, job `ev-on`, started 02:44 PHT (EA 1.69). Job and liveness ratio both passed.

## Result

- The machine's own audit stood it down. After that no NPC goes far until the next world load. [verified: log line 3175, `FarTake.cs:48-70`]
- **Which counter fired was not logged.** The stand-down writes no line of its own (`FarSimModel.cs` `StandDown`). The values exist only in counter slots 1792 householdInFar, 1793 hhCaughtInFar, 1794 driftHousehold, 1796 ownerConflict, and the run saved no slots.
- False alarm or a real household Sim: **not proven**. A false alarm is likely [inferred]: the only far Sim the log names is Agnes Crumplebottom, an ordinary NPC (active household: Alto).
- The gap is in our tests too: nothing fails when the machine is off.

## What the log proves

| Log line | Event |
|---|---|
| 2672 | last tick stamp before the jump: tick 18060 |
| (repro) | fixed-time step "clock -> 4:00": Sunday 8:00 to Monday 4:00, 20 h or 45000 ticks in one step |
| 3171 | first far-Sim frame of the new hour (`liveness hour`) |
| 3172 | `farcareer: detach` Agnes: her Sim object is already disposed (the detach needs `CreatedSim == null`), so she was parked and then demoted to a placeholder |
| 3174 | tick 108388 |
| 3175 | `far gate closed (first missing stood down)` |
| 3176 | tick 108389 |
| 3420-3433 | Agnes is rebuilt before a due alarm, career attached again |
| 3678 | event crowd: `back-far=0` |

The stand-down came within about 200 ms of the clock jump, right after a demote. The jump makes every due plan entry, dwell and EA alarm due at once.
Demotes are one a frame and only Agnes was demoted, which fits a stand-down within a frame or two [inferred].

## Which check

Four counters feed `Audit` (`FarSimModel.cs:715-727`), and three more routes call for a stand-down directly.

| Route | Verdict |
|---|---|
| `FsoClamp` bit 8 (`FarSimOwn.cs:45`) | ruled out: it prints `farsimt3: clamp`, not in the log |
| NRaas StoryProgression rule (`FarSimNraas.cs:58`) | ruled out: it prints a line, and NRaas was not loaded |
| `CDriftHousehold` | ruled out: the log says `drift 0`, `FslDrift` returns at once |
| harness check `FarSimOwnCheck` | not in this repro |
| `CHouseholdInFar` (audit itself) | open |
| `CHhCaughtInFar` (`DueOne`, about `FarSimModel.cs:682`) | open |
| `COwnerConflict` (`FarSimOwn.cs:62`: second claim of a row, or an NRaas touch) | open; unlikely without NRaas |

Any error inside `FsExcl` (`FarSimShadow.cs:468-513`) and a Sim without autonomy or household also count as "unknown scope", so the first two counters can rise for an ordinary NPC.

**Disproved:** "the audit reads the Sim destroyed in the same frame as unknown scope" (first interim report).
EA's destroy only queues the object; its handle is erased in the next script tick (docs/361 §6.5 item 5, docs/51 V-631-10).
`HasBeenDestroyed` is still false in the demote frame, and the next `FsFrame` starts with `FsGonePoll`, which drops the record before the drain and the audit.
`Sim.Destroy` itself leaves autonomy, household and description in place [verified: EA 1.69 IL].

### Best open candidate [inferred, not seen live]

`Ft4Demote` (`FarSimT4.cs:292-327`) destroys the Sim but keeps its record until the next `FsGonePoll`. In between:

1. The demote drops the park entry and destroys the Sim. The record stays FarHome, with a plan entry that may be due: the drain takes 8 entries a frame (`DueBudget`).
2. In the next script tick EA disposes the Sim: `CreatedSim` and `mAutonomy` become null. The object handle is erased last, so `HasBeenDestroyed` is still false during the dispose.
3. If the parked task's `finally` runs at that point, `FpSleep` (`FarSimPark.cs:180`) calls `FpAbandon` (:211). It does not check that the park entry is already gone and calls `sFs.Forced(id, now, WEaPush)` (:220).
4. `Forced` settles due entries first: `DueOne` asks `FsExcl`, finds no autonomy, answers unknown scope and adds 1 to `CHhCaughtInFar`.
5. `FsGonePoll` drops the record, but the counter stays. The next `Audit` stands the whole machine down.

Steps 1, 2, 4 and 5 are read in code and IL. **Step 3 is not proven**: whether the engine runs the `finally` of a destroyed sleeping task, and when (docs/355 P4 is inferred for the same reason).
Second candidate: an NPC whose household or autonomy really was missing after the 20 h jump, or an exception in `FsExcl` (`FqOppTie` and `FbClass` have no catch of their own).

## Smallest change

**1. Detection line (must; the cause cannot be proven without it).** No behaviour change.
- `FarSimModel.cs`: remember the first hit: counter, record id, state, exclusion reason, tick, and the caller's `why`. Set it at the two `N[...]++` sites (`DueOne`, `Audit`).
- Game side, once per world, right after `sFs.Audit(now)` in `FsPassEnd` (`FarSimShadow.cs:385`), with `DiagLine` (`ShortcutLog` never reaches ts3native.log):
  `farsim: stood down householdInFar=N hhCaught=N drift=N ownerConflict=N first=<counter> sim=<name or id> state=<n> excl=<reason> why=<n> destroyed=<0|1> autonomy=<0|1>`
- When `FsExcl` catches, keep the exception type and method for the same line. The result stays unknown scope.
- Add ` far=<held now> taken=<total> stood=<0|1>` to the end of the `liveness hour:` line (`Liveness.cs`), so a queue can require a far Sim. Check the regexes that read that line.

**2. Drop the record at the demote (closes the window above; fix only, the cause is inferred).**
- `Ft4Demote`, right after `s.Destroy()`: `sFsSims.Remove(id); FsOffHhLot(id); sFs.Gone(id);`, the same calls as `FsGonePoll`. `Forced` then finds no record.
- `FpAbandon`: read `Fp.Parked(id)` before `Fp.Drop`, and call `Forced` only if it was true.
- The same pass may see the Sim again later in that frame (`FsOne`) and make a Live record. It cannot be far, and `FsGonePoll` drops it one frame later.

**Household protection stays as it is.** Do not exempt unknown scope, do not raise the limit above 0, do not let the machine come back by itself. `FsExcl` errors stay unknown scope. The demote already refuses every scope reason (`Ft4Facts`, `FsExcl` at `FarSimT4.cs:274`).

## Offline tests that fail today

| Where | Test |
|---|---|
| `tools/selftest/farsim/FarSimTest.cs`, after the EP3 block (about :320) | EP3 and V2 each leave the first hit: counter, id, state and reason. Fails today: the fields do not exist |
| same | far record with a due entry, `LateExcl` = unknown scope, `Forced(WEaPush)`, then `Audit`: the stand-down names `CHhCaughtInFar` and that id. Same sequence with `Gone(id)` before `Forced`: no stand-down, record gone |
| same, guard | a record that still exists with household, selected or unknown scope must still stand down. Keep the existing EP3 and V2 checks unchanged |
| `tools/selftest/farsimshells/run.ts` `SHAPES` | `Ft4Demote` has `sFs.Gone(id)` after `s.Destroy()`, and `FpAbandon` has the park-entry test. Each needs its mutation. Fails today |
| same | the stand-down line uses `DiagLine` and follows `Audit` |

## Tests that must fail on a stand-down

**Queues** (main or on arm). Today none of them has the stand-down in `logForbid`, and none requires a far Sim.

| Queue in `tools/harness/queues/` | Arms |
|---|---|
| `event-crowds-1212.json`, `event-crowds-1212-far-sim-1213-ea169.json` | `ev-on` |
| `liveness-visible-1212.json`, `liveness-visible-1212-far-sim-1213-ea169.json` | `lvv-bp-main`, `lvv-sv-main` |
| `liveness-visible-1212-more.json`, `liveness-visible-1212-more-far-sim-1213-ea169.json` | `lvv-bp-main-2`, `lvv-sv-main-2` |
| `docs/handoff/liveness-release-gate-1212.queue-draft.json`, `liveness-visible-1212-parts.queue-draft.json` | every arm with the far set on |

The two `liveness-visible-1212-smoke*` queues hold only a vanilla arm (`lvv-smoke-bp-van`), so they never test far-Sim.

- `logForbid`: `far gate closed \(first missing stood down\)` now; `^ts3fixes: farsim: stood down` once the line exists.
- `logRequire`: `^ts3fixes: liveness hour: .* taken=[1-9]` once the token exists. Until then `farcareer: detach sim=` only proves a far Sim that had a job.
- Every other queue that turns the far set on lacks the `logForbid` as well (`far-smoke-1212*`, `clouded-desimfar-*`, `clouded-savematrix-*`, `far-career-step-*`). Put it in the queue generator or in `queue.ts` for any job with `kFarFirst`, not file by file.
- The gate line names only the first missing condition, so an earlier one can hide a stand-down (seen in `far-search-1212*`: stuck at `farsimoneinst`). The new line has no such gap.

**`tools/harness/liveness-ratio.ts`.** Visible mode (`mainVisible`, `noticeAll`) reads only `livesample:` lines of the job log, so it cannot see the machine.
- Read the saved `...-ts3native.log` of each `--main` run. Job logs carry no start time and natives do (`-0244-`), so take the path as an argument (`--native <log>...`, one per main run) and do not guess.
- `stood down` found: verdict **FAIL**. No far Sim taken in the whole run: **HOLLOW**. Native log missing for a main run whose queue turns far-Sim on: **HOLLOW**. Vanilla runs: not checked.
- These rules come before the place rules, also in `--stats`. The self-check needs one case and one `// mutant:` line for each.

## Runs of 12-12 and 12-13 with far-Sim on

| Run | Stand-down |
|---|---|
| event-crowds `ev-on` 02:44 | **yes** |
| `lvv-bp-main` 23:30, `lvv-sv-main` 23:44 (12-12) | none shown; both failed after 5-8 min with 0 far Sims, so they prove nothing |
| far-search clouded 23:13 and 02:59 | none shown |
| far-search `bp-far-search` 22:49 | cannot tell: the gate line was stuck at an earlier condition |
| `lvv-bp-main` 12-13 (started 11:31 PHT) | none up to 11:46 PHT, but no far Sim shown either; still running at that time |
| `lvv-sv-main` 12-13 | not started when this was written |

The liveness jobs have a clock jump too: `clock_hour` went 25 h forward in 25 one-hour steps at 11:37 PHT in `lvv-bp-main`, and no stand-down followed by 11:46. No far Sim was shown then, so that does not clear the jump.
Grep each saved native log for the gate line before using its verdict.
The `ev-on` PASS is not valid for far-Sim: most of that run had the machine off. It still counts for the event crowd itself.

## Next

1. Build change 1 and 2 with the tests above, plus the queue and ratio rules.
2. Rerun `ev-on` once. Its clock jump is part of the normal repro, so no forced repro is needed. `stood=0` with `taken` above 0 closes this; otherwise the new line names the cause.
3. If it names a household or selected Sim, the audit was right: stop and triage that path before any release.

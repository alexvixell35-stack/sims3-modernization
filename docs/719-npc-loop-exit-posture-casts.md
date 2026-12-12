# 719. EA's 3 h NPC loop exit and unchecked posture casts

Built 2026-12-09 from code (ilspycmd decompile, sibling sweep 1209 shapes 6 and 7, the 2026-12-09 player log). Not run in game.
All switches default off. No EA value is changed (Autonomy.kTimeoutForFunOrStressInteractions stays 3 h, npcstallend's 3 h
stays).

## 1. npcloopexit: EA's 3 h exit reads a stale flag

[verified, decompiled] `InteractionInstance.UpdateLoop` (every `DoLoop` pass) ends a loop with `ExitReason.Finished` after
`Autonomy.TimeoutForFunOrStressInteractions` (3 sim-h) when (a) the interaction is autonomous or its priority level is at most
`Autonomous`, (b) its tuning tradeoff has `FunExit` or `StressExit`, (c) `!InstanceActor.Autonomy.IsRunningLocalAutonomy`.

`IsRunningLocalAutonomy` is a plain field. Only the `Autonomy.ShouldRunLocalAutonomy` getter writes it (forced, or
`CanRunLocalAutonomy() && IsSufficientlyOnScreenForHighLODSimulation`: same household as the active Sim, the active lot, the
active Sim's lot, a hosted situation, daycare, resort worker). The getter runs when the Sim picks its next action
(`Sim.CanRunAutonomyImmediately` with an empty queue, `RunAutonomy`'s scoring); `RunAutonomy(CommodityKind, bool)` returns
before it while a head interaction runs. So a townie that picked its loop while the player was on its lot keeps the flag
true for the whole loop. EA's intent is plain from (c): loops of Sims nobody watches (whose motives no longer decay to give a
commodity exit) end at 3 h. The stale flag makes them run until npcstallend cuts them: 10 cuts at 3.0-3.2 sim-h in the
2026-12-09 player log (7 `Computer.ChatRandom`, 2 `Stereo.DanceSolo`, 1 `DanceTogetherA`, 1 `BoardBreaker.Practice`).

Fix (`NpcLoopExit.cs`, `npcloopexit`): when (a), (b) and the 3 h hold and the flag says local, the `UpdateLoop` run reads EA's
own getter now; the old value is put back after `UpdateLoop`, so no other reader sees a change. On screen now = EA keeps the
loop as before. The `UpdateLoop` swap is installed only when the tuning is on (hot path).

Priority rule (a) kept as EA wrote it: the same test gates EA's fun-exit branch just above it, and there EA lowers a
`UserDirected` loop's priority instead of ending it. Loops pushed above `Autonomous` (`NonCriticalNPCBehavior` from
situations, player orders) are left to whoever pushed them, on purpose.

Household: household, selected and unknown-scope Sims keep EA's flag (`HouseholdExempt || IsPlayerSim`). EA's getter calls a
household member on screen in any case.

Diagnostic (always, at each npcstallend cut, `NleWhy`): the cut line ends with
`; ea3h: prio <level> [autonomous], funexit F stressexit S, H h, localflag L localnow N -> <why>`, and counter
8604 + why counts: no tuning, priority above Autonomous, no FunExit/StressExit, under 3 h since `InteractionStartedAt`, on
screen now, stale flag (this fix's case), flag off (EA's test passes, so the loop never reaches `UpdateLoop`'s exit, e.g. a
`PlayCatch`-style loop with no `DoLoop`). It tells which part of the 10 cuts npcloopexit can take over.

Repro `npcloopexit-venue` (Baseline-BP, Hogan's): the active Sim stays on the venue, goes home, time runs past 3 h. Off arm must
show `npcstallend_why_stale_flag > 0`, else HOLLOW.

## 2. posturecastguard: SittingPosture / HotTubPosture casts with no check

[verified, decompiled] Three sites take a sitting-only branch on `Posture.Satisfies(CommodityKind.Sitting, ...)` and then use
`(Posture as SittingPosture).Part`: `EatHeldFood.Run`, `Newspaper.StartUsingNewspaper`, `AlienUtils.RestoreBrainPower.Run`.
`PoolBarPosture`, `InBalloonPosture`, the cat condo posture and `PetSurfacePosture` all answer 1 for Sitting and are not a
`SittingPosture`, so the cast is null (the two pet postures cannot reach these human interactions; the pool bar is the likely
case). EA handles this case itself elsewhere: `EatHeldFood.GetPostureParam` falls back to the container's sittable part, and
`BarAdvanced` has its own `PoolBarPosture` branch. `HotTubBase.ChangeSeat.Run` and `HotTubBase.Relax.DoFunExit` (every loop
pass) use `Actor.Posture as HotTubPosture` with no check.

The casts are in the middle of EA's bodies, so a guard in place would copy them (the rule eanullguards row 5 follows in EaFixes.cs).
Each site instead takes EA's nearest branch at its entry, only in the exact case that would throw:

| Site | Guard |
|---|---|
| `EatHeldFood.Run` | EA's own "cannot eat" branch of the same method: held plate put down (continuation), `false` |
| `Newspaper.StartUsingNewspaper` | `false` before anything leaves the inventory (EA's failure return; callers end on it) |
| `RestoreBrainPower.Run` | `false` before the state machine (only when neither Relaxing nor Lounging matched first) |
| `HotTubBase.ChangeSeat.Run` | `false` out of `HotTubPosture` (EA's `Definition.Test` refuses that case; continuations skip it) |
| `HotTubBase.Relax.DoFunExit` | out of `HotTubPosture`: `InteractionInstance.DoFunExit`, the base EA's override ends with |
| `WatchAndReactFromSeat.Run` | not seated: EA's wait until the rings, then EA's exit without the seated reaction (below) |

Scope: `posturecastguard` = NPCs, `posturecastguardhh` = household and selected Sims too. Counters 8612-8618. Rule in
`tools/selftest/npcloopexit`. Forced repro `posturecastguard-force` (2026-12-11, NOT RUN; `PostureCastGuardForce.cs`, test
only) covers the reachable site, `WatchAndReactFromSeat`: EA's interaction queued on a Sim who is not seated (the state the
posture transition leaves every guest in, below), then EA's ring signal. Off: BROKEN (EA throws; the hook notes the type for
the test Sim and rethrows); on (townie) and hh (selected Sim): FIXED (8619 +1, no throw). The pool bar sites stay rule-only
(no harness step seats a Sim in `PoolBarPosture`).

**2026-12-11 run pcgforce1211 (VOID, one firing): the reachability claim below is in doubt.** A standing townie given
`WatchAndReactFromSeat` (target a Sim) was seated by EA's posture transition before the rings (`seated=True`), against the
reading that no seat satisfies `Sitting` + `IsTarget`(a Sim). Seated at `Run`, the cast does not fail. The repro now has a
probe arm (EA as is: the hook notes the posture at `Run` entry; `SEATED, NOT REACHED` or `BROKEN`) and two forced arms
(at `Run` entry the test townie's posture is dropped to Standing, test only, so off throws and on is guarded). If the probe
says `SEATED, NOT REACHED`, the wedding-guest guard covers a case EA does not reach from this push, and the forced arms prove
only the guard's mechanics.

Checked, not guarded: `TV.WatchTV` / `TV.PlayVideoGameSystemOnTV` (`SetupStateMachine` and `Run`) and
`MovieScreen.WatchMovie` (`SetupStateMachine`) also cast `Actor.Posture as SittingPosture` after `Satisfies(Sitting)`, but
the interaction's posture preconditions keep the pool bar, balloon and pet surface postures out [verified, decompiled +
the game's interaction tuning, `GameplayData.package` ITUN 0x03B33DDF, read 2026-12-09]:
- Every ITUN of these interactions (WatchTV, WatchTVAutonomously and PlayVideoGameSystemOnTV on the six TV objects;
  MovieScreen WatchMovie / WatchMovieAutonomously) gives the `Sitting` option the `MutualFacing` check. `PreconditionSet.Satisfies`
  multiplies the posture's `Satisfaction` over the option's commodity and every check; `PoolBarPosture` and
  `InBalloonPosture` answer 0 for `MutualFacing` (and for `Standing` / `Relaxing`, the other options), so
  `Posture.GetTransition` returns their standing transition (`LeavePoolBar`, `StandFromBalloon` / `Land`) before `Run`.
  `SittingPosture` stacked on a carry keeps `Actor.Posture` the `SittingPosture` (the carry is its `PreviousPosture`).
- `PetSurfacePosture` answers `MutualFacing`, but all of these ITUNs are human only (`B,P,C,T,Y,A,E` / `C,T,Y,A,E`);
  `PetWatchMovie` is its own class with no such cast. `PlayVideoGameSystemOnTVOnline` is an immediate interaction (no posture).
- No tuning at all (null preconditions) makes `PreconditionOptions.Satisfies` false: the Sim stands first, too.
`WatchAndReactFromSeat.Run` (wedding guests) is reachable, and guarded [verified, decompiled + the same ITUN read,
instance 0x135ABB6952A6AA4E]: its only option is `Sitting` with the `IsTarget` check. `WeddingCeremony` pushes it with the
ring receiver (a Sim) as target, only to guests in a `SittingPosture`. `SittingPosture.Satisfaction(IsTarget, target)` is
`target == Container` (the chair), so no seat satisfies it: `SittingPosture.GetTransition` falls to `Posture.GetTransition`,
`FindTransitionInteraction` finds no sit whose container is the target, and the guest gets `GetStandingTransition` (Stand).
Standing, `GetTransition` finds nothing again and returns null, so `InteractionQueue` runs `Run` standing. After the rings
(`ExitReason.Finished`), `Run` reads `(Actor.Posture as SittingPosture).Part`: NullReferenceException for every seated guest.
Guard (`PcgWatchHook`, posturecastguard scope): not seated at `Run` entry = EA's own steps up to its wait (`StandardEntry`,
`BeginCommodityUpdates`, `DoLoop` until the rings), then EA's exit with no seated reaction; the guest watches standing.
Counter 8619. The root is the tuning (target is the ring receiver, not the seat), which we do not change.

## 3. Counters 8600-8619

8600 let through, 8601 still local, 8602 exempt, 8603 errors; 8604-8610 npcstallend why, 8611 errors; 8612-8616 posture
guards (eat, newspaper, brain power, seat change, fun exit), 8617 exempt, 8618 errors, 8619 wedding guests watched standing.

## 9. npcstallendlog: npcstallend's cancel step log (log only, default off; built 2026-12-11, NOT RUN)

**Why.** The 12-11 cross-run census (1,303 run logs, 11-15..12-11) counts 716 npcstallend cancels that did not take, in 321
runs: WorkOut Strength 339, Guitar / Piano / Drums / Bass Jam 377, SocialInteractionB 31. About half of those Sims show no
later activity in the log. npcstallend ships ON in v0.3.4, so the shipped cut misses its two biggest stall kinds.

**What EA does with the cancel** [verified, decompiled]. `InteractionQueue.CancelInteraction(head, false)` sets
`Cancelled` / `CancelledReason = CanceledByScript`, then `CancelNthInteraction`:
- a running head with the head lock held (`mIsHeadInteractionLocked`) or a posture transition open only gets
  `Sim.AddExitReason(CanceledByScript)`. The running loop must test it.
- otherwise the instance is removed from the queue (`RemoveInteraction`: `OnRemovedFromQueue`, `Cleanup`, the linked
  partner cancelled). The running task is not told.

`WorkOut.Run` loops with `DoLoop(ExitReason.Default, WorkOutLoop)` and the Jam play loop uses the same mask.
`ExitReason.Default` holds `CanceledByScript`. So reading the code alone gives no reason for the instance to stay.

**The log** (`npcstallendlog`, `NpcStallEndLog.cs`; rules `NpcLoopExitCore.CancelPath / LoopSees / StepVerdict /
KeepToken`). For each npcstallend cancel:
- **Before and after `CancelInteraction`:** the instance (queued, head, running, Run entered, StandardExit called,
  Cancelled + reason), the queue (count, head lock read by reflection, open transition, running interaction), the Sim's
  posture, the Sim's exit reason, and whether a Default-mask loop would see that exit reason.
- **EA's path:** deferred (exit reason only), removed from the queue, or not queued.
- **The next 10 sim-minutes** (npcstallend's own "did not take" window), checked every sim-minute: a token whenever
  something changes (head or `same`, `exiting`, exit reason, posture, routing, moved), at most 12 tokens.
- **One `npcstallendlog:` line at the end** with the verdict: took by minute N; still the head with the exit reason still
  set (the running code does not test it); or still the head with the exit reason cleared (something cleared it).

Counters 6933-6940:

| Counter | Meaning |
|---|---|
| 6933 | logged |
| 6934 | deferred |
| 6935 | removed |
| 6936 | took |
| 6937 | stuck, exit reason set |
| 6938 | stuck, exit reason cleared |
| 6939 | not queued |
| 6940 | errors |

Slots 6923-6932 are held for `post/career-1204`: carpoolmisshh 6920-6928 and sureshotkeep 6930-6932 were never reserved.
6920-6922 also overlap hblegcut-1211.

**Pre-mortem.**
- **Reflection of the private head lock fails in some build.** The log prints `lock ?` and the path falls back to
  "removed"; the before/after states still show what happened.
- **The 1 sim-minute alarm runs with no records.** It removes itself once no records are open, and is cleared at world
  load.
- **Many cuts at once.** At most 32 records are open (the oldest is ended "dropped") and at most 200 lines are written.
- **A record outlives its Sim.** It holds only weak references to the Sim and the instance; a Sim that is gone ends the
  record.
- **A log read changes the game.** It cannot: the code makes no writes, pushes nothing and moves nothing. Gameplay is
  identical with the switch on.

**Static review.**
- The record is taken in the same pass as the cancel, between `NleWhy` and `CancelInteraction`, so before/after bracket
  EA's call exactly.
- The alarm is `NeverPersisted` and named `Ts3Fixes.NpcStallEndLog`.
- Errors are caught per record (`ResetException` rethrown).
- No hook is installed, so there is no swap-stack row.
- Selftest `tools/selftest/npcloopexit` has 16 new checks. 5 hand mutants are each killed:
  - CancelPath `&&` -> `||`;
  - CancelPath without `transitionOpen`;
  - `kExitDefault` without `~`;
  - StepVerdict `<` -> `<=`;
  - KeepToken without the cap.

**A/B soak (held, not run).** `spool-hold/nle1211off.job.json` / `nle1211on.job.json`: Isla Paradiso,
60 min, the lnsoak format. Packages `pkg/npcloopexit-1211/` (run folder):
- `ts3fixes-on-stallendlog-nle1211off.package`: `--on kNpcStallEndLog`. npcstallend ON as shipped, npcloopexit off.
- `ts3fixes-on-stallendlog-loopexit-nle1211on.package`: `--on kNpcStallEndLog,kNpcLoopExit`. The UpdateLoop hook installs only when on at load.

Read with `nle1211-sum.py` (in ts3-runs) for both arms:
- npcstallend stalls of 3 h or more per kind;
- cancels not taken (the npcstallend line and counter 4104);
- npcstallendlog verdicts and paths;
- loop exits by EA's 3 h rule let through (8600; on > 0, off 0);
- errors 8603 / 8611 / 4103 / 6940 and script errors.

Pass for npcloopexit:
- on arm: fewer 3 h+ stalls of the stale-flag kinds (WorkOut, Jam, ChatRandom, chess, computer games) than off, and
  8600 > 0;
- both arms: 0 errors.

Fix-ledger row (the file is not on this branch's base; add it at the merge):
`{"at":"2026-12-11","branch":"post/npcloopexit-1209","kind":"diag","scope":"npcstallendlog","note":"docs/719 §9:
npcstallend cancel step log (log only, default off); soak pair nle1211off/on also proves npcloopexit"}`.

## 10. "Cancel did not take" is a late exit (census 2026-12-11; late follow built, log only, NOT RUN)

**Finding.** npcstallend's cancel takes. The 716 "did not take" lines mean the cancelled instance was still the head at the
next pass, 10 sim-minutes later, not that it stayed for good.

**Evidence** [measured, 527 distinct run logs with npcstallend lines, 11-15..12-11; tick stamps of other log lines, 37.5
ticks a sim-minute]. Each "ended" line was split by whether a "did not take" line followed for the same Sim and kind.

| Kind | Cancels | Not taken at 10 min | Later log activity, not taken / took | A new 3 h stall later, not taken / took |
|---|---|---|---|---|
| WorkOut Strength | 2,002 | 339 (17%) | 77% / 80% | 23% / 22% |
| WorkOut Cardio | 1,469 | 11 (0.7%) | 64% / 77% | 11% / 22% |
| Jam (guitar, piano, drums, bass) | 775 | 372 (48%) | 75% / 84% | 36% / 38% |
| Chess, computer | 1,163 | 24 (2%) | 70% / 72% | - |

- "Later log activity" is any later line naming the Sim (route plans, job yields). The earlier "about half show no later
  activity" matches the base rate: a fifth to a quarter of the Sims whose cancel took also never appear again.
- A new stall can only be logged for a new head instance, so the old one ended. For Jam the tenth percentile of that gap
  is 7.5 sim-h (took: 7.7), far under the watchdog's sim-day, so the watchdog reset is not what freed them.
- The two populations differ only in the 10-minute check. Jam is a little slower (active again within 4 sim-h: 24% / 36%).

**Why the exit is late** [verified, decompiled]. `CancelNthInteraction` adds `CanceledByScript`; `DoLoop(ExitReason.Default)`
leaves at the next tick. The steps EA runs after the loop test no exit reason:

- **WorkOut Strength.** `WorkOut.Run` calls `Target.RequestWorkOutExit(mCurrentStateMachine)` before `StandardExit`.
  `WorkoutBench.RequestWorkOutExit` is `smc.RequestState("x", "ExitRight" / "ExitLeft")`: a yielding request with no
  `kInterrupt` / `kClearQueue`, so it runs behind whatever is queued. `WorkoutBench` is the only object that overrides
  `SwitchWorkoutAnimation`: `WorkOutLoop` sends a non-yielding `RequestState` (Legs / PecFlys / BenchPress / idle) every
  `kWorkoutAnimationSwitchTime` (10 sim-min) of the loop. The request's 60 sim-minute timeout is restarted by every
  subtype-5 driver event (`UpdateTimeoutTime`), so a queue that keeps moving does not time out. Treadmill, TV and stereo queue nothing, which fits Cardio's 0.7%. [inferred] The queued switches are what the exit
  waits behind; the native queue was not read.
- **Jam.** `PlayInstrument.DoPlayInstrument` after `DoPlayLoop`: `StopPlaying` -> `JamController.RemoveJammer(actor, true)`
  sets `PendingExit` and waits `while (state != Exited) Sleep(0)` for `PlayLoopCallBack`, which only the first jammer's
  state machine drives (event 200, every other one); then `RequestState(yield, "Exit")`. Then, while
  `PerformanceFinishedEvent` still has listeners, it waits up to `Tuning.LongestWatcherWaitTimeMinutes` (120) for the
  watchers (`WatchBase.Run` unsubscribes only after its own finish animations and tip). NPC jams on venues have watchers.
- `RemoveJammer`'s two waits have no bound. bandjam (docs/559 §6, ON) closes the Sweet Move way into that hang. The census
  shows no sign of a permanent hang, so nothing more is built there.

Not the cause (checked): `CancelInteraction` on the wrong instance (npcstallend passes the head it tracked by reference);
`IsRunningLocalAutonomy` (not read on the cancel path); `ClearExitReasons` (in `InteractionQueue` only before `Run` and
before a transition; the Jam and WorkOut loops never call it; `Learn.Run` and `ExitAndTip` put the reasons back);
`SimQueue.WaitForTurn` (takes the same mask); low-LOD Sims (`DoLoop`'s low-LOD cap only adds another exit).

**npcloopexit.** EA's own 3 h exit adds `ExitReason.Finished` inside the same `DoLoop`, so the loop ends through the same
steps. npcloopexit covers these stalls as it covers the others, and its exits will show the same tail. No EA change is
needed to make the cancel take, and none is built. A Jam whose jammer waits in `JamController.AddJammer`
(`ReadyToPlay`, before `DoLoop`) never reaches `UpdateLoop`: the phase below tells whether such stalls exist (`play jam
ReadyToPlay`), and those would stay npcstallend's.

**Late follow** (`NpcStallEndLog.cs`, switch `npcstallendlog`, log only; rules `NpcLoopExitCore.WorkOutPhase /
InstrumentPhase / LateVerdict`).

- Every state and minute token carries a phase read from the instance (reflection, read only):
  WorkOut `pre` / `enter` / `loop` / `exitanim` (clock back to 0 after at least one switch: inside `RequestWorkOutExit`) /
  `exiting`; instrument `start` / `play` / `stopwait` (inside `StopPlaying`) / `watcherwait` (+ `listeners N`) / `idle`,
  plus `jam <state> of <jammers>` while the instrument has a controller.
- A record still the head at 10 sim-minutes writes its line as before (the verdict text no longer says the code does not
  test the exit reason) and is then checked once a sim-minute until the instance leaves the head or 1,440 sim-minutes pass.
  One more line: `npcstallendlog: <Sim> <kind>: late: left the head at minute N, now <head>; phases m12 exitanim, ...` or
  `late: still the head at minute 1440, exit 0x..., phase ...`.

| Counter | Meaning |
|---|---|
| 6944 | late follow-ups opened |
| 6945 | left the head late |
| 6946 | still the head at the cap |
| 6947 | ended otherwise (Sim gone, dropped) |

**Pre-mortem.**
- **A private field is renamed or missing in some build.** The lookup returns null: the phase reads `pre` / `idle` or is
  left out; the minute and the head still tell when the instance left.
- **Late records fill the 32 open slots.** The oldest is ended "dropped" (6947), as before; a new cancel is never refused.
- **The alarm runs for a sim-day.** One pass a sim-minute over at most 32 records, a few field reads each.
- **The run ends before the instance leaves.** No late line; 6944 minus 6945 / 6946 / 6947 is the number still open.
- **A read changes the game.** No writes, pushes or moves; `GetJammerInfo` and the delegate's invocation list are reads.
- **npcstallend's own "did not take" line and counter 4104 stay** (shipped text); read them as "not gone at 10 minutes".

**Static review.**
- No new switch, hook or swap: the code runs only inside the existing `npcstallendlog` paths.
- Weak references only; a collected instance reads as "left the head".
- Errors are caught per record (6940), `ResetException` rethrown.
- Selftest `tools/selftest/npcloopexit`: 13 new checks. 6 hand mutants, each killed:
  - WorkOutPhase `switches > 0` -> `>= 0`;
  - WorkOutPhase without the `started` test;
  - InstrumentPhase `"play"` / `"start"` swapped;
  - InstrumentPhase `listeners > 0` -> `>= 0`;
  - LateVerdict `<` -> `<=`;
  - LateVerdict without the head test.

**Soak (held, not run).** `spool-hold/stc1211.job.json`: Isla Paradiso, 60 min, the nle1211 format, package
`pkg/stallcancel-1211/ts3fixes-on-stallendlog-stc1211.package` (`--on kNpcStallEndLog`; npcstallend ON as shipped,
npcloopexit off, so the most cancels). Read: `late:` lines per kind with the minute and phases; 6944-6947; 6940 = 0.
Expected if this section is right: Strength `exitanim` then left; Jam `stopwait` / `watcherwait listeners N` then left
within 120 sim-min; 6946 = 0.


## 11. npcstallfinished: npcstallend's limit counted from EA's Finished flag (sub-switch, default off; built 2026-12-12, NOT RUN)

**Why.** npcstallend counts its 3 h from the first pass that saw the head instance (its start, to 10 sim-minutes). In the
combo-1211 Bridgeport soak residuals, 18 of 21 npcstallend stalls had the Sim already in EA's exit steps when our cut
landed, 0.1-0.2 sim-h after EA ended the loop: the band Jam `stopwait` (capped by waitbound at 20 sim-min) and
`watcherwait` (EA waits up to `Tuning.LongestWatcherWaitTimeMinutes`, 120). So the cut mostly cancels an exit EA is
already running, and its own exit steps then run on top (§10).

**EA's flag** [verified, decompiled]. `ExitReason.Finished` = 0x40. EA's own loop end (`InteractionInstance.UpdateLoop`'s
3 h fun/stress exit, which npcloopexit lets through, §1) adds it to the Sim inside `DoLoop`; the steps after the loop
(§10: `StopPlaying` / `RemoveJammer`, the watcher wait, WorkOut's `RequestWorkOutExit`) run with it set. EA clears exit
reasons only before a new `Run` or a transition, and a new head starts a new npcstallend track.

**Fix** (`NpcStallEnd.cs`, rule `NpcStallEndCore.FinishedSet / FinishedVerdict`; switch `npcstallfinished`, tuning
`kNpcStallFinished`, default off; acts only with `npcstallend` on). Each 10 sim-minute pass records the first pass at
which the tracked Sim's exit reason holds Finished. When a cut falls due (npcstallend's verdict "ended", nothing else
changed) and the flag was seen:
- on: the cut waits until `kNpcStallEndHours` (the same 3 h, same bounds) after that pass. Past it the cut runs as
  before: an exit step that itself hangs (`RemoveJammer`'s unbounded waits) is still cut, once, and the watchdog's
  sim-day reset stays the backstop.
- off: the cut runs as before and is counted (9621).
No EA value is changed (`kTimeoutForFunOrStressInteractions`, `LongestWatcherWaitTimeMinutes`, npcstallend's 3 h and
waitbound's 20 sim-min all stay). With `npcstallendorphan` (docs/745 §3, fix/siblings-1212; merged in combo-1211k) the same hold
(`Fixes.NsfGate`) runs before its cut of an orphaned pushed instance too; each switch acts alone when the other is off. Scope is npcstallend's: NPCs only (household, selected, unknown scope and joint
activities with them are never cut), so the switch belongs in both soak arms.

**Counters 9620-9623** (`npcstallfinished_*` in the agent's `patches`):

| Counter | Meaning |
|---|---|
| 9620 | cuts held (once per stall) |
| 9621 | cuts into EA's exit with the switch off |
| 9622 | cuts after the hold ran out |
| 9623 | held stalls that left the head without our cut |

Log: `npcstallend: <Sim> <kind> stuck H sim-h, held: EA's Finished flag seen F sim-h ago (npcstallfinished)`; the
"ended" line says `(in EA's exit: Finished flag set, npcstallfinished off)` or `(Finished flag seen past the limit too)`.

**Pre-mortem.**
- **A loop whose mask leaves Finished out** (`SocializingFailed` of the social halves) keeps running with the flag set:
  its cut comes up to 3 h later than today (bounded, once). 9622 counts those.
- **The flag is set between two passes.** The hold counts from the pass that saw it, up to 10 sim-minutes late.
- **The flag is left over on a Sim whose head never ran** (a queued head): the track is per head instance, so the
  flag read is the running instance's; a later head starts a new track and a new read.

**Self-check.** `TS3_CSC=ts3-csc node tools/selftest/npcstallend/run.ts`: 8 new checks (Finished bit alone and among
others, no bit, off never holds, the BP cases 0.1 / 0.2 / 2 h held, the limit edge 3.0 / 3.01 with Decide's `<=`, the
tuning bounds, an exhaustive verdict table). 4 hand mutants, each killed: `<=` -> `<`; off -> hold; the bit 0x40 -> 0x200;
the raw tuning instead of `Limit`.

**Soak.** combo-1211k (both arms `--on kNpcStallFinished`): pass = 9620 > 0, 9623 close to 9620, 9622 small, no rise of
3 h+ stalls against combo-1211j, errors 4103 = 0.

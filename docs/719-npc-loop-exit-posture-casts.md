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

## 10. Rerun2 repro review (2026-12-19, branch `bugfix/npcstall-venue-lot-1219`, harness only, no game code)

Why: `v036-npcstall-venue-steam` (repro `npcloopexit-venue`) FAILed in the v0.3.6 rc3 run with `no lot named 'Deep-Fried Diner'`:
the repro hard-coded a venue name that matches no lot on Baseline-BP, and the agent's lookup error was read as a product FAIL.
Fix on the branch: the repro visits lot `visitable` (ReproHandlers `VisitableLot`, in release/0.3.6) and `repro-loop.ts`
`stepFailText` turns `no lot named '...'` / `no lot matching '...'` into `hollow repro: ...`.

Pre-mortem (how this fix could still read wrong):
- The final `patches` guard goes HOLLOW unless one of `npcloopexit_let_through`, `_still_local`, `_exempt` or
  `npcstallend_why_stale_flag` is above 0. The counters are session-wide (slots 8600-8602, 8609): they rise for any NPC loop
  that meets the exit anywhere in the world, so a pass proves "a loop met the exit", not "at the venue". Accepted: the fix is
  world-wide and the repro text never claimed the venue.
- A quiet venue gives all four at 0 -> HOLLOW, never PASS (the intended outcome).
- `stepFailText` matches only the two agent texts with the quote after the lot word (`no lot named '`), anchored at the start of
  the line, so a Sim/object miss or a product exception keeps its FAIL. A real product FAIL cannot carry that text.
- `independentJobs` in rerun2: `srm3-day-fix-removed-steam` loads the save `srm3-make-fix-steam` writes. If make-fix fails,
  the day job still starts. SaveRm3-fix is absent from Saves now, so a missing save fails the load (a load FAIL, not a run on a
  stale save); a stale copy from an earlier run is the only risk, and make-fix overwrites it. queue.ts is not changed.
- Pins: dry-run build check shows asi `a9e1aa3a0b81`, `ts3native 0.36.372-v036rc3` and the ts3fixes tuning `bdf23034dd3c` of
  `v036rc3-steam167` for every job: equal to rc3.

Static review (this section was written by an independent reviewer of `git diff cbd18fff3b..HEAD`):
- Counters exist in release/0.3.6 `PatchHandlers.cs` (`c[8600..8602]`, `c[8609]`, output keys `npcloopexit_let_through`,
  `npcloopexit_still_local`, `npcloopexit_exempt`, `npcstallend_why_stale_flag`), so the pinned rc3 agent reports them. The guard
  regex `"(npcloopexit_(let_through|still_local|exempt)|npcstallend_why_stale_flag)":[1-9]` matches the compact JSON the
  `patches` command prints (same style as other repros' `"readyowndone":true`). It had no regexCases; added now (match: a line
  with the counter above 0; noMatch: all four at 0).
- Found, same family: two more hard-coded targets in rerun2. `showerpeeplan-fill` names Judy Bunch and `@type:BathtubShowerModern`;
  `stairwaitendhh-landing` names the four Collins Sims and fixed landing coordinates. A miss was a product FAIL. Added a
  first-step precondition each (`list_sims` must show the names, `list_objects` must show the tub) with `hollow` text and
  regexCases. A run-time pick with a fallback is not possible with the pinned agent: the repro runner has no
  conditional or fallback step, and no landing finder exists in the rc3 agent (`list_objects min_level 1` lists upper-floor
  objects but gives no landing). Follow-up: a `pick_landing` agent command plus a fallback step key.
- The dry-run prints `Baseline-IP.sims3 missing` and `Baseline-SV-Spring.sims3 missing` in the save guard: those two saves are
  not in the Saves folder now. If they are not restored before the chain reaches them, both jobs end at the load, not at the repro.

## 11. Rerun4: day-census home lot and the srm3 control (2026-12-19, branch `bugfix/rerun4-hollow-pickers-1219`, test agent and harness only)

Why: `srm3-day-fix-removed-steam` (rerun2) read `add_platter {census}` = platters [] after the wait, while `IsSpoiled` read true in the same second.
The census scanned `Util.ActiveSim().LotCurrent`, not the home lot its note names, so a Sim away from home reads as no meal. Which of
"Sim off the lot", "meal gone after spoiling" or "state of the fixed save" is the cause is undecided: no earlier run ever passed this step
(the 12-14 day jobs stopped earlier, docs/handoff/save-removal-1214.md), and the mods are off in that arm, so the save was written with our mods on.

Fix: `add_platter {census:true, home:true}` scans `Household.ActiveHousehold.LotHome` and answers `on_home_lot`; the day repro reads it before and after the wait
(assertion `"platters":[{` unchanged). The step `sim_where Gale SaveRm` before the census stays. New control job `srm3-day-van-steam` (SaveRm3-van, made without our
mods) in the rerun4 queue: same repro, same census. Control FAIL too = repro/expectation (not the fixed save); control PASS and fix FAIL = state of the fixed save, release-relevant.

Pre-mortem: the home lot may be unloaded when the Sim is away (census empty again: then `on_home_lot` and sim_where tell it); the control save may hold no platter (its make job PASSed 12-14 with the meal);
the spoiled meal may be replaced by another object type (reflect_get @type lookup would then read a different object).
Static review: the census is read only; no switch, no household exemption site touched; selftest 143 PASS 0 FAIL (incremental), realism CSV row for pick_lot, reprostep regex for the tiers line. Not run in game.

## 12. srm3 day repro judges the reset and the meal (2026-12-19, branch `bugfix/rerun4-forced-1219`, harness only)
Rerun4 fix arm: `reset_household:1` already at load (minutes_run 0, our mods removed), van control 0; the meal ObjectId read after the wait differed. The repro (`save-removal-timers-day`) now fails itself on those points and the verdict regex knows `{"census":true,"home":true}`. Queue `v036-steam-v036rc3-rerun5-srm3-1219` runs the two srm3 day jobs; `sim_gone_load` names the failed types. Cause (ours / EA / harness) is open until that run.

Pre-mortem: the reset may be EA load noise that the control hides by a different save moment (Gale at the hospital); then the strict mustMatch fails a correct build, and the failed types decide. The same-meal check may fail when the game replaces the platter object by design.
Static review: repro and verdict script only; no agent, switch, household exemption site or save path touched; incremental selftest 143 PASS 0 FAIL. Not run in game.

## 13. npcloopexit-venue rerun9 (2026-12-19)

rerun7sh (branch bugfix/v036-sound-pass-1219) failed with "no community lot whose visit test passes for <active Sim>": that branch did not
contain the visit fix (player-directed `autonomous:false`, hour 13), so the autonomous visit test refused every lot [verified: the same text
in the rerun2 FAIL; the fix commits are not ancestors of the sound-pass tip]. rerun3 with the fix queued the visit, then went HOLLOW: 240 s
at 3x is 32 sim-h, the Sim had visited, worked and slept before the arrival check. Now: travel at 3x with a 5 s arrival poll
(`sameMaxS` 45), 40 s on the venue, `sim_go_home`, 150 s at 3x. The guard needs `npcloopexit_let_through` >= 1 and `npcloopexit_errors` 0
(lookaheads, key order does not matter): a run where no stale-flag loop outlived 3 sim-h after the Sim left is HOLLOW. Open: the agent's
`visitable` pick does not list why each lot was refused (only the first Sim and the nearest passing lot); a run-time candidate report
needs an agent change.

# 2257. Lifeguard beach shifts: Sims whose event ended can be picked again (lifeguardrelist, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `lifeguardrelist` (tuning `kLifeguardRelist`), default ON (user rule
2026-12-22: water / boats / swim bugs and improvements ship ON, each behind its own switch). Source
`mods/ts3fixes/src/LifeguardRelist.cs`, check `Fixes.LifeguardRelistCheck run|result` (`LifeguardRelistChecks.cs`), forced
repro `lifeguardrelist-force`, queue `tools/harness/queues/force-lifeguardrelist-1222.json`. Counters 29160-29164
(block 29160-29169).

## What EA does

- [verified, decompiled `Lifeguard.BeachSurvey`] the job's repeating alarm (`kLifeguardEventRepeat` minutes,
  `kChanceOfEventHappening`) calls `CheckLifeguardEvents`, which picks a random Sim from `GetLifeguardEventCandidates`
  (Sims on the job lot that pass `IsValidSim`) and pushes a `PanicAttack` or a `FakeInjury` on it. When the push works,
  `OnSuccessfullInteractionPush` adds the Sim's id to `mSimsPushed`; `IsValidSim` refuses every id in that list.
- [verified] the only removal is `OnFailedToNeedRescue`, the failure callback given to `CreateInstanceWithCallbacks`. The
  queue calls it only when the interaction ends with a false result (or is cancelled).
- [verified] `PanicAttack.Run` swims 15-45 minutes and then panics with `kChanceToPanic` (0.4) (shipped values); on the no-panic path, and
  after a rescue or a timeout, it returns true. `FakeInjury.Run` returns true when a teen's coin flip skips the injury and
  when its loop ends. So almost every Sim the job ever pushed stays in `mSimsPushed` until the shift ends.
- Effect: on a beach with few NPCs `GetLifeguardEventCandidates` soon returns null and `CheckLifeguardEvents` stops making
  events: the active career's rescue tasks dry up mid-shift [inferred from the code path; not measured in game].
- The callback's name says what EA meant: a Sim who "failed to need rescue" is free again. The no-panic path is exactly that
  case, but it reports success.

## Fix

Three method-body swaps, installed only when the switch is on at load:

1. `Lifeguard.PanicAttack.Cleanup` and `Lifeguard.FakeInjury.Cleanup`: after EA's Cleanup (which already takes the Sim out
   of `mSimsToHelp`), the Sim's id leaves the job's `mSimsPushed`, unless the Sim still waits for a rescue (`mSimsToHelp`)
   or has another `PanicAttack` / `FakeInjury` running or queued (EA's `InteractionQueue.HasInteractionOfType`).
2. `BeachSurvey.GetLifeguardEventCandidates`: when EA's search finds nobody, EA's same search runs once with the pushed list
   out of the way. If Sims pass every other `IsValidSim` test, the ids in `mSimsPushed` whose Sim has no event running or
   queued are dropped and EA's search runs again. This covers ids no Cleanup cleared (a reset Sim, a save made mid-event).

No EA value changes: event chance, panic chance, swim times and timeouts are EA's. Nothing is pushed, moved or cancelled by
this code; it only edits the job's own list. `IsValidSim` already refuses selectable Sims, so events still go only to NPCs;
household Sims are never picked. The lifeguard (often the player's Sim) gets the events EA's alarm asks for. Flipped off at
runtime, the hooks keep EA's list and count "would".

## Overlap

- `lifeguardsurvey` (docs/582 §7, Batch582Logic.cs) swaps `Job.OnCompletion` and removes the orphaned event alarm after the
  job ends; `lifeguardquit` (docs/590 B4, Batch590Logic.cs) swaps `Terrain.SurveyBeach.SurveyLot`. Neither touches the three
  methods here. Together: lifeguardsurvey stops `CheckLifeguardEvents` once the job is over, lifeguardquit ends the survey
  loop of a Sim who quit, and lifeguardrelist keeps the candidate list alive during a live shift.
- No other origin branch hooks these methods (searched 2026-12-22).

## Counters

| slot | meaning |
|---|---|
| 29160 | ids dropped at the end of an event (on) |
| 29161 | times a spent list was pruned (on) |
| 29162 | would drop (runtime switch off) |
| 29163 | would prune (runtime switch off) |
| 29164 | errors |

## Forced repro

A real shift needs a Lifeguard career and a beach, so agent step `lifeguardrelist_force` builds a detached `BeachSurvey`
with EA's persistence constructor (no alarm, no tasks, nothing registered with a career), its `JobCreationSpec` naming an
existing occupation and a lot with Sims that pass `IsValidSim`. It then calls EA's `PanicAttack.Cleanup` on a never-queued
`PanicAttack` for one listed Sim, and EA's `GetLifeguardEventCandidates` with every valid Sim listed. Off arm: the id stays
and nobody is found (BROKEN, 29162 / 29163 up). On arm: the id leaves and Sims are found (FIXED, 29160 / 29161 up).
Needs Island Paradise (Lifeguard types).

## Related, not built

- `Lifeguard.Rescue.Run` returns its never-set `result` (false) after a full rescue. Traced: the only effect of the false
  result is that the queue skips `kInteractionSuccess` for a selectable lifeguard (read only by opportunities, no lifeguard
  opportunity consumer found) and calls the failure callback (Rescue is pushed without callbacks); the task completion,
  rescue count and the `mustRun` continuations already ran. No visible symptom, so no fix.

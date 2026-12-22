# 2583. Night return to base camp restarted every role tick (basecamprepush, 2026-12-21)

Status: proven in game with the forced repro (2026-12-22, off BROKEN, on FIXED, errors 0). Switch `basecamprepush` (tuning `kBaseCampRepush`), default ON.
Source `mods/ts3fixes/src/BaseCampRepush.cs`, rule `BaseCampRepushCore.cs`, offline self-check
`tools/selftest/basecamprepush`, agent check `Fixes.BaseCampRepushCheck`.

## What EA does

- [verified, decompiled `FutureHobo.SimulateRole`, `TimeTravelerRole.SimulateRole` (Into the Future) and
  `RoleExplorer.SimulateRole` (World Adventures), the same code] between `kTimeToGoBackToBaseCamp` (22) and
  `kTimeToReleaseFromBaseCamp` (6), a role Sim whose current lot is not the base camp (`kEP11_BaseCampFuture`, or
  `kEP1_BaseCamp` for the explorer) gets `InteractionQueue.CancelAllInteractions()` and a new `VisitCommunityLot` to the
  first base-camp lot in `LotManager.AllLots` (`AddAfterCheckingForDuplicates`), then `UpdateFulfillingLot(camp)`.
- [verified, `RoleManagerTask`] `SimulateRole(30f)` runs about every 30 sim-minutes.
- [verified, `InteractionQueue.CancelAllInteractions`] it cancels every entry, the running trip included, so the duplicate
  check never finds one. A trip longer than one tick is restarted each tick (car or hover-car churn) and the Sim can spend
  the night in town instead of at the camp.
- [verified] the night test reads `createdSim.LotCurrent.CommercialLotSubType` with no null check (EA checks
  `LotCurrent != null` 15 lines later).

## Fix

A prefix on each of the three `SimulateRole` methods (method-body swaps with original stubs). At night, when the Sim's
queue already holds a `VisitCommunityLot` whose target is EA's base-camp lot (EA's own pick), EA's cancel and re-push are
skipped for this tick and only `UpdateFulfillingLot(camp)` runs, as in EA's branch. With no current lot the tick is skipped
(EA's body would throw). Otherwise EA's body runs: the first trip of the night is EA's, and a Sim whose trip is gone (failed,
cancelled, converted into something else) gets EA's re-push.

- Results differ from EA only in that a trip under way is not restarted. No teleport, nothing faked or saved differently.
- Scope: role Sims of these three roles (tourist and NPC households).
- Default ON since 2026-12-22. It changes no route, only that a trip under way is not cancelled. `rolelotpick` (#1633) sends more explorers to far tombs, whose way back is longer than one role tick, so it needs this.
- What EA's restart did by accident: a Sim that is stuck on the way got a new order every 30 minutes. With the fix it keeps the old one until the trip ends or 6:00.
- The hooks go in only when the switch is on at load.
- Counters 13630 re-pushes skipped (trip kept), 13631 ticks skipped with no current lot, 13632 errors.
  With the switch off (hooks in from load): 14520 trips EA restarts (would keep), 14521 no-lot ticks EA runs.

## Proof status and forced repro (not run yet)

Load Oasis Landing (Al Simhara for the explorer), set the clock to 22:10 and pick a role Sim on a far lot. Call
`role.SimulateRole(30f)` twice, 5 sim-minutes apart. Off: the `VisitCommunityLot` instance changes and the trip restarts.
On: the same instance stays (counter 13630) and the Sim reaches the camp before 06:00.

Committed forced repro: `basecamprepush-force` in tools/harness/repros.json, queue
tools/harness/queues/force-basecamprepush-1221.json (Baseline-SV-Spring, proof package `--on kBaseCampRepush`). The agent
step `basecamprepush_force` tags a far commercial lot as the base camp and runs EA's FutureHobo.SimulateRole twice on one
NPC at 23:00. Off: verdict BROKEN and `basecamprepush_would` (14520) counts. On: verdict FIXED and `basecamprepush_fixed`
(13630) counts, errors (13632) 0. Built from code, not yet run in game.

## Overlap

None in the repo, the switches or the PRs (`AutonomyFailCooldown` only touches the pianist's role re-push). simler90's
core mod: the three methods are the same as EA's.

# 2493. The butler's own cooking rules (butlercookpath, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `butlercookpath` (tuning `kButlerCookPath`), ON by default: it makes EA's
own butler cooking logic run, which EA wrote and never called. Source `mods/ts3fixes/src/ButlerCookPath.cs` (rules in
`ButlerCookPathCore.cs`, self-check `tools/selftest/butlercookpath`), agent check `Fixes.ButlerCookPathCheck`. Counters
13150-13154.

## 1. Cause

[verified, decompiled `Sims3.Gameplay.Services`] `BabysitterSituationBase.Babysitting.CheckForChild` runs every 10
sim-minutes for the babysitter and the butler alike. Per household Sim it calls the static `Babysitter.CanAttendToSim` and
`Babysitter.AttendToNeedsOfSim(worker, sim, ...)`.

EA also wrote instance versions that nothing calls:

- `BabysitterSituationBase.AttendToNeedsOfSim(sim, ...)`, the only caller of the virtual `ShouldStartPreparingFoodFor`.
- `ButlerSituation.ShouldStartPreparingFoodFor`: hunger at or below `Butler.kMinHungerBeforeStartCooking` and still
  decaying; a sleeping Sim only within `kTimeCanStartCookBeforeSimWakes` of waking.
- `ButlerSituation.CanAttendToSim`: anyone at home.
- `ButlerSituation.PrepareFood(checkForElapsedTime: true)`: the `kTimeBetweenSuccessfulCookingSessions` cooldown (its
  tuning comment: it "prevents the Butler from Autonomously cooking continuously"), then the `ButlerCook` state (a group meal
  with a call to meal when more than one Sim is hungry). Only the player's Ask to Cook reaches it, with `false`.

So the butler runs the babysitter's static rule: one serving for any child who is "hungry", asleep or not, with no cooldown
(the static `PrepareFood` ignores its `checkForElapsedTime`), and never for a teen or adult. Those three butler tunables are
never read on the autonomous path.

## 2. Fix

Three method swaps, installed only when the switch is on at load:

- `CheckForChild`: for a `ButlerSituation` that is not leaving (`LeaveLot`, `NPCIsFired`) or exited, the body below runs
  inside a "butler window". Every other case (babysitter, leaving butler) runs the body below untouched.
- `Babysitter.CanAttendToSim` inside the window: EA's answer, or the butler's own `CanAttendToSim` (at home), never a pet.
- `Babysitter.AttendToNeedsOfSim` inside the window, for the butler:
  1. not already cooking, not a toddler or baby, the butler's `ShouldStartPreparingFoodFor` true, and fewer servings on the
     lot (EA's `NumFoodOnLot`) than Sims the butler's rule would cook for: EA's `ButlerSituation.PrepareFood(true)`;
  2. otherwise a child (EA's static `CanAttendToSim`) gets EA's static body for its lonely Chat, except when EA's static
     hunger branch would cook (that decision is the butler's rule's now); a teen or adult is only cooked for.

`ShouldStartPreparingFoodFor` is protected; it is called by reflection on EA's `ButlerSituation` override. No EA tuning value
changes. The babysitter keeps EA's static path (the base virtual equals it).

Our choices beyond EA's code [inferred]: the serving count compares against the Sims the butler's own rule would cook for
(EA's instance method counts `ValidHungryHouseholdMembers`, which by EA's static rules holds only children, so an adult would
never be cooked for), and a teen or adult does not get the lonely Chat (EA's instance method would push it, interrupting the
butler every 10 minutes). Both keep the change to cooking.

Stacking: `CheckForChild` is also swapped by `svcleavealarm` (docs/2137, PR #1214); `CanAttendToSim` by `babysitpets`
(docs/2490). Swaps on one method chain (each stub receives the body below), and these hooks only open a window around the
body below or add to its answer, so the order does not matter.

Every lot: a service NPC's cooking choice; nothing teleported, faked or saved differently. A player's Ask to Cook is untouched
(it calls `PrepareFood(false)` directly).

## 3. Counters and check

13150 butler checks run with the butler's rules, 13151 butler meals started, 13152 of them for a teen or adult, 13153 EA static
cooking left to the butler's rule, 13154 errors. `Fixes.ButlerCookPathCheck(what)`: hooks n/3, switch, reflection found, per
butler its state, how many Sims its rule would cook for and the servings on the lot. 14080 (would): switch off, a butler's check
where its own rule wants a meal, EA's static body run.

## 4. Proof (forced repro, built 2026-12-21 from code, not yet run in game)

Repro `butlercookpath-force`, queue `tools/harness/queues/force-butlercookpath-1221.json` (Baseline-BP-Spring).
The agent step `butlercookpath_force` hires EA's butler, makes the teens and adults at home hungry with no food, and runs
EA's `CheckForChild` once per arm. Off: no meal, counter 14080 (would) +1. On: the butler is in `ButlerCook`,
13151 (fixed) +1, 13154 (errors) stays 0. `ButlerCookPathCheck("result")` logs the counter line.

## 5. Related, not built

`ButlerCook.ContinueCooking` has no return after `CompleteCooking`, so it can still push `BeginCooking` once (leads file
`butlercookreturn`); with this fix on that path is reached autonomously too. Worth pairing.

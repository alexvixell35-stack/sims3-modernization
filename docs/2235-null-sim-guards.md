# 2235: null Sim guards from the 12-19 long soak (boatsamenull, daycaresitnull)

2026-12-20. Built from code (decompiled + ilspycmd), offline self-check with mutants, **not run in game**. Both switches
default ON since 2026-12-21. EA tuning untouched. Code: `mods/ts3fixes/src/NullSimGuard.cs`, `NullSimGuardCore.cs`. Check:
`node tools/selftest/nullsimguard/run.ts`. Counters 12350-12353 (reservation `fixes-12350`, block 12350-12359).

## Evidence
The 12-19 long soak (four loads of one 30 MB Isla Paradiso save, about 82 sim days, ultra speed, two loads with the
fixes ON and two OFF) had two EA script errors outside the ErrorTrap correction logs, one in each mode:

| load | exception | stack |
|---|---|---|
| ON a | NullReferenceException | `Boat.AreSimsUsingTheSameBoat` < `GoHereWithSituation.ReserveFollowers` < `PutDownPickUpSimsState.GoToNextState` < `PutDownPickUpPetState.NextState` < `PutDownPickUpSimsState.Init` |
| OFF a | NullReferenceException | `DaycareSituation.GetDaycareSituationForSim` (offset 0) < `GetDaycareSituationForChild` < `InteractionQueue.InsertInteractionsToHandleBabiesAndToddlers` < `ProcessOneInteraction`, carrier in `CarryingChildPosture` |

## boatsamenull (`kBoatSameNull`)
[verified] `Boat.AreSimsUsingTheSameBoat(IEnumerable<Sim>)` reads `sim.Posture` for every entry without a null check.
`GoHereWithSituation.ReserveFollowers` passes `new List<Sim>(Followers) + Owner`. `GoHereWithSituation.CleanUp` sets
`Leader = Owner = null` and clears `Followers`, so a child state that moves to `MoveToPoint` after the situation ended
passes `{ null }` and throws. `GroupingSituation` passes its `Participants` the same way.

Fix: when the sequence holds a null, EA's own body runs on a copy without the nulls (a null entry is a Sim that is gone,
not one in a boat); without a null, EA's body gets the original sequence. For the ended situation the answer is true (no
one left), so `ReserveFollowers` returns before its follower loop, which would otherwise create interactions for a null
Sim. Counters [12350] lists cleaned, [12351] errors (EA's call kept).

## daycaresitnull (`kDaycareSitNull`)
[verified] `DaycareSituation.GetDaycareSituationForSim(Sim)` reads `sim.Autonomy.SituationComponent.Situations`.
`GetDaycareSituationForChild` checks only that the Sim is not null. The soak stack fails at offset 0 with a non-null Sim
argument, so `Autonomy` was null (a carried child whose autonomy was already torn down). Fix: a null Sim, `Autonomy` or
`SituationComponent` answers null, EA's own answer for a Sim in no daycare situation. Counters [12352] null answers,
[12353] errors.

Both are pure null guards with EA's result for every valid Sim, no save data and no household difference, so no hh
variant (CLAUDE.md household rule: EA bug fixes apply to all Sims).

## Siblings (leads, not built)
- `.Autonomy.SituationComponent` is dereferenced without a null check at 82 sites in 36 decompiled gameplay files
  (`grep -rn "\.Autonomy\.SituationComponent"`). Most run on live Sims; only this one showed up in logs.
- Static helpers that `foreach` over a `Sim` sequence and read `sim.Posture` / members with no null check: the boat helper
  is the only one in a soak stack so far.

## Soak leads not built here
- **Household pass-out stall (2,243 sim-min still).** EA's `BuffExhausted.PassOut` ends after `kPassOutMinutes` (60) in its
  sleep loop and accepts `CanceledByScript`. The stuck Sims stayed at energy -100 in `StandingPosture`, so they never
  reached the sleep loop, and their other interactions (Fridge_Have) stalled 150-250 sim-min too. Every 12-19 soak load
  shows the async route poll cap (`RouteBackoff.cs` AsyncWait, `kAsyncMaxPolls` 1000) hit for about 90 % of async plan
  waits: asyncCapHits / asyncWaits ON a 5844/6326, ON b 704/814, OFF a 2018/2227, OFF b 867/973, Moonlight Falls
  759/1020, against 0 in every spool run up to 12-17 (for example combo1211n-all-bp 0/23084). 1000 polls at about 33 ms
  a frame is the constant 33.5-34 s seen in the `ufplan` lines, about 240 sim-min at ultra speed: each route plan
  of the Sim's pre-sleep route waits out the cap and then re-plans synchronously, so npcstallend's cancel cannot land
  while the task sleeps in the poll loop. It is our async route path (managed jobyieldready / readyowndone with the
  ci-clroot1218 ts3native asi used by the soak), not EA's pass-out timer. Next step: a short load that compares READY
  answers between that asi and the stallwatch-1205 asi.
- Ghost NPC "trapped" in one room of a residential lot in every load (empty queue, watchdog resets each sim-day): cause
  not found cheaply.
- `ServingContainerGroup_GrabAServing` route fails (about 100 a load): they are our own `UnseenFallback` deadline cuts
  (`cut (UnseenFallback, mask 2)`, deadline 220 ms), not unreachable plates.

**Default ON (2026-12-21).** `boatsamenull`, `daycaresitnull` now default to ON (`kBoatSameNull`, `kDaycareSitNull` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.

## Forced repros (2026-12-21)

Queue `tools/harness/queues/force-pr1249-1221.json`, repros `boatsamenull-force` and `daycaresitnull-force`. The agent step
`nullsim_force` calls EA's `Boat.AreSimsUsingTheSameBoat({ null })` or `DaycareSituation.GetDaycareSituationForSim(null)`
once per arm and catches the throw inside the step. Off: EA's body throws (would 12354 / 12355). On: the guard answers
(fixed 12350 / 12352). `NullSimGuardCheck("boatsamenull" | "daycaresitnull")` logs one result line. Built from code, not
yet run in game.

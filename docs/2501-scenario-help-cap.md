# 2501. Move-in scenario workers: Max Time to Help for Flooding and BurialGround (scenariohelpcap, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `scenariohelpcap` (tuning `kScenarioHelpCap`), ON by default because it restores EA's intended behavior. Source
`mods/ts3fixes/src/ScenarioHelpCap.cs`, check `Fixes.ScenarioHelpCapCheck run|result` (`ScenarioHelpCapChecks.cs`).

## Bug

- [verified, decompiled `Sims3.Gameplay.Scenarios`] On a move-in, `PlayFlowModel` calls `Scenario.TriggerScenario`. The
  scenario sends a service worker who greets the family and, if they want help, stays in `ScenarioSituation.Fixing` until
  the job is done.
- `RodentsSituation`, `InsectSwarmsSituation` and `FireDamageSituation` arm a second alarm in `InitFixing`:
  `Worker.AddAlarm(<X>.kTimeToHelp, TimeToLeave, "Max Time to Help")` (shipped tuning: Rodents 2.5 h, InsectSwarms and
  FireDamage 2 h; the 3.5 h in the code is only the default). `TimeToLeave` sets
  `HangAroundBeforeLeaving` with the scenario's "AllClean" and "Leaving" strings.
- `FloodingSituation` and `BurialGroundSituation` arm only their repeating check, and neither has a `kTimeToHelp`:
  - Flooding leaves only when `Lot.FindBrokenObject()` returns null. That counts any broken object, also one the
    repairman cannot fix (a pet-scratched sofa, an umbrella) or cannot reach (a locked room), and objects the family
    breaks later.
  - BurialGround leaves only when no `Urnstone` on the lot has `MyGhost` out. The family's own graves put ghosts out every
    night.
- Effect: the repairman or ghostbuster can stay on the new home for good.
- Also (leads-svc-misc L3) [verified]: `ScenarioSituation.HangAroundBeforeLeaving.Init` queues `RouteToSim` toward the
  selected Sim (teen or older). Only the end of `RouteToSim.Run` calls `AddRouteAwayAlarm`, the alarm that leads to
  `LeaveLot`. A `RouteToSim` cancelled while still queued, or one lost from a saved queue, never runs, so the worker waits
  for good. A reset is handled by `serviceleave` (docs/564 §1), which re-arms the alarm.

## Fix

A poll alarm (one `NeverPersisted` global alarm, every `Repairman.CheckTime` minutes, the interval EA's own scenario checks
use) is armed at world load, only when the switch is on. Each pass:

1. A `FloodingSituation` or `BurialGroundSituation` in `Fixing` is timed from the first pass that sees it. After EA's own
   limit (read at use) it goes to EA's `HangAroundBeforeLeaving` with the scenario's own "AllClean" and "Leaving" strings, as the siblings'
   `TimeToLeave` does. EA's leave path then runs. The limits:
   - Flooding: `Repairman.MaxFixingTime` (shipped 4 h). The flooding worker is a repairman, and this is the time EA gives
     one for an ordinary call (`RepairmanSituation`). The first version used the siblings' 2.5 h, taken for 3.5 h: too
     short for a flood (shipped: 3 broken objects, 15 puddles), so it could send away a man who was still working.
   - BurialGround: `Rodents.kTimeToHelp` (shipped 2.5 h), the longest of the sibling scenarios' values.
2. A `ScenarioSituation.HangAroundBeforeLeaving` (any scenario) with no live alarm and no `RouteToSim` queued or running
   gets EA's own `AddRouteAwayAlarm()`, which is what `RouteToSim.Run` would have called.

- A poll instead of a hook on `InitFixing` means saves that are already stuck get the cap too. Their time counts from the
  first pass after load. An `InitFixing` alarm would also be persisted in the save with a callback into this mod.
- Only the scenario worker (a service NPC) is touched. No EA tuning value changes, and no player order is touched.
- Cost: one walk over `Situation.sAllSituations` every 5 sim-minutes. Unbounded worlds: proportional to live situations.
- Not changed: the BurialGround ghost check itself. Limiting it to the ghosts the scenario made would be the more exact
  fix, but it is riskier. Flooding's `FindBrokenObject` check is not filtered here: `repairdone` (docs/2500) has the
  filter for the repairman's own situation.

## Counters

| Slot | Meaning |
|------|---------|
| 13190 | Flooding worker sent to HangAroundBeforeLeaving by the cap |
| 13191 | BurialGround worker sent to HangAroundBeforeLeaving by the cap |
| 13192 | scenario leave alarm armed (HangAroundBeforeLeaving had none) |
| 13193 | polls |
| 13194 | errors |
| 14020 | would: a worker past the cap kept in Fixing (runtime switch off, once per situation) |
| 14021 | would: a HangAroundBeforeLeaving with no leave alarm (runtime switch off, once per situation) |

## Proof status

Forced repro `scenariohelpcap-force`, queue `tools/harness/queues/force-scenariohelpcap-1221.json`. The agent step
`scenariohelpcap_force` puts an NPC Flooding worker in EA's Fixing state with a scratched object on the home lot, sets the
poll clock past the limit, then runs one poll and EA's own check, off then on. Off must show `would` 14020 and Fixing
kept; on `fixed` 13190 and HangAroundBeforeLeaving; errors 13194 at 0. BurialGround (13191) and the leave alarm (13192,
would 14021) are not forced; they count in normal play. Built from code, not yet run in game.

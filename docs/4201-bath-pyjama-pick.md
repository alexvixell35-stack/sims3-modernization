# 4201: pyjama pick after a bath without an autonomy search (bathpjpick)

2026-12-22. Built from decompiled code, not yet run in game. Switch `bathpjpick` (tuning `kBathPjPick`, ON by default, logic
and performance improvement), file `mods/ts3fixes/src/BathPjPick.cs`, counters 38810-38814, repro `bathpjpick-force`, queue
`tools/harness/queues/force-bathpjpick-1222.json`.

## Cause [verified, decompiled]

- `Sim.GetOutfitForClothingChange(GettingOutOfBath)` is asked by every way out of a wash: Shower, Bathtub, Sink, SonicShower,
  AllInOneBathroom, ShowerOutdoor, ShowerPublic_Dance, SaunaClassic, Deodorant, DiveWell, CarMotiveMobile, Genie and others
  (22 callers), from `SwitchOutfitHelper.Init` and again from `ReInit` after an abort (Shower, Bathtub, Sink).
- When the queue holds no next interaction it calls `Autonomy.FindBestAction()`: a full local autonomy pass (scores the
  interactions on every reachable object, allocates the check table, adds a decision snapshot, builds an `InteractionInstance`
  and drops it). The answer is used only to ask whether that action needs the Sleeping posture on this lot (then Sleepwear).
- The next EA line already tests bedtime (`HoursUntilWakeupTime < kDefaultSleepTime + kClothingChangeHoursBeforeSleep` on a
  residential lot) for the same pick. The search looks like a dev shortcut ("ask autonomy"), not a design need.

## Fix

- While one Sim's GettingOutOfBath query runs, `Autonomy.FindBestAction()` for that Sim answers null without searching. A queued
  next interaction (a player order included) is still read first, as EA does.
- In its place EA's own sleep test: `Autonomy.ConsiderSleepingEvenWhenNotSleepy()` (bedtime and Energy at or below
  `kEnergyThresholdBelowWhichTheyWantToSleepWhenSleepyDuringTheirBedTime`, -60) or Energy at or below that same threshold at any
  hour, on a residential lot. True: Sleepwear, with the priority a found sleep action had (before career and party clothes).
- No EA tuning value changes; the threshold is EA's.
- Differences from EA: a Sim at Energy -60 or lower dresses in pyjamas even if autonomy would have picked something else first;
  a Sim above it whose best action would have been a nap gets EA's fallback (pyjamas near bedtime, career before work, party
  clothes, else unchanged). Only the outfit; the next action is still EA's autonomy.
- Cost: one full autonomy search less per wash exit (and per ReInit), for every Sim. Not timed here.

## Hooks

`Autonomy.FindBestAction()` (`BppAutHook`; 5 callers: this one, babysitter, daycare, Sim.cs) and
`Sim.GetOutfitForClothingChange` (`BppSimHook`), swapped only when on at load. Both have stubs (swap-stack-audit rows). The
FindBestAction hook adds one static compare for other callers.

## Counters

| slot | meaning |
|---|---|
| 38810 | search skipped (NPC) |
| 38811 | search skipped (household or selected Sim) |
| 38812 | errors |
| 38813 | would: the search ran for the pick with the runtime switch off |
| 38814 | pyjamas picked by the predictor |

## Repro (forced)

`bathpjpick-force`: an NPC with nothing queued next; EA's own `GetOutfitForClothingChange(GettingOutOfBath)` (a query, nothing
spins; FindBestAction is a Generic search and does not yield) with the runtime switch off (BROKEN, would 38813 up), then on
(FIXED, fixed 38810 up). Errors 0. The read line also gives the query's time in microseconds for both arms.

## Sibling note

The same method has other query side effects (the GoingOffLot value, the outerwear return category, Insane re-rolls) and is
also asked as a plain query (`SleepingPosture.PreExitContainer`); a side-effect-free variant is a separate lead. See docs/4200
for the GoingOffLot value. On a 4x or streamed world nothing changes.

# 4201: pyjama pick after a bath without an autonomy search (bathpjpick)

2026-12-22, corrected the same day. The first version ran in game (search skipped, errors 0); the corrected pick is built from
decompiled code and not yet run in game. Switch `bathpjpick` (tuning `kBathPjPick`, ON by default, logic and performance
improvement), file `mods/ts3fixes/src/BathPjPick.cs`, counters 38810-38814, repro `bathpjpick-force`, queue
`tools/harness/queues/force-bathpjpick-1222.json`.

**Correction.** The first version called a Sim sleepy at any hour when Energy was at or below
`kEnergyThresholdBelowWhichTheyWantToSleepWhenSleepyDuringTheirBedTime`, taken as -60. That is the default in the code; the
shipped XML says 50, and EA uses it in bed time only. Every wash at home with Energy at 50 or below ended in pyjamas, also at
14:00. The threshold is no longer read by this fix.

## Cause [verified, decompiled]

- `Sim.GetOutfitForClothingChange(GettingOutOfBath)` is asked by every way out of a wash: Shower, Bathtub, Sink, SonicShower,
  AllInOneBathroom, ShowerOutdoor, ShowerPublic_Dance, SaunaClassic, Deodorant, DiveWell, CarMotiveMobile, Genie and others
  (22 callers), from `SwitchOutfitHelper.Init` and again from `ReInit` after an abort (Shower, Bathtub, Sink).
- When the queue holds no next interaction it calls `Autonomy.FindBestAction()`: a full local autonomy pass (scores the
  interactions on every reachable object, allocates the check table, adds a decision snapshot, builds an `InteractionInstance`
  and drops it). The answer is used only to ask whether that action needs the Sleeping posture on this lot (then Sleepwear).
- The next EA line tests the hours before waking (`HoursUntilWakeupTime < kDefaultSleepTime + kClothingChangeHoursBeforeSleep`)
  for the same pick. It is not a fallback in the shipped game: `kClothingChangeHoursBeforeSleep` is -50 there (2 in the code), so
  the test is never true. The search is the only source of pyjamas, and the fix must answer the same question: does he sleep next?

## Fix

- While one Sim's GettingOutOfBath query runs, `Autonomy.FindBestAction()` for that Sim answers null without searching. A queued
  next interaction (a player order included) is still read first, as EA does.
- In its place EA's own test for "may this Sim go to sleep by himself", `BedSleep.CanSleep(sim, autonomous)`, which every autonomous
  bed pick has to pass. True: Sleepwear, with the priority a found sleep action had (before career and party clothes). It is true
  - at any hour with Energy in the Sleepy, Tired or Exhausted range (`Motives.IsSleepy()`; shipped: -60 or lower), or
  - in the 8 hours before waking with Energy at or below the shipped 50 (`Autonomy.ConsiderSleepingEvenWhenNotSleepy()`),
  and false for a Sim who is Buzzed, has a crying baby in the house, or is a visitor who was not asked to stay. A bed on the lot is
  needed too, and mummies never sleep by themselves (EA's own test in the same interaction).
- No EA tuning value changes.
- Differences from EA: a sleepy Sim whose best action would have been something else first (food, toilet) dresses in pyjamas; one
  who may sleep by himself but would have picked something else in bed time does too. Only the outfit; the next action is still EA's
  autonomy.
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

`bathpjpick-force`: at 14:00 an NPC at home, not in his bed time, with nothing queued next; EA's own
`GetOutfitForClothingChange(GettingOutOfBath)` (a query, nothing spins; FindBestAction is a Generic search and does not yield), once
with Energy 30 and once with Energy -70 (the old value is put back). Runtime switch off: BROKEN, the search ran (would 38813 up).
On: FIXED, skipped (38810 up), no pyjamas at 30, pyjamas at -70. Errors 0. The read line also gives the query's time.

## Sibling note

The same method has other query side effects (the GoingOffLot value, the outerwear return category, Insane re-rolls) and is
also asked as a plain query (`SleepingPosture.PreExitContainer`); a side-effect-free variant is a separate lead. See docs/4200
for the GoingOffLot value. On a 4x or streamed world nothing changes.

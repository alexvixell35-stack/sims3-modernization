# 2037: EA life-stage defects (aging, death, pregnancy)

2026-12-14. Static: decompiled game code (simler90's core; the same in vanilla). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (all default on), one pair per fix: `resurrectmarryable`, `npcageoccult`, `twingenderdraw`, `lifefruitextend`,
`tripregnancymerge`, `supervampelder`, `petaginground`, each with an `...hh` switch, and `lifespantext` alone. The base
switch never acts when a household, selected or unknown-scope Sim is involved; the `hh` switch widens it to them (each is
an EA bug and the fix keeps EA's own path). Code: `mods/ts3fixes/src/LifeStageFix.cs`, rules in `LifeStageFixCore.cs`,
self-check `tools/selftest/lifestagefix` (53 rows), repro `lifestagefix-check`, status op `LifeStageFixCheck`. No
counters, nothing saved, no save format change: every write is to a field EA itself saves.

Numbers are the shipped tuning (elder death chance per day 30 / 20 / 14 / 6 / 3 %, Sim days per aging year
2 / 4 / 7 / 15 / 75, `kMinAgingDays` 2, life fruit +1 day).

Two methods already had a hook, so the fix rides in it instead of a second swap: `AgingState.PreInstantiateSim`
(`AgeUpAbortHook`, AgeUpAbort.cs) and `Pregnancy.StartFromMerge` (`DdPregMergeHook`, DeadRefsDescRev.cs). Each added
call is behind its own switch and never throws.

## 1. `resurrectmarryable`: a Sim brought back to life stays unmarryable [verified]

- Death sets `Contactable` and `Marryable` off (`Urnstone.FinalizeSimDeath`, the world-builder dead path, `Sim` death).
- `Urnstone.GhostToSim` (ambrosia, Grim Reaper chess, genie wish, wand, time machine, a trip back as a Sim) puts back
  `Contactable` only. `GhostToPlayableGhost` puts back both.
- Seen in play: `SocialTest.CanGetMarried` refuses Propose for the Sim for good.
- Fix: after EA's `GhostToSim`, a Sim that is no longer a ghost gets `Marryable = true`.
- Scope: the resurrected Sim.
- Status `stuck-unmarryable`: loaded living humans, young adult or older, `Contactable` on and `Marryable` off, not in
  the service household (the Time Traveler sets the same two flags) and not a genie (off while in the lamp). Counted,
  never repaired: `GhostToSim` destroys the grave and clears the death type, so nothing tells a resurrected Sim apart
  from one a mod or the player made unmarryable.

## 2. `npcageoccult`: an age-up without a Sim skips the occult steps [verified; vampire visual inferred]

- The interactive `AgeUp` runs, after `AgeTransitionCompleted`: a vampire that was a baby or a teen is re-added
  (`AddOccultType(Vampire, addOutfit: was a baby, fromRestore: true)`: toddler birthmark and teeth, Young Adult
  VampireFood favourite); a mermaid that became a toddler or teen is re-added; a mermaid teen or older gets
  `OccultMermaid.CreateTailOutfit`.
- `AgeUp.Execute` with no Sim (NPC age-up, a child at boarding school) calls `AgeTransitionWhileUninstantiated`; the
  age-up ends in `AgingState.PreInstantiateSim`, which calls only `AgeTransitionCompleted`. `SimBuilderTask` re-makes
  the scales outfit, not the `MermaidTail` special outfit.
- Seen in play: an NPC mermaid teen swims on legs, also after joining the household.
- Fix: in `AgeUpAbortHook.PreHook`, after EA's method, when the age moved, EA's block runs with EA's own calls.
  The baby's vampire outfit re-makes (and releases) every outfit, so the outfit key `PreInstantiateSim` hands to
  `Instantiate` is moved to the new outfit at the same category and index; when that key is not found the vampire
  step is skipped (`outfit-skips`).
- Scope: the Sim. Clouding never leaves a household Sim without a Sim, but EA's boarding school does (the student is
  destroyed and made again off screen), so `npcageocculthh` exists.

## 3. `twingenderdraw`: after a gender reveal, twins are the same sex [verified]

- `Pregnancy.DiscoverBabyGender` calls `DetermineGenderOfBaby()`: a new `Random(mRandomGenSeed)`, one draw, kept in
  `mGender`.
- `CreateNewborns` (and the before-packing variant) makes a new `Random(mRandomGenSeed)`. Baby 1 takes `mGender`
  without a draw, then `mGender` is cleared; baby 2 draws the first number of the same seed, the reveal's draw.
- Seen in play: after the doctor's reveal, twins always share the sex (triplets: babies 1 and 2).
- Fix: a hook before `DetermineGenderOfBaby(Random)` uses up one draw when the gender is already set. Each baby then
  gets the number it would get without the reveal (self-check: 400 seeds, twins and triplets).
- Scope: the mother.

## 4. `lifefruitextend`: life fruit past the elder minimum is lost [verified]

- `AgingState.ExtendElderLifeSpan`: for an elder past the minimum it sets the extension to (days as elder - minimum)
  and then adds the days, dropping a larger stored extension.
- Seen in play: three life fruits on one day give +1 day, not +3.
- Fix: after EA's method the extension is at least the one before plus the days.
- Scope: the elder. Callers: eating life fruit and a cheat on the active Sim.

## 5. `tripregnancymerge`: a pregnancy from a trip loses its data at home [verified]

- `SimDescription.MergePregnancyInformation` -> `Pregnancy.StartFromMerge`: `new Pregnancy(woman, null)` (new seed, no
  dad occult) plus the dad's id and death type; `MergeData` copies hour, score, advice, sex offset and mutation chance.
- Left behind, though `ExportContent` carries them: `mRandomGenSeed`, `mGender` (a revealed gender), `mCurrentMoodScore`,
  `mMultipleBabiesMultiplier`, `mMomDeathType`, `mForcedTrait` (hot tub, tree house and some WooHoo), and the two
  ghost-potion flags. `mDadOccultType` is not exported.
- Fix: in `DdPregMergeHook.MergeHook`, after EA's method, those fields come from the trip's pregnancy, and the dad's
  occult types from his `SimDescription` when it is loaded.
- Scope: the mother (a household Sim on every trip, so `tripregnancymergehh` does the work).

## 6. `supervampelder`: a Super Vampire elder dies of old age [verified]

- `AgingManager.SimIsCloseToAging`, elder branch: Full Of Life and the minimum, then the daily death chance. No Super
  Vampire test; the `MiniSimDescription` twin has one, and `GetMaximumAgingStageLength` keeps younger Super Vampires
  from aging.
- Fix: a hook before the method answers "not old enough" for an elder with the Super Vampire trait.
- Scope: the elder.

## 7. `petaginground`: pet stage lengths are rounded at load [verified code, panel flow inferred]

- `AgingManager.SetAgingLengthFromOptions` (pets, at load): `Math.Round(days / daysPerYear, 1)`. The human path and the
  options panel's `SetAgingStageLength` do not round.
- Epic (75 days a year): a 2 or 3 day stage becomes 0 years, a 4 day stage 7.5 days; Normal: 2 days become 2.1.
- Fix: after EA's method, when the option is set and the rounded value differs, EA's `SetAgingStageLength` sets the
  exact value (the option read after EA raised it to `kMinAgingDays`).
- Scope: one value for every pet of a species and age, household pets included, so it acts only with
  `petagingroundhh` on. Runs at world load: a switch change takes effect at the next load.

## 8. Looked at, not built: `highchairphantom`

- `HighChairBase.GiveBabyFood` / `GiveBottle` set the chair's `FoodBowl` / `BabyBottle`, then yield on animations
  before queueing `ToddlerEatFood` / `ToddlerDrinkBottle`, the only interactions that clear it besides the chair's
  `DoReset`. A reset in between leaves the bowl, and both tests refuse while it is set.
- Not built: neither class has a `Cleanup` to extend (a swap of the shared base `Cleanup` would touch every
  interaction), and a `try / finally` around `Run` cannot tell its own bowl from a second feeder's without guessing
  from the use list. The chair's reset already clears it. Frequency unknown.

## 9. `lifespantext`: the options lifespan text for a level is off [verified, panel text only]

- `GetAverageSimLifespanInDays(spanLevel)` means to add the days until half the elders died to the minimum lifespan of
  that level. Its loop adds the chance times the share still alive each day until half have died, but `GetChancePerDayElderWillDie` gives
  a percent (shipped 30, 20, 14, 6, 3; `RandomUtil.RandomChance` reads it against 0-100), so the loop stops after one day
  on every level. It also reads the live `AgingInterval`, not `spanLevel`.
- Effect (minimums 25, 90 and 964 days, the panel rounds): every level reads its minimum + 1 day. Normal shows 90 (fixed:
  100), Epic 960 (fixed: 990).
- Fix: after EA's method, EA's loop count (over the live chance as EA reads it) is swapped for the days to half of the
  level's own chance per day as a fraction.
- Scope: no Sim; one switch.

## 10. Checks

- `node tools/selftest/lifestagefix/run.ts`: 53 rows (household gate, each rule, EA's code as mutants).
- Repro `lifestagefix-check`: switches off, `LifeStageFixCheck status`, switches on, `status`. Expected: `hooks=8/8
  errors=0 not-found=none`.
- `LifeStageFixCheck status`: per fix, how often it acted this session; `stuck-unmarryable`; `outfit-skips`.
- Forced repros `<switch>-force` for resurrectmarryable, twingenderdraw, lifefruitextend, supervampelder, petaginground and
  lifespantext (agent steps in ForceLifeStageHandlers.cs call EA's own method), queue `force-pr1111-1221.json`: off arm
  `verdict: BROKEN` with `<switch>_would` up, on arm `verdict: FIXED` with `<switch>_fixed` up, errors 0. Counters 22840-22864
  (would / fixed / errors per fix, `LifeStageFixCheck result`). Built from code, not yet run in game.
- No forced job for npcageoccult (it would age a townie for real: EA's PreInstantiateSim builds the next-age outfits and
  runs AgeTransitionCompleted, no undo; the save has no occult townie with a deferred age-up) or tripregnancymerge
  (StartFromMerge cancels the mother's aging alarms and hooks mood and topic handlers that cannot be undone; the real
  path needs a trip). In normal play `npcageoccult_would` / `_fixed` and `tripregnancymerge_would` / `_fixed` count them.

## 11. Still inferred

- The in-game effect of every fix: nothing was run in game.
- That each hook goes in (`hooks=8/8`): the targets resolve at build time, the swaps run in game.
- §2: the vampire baby's outfit move inside `Instantiate` (simler90's `B35PreInstantiate` keeps the default key in
  step), and the cost of the tail build at instantiation (EA's interactive age-up pays the same).
- §3: that `System.Random` in the game draws as the self-check's does (the order of draws is what the fix changes).
- §7: that the panel always writes the pet options (a 0 keeps EA's default and is left alone).
- §1: how many saves hold stuck Sims (`stuck-unmarryable` counts them).

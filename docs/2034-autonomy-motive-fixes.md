# 2034: four EA autonomy and motive defects

2026-12-14. Static: decompiled game code (the same in simler90's core). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (default on except `funexittest`, see §1), one pair per fix: `funexittest`, `bedtimeenergydesire`, `resortpoolhygiene`,
`decayfreezerestore`, each with an `...hh` switch. The base switch never acts for a household, selected or
unknown-scope Sim; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path). Code:
`mods/ts3fixes/src/AutonomyFix.cs`, rules in `AutonomyFixCore.cs`, self-check `tools/selftest/autonomyfix` (44 rows),
repro `autonomyfix-check`, status op `AutonomyFixCheck` (`status`, `reset`). Session counters in memory only; nothing
saved, no save format change.

Numbers below are the shipped tuning (Motives XML `B56101E9CA0B1309`, Autonomy XML `3407706AB3502622`, Motive XML
`F8D47557A2E45D9E`). Interaction tuning (ITUN: FunExit flags, advertised and actual outputs) was not available.

## 1. `funexittest`: the autonomous FunExit test and the exit disagree [verified]

**Default OFF (both switches).** In the rewind A/B (4 arms, about 25 min each) the symptom, a fun interaction picked
and left at once, never showed in any arm (`fun-quick-exits-human=0`, `-pet=0`, with the fix off and on), while the
fix acted 19,620-43,752 times per arm. A split rerun (this fix alone vs the other three, twice each) passed all four
arms, so the two crashes seen in the first A/B are not tied to it. The code reading stands, but a fix that changes
autonomy this often with no visible symptom needs an in-game case first.

- Test: `InteractionDefinition.Test`, autonomous only: `tradeoff.FunExit && Motives.FunInteractionTest(funMaxed: false)`
  blocks the pick. `FunInteractionTest` compares with `kFunExit*` (user-directed, human values) for every species;
  horse thirst uses `kPetFunExitHorseThirst`.
- Exit: `InteractionInstance.UpdateLoop` -> `Motives.FunExitCheck(this, !satisfiesFun, Autonomous)` ->
  `CheckMotivesForTimeToLeave`. Autonomous: `kAutonomousFunExit*` for humans, `kAutonomousPetFunExit*` for pets
  (horse thirst `kAutonomousPetFunExitHorseThirst`; alien, bot and temperature `kAutonomousFunExit*`).
- Shipped, test blocks at / autonomous exit at: humans Hunger -81 / -62, Bladder -91 / -61, Energy -90 / -82,
  Social -101 / -101, AlienBrainPower -90 / -82, Battery -90 / -82, Maintenance -80 / -70; pets Hunger -81 / -37,
  Bladder -91 / -61, Energy -90 / -82, Social -101 / -30; horse thirst -72 / -62; temperature -90/90 both.
- Seen in play **[inferred]**: in the gap a Sim or pet picks a FunExit activity, leaves on the first update with a
  MotiveFail balloon, and can pick it again. Counter `fun-quick-exits` measures it.
- (a) Fix: `FunInteractionTest(false)` runs EA's body with the limits the exit uses for an autonomous interaction, by
  species. `funMaxed` calls run EA's method. EA's two other callers, `PlayGroundObject.TryMovingToAnotherObject` and
  `CocktailTableArcadeMachine.PlayGame.LoopCallback`, use the method as an in-interaction exit check: while the Sim's
  current interaction targets one of those objects, EA's method runs.
- (b) Fix: `CheckIfTimeToLeave`'s normal branch leaves for any motive at its limit. `StressExitCheck` and EA's own
  fun-maxed branch do not leave for a motive the interaction itself satisfies
  (`InteractionInstance.IsInteractionProvidingSatiableMotive`). A hook before EA's method answers false when the motive
  is at the normal limit and the Sim's current interaction satisfies it, so EA's method (and its MotiveFail push) does
  not run. In the fun-maxed branch EA already answers false then, so the answer only changes in the normal branch. No
  method copy.
- Scope: the Sim whose motives are tested.
- Limit: an interaction that gives a motive less than its decay keeps the Sim in until the stress exit or the
  fun-maxed path, as EA's stress exit already does.

## 2. `bedtimeenergydesire`: every Energy change gets the bedtime sleep desire [verified]

- `InteractionScorer.HowMuchCommodityChangeIsDesired(c, change)`: when the desire curve is flat (`dY == 0`), `c` is
  Energy and `Autonomy.ConsiderSleepingEvenWhenNotSleepy()` (bedtime and Energy <= 50), it returns
  `Autonomy.kDesireToGoToSleepWhenSleepy` (200) whatever `change` is, zero and negative included.
- Seen in play **[inferred]**: at bedtime an interaction that costs Energy scores like a bed on its Energy line.
- Scaling: not built. `change` is `CommodityChange.GetActualChange()` = `mConstantChange`, the advertised value.
  `Motives.EnergyGainRate` (cached in `Motive.UpdateMotiveWithDecay` from the BedSleep tuning) is that output's
  `mActualValue * mMultiplier`, the real per-hour rate. Not the same units, so `min(1, change / EnergyGainRate)` is not
  built. The bed's advertised Energy `ConstantChange` would be the right reference, but per-bed ITUN values were not
  available, and a bed that advertises less than BedSleep on `Bed` would lose part of EA's value.
- Fix: after EA's method, for Energy with `change <= 0` and EA's answer equal to the constant, the answer is 0 (EA's own
  formula on a flat curve). Every gain keeps the constant: bed sleep keeps EA's full value, and so do small gains
  (coffee, a nap).
- Exactness: for `change <= 0` EA's normal formula `dY * change * 0.005` cannot reach 200 on the shipped curves.
- Cost: hot path. The hook adds the swap's call and one compare for any commodity but Energy. The [AutShadow] worker
  runs the same hook (same answers); it counts on the sim thread only.

## 3. `resortpoolhygiene`: the unchlorinated resort pool Hygiene loss never runs [verified]

- `Motive.UpdateMotiveWithDecay`: Hygiene, posture satisfies SwimmingInPool, container a `Pool` on a `kEP10_Resort`
  lot, not chlorinated: `+ kSwimmingInUnchlorinatedResortPoolHygieneAmount * hours` (-20 per hour).
- `Motive.Update` calls `UpdateMotiveWithDecay` only while decay is on, and `SwimmingInPool.InitPosture` calls
  `Motives.SetDecay(Hygiene, false)` (back on in `OnExitPosture`). `Motive.SetValue` also refuses writes while decay is
  off. The line is dead.
- Fix: `Motives.UpdateMotives` is already hooked (`MotiveBuf.cs`, one hook per method); that hook now calls
  `AfxPoolHygiene` after EA's update for a Sim in the `SwimmingInPool` posture. Under EA's exact condition, with Hygiene
  frozen (else EA's line runs itself), no BuffPristine, a high-LOD Sim with motive decay on and an update no longer than
  `kMaxUpdateHoursBeforeAutoSatisfy` (EA auto-satisfies longer ones), Hygiene goes to value + rate x hours through
  EA's `Motives.SetValue(kind, value, hours)` (range clamp, lifetime rewards and motive cheats, Delta and UI arrows),
  with `Motive.SetDecay(true)` for that one call and `false` right after.
- Not changed: normal Hygiene decay stays frozen while swimming (EA freezes it in every pool).
- Cost: one posture type test per Sim motive update.

## 4. `decayfreezerestore`: a restore ends a buff's motive freeze [verified]

- Buffs that freeze in `OnAddition` (`Motives.FreezeDecay`): `BuffPristine` Hygiene, `BuffStuffed` Hunger,
  `BuffSanguineSnack` VampireThirst, `BuffShortOut` Hunger, Bladder, Energy, Social, Fun, `BuffFairyAuraFailure`
  AuraPower. Each restores in `OnRemoval`.
- `Motive` has one decay bool. `Motives.SetDecay(c, true)`, `RestoreDecay(c)` and `RestoreDecays()` set it whatever
  froze it: leaving a pool ends Pristine's freeze, `RestoreDecays` in cleanups (`RabbitHole` GetCaught and others)
  ends all of them, an interaction's own freeze and restore ends Stuffed's.
- Fix: after each of the three EA methods, a motive of the table whose buff is still on the Sim and whose decay is on
  is frozen again with EA's `Motives.FreezeDecay(c, false)` (value kept). The buff guids are found once by class in
  `BuffManager.BuffDictionary` (BuffPristine's guid has no `BuffNames` entry of that name).
- Removal stays right: `GenericManager.RemoveElement` takes the buff out before `OnRemoved`, so the buff's own
  `OnRemoval` restore sees it gone. `BuffShortOut.OnTimeout` uses `EnableMotive` (not hooked), then the buff is removed.
- Not covered: callers at the `Motive` level (`BotChargingStation`, `AcademicCareer`, `GroupingSituation`) and
  `Motives.EnableMotive` (a `Motive` does not know its Sim).

## 5. A/B counters (observe only)

Counted with the switches on or off in counter slots 23294-23297, printed by `AutonomyFixCheck status`; `reset` zeroes them.

- `fun-quick-exits-human`, `fun-quick-exits-pet`: `CheckMotivesForTimeToLeave` said leave for an autonomous FunExit
  interaction within one sim-minute of its start (EA's fun-maxed exit left out).
- `bed-picks`, `other-energy-picks`: `Autonomy.PerformInteraction` (not a reaction) while
  `ConsiderSleepingEvenWhenNotSleepy()` is true, for an interaction with an Energy output: `BedSleep` or anything else.
- `fix-acted`: `funexittest=<test blocks>+<exits kept>` (a test block is counted where EA's limits let the pick
  through), `bedtimeenergydesire`, `resortpoolhygiene` (updates), `decayfreezerestore` (motives frozen again).

No allocation per scored interaction: the scorer hook allocates nothing, the buff and tunable tables are filled once.

## 6. Checks

- `node tools/selftest/autonomyfix/run.ts`: 44 rows (household gate, each rule, EA's behaviour as mutants).
- Repro `autonomyfix-check`: switches off, `AutonomyFixCheck status`, switches on, `status`. Expected:
  `hooks=9/9 errors=0 not-found=none`.
- Rewind A/B: `reset` at the start of each arm, `status` at its end.
- Forced repros `funexittest-force`, `bedtimeenergydesire-force`, `decayfreezerestore-force`, queue
  `tools/harness/queues/force-pr1122-1221.json`. Each arm makes one call into EA's hooked method on a household human:
  Hunger between the two FunExit limits, then `FunInteractionTest(false)`; an Energy loss scored at 02:00 where the
  curve is flat; `RestoreDecay(Hygiene)` with BuffPristine on. Off must give `verdict: BROKEN`, on `verdict: FIXED`.
- Counters 23280-23297 (would, fixed, errors per switch, then the observe-only ones). `AutonomyFixCheck result` writes
  one line per switch to ts3native.log. `resortpoolhygiene` has no forced repro: it needs a Sim swimming in an
  unchlorinated pool on an EP10 resort lot. Its would (23288) and fixed (23289) counters show it in normal play.
  Built from code, not yet run in game.

## 7. Still inferred

- The in-game effect of all four fixes and the counters: nothing was run in game.
- That each hook goes in (`hooks=9/9`): the targets resolve at build time, the swap itself runs in game.
- ITUN values: which interactions have FunExit, Energy outputs and their advertised sizes.
- §1 (a): an autonomous test asked while the Sim is in a playground or cocktail arcade interaction keeps EA's limits.
- §2: whether small Energy gains should be scaled (needs ITUN).

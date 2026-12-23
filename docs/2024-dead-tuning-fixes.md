# 2024: Dead tuning fixes

2026-12-13. Four EA defects where a tunable or a method exists and nothing reads it, or the wrong one is read. Built,
self-checked offline, **not run in game**.

Marks: **[verified]** = the code path was read end to end in the decompiled game and the effect follows from it.
**[inferred]** = needs a game check or XML data. **[measured]** = a number from a run; this doc has none yet.

EA paths are in the decompiled `Sims3GameplaySystems` (`sys/`, simler90's core) and `Sims3GameplayObjects` (`obj/`).
simler90's objects DLL was checked per method with ILSpy where marked.

Source: `mods/ts3fixes/src/DeadTuning.cs`, rules in `DeadTuningCore.cs`, self-check `tools/selftest/deadtuning` (31 rows).

**The shipped tuning XML was not read.** Every number below uses the defaults in the code. The fixes read the tunables
when they are used, so XML tuning and tuning mods apply, and `DeadTuningCheck status` prints the values the game loaded.

## Switches

Every fix changes money, grades or behaviour of Sims, so each has two switches (household rule):

| Switch | Default | Acts on |
|---|---|---|
| `consignskillcurve` | on | nothing by itself: every sale roll is for an active-household Sim |
| `consignskillcurvehh` | on | the sale rolls (with `consignskillcurve`) |
| `studybuffbonus` | on | Sims that are not household, selected or of unknown scope |
| `studybuffbonushh` | on | household and selected Sims too (with `studybuffbonus`) |
| `geniusiqboost` | on | as above |
| `geniusiqboosthh` | on | as above |
| `lunacychance` | on | as above |
| `lunacychancehh` | on | as above |

Tuning: `kConsignSkillCurve`, `kStudyBuffBonus`, `kGeniusIqBoost`, `kLunacyChance`, each with `...Hh`. No counters.

## 1. Consignment: skill lowers the sale chance

**Bug [verified].** `ConsignmentRegister.InitializeData` (`obj/Sims3.Gameplay.Objects.Register/ConsignmentRegister.cs:604`),
`BotShopRegister.InitializeData` (`:834`) and `PotionShopConsignmentRegister.InitializeData` (`:795`) all hold

    sSkillVsSaleChanceCurve = new Curve(kSaleProbabilityFrequencyXValues, kSaleProbabilityFrequencyYValues);

two lines above the same call for `sFrequencyVsSaleChanceCurve`. `kSaleProbabilitySkillXValues {0, 3, 5}` and
`kSaleProbabilitySkillYValues {0.1, 0.5, 0.9}` have no reader in any of the three files. No other register has a sale
chance curve (the other `*Register.cs` files were searched). simler90's objects DLL has the same line in all three
methods, and the same `GetChanceOfSale` [verified, ILSpy].

**How it feeds the roll [verified].** `GetChanceOfSale` is a sum of five weighted curve values:

    0.25 * skillCurve(Consignment level) + 0.2 * valueCurve(value) + 0.2 * frequencyCurve(consign attempts)
      + 0.2 * ageCurve(days consigned) + 0.2 * qualityCurve(quality)

times 1.15 after the reputation opportunity. All three registers use the Consignment skill. `OnDailyAlarm` is the only
caller: once a day, per consigned item, `RandomUtil.RandomChance01(chance)`; a hit sells the item. It skips every Sim
that is not in the active household.

**Player effect (code defaults, self-check rows).** Skill term of the chance per daily roll:

| Consignment level | 0 | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|---|
| EA | 0.175 | 0.150 | 0.125 | 0.100 | 0.0625 | 0.025 |
| fix | 0.025 | 0.058 | 0.092 | 0.125 | 0.175 | 0.225 |

Example: a 100-simoleon item of Nice quality on its first day, first attempt (the other four terms sum to 0.42).
Level 0: 59.5% with EA's curve, 44.5% with the fix. Level 5: 44.5% with EA's curve, 64.5% with the fix. So a master
seller gains 20 points per item per day, and a Sim below level 3 loses up to 15: that is what EA's skill arrays say.
`Curve.Fx` is not clamped: past the last point it extends the last segment [verified].

**Fix.** A hook before each register's `OnDailyAlarm` sets `sSkillVsSaleChanceCurve` from the skill arrays when both
switches are on and the arrays are usable (same length, not empty), else from the frequency arrays, which is EA's
curve. Nothing is saved. The curve is static and all rolls are for active-household Sims, so the base switch alone
leaves EA's curve.

## 2. Study buffs give no grade bonus

**Bug [verified].** `BuffStudiousStudier` (+0.2), `BuffStudyHolic` (+0.4) and `BuffStudyFatigue` (-0.2) each declare
`kBonusToAcademicPerformanceMotive`, "Added bonus to the AcademicPerformance Motive multiplier when the Sim has this
buff" (`sys/Sims3.Gameplay.ActorSystems/BuffStudiousStudier.cs:10` and siblings). None has a reader. Sources of the
buffs: the paid after-hours study session (`AcademicCourse.cs:949`, one of the first two at random).
`AcademicTextBook`'s `SetupInteractionTones` (`AcademicTextBook.cs:208-223`) adds a local `num` that is always 0 to its
three tone multipliers.

**Where EA meant it [inferred].** The comment names the AcademicPerformance motive multiplier. Five places set it with
`InteractionInstance.SetMotiveMultiplier(CommodityKind.AcademicPerformance, ...)`: the textbook, computer and phone
study loops (each from an `AcademicStudyTone`), the class loop (`AttendUniversityClassInRabbitHole.Loop`,
`AcademicCourse.cs:539`, also used by tests) and the phone's "ask followers for help". The fix covers class and
study, not the followers interaction. Two notes against a stronger claim:

- In the computer and phone copies of `SetupInteractionTones` the slot that is `num` in the textbook holds the
  graduation gnome multiplier, so the textbook's empty local may be a dropped gnome term, not a buff term.
- The class loop has its own XML list, `kBuffsThatModifyAcademic` / `kBuffMultipliers` (empty in code). If the shipped
  XML lists a study buff there, EA already applies it in class. The fix checks the list at run time and skips such a
  buff in class; `class-list=<entries>/<study buffs in it>` in the status line shows it.

**Fix.** A hook on `InteractionInstance.SetMotiveMultiplier(CommodityKind, float)`. For AcademicPerformance, when the
interaction is the class or offers an `AcademicStudyTone`, it adds the bonus of each of the three buffs the actor
has. In class the bonus is multiplied by EA's course load and term length factors, because EA applies them after its
own sum. A penalty stops at 0 and a negative multiplier is left alone.

**Player effect (code defaults; the degree multiplier comes on top).** Studying: light tone 0.8 becomes 1.0 with
Studious Studier and 1.2 with Study Holic; normal 1.0 becomes 1.2 / 1.4; hard 1.2 becomes 1.4 / 1.6 (+17% / +33%).
Study Fatigue: light 0.8 becomes 0.6 (the other tones are already blocked by EA). In class with 3 courses and a
one-week term: +0.15 / +0.30 / -0.15 on the tone's multiplier.

## 3. Genius IQ: the performance boost is never read

**Bug [verified].** `BuffGeniusIQ.kPerformanceGainMultiplier` (1.15, "Performance multiplier boost to Sim in class and
studying for tests") and `kTeenPerformanceGainMultiplier` (1.15, "Teen performance multiplier for Sim in school") are
read only by `BuffInstanceGeniusIQ.GetPerformanceBoostSimStudying` / `GetPerformanceBoostTeenSimStudying`
(`BuffGeniusIQ.cs:29-37`). Both have no caller in `sys`, `obj` or the UI. The influence skill part of the buff works.

**Fix.** The hook of fix 2 multiplies the AcademicPerformance multiplier by `BuffGeniusIQ.PerformanceGainMultiplier`
at the same sites (class and studying) while the actor has the buff. Sites [inferred from the comment]. Player effect:
15% faster academic performance gain while the Brain Enhancing Machine's buff lasts; with Study Holic on the hard tone
(1.2 + 0.4) * 1.15 = 1.84.

**Not wired: the teen multiplier.** The comment says school, the method name says studying. School performance is
`Career.UpdatePerformance`, shared with every job, and the Brain Enhancing Machine's target lists exclude teens
(`!sim.SimDescription.TeenOrBelow`, `BrainEnhancingMachine.cs:256`); whether a teen can get the buff as the actor is
in the interaction tuning, not read. Intent unclear, so no hook.

## 4. Lunacy: the chance tunable is dead

**Bug [verified].** `BuffLunacy.AddRandomSocial` (`BuffLunacy.cs:59`) rolls `RandomUtil.RandomChance01(0.33f)` for the
solo freak out; `kChanceFreakOutSocial` (code default 0.5, "Chance of doing a Lunatic social or freak out social") has
no reader. Same in simler90's core [verified, ILSpy].

**Fix (reworked 2026-12-16; his PR's hook ran a retyped copy of the method).** EA's `AddRandomSocial` always runs. With
the fix on (a tuned value other than 0.33, inside 0-1) it runs armed: the first `RandomUtil.RandomChance01` call with EA's
literal 0.33 made on the sim thread while it runs rolls `kChanceFreakOutSocial` instead, through EA's own
`RandomChance01` (a second hook, on `RandomChance01(float)`, that does nothing unless armed). EA's code then does the
freak out or the social, the alarm reset and everything else. When the actor is alone on the lot EA makes no roll and
nothing changes. Rule: `DeadTuningCore.LunacyTakeRoll`. Cost outside the scope: one static bool read per
`RandomChance01` call. `RandomChance01` is in `AutShadowChaLists.cs` (the autonomy worker runs it); a worker call is
never taken, and AutShadow accepts our own swaps (`OwnSwap`).

[inferred, from his PR's reading of the method] EA's roll is the first `RandomChance01(0.33f)` call in
`AddRandomSocial` and nothing before it (`Lot.GetSims`) makes one. Fact request R7-LUN below. That the tunable is the freak-out chance and not the social chance is [inferred] from its name
and the literal's place.

**Player effect.** Only if the loaded value is not 0.33 (not checked: `lunacy-chance=` in the status line). With the
code default 0.5: on each roll (every 30-180 sim-minutes under the Lunacy buff) with other Sims on the lot, the solo
freak out goes from 33% to 50% and the Lunatic Embrace / Slap on another Sim from 67% to 50%.

## Check

`Ts3Fixes.Fixes.DeadTuningCheck`:

- `consign`: runs the curve step of the three registers now and prints each skill term as
  `level 0/level 5/rising|falling|flat`.
- `status`: `consign-skill-days` / `consign-ea-days` (daily alarms that ran with the skill curve / EA's curve),
  `consign-term`, `study-sets` and `genius-sets` (AcademicPerformance multipliers the fix changed), `lunacy-rolls`,
  then the loaded values `lunacy-chance`, `study-bonus` (three), `genius`, `class-list`, and `errors`, `hooks=n/6`,
  `switches`.

Repro `deadtuning-check` (Baseline-BP): `consign` must print three `rising` with the switches on; with
`consignskillcurvehh` off the hook now leaves the curve as it is (before, it wrote EA's frequency curve back every day,
which undid `consignmentskillcurve`, docs/587 EP3 8.2). Then `status` with `errors=0 hooks=6/6`.

Forced repros, queue `tools/harness/queues/force-pr1088-1221.json`: `consignskillcurve-force` (EA's InitializeData, then
EA's OnDailyAlarm; `consignmentskillcurve` off in both arms), `studybuffbonus-force` and `geniusiqboost-force` (an NPC
with the buff, EA's SetMotiveMultiplier on a study interaction), `lunacychance-force` (EA's AddRandomSocial for an NPC).
Counters 21920-21934 (the old statics moved there): `would` / `fixed` (NPC, household) / `errors` per switch;
`DeadTuningCheck result-<switch>` logs each line. Built from code, not yet run in game.

## Not checked

- Nothing ran in game: that the six hooks swap (`RandomChance01` included: a method mint transformed before ts3fixes loads refuses the swap, docs/122 §14.12) (the applied log names a refused swap), and every effect above.
- The shipped tuning XML: the sale arrays, the study bonuses, `kBuffsThatModifyAcademic`, `kChanceFreakOutSocial`.
- `BuffLunacy` keeps its Sim in a field of the buff object (`mActorSim`); if one buff object serves every Sim with
  the buff, the roll acts on the last Sim that got it [inferred, not read]. The hook uses the field as EA does.

## Fact request R7-LUN (2026-12-16, for the rework of section 4)

- Methods: `Sims3.Gameplay.ActorSystems.BuffLunacy.AddRandomSocial()` and `Sims3.Gameplay.Core.RandomUtil.RandomChance01(float)`.
- Questions: (1) in `AddRandomSocial`, is `RandomChance01(0.33f)` the first call to `RandomChance01`, and does nothing
  before it (`Lot.GetSims`, the list copy) call it? (2) does `AddRandomSocial` yield? (3) is `RandomChance01` transformed
  (called) before ts3fixes' `Patch` runs at startup, so that its header swap is refused (docs/122 §14.12)? (4) its IL
  shape: not one of the inlined shapes of docs/293 §2?
- Why: the reworked fix changes that one roll through EA's own `RandomChance01` instead of a copy of `AddRandomSocial`.
  A refused swap (3) leaves EA's roll (the fix does nothing, `hooks=5/6`); a yield (2) would leave the hook armed for
  another task's 0.33 roll until `AddRandomSocial` returns.


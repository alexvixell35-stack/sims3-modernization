# 2193: houseboat Sailor baby chance (houseboatsailor / houseboatsailorhh)

Status: built 2026-12-19 from code (decompiled + ilspycmd), default off, not run in game. Branch `fix/houseboatsailor`.

## Bug [verified, decompiled + ilspycmd]

`Pregnancy.ApplyInitialMutationFactors` (called once from `Pregnancy.Start`) forces the Sailor trait on the baby when the
mother is on a houseboat lot:

`mMom.LotCurrent.IsHouseboatLot() && RandomUtil.RandomChance(TraitTuning.kSailorChanceOfForcedTraitOnHouseboat)`

`RandomUtil.RandomChance(c)` is `GetFloat(0, 100) < c`, a percent roll; `RandomChance01(c)` is the 0-1 roll. The tuning
is a 0-1 probability: its comment says "Range: 0-1.0; Chance of baby to have Sailor Trait if conceived on a houseboat",
the code default is 0.2 and the shipped `GameplayData.package` value is 0.3 (read-only check). So a houseboat baby gets
Sailor 0.3 % of the time instead of 30 %. The other Sailor chances in the same tuning block
(`kSailorChanceOfNotGettingSeasick` in `Seasickness`, `kSailorChanceOfAvertingKrakenAttack` in `KrakenManager`) are rolled
with `RandomChance01`.

The forced trait is used at birth by `Genetics` (`AddForcedTraitToBaby`, when the parents' mood does not let the player
pick); later location triggers (hot tub, shower, tree house, WooHoo spots) still overwrite it, as in EA's game.

Player-visible: babies conceived on a houseboat (Island Paradise) almost never come with the Sailor trait.

## Fix

`HouseboatSailor.cs` swaps `Pregnancy.ApplyInitialMutationFactors` (only when `kHouseboatSailor` or `kHouseboatSailorHh`
is True at load, from `ApplyTuned`). EA's body runs first, unchanged (Magic in the Air, EA's own Sailor roll). When no
trait is forced after it, the mother is human and on a houseboat lot, the hook makes one more 0-1 roll with
`HouseboatSailorCore.ExtraChance(c) = (c - c/100) / (1 - c/100)`, so EA's hit plus the extra hit give exactly `c`, and a
hit calls EA's `SetForcedBabyTrait(TraitNames.Sailor)`. The tuning value is not changed.

Falls back to EA's result: pet pregnancies (Sailor is a human trait; EA's roll stays), a trait already forced, a tuning
value outside (0, 1] (a value above 1 was tuned as a percent, which EA's roll already reads right), or any error.
The forced trait is saved with the pregnancy, so a household (or unknown-scope) mother needs `houseboatsailorhh`; all
other mothers use `houseboatsailor`.

Counters: [11650] Sailor forced by the extra roll, [11651] of them for a household mother, [11652] extra rolls made,
[11653] errors (EA's result kept); block 11650-11699 (`fixes-11650`), `kCounterSlots` 11700.

Check: `node tools/selftest/houseboatsailor/run.ts` (rule over 100 tuning values, wiring, 6 mutants).

## Overlap

No open PR hooks `ApplyInitialMutationFactors` or `SetForcedBabyTrait` (checked #1089, #1111, #1131). NRaas, simler90 and
zoezoe: not checked against their code (behaviour only); a mod that ships its own `Sims3GameplaySystems.dll` has this
method swapped the same way.

## Leads not built (trait math hunt 2026-12-19)

- `Sim.AbsentMindedEatDelegate` and the eating tunings (`kAbsentMindedTraitSimChanceToIdleWhileEating` 0.5,
  `...EatingIdleFrequencyStart/End` 5-20, tuned in the shipped XML) are never used: Absent-Minded Sims pause to think while
  cooking and cleaning, never while eating. Not built: EA left no call site, so where the alarm starts is a guess.
- Candidates of the same scale shape outside traits (code defaults only, XML and intent not checked): `OccultGenie` banish picks `allCommunityLots[RandomUtil.GetInt(Count)]`
  (inclusive upper bound, can index past the end); `Sim` horse-feed `kThoughtBalloonChance` 50 in `RandomChance01` (always);
  `FootMassageChair.kChanceOfSleepDeluxeMassage` 50 in `RandomChance01` (always); `DivingBoard.kNegativeReactionChance` 0.6
  and `PerformanceCareer.kRareSuccessChance` 0.01 in `RandomChance` (a hundredth); `FVShoppingRegister` autonomous buy
  `GetInt(Count) - 1` with `> 0` never buys the first item.

# 2091. Baby and toddler cake birthdays carried by a human (`cakecarrier`)

**Corrected 2026-12-25: the claim is wrong.** `Lot.GetSims()` returns the people on the lot only; the game keeps animals in a list of their own (`mAnimals`, filled next to `mSims` when a Sim comes on the lot). So `HaveBirthdayFor` never chooses an animal, and `cakecarrier` never has anything to do. Read in EA's code; the forced repro is removed.

2026-12-18. Built from code, not yet run in game. Switch `cakecarrier` (tuning `kCakeCarrier`), default off.
Counters 9973-9976 (registry `fixes-9970`). Code: `mods/ts3fixes/src/CakeCarrier.cs`, rule `CakeCarrierCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **EA's pick** [verified]: `Cake+HaveBirthdayFor.Run` handles a baby or toddler birthday differently from an older Sim's.
  It loops over every Sim on the cake's lot with `SimDescription.TeenOrAbove`. It takes the one with the highest liking
  toward the child, creating the relationship if there is none. It then pushes `Cake.PickBabyOrToddlerForBirthday`
  (carry the child to the cake and blow out the candles) on that Sim.
- **Pets qualify** [verified]: `TeenOrAbove` tests age flags only (Teen, YoungAdult, Adult, Elder). Adult and elder dogs,
  cats and horses have the Adult or Elder flag, so a pet on the lot can be picked.
- **What players see** [verified code path, frequency inferred]:
  - `PickBabyOrToddlerForBirthday`'s Test always passes. A pet cannot pick up the child, so the interaction ends without
    the age-up.
  - The "celebrating birthday" notice was already shown.
  - Nothing retries, and trying again picks the same pet.
  - This happens when a household pet likes the child more than every human on the lot does.

## 2. The fix

- A replacement of `Cake+HaveBirthdayFor.Run`, used only when EA's pick would be a Sim that cannot carry (not a human of
  teen age or above).
- The same choice is then made among the human teen-or-above Sims on the lot: highest liking, EA's relationship lookup,
  first one on a tie. The Sim who clicked is the last resort.
- That Sim gets EA's `PickBabyOrToddlerForBirthday` with the cake, as in EA's body. The child gets EA's "Birthday" topic,
  and EA's "celebrating" notice is shown.
- In every other case EA's body runs unchanged: an older birthday Sim, EA already picking a human, or no human carrier on
  the lot.
- Every household (EA bug fix).
- Rule and self-check: `CakeCarrierCore`, `tools/selftest/cakecarrier`.
- Counters: [9973] carriers replaced, [9974] would replace (switch off), [9975] no human carrier (EA's body ran),
  [9976] errors.
- Overlap: tiny-ui-fix changes only the picker (`HaveBirthdayFor+Definition.PopulatePieMenuPicker`), not `Run`.

## 3. Test

1. Repro `cakecarrier-check` (any world) arms the switch and reads the hook and counters back.
2. Live case:
   1. Use a household with a toddler, one adult and an adult dog, and raise the dog's liking toward the toddler above
      the adult's.
   2. Put a birthday cake on a counter and choose Have Birthday For on the toddler.
   3. Must, switch off: the dog walks to the cake and the toddler does not age (`would` +1).
   4. Must, switch on: the adult carries the toddler and the toddler ages up (`replaced` +1).

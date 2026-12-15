# 2066: dog digging picks rocks, gems and metals without skill interpolation

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). In game: forced probe PASS (ball-1214l18, 2026-12-15).

Switches (default on): `dogdigweight` + `dogdigweighthh` (EA bug, so household dogs too). Code: `mods/ts3fixes/src/PetFix1215.cs`, rule in `PetFix1215Core.cs`,
self-check `tools/selftest/petfix1215`, status op `PetFix1215Check`. No counters, nothing saved. Checked against the mod first: `DogHuntingSkill` is not patched anywhere
(`EpBatch4Logic.cs` only reads a skill).

1. **dogdigweight** [verified]. `DogHuntingSkill.GetHuntable()` (570) and `GetHuntable(CollectedRgmType)` (594) build each rock/gem/metal entry as
   `new WeightedHuntingData(key, SkillLevel, MinSkillLevel, MaxSkillLevel, huntingData.MaxWeight, huntingData.MaxWeight, bonus)`; the constructor interpolates the weight over the skill level
   between its min and max weight arguments, so the weight is constant (the data row's MaxHuntWeight) at every skill level. The fragment sibling (`GetFragmentData`, 429) passes
   `MinWeight, MaxWeight`. `HuntingObjectData.MinWeight` (the data table's MinHuntWeight) is the field, `RGMHuntableData` inherits it.
   Hook: the weights are local to each method and consumed by the weighted pick inside it, and the 7-argument constructor is shared, so a post-hook cannot reach them. The two public methods are
   replaced with EA's body line for line and the one argument changed; the private helpers (`ShouldGiveSucceedObject`, `GetFragmentData`, `GiveOppBasedWeightBonus`,
   `MakeHuntableFromData`, `MakeFailureObject`) are not swapped and are called through reflection. Switch off: EA's argument. On an exception the hook falls back to EA's original body.
   Effect: an entry's weight rises from MinHuntWeight at its MinHuntSkillLevel to MaxHuntWeight at its MaxHuntSkillLevel instead of sitting at MaxHuntWeight; entries with equal min and max are unchanged.

# 2199: omni plant seed rewards never get Quality.Any (`omniseedquality`)

2026-12-19. Static: decompiled game code (ilspycmd) and the shipped tuning XML (a read-only dump of
`Game/Bin/Gameplay/GameplayData.package`). Built, not run in game.

Marks: **[verified]** = code read end to end and the shipped value read; **[inferred]** = follows from the code, not
checked in game.

Switches (both default off): `omniseedquality`, `omniseedqualityhh`. Code: `mods/ts3fixes/src/OmniSeedQuality.cs`, rule in
`OmniSeedQualityCore.cs`, self-check `tools/selftest/omniseedquality`. Counters 11750-11752 (block 11750-11799,
`fixes-11750`). Nothing new is saved; the seed the fix makes is an ordinary seed of a real quality.

## Bug [verified]

- `RewardsManager.GiveRewards`, case `RewardType.OmniPlantSeeds`: when the reward says `RandomQuality` (parsed as
  `mGuid == ulong.MaxValue`), EA picks `Enum.GetValues(typeof(Quality)).GetValue(RandomUtil.GetInt(values.Length - 1))`.
- `Quality` has 12 values: `Any = -1` and `Horrifying = 1` .. `Perfect = 11`. `RandomUtil.GetInt(max)` is
  `GetInt(0, max)`, which includes `max`, so every index 0-11 comes up and one of them is `Any`: 1 in 12 per seed.
- `PlantableNonIngredient.Create` passes the quality to the seed's `PlantableComponent`, whose constructor sets
  `QualityLevel = Plant.GetQualityLevelMedian(quality)` = `kQualityLevels[(int)quality - 1]` = `kQualityLevels[-2]`:
  IndexOutOfRangeException inside the seed's `OnCreation` (Omni Plant seeds do not hard-code their quality; only
  `DeathFlower` overrides `IsQualityHardCoded`).
- Shipped data: the Gardening skill opportunity `GardeningSkill_SpecialPlants3` rewards `OmniPlantSeeds,RandomQuality,3`.
  Three seeds: about 23% of completions hit at least one `Any` pick.

## EA's intent [verified]

- The `RandomPlantable` case of the same method picks a random quality with `RandomUtil.GetInt(1, 11)` (or `(4, 11)`).
- `Sim.GetRandomQuality` (the gardening skill boost) is `RandomUtil.GetInt(1, 11)`.
- `ShowStage` walks `Enum.GetValues(typeof(Quality))` and skips `Any` by hand.

## Seen in play [inferred]

Finishing the omni seed gardening opportunity sometimes gives fewer seeds than promised, a script error, or a seed that
cannot be planted (the exception ends the seed's creation before its plantable component is set up).

## Fix

- Swapped only when `omniseedquality` is on at load (`ApplyTuned`).
- `RewardsManager.GiveRewards` (the 9-argument overload every other overload calls) records its Sim for the call
  (saved and restored around the call, so a nested call keeps the outer Sim).
- `PlantableNonIngredient.Create(data, quality, isSeed, disclosure, version)` called inside it with `Quality.Any` gets
  `RandomUtil.GetInt(1, 11)`, EA's own random quality rule. A real quality, or a call outside `GiveRewards`, is EA's path.
- Scope: the seeds go into the reward Sim's inventory (saved data), and opportunity rewards go to household Sims, so
  household and selected Sims need `omniseedqualityhh` too. With the base switch only, such seeds are counted in 11751.
- Counters: [11750] Any seeds given a real quality, [11751] left to EA (hh switch off or Sim out of scope), [11752] errors.

## Overlap

None found on upstream main, the open PRs or the fork's branches. Not taken from any third-party mod.

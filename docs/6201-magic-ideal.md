# 6201. Filling a witch's needs no longer empties her magic (magicideal, 2026-12-22)

Status: built from code, NOT RUN in game. Source and check: `mods/ts3fixes/src/MagicIdeal.cs`. Switch `magicideal` (`kMagicIdeal`),
default ON (EA bug fix). Counters 51020 would, 51021 fixed, 51022 errors; 51023-51039 spare. Applies to all Sims (docs/1024).

## Cause [verified, decompiled and shipped XML]

`Motive.GetIdealMotiveValue` is the value every "fill the needs" path uses. It returns `Tuning.Max`, except 0 for `Temperature` and
`Tuning.Min` for `Juiced` and `UniversityStudy`, because those two run the other way. `MagicFatigue` does too: -100 is full magic, and
99 to 100 adds Depleted Magic. EA left it out, so its "ideal" is empty magic.

All of these go through the method: `SetMax`, `ForceSetMax`, `MaxEverything`, `DisableMotive`, `FreezeDecay(setToIdeal: true)`,
`FreezeDecayEverythingExcept`. For a witch that means:

- **Make Needs Static:** `CheckMotiveCheat` forces the ideal value on every update for household Sims. She stays at Depleted Magic and
  every spell fails while the cheat is on.
- **Frozen solid** (`BuffFrozenSolid.FreezeSim`) and **Heart of Gold** (`BuffHeartOfGold.OnAddition`): she comes out with no magic.
- **`BuffManager.ForceRemoveBuff`** on Low On Magic: it fills the motive behind the moodlet, so it empties the magic instead.
- **Trips** (`GameStates`, `TravelUtil`), the Industrial Oven and Stasis Chamber (store), `Passport`, and about 30 service and role
  situations for NPC witches.

At 99 to 100 the motive has no decay, so only the timeout of Depleted Magic (6 hours) brings the magic back.

## Fix

`GetIdealMotiveValue` returns `Tuning.Min` for `MagicFatigue`, as it does for `Juiced`. One place, so every caller is right. No
tuning value changes. With Make Needs Static a household witch now stays at full magic, as her other needs stay full.

## Every other motive

All 536 rows of the shipped Motives XML were read by script. A motive is suspect when its desire curve is lower at the top than
somewhere below, or when a moodlet applies at 60 or more.

| Motive | Top of the range | Ideal value |
|---|---|---|
| `Temperature` | sweating; the good part is the middle | 0, EA's exception |
| `Juiced` | Super Juiced | `Min`, EA's exception |
| `UniversityStudy` | Study Fatigue | `Min`, EA's exception |
| `MagicFatigue` | Depleted Magic | `Max`: **the bug** |
| `Energy`, `Hygiene`, `Fun`, `BatteryPower`, `CatScratch`, `Decoration` | good moodlets | `Max`, right |
| `AcademicPerformance` | Dean's List | `Max`, right; EA's static needs list exempts it |
| `ServobotAfraidOfHumans` | Humans Are Gone | `Max`, right |

All other motives rise to the top and have no moodlet at 60 or more, so `Max` is right for them.

`BuffBathedInSunlight` and the `Value++` loops add to every motive without this method. The Sunlight Charm half is `sunlightmagic`,
built separately.

## Repro

`magicideal-force`, queue `force-magicideal-1222`, agent step `magicideal_force`.

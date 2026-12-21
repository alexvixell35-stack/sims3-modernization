# 2366: occult mask read by equality: backpack and vampire cold floor (`occultmask`, `occultmaskhh`)

2026-12-21. Decompiled code (ilspycmd), built from code, not yet run in game. Default off. Source
`mods/ts3fixes/src/OccultMask.cs`, rules in `OccultMaskCore.cs`, check `tools/selftest/occultmask` (16 checks, 9/9
mutants).

## Bug

`OccultTypes` is a flags enum and `OccultManager` keeps a list of occult types, so a Sim can hold two (an imaginary
friend made real keeps `ImaginaryFriend` when it is later turned, for example). These sites compare the whole mask with
a single type:

- `Backpack.IsAllowedToUseBackpack` and `Backpack+UseBackpack+Definition.Test` `switch` on `CurrentOccultTypes`. The
  occults that may not wear a backpack (mummy, Frankenstein, vampire, unicorn, genie, ghost, fairy) are case labels, so
  `Vampire | ImaginaryFriend` falls to the default and is allowed. `OccultManager` calls `IsAllowedToUseBackpack` right
  after it adds an occult type, to take the backpack off; for a second type it never does.
- `Motive.UpdateMotiveWithDecay` (temperature, Seasons) caps both ends for an occult outside
  `SimTemperature.kOccultsThatCanHaveSimTemperature`, else gives a vampire the cold floor
  (`kOccultTemperatureRangeCaps[0]`) only when the mask `== Vampire`. `Vampire | Witch` (both in the set) or a vampire
  that is also a real imaginary friend gets no floor.

## Fix

- Backpack: after EA says yes (EA's child, ghost, pet, bot and werewolf/zombie buff checks still run first), a mask of
  two or more types that holds a no-backpack type says no; the Test shows EA's own "OccultCantWearBackpack" tooltip.
- Temperature: after EA's clamp, a value under the floor is raised to EA's floor for a mask with `Vampire` plus another
  type, when EA's own two caps did not apply and neither the cold-immune trait nor the Polar Bear Club buff (which EA lets
  override the floor) is present. Only the temperature motive takes the extra test.

A single occult type, or none, runs EA's code unchanged on every path. `occultmask` covers Sims outside the active
household; `occultmaskhh` covers household Sims (backpack state and motives are saved). Swapped only when either switch
is True at load. Counters: [12780] backpack refused, [12781] vampire floors applied, [12782] errors.

## Checked and not built

`Jetpack.IsAllowedToUseJetpack` tests `CurrentOccultTypes == Unicorn`, but returns false for pets first, and a unicorn
is a horse, so the equality is never reached with a second type. `OccultManager` inheritance by parent occult and the
`TraitListener` wow buffs are by design (docs/leads 12-21).

**Default ON (2026-12-21).** `occultmask`, `occultmaskhh` now default to ON (`kOccultMask`, `kOccultMaskHh` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.

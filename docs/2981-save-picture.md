# 2981: A save keeps the unchanged picture of the household

2026-12-28. Code: `mods/ts3fixes/src/HouseholdPicKeep.cs`. Switch `householdpickeep`, on by default. Test: `householdpickeep_force`, repro
`householdpickeep-force`.

## 1. Cause

**[decompiled, measured]** Every save calls `ThumbnailManager.GenerateHouseholdThumbnail` for the played household (`OptionsModel`). The
script builds the model of each Sim, one after another, and the save waits for the picture: 3.6 s of every save in a natural run on
Icopolis (December 2026).

The game knows when that picture is out of date: `Household.InvalidateThumbnail` throws it away when a member comes, goes, ages or changes
shape. The save does not ask and takes it again.

## 2. Fix

A save keeps the picture when all of this is true:

- this session took it, for this household, and the game has not thrown it away since;
- every Sim of the household still looks the same: outfit, age, partner, ghost, vampire, genie, alien and other occult state;
- the picture is still in the game's store.

The first save of a session takes it as before. So does every other caller: Create a Sim, the bin, moving, travelling.

## 3. Test

In game (2026-12-28, Bridgeport, simler90's core loaded). The test asks for the picture as a save does. It saves no game:

| Picture of a household with 3 Sims | Switch off | Switch on |
|---|---|---|
| first save | 1797 ms (the models are read from disk) | 262 ms |
| next save, nobody changed | 278 ms (BROKEN) | 0 ms (FIXED) |
| control: next save after the game threw the picture away | 240 ms | 252 ms |

The two arms ran one after another in one session, so the first line of the second arm already had the models in memory. A real save comes
minutes later, when part of them is gone again, and a bigger household takes longer.

Not forced: a Sim who changes the everyday outfit between two saves. The comparison above covers it, and the game throws the picture away
after Create a Sim.

## 4. Saves

The save holds the same picture as before.

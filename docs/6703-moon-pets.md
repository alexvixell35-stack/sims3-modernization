# 6703. Pets that are skittish about the full moon (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MoonPets.cs`, checks in `MoonPetsChecks.cs`.
A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are
[verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `skittishdoganim` | `kSkittishDogAnim` | on | 56060 / 56061 / 56062 |
| `skittishmoononly` | `kSkittishMoonOnly` | on | 56063 / 56064 / 56065 |

56066-56079 are spare.

## skittishdoganim

`Sim.BeSkittishAboutFullMoon.Run` picks the clip by age. For cats a kitten gets `cc_` and a grown cat `ac_`. For dogs the names are
swapped: a puppy gets `ad_trait_skittish_x`, a grown dog `cd_trait_skittish_x`. All 25 or so fixed `ac_ / ad_ / cc_ / cd_` clips in EA's
code were listed; no other one is swapped.

Little dogs share the dog branch. The game's animation data has five clips of this name: `ac`, `cc`, `ad`, `cd` and `al`
[verified, resource index: the five clip hashes]. EA plays `al_` clips on grown little dogs elsewhere (`PlayGenericRequestAttentionAnimations`),
and `cd_` on puppies of both sizes. The fix follows that.

## skittishmoononly

The interaction is called "Skittish about Full Moon" in EA's string table, but its `Test` asks only for Pets and Supernatural. Its tuning
advertises to every cat and dog, more to Skittish ones, so pets cower in broad daylight, and the entry is in their menu all day.

Fix: the Test also asks for `SimClock.IsNightTime() && SimClock.IsFullMoon()`, the pair EA uses for full-moon kisses, wishes and ghosts.

What changes in play: Skittish pets do this much less often, and the player can choose it only on full-moon nights.

**Known mod with the same idea:** simler90's core mod also changes this Test to ask for night and full moon. This fix was found from EA's
own name and pattern, and no code was copied. With that mod installed the switch has nothing left to do, and the repro's off arm shows
NOBUG.

## Repros

`<switch>-force`, agent steps `<switch>_force` in `ForceMoonPetsHandlers.cs`. The clip that plays cannot be read back, so
`skittishdoganim` goes by the counters. Look at the dog once in a run.

`skittishmoononly-force` is not in the forced queue. The test install has simler90's core, whose Test already asks for night and full
moon, so the off arm cannot show BROKEN there (r36-big01: NOBUG, refused in daytime). EA's Test was read in code, not forced in game.
The repro stays for a later load without that core.

# 2122: a telescope star's mass is rolled from the mass tuning (starmass)

Status (2026-12-19): static + decompiled, built, not run in game. Switches `starmass` and `starmasshh`, both default off.
Code: `mods/ts3fixes/src/StarMass.cs`, rule `StarMassCore.cs`, self-check `tools/selftest/starmass`.

## Bug

`Telescope.CreateStar(Sim)` (Search the Galaxy finds a new star) rolls three weighted picks from the finder's Logic level:
colour (5 entries, `kStarColorWeights` / `kStarColorDifficulties`), type (6) and mass (6, `kStarMassWeights` /
`kStarMassDifficulties`). EA fills the mass chances into their own array and then rolls the mass with
`RandomUtil.GetWeightedIndex(array)`, the colour array [verified, ilspycmd Sims3GameplayObjects]:

- the mass tuning is never used; the mass follows the colour chances;
- the colour array has five entries, so the sixth mass, `Ginormus`, never comes up. It holds the highest `kStarMassValues`
  entry, so the most valuable stars are never found, and no star journal entry ever reads Ginormus.

Colour and type use their own arrays, as the mass was evidently meant to.

## Fix

A hook on `Telescope.CreateStar` runs EA's method, then rolls the mass again with EA's own `GetWeightedIndex` over the mass
chances EA's formula gives (weight / max(|difficulty - Logic level|, 1)). Colour, type, name and value come from EA's code:
the star's value is computed lazily (`TelescopeDiscovery.Value`), after `CreateStar` returns, so the payout and the journal
use the new mass. Missing or mismatched tuning arrays keep EA's mass.

The star goes into the finder's Logic skill journal (household data). EA creates stars only for selectable Sims
(`RunSearchGalaxyCallback`), so `starmass` alone changes nothing for a played household; `starmasshh` turns it on for
household Sims. Not a tuning change: every value comes from EA's tunables.

## Counters

[10400] masses rolled from the mass chances, [10401] stars left with the colour roll (switch off or Sim out of scope),
[10402] errors. 10403-10449 stay reserved (`fixes-10400`).

## Repro

Logic 10 Sim, Search the Galaxy until a few stars are found (or the `DEBUG_AddStar` interaction). With the switches off no star is
ever Ginormus; with both on Ginormus stars appear and [10400] counts each star. Mod overlap: none known (NRaas ErrorTrap
only dereferences the telescope).

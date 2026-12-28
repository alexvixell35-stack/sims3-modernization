# 12583. A stray pet picks one lot instead of checking the whole town (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StrayOnePick.cs`, check in `StrayOnePickChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `strayonepick` | on | 120711 would / 120712 passes with one pick / 120713 errors / 120714 lots checked / 120715 lots answered without a check / 120716 no lot fits |

## Cause

`StrayPets.StrayPetHelper` runs every Sim hour. When a stray is to visit a random lot, simler90's core (UPDATE242) asks `Other.StrayPetInactiveLotCheck` for every lot in town (EA's own version only leaves out the tutorial lot), collects the lots that pass and takes one at random. Each check builds the list of all lots again, and that list asks every lot for uncharted island markers: 83 lots x 83 lots in Bridgeport. In four natural runs of 22 minutes this check was on the stack in 38 freeze samples, in 5 freezes; 28 of the 38 were in the island question.

## Fix

At the first lot of a pass all lots are tried in a random order until one passes. The helper then hears yes for that lot only, so its list has one lot. Every lot that passes has the same chance as before. The home lot of the played family is left out, as the helper does. If no lot passes, the list is empty, as before.

A pass ends with the tick, with another task or when the first lot is asked again. Without simler90's core nothing is installed. `islandonce` (docs/12581) makes the island question cheap as well; this change also works without it.

## Test

`strayonepick-force`: simler90's own check for every lot, then 30 passes the way the helper walks them: one lot each, always one that fits, different ones over the passes; the time of both. No pet is sent anywhere.

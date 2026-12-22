# 11500. venueintensity asks which GetIntensity is installed (2026-12-22)

Status: built from code, NOT RUN in game. Switch `venueintensity` (`kVenueIntensity`), default ON as before. Source
`mods/ts3fixes/src/VenueIntensity.cs`, rule `LotGameplayCore.BodyReads` (selftest `lotgameplay`). First part of the story: docs/661 §3.2.

## Cause

- [verified, decompiled] EA's `MetaAutonomyTuning.GetIntensity` reads `Intensity_Downtown` in every world except Bridgeport, and
  `Intensity` only there. `venueintensity` swaps the two fields around the call.
- [verified, `docs/data/mod-method-diff.csv` and the decompiled body] simler90's core mod corrects the same line. Our swap never
  asked which body is installed, so with that mod it brought EA's bug back.
- [verified, shipped `Venues` XML] 25 kinds of venue have two different values. Outside Bridgeport restaurants and bistros pulled 450
  instead of 300, bars 60 instead of 40-50, the werewolf bar 75 instead of 150, the future bar 75 instead of 250.
- The live check could not see it: it called right whatever came out of a swapped call, and printed FIXED for the wrong value.

## Fix

- At its first call after the load the installed body is asked once: a tuning object of our own with 1 in `Intensity` and 2 in
  `Intensity_Downtown`, no venue, no traits. The answer says which column the code reads.
- Only a body that reads the wrong column gets the swap. A body that reads the right one, or neither, is left alone.
- The object is ours and never in the game's lists. It is recognised by identity, so no flag is set that another call could see.
- The answer belongs to the code, not to the world. It stays valid after travel.
- One line a session in ts3native.log: `venueintensity: the installed GetIntensity reads ...`.

## Check

`VenueIntensityCheck run` compares each pull with the value of this world's column: the installed body with that column in both
fields. That does not depend on which one the body reads. BROKEN, FIXED, or RIGHT ALREADY (the installed body is right without us).

| Install | switch off | switch on |
|---|---|---|
| without the core mod | BROKEN | FIXED |
| with the core mod | RIGHT ALREADY | RIGHT ALREADY |

Before this change the last cell was the wrong value.

## Siblings

A hook that corrects the result of an installed body can correct twice. All `Patch(typeof(...), ...)` targets on main were compared
with the core mod's changed methods in `mod-method-diff.csv`: 50 hooks share a target. The ones that change a value (relationship after a make-up
kiss, pet reject bonus, party outcome and guest outcome, career XP input, uncle tests, tips loop) were read on our side: none of them
makes a relative correction like this one. The mod's side was read only for `GetIntensity`, the make-up kiss and career XP. So
`GetIntensity` is the only double found on main. On open branches `vhomebedtime` (#1543)
is the second one; docs/11501 replaces it. Hooks whose target type is computed at run time were not in this pass.

## Counters

| Slot | Meaning |
|---|---|
| 102000 | the installed body reads the wrong column (corrected) |
| 102001 | the installed body reads the right column (nothing to do) |
| 102002 | neither (left alone) |

102003-102009 are spare. 4236 (types logged), 4237 (swapped), 4239 (errors) as before.

## Repro

`venueintensity-check`, queue `force-venueintensity-1222`: one job with the core mod, one without. The second job needs the core mod's
package taken out of `Mods/Packages` by hand.

# 2019. Untagged venues stay clouded on a second load (`cloudedsavevenue`)

2026-12-13, branch `feature/clouded-save-venue-1213`, from preview `31018a672`. Clouding item 3 ("venues without a tag on a
second load"). Managed + native.

## The gap

An untagged venue is a commercial lot with sub type `kCommercialUndefined`. EA gives it a meaning (park, gym, library, ...) by
counting its objects at world load. A clouded lot has no objects then, so docs/370 §43.4 pins it ("untagged venue type (counted
from objects at world load)").

docs/370 §60 B3 lifts that on the world-file mark: `CbCountedVenueType` runs EA's count rule on the loaded lot and, when it
gives EA's own answer, stores the type in the lot's row (`CL_VTYPE`, bits 24-31). While the lot is out, `CbVenueTypeHook`
answers from the stored type; at page-in `CbVenueRecount` compares it with EA's count on the real objects.

The save-source mark (`CloudedSaveLoad.cs`, the list for the next load of a save) had no B3 [verified, code]:
- it called `Decide(f, vacantOn)` with `UntaggedVenue = kYes`, so every untagged venue was refused;
- native `DeferStage` accepted only op 1 / 4, had no venue field, `ClDeferRowFlags` wrote only vacant + keep bits, and the
  list load masked the flags to `CL_VACANT`.

So on the second load these lots always loaded whole. Measured 2026-12-13, Bridgeport save reload: 4 lots refused (Plumbob
Pictures Backlot, Wilkins Fabulous Books and Bath, Steve's Business Complex and Restaurant, Mike's Cornerstore). The same rule
appears in the University and China sweeps (6 each).

Which of them this can cloud (found in game 2026-12-13, cmx-1213c) [measured]: on Bridgeport none. All four untagged
venues are also rabbit-hole lots (born mark: `keepkind ... kind=rabbit hole`; Steve's also a role giver). At the save mark
`SvVenueType` typed them (`venue-type mark ... equal=yes`), then `Decide` refused them as `pinned object`: a rabbit hole
is never out whole (docs/370 §201, native `ClStaysIn`), and a save keeps no keep row (native `ClDeferKeepWhy`: why 14
loads the lot whole; no keep gate on a save load) [verified, read]. Those lots need the live partial re-cloud of docs/1003
(`RabbitHoleCloud`, default off), not this. A plain untagged venue is the target: Sunnyside Strand on Sims University
(no pin, born-clouded as `marked-venue sub=kCommercialUndefined`).

## The fix

Managed (`CloudedSaveVenue.cs`, `CloudedSaveLoad.cs`):
- `SvVenueType` runs the same `CbCountedVenueType` on the save mark. A typed lot gets `UntaggedVenue = kNo` before `Decide`.
- The type goes to native in `DeferStage` op bits 8-15.
- If native refuses the typed row (an older ts3native answers -3), the lot is not listed and loads whole, as before.
- Mark line: `venue-typed=N` and, if any, `venue-refused-native=N`.

Native (`clouded.cpp`):
- `ClIcDeferStage`: kind = op & 0xFF (1 or 4), venue = op bits 8-15 -> `CL_VTYPE`.
- `ClDeferRowFlags` keeps `CL_VTYPE` in the written defer row.
- The defer list load keeps `CL_VACANT | CL_VTYPE`.

No save format change: the defer list is our own file, and its flags column already exists. An older ts3native reading a
new list drops the type bits; the lot then counts as an untyped deferred lot, as with the old mark.

Switch `cloudedsavevenue` (`kCloudedSaveVenue`, ON, needs `kCloudedVenues`).

## Check

Repro `cloudedsavevenue-su` (the check): the same steps on Sims University (vacate step soft). Expected `typed>=1
refused-native=0 pagein-mismatch=0`; a soft step also wants `pagein-equal>=1` (`saveload-pageone` pages one deferred lot,
not always the venue). Repro `cloudedsavevenue-check` (Bridgeport) cannot pass: it has no plain untagged venue (above).

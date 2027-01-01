# 12588. A removed Sim's outfits are checked in one walk through the town (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2229a). Source `mods/ts3fixes/src/OutfitOnce.cs`, check in `OutfitOnceChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `outfitonce` | on | 120737 would / 120738 outfits answered / 120739 walks through the town / 120740 worn by another / 120741 errors |

## Cause

`SimDescription.Dispose` clears the outfits of the Sim. For each outfit `SafeUncacheOutfit` asks whether anyone in town wears the same: it starts a walk over every household and every grave (a world search) and compares every outfit of everyone. The answer is nearly always no, so every walk goes to the end. The pet pools remove a pet at each refresh (`PetPoolManager.RefreshPool`), so this happens during play. In six natural runs of 22 minutes this walk was most of the freezes in outfit code (about 1.2 s in the last two runs).

## Fix

`ClearOutfits(bool)`, `ClearOutfitsExcept` and `ClearMaternityOutfits` note the outfits of the Sim first. The first question walks the town once and marks which of them somebody else wears. The Sim's own lists are the only ones that change in between, so they are looked at again at each question. Outside these three functions (growing up or getting younger ask for one outfit) EA's walk stays. The functions do not pause, so nobody else can change clothes in between.

Each outfit of the town is looked up in a Dictionary by its instance id, and the full key is compared afterwards; one bit per id turns most of them away before that. The first version compared it with every outfit of the removed Sim one after the other, which grew with the size of the wardrobe (1 Jan 2027, proven in game, run solo-2229w). Listing the town's Sims is the other part of a walk and stays as it was.

## Test

`outfitonce-force`: for 25 Sims each outfit is taken out of its list for the moment of the question and put back: EA's rule against ours, the time of both. Then a pet made for the check loses its outfits through EA's own function.

Its step `speed` looks for every outfit of the town among three sets of outfits (those of a Sim with about six, those of the Sim with the most, sixty of everybody), by the first version's list and by the Dictionary: same marks, time of both. The new way must not be slower for any one of the three. A fourth set, not timed, holds keys with the same instance id and another group, which must never be found.

## Result (solo-2229a, Bridgeport)

| | off | on |
|---|---|---|
| Sims in town / Sims checked / outfits asked | 201 / 25 / 155 | 201 / 25 / 155 |
| answers that differ from EA's rule | 0 | 0 |
| milliseconds a Sim, EA's rule / one walk (check's own timing) | 27.0 / 4.3 | 30.3 / 4.8 |
| a real pet with 2 outfits cleared by EA's own function | 7.5 ms, 0 walks of ours | 3.4 ms, 1 walk |
| outfits left | 0 | 0 |

No outfit was worn by another Sim, so the case "keep it, somebody else wears it" did not come up. Errors 0.

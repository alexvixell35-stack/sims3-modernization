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

## Test

`outfitonce-force`: for 25 Sims each outfit is taken out of its list for the moment of the question and put back: EA's rule against ours, the time of both. Then a pet made for the check loses its outfits through EA's own function.

## Result (solo-2229a, Bridgeport)

| | off | on |
|---|---|---|
| Sims in town / Sims checked / outfits asked | 201 / 25 / 155 | 201 / 25 / 155 |
| answers that differ from EA's rule | 0 | 0 |
| milliseconds a Sim, EA's rule / one walk (check's own timing) | 27.0 / 4.3 | 30.3 / 4.8 |
| a real pet with 2 outfits cleared by EA's own function | 7.5 ms, 0 walks of ours | 3.4 ms, 1 walk |
| outfits left | 0 | 0 |

No outfit was worn by another Sim, so the case "keep it, somebody else wears it" did not come up. Errors 0.

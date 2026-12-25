# 12510: two losses when a Sim or a pet is changed from play

Status 2026-12-25: decompiled and read, built, NOT RUN. Code: `mods/ts3fixes/src/CasPlay.cs`. Each has its own switch, both ON. No tuning is changed.

| Switch | EA | Now |
|---|---|---|
| `casagekeep` | After an accepted stylist, tattoo or plastic surgery the Sim stands at a random 0-40 % of the life stage. | The birthday stays where it was. |
| `petgearkeep` | A new collar or tack throws away what the pet has learned, the list of its trained traits and its breed name. | The pet keeps them. |

## How it happens

Changing a Sim from play edits a copy (`CASLogic.SetSimDescription`). On accept, `CASLogic.SaveSimToWorld` calls `SimDescription.Set` on the real Sim with that copy. Cancel does not.

- **casagekeep**: the copy's constructor takes over the progress, then calls `Init`. The copy has no age yet, so `Init` sees "age changed" and writes `GetStaggeredSimAge` over it. `Set` brings that number to the real Sim. EA saves and restores the number at mirror, dresser, vanity, clothing pedestal, fairy house, collar and tack, but not in `Styling.DisplayCAS`, `TattooChair.DisplayCAS` and `Hospital.PlasticSurgery.OnDisplayCAS`.
- **petgearkeep**: `Set` makes a new `PetManager` and copies only a horse's hair colours and three part keys into it. Lost are the praise and scold record, breed name, friend for life, favourite sleeping place, taming points of a wild horse and the hairball count. The copied `TraitManager` leaves out `mTrainedTraits`.

## The fix

One hook on `SimDescription.Set`. It acts only when Create-a-Sim's own fields say that this Sim is being changed from play with this copy.

- The progress goes back if the life stage is the same as before. If the player changed the age ("Edit in CAS"), or used "clear identity", all is as in the unmodded game.
- The old `PetManager` goes back, with the new horse colours and part keys taken over first. Same species only. Trained traits that the pet no longer has are left out.

Other callers: `CASLogic.ReplaceSim` (a Sim put into a household in Create-a-Sim) also calls `Set` and is not touched. New Sims, the constructor and `Init` are not touched. "Edit in CAS" and the Bot station go through the same accept, so there too the birthday stays if the age is not changed.

## Beside simler90's core

His core restores the progress himself in the three methods above, and the breed name at the collar (`docs/data/mod-method-diff.csv`). He then writes the same value that is already there. He does not change `Set`. Praise record, trained traits, taming points and the breed name at the tack are lost with his core too.

## Checked and not built

`agecolours` (clothes replaced at a birthday lose the old colours): `SimBuilderTask.UpdateSimOutfitsOnAgeUp` reads the colours of every outfit but does not use them for ordinary ones. The intent is not clear: Create-a-Sim's own age change and simler90's version of the method also leave them out. The colours are read from uncoloured clothes too, so every new outfit would get the colours of the child's default clothes.

## Saves

Both keep values that are there already, in EA's own types and fields. Birthdays that were moved and training that was lost before this fix can't be brought back.

Counters (found while off / done / errors): 120391-120393 `casagekeep`, 120394-120396 `petgearkeep`.

## Test

Queue `casplay-1225`: `casplay-age`, `casplay-gear`. SIMULATED: a Sim, a dog and a horse are made for the call, EA's own step is called on them, and they are gone again. One command per arm, with controls in each. Create-a-Sim itself is not opened. No save test needed.

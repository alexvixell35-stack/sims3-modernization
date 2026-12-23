# 12216. Things that get lost without a word (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TripLoss.cs`, checks in `TripLossChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**What the travel copy holds.** EA's `SimDescription.ExportContent` and `ImportContent` have no entry for the two preference counters, `WasAdopted`, `WasCasCreated` or the list of trained traits, and `SimDescription.MergeTravelInformation` copies all of them from the imported Sim. The trait list is lost a second time there: EA's copy constructor of `TraitManager` leaves it out.

**Values that are gone already** cannot be restored: the save keeps no second copy of them.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `genderprefkeep` | on | 113900 / 113901 / 113902 | a trip or a move no longer wipes whom a Sim is attracted to, nor the marks adopted, born in game and trained |
| `selfregnohall` | on | 113903 / 113904 / 113905 | registering as self-employed by phone, computer or newspaper works in a town without a city hall |
| `dischold` | on | 113906 / 113907 / 113908 | the discs in a sold or deleted disc holder go to the family inventory |

113909-113929 are spare.

## genderprefkeep

- Cause: EA's export of a Sim leaves out the built-up gender preference and the marks adopted, born in game and (for pet traits) trained. The travel copy starts without them, and on the way home the game writes the copy's empty values over the Sim at home.
- When: Any holiday, university term or trip to the future with a Sim who has a built-up preference. Afterwards he counts as undecided and may flirt on his own with the gender he had turned from. The same export is used for the library and for a move to another town.
- Fix: the export of a Sim carries these values under keys of our own, and the import reads them. The travel copy so sets out with the home value, and what comes back is the home value plus what the trip added. EA changes the preference in fixed steps only (+2 for one gender, -1 for the other). If the value that comes back cannot come from the home value by such steps, the trip began without this fix: it holds the trip alone and is added to the home value. "Adopted" and "born in game" stay once set. The trained marks of both sides are joined, for the traits the Sim still has. A Sim saved to the library or moved to another town keeps the values too, if the fix is on at both ends.

## selfregnohall

- Cause: the phone, the computer and the newspaper all end with a walk to the city hall. When the town has none, nothing follows and no message is shown.
- When: In a town without a city hall a Sim calls, browses or reads to register as self-employed, puts the thing away and still has no job. The city hall is the only place that gives these jobs, so none of them can be had there.
- Fix: after EA's own end of the call, the browsing or the reading, and only when EA's own lookup finds no city hall, the last step of EA's visit to the city hall runs at once: the offer with its text, and after "yes" the job. With a city hall nothing changes. On a trip nothing changes either, because a job taken there does not come home. It is the same form as `nocityhallreward` (docs/12140) for the profession rewards.

## dischold

- Cause: the holder destroys everything in it whenever it goes. EA's bookshelf, display cases and terrarium hand their contents to the family inventory when they are deleted at home.
- When: The player sells or deletes a disc holder that still has discs in it. They are gone, and the price does not include them.
- Fix: when a holder on a lot the active household owns (its home, or a property it owns in full) is deleted in buy mode, or when the active Sim sells one, also from the pocket in live mode, its contents first go to the family inventory with EA's own `Inventory.MoveObjectsTo`. EA's method then runs on an empty holder. Everywhere else, and for other households, it destroys the contents as before.

## Overlap

- simler90's core mod writes the two preference counters and "adopted" into the export itself. When its body is installed, this fix leaves these three alone and keeps only "born in game" and the trained marks. It changes none of the other methods swapped here.
- `midlifetripmerge` / `lasttriptime` (docs/2052) and `tripimportguard` also swap `SimDescription.MergeTravelInformation`; the hooks stack, and none of them touches these fields. `tripmergefields` (docs/2751) covers skills and celebrity journals, not the Sim itself.
- NRaas Traveler merges a Sim with a method of its own. Whether that keeps these values was not checked.
- `nocityhallreward` in `fix/smalltowns1222` handles the same towns; no method in common.
- `containergiveback` (docs/2185) swaps `InventoryComponent.Dispose` for the containers without code of their own. The disc holder destroys its contents earlier, in its own `Dispose`, so that swap never sees them. The rule for the lot is the same, and both can be on together.

## Looked at and left alone

- `HasBFF`, `Protected` and the minutes slept in a sarcophagus are lost in the same merge. Nothing a player can see depends on them.
- Newspaper: when the paper cannot be put away, EA still sends the Sim to the city hall. Without a city hall nothing happens in that case, as before.
- A city hall inside a combined building was not checked.
- Discs in a holder that is destroyed with a household or a lot, outside buy mode, are not saved.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

First run in game (2026-12-23): `dischold-force` kept only the disc of the sold holder. That was the test: `Destroy` ends only after the call, and by then the test had switched buy mode off again. The mode now stays on until the holder is gone. `selfregnohall-force` found nobody without a job and with a phone; it now sets a job aside and gives a phone, and undoes both. Neither has a result with the switch on yet.

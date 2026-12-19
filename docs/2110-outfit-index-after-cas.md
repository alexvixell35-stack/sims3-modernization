# 2110. Outfit index after Plan Outfit: EA's re-read misses index == count (`outfitidxsync`)

2026-12-19. Static (decompiled UI and gameplay assemblies, Roslyn walker plus hand checks), built, offline selftest, NOT RUN in game.
Switches `outfitidxsync` / `outfitidxsynchh`, both off by default. Counters 10200-10204 (block 10200-10249).

## 1. The bug [verified in code]

Five interactions open CAS from an object and, after CAS returns, re-read the Sim's outfit info from the game object
when the stored index is out of range:

| Site | CAS mode |
| --- | --- |
| `Dresser.CreateAnOutfit.Run` ("Plan Outfit") | dresser |
| `FairyHouse` plan outfit `Run` | dresser |
| `ClothingPedestal` try on / buy `Run` | dresser |
| `Saddle` edit tack `Run` (the horse) | tack |
| `Sim.CustomizeCollarAndCoats.Run` (the pet) | collar |

All five use `if (Actor.CurrentOutfitIndex > simDescription.GetOutfitCount(Actor.CurrentOutfitCategory)) Actor.UpdateOutfitInfo();`.
EA's own accessor `SimDescriptionCore.GetOutfit(category, index)` returns null for `Count <= index`, so an index is valid only
below the count. The test misses index == count, which is exactly what is left when the player deletes the outfit the Sim
wears and it was the last of its category (2 Everyday outfits, wearing the second, delete it: index 1, count 1).

## 2. Effect [inferred from the code paths]

Until the Sim's next outfit change, `GetOutfit(CurrentOutfitCategory, CurrentOutfitIndex)` is null:
`Sim.SwitchToOutfitWithoutSpin(category, index)` returns false, `BuffTransformation.GenerateAndApplyTransformOutfit` gets no
current outfit and builds no transformation outfit, the pie-menu head thumbnail takes its fallback. The visible outfit info
(`Sim.mVisibleOutfitInfo`) is Sim data that is saved.

## 3. Fix

`OutfitIdxSync.cs` / `OutfitIdxSyncCore.cs`. All five sites call `HudModel.NotifySimChanged(sim.ObjectId)` right after EA's
test, so one hook there runs EA's own re-read (`Sim.UpdateOutfitInfo`) when the index is not below the count and no outfit
swap is pending. Other `NotifySimChanged` callers get the same in-range test, which only ever re-reads the truth from the game
object; `UpdateOutfitInfo` keeps the old info when the object's outfit is not one of the Sim's (EA's fallback), so the fix can
only correct the index, never invent one. One-line equivalent at each site: `>` becomes `>=`.

- `outfitidxsync`: Sims outside the household (pets and horses of NPC owners have no route to these interactions; kept for
  symmetry and the counters).
- `outfitidxsynchh`: household, selected and unknown-scope Sims (saved Sim data, docs/1024). This is the one that matters in
  play.
- The hook is installed only when one of the two is on at load (`ApplyTuned`).

Counters: 10200 re-read changed the info (non-household), 10201 changed (household), 10202 household Sim left to EA
(`outfitidxsynchh` off), 10203 re-read with no change, 10204 errors.

Selftest: `node tools/selftest/outfitidxsync/run.ts` (decision table, install gate, and a boundary sweep that fails the
`>` mutant). Forced repro: exempt in `fix-repro-check` (no agent step drives a Plan Outfit CAS session that deletes an outfit
yet). Manual repro: household Sim with two Everyday outfits wears the second; Plan Outfit at a dresser, delete it, accept;
counter 10201 goes up and `CurrentOutfitIndex` reads 0, not 1.

## 4. Overlap

None copied. NRaas Dresser has its own outfit check task that calls `UpdateOutfitInfo` in a different place (its own design);
NRaas MasterController keeps EA's `>` test in its CAS path. Related, not overlapping: `caspropagateoutfits` (docs/658 §6.1)
fixes the CAS-side `mCurrentOutfitIndex` after an age or gender drop; `cascategoryreset` (docs/2079).

## 5. Other leads from the same pass (not built)

- `GameplayMovingModel.GetHouseholdFunds`, source side, whole target household moves in with packed furniture: target
  furniture worth is subtracted while the target lot value is added only for apartments (`GameEntryMovingModel` adds the lot
  value in the same case). Needs a trace of the live-mode commit before it counts as a bug.
- `GameplayMovingModel.PackFurniture` ignores `SharedFamilyInventory.Inventory.TryToAdd`'s result: a refused clone stays as an
  unplaced object.
- Move-money per-person fraction uses the receiver's household size on the gain side (both moving models); unreachable with
  EA's household caps (`kMovePerPersonPrecentage` 0.1 needs more than 10 members).
- `CASClickOnSim` blend, glasses and earrings cycling take `% Count` with no zero test (DivideByZeroException on an empty list).

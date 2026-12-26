# 12379. A family over generations: memories of the revived, surnames at a wedding, graves after a move (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FamilyKeep.cs`. The swaps always go in; the switches are read at each call. No tuning value changes and no number of our own. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `revivedmemories` | on | 118891 / 118892 / 118893 | a Sim brought back to life keeps his memories |
| `marrysurname` | on | 118894 / 118895 / 118896 | at a wedding, children who live with neither of the two keep their surname |
| `purgeurnhome` | on | 118897 / 118898 / 118899 | graves brought along from another town protect their place in the family tree |

118900-118920 are spare.

**Saves.** Nothing is deleted by these fixes and no value of our own is saved. What stays in a save is what EA writes itself: the empty time of death every living Sim has, a surname as it was before, family links that were not cut. With the mod removed EA's code reads them as before, so there is no hold line and no save test.

## revivedmemories

- Cause: the nightly clean-up stamps the time of death at the first midnight after a death. Only a playable ghost loses the stamp. A Sim who is alive again keeps it, and once the days of grace are over (14 in the shipped tuning, counted from the death) `Purge()` empties his memory book every midnight.
- When: dead over at least one midnight, then back to life without having been a playable ghost over a midnight: ambrosia, the genie's wish, the wand.
- Fix: before EA's step the stamp of a Sim who isn't dead is set to EA's empty value. The same at the moment a living Sim dies (`SetDeathStyle`), so one who is revived and dies again between two midnights gets his full days of grace. The dead are left to EA's rule.
- Not healed: memories that are gone already.

## marrysurname

- Cause: `OnMarried` gives every child (teen or younger, in the world) of the one who takes the name the new surname, wherever the child lives.
- Fix: a child who lives in neither household of the couple gets the old name back, right after EA's loop and before the moving dialog. Children in one of the two households are renamed as EA does. A child in no household is left to EA.
- "Lives elsewhere" also covers a child with grandparents or alone, not only with the other parent.
- Not changed: children at boarding school (no body in the world) are not renamed by EA, although they belong to the household. Children renamed by an earlier wedding keep that name.

## purgeurnhome

- Cause: every midnight the family tree is cut behind three links from a living Sim and one link from a grave. A grave counts only when the dead's home world is this town. A move sets the home world of the living only, and the grave takes the old one along. From the fourth generation back the ancestors vanish on the first midnight, although their stones are there.
- Fix: in EA's walk, entries within a grave's own reach (EA's tuning value, one link) are taken off the list of those to be cut, for graves in this town whose dead came from another. They are not added to EA's starting points: a new starting point could reach a tree EA would not have looked at, and cut there. So less is cut, never more.
- With simler90's core mod the walk (`Genealogy.Expand`) leaves out everybody whose home world is another town. The grave and the ancestors behind it are then never reached and stay linked to each other, but the grave's child, if he is dead or far enough away, is still cut out, and the grave loses its living family [verified, decompiled; seen in the run of 12-24 with the switch off]. The fix keeps that child as well; the repro judges by the walk it finds.
- Every such grave counts, also one on the graveyard or of a tourist who died here. On a trip nothing changes.
- Growth: at most the dead with a stone here and their direct relatives.
- Not healed: links that are cut already.

### Do the links survive the move? (the open question)

- Yes for graves in a Sim's pocket. `PlaceFromExportBin` creates the inventories, then `UpdateImportedUrnstones` puts each of these dead (and those on the new lot) into the map of old and new ids, then `PostImport` links by that map. A link holds when both ends came along, as a member or as a grave.
- "Pack furniture" does not take graves: they have no buy category and `PackForMovingOverride` is false for them [the category flags are inferred, not read from the object files]. They stay in the old town unless somebody carries them.
- **No for graves in the family inventory: a separate fault.** `UpdateImportedUrnstones` looks into the pockets of the household and on the lot, never into `SharedFamilyInventory`. Such a dead is not in the map: `MapOldIdsToNewGenealogies` drops him from his children, and his own import data is never committed, so he has no relatives at all. His id isn't made unique either.
- **No for a merge into a household (`MergeHouseholdFromExportBin`)**: `PostImport` runs before `CreateSimInventories`, so no grave is there yet. The open pull request with `libmergeurns` (docs/2756) repairs the ids there and leaves the links out on purpose.
- Neither is built here. For the family inventory the fix would be small: after EA's `UpdateImportedUrnstones` the same two EA steps (`MakeUniqueId`, `AddOldIdToDescription`) for the graves in the family inventory.

## Not built: purgewhiletravel

The open pull request #1909 (`treeabroad`, docs/12217) has this fault already, and more narrowly: on a trip EA's clean-up still runs, but relatives who live in another world are not cut. Skipping the clean-up for a whole university stay is not needed. Both hook `Genealogy.Expand`; either order works, because each only looks at an entry that is still on the list.

## Overlap

- `CloudedIdentityUrn.cs` hooks `Genealogy.PurgeDistantGenealogyRelations` too and adds starting points; the swaps are stacked and each works without the other.
- `libmergeurns`, `movewedding` (#2052, export and import of a household) hook other methods. #1771 hooks `OnMarried` too: when it refuses a wedding, nothing was renamed and nothing is put back.

## Repros

Queue `familykeep-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Test Sims are made and taken away in one call.

- `revivedmemories-force`: EA's nightly step on three Sims with a time of death of 60 days ago: alive, alive and then dead again, still dead. Control: the one still dead loses his memory in both arms. Not shown: a real revival, the memory book on the screen, a real midnight.
- `marrysurname-force`: EA's own wedding step for a test couple. Controls: the child at home and the partner are renamed in both arms. Not shown: the wedding itself, the moving dialog.
- `purgeurnhome-force`: EA's nightly clean-up of the whole town with a test line of eight generations and one grave. Controls: two links behind the grave the line is cut in both arms, the near ones stay. The line also prints the home world and every link in both directions before and after. Not shown: a real move, and that the grave comes out of a pocket. The clean-up is EA's own and touches the town as any midnight does, so the save is not kept.

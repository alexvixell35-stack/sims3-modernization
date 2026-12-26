# 12485: moving and Edit Town without losses

Status 2026-12-25: decompiled, built. The forced tests of `moveownedlot`, `evictbulldozecheck`, `cancelplacetype` and `canceldormmove` showed the fault with the switch off and the repair with it on (run r48-new01). `moveboardpockets` and `moveroommate` showed the fault in a real move with the switches off (run r51-move01), after the arrival and after a save and a load; their half with the switches on, and `movegravewarn`, HAVE NO RESULT YET; `movesavename` (2026-12-26) has not run at all, its fault was seen in r51-move01. Code: `mods/ts3fixes/src/MoveSafe.cs`. Seven EA bugs and one missing question (`movegravewarn`), each with its own switch, default ON.

| Switch | EA | Now |
|---|---|---|
| `moveboardpockets` | `HouseholdContents.CreateInventories` stores the pockets of Sims with a body. A pupil at boarding school has none: his things are in `BoardingSchoolInfo`, which no export writes. After a move to another town he is at home, no longer enrolled, with empty pockets. | `GameStates.MoveToNewWorld` first brings the pupils home with EA's `RemoveAllSimsFromBoardingSchool`, as EA does for an eviction in town. |
| `moveroommate` | NPC roommates are members of the household (`RoommateManager.AddRoommate`), and the export writes every member. The import gives every Sim a new id, so EA's roommate list does not know them in the new town. The export does write `IsNeverSelectable`: they stay members whom the player cannot select, and they can no longer be dismissed as roommates. EA's move in town asks first and lets them go. | EA's question (`MovingDismissConfirmation`) comes after "do you really want to move"; "No" starts no move. EA's `KickRoommate` lets them go in `MoveToNewWorld`, before the export. |
| `moveownedlot` | Edit Town's Move tool lets the player pick a lot a household owns. The end of the move bulldozes the old lot, and `RealEstateManager.OnLotBulldozed` sells the property. The Build tool refuses such a lot, and the Move tool leaves such lots out as targets. | The pick is refused with the Build tool's message. |
| `evictbulldozecheck` | `EvictConfirmTask` asks `CanModifyHousehold` (Reaper or child-abuse social worker on the lot, a dying Sim, no teen or older). `EvictAndBulldozeTask` does not. | It asks first. EA's check shows its own message. |
| `cancelplacetype` | `CancelPlaceLotContents` puts the type of the lot back and then bulldozes it. The bulldoze sets every community lot to No Visitors. | Type and subtype are set again after EA's method. |
| `canceldormmove` | `BeginMoveRotateLotContents` makes the target a dormitory, fraternity or sorority house; `CancelMoveRotateLotContents` never puts the type back, and its bulldoze sets community lots to No Visitors. | The type from before the move is set again after the cancel, or when EA gives up at the start. This covers every cancelled move to another lot, not only dormitories. |
| `movesavename` | After a move to another town the player must name a save ("Please Save Your Game"). `LiveModeState.SaveWhenModalExits` sets the name but calls `SaveGame` without `forceUseSaveName`, and `SaveGameSynchronous` then takes the name of the loaded save: the old town's save is overwritten, whatever was typed. | Another name than the loaded save's is saved with `forceUseSaveName`, as Save As does. |

## moveboardpockets: when it runs

- EA calls `MoveToNewWorld` only after `FinalBoardingCall` has let everybody through, and nothing after it can call the move off. A move cancelled in a dialog, by the queue or by `FinalBoardingCall` never reaches our step.
- The player's save before the move is made earlier, when the dialog closes. The old town on disk keeps the pupil at school.
- The pupils are in the export with or without the fix: EA stores all members of the household. Nobody is added, so the household limit is not touched.
- `RemoveCommon` makes the body at once and gives the things back in the same call. The export runs in a later task.
- With `inventoryrefused` (docs/8702, #1742) things the pupil has outgrown go to the family inventory, which is exported too. Without it EA destroys them, as on every return from school.

## moveroommate: when it runs

- The question sits at the end of `MovingWorldUtil.VerifyWorldMove`, which the phone, the computer and the offer after installing a world all ask before anything has changed.
- The dismissal shares the hook of `moveboardpockets`. If the move is called off between the two, the roommates stay.
- As in EA's move in town, a family in an apartment is neither asked nor changed.
- Our loop uses EA's `KickRoommate` and not `KickExistingRoommates`, which never ends when the list holds a Sim who no longer exists.
- That the roommates arrive as members was read in the export and import code, not seen in a game.

## movesavename

- Save As (`PuckCommon.OnSaveAs`) and the save before the move (`SaveGameForWorldMove`) pass `forceUseSaveName`; the save after the move does not.
- If the typed name is another existing save, EA asks and deletes that file first, and then writes over the loaded save too: two saves gone, one written. With the fix only the save the player agreed to replace is replaced.
- The same name as the loaded save (case ignored) goes through EA's method: it asks, and overwrites on purpose.
- A town that was started new and never saved has no loaded save; EA uses the typed name then, and so do we.
- Only this save is changed. `Passport.SaveWhenModalExits` has the same lines (a save after a Sim was sent away by the online passport) and is left alone.

## moveownedlot

The test is the one EA uses for the move targets: a property of any household on this lot. `IsLotOwned` (Build tool) asks only the played household. A move of an owned lot with a sale is no longer possible; sell the property first.

## movegravewarn: graves on the home lot

"Pack" of a move asks `Lot.CanObjBePackedOrSold`, which decides by the catalogue flags. `movegravewarn-check` made the grave models in the game (run r48-new01): not packed. So the graves stay in the old town, and the dead Sims with them, and EA says nothing.

Now the game asks before the move starts, at the end of `MovingWorldUtil.VerifyWorldMove` and before the question about roommates. "No" starts no move. It asks only if a grave with a Sim in it stands on the home lot; the grave of a ghost the player plays does not count. The text is ours, in English in every language. A move in town is not asked about: the graves stay in the same town.

A grave in a Sim's inventory comes along (read in EA's code, not seen in a game): `HouseholdContents.CreateInventories` stores the pockets of every Sim with a body, `Urnstone.ExportContent` and `ImportContent` carry the dead Sim, and `BinCommon.UpdateImportedUrnstones` gives him a new id in the new town. EA's own "Pick Up" on the grave puts it there; it needs a Sim who knew the dead one well enough, and no ghost out of the grave.

Not covered: graves inside a mausoleum on the home lot.

## Save

No type or field of ours is stored. For the last two switches the lot gets the type it had. For `moveboardpockets` the family is stored by EA's export as for Sims at home. The real move and a save there have a test, `movesafe-worldmove`: with the switches off it showed the faults; with them on the pupil's pocket was still empty after the arrival (cause open), so `moveboardpockets` is not proven in a real move. The other two switches have no result with them on yet. Our step counts a pupil as fixed only if the things from his school record are in his pocket before the export.

## Tests

`movesafe-worldmove` (last job of the queue, its own load) really moves the played family of a scratch save from Sunset Valley to Twinbrook, twice from two saves of the same moment, with `moveboardpockets` and `moveroommate` off and on. Before: a pupil at boarding school with a guitar, an NPC roommate, a guitar in the family inventory. It calls `GameStates.MoveToNewWorld` and, in the other town, `PlayFlowModel.PlayBinHousehold`; the phone, the questions and the taxi ride are left out. It reads after the arrival and again after a save and a load there. Control: another town, the whole family and the pupil there, the guitar still in the family inventory.

"Still enrolled False" in the results is right with the switch off and on: the enrolment ends with the move in EA's game too, and our switch does not keep it. The switch saves the things of the pupil.

Why two start saves: after the arrival EA makes the player save (`LiveModeState`, "Please Save Your Game"). In run r51-move01 that save went over the save the game had been loaded from, although another name was entered: `LiveModeState.SaveWhenModalExits` sets the new name, but calls `SaveGame` without `forceUseSaveName`, and `SaveGameSynchronous` then takes the name of the current save. The second load of the start save therefore came up in the other town. This is what `movesavename` repairs; the test hashes the start save's file before the move and compares it after that save, off and on. The harness types a `Repro-*` name there, and the file is deleted at the end.

What the move writes: `Bin.ExportHousehold` makes one package in the player's `Library` folder, and EA deletes it when the family has moved in (`PlayBinHouseholdScreenMaskedFunc`). The step `library_guard` (`tools/harness/library-guard.ts`) writes a manifest with the SHA-256 of every Library file before the move, notes the new package with its hash, deletes only that one if it is left, and fails if any other file changed. If the game dies in the seconds between the export and the note, one package stays; the step reports it and does not delete it.

The other tests of queue `movesafe-1225`: `<switch>-force` for each switch and `movegravewarn-check`, which only reads. All of these are simulated: nobody moves, no lot is moved, placed or bulldozed. `cancelplacetype-force` and `canceldormmove-force` make EA's type changes themselves, because EA's cancel would bulldoze a lot of the town.

`docs/data/mod-method-diff.csv` lists none of the hooked methods for simler90's core mod. It lists `RemoveRoommateInternal` and `PutRoommateInTowniePool`, which `KickRoommate` calls: its versions are used when it is there.

# save-separate-1228 handoff (2026-12-28, stopped near context cap)

Branch bugfix/save-separate-1228 = f52d3f56a + merge of e99e35d4b + decision 1 (docs/12393, design was 4e965c6a7's 12392).
Doc number: registry reservation doc-12393. Not pushed, no gate-check, no selftest-all, no game.

## Native part (savewrite.cpp, not built or tested)
`g_swMustBeNew` / `g_swTaken` / `SwTargetThere` above `SwKeep`; `SwKeep` op 13 id 3 (arm) and 4 (was taken);
check in `SaveInfoHook` right after `SwNoteNhd`. Nothing near the duplicate g_swAside* lines. The other agent has
uncommitted selftest edits in save-join-1228; merge its commits before building native.

## FIX FIRST: native fault, open at eed75771a [V, read]
`clouded-carry.inl:426` (`ClCarryImpl`) passes only ids 1 and 2 to `SwKeep`; op 13 ids 3 (arm) and 4 (was taken) arrive as 0. So the
"name must be new" check never arms, and id 4 can answer "taken" wrongly. No native file changed since fb1b46287, so the fault is as
it was. The managed tests stub this call and cannot see it: every retry result in them assumes the native check works.
Next agent: let ids 3 and 4 through, add the native selftest of Open 2 through `ClCarryImpl` (not `SwKeep` directly), then merge into
save-join-1228 (da3b2c6d2).

## Open
1. Done: managed tests (SepSaveTest.cs `LockedOld`, SaveGuardTest.cs `BackstopCases`). Ten mutants of the new code, each run
   alone: all fail the tests. The markers stand in CloudedSaveGuard.cs and CloudedSeparateSave.cs.
2. NOT DONE, next: native selftest for op 13 id 3 / 4. The native build compiles now (save-join-1228 f8fb24f9e, its handoff).
   Merge that head, add to `TestSaveKeep` (selftest.cpp): id 3 with the target folder there = refused, id 4 = 1, folder unchanged;
   id 3 with no folder = written, id 4 = 0; the arm holds for one write only. Then build and run `--savekeep`.
3. SaveOverlapTest.cs has a stub `SgNotWritten` (says kSgNotSaved); its cases do not exercise the real one.
4. Closed, nothing built: no player path in EA's game reaches a direct `SaveGame` (a call outside SaveHook).
   - `LoadSaveManager.SaveGame` has one caller, `OptionsModel.SaveGameSynchronous` (the method SaveHook replaces), in 1.67 and 1.69
     [V: IL of ScriptCore, GameplaySystems and GameplayObjects; SimIFace method bodies scanned, it only forwards; UI and StoreObjects do
     not name both the class and the method].
   - `SaveGameSynchronous` is called only by `OptionsModel.SaveGame` and `SaveGameTask` [V, both editions]. The player's ways in all go
     through `OptionsModel.SaveGame` [V, 1.69]: InWorldState PromptedSave / PromptedQuit / ExitToMainMenu(NoCancelLogout),
     QuitToWindowsAndSave, AutoSave, LiveModeState, Passport and PassportModel SaveWhenModalExits, MovingWorldUtil.SaveGameForWorldMove.
   - NRaas Saver and Traveler use `OptionsModel.SaveGame` too [V, source]. Only another mod calling `LoadSaveManager.SaveGame` itself is
     left: told "not saved", the old save untouched (tested).
   - World change with SaveHook running, closed 2026-12-28 [V, 1.69 IL of GameplaySystems and UI]:
     - Trip and going home: a player cannot save there. `Gameflow.IsSaveDisabled` refuses while `PlayerMadeTravelRequest` or
       `WorldMoveRequested` is set. The trip's own write is `LoadSaveManager.SaveTravel`, called directly, never through SaveHook, and
       none of its callers acts on the result (docs/51, travel save gates): the trip goes on with a locked file.
     - After a town move: reachable. EA clears `WorldMoveRequested` at arrival, but `MovingWorldName` only in `LiveModeState.Startup`.
       In between the player is in the new town's Edit Town, where `EditTownState.get_WillExit` calls `PromptedSave`. That save got only
       the notice. Now the three retry tests count the moving name only while `WorldMoveRequested` is set, so it gets the new name.
       `CloudedSaveManifest.cs` keeps the old test on purpose (another question).
5. `SaveSwKeep` arm can be consumed by another save's info step if one slips between arm and write (not seen possible on the sim thread).
6. Move: brief said "goes ahead unsaved with the notice", design says new name. Built: new name first, unsaved only if that fails.
   A retry whose write fails for another reason (full disk) also clears the move mark, so the move goes on.
   Fixed 2026-12-28 (3529d08b1): the copy fails and then the first write under the new name fails (full disk): the mark is cleared there too.
   Fixed 2026-12-28 (51fa09731): old save copied fine, normal write fails: the move goes on, `MoveFailedNotice` names the earlier save
   and, only if one was made for this save, its copy.
   Why the move does not need the save [V, 1.69 IL]: `MoveToNewWorld` keeps `Household.ActiveHousehold` in `MovingWorldData.mTravelHouse`;
   `MoveToWorld` writes it with `Bin.ExportHousehold` to the export bin (`binExportId`), not from the save. EA offers the same itself
   ("ContinueNoSaving" in `SaveGameForWorldMove` returns the same false). The saved flag only shows the "load old save" button.
   Left over: if the disk is still full at that export, `ExportHousehold` returns null, `binExportId` stays 0 and the player arrives without the
   household (`TriggerMovingArrival` returns early). The household is then only in the earlier save. Not cancelled for it: it is not known
   at the save, and a trial export resets every household Sim. That the native export returns null on a full disk is inferred.
7. Mutants of 2026-12-28 evening: 5 of 6 fail the tests. Survivor: the `SgReplacedDone` test before the retry with the plain moving name
   (only when the "replaced save" notice is told). Older markers were not run again. Compile 1.67 and 1.69, savebarrier, saveguard, directsave: PASS.
8. saveguard now expects "new name, else told" in NotOver and three cases; SgNotWritten also needs CloudedSaveGuardCore.Separate.

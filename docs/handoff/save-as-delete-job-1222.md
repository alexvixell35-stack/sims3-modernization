# Game check job: does EA's delete before Save As remove the old save? (handoff, 2026-12-22)

Status: WRITTEN, NEVER RUN. Repro `saveas-delete-check`, queue `tools/harness/queues/saveas-delete-1222.json`. The section "Settled" at the end replaces "Open before it can be written".
Background: "Save As" in `fold-bindcheck-1222.md`. That file says the old save is gone when `SaveGame` runs. Static reading suggests the opposite (`DeleteSaveFile` gets a name without `.sims3` and adds no extension). This job settles it.

## Read in the code
- The Save As path is `PuckCommon.cs:465`: `OptionsModel.SaveGame(true, true, true)`. `SaveGame(false, true, true)` queues `SaveGameTask`, which calls the same `SaveGameSynchronous`; use this one from an agent step, because the call then does not wait on the dialogs.
- `SaveGameSynchronous` shows `StringInputDialog` with `SaveName` (without `.sims3`) filled in. If a save of that name is listed, it shows `AcceptCancelDialog`; a yes always calls `DeleteSaveFile`. So that dialog answered with yes proves both that the old save was listed and that the EA path ran.
- `save_game name=X` sets `SaveName`, so the first dialog already holds X. No typing is needed.
- With `ModalDialog.EnableModalDialogs` false, `AcceptCancelDialog.Show` returns false and the loop never ends. The dialogs must be on.
- `CloudedIc.Carry(12, 0, 0)` arms the copy for the next save only (1 = armed). `Carry(13, 0, 0)` returns the result. This forces the arm: no lot without scripts and no new switch. It needs clouding live (`CbLive`) and the native save hooks (`saveReady`).
- `SwKeepCopy` looks for `<name>.sims3` in the info step inside `SaveGame`, before the package write and EA's backup. Result 1 = it was there and was copied, 2 = it was not there, -1 = the copy failed, 0 = not reached. Only 1 and -1 write a native log line (`save keep: full copy of the old save made ...`).

## Repro to write (existing agent steps only)
1. Load a small `Baseline-*` test save, `delete_scratch` the throwaway name (`Repro-SaveAsDel`).
2. `save_game name=Repro-SaveAsDel`, wait for `save_in_progress` false, check `save_result` state `ok`.
3. One small change (for example household funds).
4. `reflect_call Ts3Fixes.CloudedIc.Carry [12,0,0]`, must be 1.
5. `reflect_call Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGame [false,true,true]`.
6. `pending_dialogs` until the name dialog is open, `respond_dialog #3` (OK).
7. `pending_dialogs` until the overwrite question is open, answer yes. Never seen = HOLLOW.
8. Wait for the save to end, check that `save_name` is `Repro-SaveAsDel.sims3`.
9. `reflect_call Ts3Fixes.CloudedIc.Carry [13,0,0]`: `^[12]$` passes, anything else is HOLLOW. This is the answer line.
10. `delete_scratch`.

## Open before it can be written
- The autopilot clicks modal dialogs by itself (`AutopilotStep`, every 250 ms). Switch its `dialogs` off for steps 5 to 8, or it can answer first.
- Which button of `AcceptCancelDialog` is yes: 2 or 3 (`AcceptCancelDialog.cs:130-136`).
- Whether `reflect_call` can reach `CloudedIc` was not tried; no repro was seen doing it.
- Whether `delete_scratch` also removes `Repro-SaveAsDel.sims3.keep-*` and `.backup`.
- A separate reading of the old folder between the yes and `SaveGame` needs a small new agent step: a task that lists the saves (`SaveFileListed`) every tick, since EA sleeps one tick there. Without it, the keep result is the only reading.
- Pins: set `cfold1221-steam167` (native 0.36.373, `cfold1221b` for ts3fixes and ts3agent) is the first candidate. Check that it has Carry ops 12 and 13 and that its ini has clouding and the save hooks on.
- Then: queue with pins, read-backs and `regexCases`, dry-run, `test-audit.ts`.

## Settled (static reading, 2026-12-22)
- Yes in `AcceptCancelDialog` is button 2 (`OnButtonClick` sets the result true only for 2) [verified]. OK in `StringInputDialog` is 3, Cancel 4 [verified].
- The autopilot leaves both dialogs alone with `autopilot {enabled:true, speed:"none", dialogs:false}` (`AutopilotStep` checks `dialogs`) [verified].
- `reflect_call Ts3Fixes.CloudedIc.Carry`: public static class and method, three arguments the agent can convert [verified in source, not run]. The repro reads 0 from op 13 before the first save, so clouding that is not live (-1) is HOLLOW at once.
- The overwrite question is recognised by EA's own text (`Ui/Caption/Options:SaveConfirm`, read in the game), compared with the first text of the open dialog. [inferred] that the question is the first text: if the layout has another text first, the step ends HOLLOW, never as a wrong answer.
- `delete_scratch` now also removes `<name>.sims3.keep-<date>-<time>`, for the `Repro-*` name asked for only. It already removed `.backup`. A failed run leaves the test save; the next run removes it first.
- Pin: `cfold1221b-steam167` (commit 6635eb0ae3). Ops 12 and 13 are in `clouded-carry.inl` and `savewrite.cpp` there [verified].
- `save_name` alone does not prove the second save; two `save: end ... result 0` log lines do.
- No folder reading between the yes and `SaveGame` (decided: the keep result is the answer).

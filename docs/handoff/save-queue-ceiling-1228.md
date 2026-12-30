# Handoff: save queue ceiling (bugfix/save-queue-ceiling-1228, from a98043815)

## Done
- Finding 1 (ef9ddef2f): queued saves and the save worker (SbWork) now have the 10 minute hung-owner ceiling (`SbTurn`). Turns in which the gate was stamped (`SbBusy`) do not count. Player is told.
- Finding 3 (23a01dce7): a note file past 1024 characters is rewritten from the shown part; the tail (never shown) is dropped.

## Finding 2: real, NOT fixed
- `SbRun` callers: `SaveGameHook` and `SaveTravelHook`. `SaveTravel` comes from `GameStates.SwitchWorlds` (a one-shot task, saveable) and `EditOtherTownSwitchWorlds`; `SaveGame` from `OptionsModel.SaveGameSynchronous` (also inside EA's `SaveGameTask`, task type not checked). So our frames, delegates and `SaveRun` can sleep on a saveable stack while another save writes.
- The hook itself is our frame, so moving only the wait does not clear the stack. Needs a design (hand the wait to our own plain Task, or block the other writer). No source check written.

## Merge with bugfix/save-join-1228 (d7d9526dc)
- The join does not change `SbWait`, `SbHung`, `SbWork`'s wait or `SbNoteUnmark`, so it does not solve 1 or 3. It edits nearby lines in CloudedSaveBarrier.cs; merge not tried.

## Limits
- Late guard: `SbLate()` is checked right before `write()`, and EA's SaveGame native is synchronous (docs, native table), so a dropped owner cannot start a write later. A write already inside EA's native blocks the sim thread, so no waiter runs beside it [inferred].
- An owner sitting in EA's Save As dialog for over 10 minutes behind a queued save is dropped too.
- A late task that is itself queued behind a newer hung save still waits (it never drops a claim).
- No row for a hung owner under the worker loop (only the removal mutant).

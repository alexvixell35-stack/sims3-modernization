# Handoff: save queue frames (bugfix/save-queue-frames-1228, from 3b1359b27)

Answers "Finding 2" of save-queue-ceiling-1228.md: **not real for EA or NRaas callers. No code, no build.**

## Callers
Game script IL, `il-steam167` and `il-ea169` (the UI assembly only in the ea169 dump).
- [verified] `SaveTravel`: `GameStates.SwitchWorlds` (3 `newobj` sites) and `EditOtherTownSwitchWorlds` (1) are only started as `Sims3.Gameplay.OneShotFunctionTask`, which extends `SimIFace.Task`: not saved. The earlier handoff read it as saveable; that is wrong.
- [verified] `SaveGame`: only `OptionsModel.SaveGameSynchronous` calls `LoadSaveManager.SaveGame`.
- [verified] `SaveGameTask` is queued as `Sims3.UI.OneShotFunctionWithParams`, a subclass of `Sims3.UI.OneShotFunctionTask`.
- [verified] Synchronous callers started through `ldftn` (`SaveWhenModalExits`, `ExitToMainMenu*`, `TriggerSaveAndTravel` from Computer and Phone) are all `OneShotFunctionTask` or `OneShotFunctionWithParams`. `AutoSave` is an `ITask`.
- [inferred] State machine callers (`PromptedSave` / `PromptedQuit`, `LiveModeState.Startup`) and UI event handlers (`PuckCommon`, `OptionsMenu`) do not run inside a `OneShotFunction`.
- [verified] Ours: `SbWrite` comes from `SbWork` (plain `LoopTask`) and its `SbRetry`; `MoveRedo` comes from `MoveHook`, which replaces `TriggerTravelToOtherWorld` (callers above).
- NRaas: recorded in waiting-hooks.txt "SAVE ROOTS" (`FunctionTask`), not re-checked here.

No saveable caller is known, so it does not matter whether two saves can overlap. They can reach the queue (our owed save beside a player save), which is what `SbQueue` is for [inferred, no run].

Not covered: a third-party mod saving synchronously from a `OneShotFunction`, an alarm or an interaction. No mod was checked beyond the NRaas record. If one is ever seen, moving only the wait is not enough (the hook is our frame).

## Design
None. The audit entry already existed (tools/selftest/waitinglocals/waiting-hooks.txt, "SAVE ROOTS"); three comment lines added for the queued wait. Nothing for a fresh agent to build, and no test that could fail without a fix.

## v0.3.7 (tag)
- (a) Endless wait of a queued save: no. There is no save barrier or queue (`CloudedSaveBarrier.cs` does not exist); the drain loop in `CbSaveFlush` is capped by `kSaveDrainFrames` [verified].
- (b) This fault: no, there is no queued save. Its hooks can sleep in that drain on the same task stacks as above.

## Checks
Comment and doc change only: no suite, compile or selftest run.

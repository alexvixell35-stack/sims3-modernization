# Save stack G5 (2026-12-20), branch feature/save-stack-g5-1220 (from merge/v036rc5b-1220 cc6ed53de3, merged feature/save-stack-g4-1220 3e2ec00503)
Question: is the frame of StuckWatchdog.Simulate / CheckIdle (`this`, `Still` structs, `mStill`) ever written by the save? Answer: no. No code fix needed; the check now says why.

## Merge
Conflicts: save-stack-check-1220.md and savestacka/run.ts (stray `=======` lines already committed in g4; kept g4 text, one `vi` line), waiting-hooks.txt (kept both sides; g4's two closure allow lines for BPgHook/RhLiveLocHook were duplicates of lines 21-60 and are removed). known-offenders.txt merged clean (removals stay removed).

## Evidence (decompiled scripts, read here) [verified]
1. Start: `StartWatchdog` = `Simulator.AddObject(new StuckWatchdog())` (RouteFixes.cs), called from the OnWorldLoadFinished handler (Instantiator.cs). `StuckWatchdog : Task` (plain `Sims3.SimIFace.Task`, not IScriptLogic).
2. `ScriptCore.Simulator.AddObject(object, ...)`: IScriptLogic gets a `ScriptProxy`; anything else is an `ITask` passed straight to `Simulator_AddObjectImpl` (no proxy).
3. A task state is written only for ids in `TaskStateCollection.mTasks` (Write loops over it). `AddTaskState` has two callers: `LoadSaveManager.SaveObjectStack` and `TestTaskSave` (test entry, no caller).
4. `SaveObjectStack(id)`: `Simulator.GetProxy(id)` = `Simulator_GetTaskImpl(id) as IScriptProxy`; the only IScriptProxy implementer is `ScriptProxy`. A plain Task gives null, `SaveObjectStack` returns -1, no state added. Its callers: `ScriptObjectGroup.PreSave` (only `ISaveScriptObjectStack` members of a lot group; only `OneShotFunction` implements it) and the native object walk (per lot object).
5. Load: a plain Task is not restored (no state); we start a fresh StuckWatchdog at world load (item 1), so no duplicate and no reset.
Result: frames of StuckWatchdog (and CheckIdle, SpvRun, the A1 wait, UfHold callers inside it) are never written; nothing can fail. G4's SaveHold change there is harmless, kept.

## Other tasks of ours ON in v0.3.6 that sleep
All `Simulator.AddObject(new ... Task)` in mods/ts3fixes/src are plain tasks (LoopTask (PlayTrace.cs), StuckWatchdog, FarHubTask, FsTask, CbTask, LhTask, SsTask, KitStatsTask, AdTask, AdThrowTask, IpFrameTask and the ~60 `new LoopTask(...)` callers): same rule, not saved [verified for the mechanism; list of classes by grep, not each one read]. The only IScriptLogic of ours is `ErrLoopTestLogic` (ErrorTrapLoop.cs, test only, runs on its own ScriptProxy; not in a lot group, not ISaveScriptObjectStack: save not reached) [inferred: native per-object walk covers lot objects only]. No `new OneShotFunction` in ts3fixes. So the watchdog fault is closed by reading; no shared fix needed.
Residual [inferred]: if the native per-object walk (docs/353) called SaveObjectStack for a ScriptProxy outside a lot group. Not seen; would only touch ErrLoopTestLogic (test).

## Change
tools/selftest/waitinglocals/run.ts: new check "class of ours the game can SAVE": fails when any ts3fixes source except ErrorTrapLoop.cs declares IScriptLogic / ISaveScriptObjectStack / ScriptObject or calls `new OneShotFunction(`; message states the reason. `// mutant:` line in the file (killed by hand: planted `class ZzMut : IScriptLogic {}` -> FAIL). No product code changed, no build registered, no new switch.

## Tests (run directly; build-fixes.ts OK first)
refs-resolve-check 0/0/0/0; waitinglocals ok (2086 methods, 0 stale after removing the duplicate allows); hookbodies PASS; savehold OK; savestacka PASS; savestackb PASS; savestacke OK (MUT1-3 killed); savestackglue PASS 494; savestackmap PASS; movefix 44/44; fireclip 36/36; reachassist 123/123; unseenfb ok; unseen PASS; unseenskip 26/26. Not run: selftest-all, gate-check, game, mutants beyond the one above.

## Open
- The check does not see the watchdog frame (not in the Orig-caller closure); it is covered by the new source rule, not by frame analysis.
- known-offenders.txt backlog (115) unchanged: other groups.
- No pre-mortem/gate row done (lane stops at proof; merger runs the gate). PLAN.md not edited.

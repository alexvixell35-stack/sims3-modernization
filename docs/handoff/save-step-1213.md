# Handoff: save_game step reports a save that was never written (branch bugfix/save-step-1213)

Done here: the ts3fixes missing-key fixes (commit of this file). Not compiled into packages yet. Not done: the harness part below, nothing of it is written.

## Design (read from the code, not built)
- EA `OptionsModel.SaveGameSynchronous` returns false without saving when a modal window is open; it looks twice (before and after one tick). `SaveGame(false, ...)` always returns true, so `ControlHandlers.SaveGame` never sees the refusal. A refusal by our save guard shows EA's error dialog inside the call: `save_in_progress` stays true until the dialog is closed.
- Agent: queue an own `OneShotFunctionTask`, not `RunAsync` (its `HwAgent` span would count the save's hitches as harness time). In it: wait until `UIManager.GetModalWindow()` is null (45 s, below the 2 x 30 s guards of the callers), re-check `CanSaveGame`, set `sAgentSavePending` / `sAgentSaveAt`, call `om.SaveGame(true, asNew, false)`, then look the name up in `WorldFileSearch(1u)` (what EA's `SaveFileNameExists` uses). Keep the async_log lines `save <name> started` and `save <name> -> ok | error: <reason>`, written at the end. Keep the state in a new command `save_result`, never as an argument of `save_game`: an older agent package would start a save.
- The game's mscorlib has no directory access, so time and size are checked by the harness on disk: newest mtime in `Saves/<name>.sims3` >= step start - 2 s (`newestMtime` in save-matrix.ts) and size > 0.
- Harness: one helper for repro.ts and profile-world.ts (after the step's log line, so hitch labels keep their time); take the time spent off `waitS`. An older agent without `save_result`: disk check plus `save_in_progress` false.
- These accept any `save X -> ` line or only `save_in_progress` false as saved, also on an error: age-save.ts, new-save.ts, repro-save.ts, quit-cycle.ts. StoveCancelHandlers `save` and ReproHandlers `save_pending` have the same gap in the agent.
- `HarnessHandlers.LoadSave`: `GetSaveFileDetails` does not tell a missing file; refuse a name that `WorldFileSearch(1u)` does not list, with the name in the error.

## Steps that expect a refusal (need `"expectRefused": true`)
- `clouded-save-refused-sv`: the `Repro-SaveLotRef` save with the note "must be refused".
- `atlas-rings-fog-sv`: `Repro-atlas-rings-refused-1126`; the next step closes the dialog, so the helper must end while that dialog is open.
- `clouded-carrysave-e2-bp`: second save of `CloudedCS-e0` (already optional + soft). `clouded-carrysave-e-bp` has the same step, but there the retry write succeeds: leave it without the key.

## Open
- Old results that only saw an unwritten save: not searched.
- `SimResetAlarms.cs` line 178 reads `idx[sim]`: not checked whether the key can be missing.

## State after the second session (2026-12-13, stopped at the context limit)
(Superseded by the third session below.) Written, NOT compiled, not run in game:
- Agent: `save_game` waits up to 45 s for a popup, then saves synchronously; new command `save_result` {name, state, error, popup, age_ms}; `game_state.save_in_progress` is also true while it waits; `load_save` refuses a name `WorldFileSearch(1u)` does not list.
- `tools/harness/save-written.ts`: `startSave` / `saveAndCheck` / `missingSave`, self-check with a fake Saves folder, 12 mutants (not run yet). It is NOT called by any script yet, so no step is checked today.

Next, in this order:
1. The self-check is green. Run `node tools/harness/run-mutants.ts tools/harness/save-written.ts --check "node tools/harness/save-written.ts --self-check"`.
2. repro.ts (step loop) and profile-world.ts (`reproStep`): `startSave` before a `save_game` step, `finish(res, { name: args?.name, expectRefused: s.expectRefused })` after the step's log line. An error is always `bad` / `reproFail` with "FAIL: save not written: ...", also with `until` or `optional` (both hide a failed answer today). Take `spentMs` off `waitS`; for profile-world return it on the answer and use it in `runStep` (repro-loop.ts: `waitS` and `t0`). The check's log line must not contain "save_game" or "saving": worst-hitches.ts would count it as a step.
3. Before every `load_save`: `missingSave(args.file)`, a hard failure (repro.ts, profile-world.ts, cycle.ts; also `sweepDeps` reload steps in repro.ts).
4. age-save.ts, new-save.ts, repro-save.ts, quit-cycle.ts: replace their wait loops with `saveAndCheck`; pass the stall guard as `guard`; keep the "saved <name>" line only on success (queue.ts reads it).
5. repros.json `"expectRefused": true`: clouded-save-refused-sv step 18, atlas-rings-fog-sv step 25, clouded-carrysave-e2-bp step 15.
6. Wiring cases in repro-wiring-selftest.ts (its fake `fetch` must answer save_result and game_state).
7. Compile ts3agent for 1.69 (`TS3_REF_DIR` = game-copy/assemblies-ea169) and 1.67 through capped.ps1; born-double-mailbox-1213 goes first.
Not covered: save-reload.ts, tests-be.ts, story-fuzzer.ts, travel-trip.ts, `wildflower_drain save_pending`.

## State after the third session (2026-12-13)
Steps 1 to 6 are done. The disk check now runs after every `save_game` and before every `load_save` in:
- repro.ts and profile-world.ts (`save not written: <reason>`, also with `until` or `optional`; in repro.ts a `soft` step records it as a soft failure). The time spent comes off `waitS`. A missing save stops the run even on a soft step.
- cycle.ts (before the load from the menu) and the reload steps of `clouded_sweep` in repro.ts (`load_save` only; no entry saves there).
- age-save.ts (no "saved" line, so queue.ts fails the job), new-save.ts (error), quit-cycle.ts (FAIL), repro-save.ts (returns no name and prints the reason; it does not change the run's verdict).
An agent without `save_result` works: then the disk check and `save_in_progress` decide.

Checks: save-written.ts --self-check (12 of 12 mutants killed), repro-wiring-selftest.ts (32 cases; it runs the real repro.ts, age-save.ts, new-save.ts and quit-cycle.ts with a fake agent, and the reproStep of profile-world.ts), repro.ts 18 of 18 mutants killed, 12 more hand mutants in the other callers killed. Its lint fails when another harness script sends `save_game` or `load_save` without the check.
Not tested: the missing-save check in the `clouded_sweep` reload; a live run.

Still open, without the check:
- save-reload.ts, tests-be.ts, story-fuzzer.ts and travel-trip.ts (the lint's `UNCHECKED` list; remove a name there when it is done).
- `wildflower_drain save_pending` in the agent.
- A correctness run in the game of one good save and the three `expectRefused` entries.
- Step 7, the ts3agent compile for EA 1.69 and Steam 1.67: not done, the machine was busy with other builds and checks. Run `TS3_REF_DIR=<main>/game-copy/assemblies-ea169 TS3_BUILD_DIR=<scratch> node tools/harness/build-agent.ts`, then the same with `<main>/game-copy/incoming-steam167/x/assemblies-steam167`.

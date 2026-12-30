# fold-hh-bodiless-fix-1222: rule review findings on bugfix/fold-hh-bodiless2-1222

Status 2026-12-22, third session: findings 1 to 8 and the silent save are built. The branch compiles against the 1.67 script DLLs of `game-copy`; the clearnpc and unloaddesim selftests are green. NOT run in game. No build is registered.

Open:
- Register a build. `game-copy` is not linked in this worktree, so compile with `TS3_REF_DIR=<main checkout>/game-copy/assemblies node tools/setup/build-fixes.ts`. That run prints `refs-resolve-check: skipped`, because the check looks for `game-copy` in the worktree: run it before the build is used.
- The new mutant markers in `UnloadDesimCore.cs` (`HouseholdFix`, `HbCopy`, `HhSkip`) were not run.
- Full selftest and gate-check: not run.
- The pr-preflight warning on push is empty: the script exits non-zero with nothing on stdout, and `tools/githooks/hook.ts` line 127 prints only stdout. Cause not found. Run pr-preflight by hand and read its stderr.

For the game tests: with `nodialogs` a lost NPC is never cleared, because no dialog told the player (finding 1). Jobs that test the clear need modal dialogs on. This includes the queue of `clear-npc-gametest-1222`; not checked there.

What each finding became:
- 2: `sCnOver` and `ClearNpcCore.OverText`: too many lost, nobody removed, load the previous save. The household dialog comes first.
- 4: comment only. Gap: with no active household, a removed Sim that has a household gets the three `SaveMake` tries and then the refusal, with no reset and no household text. `CnScope` includes `PlayerDescRead`, so `kClearLostNpc` cannot clear it.
- 5: `UD.SaveAsk copied`, asked after a failed repair and only when a reset is possible. A throw there refuses the save.
- 6: an NPC leaves `DsHhClaim` before `DsHome`, `UdAway` and `IsDead`, only with the switch on. Pinned by source shape, not by a behaviour test.
- 7: `ClearNpcCore.StayText`; the added sentence appears only with `clearnpc` on.
- 8: `UD.HbCopy` and `UD.HhSkip`.
- Silent save: real by reading. `CnCopy` returns 0 when EA wrote although op 12 answered 2; `savewrite.cpp` names the cause, another mod displacing the save info hook. `SbRunOnce` then shows `ClearNpcCore.WroteText` through `SgNotice`. Not reproduced.

Second review, same day, all by selftest only:
- The number in `OverText` is now the number of the Sims named (`sCnNamed`); it was the number that used up their tries, so it could read 0.
- Over the cap (`ClearNpcCore.Over`, read after `Note`) means more than 3 NPCs with 3 failed real tries in this save. Four or more lost for another reason get `StayText`, which names the previous save as the way out. The save is refused in both cases.
- `DsRefuse` shows the text through `SgNotice` when the dialog was not shown (`EnableModalDialogs` false [verified in the decompiled `SimpleMessageDialog.Show`], or a throw). It does not call `Tell()`, and the notice never says that the next save removes an NPC. The household text keeps "save again: the game then resets", because that reset does not depend on the dialog.

The design below is the text the work was done from.

## Design per finding
1. DONE. Keep the household copy from arming the clear: `bool Told` on `ClearNpcCore.Count`; `Plan` answers `kCopy` while any count has `N < kLimit || !Told`; a method that sets Told on all counts, called in `DsRefuse` after `SimpleMessageDialog.Show` returned with `AskText`. A dialog that throws leaves Told false. Safer than adding AskText to the household dialog: it also covers an NPC that was blocked, so never named, at the save that copied. Existing tests that expect `kClear` must set Told first.
   Test, to write first because it needs no new API: save 1 `Note`, `Plan` with blocked `{ "household", null }` = refuse, `Copied("A", true, 1, 11)`; save 2 `Note`, `Plan` with `{ null }` must not be `kClear`. By reading, d0a5862cfb answers `kClear`; not run.
2. Confirmed. In `CnPlan` set a flag when `lost.Count > CN.kMaxClear` (cleared at the start of `DsBeforeSave`); `DsRefuse` then shows its own text: more Sims than may be removed, nothing saved, nobody removed, quit without saving and load the previous save. The household dialog keeps precedence.
3. Done. The blob in the base is CRLF (5076 of 5080 lines). `core.autocrlf=true` turns the file into LF again when the version in the index has no CR; it was staged with `git -c core.autocrlf=false add`. Check `git diff --numstat 0a42045cb2 -- mods/ts3fixes/src/Fixes.cs` = 1 0 after any later edit. No other file of the branch changed its line endings.
4. Comment is false, confirmed (`UD.SaveScope`, G2). Proposed: correct the comment, not the code. `PlayerDescRead` in `DsHhClaim` would send every removed NPC through `HhbSave` when no household is active, so none gets into `sDsResume` and `DvBeforeSave` finds them already made. Gap to report: with no active household, a removed Sim that has a household gets the three `SaveMake` tries and then a refusal, but no reset and no household text. `CnScope` still never clears it.
5. Confirmed at `HhbSave`, `bool copied = ...`. Pass `copied` to `UD.HouseholdFix` as a delegate and ask it only after the repair failed and a reset exists. Tests must count the calls.
6. Confirmed by reading: `DsScope` can answer NPC while a later read (`DsHome`, `UdAway`, `IsDead`) throws; `HbClaim` then answers -1 = lost. In `DsHhClaim`, with the switch on, return `kHhNone` right after the scope and selected-Sim test when the Sim is not ours, before those reads. An unreadable scope stays household (`DsPlayer`). `SaveMake` then handles the NPC. Switch off: leave the order of the reads as it is.
7. Household case is not a bug: a failed copy leaves `sCnAsk` false and `HbRefuseText` says to quit and load the last save. NPC case is one: the text says only "Play on for a moment and save again". With `clearnpc` on, add that if this keeps happening the player should quit without saving and load the previous save. Switch off: text unchanged.
8. Move two rules into `UnloadDesimCore` so they can be tested by behaviour: the copy flag over the list of `HouseholdFix` outcomes (some wait, none lost), and the no-home skip (`!hb && no home`, then the rest of `DsHhSkip` in the same order). Update the text pins in both `run.ts` files.

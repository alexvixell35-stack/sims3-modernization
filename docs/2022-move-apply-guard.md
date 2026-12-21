# 2022: Move dialog stuck on "Processing" after an exception in the move (`moveapplyguard`)

2026-12-13, built from decompiled code. 2026-12-19: save block added (§7, asked for in the PR #1090 review) and run in
game with a forced one-time throw (§6, repro `move-applyfail-bp`). Switches `moveapplyguard` (tuning `kMoveApplyGuard`)
and `moveoutfitskip` (tuning `kMoveOutfitSkip`, §3a), both default ON in this branch. `mods/ts3fixes/src/MoveApplyGuard.cs`.
Counters 22000-22007 (§6). Claims are marked [verified] (read in the decompiled game code, or seen in a game run where it says so) or
[inferred].

## 1. Player report

"The game freezes after the household moves": after Accept in the Move dialog the "Processing" box (or the move dialog
with dead buttons) stays for good. The clock is paused, quitting is disabled, no script error appears. Only killing the
process helps.

## 2. EA bug

- [verified] `Sims3.UI.MoveDialog.OnOKClick` blocks input, shows `ProgressDialog` and queues
  `new OneShotFunctionTask(DialogTask)`.
- [verified] `MoveDialog.DialogTask` runs `MoveConfirmDialog.Show`, then `mModel.Apply()`, then
  `mResult = Accepted; StopModal();` and unblocks input. There is no `try`: when `Apply` throws, the last three steps
  never run.
- [verified] `OneShotFunctionTask.Simulate` catches every `Exception` and returns. Nothing is logged and no script
  error file is written.
- [verified] `Sims3.Gameplay.Moving.GameplayMovingModel.Apply()` opens its own
  `ProgressDialog.Show(..., delay: false)` as its second statement and calls `ProgressDialog.Close()` only as its last
  statement. There is no `finally`. The whole-household branch (sell home, active household) has no `try` at all; the
  other branch has a `try/finally` that only resets `sbMovingCurrentlyInProgress`.
- [verified] `ProgressDialog.Show` is modal and calls `Responder.Instance.DisableQuit()`; the move dialog is created
  with `PauseMode.PauseSimulator`.
- [verified] So any exception inside `Apply` leaves the move dialog modal and "Processing" up for good, with the game
  paused, input blocked and nothing logged.
- [verified] simler90's core has the same `Apply` (same statements around the dialog; its only moving changes are two
  calls in the partial-move branch).
- [inferred] Which statement throws for the players who report this is not known. Candidates, in call order:
  the tail of `Lot.MoveIn` (`UpdatePlayerNeighbors`, `PetAdoption.OnHouseholdMoved`, `kMovedIntoLot` listeners,
  `Mailbox.MoveIn`), `UpdateAttributesForNewSims` (`buildableShells[0]` on a lot with virtual residential slots, carpool
  reschedule), `MovingSituation.CreateGoToLotWithFollowersInstance` (leader lookup, `Lot.PlanRouteIntoLot`, an `as`
  cast used unchecked), the apartment branch of `Lot.PlanRouteIntoLot` (elevator and portal reads with no null check,
  first route into a lot only) and the listeners of `TriggerSplitMergeHouseholdsCompleteCallback`. The log lines of
  this fix name the statement the next time it happens.

## 3. Fix

`GameplayMovingModel.Apply()` is swapped (`MagHook.ApplyHook`). With the switch on, EA's `Apply` runs inside a `try`:

- `ResetException` is rethrown (the task is being reset; EA's own handling stays).
- Any other exception:
  1. is logged in full: type, message and stack of the exception and of every inner exception, as
     `moveapplyguard: ...` lines in the ts3fixes recent log and in `ts3native.log` (at most 24 lines of 470 characters);
  2. gets one state line before it: source household name and home lot id, target household name, target lot id,
     sell home, pack furniture (all read before `Apply` ran, because `Apply` changes them), then
     `MovingSituation.MovingInProgress` and whether a `MovingSituation` exists and has a child state;
  3. is written as an EA script error file (`ScriptError.WriteMiniScriptError`, the `ScriptError_*.xml` EA's task loop
     never wrote for it);
  4. `ProgressDialog.Close()` is called (in its own `try`), the call `Apply` did not reach;
  5. the hook returns normally, so `DialogTask` goes on to `StopModal()` and unblocks input.

  Between 3 and 4 it sets the move-failed flag of §7 and shows its notice.
- With the switch off the hook calls EA's `Apply` with no `try`: EA's behaviour exactly.

[verified, game run §6] After the catch no modal window is left open: `pending_dialogs` answered `open:false` right
after the move in mag-1219c and mag-1219d. [inferred] The harness driver opens `ProgressDialog` itself and calls `Apply`
without the Move dialog, so the Move dialog's own `StopModal()` path was not run.

## 3a. Outfit push skip (`moveoutfitskip`)

The throw seen in tests (fall-1213a, mvr-1214a run 2) [verified, log + decompiled]: `Household.AddSims` calls
`Sim.PushSwitchToOutfitInteraction` for each Sim moving into the active household. EA's `InteractionInstance.Hidden`
setter runs `InstanceActor?.InteractionQueue.FireQueueChanged()`, so a moving Sim with no `InteractionQueue` throws
there: `AddSims` stops half way and the household is left with no active household.

`Sim.PushSwitchToOutfitInteraction` is swapped (`MagPushHook`). While a move's `Apply` runs, and only then, the push is
skipped for a Sim with no `InteractionQueue` or a destroyed one: the change of clothes is cosmetic and could not run
without a queue anyway. Everywhere else EA's method runs as it is. `MoveApplyGuardCheck` reports `skipped=`; the first
skip per session is logged. The skip has its own switch so it can stay on with the guard off. The `Apply` swap keeps
counting the move depth with the guard off, because the skip reads it.

## 4. What it does not do: no rollback

The move is left as far as EA's code got. The fix does not undo it and does not finish it. Depending on the statement
that threw, this can be half-done [verified from the statement order in `Apply`, which case happens is inferred]:

- Whole-household move: furniture already packed into the family inventory, the household moved out of the old lot and
  already at home on the new lot (`Household.SetLot` fired), funds and name already changed, but the Sims not sent to
  the new lot and the old lot not cleaned (`MovingSituation` not created).
- A `MovingSituation` created without its child state (throw inside `SetState`): `MovingInProgress` stays true and is
  saved, and the moving Sims keep autonomy disabled. The state line says so
  (`MovingInProgress True, MovingSituation ... with no child state (LEFT SET: nothing will clear it)`). The fix only
  reports this; it does not clear the flag.
- Partial move (split or merge): Sims already added to the new household, funds not split, nobody routed.
- `Apply`'s closing statements skipped: temporary travel household clean-up, the Sim lists cleared, the
  `SplitMergeHouseholdsComplete` callback.

Why no rollback: each of these states needs its own repair, none of them is proven, and a wrong repair of a household
move loses Sims or money. The player gets a usable game, can save under a new name or quit without saving, and the log
now says where EA's code failed, which is what a real fix of the throwing statement needs.

## 5. Household rule

docs/249: our changes may only affect Sims the player does not control; results for household Sims must equal vanilla.
No `...hh` split is needed here:

- The hook changes nothing while EA's `Apply` runs and nothing when it returns normally: every move that works in
  vanilla is unchanged, for the active household and for every other caller of `Apply`.
- It acts only after EA's code already threw. Vanilla's result at that point is a game that cannot be played or saved.
  The fix changes no Sim, household, lot or money: it closes one dialog, lets EA's own `DialogTask` continue and writes
  logs. The save block (§7) then refuses saves and trips until the world unloads, which keeps the half-done move out
  of every save file.
- `moveoutfitskip` acts only during `Apply`, on a Sim with no `InteractionQueue`, where EA's push throws and stops
  `AddSims`. Vanilla's result there is a half-done move.
- A `...hh` switch would have to turn the recovery off for the active household, which is the only household the Move
  dialog serves.

## 6. Checks

- `reflect_call Ts3Fixes.Fixes.MoveApplyGuardCheck`: `moveapplyguard: caught=N skipped=N failed=... saves-refused=N
  trips-refused=N moving=<MovingSituation.MovingInProgress>/<GameplayMovingModel.MovingCurrentlyInProgress>
  home=<lot id> funds <n> on=... live=ok format=ok outfitskip=... outfitskip-live=ok vacation=<the active Sim's vacation
  trip test> savetext=(<EA's text for the save-disabled key>) last=...`. The short state comes first because harness
  logs cut long answers. `live` and `outfitskip-live` are the swap checks (`CkLive`, map built into `CheckLiveMap.cs`),
  `format` a self-test of the exception text (outer and inner exception both present), `caught` the exceptions caught
  this session, `last` the state line and exception of the last one.
- ts3agent `move_active_household_status` returns `apply_guard_caught` and `apply_guard_last`. The harness driver
  `move_active_household` reports `state: "threw"` with that line when the guard caught an exception during its `Apply`
  call (the guard would otherwise hide the throw from the driver's own `catch`).
- Forced repro `move-applyfail-bp` (Bridgeport, save `Baseline-BP`). `MoveApplyGuardArmThrow` (test only) swaps
  `MovingSituation.MoveAllActiveSimsToActiveLot` the first time it is called and makes its next call throw once; the
  release build never swaps it. In a sell-home move that is `Apply`'s last step: the household has moved in on paper
  and its funds changed, and nobody has been sent. The repro moves the active household to a house
  (`move_active_household kind house`), checks that no modal window is open, that the flag is set, that the vacation
  trip test is refused with the notice and that a save is refused. It then reloads the save, checks that the flag is
  clear and that home and funds are back, makes a normal move and saves it. The `moveapplyguard` exemption in
  `tools/harness/fix-repro-check.ts` is gone.
- Results (2026-12-19, queues `mag-1219a` to `mag-1219e`):
  - mag-1219a: the throw fired and was caught. The step that read `"modal":false` from the status line failed: the
    harness log cut that line before the field. Also `echo=NO`: EA's `LocalizeString` answers "" for a key with no
    text, so a refused save would have shown an empty notice. Fixed by the EA key of §7.
  - mag-1219c and mag-1219d: every deciding step passed. In mag-1219d: before the move home `6C1100337657B720`, funds
    25919. After the throw: home `6C1100337D1DB570` (the target), funds 96600 (the half-done move: moved in on paper,
    old home sold), `caught=1 failed=True`, `moving=False/False`, `pending_dialogs` open false, the vacation trip test
    refused with the notice, the save refused (`saves-refused=1`). After the reload: `failed=False`, home
    `6C1100337657B720`, funds 25919. The normal move after it applied and its save was written (`load_file`
    `Verify-Scratch.sims3`).
  - The harness driver's own read of the catch (`move_active_household` state `threw`) saw it in mag-1219a only. In the
    three later runs it reported `applied` although the guard had caught the throw (log line, script error file,
    `caught=1`). Cause not found. The repro decides on `MoveApplyGuardCheck`; the driver step only records.
  - Script errors: mag-1219c logged two NullReferenceExceptions after its reload, one during the normal move
    (`Lot.CanSimTreatAsHome`) and one during its save (`PlumbBob.ParentTo`, in an NRaas reset of a sleeping Sim).
    Neither came back in mag-1219d or in the control repro `move-reload-bp` (the same reload, normal move and save with
    no forced failure), which logged only ErrorTrap's load-time correction lines.
  - mag-1219e (final package): the arm answered `armed` but the throw never fired. The move completed (`caught=0`,
    `moving=True/False`, home the target, funds 96600) and the step that wants `caught=1` failed. [inferred] The late
    swap of `MoveAllActiveSimsToActiveLot` did not take in that run (the method compiled before the arm without `Patch`
    noticing). This is a limit of the test hook, not of the fix: `caught=0` at that step means rerun. The throw fired in
    the four runs before it.
- Repro `move-apartment-bp` (a plain Bridgeport move) runs with both switches on and must keep passing: that is the
  no-change check for moves that work. PASS in mag-1219a (7.8 min) and mag-1219e (7.6 min, final package).
- Counters (block 22000-22039): `moveapplyguard` 22000 would (Apply threw with the switch off), 22001 caught (fixed),
  22002 errors, 22003 saves refused, 22004 trips refused; `moveoutfitskip` 22005 would, 22006 skipped (fixed), 22007
  errors. The old statics moved there; the driver's `apply_guard_caught` now reads 22001.
  `MoveApplyGuardCheck result` / `result-outfitskip` log the counter line.
- Forced repros `moveapplyguard-force` and `moveoutfitskip-force`, queue `tools/harness/queues/force-pr1090-1221.json`.
  No move is made. `moveapplyguard_force`: EA's `Apply` on a model with no source household throws right after it opens
  Processing; off must leave the dialog open (would 22000), on must close it (fixed 22001). `moveoutfitskip_force`: EA's
  outfit push for an NPC with no InteractionQueue during Apply; off throws (would 22005), on is skipped (fixed 22006).
  Built from code, not yet run in game.

## 7. Save block (asked for in the PR #1090 review)

After a caught exception the move is half done (§4), and saving would keep that for good. So `moveapplyguard` also:

- sets a flag when it catches an exception (`sMagFailed`, a static, never saved);
- swaps `Gameflow.IsSaveDisabled(out string tnsKey)`: while the flag is set it answers true. [verified]
  `OptionsModel.SaveGameSynchronous` asks it before and after the name dialog, and Edit Town and the Passport ask it
  too. `OptionsModel.CanSaveGame` does not;
- swaps EA's four trip tests, `TravelUtil.CanSimTriggerTravelToVacationWorld`, `...FutureWorld`, `...HomeWorld` and
  `...UniversityWorld` (static, `(Sim actor, ref GreyedOutTooltipCallback)`): while the flag is set they answer false
  with the notice as tooltip, before anything of the trip runs. [verified] A trip saves through
  `LoadSaveManager.SaveTravel` from `GameStates.SwitchWorlds`, which does not ask `IsSaveDisabled`;
- tells the player, at the catch and again on each refused save: "The move failed part way. Saving and travel are off
  until you load your last save: the household may not be where the game shows it." (English, like the mod's other
  notices). EA's refused save also shows its own notice for the key `IsSaveDisabled` hands back. That key is EA's
  `Ui/Caption/Global:SaveDisabled`, the one EA's own save locks use (`AlchemyPotion.DoDrinkBehavior`,
  `JoinLotBasedActiveCareer.Run`), so it is localized. Our text cannot be the key: `LocalizeString` answers "" for a key
  with no text [verified in game, mag-1219a `echo=NO`];
- clears the flag when the world unloads (`World.OnWorldQuitEventHandler`), so loading the last save, or any save,
  ends the block.

[verified, game run §6] Manual save refused, vacation trip refused, flag cleared by the reload, home and funds back,
saving works after it. [inferred, from the review and the code] Autosave and save-and-quit go through the same
`SaveGameSynchronous` and are refused the same way; not run in game. Not covered: a mod that saves by calling
`LoadSaveManager.SaveGame` itself without asking `IsSaveDisabled`. With `moveapplyguard` off none of this runs (no
catch, no flag). `moveoutfitskip` needs no block of its own: it never leaves a move half done.

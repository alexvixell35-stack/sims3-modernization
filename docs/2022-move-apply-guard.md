# 2022: Move dialog stuck on "Processing" after an exception in the move (`moveapplyguard`)

2026-12-13, built from decompiled code, **not run in game**: no harness step can make EA's `Apply` throw (§6). Switch
`moveapplyguard` (tuning `kMoveApplyGuard`), default ON. `mods/ts3fixes/src/MoveApplyGuard.cs`. No counters. Claims are
marked [verified] (read in the decompiled game code) or [inferred].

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
- With the switch off the hook calls EA's `Apply` with no `try`: EA's behaviour exactly.

[inferred] After the catch the player has the game back: unpaused, quit enabled, the move dialog closed. Not seen in a
game run (§6).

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
  logs.
- A `...hh` switch would have to turn the recovery off for the active household, which is the only household the Move
  dialog serves.

## 6. Checks

- `reflect_call Ts3Fixes.Fixes.MoveApplyGuardCheck`: `moveapplyguard: on=... live=ok format=ok caught=N last=...`.
  `live` is the swap check (`CkLive`), `format` a self-test of the exception text (outer and inner exception both
  present), `caught` the exceptions caught this session, `last` the state line and exception of the last one.
- ts3agent `move_active_household_status` returns `apply_guard_caught` and `apply_guard_last`. The harness driver
  `move_active_household` reports `state: "threw"` with that line when the guard caught an exception during its `Apply`
  call (the guard would otherwise hide the throw from the driver's own `catch`).
- No forced repro: `Apply` throws only on a world or lot condition that is not known yet (§2), and a harness step
  cannot inject an exception into EA's method. `tools/harness/fix-repro-check.ts` holds an exemption with this reason.
  Repro `move-apartment-bp` (a plain Bridgeport move) runs with the switch on and must keep passing: that is the
  no-change check for moves that work.

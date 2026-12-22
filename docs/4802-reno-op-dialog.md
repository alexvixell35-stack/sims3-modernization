# 4802: The Architect's "Perform Job" dialog shows its own renovation (`renoopdialog`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `renoopdialog` (tuning `kRenoOpDialog`), default ON because it restores EA's intended behavior. Counters 42420-42422 (42423-42429 spare). Code: `mods/ts3fixes/src/RenoOpDialog.cs`, check `RenoOpDialogChecks.cs`.

## Cause

- [verified, decompiled `InteriorDesigner`] `ShowOpportunityDialog.Run` starts with `renovation = Singleton.Renovation`. That is a field on the one shared static `Definition`.
- Three paths write that field:
  - `Renovation.PushPerformJob`, the TNS "Perform Job" button: it creates the instance, writes the field, then queues the instance with `AddAfterCheckingForDuplicates`;
  - `AddInteractionsForJobMapTag`, while a job map tag's menu is built;
  - `EnterRenovationMode.Run`, which writes the field and then runs the dialog at once (this path is safe).
- A pushed dialog waits in the queue while the Sim is busy. When it finally runs, it shows the renovation that wrote the field last. The player can accept job B from job A's button, and the dialog can even belong to another designer's career (`renovation.Occupation.OwnerDescription.CreatedSim`).
- [verified] `DoesQueueContainDuplicateInteraction` compares only the actor, the target and the Definition type. So the second renovation's push, which is a player's button press, is dropped as a duplicate of the first, and renovation A is never offered.
- The static also keeps a finished renovation referenced.

## Fix

- `PushPerformJob` creates the instance as EA does and writes the static as EA does. It also stores the renovation in the instance's own `renovation` field. It queues the dialog unless one for the same renovation is already queued. A press for another renovation is a player order, so it is queued, not dropped.
- `Run`: when the instance has a stored renovation, the static is set to it, so EA's own body shows that renovation. The static is cleared after the dialog.
- The map-tag menu path and the `EnterRenovationMode` path stay as EA wrote them: both run the dialog right after writing the static.
- Applies to all Sims (an EA bug fix, no teleport, skip or save change). The hooks go in only when the switch is on at load.

## Sibling sweep

The shape `X.Singleton.<field> = ...` appears in one more gameplay place: `MagicianCareer` (`MagicianSocialTricks.Singleton.TrickTypeDefined` / `PushedFromStageDefined = true`). That one runs at once, but `PushedFromStageDefined` is never reset. It belongs to the Showtime work and is listed there as a lead, not fixed here.

## Proof status

Forced repro `renoopdialog-force`, queue `tools/harness/queues/force-renoopdialog-1222.json` (Baseline-BP-Spring, needs Ambitions). Built 2026-12-22 from code, not yet run in game.

The agent step `renoopdialog_force`:
1. Has an NPC adult join EA's Architect career.
2. Makes two renovations with EA's `CreateRandomJobForCustomer`.
3. Calls EA's `PushPerformJob` for A, then for B.
4. In the same call, before any dialog can open, reads the queued dialogs.

Expected results:
- Off: one dialog, which shows B, `verdict: BROKEN`, 42420 (would) +1.
- On: two dialogs, showing A and B, `verdict: FIXED`, 42421 (fixed) +1, errors 0.

The `Run` hook is not run by the repro, because it opens modal UI. `RenoOpDialogCheck run` checks its rule offline.

## Overlap

None found in the repo (docs/570 #13 is the separate `sActiveRenovation` static). NRaas and simler90 code not consulted.

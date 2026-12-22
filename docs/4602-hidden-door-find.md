# 4602: hidden rotating walls: one kFoundHiddenDoor per find, for the finder

Date: 2026-12-22. Status: built from decompiled code, self-checks pass, NOT RUN in game. Code: `mods/ts3fixes/src/HiddenDoorFind.cs`,
check `HiddenDoorFindChecks.cs`, agent step `hiddendoor_force`, repro `hiddendoorfind-force`, queue `force-hiddendoorfind-1222`
(Al Simhara through `profile.travel egypt`). Counters 41250-41259 (docs/registry.md). Related: docs/4600, docs/4601 (tomb room
state and fog), docs/2062 (`fix/tombs-1215`); no shared hook.

## Switch

`hiddendoorfind`, ON by default: restores EA's intent (one find event, credited to the finder) and removes a script error.

## Finding [verified, decompiled RotatingWallDoor, SecretDoor]

- `RotatingWallDoor.Inspect.Run`, on success with the door not yet discovered: `EventTracker.SendEvent(kFoundHiddenDoor,
  Actor, Target)`, then `Target.UnHide()`.
- `SecretDoor.UnHide()` is `OnUnhideBehavior(null)`. The `RotatingWallDoor` override, after the base sets `mIsDiscovered`
  and calls `TombRoomManager.UpdateTombMusic()`, runs `if (ConnectsToRoom((sim ?? PlumbBob.SelectedActor).RoomId))
  SendEvent(kFoundHiddenDoor, sim ?? PlumbBob.SelectedActor, this)` and then `SetVisibilityStates(IsDiscovered, fade: true)`.
- So when the selected Sim stands in a room the door joins, one find sends the event twice: twice for the finder when the
  finder is the selected Sim, or once more for a selected Sim who found nothing (find-a-hidden-door wishes and
  opportunity steps listen for it). With no selected Sim (`PlumbBob.SelectedActor` null) the same line throws
  NullReferenceException, after the door was marked discovered but before it became visible.

## Fix

A hook on `RotatingWallDoor.OnUnhideBehavior(Sim)`. When it is called with no Sim and either the current task's Sim is
running `Inspect` on this door (its event was already sent) or there is no selected Sim, the door is uncovered the way
EA's two bodies do it (discovered flag, `UpdateTombMusic`, `SetVisibilityStates(true, fade: true)`) without the second
event. Every other caller (a passed Sim, the tomb object component's Unhide behaviour with a selected Sim present, Sands of
Understanding) runs EA's body unchanged. Nothing is skipped for any household; no teleport; no save-format change. The
hook yields where EA's body yields (the fade), and it has its stub (docs/data/swap-stack-audit.csv).

## Proof status

Not run in game yet. Forced repro `hiddendoorfind-force`: the selected Sim is moved next to the nearest undiscovered
rotating wall with EA's teleport, then `Fixes.HdfInspectFind` does what a successful `Inspect.Run` does (event for the
finder, then `UnHide` with the door marked as inside that Inspect) on a gameplay task; a listener counts the door's
events. Off arm: 2 events, would counter (BROKEN). On arm: 1 event, fixed counter, door uncovered (FIXED). Errors 0. Undo
hides the door again and moves the Sim back. The no-selected-Sim branch is covered by the pure check rows only.

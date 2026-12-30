# Move onto a clouded lot: refuse before EA changes anything (2026-12-27)

Design, status and other entry paths: `docs/handoff/clouded-home-movein-1227.md`. Built, not run in a game.
Open gap: Edit Town merge and split has no agent step, and EA's dialog after a refused `Apply` is unchecked.

## Static review (2026-12-27)
Diff against the design above (`CloudedMoveIn.cs`, the `MovingShowHook` change, the keepout switch). [verified, read]
- Refusal happens before EA's first change in both hooks; the only EA call before it is `OnCanceled`.
- The wait is bounded (20 s ceiling, two counted refusals, world teardown). A throwing page-in is caught and counts as not in.
- `sCmiRefused` is cleared by the next `MovingDialog.Show` return and matched by model, so it cannot fail a later move.
- `ProgressDialog.Close` is not in a `finally`: only a teardown of the dialog task can skip it, and then the world is going away. [inferred]
- After a refused `Apply`, EA's dialog behaviour is not checked in a game. For Edit Town merge and split it is not checked at all. [inferred]
- Household scope: this is a refusal, not a teleport, faked result or save change, so it applies to all households.
- The keepout switch defaults to off and only refuses a page-in (test only).

## Pre-mortem (2026-12-27)
- The lot never loads (half loaded, script-less, backoff over 20 s): the player cannot move there until a reload. The notice says so.
- The lot loads but slowly (over 20 s): same refusal; a second try usually succeeds [inferred].
- EA's `Apply` path differs in a game from the IL reading (the dialog does not close, `Sleep` not allowed): the queue's `modal` check catches it.
- A caller of `MovingDialog.Show` relies on the result: all six discard it [verified].
- The houseboat hull swap picks another target lot after the wait: not covered [inferred].
- The control could fail for another reason and count as expected: the `expectFailSeen` line shows only that the move reached the page-in.
  Read the control's failing step (`home_is_target`) after the first run.
- After the first run, confirm that the control's failing step is `home_is_target`.

## 2026-12-28: a move always goes on (bugfix/movein-switch-go-1228)
The refusal above is gone. A lot coming in is waited for (20 s); a lot that stays out gets a full copy of the loaded save, one notice and
EA's Apply, and is accepted so the next save is written. A family switch keeps "Switch anyway?" as the only dialog and waits out a running
save. Detail, merger steps and open points: `docs/handoff/movein-switch-go-1228.md`. Queue `clouded-movein-1227-ea169` (rewritten; not run; parked in `tools/harness/queues/archive/` until the merged build exists: move back and pin then).

### Static review
- `CmiLetGo` changes no save data; it copies and marks the lot accepted until the next world load (`SgShortReset`).
- `ClPrunePages` keeps pages a `born.*` manifest or live row names; `.keep-` copies are never written over. [verified, clouded.cpp, savewrite.cpp]
- `CmiLotIn` and `FsMayLeave` sleep with no delegate in their own frame.

### Pre-mortem
- The house stays out while the family lives there (`CbClearEnsure` -7). Told once, not on later loads.
- Objects placed there block page-in until a reload: not fixed.
- A lot re-clouded after the last save: the copy holds the older house; the newer page is protected only while the live row names it.
- The loading notice may not show under the Processing dialog. [inferred]
- Whether an accepted lot reaches the guard's "no copy, no save" path was not traced. [inferred]
- Whether a sleeping switch task resumes cleanly after an in-game save is not run. [inferred]

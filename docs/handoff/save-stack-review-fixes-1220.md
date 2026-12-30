# Save-stack review fixes (branch bugfix/v036-review-fixes-1220, 2026-12-20)

Redemptor's static reviews of groups A-G5 and the rc5b merge, checked at release head f8ba0687d2.

Fixed here (faded snap = `HhSnap(..., fade)` -> `FadeOut` sleeps; no frame of ours may hold one of our classes across it):
- F2 #1 BLOCKER `BuApproachRest` held `BuCase`/`BuSlots` across the snap: now `BuApproachRest` only picks (`out` pos/fwd/fade/name/tag), `BuApproach(long)` snaps with token + game values, `BuSnapTail` re-reads the case (lost = answer "arrived", Sim already on the slot).
- F2 #2 HIGH `RaEnd` -> `ReachAssist.FinishHeld` (token) -> `RaFinishPre` / snap / `RaSnapTailHeld`; lost record = `RaAnswer(goal)`. Frozen callers keep `RaFinish` (same three steps).
- Outside F2 `BuAfterPlan` held `BuExit` across the snap-out: `BuOutPre` / snap / `BuOutTail`.
- G3 #1 HIGH `FrSteps`/`FrSnap` held `FireReachPolicy` across the fire snap: `FrSnapPrep` picks, `FireReachResolve` (token) snaps, `FrSnapPlan` plans.
- F2 #5 `JigAnswer`: a lost record answers EA (`kStEa`).
- rc5b merge BLOCKER: three stale mutant markers in tools/waiting-hook-locals.ts rewritten (5 killed, 0 survived, --dry).

Not fixed here (low or not real; evidence in the report): A #1-#3, F2 #3/#4/#6/#7, G2 #1/#2, SaveHold 4096 clear (running game only, quiet), G3 #2 UnseenFallback.cs:889 (token form still open), G4 #2 Put placement, G5 #1-#5 wording/tooling, fireclip-rounds queue and recloud queue (test code, other lanes).

Static review: each split keeps the old order (pick, snap, counts, answer, line); counters and log text unchanged; no new switch, counter or registry row.
Pre-mortem: (1) a save during the fade now restores with the case in SaveHold, lost after a load = EA/arrived answer; (2) BuAfterPlan clears `sBuBusy` in finally on every path (it was false on entry); (3) `FinishHeld` swallows snap exceptions like `Finish` did (RaError 1).
Tests: tools/selftest/savestacka/run.ts (shape check extended: snap frames hold no class of ours, Rest/Steps/Pre have no snap, JigAnswer), hookbodies, savehold, savestackglue, savestackmap, waitinglocals, build-fixes compile.

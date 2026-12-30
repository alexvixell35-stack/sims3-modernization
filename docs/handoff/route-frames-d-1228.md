# Route frames, group D (branch bugfix/route-frames-d-1228, from 73326d37b)

Done, one commit each: BuBegin, BuApproachRest, BuOutPre, SrGraceEnd, UnProbe, UnBegin, UnAfter, UnEnd.
Form: plans stay asynchronous; SaveHold token or primitives across the wait, object read again in a helper that never sleeps.
Strict waitinglocals list extended (old bodies lack BuBeginKey / UnBeginKey / UnAfterKey and hold our types).

Frozen (not changed): RouteUse_v035, RouteStuck_v035 and the other released bodies still hold our case classes.

Tested 2026-12-28: builds 1.67 and EA 1.69; waitinglocals, hookbodies, saveaudit, householdexempt, blockeduse, unstuck pass.
- Fixed in testing: `BuBegin` called `BuBeginKey` twice (walk up planned twice, first token never freed). waitinglocals now fails on a second BuBeginKey call (checked on the old body).
- Strict list on the 73326d37b build: 12 findings of our types held (BuCase, BuRec, BuSlots, BuExit, UnCase, UnRec, ReachPolicy), besides the three missing helper names.
- Frames above `RouteStuck` (RouteBlocked, RouteBlocked_v034, RouteEnded, RouteHook): game values only, no change; the current four are now in the strict list.
- Tokens: freed on every exit path; a record gone after a wait takes the old "no case" path.
- hookbodies: 19 allow lines for RouteBackoffHook bodies and local types (this branch does not touch RouteBackoff.cs).

Left open: not run in game, not merged or pushed. Frozen released bodies (RouteUse_v035, RouteStuck_v035, ...) still hold our case classes.

Rule review: BuApproachRest restores the saved PlanResult when the record is gone after the wait.
EA 1.69 refs check against assemblies-ea169: one known finding (ForceWitchWandsHandlers.cs:151).

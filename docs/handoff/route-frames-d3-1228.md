# route-frames-d3-1228: third part of route planning group D

Base b20f2d197 (group C head). Branch `bugfix/route-frames-d3-1228`, not pushed. Index of the fault: C:\ts3wt\_scratch-route1228 (open60-b.md, open60-c.md).

Fixed (no class of ours in the frame while the route plan sleeps) [verified: waitinglocals strict list, build IL]:
- `LswFind` (all three; now takes target and interaction), `LswExitHook.ExitHook`, `LswCheck`, `FpWait` (split into FpDecide / plan / FpPlanned), `BtwGiveUp`.
- `SwfCycle` / `SwlCycle`: SwlCycle no longer plans; SwfCycle calls `BtwGiveUp` after SwfPlan returned.
- `PdAfterFail`, `MbRunHook.RunHook`, `FrPlan`, `FrNear`, `FrSteps`, `FcpPickTile` (callee of FrSteps).

Behaviour differences, only after a load or a table clear during a plan: the wait record is gone, so no switch / no push; the fire reach step reports kStepGone.

Open:
- `LswRaceOne` is started from a closure (debug race command only, not a Sim action); the closure class stays.
- hookbodies still FAILs on 12 bodies this branch does not touch (BPdHook, RheEnterHook, RouteBackoffHook.*): groups A to C, not allow-listed here.
- `ExitHook` also calls LstCheck and FrsCheck; whether those plan with a class of ours held was not checked.
- Not run: selftest-all, gate, any game run. On the old src waitinglocals FAILs (ratchet, ExitHook) and stops there, so the new strict names were not shown to fail one by one. PLAN.md, docs/51, fix ledger not updated (merger).

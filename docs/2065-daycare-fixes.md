# 2065: daycare removing one child clears another child's problem-child mark

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). In game: forced probe PASS (ball-1214l18, 2026-12-15).

Switches (default on): `problemchildclear` + `problemchildclearhh` (EA bug, so the household's daycare too). Code: `mods/ts3fixes/src/DaycareFix1215.cs`, rule in
`DaycareFix1215Core.cs`, self-check `tools/selftest/dcrfix1215`, status op `DaycareFix1215Check` (`status`, `result`). Counters 24200-24204 (would, kept npc, kept hh, errors, cleanups); nothing saved. Checked against the mod first:
no hook on `DaycareChildManagerProblemChild` or its static (`DaycareQuit.cs` only iterates the managers).

1. **problemchildclear** [verified]. `DaycareChildManagerProblemChild.ProblemChildSimDescId` is one `[PersistableStatic]` for the town. `Cleanup` (163-168) calls the
   static `ClearProblemChild`, which zeroes it whoever leaves. Sequence: child 1 is solved (`AddProblemChildScore` clears the id), `Daycare` makes the next enrolled child 2 a problem child
   (`HasProblemChild()` false, Daycare.cs 2797-2803; id = child 2), then `RemoveDaycareChild(child 1)` runs `Cleanup`, which zeroes child 2's id: `HasProblemChild()` is false,
   a third child becomes a problem child while child 2 keeps the hidden trait and the `BeDaycareProblemChild` motive, and `IsProblemChildStatic(child 2)` is false.
   Hook: a hook on `Cleanup` reads the static before EA's body and puts it back afterwards when it was another child's id (and EA zeroed it). Cleanup of the problem child itself
   (the id is its own), `OnDaycareOwnerBecameUnselectable` (owner change: clear) and the solved-path clear are unchanged. Twin off: the owner of the manager's daycare decides.
   Cost: three reads per `Cleanup` of a problem-child manager (rare).

## Forced repro

Repro `problemchildclear-force`, queue `tools/harness/queues/force-pr1145-1221.json`. The agent step `problemchildclear_force` makes two
problem-child managers with made-up child ids (no Sim touched), sets the static to child 2 and runs EA's `Cleanup` on child 1, off then on.
Off must count `would` 24200, on `fixed` 24201, errors 24203 stay 0; `DaycareFix1215Check result` logs that line.
Built from code, not yet run in game.

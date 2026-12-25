# 12408: watching at the arcade

Status 2026-12-25: decompiled, built, NOT RUN. No tuning value changes.

## arcadewatch, arcadewatchhh (EA bug, both ON)

Code: `mods/ts3fixes/src/ArcadeWatch.cs`.

- EA has two scoring functions with one name, `WatchGameScoringFunction`: one for upright machines (`ArcadeMachineBase`), one for arcade tables (`CocktailTableArcadeMachine`). `Autonomy.FindAllScoringFunctions` stores them by the bare name, so the type listed last wins: the table's.
- For an upright machine the table's function answers 0. The score is multiplied by it, so nobody ever watches there by free will, although EA's data allow it. Arcade tables and orders work.
- Now the table's function hands an upright machine to that machine's own EA function (weight 0.5 to 1.75 in the shipped tuning, by the time already played).
- simler90's core: read in its dll, the table is listed after the upright machine there too (types 7607 and 8481), and the search is the same. So the table wins there as well. The repro prints the winner.
- Free will of played Sims: `arcadewatchhh`. The function is only used for free will, so orders are not affected.
- #2084 (`watchjoin`) lifts EA's cut to a fifth for watching an object in use, also for upright machines. It cannot lift a 0: without `arcadewatch` it does nothing there. The two do not touch the same method.
- The background autonomy worker does not run this function (`kSfAllow` in `AutShadow.cs`).

## Proof

Queue `npchome-1225`: `arcadewatch-force`. Simulated: machines that exist only in memory, EA's own list asked. Not shown: a Sim who walks over and watches.

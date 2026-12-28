# 12578. The dead reference sweep keeps its list (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DeadRefsReuse.cs`, used by `DeadRefs.cs`; check in `DeadRefsReuseChecks.cs`. Our own cost, not an EA bug. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `deadrefreuse` | on | 120649 would / 120650 fixed / 120651 errors / 120652 objects / 120653 kept list grew / 120654 walks without a copy |

## Cause

`DeadRefSweepRun` (docs/205, docs/330) asks once per pass for every object in town. `Objects<GameObject>()` put the answer into a new `List<object>` that starts empty and doubles its array each time it is full. `SlicedPass` then copied the whole list for phase 10. Each large array can make Mono run a full collection first.

Measured [run gcwho-2, Bridgeport, 14 min at "faster", `[StallWatch]` with 14 script frames]:

| After the first two minutes | Hitches | Time |
|---|---|---|
| all | 93 | 43.3 s |
| with the sweep on the stack | 25 | 29.6 s (68 %) |

The sweep was the caller in 178 of 210 samples taken inside a collection. One freeze every 13 to 44 s of real time, most of 0.5 to 1 s.

docs/330 and docs/336 put this step at 3 to 3.5 ms: the list was timed, the collections it starts were not seen.

## Fix

One list is kept for all passes, sized once with some room to spare, and walked without the copy. Same objects in the same order. It is emptied when a pass ends or stops and when the world is left, so it holds nothing alive between passes. The engine's search still makes one array per pass.

Collector settings are not touched.

## Test

`deadrefreuse-force`: six rounds of list and walk per arm, compared object by object with the engine's answer, and timed. Then a natural run like gcwho-2 for the hitches.

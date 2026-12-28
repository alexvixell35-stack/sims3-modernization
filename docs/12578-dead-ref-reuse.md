# 12578. The dead reference sweep keeps its list (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2216a, natural run gcwho-3, trip and save solo-2216e). Source `mods/ts3fixes/src/DeadRefsReuse.cs`, used by `DeadRefs.cs`; check in `DeadRefsReuseChecks.cs`. Our own cost, not an EA bug. No tuning file changes, nothing new in a save. Mutation run: skipped.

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

Forced run solo-2216a (Bridgeport): 10,456 objects, the same objects in the same order in six rounds per arm; 7.4 ms (off) and 6.3 ms (on) a list with no collection in either arm.

Natural runs, Bridgeport, 14 min at "faster", minutes 2 to 14.25, same `[StallWatch]` settings:

| | gcwho-2 (before) | gcwho-3 (after) |
|---|---|---|
| all hitches | 92 / 43.2 s | 73 / 22.4 s |
| with the sweep on the stack | 25 / 29.6 s | 3 / 7.0 s |
| over 400 ms | 27 | 6 |

One run each, and gcwho-2 also had #2211 in. The three hitches left come from the one array the engine's search makes per pass.

Repeat with one package, only the switch differs (`patches` at the start):

| | gcwho-4 (off) | gcwho-5 (on) |
|---|---|---|
| all hitches | 89 / 51.1 s | 80 / 36.7 s |
| with the sweep on the stack | 9 / 24.3 s | 3 / 8.9 s |
| over 400 ms | 13 | 11 |

Both pairs: the sweep's share falls by 63 to 76 %, all hitch time by 28 to 48 %. Collections started by other code vary from run to run (1.0 to 13.1 s).

## Together with `deadrefperlot` (docs/336 section 9)

`deadrefperlot` (built 2026-11-23, off until now) lets the sweep's typed steps gather Sims, fish, cars, courts and dartboards from lists per lot, which are fed by the same one walk. It is on by default from this change. Same package and same kind of run as the repeat above, minutes 2 to 14.25:

| | gcwho-4 (both off) | gcwho-5 (reuse) | gcwho-6 (reuse + per lot) | gcwho-8 (reuse + per lot + index + checker) |
|---|---|---|---|---|
| all hitches | 89 / 51.1 s | 80 / 36.7 s | 83 / 25.3 s | 97 / 38.9 s |
| with the sweep on the stack | 9 / 24.3 s | 3 / 8.9 s | 1 / 2.6 s | 3 / 4.7 s |
| over 400 ms | 13 | 11 | 8 | 13 |

That nothing is missed comes from gcwho-8: its checker (`deadrefdeltaverify`) compared the lists per lot with the full walk in 62 passes, 0 missing, 0 extra, 0 over the live count. gcwho-6 ran without the checker. One run per column, so read the size of the gain with care; gcwho-8 pays for its checker.

`deadrefdelta` and `deadrefslimuse` stay off. A run with them (gcwho-7) had 92 / 20.5 s, but its counters were not kept, and in gcwho-8 the slim walk never ran (0 passes) while the checker counted 8 gone holders outside its snapshot. `deadrefdescrev` stays off (docs/336 section 16, stalled trip home).

Trip and save with both on, run solo-2216e (`deadrefperlot-trip`):

| | result |
|---|---|
| France and back home to Bridgeport | live mode, family played both times |
| save at home, main menu, load | Bridgeport, 46 households, family played |
| sweep in town, after the trip and after the load | ran each time, check answers "safe", nobody gone left in the lists |
| lists per lot against the full walk, trip included | 14 gathers, 0 missing, 0 extra |
| errors | 0 |

The checker was on until the save; after the load only the sweep and its count ran. Two earlier runs (solo-2216b, d) opened France after the load: the test loaded before the main menu had started, and the game clears its travel marker only there. The same save opened Bridgeport in a session without a trip.

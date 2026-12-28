# 2107. Four small EA functions that run all the time (`parentfast`, `routepeekonce`, `overlayempty`, `noticewait`)

2026-12-28. Code: `mods/ts3fixes/src/HotLookups.cs`. All four are on by default. Test: `hotlookups_force`, repro `hotlookups-force`.
Counters 63015-63018.

Claim marks: **[verified]** = read in the decompiled game code or its IL; **[measured]** = sampler data or test in game.

## 1. How they were found

The script-thread sampler of five Bridgeport runs (26 minutes each, 2026-12-25 and -26, fast time, about 790,000 samples) was ranked
by own time, with the native calls and collection calls of a method counted for it. Methods that a hook of ts3fixes already covers were
left out. The table gives milliseconds per second of the Sims' thread, everything below the method included. [measured]

| EA method | ms per s | Now |
|---|---|---|
| `GameObject.Parent` | 23.1 | `parentfast` |
| `GameObject.LotCurrent` (part of the line above) | 11.2 | `parentfast` |
| `FollowRouteAction.GetDefaultRouteStartFlags` | 15.3 | `routepeekonce` |
| `OverlayComponent.ClearInteractionPartLevelCallback` | 5.3 | `overlayempty` |
| `UI.OneShotFunctionTask.Simulate` | 4.7, and 218 in a run with many notices | `noticewait` |

## 2. The four functions

### `parentfast` [verified]

`GameObject.Parent` asks for the id of the parent through five calls and then looks up the object, also when the id is 0. Most objects
have no parent. The hook asks the same native function directly and stops at 0.

`GameObject.LotCurrent` walks up the parents. For a Sim it returns the Sim's own lot, whether there is a parent or not, but only after the
look-up. The hook answers a Sim at once.

`InteractionDefinition.Test` walks up the parents of the target for every candidate of every Sim, only to see whether the player holds one
of them in Live mode. That loop is not changed, but it gets the shorter `Parent`.

### `routepeekonce` [verified, IL]

When a walk starts and the route has more parts, `GetDefaultRouteStartFlags` calls `RoutingComponent.GetRouteActionForSubPath(route, 1, route)`
and drops the result (`pop` at IL_00a1). The loop below it (IL_0160) makes the same call with the same arguments and uses the result. Each
call works out the walk style of the Sim twice and creates an action object. The hook skips the first call.

### `overlayempty` [verified]

`ClearInteractionPartLevelCallback` runs at the end of every animation of a Sim. It creates two search objects, two delegates and a result
list, then searches a list that is empty most of the time. The hook returns when the list is empty. Otherwise EA's code runs.

### `noticewait` [verified]

A notice in the corner closes itself after some time (up to 120 seconds). Its timer is a task that runs on every tick: it reads its clock,
asks whether a window blocks the game, asks for the game speed and asks whether the clock runs. In one of the runs a mod showed hundreds of
notices, and these timers took 22 % of the Sims' thread, 59 % in the worst minute. [measured]

The hook runs a timer of 5 seconds or more on every 16th tick. It closes at most 16 ticks later. A pause stops its clock at most 16 ticks
later. Shorter timers (arrows, the delay before a notice shows) run as before.

## 3. Limits

- The answers of the first three are EA's. Only the moment at which a long timer ends moves.
- Nothing is saved.
- On the worker of `[AutShadow]`, EA's bodies run.
- The gain of the four together was not measured in a run of its own.

## 4. Test in game
Repro `hotlookups-force` (Bridgeport, Steam 1.67, 2026-12-28, one game load, off and then on): PASS. [measured]

| | Off | On |
|---|---|---|
| Objects whose `Parent` and `LotCurrent` were compared with EA's code written out in the test | 774 (97 Sims, 35 with a parent), 0 differ | 831 (105 Sims, 42 with a parent), 0 differ |
| Time for one `LotCurrent`, against that code in the same moment | 0.55 us against 0.41 us | 0.48 us against 0.55 us |
| Walks whose start flags were asked with the switch off and on | 2,140 (870 with more parts), 0 differ | 2,090 (1,029 with more parts), 0 differ |
| Route actions not built / empty clears skipped | 0 / 0 | 187 / 97 |
| 40 timers of 6 s | all after 6.03 s | all after 6.03 s, 88,850 ticks skipped |

The time for one `LotCurrent` is a small sample: the other load on the Sims' thread moved between the two halves.

The core package loaded in the test was the "+fixes" build of simler90's core, which already answers `LotCurrent` of a Sim at once.
simler90's published core and EA's game do not. The other methods are EA's in both cores. [verified]

A notice window was not opened by hand; the timers of the test are the same class with another function.

# 12736. Lists that did not know our own swapped methods (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-09c). Sources `UnseenFallback.cs`, `UnseenFallbackCore.cs`, `UnseenBoat.cs` (`hookedcaller`), `AutShadow.cs`, `AutShadowCore.cs` (`guardname`), the table in `Fixes.Patch`, all in `mods/ts3fixes/src`. Checks in `HookNamesChecks.cs`. No tuning file changes, nothing new in a save.
Both are faults of our own fixes, and both cost speed only. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `hookedcaller` | on | 124320-124322: stack frames read under the hook's name (off) / under the game's name (on) / errors |
| `guardname` | **off** | 124330-124332: names the mod check read wrong (off) / right (on) / methods it could not hash |

## What happens

When a fix swaps a method of the game, the method afterwards says that it belongs to the class of the fix. Two places compare names.

- **Who plans this route?** (`UfCaller`, `UbFollows`). A Sim nobody can see may be put at the goal instead of walking (docs/202) or sailing (docs/248), but only when the method that plans the route also walks it. That is a list of the game's methods. `RoutingComponent.RouteToLot` (swapped by `vhomefadewalk`), `RouteToSlot` with several places (`slotretry`), `RabbitHole.RouteOutside` (`RabbitHoleHook`) and `Lot.PlanRouteIntoLot` (`horselotentry`, `petarrivepoint`) were not recognised. Most frequent in the logs: leaving a rabbit hole across water.
- **Has another mod changed the scoring?** (`ClosureSweep`, docs/128 G-M6). The check hashes the game's methods with the names of what they call. `Patch` noted the name before each swap. For a method two fixes swap, the second note was the first hook's name, and the hash was wrong. Since v0.3.7 that is so for `InteractionScorer.HowMuchCommodityChangeIsDesired` (`AutonomyFix.cs`, then `DesireSlope.cs`). All 12 kinds of trips are then left out of the second-thread scoring (`[AutShadow]` Mode=3, Unseen=1), and the work is done on the game's thread as in the game itself.

## The fix

- `Patch` notes class and name once, at the first swap.
- `hookedcaller`: a frame of a hook class is read under the game's class when the game's own body planned under it (the stub frame `...Orig` lies directly below). So a plan our hook makes for itself, such as a test of the way, stays refused. What the lists refuse on purpose stays refused too: lot trips and rabbit holes for the walking part. Methods of other mods (`VclSubHook*`) keep their names. Only frames of our hooks cost a table lookup; no more frames are read than before and nothing is allocated for it.
- The lists of refused callers in the logs (`unseenfbpre_callers`, `unseenboat_log`) now show the game's names.
- `guardname`: the check uses the first name.

## Why `guardname` is off

It turns on a path that has not run in upstream since v0.3.7 (26 December 2026). It was measured before that: +6.4 ms/s in Bridgeport and +12.2 in Isla Paradiso, 8 November 2026 (docs/23). Those numbers are old, not measured again. Our test runs did not show the loss: the classes of the test agent make another check (G-M5) leave out the same trips.

With `Satb=2` the scoring runs while the game goes on. So a hook on that path must first ask whether it is on the second thread, and then write nothing (docs/128 G-M3). These hooks sit on the path and do not ask. None of those new in v0.3.7 has ever run there:

- new in v0.3.7: `discouragetrait`, `celebgatepet`, `tombfogskip`, `scubalotskip`, `daycaresitnull`, `lonerroom` (read for this thread in docs/3207, but it writes counters and its switch state). They write counters and read the table of switches, into which the game's thread may be writing. `tombfogskip` and `scubalotskip` may even start the scan of the world's contents (`WcfScan`) there.
- already there in v0.3.5: `venueintensity`. Where its two columns differ, it exchanges two fields of a shared tuning object for the length of one call. Two threads in it at once can leave them exchanged for good. `promoteshift` and the cooldown of failed actions read shared tables.

`desireslope` itself is safe: on the second thread it takes the game's way.

Before `guardname` goes on, each of these needs the thread question at its start, and then a run with these numbers:

| Counter | Must be |
|---|---|
| `autshadow_gm6_mismatch` [603], `autshadow_gm6_faults` [605], `autshadow_gm6_owners_skipped` [606] | 0 |
| `autshadow_gm4_foreign` [125], `autshadow_gm6_cha_mismatch` [2025] | 0 |
| `autshadow_a1`, `_a2`, `_a3` [107-109]: wrong answers against the game's own, at every 50th look (`VerifyEvery`) | 0 |
| `autshadow_exceptions` [121], `autunseen_exc` [638], `guardname_errors` [124332] | 0 |
| `autunseen_posted` [611] and the direct searches | above 0, else the path still sleeps |

The run needs a build without the test agent's classes that derive from the 12 kinds, or G-M5 must let them pass; else `autunseen_posted` stays low and nothing is proven. `venueintensity` changes the scores on purpose, and the same hook runs on both threads.

A build with many of our open fixes together is a different case. There more than 3 hashes are wrong, the check calls itself faulty and is ignored for the load. The scoring then runs with these hooks on its path already, whatever `guardname` says.

## Test

`hookedcaller-force`: a stand-in for the selected Sim's routing component stops each of the game's methods at the point where it makes the route, and there asks the two lists who is planning. Nobody walks. Real: the swapped methods, the stack, the lists. Not covered: the placing of an unseen Sim that follows. For that, a run in Isla Paradiso: `unseenboat_log` has no refusal with a hook's name, and [840] rises.
`guardname-force`: runs the mod check itself in both arms and puts its results back, so the scoring stays as it was. It does not test the scoring.

## Result (2027-01-01, run multi-09c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `hookedcaller` | The lists do not know a walk to a lot, a walk to one of several places or a boat trip out of a rabbit hole | They know all three. A walk out of a rabbit hole on foot stays refused, as intended |
| `guardname` | The mod check takes a method that two of our fixes swap for a foreign mod | It does not |

Forced: the game's own methods were called and stopped where they make the route, and the mod check was run by hand. Not shown: a real boat trip, the time saved, and the second-thread scoring itself, which stays off.

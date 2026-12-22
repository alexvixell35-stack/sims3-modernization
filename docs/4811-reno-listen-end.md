# 4811: Finished renovations stop listening to their clients (`renolistenend`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `renolistenend` (tuning `kRenoListenEnd`), default ON: restores EA intent. Counters 42510-42513 (42514-42519 spare). Code: `mods/ts3fixes/src/RenoListenEnd.cs`, check `RenoListenEndChecks.cs`.

## Cause

- [verified, decompiled `InteriorDesigner.Renovation`] `RegisterEventListeners` adds `JobBecameInvalid` listeners on both clients for `kSimDied`, `kSimDescriptionDisposed`, `kSimMovedAwayFromTown` and `kMovedHousehold`. The nursery, toddler and child room jobs add `kSimAgeTransition` on the secondary client.
- Only `Renovation.Cleanup` removes them. `OnCompletion` (base `Job.OnCompletion` -> `ShutDown` -> `Occupation.RemoveJob`) does not.
- So a finished renovation stays referenced. A later client event (the toddler ages up, the family moves or a client dies) runs `LeaveJob(kJobBecameInvalid)` -> `Cleanup` -> a second `ShutDown` on the finished job.
- [verified, `Occupation.RemoveJob`] That second `ShutDown` removes `mJobs[job.Lot]`, keyed by lot. If the designer has since taken a new renovation at the same household's lot, the new, live job is dropped from the career without its own cleanup (its map tag and timeout stay).

## Fix

- After EA's `OnCompletion` (also on an exception), the renovation's listeners are removed with EA's own `EventTracker.RemoveListener` and the list is cleared, as `Cleanup` would.
- Applies to all Architects. No EA tuning value changes, no Sim is moved, no player order is touched. The hook goes in only when the switch is on at load.

## Proof status

Pure-check repro `renolistenend-force`, queue `tools/harness/queues/force-renolistenend-1222.json` (Baseline-BP-Spring). A forced repro needs an Architect with an accepted, finished renovation, and EA's `OnCompletion` then pays, shows effects and pushes a photo interaction. `Fixes.RenoListenEndCheck("probe")` builds a renovation object that holds two real `EventTracker` listeners (no-op callbacks) and runs the fix's step:
- EA's `OnCompletion` has no removal, so EA leaves 2: would counter (42510) +1, verdict `BROKEN`.
- The fixed step leaves 0: fixed counter (42511) +1, verdict `FIXED`.

The temporary listeners are always removed. Built 2026-12-22 from code; not yet run in game.

## Overlap

Same class as renoopdialog (docs/4802, `PushPerformJob` / `ShowOpportunityDialog.Run`), different method. NRaas and simler90 code were not consulted.

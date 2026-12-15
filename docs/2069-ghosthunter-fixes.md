# 2069: a failed Ghostly Presence setup leaves Scan for Ghosts on the terrain

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). Built, not run in game.

Switches (default on): `ghosthunterscan` + `ghosthunterscanhh` (EA bug; the job is the active Sim's career, so the twin off turns the fix off for the player's Sims). Code:
`mods/ts3fixes/src/GhostHunterFix1215.cs`, rule in `GhostHunterFix1215Core.cs`, self-check `tools/selftest/ghhfix1215`, status op `GhostHunterFix1215Check`. No counters, nothing saved.
Checked against the mod first: only `AptJobTargets.cs` touches `GhostHunterJob` (`GetPossessableObjectInRange`); nothing hooks `SetupTasks` or `ScanForGhosts`.

1. **ghosthunterscan** [verified]. `GhostHunterJob.SetupTasks` (GhostHunter.cs ~1016-1034), for a `GhostlyPresence` job, does `ScanForGhosts.NumberOfInstances++` and adds the terrain interaction, then
   `return base.SetupTasks();`. `Job.SetupTasks` returns false when no task could be made (`mTasks` empty); the caller `GoToOccupationJobLocation` then runs `Cleanup` -> `ShutDown`, which lowers
   the count and removes the interaction only `if (HasBeenSetup && --NumberOfInstances == 0)`, and `HasBeenSetup` is `mTasks.Count > 0` (false). So the count stays +1 for the rest of the session and
   "Scan for Ghosts" is never removed from the terrain (the Test of the interaction needs a set-up job, so it shows greyed or refused). Each further failed setup adds another.
   Hook: `SetupTasks`: read the count before for a GhostlyPresence job; if the call returned false and raised it by one, lower it and, when it reaches 0, `Terrain.Singleton.RemoveInteractionByType(ScanForGhosts.Singleton)`.
   Load: `NumberOfInstances` carries no persistence attribute, so a load starts it at 0 and `OnLoadFixup` raises it once per live job; there is no stale value at load to repair, no load pass added.
   A leak made earlier in the same session (before the hook) is not healed. Switch off: EA's body.

# 2069: a failed Ghostly Presence setup leaves Scan for Ghosts on the terrain

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). Run in game 2026-12-16 (below): PASS.

Switches (default on): `ghosthunterscan` + `ghosthunterscanhh` (EA bug; the job is the active Sim's career, so the twin off turns the fix off for the player's Sims). Code:
`mods/ts3fixes/src/GhostHunterFix1215.cs`, rule in `GhostHunterFix1215Core.cs`, self-check `tools/selftest/ghhfix1215`, status op `GhostHunterFix1215Check`. Nothing saved. Counters 24520-24524: would (switch off) / undone NPC / undone household / errors / interaction removed.
Checked against the mod first: only `AptJobTargets.cs` touches `GhostHunterJob` (`GetPossessableObjectInRange`); nothing hooks `SetupTasks` or `ScanForGhosts`.

1. **ghosthunterscan** [verified]. `GhostHunterJob.SetupTasks` (GhostHunter.cs ~1016-1034), for a `GhostlyPresence` job, does `ScanForGhosts.NumberOfInstances++` and adds the terrain interaction, then
   `return base.SetupTasks();`. `Job.SetupTasks` returns false when no task could be made (`mTasks` empty); the caller `GoToOccupationJobLocation` then runs `Cleanup` -> `ShutDown`, which lowers
   the count and removes the interaction only `if (HasBeenSetup && --NumberOfInstances == 0)`, and `HasBeenSetup` is `mTasks.Count > 0` (false). So the count stays +1 for the rest of the session and
   "Scan for Ghosts" is never removed from the terrain (the Test of the interaction needs a set-up job, so it shows greyed or refused). Each further failed setup adds another.
   Hook: `SetupTasks`: read the count before for a GhostlyPresence job; if the call returned false and raised it by one, lower it and, when it reaches 0, `Terrain.Singleton.RemoveInteractionByType(ScanForGhosts.Singleton)`.
   Load: `NumberOfInstances` carries no persistence attribute, so a load starts it at 0 and `OnLoadFixup` raises it once per live job; there is no stale value at load to repair, no load pass added.
   A leak made earlier in the same session (before the hook) is not healed. Switch off: EA's body.

**In game** (2026-12-16, local run bp-forced-fx-l52, Bridgeport, the full local build): `ghosthunterscan` PASS. A Ghostly Presence job whose setup fails is hard to get on demand, so the check builds one: a `GhostHunterJob` made without its constructor, its specification naming the `GhostlyPresence` job id, a Sim's career and an empty lot (no lights, no Sims, no household), so `Job.SetupTasks` makes no task. Then EA's `SetupTasks` runs on it, once with the switch off and once on. Off: it returns false and `ScanForGhosts.NumberOfInstances` stays up by one. On: it returns false and the count is back where it was; the hook lowered it once. After each arm the check destroys the job's emitters, removes its alarms and puts the count and the terrain interaction back.

**Forced repro** `ghosthunterscan-force`, queue `tools/harness/queues/force-pr1153-1221.json`. The agent step `ghosthunterscan_force`
builds a GhostlyPresence job on an NPC's (non Ghost Hunter) career and an empty lot, so EA's `SetupTasks` makes no task, off then on.
Off must show `would` 24520 counting up, on `fixed` 24521, errors 24523 at 0; `GhostHunterFix1215Check result` logs that line.
Built from code, not yet run in game.

# 4801: Set-up Ghost Hunter jobs keep their interactions after a load (`ghostjobload`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `ghostjobload` (tuning `kGhostJobLoad`), default ON because it restores EA's intended behavior. Counters 42410-42413 (42414-42419 spare). Code: `mods/ts3fixes/src/GhostJobLoad.cs`, check `GhostJobLoadChecks.cs`.

## Cause

- [verified, decompiled `ActiveCareer`] `OnLoadFixup` calls only `CurrentJob.OnLoadFixup()`. `GhostHunter` does not override it.
- [verified, decompiled `GhostHunter.GhostHunterJob`] Its `OnLoadFixup` puts back the runtime (unsaved) interactions of a set-up job:
  - Scan for Ghosts on the terrain, plus `ScanForGhosts.NumberOfInstances++`;
  - `BanishWithGhostGun` / `AngryHaunt` on the angry ghosts;
  - `Exorcise` on the possessed objects;
  - `InvestigateRabbitHole` on the rabbit hole.
- [verified] A job is set up but not current when the hunter set it up and then went to a second job (`SetCurrentJobLocation` moves the current lot), or after the day end cleared the current location. EA expects this: `ScanForGhosts.Test` falls back to `FindJobForLot(..).HasBeenSetup`.
- [verified] `GoToOccupationJobLocation` returns at `if (job.HasBeenSetup) return true;` and puts nothing back. After a save/load the hunter can go back to the lot but cannot scan, banish or exorcise, and the job times out with its XP loss.
- [verified] The job's later `ShutDown` decrements `NumberOfInstances` that the load never incremented, so the next Ghostly Presence job's Scan entry is never removed. The static is also never reset on a world quit, so after quit-and-load one live job counts twice.

## Fix

- After EA's `OnLoadFixup`, and under the same conditions EA uses for the current job (not a quit career; not on vacation; the future world only when the career is available there), EA's own `GhostHunterJob.OnLoadFixup` runs once for every other set-up Ghost Hunter job of the career. It is called once per load, so its non-idempotent parts (`AddInteraction` on the ghosts, the count) run once, as for the current job.
- On a world quit, `ScanForGhosts.NumberOfInstances` goes back to 0, so each load counts only that load's set-up Ghostly Presence jobs, and every `ShutDown` decrement has a matching increment.
- Firefighter rabbit-hole jobs (`RabbitholeFirefightingJob`) have the same shape but are left alone: the firefighter set is handled in its own docs.
- Applies to all Sims (an EA bug fix, no teleport, skip or save change). The hook goes in only when the switch is on at load.

## Proof status

Forced repro `ghostjobload-force`, queue `tools/harness/queues/force-ghostjobload-1222.json` (Baseline-BP-Spring, needs Supernatural). Built 2026-12-22 from code, not yet run in game.

The agent step `ghostjobload_force`:
1. Has an NPC adult join EA's Ghost Hunter career.
2. Makes a customer job with EA's `CreateRandomJobForCustomer` and sets it up with EA's `SetupTasks`. There is no current job location, so the job is not current.
3. Takes back the unsaved Scan count a load loses.
4. Runs EA's `OnLoadFixup(false)` and reads the counters.
5. Removes the duplicate task listener that call added, then the NPC quits.

Expected results:
- Off: 42410 (would) +1, `verdict: BROKEN`.
- On: 42411 (fixed) +1, 42412 (errors) 0, `verdict: FIXED`.

## Overlap

Not covered by #1153 (Ghostly Presence failed setup). None found in the repo. NRaas and simler90 code not consulted.

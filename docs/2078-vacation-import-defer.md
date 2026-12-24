# 2078. Travel import: wait for a Sim target that is not loaded yet (`vacimportfix`)

2026-12-18. Built from code, not yet run in game. Part of the existing switch `vacimportfix` (tuning `kVacImportFix`,
ON by default since 2026-12-23, no sub-switch). Counters 9905-9909 (registry `fixes-9900`). Code: `mods/ts3fixes/src/EaVacation.cs` (vacimportfix
defer), rule `EaVacationCore.DeferVerdict` / `Combine`. Builds on docs/210 row 7.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Player report** (2026-12-17): on arriving in China, the opportunity "Why... That's the Keystone!" failed with
  "cannot complete the opportunity because one of the targets is no longer available".
- **Where the message comes from** [verified]: `Opportunity.OnTargetDeleted` (`Gameplay/Opportunities:CannotCompleteOpportunity`).
  On arrival `Sim.SetupSelectableSimManagers` runs `OpportunityManager.TravelFixup`, which calls
  `AddOpportunityFromTravel` for each exported opportunity. When the exported `OriginalTarget` / `OriginalSource` names
  this world, EA looks the saved object id up (`ConvertGuidToObject`); if nothing answers it puts the opportunity on
  `mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget`, and the next `UpdateOpportunities` cancels it with that notice.
- **The Sim case** [verified code, inferred for this report: the opportunity data was not read]: a Sim target's object id
  is the Sim's at export time. docs/210 row 7 (`vacimportfix`) already points a stale id at the description's current
  Sim. It cannot when that Sim is not instantiated yet at `TravelFixup` (the destination has more Sims than it loads:
  the player's China world had 83 Sims, 44 in the world), so EA still cancels at once.
- EA's own handling for a Sim target that is not here: with no same-world id, `AddOpportunityFromTravel` keeps the
  target by its description (`OpportunityPropagateInfo` with the `MiniSimDescription`), as it does for a Sim of another
  world, and does not cancel.

## 2. The fix (inside `vacimportfix`)

In the `AddOpportunityFromTravel` hook, before the id refresh: for each Sim id (target, source) that names this world,
finds no object, and whose description exists, is alive and has no Sim (`DeferVerdict` = defer):
- the import call is kept (its arguments) and not run now, so EA does not cancel;
- it runs again when that Sim is instantiated (`kSimInstantiated`): the id refresh then finds the Sim;
- or once more after `kVacDeferMin` (30) sim-minutes as the final try: a description still alive is imported as EA
  imports a Sim of another world (the stale id dropped, [9908]); a description that is gone or dead gets EA's cancel,
  the only case that is "truly gone".

The travel export has no key for `ExpirationTime` [verified], so an imported entry gets the time it was read at. After a
wait that looks expired and EA fails the opportunity. An entry that had not expired when it was held is therefore imported
without that check (`HeldNotExpired`). Its own time limit is set up by EA in the import.

With `questsimspawn` (docs/12395) the missing Sim is brought in during the wait.

Ids that find an object, other worlds and missing ids are EA's code (or row 7's refresh) as before. In memory only:
a save inside the wait does not keep the deferred import (at most 30 sim-minutes; a limit, listed for the game run).
The 30-minute alarm is on the world's list without an owner: as the Sim's own it was dropped by a reset in the street
(`AlarmManager.OnReset`, docs/352), and the import then waited for good when its Sim never came.
Counters: [9905] imports deferred, [9906] retried on the Sim's instantiation, [9907] final tries, [9908] ids dropped
(not-here import), [9909] errors, [25120] would defer (switch off, EA dropped it; block `fixes-25120`).

## 3. Checks

- Self-test `node tools/selftest/vacation/run.ts`: `DeferVerdict`, `Combine` and `HeldNotExpired` rows; mutants
  (`node tools/harness/run-mutants.ts mods/ts3fixes/src/EaVacationCore.cs --check "node tools/selftest/vacation/run.ts"`):
  2 killed, 0 survived.
- Repro `vacimportdefer-check`: hook and switch read back, waiting imports and counters (`Fixes.VacImportDeferCheck`).
  The live case: a trip to a destination where an accepted opportunity's Sim target lives and is not loaded on arrival.
  Off: the notice at once; on: [9905] +1, then [9906] or [9907], no notice while the description lives.
- Forced repro `vacimportdefer-force`, queue `tools/harness/queues/force-pr1168-1221.json`. The agent step
  `vacimportfix_force` calls EA's `AddOpportunityFromTravel` for the active Sim with the export info `TravelFixup` would
  see: a target id that finds nothing and a living target description with no Sim. Off: EA drops it as a missing target
  and the new would counter [25120] goes up (the test runs read-only with the switch off). On: [9905] goes up and the
  import waits; then the test Sim (made by the setup) is placed and the active Sim must hold the opportunity. `VacImportDeferCheck("result")` writes one line to
  ts3native.log. Built from code, not yet run in game.

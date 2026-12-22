# 5403. Shape guards 1222: firefighter own job, chef notice without household, career dialog owner (2026-12-22)

Status: built from code, NOT RUN in game. Three switches, all default ON (they restore EA's intent). Source
`mods/ts3fixes/src/ShapeGuards1222.cs`, checks `ShapeGuards1222Checks.cs` (`FirefighterOwnJobCheck`,
`ChefNoticeNoHhCheck`, `CareerDialogOwnerCheck`, each `run|result`). No EA tuning value changes, no player orders
overridden, no save format change.

## firefighterownjob (`kFirefighterOwnJob`, 46030-46039)

- [verified, decompiled `FirefighterEmergencySituation.OnSimLotChanged`] when the last firefighter leaves the emergency
  lot, EA calls `ActiveFireFighter.sActiveJob.RestartTimer(kJobTimeOutTime)`: the static "current" job, not the
  situation's own public `Job`.
- [verified, `FireFightingJob.PersistPostLoad`] after a load the static is set only for a job whose map tag is enabled,
  so it can be null (NullReferenceException inside the Sim lot-change event) or another job (earthquake sub-jobs set it
  too): the wrong job's timeout restarts and this one's does not.
- Fix: only on that path, the static points at the situation's own `Job` around EA's body and is put back after.
- Counters: 46030 would, 46031 fixed, 46032 errors, 46033 the static was null (EA would throw).

## chefnoticenohh (`kChefNoticeNoHh`, 46040-46049)

- [verified, decompiled `DeepFryerVegas` / `IceCreamMaker.OnPlacedInWorldHandler`] placing the second of the pair gives
  every Sim on the lot `kDeepFryer_IceCreamMaker_LHP_Bonus` lifetime happiness and one "serious home chefs" notice that
  names `LotCurrent.Household.Name`. On a lot with no household (community lot) that throws right after the first Sim's
  bonus: the others get nothing, no notice or event, and the static `mShowedInitialTNS` stays false, so each later
  placement gives the first Sim the bonus again.
- Fix: on a lot with no household the same body runs, naming the Sim's own household (else the lot). With a household
  EA's body runs unchanged.
- Counters: 46040 would, 46041 fixed, 46042 errors, 46043 Sims given the bonus by the fixed body.

## careerdialogowner (`kCareerDialogOwner`, 46050-46059)

- [verified, decompiled `CareerSelectionModel.ShowCareerSelection`, EP9] for each career location EA sets
  `OwnerDescription = the dialog Sim` on the location's career when it has no valid owner, then clones it at
  `CalculateBoostedStartingLevel()` (degree grade, social networking boost). The location's career is the static
  prototype (`CareerManager.GetStaticCareer`, passed by every rabbit hole to `new CareerLocation`), so the first Sim stays
  its owner and every later Sim's dialog shows starting levels and degree bonuses computed from the first Sim.
- Fix: after `Career.CloneCareerAtNewStartingLevel(int)` (only caller: this dialog) on a static prototype, the
  prototype's owner is cleared again; the clone keeps it, and EA's own null check sets the right Sim next time.
- Counters: 46050 would, 46051 fixed, 46052 errors.

## Proof status

Queue `tools/harness/queues/force-shapeguards-1222.json`, one off/on job per switch:
- `firefighterownjob-force`: a bare emergency situation (Firefighters = the active Sim, Job = its own bare job) and a
  decoy job in the static; `OnSimLotChanged` runs the last-firefighter path. Off: the decoy's timeout alarm is set
  (BROKEN). On: the own job's (FIXED). Alarms removed, static restored.
- `chefnoticenohh-force`: a townie on the farthest community lot, a DeepFryerVegas and an IceCreamMaker bought there; the
  fryer's handler runs with the shown flag cleared. Off: throws, flag unset. On: every Sim gets the bonus, flag set.
  Needs the store objects, else N/A.
- `careerdialogowner-force`: the static Business career gets the active Sim as owner and is cloned at level 1. Off: the
  owner stays on the prototype. On: cleared, the clone keeps the Sim. Owner put back.
Built from code, not yet run in game.

# 3805. Repo man and social worker alarms re-check the active household (hhalarmactive, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hhalarmactive` (tuning `kHhAlarmActive`), default ON (EA intent).
Source `mods/ts3fixes/src/HhAlarmActive.cs`, result line `Fixes.HhAlarmActiveResult result`.

## What EA does

- [verified, decompiled] `Household.SetRepomanRevisitTrigger` (called by `RepomanSituation` for unpaid bills) arms a
  24-hour alarm only `if (IsActive && ...)`; `SetSocialWorkerTrigger` arms the social worker check only `if (... IsActive
  ...)`. Both target the active household.
- On a household switch `PlumbBob.CheckForChangeInActiveHousehold` calls the old household's `ResetSocialWorkerTrigger`,
  but nothing removes the repo man alarm. 24 hours later `TriggerRepoman` calls `Repoman.MakeServiceRequest(mLotHome,
  ...)` with no active test: the repo man comes for the old household, now played by the story, and takes their things.
- If the household moved out meanwhile (`mLotHome` null), `Service.MakeServiceRequest` reads `lot.LotId` and throws inside
  the alarm; `TriggerSocialWorkerForChildAbuse` the same (`MakeServiceRequest(mLotHome, ...)`).

## Fix

- When either alarm fires, EA's own arming test is checked again: the household is active (or no Sim is selected at all,
  a moment between selections) and has a home lot. If not, the service is not requested and the trigger state is
  cleared as EA clears it after firing (`mRepomanTrigger` invalid; EA's `ResetSocialWorkerTrigger`), so the next arming
  works. Otherwise EA's method runs unchanged.
- No player order involved; unpaid bills of the active household still bring the repo man.

## Counters

| Slot | Meaning |
|------|---------|
| 36450 | would: an alarm fired for a household no longer active or with no home (switch off, EA's method run) |
| 36451 | fixed: repo man not sent |
| 36452 | errors |
| 36453 | fixed: social worker check skipped |

## Proof status

Forced repro `hhalarmactive-force`, queue `tools/harness/queues/force-hhalarmactive-1222.json`: EA's private
`TriggerRepoman` (what the alarm calls) on an NPC household; off must request the repo man for that lot (would 36450),
on not (fixed 36451), errors 0; the request is cleared after with EA's `ClearServiceForLot`. The 24-hour wait after a
real switch is not run. Built from code, not yet run in game.

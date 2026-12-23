# 3502. The Business to Political "high" transfer never pays its 500 campaign money (politicalgift, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `politicalgift` (tuning `kPoliticalGift`), default ON: it restores
EA's coded gift. Source `mods/ts3fixes/src/PoliticalGift.cs`, check `Fixes.PoliticalGiftCheck run|result`
(`PoliticalGiftChecks.cs`). Counters 34616-34620 (34621-34623 spare).

## What EA's code does

- [verified, decompiled `Business.TransferToPoliticalCareer.RunEvent`] on Yes: `DoTransfer(c, level)`, then
  `TankPerformanceMetrics(createdSim.OccupationAsCareer)`.
- [verified, decompiled `TransferToPoliticalCareerHigh.TankPerformanceMetrics`] adds
  `kAmountGiftedToSimTransferingToPoliticalCareer` (500) to `CampaignMoneyRaised` only `if (c is Political)` and the
  level has the CampaignMoney metric. (The "low" variant does nothing.)
- [verified, decompiled `CareerEventManager.IsValidToTriggerCareerEvent`, `Career.LeaveJob`,
  `SetupTransferOfOccupation`, `LeaveJobOnExitCheck`, `DoTransferCareer`] career events fire only while the Sim is at
  work. There `LeaveJob(kTransfered)` defers the leave (`mLeaveJobOnExit`); the Political job is made at the end of the
  shift by `DoTransferCareer`. So the gift's `is Political` test always sees the Business job.
- [verified, Careers table] the High card runs at Business levels 6-8 (rolls Political 5-9); Political 5-10 have the
  CampaignMoney metric.

## Fix

Two swaps, installed only when the switch is on at load:
- `TransferToPoliticalCareerHigh.TankPerformanceMetrics`: called with a non-Political career whose pending transfer is
  to Political, it remembers the Sim and the event (EA's body would skip it anyway). Any other call runs EA's body.
- `Career.DoTransferCareer`: runs EA's body; then, for a remembered Sim whose job is now Political, it calls EA's own
  `TankPerformanceMetrics` on that job once. If the transfer did not end in a Political job (no City Hall, the player
  said No to EA's second confirmation), the gift is dropped.

No tuning changes; the 500 is EA's value. The pending gift is not saved: a save between the offer and the end of the
shift loses it (as EA does today).

## Counters

| slot | meaning |
|---|---|
| 34616 | would: gift skipped for a pending Political transfer (runtime switch off) |
| 34617 | gift remembered |
| 34618 | gift applied after the transfer |
| 34619 | dropped (no Political job after the transfer) |
| 34620 | errors |

## Forced repro

`politicalgift-force`, queue `tools/harness/queues/force-politicalgift-1222.json`, agent step `politicalgift_force`
(`ForcePoliticalGiftHandlers.cs`). For an instantiated adult with no job, the step builds a detached Business career
object with the state `SetupTransferOfOccupation` leaves at work (pending Political, Base, level 6), calls EA's real
`TankPerformanceMetrics`, then EA's `DoTransferCareer`; the Sim gets the Political job. Undo quits it and restores
QuitCareers.

- off arm: `verdict: BROKEN`, Political job with 0 campaign money, would 34616 up.
- on arm: `verdict: FIXED`, campaign money >= 500, applied 34618 up.
- errors 34620 stay 0.

## Overlap

No other ts3fixes switch swaps these methods; careertransfergate (docs/3501) hooks the card's `RunEvent` and
`GetNewCareerLevel`, which chain independently. simler90's core and NRaas do not patch them.

## Another save in the same session

A gift still waiting for the end of the workday is dropped when the world is left. Before, an earlier save loaded afterwards could pay it for a later change to Politics without the event. Who quits or travels between the event and the end of that workday does not get the gift, as in the game without the fix. Read in the code, not tried in the game.

# 5002: malebirthrepush, a lost male alien birth is pushed again (2026-12-22)

Status: built from code, not yet run in game. Switch `malebirthrepush` (tuning `kMaleBirthRepush`), **default ON**
(restores EA's intended birth). Counters 43620-43629. Files: `mods/ts3fixes/src/MaleBirthRepush.cs`,
`MaleBirthRepushChecks.cs`, a world-load hook in `UnseenTeleportGoal.cs`, agent step `malebirthrepush_force`, repro
`malebirthrepush-force`, queue `tools/harness/queues/force-malebirthrepush-1222.json`.

## Cause [verified, decompiled 1.67]

- `BuffMalePregnancy.BuffInstanceMalePregnancy.OnTimeOutUpdated`, at timeout <= 1: keeps the timeout at 1, pauses the
  MalePregnancy buff and `AddNext`s `AlienUtils.MaleHaveBabyHome` (result ignored). `BuffManager.UpdateBuffs` skips
  paused buffs, and the pause is saved (`BuffInstance.mTimeoutPaused`), so the birth is pushed exactly once.
- (a) The birth removed before it made a baby (a reset, a cleared queue, a run that returns early): the queue runs
  `Pregnancy.HaveBabyHome.Cleanup`, which, for a man with no newborns, removes the MalePregnancy buff. The pregnancy ends
  with no baby and no message. The lead assumed a stuck buff here; reading `InteractionQueue.RemoveInteraction` /
  `CleanupInteraction` shows the cancel path deletes it instead.
- (b) The birth lost without Cleanup: `AddNext` refused by `InteractionInstance.Test`, an entry dropped by
  `InteractionQueue.OnLoadFixup`, a removal while the Sim has `ExitReason.SuspensionRequested`. The buff then stays
  paused for good: extra weight, pregnant walk, travel greyed out (`TravelUtil`), Murphy beds refused, no baby.
- docs/558 F2 (birthroute) fixed only the female birth; male alien births were left unchanged.

## Fix

Uses EA's own push and never deletes the pregnancy:
- (a) a swap of `Pregnancy.HaveBabyHome.Cleanup`. For a man with no newborns who still has the buff and is not
  destroyed, it runs EA's base Cleanup without the buff removal and unpauses the buff. On the next buff tick, EA's
  `OnTimeOutUpdated` pushes `MaleHaveBabyHome` again. At most 3 tries per Sim per sim-day, then EA's removal, so a birth
  that can never run (no reachable home lot) does not loop.
- (b) an hourly pass, armed at world load when the switch is on. It finds instantiated men with the buff paused at
  timeout <= 1 (the state `OnTimeOutUpdated` leaves) and no birth interaction queued or running (`HaveBabyHome` or its
  continuation `InternalHaveBabyHome`), and unpauses the buff. The timeout test leaves any other pause alone.

The birth is created with `cancellableByPlayer: false`, so no player order changes. Women's births stay with birthroute.

Sibling, not changed here: `PetPregnancy.HaveTheBaby` removes its hourly alarm and ignores `HaveLitter`'s queue result
(only `Continue` re-arms at load). It has no paused-buff marker, so it needs its own design; listed as a lead.

Overlap: `BuffMalePregnancy`, `HaveBabyHome.Cleanup` and `MaleHaveBabyHome` are not in simler90's UPDATE242 method diff.

## Counters

| slot | meaning |
|---|---|
| 43620 | birth recovered (on) |
| 43621 | would: a lost birth seen with the runtime switch off |
| 43622 | errors |
| 43623 | recoveries from Cleanup (a) |
| 43624 | recoveries from the hourly pass (b) |
| 43625 | retry budget spent, EA's removal kept |

## Proof status

Not run in game yet. Forced repro `malebirthrepush-force`:
- An NPC man gets EA's MalePregnancy buff.
- (a) EA's `OnTimeOutUpdated` (timeout set to 0.5) queues the birth, and EA's `CancelInteraction` removes it.
- (b) The buff is paused at timeout 1 with no birth queued, and the hourly pass runs (`reflect_call`).
- Off: (a) buff removed, (b) still paused, would +2, BROKEN. On: both running, fixed +2, FIXED.
- The cleanup removes the buff, then any queued birth.

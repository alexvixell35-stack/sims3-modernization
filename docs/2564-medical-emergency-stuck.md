# 2564. Medical emergency stuck in StartPanic (medicalstuck, situwatch row 7, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `medicalstuck` (tuning `kMedicalStuck`), default ON: a stuck-NPC cleanup
through EA's own exit. It is one more row of the situation state watch (`SituWatch.cs`, docs/964; rule
`SituWatchCore.Decide`, unchanged). Check `Fixes.MedicalStuckCheck run|result` (`MedicalStuckChecks.cs`).

## The bug

- [verified, decompiled `MedicalEmergencySituation`] The constructor sets the static `sEmergencyInProgress = true`;
  only `CleanUp` clears it. `Create` returns null while it is set, so only one medical emergency exists at a time.
- [verified] `StartPanic.Init` cancels the victim's queue and force-pushes `StartPanic.MedicalEmergency` on the victim
  with no callbacks. It sets no alarm, and the root has no `OnReset` override.
- [verified] `mRunning` is set only by `Start()`, which `MedicalEmergency.Run` calls. The 1-minute `GetSickAgainAlarm`
  (DeleteOnReset, on the victim) re-pushes the interaction while `mRunning`, but it first sets `mRunning = false`. Its
  next tick removes itself when `mRunning` is still false.
- So when the first push, or a re-push, is cancelled before it runs, or the victim is reset (which also deletes the
  alarm), nothing moves the situation on:
  - the victim keeps the role, `OnlyAllowedSocial` and the panic broadcaster;
  - EA's success path (`SocialCallback.AfterMedicalAttention`) can't run, because the "Give Medical Attention" test
    needs `Running`;
  - `sEmergencyInProgress` stays true, so no further medical emergency starts until the world reloads.

## Fix (watch row 7)

`StartPanic.Init` is hooked (from `ApplyTuned`, only when `medicalstuck` is on at load) and arms the existing
situwatch alarm. Every `kSituWatchMinutes` (3 sim-min) the watch counts as pending:
- a `MedicalEmergency` queued or running on the victim (`InteractionQueue.HasInteractionOfType`), or
- `mRunning` (the doctor can still treat, and EA's own alarm re-pushes).

After `kNeedTicks` (2) idle ticks in a row, it runs EA's `Exit()`. `CleanUp` then removes the role, the broadcaster,
`OnlyAllowedSocial` and the panickers, and clears `sEmergencyInProgress`.

- EA's own exit only; no career change (`Finish` is not called, so the doctor gets no failure penalty for an emergency
  that never ran).
- A deleted victim is EA's `OnParticipantDeleted` (it exits), so the watch stops.
- Household rule as for every situwatch row: a household, selected or unknown-scope victim stops the watch (6392). The
  victim is picked with `!IsSelectable`, so in practice it is always an NPC.
- Saved situations in StartPanic get a watch at world load (`SituWatchWorldLoad`, as the other rows).
- A case left to EA: `mRunning` true with no alarm left (a reset while the emergency ran). The doctor can still treat
  the victim then, so it counts as pending.

## Counters

| Slot | Meaning |
|------|---------|
| 13540 | stuck medical emergencies exited |
| 6385 / 6386 / 6387 / 6388 / 6392 | situwatch's shared counters: armed, armed at world load, idle ticks, errors, household key Sim |

## Proof status

Not run in game. Offline: build, the situwatch self-check (rule unchanged), and the rows in `MedicalStuckCheck`. Forced
repro to run later: on a community lot, have a Medical Sim (level >= `kMinimumCareerLevelForEmergency`) and an NPC; call
`MedicalEmergencySituation.Create(lot, npc)`, then at once `npc.InteractionQueue.CancelAllInteractions()` (or reset
the NPC) before the push runs. Off: 30 sim-min later the situation is still in `Situation.sAllSituations` and a second
`Create` returns null. On: it exits within about 6-9 sim-min, 13540 counts up, and a second `Create` succeeds.

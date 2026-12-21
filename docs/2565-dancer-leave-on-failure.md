# 2565. Hired dancer never leaves after a stereo failure (dancerleave, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `dancerleave` (tuning `kDancerLeave`), default ON: a stuck-NPC cleanup
through EA's own path. Source `mods/ts3fixes/src/DancerLeave.cs`, check `Fixes.DancerLeaveCheck run|result`
(`DancerLeaveChecks.cs`).

## The bugs

[verified, decompiled `DancerServiceSituation+PerformingChildSituation`]

1. **Stereo failure leaves the dancer in Performing.** `OnStereoTurnOnFailure` shows "CantReachObject" (first dancer)
   and calls `OnFinished`, which only destroys the stereo and stops the watchers. It changes no state. It runs when:
   - the route to the stereo or its turn-on fails;
   - `OnStereoPutDownFailure` finds no stereo on the lot;
   - a helper dancer's `WaitForStereo` times out (`kExtraDancerWaitForStereoTimeout`, 60 min) because the first
     dancer's stereo never came on.

   The only ways out of Performing are the dance's callbacks (`OnDanceFinished` / `OnDanceCancelled`, both ending in
   `ServiceSituation.SetToSocializingState`). The first dancer's `mFinishedAlarm` later calls `OnFinished` again, still
   with no state change; a helper has no alarm. The dancer stays on the lot with the `BeDancer` work motive and the
   service role until the player dismisses or fires them.
2. **Exit() with no return.** In `OnRouteToHostSuccess` (first dancer), when `Worker.TryAddObjectToInventory` of the
   new stereo fails, EA calls `Exit()` and goes on: it arms an AlwaysPersisted `mFinishedAlarm` owned by the exited
   state, then force-pushes `PutDown` of a stereo that the exit's `Dispose` already destroyed (`mStereo` is null by
   then). This is the adoptexit shape (#1185).

## Fix

1. A swap of `OnStereoTurnOnFailure`. After EA's body, while this Performing state is still the live leaf, the hook runs
   EA's `OnDanceFinished(actor, x)`: the same tail EA's `OnDanceCancelled` runs after its own `OnFinished`. EA then:
   - removes the worker's WatchDancer / AskToStop interactions;
   - ends the service through `SetToSocializingState` (EA's leaving message and charge, the same as on every other end
     of a dance, including the player's Ask to Stop);
   - makes the dancer a guest via `SetVisitToSocializing`, who later leaves by EA's visit rules.
2. A swap of `OnRouteToHostSuccess`. For the first dancer with no stereo yet, the hook makes EA's two calls first
   (`CreateObjectOutOfWorld("StereoCheapContemporary", ...StereoCheapDancer)` and `TryAddObjectToInventory`). On failure
   it runs EA's `Exit()` and returns. On success it stores the stereo and EA's body runs, skipping its own creation.

- No teleport and no new leave path; the dancer is a service NPC. Not a fake or a save change (CLAUDE.md, docs/1024).
- Gameplay note: the player pays EA's dancer fee when a failed dancer ends the service, as EA charges on every end of
  the service (finish, Ask to Stop, dismiss).
- Cost: the hooks go in only when the switch is on at load; they run once per dancer.

## Counters

| Slot | Meaning |
|------|---------|
| 13550 | dancer sent to socializing after a stereo failure |
| 13551 | inventory add failed: EA's Exit, then return |
| 13552 | errors (EA's body only) |
| 14410 | would: a stereo failure left a live Performing state (switch off) |
| 14411 | would: EA's inventory-failure Exit ran on (switch off) |

## Proof status

Built from code, not yet run in game. Forced repro `dancerleave-force`, queue
`tools/harness/queues/force-dancerleave-1221.json`: agent step `dancerleave_force` makes EA's first dancer situation,
sets EA's Performing state and calls EA's `OnStereoTurnOnFailure` on it. Off: still Performing, `dancerleave_would`
(14410) counts. On: the service ends, `dancerleave_fixed` (13550) counts, `dancerleave_errors` (13552) stays 0.
`DancerLeaveCheck result` writes these counters to the log.

# 2547. Birthday cake stuck after a refused or aborted age-up (cakeageup, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `cakeageup` (tuning `kCakeAgeUp`), default ON: it restores EA's intended behavior. Source
`mods/ts3fixes/src/CakeAgeUp.cs`, check `Fixes.CakeAgeUpCheck run|result` (`CakeAgeUpChecks.cs`).

## EA bug

- [verified, decompiled `Cake`] `CelebrateBirthday.Run` and `PickBabyOrToddlerForBirthday.Run` call
  `SetPreBirthdaySitution`, which sets the cake's `mBirthdaySim`, then `AgeUp.Execute(..., triggeredByCake: true, ..., ServeCake)`.
  Only `ServeCake` (called by AgeUp through `CallbackOnCompletion` after a successful run) sets `mbIsServed`; only
  `Cake.DoReset` clears `mBirthdaySim` (for an unserved cake).
- [verified] `Have Birthday For` needs `mBirthdaySim == null`, `Grab a Slice` needs `mbIsServed`, and `Clean Up` needs
  the cake spoiled or out of food. A cake with `mBirthdaySim` set and not served cannot be used until it spoils or resets.
- [verified, decompiled `AgeUp.Execute`] Execute returns without queuing an AgeUp and without the callback when the Sim
  is pregnant, a situation refuses (`Situation.CanSimAgeUp`), the Sim has a transform buff (`HasTransformBuff`; 26
  `BuffTransformation` subclasses), or an AgeUp is already queued (the cake's callback is dropped; that AgeUp ages the Sim
  but never serves the cake). `Cake.CanSimAgeUp` checks none of the transform buff, so the candles are blown for nothing.
- [verified, decompiled `AgeUp.Run` / `RunNonPersistable`] the AgeUp returns false without the callback on a travel
  request, a failed privacy check, a pre-empted wait, the outfit builder timeout (`kOutfitBuilderWaitMinutes`) or a failed
  build; a cancelled AgeUp never runs at all.

## Fix

Two swaps (method-body swap with an original stub):

1. `AgeUp.Execute`: after EA's body, for a cake call (`triggeredByCake` with a callback) on a Sim that was instantiated,
   when no AgeUp carrying that callback is in the Sim's queue, every cake on the Sim's lot whose `mBirthdaySim` is that
   Sim and that is not served gets `mBirthdaySim = null`.
2. `AgeUp.Cleanup`: after EA's body, for a cake AgeUp whose Sim did not reach `NewAge`, the same.

`mBirthdaySim = null` on an unserved cake is exactly what EA's own `Cake.DoReset` does. The age-up itself stays EA's: no
age-up is forced, nothing is hidden or greyed out for the player (the transform-buff test in `Cake.CanSimAgeUp` that the
lead proposed is not added, so the Have Birthday choice stays as EA offers it). The Sim's own no-cake aging alarm is
untouched.

- Scope: all Sims (EA bug fix; no teleport, fake or save change).
- Cost: the hooks go in only when the switch is on at load; one lot object query per cake age-up end.
- Unbounded worlds: per-lot work only.

## Counters

| Slot | Meaning |
|------|---------|
| 13470 | cake freed after a refused or dropped age-up (Execute) |
| 13471 | cake freed after an aborted age-up (Cleanup) |
| 13472 | errors |
| 14220 | would: switch off at runtime, a cake that would have been freed is left to EA |

## Proof status

Forced repro `cakeageup-force` (queue `tools/harness/queues/force-cakeageup-1221.json`, save Baseline-BP-Spring).
The agent step `cakeageup_force` reserves a new cake for the active Sim, gives it a transform buff and calls EA's
`AgeUp.Execute` as CelebrateBirthday does. Off: the cake stays reserved and would 14220 counts; on: the reservation is
cleared and 13470 counts; errors 13472 stay 0. Built 2026-12-21 from code, not yet run in game.

Other cases, by hand:
- refused: add `BuffNames.Pinkified` (any transform buff) to a child who is due, push `CelebrateBirthday` on a cake.
  Off: the cake keeps `mBirthdaySim` = child, not served, age unchanged (`CakeAgeUpCheck run` counts 1 waiting cake);
  on: 13470 counts 1 and the waiting count is 0, Have Birthday For is offered again.
- aborted: set `AgingManager.kOutfitBuilderWaitMinutes = 0` by reflection so `RunNonPersistable` aborts, run a cake
  birthday. Off: stuck cake; on: 13471 counts 1.

## Overlap

A third-party core mod changes branches in `AgeUp.Execute` (IL patch); our swap wraps whatever body is there and adds
nothing inside it. NRaas ErrorTrap clears `mBirthdaySim` only when it names a destroyed Sim. `ageuplock` (docs/2548)
also swaps `AgeUp.Cleanup`; the two hooks chain (different hook classes).

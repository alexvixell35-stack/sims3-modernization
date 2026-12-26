# 2543. Party guest food orphaned when the trip is cancelled (guestfoodleak, 2026-12-21)

Status: built from code, the corrected build is NOT RUN in game. Switch `guestfoodleak` (tuning `kGuestFoodLeak`), default off. Source
`mods/ts3fixes/src/GuestFoodLeak.cs` (called from the existing `InteractionInstance.Cleanup` swap in `Batch592Logic.cs`),
check `Fixes.GuestFoodLeakCheck run|result` (`GuestFoodLeakChecks.cs`).

## The leak

- [verified, decompiled `HouseParty.PushComeToParty`] When `ShouldGuestBringFood` passes (more often with a Party Animal
  host or the Blizzard buff), EA makes the meal at push time with `Recipe.CreateRandomFood` (a finished group meal, out of
  the world) and passes it in a `TakeFoodToLot.Definition` forced on the guest.
- [verified, `TakeFoodToLot`] `Run` is the only place that disposes of the food: it puts it down on the party lot, or ends
  with `DestroyObject(foodContainer)`. The interaction has no `Cleanup` override and no cancel path.
- [verified, `InteractionQueue.RemoveInteraction` / `CleanupInteraction`, `ResetQueue`] A trip removed before `Run` ends
  with the food (cancelled by `AllHostsHaveLeft`'s go-home push, the player, a failed Test, a re-push after a route failure,
  a Sim reset) gets only `CallCallbackOnFailure` and `Cleanup`. The meal stays out of the world with nothing pointing at it.

Effect [inferred]: one orphaned out-of-world meal object per cancelled food trip; a slow object leak, not visible in game.

## Fix

After EA's `InteractionInstance.Cleanup` (the cleanupvfx swap, shared like alarmteardown2, no second swap on this hot
method), for a `TakeFoodToLot` only: its `FoodToBring` is destroyed with EA's own `DestroyObject` (the end `Run` gives food
it did not deliver) when the food still exists, is not in the world, not in an inventory, not parented (carried), and no
other queued interaction of the Sim uses the same definition.

- "Not in the world" is read from the position: EA sets the `InWorld` flag on every new object and only `RemoveFromWorld`
  clears it, so a meal made at `Vector3.OutOfWorld` still says `InWorld` (EA asks both in `Bill` and `Cabinetry`). The first
  build asked the flag alone and never saw the case (forced run of 2026-12-26, switch off: would 0).
- Delivered or dropped food is in the world and is never touched; food Run already destroyed is skipped.
- A suspended interaction gets no `Cleanup` (EA), so a trip that can resume keeps its food.
- Every Sim; nothing is moved or skipped, and no player order is changed (the cancel has already happened).
- Cost: one type test per interaction cleanup, behind a static bool read once at load.
- Default off: EA's code has no cancel-time disposal at all, so this adds a cleanup point EA never wrote, on a method every
  interaction passes through. It stays off until a run shows no side effect.
- Needs the cleanupvfx swap (installed at load unless `InteractionInstance.mVfxs` is missing; the log says so if not).

## Counters

| Slot | Meaning |
|------|---------|
| 13425 | undelivered food destroyed |
| 13426 | kept: the same definition is still queued |
| 13427 | errors |
| 14180 | would destroy: the switch was off at run time (hook in from load), EA's end kept |

## Proof status

Built from code; the fixed build has not run in game yet. Offline: build and the repo self-checks. Forced repro `guestfoodleak-force`, queue
`tools/harness/queues/force-guestfoodleak-1221.json` (package built with `--on kGuestFoodLeak`). The agent step
`guestfoodleak_force` makes EA's group meal and trip for an NPC guest and removes the trip before Run, off then on.
Off: the meal stays out of the world and `guestfoodleak_would` (14180) counts. On: the meal is destroyed, `guestfoodleak_fixed`
(13425) counts and `guestfoodleak_errors` (13427) stays 0. The `GuestFoodLeakCheck result` line goes to ts3native.log.

## Overlap

None found in the repo, NRaas or simler90 (TakeFoodToLot appears only in the autonomy CSVs).

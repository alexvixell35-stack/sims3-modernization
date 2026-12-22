# 5601: petsleepnear, a cat's or dog's "sleep near a loved Sim's bed" favourite (2026-12-22)

Built from decompiled code, not yet run in game. Switch `petsleepnear` (tuning `kPetSleepNear`), default ON: it restores EA's intended behavior. Counters 47210-47212.

## 1. Cause [verified, decompiled]

`PetManager.CheckForChangeOfFavoriteSleepingSpot(obj, pos)` runs after a pet sleeps. Callers pass the object slept on (`PetBed`, `SleepAndNapOnObject` for a sofa or Sim bed) with `Vector3.Invalid`, or `null` with the floor position. For cats and dogs EA rolls a weighted case (`kDogFavoriteSleepingSpotWeights`, shipped 1, 5, 3; `kCatFavoriteSleepingSpotWeights`, shipped 2, 4, 4; Loyal pets add `kFavoriteSleepingSpotWeightNearHighRelSimIfLoyal`, shipped 1, to case 1):

- 0: the spot just used becomes the favourite, but an object only if it is on the home lot.
- 1: "near a loved Sim's bed": a household Sim with liking above `kLikingThresholdToConsiderSleepingNearBed` and a bed on the home lot; EA calls `ChangeSleepingSpot(obj, bed.Position)`.
- 2: no change.

`ChangeSleepingSpot` keeps `obj` whenever it is not null and sets the position to invalid. So case 1 only forms its bed spot after a floor nap. After any object sleep it makes that object the favourite, with no home-lot test (case 0 has one): a pet bed on a friend's lot or in a park. The home bed loses its favourite score (`kFavoriteSleepingSpotScoreMultiplier`), and `PetBed.DefendBed` / `PetHouse.ProtectHouse` guard the foreign object. Case 1 is the most common one: 5 in 9 rolls for a dog, 6 in 10 for a Loyal dog, 4 in 10 for a cat. It needs a household Sim with liking above 50 (`kLikingThresholdToConsiderSleepingNearBed`, shipped). `FavoriteSleepingSpotPosition` is read by `PetSurfacePosture` and the pet sleep code in `Sim`, so the bed spot is a live feature.

## 2. Fix

PetFix's `PfSpotHook` (docs/2038, horsesleepspot) already swaps the method at every load. `PfSpotOwn` now hands cats and dogs to `PsnOwn` (PetSleepNear.cs): EA's body with the same rolls in the same order, except that case 1 calls `ChangeSleepingSpot(null, bedPos)`. Horses keep horsesleepspot's path; other species keep EA's. An error falls back to EA's original. No tuning value changes. All households (an EA bug fix; no teleport, nothing new in the save).

## 3. Counters and check

- 47210 fixed: case 1 set the bed position after an object sleep.
- 47211 would: switch off, the object slept on became the favourite in case 1.
- 47212 errors.

`Fixes.PetSleepNearCheck run|result` (pure rows plus counters; `result` writes `petsleepnear result (switch on|off): would 47211=, fixed 47210=, errors 47212=`).

## 4. Forced repro

`petsleepnear-force`, queue `tools/harness/queues/force-petsleepnear-1222.json`, agent step `petsleepnear_force`: a cat or dog in a household with a Sim whose bed is on the home lot; that Sim's liking with the pet set to 80; EA's method is called with an object on a community lot (case 0 refuses it, case 2 does nothing) until the favourite changes, so the change is case 1. Off: the community object (BROKEN). On: a bed position (FIXED). Liking and favourite are put back. Needs a save with such a household.

## 5. Siblings

None: `CheckForChangeOfFavoriteSleepingSpot` is the only caller of `ChangeSleepingSpot` that passes both an object and a position. The horse branch is horsesleepspot's (docs/2038). No simler90 core patch on this method.

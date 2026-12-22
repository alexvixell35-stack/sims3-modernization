# 5600: strayemptypick, the hourly stray visit no longer kills its own alarm (2026-12-22)

Built from decompiled code. One game run so far (2026-12-22): the forced trigger stopped with an exception of our own hook's making (section 2), no arm ran. Switch `strayemptypick` (tuning `kStrayEmptyPick`), default ON: it restores EA's intended behavior. Counters 47200-47202.

## 1. Cause [verified, decompiled]

- `StrayPets.StrayPetHelper` is the repeating "Stray Pet Alarm" (every sim hour, `AddAlarmRepeating`). It picks a lot (the active home, or a random lot) and calls `GetStrayForLot(lot, out visitLength)`.
- On a residential lot with a household, `GetStrayForLot` sorts every free (not instantiated) stray by its liking with each household member: high (`>= kActiveHouseholdVisitLTRThreshold`, 25), low (`<= kActiveHouseholdVisitLowLTRThreshold`, -50), else rest.
- High non-empty and the `kActiveHouseholdVisitChanceHighLTR` roll passes: a high stray. Otherwise high joins rest, low joins rest only on the `kActiveHouseholdVisitChanceIncludeLowLTR` roll (0.25), and EA returns `RandomUtil.GetRandomObjectFromList(rest)`.
- When every free stray is low (a household that mistreated all of them), rest is empty on 75 % of calls and the pick throws `ArgumentException("The list is empty.")`.
- `AlarmManager` (the timer loop) catches a callback's exception and removes the alarm if it repeats. No stray visits any lot until the next world load.

The other two random picks in `GetStrayForLot` are guarded (`strayPets.Count == 0` returns null; the gnome list is tested), so the empty rest list is the only throw the method's own code makes.

## 2. Fix

`ScGateHook.StrayHook` (straycap, docs/2051) already swaps `GetStrayForLot` at every load. It now calls `SepPick` (StrayEmptyPick.cs) instead of `StrayOrig`: EA's body runs unchanged, and an `ArgumentException` with EA's empty-list message becomes `null`, which is EA's own "no visit this hour" answer. Any other exception goes on to the caller as before. No second swap; the switch is read on each call, so it can be flipped at runtime. The v0.3.6 body of `StrayHook` stays as `StrayHook_v036` (docs/1021).

The first game run (2026-12-22) ended in `ExecutionEngineException: Internal error occurred.`, raised at the `throw;` of `SepPick` with the switch off. Cause: `SepPick` had a small `try` block inside its `catch`, before the `throw;`. [verified, docs/data/mint-opcode-spec.csv `leave`] the game's Mono clears the pending exception on any `leave` inside the running catch handler, so the later `rethrow` has no exception to raise and Mono raises that one instead. It is a managed exception, not a process crash, and only the switch-off path was hit; the switch-on path returns before the `throw;`. The test for the empty pick now sits in its own method (`SepSwallow`), so `throw;` passes EA's own exception on. `tools/static/rethrow-after-try.ast-grep.yml` finds this shape.

All households: it only stops a throw. Nothing in tuning changes; the low strays still come on the 25 % roll as EA wrote.

## 3. Counters and check

- 47200 fixed: an empty pick returned no visit (switch on).
- 47201 would: switch off, EA threw (the alarm is gone).
- 47202 errors.

`Fixes.StrayEmptyPickCheck run|result`: pure rows (EA's message is caught, other exceptions are not) and the counters; `result` writes `strayemptypick result (switch on|off): would 47201=, fixed 47200=, errors 47202=` to the log.

## 4. Forced repro

`strayemptypick-force` (tools/harness/repros.json), queue `tools/harness/queues/force-strayemptypick-1222.json`. Agent step `strayemptypick_force` (ForceStrayEmptyPickHandlers.cs): every free stray gets liking -60 with every active household member (a stray cat is made with EA's `StrayCatCreator` if the pools are empty), EA's `GetStrayForLot` runs 40 times on the home lot, and all likings are put back. Off: EA throws on about 30 calls (BROKEN, would >= 1). On: no throw (FIXED, fixed >= 1). Errors 0.

## 5. Siblings (same shape: a random pick from a local list that can be empty)

- `StoryProgression.AddHorse.Execute`: a random `IBoxStall` from the home lot with no count test. The stall count is tested when the story action is created, and the action runs within a few `Sleep(0)` frames, so the list is empty only if a stall is sold in that window. Not fixed; follow-up only.
- `AddHorse.Execute`: a random teen-or-older household member when no one has Riding. A household always has a teen or older member, so it cannot be empty. (The list also takes adult horses, so the riding skill can go to a horse and then nobody; listed as a follow-up, not a crash.)
- `StrayPets.StrayPetHelper` (all lots) and `PetAdoption` (species list) cannot be empty in practice.

## 6. Overlap

No simler90 core patch on `GetStrayForLot` (docs/data/ilpatch-convert.csv). PR #1128 (straycap follow-up) changes the same `StrayHook` line and adds the same `StrayHook_v036`; a merge keeps both changes (`SepPick` call plus #1128's `ScStrayMay(d, on)`).

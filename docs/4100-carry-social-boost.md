# 4100: the carry "socialize with the carried Sim" bonus leaks and doubles (carryboostexit, carryboostonce)

Status: built from code 2026-12-22, **not yet run in game**. Switches `carryboostexit` and `carryboostonce` (tunings `kCarryBoostExit`, `kCarryBoostOnce`), both **default ON**. Counters 38200-38205 (block 38200-38209, `kCounterSlots` 38260). Forced repro `carryboost-force`, queue `tools/harness/queues/force-carryboost-1222.json`.

## 1. EA code [verified, decompiled]

- `CarryingChildPosture.AddSocialBoost` adds the tuned `CarriedChildAutonomyBoost` (100; tuning comment: "the bonus to give interactions with the child a Sim **is carrying**") to the parent's `SocialComponent` short-term desire for the child. `AddShortTermDesireToSocializeWith` adds to the stored value; `SocialComponent.ScoreSocialsOnSims` adds the stored value to every social score with that Sim.
- `RemoveSocialBoost` runs only in EA's floor put-down (`ChildUtils` PutDown), `ExitPostureViaCurrentInteraction` (potty chair, playground ride) and the walker, playpen, swing and high-chair put-ins.
- `Crib+PutCarriedChildInCrib` (the most common put-down) ends the carry with `Actor.Posture = Actor.Standing`; so do the rabbit-hole and tower carry-ins, and a reset (`Sim.DoReset` sets the posture to Standing). None removes the bonus. The parent keeps it, and the next pick-up adds to it: 200, 400, 600 and so on.
- `ChildUtils.StartCarry` calls `AddSocialBoost()` twice in a row (one call before and one after `DisableDynamicFootprint`), so the tuned 100 acts as 200 per pick-up. `AddSocialBoost` has no other caller. The pet path (`Sim+PickUpPet`) adds `CarriedPetAutonomyBoost` once.
- Pets: `CarryingPetPosture.RemoveSocialBoost` is called only from its `ExitPostureViaCurrentInteraction`, which nothing calls. `Sim+PutDownPet` sets Standing, so every carried pet leaves a permanent +100.
- `Sim.Posture`'s setter calls `OnExitPosture` on every posture it leaves (not on a compatible posture stacked on top), so `OnExitPosture` is the one place every carry end passes through.

## 2. Fix

- `carryboostexit`: after EA's `CarryingChildPosture.OnExitPosture` / `CarryingPetPosture.OnExitPosture`, EA's own `RemoveSocialBoost` runs when the bonus is still there. After EA's own put-downs it is already gone, so nothing changes for them.
- `carryboostonce`: the second `AddSocialBoost` on the same posture instance (StartCarry's back-to-back pair) is skipped, so the tuned value applies. This restores the tuned value; no tuning value is changed.

Gameplay difference: after a crib put-down or a pet put-down the carrier no longer favours socials with that child or pet; while carrying, the child bonus is 100 (tuned) instead of 200. Scoring only: no teleport, fake or save change (the dictionary is not saved), so it applies to every Sim, household included (docs/1024).

Hooks go in only when the switch is on at load; with a runtime switch off, the hooks count the would-fix case and keep EA's result.

Counters: 38200 exit leaks removed (child), 38201 (pet), 38202 second add skipped, 38203 would (exit leak, switch off), 38204 would (second add, switch off), 38205 errors. Check: `CarryBoostCheck run|result`.

## 3. Forced repro

`carryboost-force`: the force step runs EA's own calls in EA's order on a real NPC carrier: `new CarryingChildPosture`, `AddSocialBoost` twice (StartCarry), `OnExitPosture` (the crib put-down's posture change); then `new CarryingPetPosture`, `AddSocialBoost` (PickUpPet), `OnExitPosture` (PutDownPet). It reads the carrier's short-term desire after each step and removes the entries at the end. Off: carry 200, 200 left after exit, pet 100 left (BROKEN, would 38203/38204). On: carry 100, 0 left, pet 0 (FIXED, 38200-38202). The age of the carried Sim is not read by any of these methods; the step prefers a real baby or toddler and a real pet when the world has them.

## 4. Siblings checked

- `BuffHaunted`, `InviteToLotSituation`, `HostedSituation`, `VisitSituation`: each add has a matching remove on its own end path. Not bugs.
- `BuffBetrayed`: removed per relation on the buff's end. Not a bug.
- Leads not built here (docs/4100 is the carry part of the 2026-12-22 baby/toddler sweep): the reset-during-carry footprint (A3) and the crib use list after a reset (A1) are not bugs, because a Sim reset also resets its posture's container (the child, or the crib) and `Sim.DoReset` turns the dynamic footprint back on.

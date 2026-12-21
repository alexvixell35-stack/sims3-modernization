# 2516. A child who aged up before the social worker's visit is still taken (socialteen, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `socialteen` (tuning `kSocialTeen`), default ON (it restores EA's
intended behavior). Source `mods/ts3fixes/src/SocialTeen.cs`, check `Fixes.SocialTeenCheck run|result`
(`SocialTeenChecks.cs`). Counters 13300-13303 (13304-13309 spare).

## Cause [verified, decompiled]

- When the visit starts, the household's children go into `mChildAndBelowSims` and are copied into `mSimsToCollect`
  (pets too when they are taken).
- On arrival `VerifyChildren` drops every Sim that is no longer `ChildOrBelow`, but only from `mChildAndBelowSims`.
  `mSimsToCollect` keeps them.
- `ScoldAdultAndStartGrabbingKids` then moves everyone in `mSimsToCollect` to a new household
  (`ShiftKidsToNewHouseholds`), and `GrabKidsRegularRouting` puts a Sim that is not a dependent (`IsADependent`:
  `ChildOrBelow`) into `mKidsToBeDestroyed`.
- This happens whenever another child is still taken, or the pets are (`mTakeHouseholdPets`).
- In game: a family that bakes a birthday cake for the older child before the visit still loses that teen. (The cake
  path is the AgeUp interaction, which does not read the AgingManager list EA freezes for the visit [inferred from the
  code path, not run].)

## Fix

- After EA's `VerifyChildren`, every human it dropped (no longer `ChildOrBelow`) also leaves `mSimsToCollect`: the
  test EA's own method makes, applied to the list it forgot.
- That teen is no longer being collected, so EA's freeze for the visit (`WaitToRoute`:
  `AgingState.DeathTransitionStarted`) no longer applies to him: he goes back to EA's
  `AgingManager.AddSimDescription` (valid, living, `AgingEnabled` only).
- If that empties the list while EA still means to take kids or pets, `VerifyChildren` answers false: EA's own
  "nothing to collect" path (Leave), never a grab from an empty list.
- Applies to every household (an EA bug fix). No Sim is moved by us and no player order is touched. The hook goes in
  only when the switch is on at load.

## Forced repro (not run yet)

Played household with two children, one of them neglected:
1. `SocialWorkerChildAbuse.Instance.MakeServiceRequest(home, true, Invalid)`.
2. While the situation is in `WaitToRoute`, age the other child to teen (AgeUp, or
   `AgingManager.AgeTransitionWithoutCake`). `SocialTeenCheck run`: 1 aged-up Sim on a collect list.
3. Advance past arrival. Off arm: the teen's SimDescription ends up in the new household (or his Sim destroyed). On
   arm: the teen stays home, counter 13300 = 1, 13301 = 1.

Committed proof: repro `socialteen-force`, queue `tools/harness/queues/force-socialteen-1221.json`.
The agent step `socialteen_force` starts EA's targeted social-worker visit for an NPC child and an NPC teen, then
runs EA's `VerifyChildren`. Counters: would 14300 (switch off, teen kept on the collect list), fixed 13300 (13301
aging back, 13302 leave), errors 13303. Built from code, not yet run in game.

## Notes

- Related: `takenaging` (docs/2514) gives the Sims that are taken back to AgingManager when the visit ends.
- No overlap found in the repo, NRaas or the simler90 method list.

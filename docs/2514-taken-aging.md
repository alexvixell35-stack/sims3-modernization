# 2514. Children and pets taken by the social worker never age again (takenaging, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `takenaging` (tuning `kTakenAging`), default ON (it restores EA's
intended behavior). Source `mods/ts3fixes/src/TakenAging.cs`, check `Fixes.TakenAgingCheck run|result`
(`TakenAgingChecks.cs`). Counters 13280-13282 (13283-13289 spare).

## Cause [verified, decompiled]

- `SocialWorkerChildAbuseSituation.WaitToRoute.Init` calls `AgingState.DeathTransitionStarted()` on every Sim in
  `mSimsToCollect`. That is `CancelAgingAlarmsForSim` plus `AgingManager.RemoveSimDescription`, so nobody ages during
  the visit. It is the only caller in the game.
- Nothing in the situation puts them back. Taken children live on in a new town household
  (`MoveSimDescriptionToNewHousehold`, `household.Add`); pets go back to the adoption pool (`PutPetBackToPool`).
- Re-adding happens only through `SimDescription.PushAgingEnabledToAgingManager`, which does nothing once
  `mbAgingEnabledPushedToAgingManager` is true (it stays true for the session; its callers are Bin move-in, import and
  Urnstone). `AgingManager.AgingStates` is saved, so the removal lasts.
- Children who in the end are not taken (visit cut short, a child aged up before the visit) stay home frozen the same
  way.
- In game: a taken child stays a child in its new family; a neglected pet stays a puppy or kitten, even after someone
  adopts it.

## Fix

- EA's freeze during the visit stays (its evident intent: nobody ages while being collected).
- A hook on `WaitToRoute.Init` records the Sims EA freezes. A hook on the situation's `CleanUp` (EA's body runs first)
  gives each of them, plus the Sims still in the situation's lists (`mSimsToCollect`, `mChildAndBelowSims`, `mPetSims`,
  `mKidsToBeDestroyed`, `mKidsWhoWereMoved`; this covers visits under way when the game was saved), back to EA's
  `AgingManager.AddSimDescription`, which returns at once for a Sim already listed.
- Only valid, living descriptions with `AgingEnabled` set are added; a household with aging off stays as it is.
- No Sim is moved and no player order is touched. The hooks go in only when the switch is on at load.
- Not covered: Sims frozen by visits that ended before this fix was installed (no way to tell them from other Sims
  kept out of AgingManager). `TakenAgingCheck run` counts them.

## Overlap

simler90's core mod IL-patches `AgingState.DeathTransitionStarted` to drop the `RemoveSimDescription` call
(docs/data/mod-method-diff.csv). With it installed nobody is removed and this fix adds nothing. Different method, no
stacking, no code taken from it.

## Forced repro (not run yet)

Played household with a child and a pet:
1. Set the child's motives below `IsChildBelowSocialWorkerThresholds`, then
   `SocialWorkerChildAbuse.Instance.MakeServiceRequest(home, true, Invalid)`.
2. Let the visit finish.
3. `TakenAgingCheck run`: off arm, the moved child and pet are counted as frozen (not in `AgingManager.AgingStates`);
   on arm, 0 and counter 13280 >= 2.

Committed proof: repro `takenaging-force`, queue `tools/harness/queues/force-takenaging-1221.json`.
The agent step `takenaging_force` starts EA's targeted social-worker visit for an NPC child (EA freezes the child),
ends it, and checks AgingManager. Counters: would 14280 (switch off, child left out), fixed 13280, errors 13282.
Built from code, not yet run in game.

## Notes

- Per-visit work only. Related: `socialteen` (docs/2516) keeps a child who aged up before the visit at home and gives
  it back to AgingManager at once.

# 2345: beekeeping box stays "under attack" after the attacked Sim leaves (beeattackstale)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switches `beeattackstale` (non-household) and `beeattackstalehh` (boxes on the active household's home lot, household and unknown-scope Sims), tunings `kBeeAttackStale` / `kBeeAttackStaleHousehold`. Counters 12700-12704, in the angles-E block 12700-12759 reserved by hand (`kCounterSlots` 12760). Found by the angles-E sweep of 2026-12-21 (Sim-typed claim fields read by a Test, shape `sim-alarm-only-release`).

## 1. EA code [verified, decompiled]

- When the bees attack the Sim using the box, `BeekeepingBox` stores that Sim in `mCurrentAttackTarget` (a saved field). It then arms a repeating `CheckForBeeAttackEnding` alarm on the Sim (`actor.AddAlarmRepeating`, AlwaysPersisted).
- Only that alarm sets the field back to null, once the Bee Attack buff is gone.
- The Tests of Feed, Clean, Harvest and Smoke Out return false while the field is set.
- A Sim's alarms are removed when the Sim is disposed (`AlarmManager.OnDispose`). If the attacked Sim leaves the world during the attack (a visitor going home, a Sim moved out), the field keeps the disposed Sim for good:
  - the box refuses all four interactions;
  - the box's own `DoReset` calls `mCurrentAttackTarget.InteractionQueue.CancelAllInteractions()`, and `Sim.Dispose` sets that queue to null, so a reset throws instead of freeing the box.

EA's evident intent: the box is locked only while the attack lasts. A Sim that is no longer in the world is not being attacked.

## 2. Fix

A shared helper runs before each of the four Tests and before `DoReset`. When the stored Sim has been destroyed or disposed (`HasBeenDestroyed`, or no interaction queue), it does what EA's alarm does on release:

- stops the attack effect (`BeeAttackVfxCleanup`);
- sets the field to null.

A live attack is left to EA's alarm. The field is saved box data, so a box on the active household's home lot, or a household or unknown-scope Sim, needs `beeattackstalehh`. With only `beeattackstale` on, those cases are counted (12702) and left to EA.

Counters:

- 12700 stale targets released (NPC), 12701 released (household);
- 12702 household left to EA;
- 12703 stale targets seen with both switches off;
- 12704 errors.

Check: `BeeAttackStaleCheck run|result` gives decision rows with controls, off BROKEN / on FIXED, and a live count of boxes holding a stale target. It is exempt from a forced repro in `fix-repro-check`, because the attacked Sim has to leave the world during an attack.

## 3. Siblings

A rule for "object field = Sim, released only by an alarm registered on that Sim" found 6 hits in all decompiled gameplay code. Only `BeekeepingBox` is a claim read by a Test. The rest (`RockingChair` sore buff, `SimScriptAdaptor`, `VisualStateChange`, `DetonatedObjectRestorer`, `BuffDrowning`) are callbacks with no refusal.

**Default ON (2026-12-21).** `beeattackstale`, `beeattackstalehh` now default to ON (`kBeeAttackStale`, `kBeeAttackStaleHousehold` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.

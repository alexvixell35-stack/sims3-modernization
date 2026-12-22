# 4204: one Buffs Changed alarm per Sim per tick for buff refreshes (buffrefreshfold)

2026-12-22. Built from decompiled code, not yet run in game. Switch `buffrefreshfold` (tuning `kBuffRefreshFold`, ON by default,
performance improvement), file `mods/ts3fixes/src/BuffRefreshFold.cs`, counters 38840-38842, repro `buffrefreshfold-force`,
queue `tools/harness/queues/force-buffrefreshfold-1222.json`.

## Cause [verified, decompiled Buff]

- `Buff.OnReAddition` (refresh of a buff the Sim already has) posts
  `AlarmManager.Global.AddAlarm(0, bm.OnBuffsChanged, "Tick Delay Buffs Changed")` whenever the refresh extends the timeout
  or adds a pause.
- Broadcasters refresh every pulse on every Sim in range (EnjoyingMusic, CozyFire, IncenseHolder, Disgusted), so one Sim can
  stack several 0 s global alarms in one tick, and each one raises `BuffManager.BuffsChanged` (the UI buff event) again.
- 20 buff classes override `OnReAddition`; 12 of them call `base.OnReAddition`, so they post the same way.

## Fix

- `Buff.OnReAddition` runs EA's body line for line, except for the alarm post. When an alarm for that `BuffManager` was
  posted in the same sim tick and has not fired yet, the refresh does not post another one. The pending alarm still raises
  the event once, after all the refreshes.
- A pending entry from an earlier tick never folds, so an alarm lost to a Sim reset (`DeleteOnReset`) cannot block later ones.
  Entries are cleared when the alarm fires and at world quit.
- No gameplay change: timeout, origin and pause are EA's. The UI sees one buff event instead of several in that tick;
  buffgridtick (docs/1040) folds the selected Sim's rebuild after it and is unaffected.
- Not done (lead C3, part 2): `BuffManager.AddBuff` clones the new buff before the refresh path throws the clone away. This
  needs an `AddBuff` rewrite and is left to the BuffManager allocation work.

## Hooks

`Buff.OnReAddition(BuffManager, BuffInstance, BuffInstance, BuffNames, Origin, bool)`, swapped only when on at load, with a
stub (swap-stack-audit row). It chains with the overrides' hooks (BuffSoaked, docs/594b).

## Counters

| slot | meaning |
|---|---|
| 38840 | alarms folded |
| 38841 | errors |
| 38842 | would: an alarm that would fold was posted with the runtime switch off |

## Repro (forced)

`buffrefreshfold-force`: an NPC gets EA's Disgusted buff. The force step then refreshes it 3 times in one call through EA's own
`BuffManager.AddElement`, cutting the timeout back by 1 minute before each refresh so that EA extends it. Off: BROKEN (would
38842 +2). On: FIXED (fixed 38840 +2). Errors 0. The buff is removed in cleanup.

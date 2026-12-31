# docs/2288: a celebrity's free gifts never come in short sessions (`freegiftkeep`)

ts3fixes `FreeGiftKeep.cs`, switch `freegiftkeep` / `kFreeGiftKeep`, on by default.

## What happens

A celebrity of the played household has a chance of a free gift each time a repeating alarm runs out. The alarm is saved
(`AlarmType.AlwaysPersisted`), but every load starts it again with the full period.

- [verified, decompiled] At a load `Sim.PostWorldLoadInit` calls `OnBecameSelectable` for each household Sim. That reaches
  `CelebrityManager.OnOwnerSelectabilityChanged`, then `UpdateFreeStuffAlarm`, which removes the alarm and adds a new one.
- [verified, decompiled] The opportunity call of the same class has a test for an alarm that is already there. The gift alarm has none.
- [verified, in game] A level 2 celebrity had 10 hours left at the save and 84 after the load.

A player whose sessions are shorter than the period never gets a gift.

## The fix

`OnOwnerSelectabilityChanged` still runs as EA wrote it. When an alarm was there before, the new one gets the time that the old one had left.
A Sim who becomes selectable for the first time, and a change of the celebrity level, start a full period as before.

## Test

Repro `freegiftkeep-force` (`Baseline-BP-Spring`, Steam 1.67): 10 hours left, save, load with the switch off, load with the switch on.

| Switch | Hours left after the load | Verdict |
|---|---|---|
| off | 84.0 | `verdict: BROKEN` |
| on | 10.0 | `verdict: FIXED` |

The gift itself was not waited for. `reflect_call Ts3Fixes.Fixes.FreeGiftHours` gives the hours left for the selected Sim.

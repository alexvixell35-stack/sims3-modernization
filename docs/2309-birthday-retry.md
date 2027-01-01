# 2309. A birthday that comes while the Sim is busy is lost after a load with NRaas Overwatch

Switch `birthdayretry`, on by default. Code: `mods/ts3fixes/src/BirthdayRetry.cs`. Seen with NRaas Overwatch v123; the same code is still in
NRaas's master branch.

## What the player sees

A Sim's birthday comes while the Sim cannot age, for example in an interaction that forbids it. The Sim stays at the old age and does not try
again until the save is loaded once more.

## Cause

The game gives each Sim a repeating alarm: at the birthday it fires, and when the Sim is busy it fires again 15 sim minutes later.

At each load Overwatch's `CleanupAging` removes that alarm and sets a new one for the same time, but as a one-time alarm. It fires once. When
the Sim is busy at that moment, `AgeTransitionWithoutCakeCallback` counts on the next round, and there is none.

## Fix

Before the game's own callback runs, the fix looks at the alarm. A repeating alarm still has time left while its callback runs; a one-time alarm
is gone. In that case the fix sets a repeating alarm of 15 sim minutes, as the game itself does, and stores it in the Sim's ageing state. When the
Sim ages, the game removes it as always. With the game's own alarm the fix does nothing.

Elders are left out (they have another alarm), and so is a game with ageing switched off.

`ageuprecheck` (pull request 1237) hooks the same method. Both call the game's body, and they look at different things.

## Test

`birthdayretry-force`, Steam 1.67, Overwatch 123 and simler90's core loaded. Real save and load, no faked alarm.

| step | without | with `birthdayretry` |
|---|---|---|
| after save and load | the alarm is one-time | the alarm is one-time |
| the birthday comes while the Sim is busy | no alarm left, still a young adult | repeating alarm, next try in 15 sim minutes |
| the Sim is free again | still a young adult | after one more save and load (the new alarm is saved too): adult |

Not tested: a game without Overwatch, where the alarm stays the game's own and the fix has nothing to do.

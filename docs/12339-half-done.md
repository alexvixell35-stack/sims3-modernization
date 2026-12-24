# Work left half done: karaoke upgrade, started picture, bot making station, routine machine

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/HalfDone.cs`, checks `HalfDoneChecks.cs`, repros
`ForceHalfDoneHandlers.cs`, queue `halfdone-1223`. No tuning value changes. Counters are would / fixed / errors.

| Switch | Default | Counters | What |
|---|---|---|---|
| `karaokeupgrade` | off | 117591 / 117592 / 117593 | the synthesizer upgrade starts with its own numbers |
| `paintingstuck` | on | 117594 / 117595 / 117596 | a started picture is measured with its own stored times (counts every look) |
| `botstationoff` | on | 117597 / 117598 / 117599 | a cancelled nanite or trait chip switches the station off |
| `routineupgrade` | on | 117600 / 117601 / 117602 | a cancelled upgrade does not break the Store's routine machine |

## karaokeupgrade
`UpgradeKaraokeMachineSingingSynthesizer` hands `kUpgradeTuningSingingSynth` to `ConfigureStages` and `StopUpgrade`, but the numbers of the
"unbreakable" upgrade to `StartUpgrade`. Shipped: 240 minutes, bad failure 50 %, shock in a puddle; "unbreakable": 15 minutes, 20 %, no shock.
- Before: the bar is full after 15 minutes, the Sim works on up to 240; a cancel after minute 15 gives the finished upgrade.
- Fix: `UfaHook.StartHook` exchanges the numbers when they are exactly the machine's "unbreakable" ones. A mod's own numbers stay.
- The player loses the shortcut; bad failures rise from 20 to EA's 50 %; a Sim in a puddle or just singed can now get a shock, which can kill.
- Why off: it corrects EA's slip, but for the player it only costs: more time, more failures, a possible shock.
- Old saves: the machine stores the share still to do. 50 % stays 50 % and means 120 more minutes. An attempt that runs keeps its start numbers.
- Searched by script in every class that starts an upgrade: the same slip only in `ElectroDanceSphere` (stabilizer, dimensional gate), at start
  AND end. Shipped times and bad failure are equal there, only the skill gain differs (6400, own numbers 1760 and 2400). Not changed.

## paintingstuck
The easel stores the stage times of the picture at its start; `GetPercentComplete` divides by the painter's total of today (`GetTotalPaintTime`).
What changes that total: Brushmaster (shipped: 30 pictures) and a Plumbot's Efficient chip halve it, Perfectionist adds 15 minutes. Skill level
and moodlets don't count, and nobody but the painter may go on (`CanPaint`).
- Faster (large picture, 480 minutes, Brushmaster at 60 %): 288 / 240 is over 1, the work stage counts as complete at the first look and
  "Continue" ends after a moment, with 192 minutes missing. Below 50 % the same happens from minute 240 on.
- Slower (chip taken out, Perfectionist gained): the picture is finished, the percent stays below 1 and the order goes on until something stops it.
- Fix: percent and time left are computed from the stored times, first stage + 4 x stage. EA ends the last stage at exactly that sum. The picture
  keeps the length it was started with; value, quality and skill gain are not touched.

## botstationoff
`CreateNanites` and `CreateTraitChip` leave on a cancel without `SetGeometryState("off")`. After EA's `Cleanup` of an order that did not reach its
normal end the station is switched off, unless another Sim uses it. Covers a reset too. Looks only.

## routineupgrade
`RoutineMachine.UpgradeBase.Run` reads `UpgradeResult` before `StopUpgrade`: that is still the roll of the start. If the roll was "failure", a cancel
breaks the machine. In all other classes a cancel only keeps the progress. `UpdateGeometry` runs right before that test: for an attempt that ended
before its failure was due the roll becomes "bad failure" there, which this part of the order ignores and `StopUpgrade` turns into "cancelled".
A failure that was due breaks the machine as before. #1956 (`upgradecancel`) acts only on "shocked" inside `GetUpgradeResult`, after the break, and
does not cover this. The order can also give a puddle shock twice (once itself, once by `StopUpgrade`): not changed, the result depends on animation events.

## Repros
`karaokeupgrade-force` (Late Night), `paintingstuck-force`, `botstationoff-force` (Into the Future), `routineupgrade-force`.
- `botstationoff`: the game has no way to read an object's look; the verdict rests on the counters. SIMULATED: EA's nanite order is not run, it gets the state machine and the exit reason, and EA's own `Cleanup` is called. The trait chip opens a window and is not tested.
- `routineupgrade`: the test repeats the calls of EA's order without walk and animations, on a toy's body, because the item is Store content.
Not covered: a real save and load, a real chip or Brushmaster (the test moves the number of pictures needed), a real routine machine.

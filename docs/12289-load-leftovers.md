# 12289: alarm numbers of the world before (`loadleftovers`)

2026-12-23. Read in our source and the decompiled game code. Built. Not run in game.

Marks: **[verified]** = read in the code; **[inferred]** = follows from it, not checked in game.

## The fault

- Alarm numbers are counted per world; the same number is given out again after a load (docs/909 §7) **[verified]**.
- Many starters of ours keep the number of their repeating alarm in a static and remove "it" at the next world load. After a second
  load in one game start that can be an alarm of somebody else, and it never comes **[verified in code]**.
- How often two numbers meet in play is not measured. No such loss was seen in a game.

`alarmquitremove` (v0.3.4, ON) repairs this for 16 starters by name. Missing in v0.3.6: `sMvhAlarm`, `sIusAlarm`, `sIbsAlarm`,
`sNslAlarm` and three of forced repros; #1925 adds these seven to the list. Every later file has to be added by hand again, and several
open PRs have the same line without being listed.

## The fix

`LoadLeftovers.cs`, one call, the first world-quit handler we add. It finds the static fields of our assembly by type (a single
`AlarmHandle`, or an array, list or table of them), removes each alarm from the old world's manager and forgets the number. The fields are
searched once per game start, the values are read once per quit. The time this takes was not measured.

- **Remove, not only forget.** The game may carry alarms without an owner into the next world (docs/909 §7, not proven). A forgotten one
  would then run beside the new one.
- **The moment.** `World.OnWorldQuitEventHandler` comes at quit to the menu and at travel (docs/30, docs/351), before the next world's
  manager exists **[inferred for loading another save and a new game: they leave the world the same way]**. Edit Town stays in the same
  world with the same manager: nothing happens and nothing has to.
- **Saves.** All alarms behind these fields are `NeverPersisted`, so it does not matter whether a save is written before or after.
- **Exceptions: none.** No file of ours needs its number after the quit. Starters that ask "do I have an alarm?" see none and start one.
  `sBswAlarm`, `sCtAlarm` and `sVwfAlarm` also compare the manager and behave as before. Read-only single fields are constants and are left out.
- With both switches on, `alarmquitremove` finds nothing left, so its counter 5498 stays 0. It keeps working when `loadleftovers` is off.

## Notes with a time or a count

Ten tables of ours note a sim time or a count by the id of a Sim, an object or a lot and were not emptied when the world was left. Load the
same save again, or an earlier one: the ids are the same, the clock is behind the note, and "less than N minutes ago" is true until the old
time is reached **[verified in code; that ids stay the same after a load is inferred]**. What a player can see until then:

| Table | After loading an earlier save |
|---|---|
| `sEskLastSkip`, `sEskNoExitAt` | the Sim is not helped through at the elevator |
| `sFpCool` | the Sim does not change to a free toilet, shower or sink |
| `sCpExit` | quit while Sims wait to come out of a building: they still count, and Sims leave that building without the game's gap |
| `sStageAt` | the Sim counts as just gone on a trip |
| `sCdFirst` | a Sim's own cleaning of a toilet waits longer than our limit while others queue |
| `sPrxServed` | pets count as having made way already |
| `sShlLanes` | a pool changed since then keeps the old lane ends |
| `sUnRecs` | a Sim that cannot leave its spot is helped later |
| `sRxsGrant` | an exit of a building counts as just used |

The same world-quit step empties them. A trip needs none of them back: each covers minutes. Tables whose reader already rejects a time in the
future (`BlockedUseCore.Cooling` and others) are left alone.

## Not covered

- Numbers inside our own objects or in pairs (`sUfaPending` keeps the manager beside each number and asks only that one).
- Alarms whose number we do not keep (`doorgen`).
- Alarms that EA saves with a callback of ours.
- Other statics that are not alarms.

## Counters

116283 numbers a quit would leave behind (forced check with the switch off), 116284 forgotten, 116285 errors, 116286 quits, 116287 notes forgotten. 116288-116292 spare.
Each quit writes one log line: `loadleftovers: world quit: N alarm numbers forgotten, M fields, K notes forgotten`.

## Test

Queue `force-loadleftovers-1223`, repro `loadleftovers-force`. The quit step runs for one starter (MoveHang) and one table; then an alarm of
somebody else gets the starter's old number and the starter's world load runs. Off: that alarm is gone. On: it lives. It is not a real
quit and second load.
Step `notes`: a note one hour ahead of the clock and a count of 5 waiting Sims, then the quit step. Off: both are believed. On: both are gone.

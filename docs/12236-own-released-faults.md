# 12236: three faults in our own released code (v0.3.6)

2026-12-23. Read in our source and the decompiled game code. Built. `fightstaycap-force` ran with the switch on only (section with the repros).

Marks: **[verified]** = read in the code; **[inferred]** = follows from it, not checked in game.

No new switch, counter or number. The hook methods of the release are unchanged; the repairs are in helper methods beside them.

| Switch (all default ON) | What the player could see | Now |
|---|---|---|
| `fightstaycap` | an NPC joins a snowball or water balloon fight and leaves within about a minute | the time starts again in a new fight |
| `alarmquitremove` | after a second load in one game start, one alarm of the new world may be missing | seven more handles are removed at world quit |
| `rhexitshare` | after loading an earlier save, NPCs wait up to 15 sim-minutes in a crowded rabbit hole, as without the fix | such a time counts as none |

## 1. `fightstaycap`: the time of an ended fight

The cap notes when it first saw a Sim in a fight and lets an NPC go after 120 sim-minutes. The note was dropped only by a later pass
that found the Sim in no fight, and passes run only inside a fight's own callback **[verified]**.

- When one player is left and nobody joins, EA ends the fight in that callback (`ControllerCallback` -> `DoEndOfGame`), with the Sim
  still in its slot. Our pass had just run, so the note stayed **[verified]**.
- If no other fight ran in between and the NPC joined a new one more than 120 sim-minutes after the old start, the cap was already
  over, and the NPC was sent out the first time it waited there **[inferred]**.
- Now the note also names the fight. Another fight, or a clock earlier than the note, starts it again. All notes go at world quit.
- The switch text said "idle for over 120 sim min". The code never measured idle time. It counts from the moment it first sees the Sim
  in the fight, playing or waiting, and lets it go only while it waits. The text now says so; the rule is unchanged.

How often this happened in play is not known. EA's waiting time before it ends such a fight (`kWaitForJoinsThreshold`) is 40 minutes in
the code; the shipped tuning was not looked up, and the repair does not depend on it.

## 2. `alarmquitremove`: seven missing handles

Why a handle must not outlive its world is in docs/909 §7. A script over all static `AlarmHandle` fields of ts3fixes found 28; the switch
handled 16.

| Handle | Kind | Now |
|---|---|---|
| `sMvhAlarm`, `sIusAlarm`, `sIbsAlarm` | started at every world load, old handle removed first: the reported fault | removed at world quit |
| `sNslAlarm` (stall log) | runs only while a stall is being logged; `NslWorldLoad` removes the old handle: same fault | removed at world quit |
| `sSfwfAlarm`, `sSfwfTrack`, `sVfwTrack` | forced repros only; the next start removes the old handle | removed at world quit |
| `sBswAlarm`, `sCtAlarm`, `sVwfAlarm`, `sHrWatch`, `sEgStopAlarm` | the old handle is never removed from another manager | unchanged |

`tools/selftest/alarmquit` now reads the source: a new static handle that is neither removed at world quit nor listed there with a
reason fails the test.

That an alarm of a player was ever lost this way is **[inferred]**: the two alarm numbers have to meet. The script sees single static
fields only. Handles in tables or in objects are not covered. One of them, the table of the service walk (`sSfwAlarms`), is emptied at
world quit without removing its alarms. It cannot end another world's alarm, but if the game carries our alarms over (docs/909 §7,
not proven), such an alarm would go on ticking with nothing to do. The same holds for the unchanged handles above that are only
forgotten, and for the alarm of `doorgen`, which keeps no handle. Left alone.

## 3. `rhexitshare`: a time in the future

For each exit slot the fix keeps when it was last given, and shares it once the gap has passed. After quitting without saving and
loading an earlier save, that time can be days ahead, so the slot was never ready and NPCs waited for EA's own 15 sim-minutes
**[verified in code]**. It needs the same object ids after the load, which is likely and was not checked.

Now a time later than now counts as none, and the times are forgotten at world quit. `RxsShare` can sleep on a Sim's stack and is
unchanged; the rule sits in the read it calls. `stagedarrival` (default off) kept its times in the same way and is cleared in the same
place.

## Test

Queue `force-ownreleased-1223`, three repros. None is a real quit and second load.

| Repro | What it does | Off arm |
|---|---|---|
| `rhexitstale-force` | stamps the held exit slots of one rabbit hole two days ahead: a Sim must share one at once. Control: a time of now waits | none in one build |
| `alarmquit-force` | runs the world-quit step for the three starters and gives a handle left behind the number of a throwaway alarm | off: that alarm is gone |
| `fightstaycap-force` (third run, 2026-12-23: he stays, the control is let go, errors 0. The two runs before gave no verdict: EA ends a fight with one player at its next sim-minute, so the check now runs in the tick in which the NPC waits there) | an NPC waits in a real fight with a note three hours old from another fight: it must stay. Control: the same age in this fight lets it go | none: the switch turns the whole cap off, so the old fault can't come up in this build. The old rule sending an NPC out was not shown in game |

Offline: `tools/selftest/alarmquit` and `tools/selftest/rhexitshare`.

# 2296. The start waits for the start screen's pictures

Status: `[StartSplash]` (`startsplash.cpp`), on by default. Steam 1.67 only. Tested in game (section 3).

## 1. What is wrong

The start of the game runs 158 steps (`Initializers.Initialize`). Between them `GameUtils.StartupYield` is called 25 times to let the start
screen draw. It puts the script to sleep (`0xEC0EA0`) and the start screen (`0xEC8360`) wakes it again. [disassembly] It does so only when
nothing moves on the screen: after the slide to the next picture (1 s, every 5 s, flag `+0x2E0`) and after the shortest time for a line of
text (flag `+0x2E2`). A sampled start to the main menu (41 s) spent about 9 s in these waits with nothing else to do. [measured]

## 2. The fix

The start screen wakes the script at once (`0xEC8482`), so it still draws one picture per step. The second wake that used to come after the
text time (`0xEC7C6E`) is removed: it is aimed at the script task, not at this one sleep, and would cut a later sleep short. Pictures and
texts go on as before.

The mod "Faster Loading Screen" removes the same wait. When `FasterLoadingScreen.asi` is loaded, nothing is changed here. PR #2157 makes
`[AutShadow]` leave `StartupYield` alone for that mod; this fix works with and without it.

## 3. Test

`selftest` (`startsplash-test.h`) runs the changed bytes with a stand-in for the wake. 

In game, each start a new process of the game, 290 packages in Mods, core and NRaas mods loaded. Time from the start of `TS3W.exe` to the main
menu, from the test harness:

| `[StartSplash]` | starts | seconds to the main menu |
|---|---|---|
| off | 3 | 38.8, 38.0, 37.7 |
| on | 5 | 30.1, 29.8, 29.6, 29.6, 29.6 |

`[TuneCache]` and `[CasCache]` were switched together with it. Neither can explain the gain: the first had no filled cache in these runs, the
second works after the menu.

## 4. Not covered

The EA app and disc builds (addresses 0: off there).

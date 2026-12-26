# 2070. The screen's refresh rate takes power from the game

Status: `[ScreenHz] Hz=` (`screenhz.cpp`), off by default (0). Tested in game on 2026-12-26 (§3).

## 1. What happens

On many laptops the built-in screen hangs on the processor's own graphics. Windows draws the desktop there at the screen's rate, also behind and
beside the game, and the processor cores, that part and the graphics card share one power and heat limit. The game is capped at 60 fps or less for
most players, so the frames above that show nothing new and only take power from the main thread.

[measured] One laptop (16 cores, 2560x1600 at 240 Hz, graphics card at its 60 W limit), Direct3D through the RTX Remix bridge, 60 fps cap, a browser
open beside the game, one game load, the rate changed back and forth. Frames of 25 ms and more a minute:

| screen | first | second |
|---|---|---|
| 240 Hz | 530 | 71 |
| 60 Hz | 14 | 16 |

The first 240 Hz block came right after a change of the power mode, so the second pair is the fairer one. Slow frames follow the processor clock
(percent of its base clock): under 80 %, 459 a minute; 80-110 %, 241; 110-140 %, 96; from 165 %, 4.

A computer with its own power for the graphics card, or a screen on that card, should gain little. [inferred, not measured]

## 2. The switch

`Hz=60` sets the lowest rate of the current screen mode that is not under 60, on the monitor that shows the game, 5 s after its window is there. The
mode is temporary (`CDS_FULLSCREEN`): Windows sets the user's own rate again when the game ends. [tested: a normal end and a killed process]
It is a choice of the player, so it is off by default: a player who runs the game at 120 fps does not want it.

## 3. In game

26 minutes with `Hz=60`: `screen rate: 240 -> 60 Hz while the game is open (result 0)`, back at 240 Hz after the end. In 23.5 minutes no frame of
50 ms or more, 1.7 a minute of 33 ms and more. [measured]

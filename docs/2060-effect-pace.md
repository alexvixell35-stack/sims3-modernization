# 2060. Visual effects out of view run less often

Status: `[FxPace]` (`fxpace.cpp`), on by default, runtime switch `fxpace`. Tested in game on 2026-12-23 (§4).

## 1. What is wrong

`0x9160B0` runs once per frame on the main thread. It walks every active visual effect of the world (fountains, fires, lights, fog, water, sprinklers)
and moves all its particles through `0x92F770`. The distance to the camera only picks a detail level: an effect behind the camera costs as much
as one in front of it. [read in the binary]

Icopolis is a large, full world: 887 effects run there and 134 of them are in view. They took 126 ms of each second of the main thread, and one in five of
the frames over 25 ms spent 5 ms or more in them. [measured]

## 2. The fix

An effect runs in every 1st, 2nd, 4th or 8th frame:

| where | every |
|---|---|
| nearer than 40 m, or in view and nearer than 120 m | 1st frame, as before |
| in view, 120 to 300 m | 2nd |
| in view, farther | 4th |
| more than 60 degrees off the middle of the view | 8th |

When it runs, it gets the time of all frames since its last run, up to the longest step the game itself takes. So an effect that comes into view
is where it would have been. The updates of one group are spread over the frames.

Unchanged: starts and stops of an effect, its position, and the parts of a larger effect (their owner updates them). At high game speed a frame
is a longest step already; there an effect in view never waits, because its two steps would not fit into one.

No code byte is written: the two hooks are slots of the game's method tables (`0x1040FC0`, `0x104253C`). When a slot holds something else, the module logs
SKIP and stays out. Steam 1.67 only: the addresses of the other builds are not known.

## 3. Test

`selftest` (`fxpace-test.h`): which effect waits, an eighth of 64 effects runs in each frame and spread out, no time is lost over 80 frames, an effect
that turns into view runs at once with the time it is owed, and the hook keeps the stack.

## 4. In game

One run of 25 minutes on Icopolis at normal speed with a moving camera, switch flipped every 3 minutes, 2026-12-23. [measured, main thread]

| | on | off |
|---|---|---|
| time of the effects per frame | 0.87 ms | 1.72 ms |
| frames of 25 ms and more per minute | 170 | 306 |
| frames of 33 ms and more per minute | 22 | 39 |

The first row is this module alone. In the other two rows a second change was flipped with it (a time limit for the building of Sim models, not part of this
module), so they show the sum of both.

No crash or script error. The picture was not compared: a far effect in view moves in steps of 2 to 4 frames.

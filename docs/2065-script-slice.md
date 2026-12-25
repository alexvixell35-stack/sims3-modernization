# 2065. The script stage keeps to its time limit at every game speed

Status: `[ScriptSlice]` (`scriptslice.cpp`), on by default, runtime switch `scriptslice`. Tested in game on 2026-12-25 (§4).

## 1. What is wrong

`ScriptHost_ThreadedObjects 0xD7F8B0` runs the script tasks that are due. It looks at the clock between two tasks. Once its limit has passed it stops, and
the next step goes on at the same place. The limit is 5 ms times the game time scale (`0xD7F922`). [read in the binary]

At the highest speed the scale is 20, so the limit is 100 ms. In a full town one step then runs task after task for up to 100 ms, and no Sim moves in that
time. Most of these stutters hold no long task: they are many short ones in a row. [measured, Icopolis]

## 2. The fix

- The limit is never above `MaxMs` (16 ms). At normal speed it stays at EA's 5 ms.
- The script stage is the last one of a step. The time since the start of the step is known (call `0xD81948`), so the stage only gets what is left of
  `PassMs` (30 ms), but at least `MinMs` (5 ms). A step that already spent its time on garbage collection or a long object task runs few script tasks.

What is left over runs in the next step, in EA's own order. No task is skipped.

It does not help against a single long task: the game cannot stop inside one.

Two places are written, each only when it holds the expected bytes: 8 bytes at `0xD7F922` and the target of the call at `0xD81948`. Without the call, `MaxMs`
alone is used. Steam 1.67 only: the addresses of the other builds are not known.

## 3. Test

`selftest` (`scriptslice-test.h`): EA's limit below `MaxMs`, `MaxMs` above it, the time left in the step, `MinMs` when it is used up, EA's limit again with the
switch off, and the value handed over on the floating point stack.

## 4. In game

One run of 29 minutes on Icopolis at the highest speed, switch flipped every 3 minutes, 9 slices, 2026-12-25. [measured]

| | on | off |
|---|---|---|
| stutters per minute (steps of 50 ms and more) | 9.4 | 22.8 |
| of 60 ms and more | 4.4 | 8.9 |
| of 100 ms and more | 1.1 | 1.2 |
| simulation steps per second | 53.1 | 52.0 |
| script time per step | 10.9 ms | 11.4 ms |

Each slice with the switch on had fewer stutters (8.1 to 10.5) than each slice with it off (17.9 to 27.9).

The Sims do as much as before: 0.328 of them idle against 0.327, 0.423 in a bad mood in both, 0.659 changed what they do between two samples in both.

Not tested: a slow computer, where 16 ms may hold too few tasks at the highest speed. Raise `MaxMs` there.

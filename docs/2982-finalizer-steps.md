# 2982: The finalizer task works in steps

2026-12-28. Code: `mods/ts3fixes/src/FinSlice.cs`. Switch `finslice`, on by default. Test: `finslice_force`, repro `finslice-force`.

## 1. Cause

**[decompiled]** Every animation state machine, visual effect, sound and event queue that the garbage collector finds dead goes on the
list of `FinalizerQueue`. The game's `FinalizerTask` wakes and lets go of the whole list in one step of the script thread.

**[measured]** Icopolis at the highest speed, six natural runs of 2026-12-24 and 2026-12-25: 18 steps a minute with 12 ms or more of this
work, 15 ms in the middle, 73 ms at most. Nine tenths of it is the native release of a state machine (`SACS_ReleaseDriverImpl`). The
simulation stands still for that time. No A/B run has shown an effect on the number of picture stutters.

## 2. Fix

The task looks at the clock after every fourth object. After 2.5 ms it sleeps to the next step of the game and goes on there. The order
stays the same.

- Whoever else empties the list (the end of the world, `FinalizeNow`) still gets all of it in one go.
- An object whose release throws is dropped and noted in the log. EA's loop lost the rest of the list then, and the task with it.
- No locks are needed: Mono runs finalizers on the script thread only (docs/120).

## 3. Test

In game (2026-12-28, Bridgeport, simler90's core loaded): 400 test objects of 50 us each on the task's list.

| Switch | Steps of the game for 400 objects |
|---|---|
| off (BROKEN) | 1 |
| on (FIXED) | 8 |

All 400 are let go of in both arms. 400 times 50 us is 20 ms, so eight steps of 2.5 ms are expected.

Not forced: an object that throws. With the switch off it would end the game's task for the rest of the session.

## 4. Saves

Nothing is written.

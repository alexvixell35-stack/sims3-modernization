# 2972: A Sim who found nothing to do waits before asking again

2026-12-28. Code: `mods/ts3fixes/src/NoPickWait.cs`, `NoPickWaitCore.cs`. Switch `nopickwait`, on by default. Test: `emptysearch_force`,
repro `emptysearch-force`; offline `tools/selftest/nopickwait`.

## 1. The fault

An idle Sim asks for an action search once its queue has been empty for 5 Sim minutes (`kAutonomyDelayNormal`). A search that finds
nothing does not start that delay again. The Sim therefore asks again 2 ticks later, and again, although nothing has changed.

All searches of the town run in one task, one after the other. The repeats take the turns of the Sims who would find something.
[measured, Icopolis at ultra speed, 2026-12-22: 57 % of all searches found nothing]

## 2. The fix

After an empty search the Sim's next request is refused for some Sim minutes:

| Sim | 1st empty search | 2nd | 3rd and later |
|---|---|---|---|
| own household | 5 | 5 | 5 |
| other Sims in view | 5 | 10 | 15 |
| Sims out of view | 10 | 20 | 30 |

5 is EA's own delay. 30 is the most, because the needs of a Sim out of view are only updated by the search.

The wait ends at once when the Sim did anything since, went to another room or lot, came into view or left it, or talks to somebody.
Orders of the player, situations and reactions do not use this queue, so they are never held.

## 3. Results

Icopolis at ultra speed, on and off in turn (2026-12-22): searches fell by 80 % for Sims in view, 75 % for Sims out of view and 57 %
for the household. The number of actions stayed the same.
Steps of 100 ms or more were not fewer in that run (11.6 a minute on, 9.5 off, p = 0.09); the difference came from two rare waits for
the route lock (one of 2.0 s), which this switch does not touch.

In game, `emptysearch_force` (2026-12-28, Bridgeport, about 100 Sims, simler90's core loaded), a sim hour and a half for each:

| | off | on |
|---|---|---|
| searches an hour | 1129 | 483 |
| of them, found something | 75 | 421 |
| found nothing again, with nothing done in between | 1026 | 43 |
 Six minutes of play at the fast speeds with the switches on (2026-12-28): no script error, no stuck Sim, a clean end.

## 4. Saves

Nothing is written. The released body of the `ConsiderPerformingAutonomousAction` hook is kept for saves made with it (`PushHook_v035`).

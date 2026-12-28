# 2975: Lots with nothing due end their pass at once

2026-12-28. Code: `mods/ts3fixes/src/LotIdlePass.cs`. Switches `lotpasslite` and `lotfar`, both on by default. Test: `lotpass_force`, repro
`lotpass-force`. Builds on docs/2970 (it uses the same hook on `AlarmManager.Simulate`).

## 1. The fault

Every lot of the town runs its own loop (`Lot.Simulate`), and the loop wakes on every pass of the scripts. Each time it looks at the due
alarms, the detail priority (is a household Sim here?), the broadcasters and the zombie timer. Most of the time nothing is due.
[measured, Icopolis at ultra speed: 107 lots, 3.24 ms of each pass]

## 2. The fix

- **`lotpasslite`:** the time of a lot's first alarm is kept. While that time has not come, the alarm loop is not started. On such a pass the
  detail priority and the zombie timer are looked at every 8th time, and the broadcasters every 2nd time. The lots take turns.
- **`lotfar`:** at the fast speeds, a lot without the camera and without a household Sim looks at its broadcasters every 6th pass and at the
  other two every 24th. That is still about eight and two times a real second.

What stays the same:

- An alarm comes at the same time as before, also one that is added later but due sooner: the front of the queue is compared on every pass.
- The time between two looks is added up and handed over, so broadcasters and the zombie timer run as long as before.
- A pass in which an alarm is due does everything that EA's pass does.

## 3. Results

Icopolis at ultra speed, on and off in turn (2026-12-23): `Lot.Simulate` fell from 3.24 to 2.49 ms a pass. `lotfar` ran in a later test
together with five other switches and was not timed alone.

In game, `lotpass_force` (2026-12-28, Bridgeport, 82 lots, simler90's core loaded): one pass of all lots takes 0.442 ms with the switches off and 0.141 ms with them on. 24 test alarms all ran in time in both parts; the latest came 0.84 (off) and 0.72 (on) sim minutes after its time. Six minutes of play at the fast speeds with the switches on (2026-12-28): no script error, no stuck Sim, a clean end.

## 4. Saves

Nothing is written. The released bodies of the `Lot.UpdateReactions` and `Lot.UpdateNumZombiesOnLot` hooks are kept for saves made with them.

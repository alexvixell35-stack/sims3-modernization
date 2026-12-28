# 2970: Two background loops that made every Sim wait

2026-12-28. Code: `mods/ts3fixes/src/BlockSlice.cs`. Both are on by default. Test: `bgpause_force`, repro `bgpause-force`.

All scripts of the game share one thread. A script that does not sleep keeps every other Sim waiting until it is done. Two of EA's
background loops did that in every town.

## 1. Story progression makes its candidates (`storyslice`)

`StoryProgressionService.TryOneAction` sleeps before it scores each candidate, but `Demographics.GenerateActions` makes all of them
first: 10 draws x 5 actions, and each action looks through the Sims of the town. [measured, Icopolis at ultra speed, 41 minutes on
2026-12-22: 110 such steps, 75 ms on average, 101 ms at most]

`SpGenerate` is EA's loop with a pause after every 5 ms of work, between two candidates.

- The candidates are made in the same way: same draws, same weights, same checks.
- EA uses the same collected numbers across its later sleeps, and it asks `IsValid` again before it executes the chosen action. An
  older candidate is a case that it handles.
- Only the service's own round pauses. A call with `ignoreAllCooldownsAndAttenuation` runs as before.
- It is called from the hook of `sprecheck` (docs/588): with that switch off, nothing changes.

## 2. The due alarms of a lot (`alarmslice`)

`AlarmManager.Simulate` runs every due alarm of a lot in one go. [measured, Icopolis at ultra speed: 186 runs of 20 ms or more in 41
minutes; in 128 of them no single alarm is half of the time]

The pause sits in `PriorityQueue.Count`. EA's loop reads it before it takes the next alarm. It holds nothing at that point and reads the
queue again afterwards, so an alarm that is added or taken away in the pause is seen. Alarm callbacks can sleep already (docs/141),
so the task of the lot may.

- The order of the alarms stays the same, and no alarm runs twice.
- One alarm that takes long by itself is not cut.
- Every other reader of `Count` gets the answer at once: the hook only acts for the queue and the task that `AlarmManager.Simulate` set.

## 3. Results

Icopolis at ultra speed, 30 minutes, on and off in turn every 3 minutes (2026-12-22, together with a third switch that is not part
of this change): steps of 100 ms or more fell from 19.6 to 8.2 a minute (p < 0.01). Long story progression steps fell from 10.4 to 0.3
in 3 minutes.

In game, `bgpause_force` (2026-12-28, Bridgeport, simler90's core loaded):

| | off | on |
|---|---|---|
| story progression, 5 rounds of about 90 candidates | 133 ms a round, no tick of the simulator in between | 265 ms a round, 39 ticks in between over all five |
| 40 due alarms of 2 ms each, one taken away while they run | 39 in one tick | at most 3 in a tick, 13 ticks |
| alarms that ran exactly once | 39 of 39 | 39 of 39 |

A round takes longer from start to end with the switch on, because the other scripts run in between. That is the aim. Six minutes of play at the fast speeds with the switches on (2026-12-28): no script error, no stuck Sim, a clean end.

## 4. Saves

Nothing is written. A lot can now be asleep between two alarms while the game saves, as it could be inside an alarm before. The
released body of the `AlarmManager.Simulate` hook is kept for saves made with it (`SimHook_v035`).

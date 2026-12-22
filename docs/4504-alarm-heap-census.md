# 4504. Alarm queue: cleared timers kept until their old due tick (census first, no fix yet)

Status: diagnostic built from code, NOT RUN in game. No switch (read-only agent step). Agent step `alarm_heap_census`
(`mods/ts3agent/src/plugin/Handlers/AlarmHeapCensusHandlers.cs`), repro `alarmheapcensus-run`, queue
`tools/harness/queues/census-alarmheap-1222.json`. No counters used.

## What the code does [verified, decompiled AlarmManager]

- Each AlarmManager (global, plus each lot that has one) keeps every Timer twice: `mTimers` (handle -> timers) and
  `mTimerQueue` (the priority queue `Simulate` pops).
- `RemoveAlarm`, `UpdateAlarmTime`, `SetNewAlarmTime`, `OnDispose`, `OnReset` and `MoveAlarms` only mark the old Timer
  cleared (`mData` bit 0x20) and leave it queued. `Simulate` drops it when it reaches the head, at its old due tick.
- A re-timed multi-day timer therefore leaves its stale entry in the queue for days: `SetNewAlarmTime(AmbitiousToAdvanceHandle,
  days)` on every skill level-up, PreparedFood spoilage, PuddleManager, FishBowl feeding.
- Cost of a dead entry: memory, heap work in every push/pop (log n, so small), and the save `Write` of the queue.

## Why no fix yet

The heap cost grows only with log n, so a compaction (rebuild the queue without cleared entries when cleared > live) pays
off only if dead entries are a large share of big queues in real saves. That has not been measured; the existing
`alarm_audit` reports one total (`cleared_in_queue`) without the per-manager split or the due horizon.

## Census (this branch)

`alarm_heap_census {label, top}` returns one line plus the top callbacks of cleared timers:
`alarmheap census <label>: managers M, queued Q, live L, cleared C (C/L R), managers with cleared > live K, cleared due <1h a,
<1d b, <1w c, >=1w d, largest queue Q2 (cleared C2), sim day D`.

The queue job takes it at load, after 15 and after 30 real minutes at ultra speed.

## Decision rule (numbers needed from a game run)

Build a compaction (own switch, default ON: a pure data-structure cleanup with identical firing order) only if, on a
long-played save and after the 30-minute run:
1. cleared / live >= 0.5 overall, or at least one manager with cleared > live and queue size >= 500; and
2. most cleared entries are due >= 1 day out (the `<1d`, `<1w`, `>=1w` buckets), i.e. they would really linger.
Otherwise leave EA's lazy removal alone. Run it on both the test save and a long-played household save if one is
available; also take one census right after a save/load cycle (the queue is rebuilt on load: `InternalFixLoadAlarms`).

## Unbounded worlds

Census walks every manager once per call; per-lot managers scale with loaded lots.

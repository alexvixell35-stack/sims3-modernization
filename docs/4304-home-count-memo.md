# 4304. At-home head count once per sim-minute (homecountmemo, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `homecountmemo` (tuning `kHomeCountMemo`), default ON as a performance
change. Source `mods/ts3fixes/src/HomeCountMemo.cs`, check `Fixes.HomeCountMemoCheck run|result` (`HomeCountMemoChecks.cs`).
Lead: docs/59 A5 ("count at-home Sims once per tick").

## Cause

- [verified, decompiled `Autonomy.ScoreInteractionsForMetaAutonomy`] Every meta autonomy search first calls
  `Sim.CalculateNumSimsAtHomeOrGoingHome`. That is a loop over every Sim in the world (`Sim.VisibleActors`) counting the ones
  at home (`IsAtHome`) or running `GoHome`, written into the static `sNumSimsAtHomeOrGoingHome`.
- Its only reader is GoHome's and GoToVirtualHomeMeta's meta score (`GetCachedNumSimsAtHomeOrGoingHome`), which feeds the
  `GoHomeToFillQuota` curve: a town-wide head count compared with a desired count.

## Why per sim-minute, not per tick

docs/97 measured that a once-per-tick memo saves about nothing: the manager runs about one meta search per tick, and this
loop was a 0.14% share. So the memo here keeps the count for one sim-minute (a 38-tick bucket of `SimClock.CurrentTicks`).
The first search in a minute counts; later searches in that minute reuse the count, as long as `Sim.VisibleActors` is the same
list with the same length. The expected gain is small (a few dozen O(Sims) loops per sim-minute become one). It is shipped
because it is cheap and safe, not because it is a big win.

## Difference from EA

The count can be up to one sim-minute old: a Sim that walked in its door during that minute is counted at the next minute.
The curve compares a whole-town count with a desired count, so one minute of staleness does not change which way it pushes.
It applies to all Sims (a cached answer, not a teleport, fake or save change).

## Counters

| Slot | Meaning |
|------|---------|
| 39440 | counts reused (switch on) |
| 39441 | would (counts the memo would have reused, switch off) |
| 39442 | errors (EA's count ran) |

## Proof status

Forced repro `homecountmemo-force`, queue `tools/harness/queues/force-homecountmemo-1222.json`. The agent step
`homecountmemo_force` calls EA's `CalculateNumSimsAtHomeOrGoingHome` 5 times in one synchronous call, then compares EA's
static with a fresh count by the same rule. Off arm: `would` 39441 up by 4. On arm: `fixed` 39440 up by 4, with a value equal
to the fresh count. Errors 0. Built from code, not yet run in game. A timing comparison would need a separate measured run.

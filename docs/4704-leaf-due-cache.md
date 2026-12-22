# 4704. Seasons leaf drop tick: skip while nothing is due (leafduecache)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Cost [verified, decompiled 1.67]
`SeasonsManager.TreeManager.DropLeaves` runs on every Seasons update tick. Each time it does this:
1. It walks `LotManager.AllLots` and compares each lot's `NextLeavesUpdateTime` with now. It then does the same for the world's `mNextWorldLeavesUpdateTime`.
2. A due item draws from `RandomUtil` and calls `World.DropLeavesFromTrees` or `World.DecayLeaves` (the world item calls `WeatherControl.SetWorldLeavesAmount`).
3. It then sets that item's next time 10-12 sim-hours ahead (`kHoursLeavesGatherOnGround`, shipped).

So almost every tick walks every lot for nothing. docs/129 measured about 3 ms per real second.

Some facts about the lot times:
- This loop is the only writer of `Lot.NextLeavesUpdateTime`.
- A new lot starts at `DateAndTime.Invalid` (0), which is always due.
- The saved value is swapped in at load (`ObjectGroupsPostLoad`).

## Fix (leafduecache, ON)
The hook does EA's walk itself and keeps the smallest next time over all lots and the world:
- It walks the same lots, in the same order.
- It makes the same `RandomUtil` draws in the same order.
- It makes the same native calls.

While now is not past that smallest time, no lot and not the world can be due, so the tick returns at once. Nothing EA would do is skipped, and the results are identical.

The kept time is dropped, and a full walk runs, in these cases:
- the TreeManager object changes (world load);
- the lot count changes;
- the game is not in live mode;
- build/buy mode is exited;
- at least once per sim-hour.

The hook goes in only when the switch is on at load. With the switch off at runtime, EA's own body runs, and one extra scan keeps the would-skip counter real.

On a 4x or streamed world, the saving grows with the lot count. The cache key is the lot count plus the TreeManager instance, so a lot that loads or unloads drops it.

## Counters 41840-41844
| slot | meaning |
|---|---|
| 41840 | ticks skipped |
| 41841 | ticks that would be skipped (switch off) |
| 41842 | errors |
| 41843 | full walks |
| 41844 | lots due right after a skipped tick (from the check; must stay 0) |

## Proof
- Forced repro: `leafduecache-force`.
- Queue: `force-leafduecache-1222.json`.
- `LeafDueCacheCheck("force")` calls the live `DropLeaves` three times at one sim time:
  - off arm: would is 2 or more;
  - on arm: skipped is 2 or more;
  - both arms: no lot due afterwards.
- Not yet run in game.

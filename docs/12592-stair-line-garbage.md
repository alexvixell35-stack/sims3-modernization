# 12592. The stair line is built only when it is wanted (2026-12-28)

Status: built, NOT RUN in game yet. No new switch, no tuning, nothing in a save.

`SflAfter` (StairFlow.cs) built the whole `stairtime:` text after every use of stairs, ladders and other portals, and only then asked whether `stairtimelog` is on. That switch is off by default. `[GcWho]` (PR 2224) saw 15 MB, 34 MB and 17 MB of garbage from it in 8 minutes of play in Bridgeport (gcall-3b, gcall-4s, gcall-4).

Now the switch is asked first. The sums, the counters and the split of a ladder climb stay as they were. The snapshot's "last:" text stays empty unless `stairtimelog` is on.

No other text of ours shows up in the same measurement.

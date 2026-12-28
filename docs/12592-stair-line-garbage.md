# 12592. The stair line is built only when it is wanted (2026-12-28)

Status: proven in game 2026-12-28 (natural run gcall-5). No new switch, no tuning, nothing in a save.

`SflAfter` (StairFlow.cs) built the whole `stairtime:` text after every use of stairs, ladders and other portals, and only then asked whether `stairtimelog` is on. That switch is off by default. `[GcWho]` (PR 2224) saw 15 MB, 34 MB and 17 MB of garbage from it in 8 minutes of play in Bridgeport (gcall-3b, gcall-4s, gcall-4).

Now the switch is asked first. The sums, the counters and the split of a ladder climb stay as they were. The snapshot's "last:" text stays empty unless `stairtimelog` is on.

No other text of ours shows up in the same measurement.

## Result (natural runs, Bridgeport, about 3,130 game minutes, simler90's core)

Memory handed out under `StairFlow.SflAfter`, from the `[GcWho]` samples (docs/12585, last of three dumps):

| Run | `SflAfter` | whole portal step (`DoPortal`) |
|---|---|---|
| gcall-3b, before | 15.0 MB | 26.1 MB |
| gcall-4, before | 17.1 MB | 22.1 MB |
| gcall-5, with this change | 0 | 10.1 MB |

Stairs were still in use (the portal step itself still allocates), no script error, no crash. Freezes and total memory did not measurably change: this is under 1 % of what the game hands out.

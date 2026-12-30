# 12615. Off-screen arrivals inside each other (2026-12-30)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SpotFree.cs`, checks in `SpotFreeChecks.cs`. No tuning file changes, nothing new in a save.
This repairs our own off-screen trips, not EA's code. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `spotfree` | on | 120972 would, 120973 done, 120974 errors, 120975 taken and no free point |

## What happened

An unseen townsperson's trip ends with `PlaceSim` on a point that was checked earlier. `SafeSpot` hands out a lot's verified spots in turn, and the off-screen hand-off takes the first good point before the goal. None of them asks whether a Sim stands there.

`PlaceSim` also switches the Sim's dynamic footprint off and leaves it off. That footprint is what tells other Sims' route plans that somebody stands there. EA's own moves switch it off, move the Sim and give it back (`PreUpdateDynamicFootprint` / `PostUpdateDynamicFootprint`). So until the end of the arrived Sim's next walk, others could plan straight through it.

Measured in a week-long run of Sunset Valley with all open pull requests [verified, game logs]: 1105 looks at townspeople, 3 pairs of standing Sims inside each other. All 3 were two Sims put on the same point by a shortcut home. A run of the released version had 1 pair in 1739 looks, not caused by a shortcut. So it is rare, but it can last for hours of game time.

## The fix

When a Sim stands within 0.6 m of the arrival point, the points 0.9, 1.5 and 2.1 m around it are tried in 8 directions. The first one that is free, routable, in the same room and on the same lot is used. When there is none, the point stays as it was.

When the footprint was on before the move, it is on again at the new place. A Sim in the middle of a walk has it off, and that stays so.

It applies to arrivals only: home, visits, buildings, staged trips and the off-screen hand-off. Seats, slots, exact route goals and moves that are undone keep their point.

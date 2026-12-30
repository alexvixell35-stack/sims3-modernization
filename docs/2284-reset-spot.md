# 2284: A reset Sim takes a free spot at once, its route is planned after it (`resetspot`)

Status: proven in game with `resetspot-force` (2026-12-30, Bridgeport), on by default. ts3fixes `ResetSpot.cs`, tuning `kResetSpot`.

## What the player sees

The town stands still for 30 to 150 ms when a Sim is reset. A big town resets many: EA's own error handling, the stuck check of NRaas
Overwatch, its nightly clean-up, and `stuckwatchdog`.

## Cause [verified, decompiled]

`Sim.AttemptToPutInSafeLocation` looks for a free spot: where the Sim stands, two searches near by, then the front door. For each spot
`Sim.IsPointInLotSafelyRoutable` plans a route to the edge of the lot with eight goals. A route planner that works in the background
(`[RouteAsync]`) does not help here: a Sim in the middle of a reset cannot wait for a job, so the plan runs at once and everybody waits.

## Fix

- During a reset the cheap tests of `IsPointInLotSafelyRoutable` stay: the right lot, no sea, pond or pool. A spot that a check found bad
  before is refused. Any other spot is taken without the route.
- A task of its own plans that route right after, by a job of the route worker. The game goes on meanwhile.
- When there is no way off the lot from the spot, the Sim is reset once more, and that reset plans as the game does.
- When the Sim has walked on, or is gone, nothing more is done.

Household Sims get it too. Nothing is written into the save. The old body of the hook is kept for Sims saved in it (docs/1021).

## Measured

Icopolis (a big custom town), ultra speed, the first 200 resets of a run:

| | off (26 min run) | on (10 min run) |
|---|---|---|
| all 200 resets together | 6.4 s | 0.3 s |
| resets of 25 ms or more | 52 | 3 |
| resets of 50 ms or more | 29 | 1 |

163 of the 200 took a spot without a plan. 160 were checked by a job afterwards, no job was refused, and 13 Sims had no way off the lot and
were reset again.

`resetspot-force` puts twelve Sims of the town on a safe spot and counts the routes planned inside of that. One of them is put into a hidden
room of a building before, where no route leads out.

| Bridgeport | off | on |
|---|---|---|
| 12 Sims put on a spot | 101.7 ms | 5.4 ms |
| routes planned inside of that | 8 | 0 |
| with the Sim from the hidden room | 127.1 ms, 11 routes | 7.6 ms, 0 routes |

The Sim from the hidden room is out of it in both cases.

## Not done

Without `[RouteAsync]` in ts3native the route is planned in the task that follows: the same cost, but in a step of its own.

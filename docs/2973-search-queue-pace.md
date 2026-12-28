# 2973: Idle Sims get their turn sooner

2026-12-28. Code: `mods/ts3fixes/src/AutQueuePace.cs`, `AutSlice.cs`. Switches `autqpace`, `autqlong` and `autsliceown`, on by default;
`kAutQPaceUs` is 5000. Test: `searchpace_force`, repro `searchpace-force`. Needs `nopickwait` (docs/2972).

## 1. The fault

All idle Sims share one task that looks for their next action (`AutonomyManager.Simulate`). It takes one Sim at a time. The task ends
its pass after every search, however short, and after every 1 ms of the town half of a search. In a full town the Sims at the end
of the queue stand still until their turn comes. [measured, Icopolis at ultra speed: 1046 ticks]

The half of the search that looks at the Sim's own lot never pauses. One such search can hold up every script for 25 ms or more.

## 2. The fix

- `autqpace`: while other Sims wait, the task gets 5 ms of search work a pass. It leaves out EA's pause while time is left, and it starts
  the next Sim's search in the same pass. The order of the queue stays the same. With nobody waiting, EA's rules hold.
- `autqlong`: a search in this queue pauses after 15 ms of its own work, also in the lot half.
- `autsliceown`: a search on the Sim's own task pauses after 6 ms. It holds up only that Sim.

A pause sits between two pairs of object and interaction and follows EA's own rules for a pause (`YieldIfPossible`). EA looks at the
Sim's queue again before it adds the pick, so an order that the player gives meanwhile wins.

The queue is served faster, so more searches run. Without `nopickwait` most of the extra ones are repeats that find nothing.

## 3. Results

Icopolis at ultra speed, on and off in turn (2026-12-22):

| | off | on |
|---|---|---|
| wait for a turn, ticks | 1046 | 72 |
| actions of Sims out of view | | +95 % (p = 0.02) |
| actions of Sims in view | | +29 % (p = 0.09) |
| idle Sims | | -29 % (p = 0.02) |

The frame rate did not change (57 to 58 fps in both).

`autsliceown` and `autqlong` (each in a run together with other switches): search steps of 25 ms or more fell from 10.6 to 2.1 a minute.

In game, `searchpace_force` (2026-12-28, Bridgeport, about 100 Sims, `nopickwait` on in both parts, simler90's core loaded):

| | off | on |
|---|---|---|
| wait for a turn, ticks (average, longest) | 332, 640 | 20, 58 |
| Sims in the queue on average | 14.6 | 0.7 |
| ticks that pass during 92 ms of searches on a Sim's own task (`autsliceown`) | 0 | 190 |
| ticks that pass during 96 ms of searches as the queue's task (`autqlong`) | 0 | 80 |

The last two rows count at ultra speed, where one pause lets several ticks pass. Six minutes of play at the fast speeds with the switches on (2026-12-28): no script error, no stuck Sim, a clean end.

## 4. Saves

Nothing is written. A search can now sleep in the lot half, and a save made then holds our frames, as with the town half before. The
released body of the `ScoreInteractionsOnObjects` hook is kept (`B7Hook_v035`).

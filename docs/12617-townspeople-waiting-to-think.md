# 12617. Townspeople waiting to think (2026-12-30)

Status: proven in game 2026-12-30 (forced run solo-2296a). Source `mods/ts3fixes/src/FreshFirst.cs`, `AutQueue.cs`, `AutQueueCore.cs`, checks in `FreshFirstChecks.cs`. No tuning file changes, nothing new in a save.
Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `freshfirst` | on | 120980 would, 120981 done, 120982 errors, 120983 picks with something new, 120984 their wait (ticks), 120985 repeat picks, 120986 their wait (ticks) |
| `emptyrest` | on | 120987 would, 120988 asks held back, 120989 errors |
| `autqueuehh` (docs/983) | on since this doc | 7120-7137 |

## What happens in EA's code

`AutonomyManager.Simulate` lets one Sim a pass search for something to do, for the whole town [verified, decompiled]. An idle Sim gets into that queue from `Sim.DoInteraction`: at once when `Sim.CanRunAutonomyImmediately` says so, otherwise `AutonomyDelayNormal` (5 sim-minutes) after its queue ran empty.

`CanRunAutonomyImmediately` looks at the last action: own choice and successful means "at once". A search that finds nothing does not change the last action. So the answer stays "at once" and the Sim is queued again right after every empty search.

Measured in Sunset Valley with about 77 Sims, windows of 90 s [verified, game run]:

| Speed, clock | Searches by unseen Sims | Found something | Repeat after nothing | Wait in the queue, mean (longest) sim-minutes |
|---|---|---|---|---|
| normal, night | 1293 | 15 | 1282 | 3.1 (5.9) |
| ultra, 05:38 to 17:39 | 1474 | 330 | 1180 | 13.8 (36.8) |
| ultra, 18:28 to 06:29 | 1450 | 135 | 1266 | 27.8 (43.7) |
| normal, morning | 1149 | 101 | 1048 | 1.3 (2.4) |

A Sim who has just finished something waits as long as everybody else, behind those who found nothing a moment ago.

## The fix

- `freshfirst`: "found nothing" means that the last search (`Autonomy.mLastTime`) is newer than the moment the Sim's queue ran empty. In the list that is searched next, a townsperson who is not in that state goes before those who are. After 4 in a row one of the others gets its turn. Only the order changes; there are as many searches as before.
- `emptyrest`: an unseen townsperson in that state is queued again only when EA's own 5 sim-minutes have passed since the search. Seen Sims, the played household, service Sims, Sims with a role, pregnant Sims and Sims in a situation are left alone. It uses the hook of `unseenpark` (docs/243 section 9), which stays off.
- Repair to `emptyrest`: a held Sim asks every 2 ticks, and each time it was worked out whether the player can see it. "Not seen" is now kept for 12 ticks (a third of a sim-minute); everything else is asked each time. A Sim who comes into view is queued at most that much later (1 Jan 2027, proven in game, run solo-2296w). The word `unseen` of the check times it and counts the town's own asks: it says NO GAIN IN TOWN when fewer than 1 in 10 were answered from memory. Its old time is a lower bound, because all asks of the loop fall in one tick.
- `autqueuehh` (docs/983) puts the played household before the town. It was built and measured before (household wait down by 64 %) but was never switched on. In the run above it cut the household's wait from 0.33 to 0.01 sim-minutes.

A push, a player's order and a reaction never go through this queue and are not affected.

## Result (2026-12-30, run solo-2296a)

Sunset Valley, simler90's core in the game, switch off then on in one load, no error of the fix.

| | Off | On |
|---|---|---|
| `freshfirst`: a Sim who finished something waits behind Sims who just found nothing | yes | no, is next |
| `freshfirst`: a Sim who found nothing still gets a turn after a long run of others | not guaranteed by the order | yes |
| `emptyrest`: an unseen Sim who just found nothing asks again at once | yes | no |
| `emptyrest`: a Sim who finished something asks at once | yes | yes |

Real: the town's own queue, its lists and our hooks on them. Simulated: the test sets which Sims just found nothing. Not measured yet: how much shorter the waits get in a whole town.

## In a whole town (ar-aq2, 2026-12-30)

In a whole town (all ready fixes together, Sunset Valley with about 80 Sims, 15 windows of one minute, switches turned off and on in turn), mean wait until a Sim gets to look for something to do:

| | Off | On |
|---|---|---|
| Top speed, the Sim has just finished something | 22.1 sim-minutes (14 to 33 per window) | 2.4 (0.1 to 3.3) |
| Top speed, the last search found nothing | 28.4 | 35.1 |
| Normal speed, the Sim has just finished something | 2.4 | 0.5 |

Sims who found nothing pay for it with a longer wait, as intended. The number of searches per second did not change. At top speed the searches found something to do 237 times per window with the switches on and 163 times with them off, but single windows range from 46 to 354, so that is no proof of more activity.

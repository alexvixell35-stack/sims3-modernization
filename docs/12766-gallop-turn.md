# 12766. A gallop that turns, and a moodlet click that is heard (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-26a). Sources `mods/ts3fixes/src/GallopTurn.cs`, `MoodletClick.cs` and `LegPause.cs`, checks in `GallopTurnChecks.cs` and `LegPauseChecks.cs`. No tuning file changes, nothing new in a save. `gallopturn` and `legpause` repair faults of the game, `moodletclick` one of our own `autonomyfailcooldown`. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `gallopturn` | on | 125300-125304: calls that came back without a way or with a short one (off) / gallops with a shut leg that found another way (on) / errors / gallops where no further leg was found after a shut one; legs found before are kept (on) / longest stretch (with `gallopturn` off only when `legpause` is off too, otherwise 125324) without a pause in such a call, in microseconds |
| `moodletclick` | on | 125310-125312: offers refused although the player asked (off) / let through (on) / errors |
| `legpause` | on | 125320-125324: ways planned for more than 10 ms in one go (off) / ways with a pause (on) / errors / pauses (on) / longest stretch without a pause, in microseconds (both) |

## What happens

**A pause when a horse wants to gallop** (Pets). `GameObject.CreateRoamingPathInternal` puts a gallop together from legs, each planned into a cone ahead. When a leg fails, only two counters change: the same leg is planned again from the same place in the same direction, ten times in one go. In the logs these were always ten failures of 9 to 17 ms in one tick, a pause of about 0.17 s. The horse then gives up although other directions are free. The game's version for boats turns by 90 degrees after a failure. Running dogs and cats, wandering animals of the town and panicking Sims use the same method.

**A moodlet click that does nothing** (Pets). A click on a need moodlet searches twice for an animal. The second search alone looks at what the animal does by itself (graze, gallop, drink at the pond), and it carries the mark "autonomous". `autonomyfailcooldown` takes that for free will and refuses what failed twice within an hour, so the click can do nothing for up to two hours.

**A pause also when the way is free** (Pets, Island Paradise). Even when every leg succeeds, all legs are planned in one tick: 3 to 6 for a gallop, 5 to 9 for a ride, up to 40 on water. `GameObject.CreateGoForARidePath` does the same for a ride, and takes a leg that would end on a home lot to the road instead, with up to ten more plans. It comes back with every new stretch of the gallop or ride. The sister method `CreateCircularPath` lets a tick pass after each leg. How long a successful leg takes was not measured yet.

## The fix

- `gallopturn`: after a shut leg the cone is turned by 90 degrees, at most four tries in one gallop, one per tick where the caller may wait. Legs already found are kept. Near the edge of a lot the game mirrors a direction, so two turns can mean the same one: a direction that was shut is not planned again from the same place. With a first failure after k legs the game makes up to k + 10 plans; this never makes more, and with everything shut it makes at most 4. Until the first shut leg every step is the game's. Boats (they turn already), sharks and birds are left alone.
- `moodletclick`: nothing is refused in that second search. It is known by the search type `BuffAutoSolve` together with `mForceScoreSoloInteractions`, which only the click sets. The type alone is not enough: the game also uses it when any Sim in the town solves a need by itself, and there the cooldown is right.
- `legpause` (1 Jan 2027, not yet run in game): after any leg, found or not, and between the road places of a ride, one tick passes when more than 10 ms went by since the last pause and the caller may wait. Then it is checked that the animal, boat or shark still exists. Start, direction, length and number of the legs stay the game's. It covers gallops, running dogs and cats, wandering and panicking animals and Sims, rides, boats, water skiers, windsurfers, sharks and large birds. With `gallopturn` on, a gallop on land keeps its turns and has these pauses as well; each of the two works without the other. Smoothing the finished way is one call of the game and is not divided.

Looked at for the same fault: `objfailmemo` and `reachcache` refuse only in the search type `Autonomy`. `poolfailmemo` and `puddlereach` concern human Sims, whose clicks carry the mark of the player.

Not covered: a gallop that runs off the lot before any leg was shut ends as before, also when it already had legs.

## Test

`gallopturn-force`, `moodletclick-force` and `legpause-force`, Sunset Valley, each with its own horse on a community lot. `gallopturn` makes the call of the gallop order with shorter legs, so that one ring of furniture shuts exactly one leg; it counts the plans and the longest stop. In the closed ring it also asks with legs long enough to cross the lot's edge, and compares the plans with the number of different directions; if no such length is found the line says "not judged". In its off arm `legpause` is off too, so that the stop is the whole one of the game. `legpause-force` makes the calls of the gallop order and of the ride order until each gave a way of at least three legs, and measures the longest run of plans without a pause, the same way off and on. Gallop and ride are judged apart: BROKEN needs both too long, FIXED needs pauses of its own in each. Both use the game's lengths first; a longer gallop or shorter legs are printed as such. If one of them is too quick for a pause, the answer says so (`GALLOP-QUICK`, `RIDE-QUICK`) and nothing is proven. A third arm with `gallopturn` off runs the loop of boats and sharks with the horse, and there the gallop has to pause itself as well. Boats and sharks themselves are not tested. `moodletclick` makes the call of a clicked moodlet; the two failed walks are marks written by hand.

## Result (2027-01-02, run multi-26a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `gallopturn` | With the way ahead shut: 10 route plans, no way found. Shut in on all sides: 10 plans, the game stands still for 3.2 s | 2 plans, another way found. Shut in on all sides: 4 plans, 0.3 s. At the edge of a lot no direction is planned twice |
| `legpause` | Longest run of route plans without a pause: gallop 26 ms (4 legs), ride 60 ms (9 legs) | Gallop 8 ms, ride 16 ms, same lengths of the game; with `gallopturn` off 7 and 6 ms |
| `moodletclick` | After two failed walks a click on the need moodlet of a horse gives nothing | The click gives the order. The same offer to her own free will is still refused |

Forced: the ways were shut with a ring of chairs and the gallop and ride calls were made by the check. The failed walks were only marked. The times are single measurements. Boats, sharks, water skiers and wandering animals were not played.

# 12775. The dog that stands at the steps for hours (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-28b). Source `mods/ts3fixes/src/PetStand.cs`, check `PetStandChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petstandend` | on | 125540-125546: stands seen (off) / ended (on) / errors / woken because the engine did not answer / other waits over an hour / player's orders left alone / orders cancelled because of the same spot again (125547-125569 spare) |

## What was seen

In long runs in Appaloosa Plains the family dog stood for 75, 160, 237 and 455 sim-minutes at about 972.2, 1138.9, just in front of the lower end of the house steps (972.1, 1138.5). It counted as walking all that time, with the orders `LayDownHere` or `ReactNeutralPet`. It neither slept nor ate, and its energy fell to -75 to -99. No person and no horse of the house stood there like this.

## Where it waits

A walk sleeps without an end in `FollowRouteAction.PerformRoute` until the engine says "arrived" or "stopped". Nobody looks at it in between. The other waits of a route have an end of their own: stand and wait, and the wait for a lane, which gives up after 20 minutes.

**It is most likely the walk that begins right after the steps, not the walk to them.** This is concluded, not seen:

- Whoever walks to the start of a lane, or is on the steps, holds the lane and stands on the list of users of the steps. A log line in the middle of one of the stands says that the steps were not in use.
- The stands lie 0.3 to 0.6 m in front of the steps, in line with them. A walk to the steps ends at the same point every time.

So these are probably not the cause: the wait on the steps themselves (`stairwaitend`), the wait for a lane, the switched-off "destination blocked" answer, and the part of `stairflow` that drops the stop animation before the steps.

## What is still open

What the engine waits for is not known. No script stack was written down.

The fix of ours that acts at just this moment is `stairflow` (docs/686): when the way goes straight on, the walk after the steps begins without the start animation, for animals as well. It is a suspect, not shown, and is not changed here. An arm with `stairflow` off can tell. `frozenwalk` (docs/12713) ends only a walk that is in no list; here it is in the list. `stairnear`, `toddlerstep` and the lane fixes act before or on the steps.

So the first look at a stand writes one log line, also with the switch off: the order, the route actions and the one before, the mark of the walk, whether the engine answered a stop, the paths, the turn to the start of the walk, whether the engine still walks the animal, the last steps used with the angle of the exit, whether the start animation of the walk after them (and after the steps before those) was dropped, `stairflow` on or off, who and what is near, and the script stack of the sleeping thread.

## The fix

- Every 5 sim-minutes the animals with an active walk are looked at. One that sleeps in the same walk and has stood on the same spot for 20 minutes gets the game's own cancel of that walk. The order ends as after any cancelled walk. With the looks in between that is 20 to 25 minutes.
- If the engine does not answer the cancel in 2 minutes, the walk is woken with the game's own call.
- A walk that the game has marked as ended already is only woken, and the game goes on from there.
- An order the game gave by itself is not a player's order, however high its priority. The 12-hour stand was in `ReactNeutralPet`, which the game gives with priority High, above a player's order, but marked autonomous; `LayDownHere` can come the same way. Orders with the player's mark count as the player's, and so do orders of that priority or higher without the autonomous mark. The game gives a few pet reactions like that too (the stink juice): they are left alone as well.
- A player's order is left alone, unless the walk is marked as ended already: then the animal cannot go on by itself. It is the same case in which `frozenwalk` wakes a walk. A ridden horse counts as a player's order.
- When the animal stands on the same spot again within 3 hours, its order is cancelled as well.
- Stand and wait, lanes, pushes and the steps themselves are never ended, only logged after an hour.

Nobody is moved.

Not covered:

- People. The sleep is the same code for them, but no such stand of a person was seen.
- An animal that was already asleep in its walk when the town was saved is found again only if its walk is still in the list after the load.
- Animals on a lead, in a car or in someone's arms.

It also ends the stand that docs/12764 (`petreactstay`, `followlimit`) cannot see, because those two are asked only after a finished metre.

## Test

`petstandend-force`, in Sunset Valley with Pets: an own dog, for the time of the test one of the played family, gets the order of the 12-hour stand (`ReactNeutralPet`, priority High, autonomous) at an own chair on the home lot. It walks off, and after half a metre the engine's part of its walk is taken away without the "stopped" event. Then only the clock runs. With the switch on the walk has to end, the order has to leave the queue, and a new walk has to go through. The check also asks the rule itself: High and autonomous, or UserDirected and autonomous, is not the player's; UserDirected by hand is. The check makes the stand; it does not show what makes it in play. The cancel of the order on the same spot again, and a real player's order left standing, are not tested.

## Result (2027-01-02, run multi-28b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `petstandend` | After 38 minutes of the game on one spot the walk still sleeps and the order is still there | After 22 minutes the walk is cancelled, the order is gone and the next walk works. An order of the player is recognised as such |

Forced: the engine's part of the walk was taken away by the check. Why it happens in natural play is still not known.

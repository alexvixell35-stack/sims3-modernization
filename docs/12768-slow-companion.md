# 12768. One slow companion on a group trip (2027-01-02)

Status: proven in game on 2 January 2027, Sunset Valley: `putdowntoddler` and `nolatefriend` in run multi-27b, `lonelywalk` in run multi-28a. Sources `mods/ts3fixes/src/SlowFriend.cs` and `SlowFriendChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lonelywalk` | on | 125370-125372: companions left walking (off) / set free (on) / errors |
| `putdowntoddler` | on | 125380-125382: waits left over after the trip (off) / ended (on) / errors |
| `nolatefriend` | on | 125390-125392: visits that wait again for a companion who is not there (off) / second tries without him (on) / errors |

## What happens

- **Lonely walk** (`GoHereWithSituation.CleanUp`): a trip ends without success after 60 minutes in which nobody set off or arrived (180 with a horse or a mummy), or when the leader's order ends. `CleanUp` only sets `Exiting` on each companion's `FollowerMeetUpAtPoint`, and that order reads it before and after its walk, not during it. `RemoveFollower` does take the order away. Logs show such walks of 175 to 402 minutes.
- **Toddler who waits** (`PutDownPickUpSimsState.End`): a companion who already carries a toddler nobody chose gives the toddler the order `FollowerWaitForPickUpPutDown`. The carrier's own wait ends the toddler's. But when nobody else has to be picked up, the carrier's wait is over before the toddler's has begun, and nothing ends it. One log follows it for 151 minutes. While it runs the toddler does nothing of its own.
- **Second hour** (`GoToPointState`, `VisitLot.Run`, `VisitCommunityLot.Run`): a trip succeeds only when all have come. After the failed first try both visits try again with the same list. So a family that has arrived waits for the slow one twice, and at a home it then gives up without ringing.

## The fix

- `lonelywalk`: the companions who still have their meet-up order are noted before `CleanUp`. Every sim-minute, from two minutes after the end, one who is walking on that order gets it taken back as `RemoveFollower` does it. Not while the leader is on the goal lot or within 15 m of the goal, is still on the way there or tries again, and not while the companion is in a new trip or a vehicle. When the leader leaves later, the companion is set free then.
- `putdowntoddler`: the wait ends (`Finished`) at the first sim-minute in which neither the Sim nor the one who holds or is held is a companion of a trip. The same for a grown companion who waits. The waits are noted when they begin and once more when any trip ends, since a wait that was saved goes on after the load without beginning again.
- `nolatefriend`: on every later try of a visit whose first try failed, with the leader on the lot or within 15 m of where the first try led (the mailbox), `DoRouteWithFollowers` gets a copy of the list without those who are still walking to the last meeting point and will walk on. For a carried or riding companion the carrier or the horse counts, so the two of a pair are left out or called together. Everybody else is called again as before. The visit's own list stays, so the late one is still part of the visit. His walk goes on, and `lonelywalk` leaves it alone while the leader is there. When a host asks the visitors in meanwhile, the game gives him the order to go in as well, and that replaces the walk.

**Orders of the player.** A visit the player ordered keeps everybody in both tries, as before. After a trip she ordered, `lonelywalk` leaves her own Sims walking, since she can stop them herself; only companions she cannot order are set free.

Trips that end with a teleport or out of the world (moving, travel) are not touched. Nobody is moved.

**Other trip fixes.** `grouprideleave` and `groupcarsecond` act before and during a ride. `groupfollowback` gives a lost rider a visit of his own, which is another order. `followveh` and `outwithouthorse` swap the same `DoRouteWithFollowers`; each hands on its list, so the order does not matter. `farwalk`, `goherepause` and `followerlasttry` change how a companion walks, not when the trip ends. The same methods are unchanged in simler90's core.

**Repair of `nolatefriend`** (2 Jan 2027). When the leader's own way fails, `RemoveFollower` cancels the walk of every companion, but a running order stops only later, and the second try begins at once. Such a companion still had the order and was left out, though nobody would bring her. Now one whose order has been cancelled, or who stands still on it, is called again.

Not covered: a companion who stands still on his order without a way, and companions or toddlers left over from a trip that was already over when a save is loaded.

## Test

`lonelywalk-force`, `putdowntoddler-force` and `nolatefriend-force` make test Sims near the home of another family and run the game's own trips. `nolatefriend-force` also lets the leader's own way fail and looks whether the slow one is called again, and has the slow one carry a toddler.

### Results (2 January 2027, Sunset Valley)

| check | off | on |
|---|---|---|
| `lonelywalk` | the trip is over, the companion of the leader who stayed behind still walks there: BROKEN | she was set free; the companion whose leader was at the goal walked on and arrived: FIXED |
| `putdowntoddler` | 6 minutes after the trip the toddler still waits in the arms: BROKEN | no longer waiting: FIXED |
| `nolatefriend` | everybody waits a second time, the visit does not go on: BROKEN | the visit goes on; also with a failed way of the leader and with a toddler in the arms: FIXED |

The hour of waiting and the end of the trips were made by the checks, not waited for.

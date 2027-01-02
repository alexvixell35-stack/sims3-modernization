# 12757. A rider who stays at home because the horse cannot be reached (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-23b). Source `mods/ts3fixes/src/WalkInstead.cs`, check `WalkInsteadChecks.cs`. No tuning file changes, nothing new in a save. One bug of the game (Pets). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `outwithouthorse` | on | 125100-125103: failed trips left to the game (off) / trips tried again without the horse (on) / errors / the game's last try, planned once more by the fix (on) |

## What happens

When a Sim nobody plays goes out, visits someone or goes home (`VisitCommunityLot`, `VisitLot`, `GoHome`), the game asks `HorseManager.NpcShouldRideHorse`. For a Sim with riding skill and a horse of the family on the lot it adds the horse to the trip, at home by chance, elsewhere always.

The game then looks for a free place where the Sim can mount, but not whether the horse can walk there. When it cannot, `GoHereWithSituation` takes the rider out of the trip. The rider leads it, so the whole trip ends. All three orders try again, but with the same horse, and fail the same way. The Sim never thinks of walking or driving.

Seen in a long test run: one townsperson failed to mount at the same spot six times and gave up several venues in a row. Only leaving the home lot was seen. `VisitLot` and `GoHome` come from the code. Why that horse could not walk three metres is not known: the log names the two points and no blocker, so there was no simpler cause to repair.

## The fix

The fix sits in `SimRoutingComponent.DoRouteWithFollowers`. When such a trip fails, the horse is taken out of the order's list and the failed route is forgotten. The game's own next try then goes on foot or by car. Where the failed try was the last one, as on a community lot without a front door, the way is planned once more as the game plans it there: for a community lot also by way of its building, and by boat for a mermaid who leaves a houseboat for a diving lot. When there is no way without the horse either, nothing is changed and nothing is counted as done.

It does nothing when:

- the Sim or the family is played,
- the Sim already sits on a horse,
- the order was cancelled, or a more urgent one waits,
- no way to the place could be planned at all (then nobody tried to mount),
- the Sim has already left the lot.

The horse stays where it is. Nobody is moved, no lock is passed.

## Together with other fixes

`followveh` swaps the same method and passes the order's own list on, unless a follower was deleted. The fixes that change the three orders themselves (`visitlot`, `visitonlot`, `petlongvisit`, `visitcar`, `visitwalkfinish`, the unseen trips, `doorfallback`) act before the walk or after the arrival. The ones that place an unseen Sim at the goal do so without asking for a horse, so this fix has nothing to do there. `dogwalkfar` may allow a car when the way is planned again. `grouprideleave` and `carseats` work inside the trip.

Not covered: the game still takes the horse along again on the next outing. If it still cannot be reached, one failed walk to it comes first each time.

## Test

`outwithouthorse-force`. A test rider and her horse stand on a community lot. The horse is shut in by a ring of bookcases, chairs or cars, the first that stops it. She gets the game's order to visit the nearest community lot that is open. The list with the horse is set beforehand, after the game's own question has named this horse, because other fixes may help a Sim without company along unseen. Before the ring is set, the horse must be able to walk to her, and afterwards not. Read are her own order, its list and whether she leaves the lot, not the town's counters. The way by the lot's building and the boat are not tested. `VisitLot` and `GoHome` are not tested.

## Result (2027-01-02, run multi-23b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `outwithouthorse` | A rider is to visit another lot and her horse is shut in. The game tries twice with the horse, both tries fail, and she stays where she is | After the first failed try she leaves the lot without the horse, and the horse stays where it is |

Forced: the horse was shut in by a ring of chairs, and the list with the horse was set before the order. Only the visit to a community lot was played; the visit to a house and the way home are read from the code.

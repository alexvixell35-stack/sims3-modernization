# 12712. A toddler who steps aside by himself, and long walks across town (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b and multi-01c). Source `mods/ts3fixes/src/ToddlerStep.cs` (checks: `ToddlerStepChecks.cs`), and one change in `StairNear.cs`. No tuning file changes, nothing new in a save.
`toddlerstep` is a bug of the game. `farwalk` is a choice: the game draws on purpose, but without looking at the distance. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `toddlerstep` | on | 123400-123404: toddlers refused the step aside (off) / given their own place as the point (on) / errors / second requests sent (off) / held back (on) |
| `farwalk` | on | 123410-123412: far trips on foot by the draw (off) / car allowed again (on) / errors |
| `stairadj` (docs/876, no new switch) | on | 123420: second searches left out |

## What happens

- **The toddler.** A Sim who has had nothing to do for 5 minutes and stands in a bad spot, such as a doorway or the end of a staircase, gets a hidden order to step aside (`Sim.RunIdleLogic`, `Terrain.RouteAway`). The order is made without a point, so its point is (0,0,0), which counts as the ground floor. A toddler may take an order on the ground only on his own level. Upstairs and in a cellar the order is refused, and the game lets him ask a grown Sim to pick him up instead. He asks again every 5 minutes, and nobody looks whether a request is still waiting. In long runs up to 21 of them waited behind one parent's sleep or bath, and came due one after the other. `SimRoutingComponent.CreateRouteAway` makes the same order without a point, so a toddler upstairs could not be sent aside by others either.
- **The walks.** On an autonomous trip to a community lot the game draws 50 % and then forbids the car, however far the lot is. `GoToCommunityLot` always draws. `VisitCommunityLot` first takes the way to the front door, with the car allowed, and draws only when the lot has no front door, as in a park or at a beach, or when that way fails. In 13 runs 159 of 403 looks at such walkers found them more than 2 hours under way, the longest 13 hours, children at 2 in the morning among them. They arrive when the day is over.

## The fix

- `toddlerstep`: `Terrain.RouteAway.Init` is the one place all makers of the order go through. For a toddler on another level than the empty point, his own place becomes the point. He then steps aside as he does on the ground floor. In `GetSelfPickedUp.Run` a toddler does not ask again while his own request waits with a Sim on the lot. Requests that carry an order for the carrier, such as a visit that goes outside, are left alone. A player's order to pick him up does not use this method.
- `farwalk`: at the start of `Lot.PlanToLotEx`, right after the draw, the car is allowed again when an unplayed Sim, child or older, is on such a trip on his own and the lot is more than 150 m away. The Sim then travels as on any other trip: own car, taxi or bicycle, or on foot if the game finds no way by car. Played Sims, ordered trips, Egypt (the game has no cars for townspeople there), diving lots, houseboats, riders and Sims on a hoverboard keep the game's way.
- **The distance.** The game has no number for how far a Sim may walk. Its only one, `Car.GetWorldDrivingMinimumDistance` (30 m), is the least that is worth a car, and would end nearly all walks. In the runs a walk took about an hour for 100 m. 150 m in a straight line is about two hours on foot. Shorter trips keep the draw, so the streets do not empty.
- **`visitcar` (docs/584, off)** is an older fix for the same draw. It changes the draw itself, only for visits (`VisitCommunityLot`) of unseen townspeople, from 30 m. `farwalk` takes seen and unseen ones and `GoToCommunityLot` too, from 150 m. The two stack: with both on, `visitcar` comes first and `farwalk` finds the car allowed, so its counters stay lower. From 150 m on `visitcar` is no longer needed; only for unseen visits between 30 and 150 m does it add something.
- **Unseen boat trips.** A swapped `PlanToLotEx` shows the name of our class among the callers of a plan, also with the switch off. `unseenboat` decides by those callers and would have refused every lot trip that plans this way. It now knows a swapped lot plan. `unseenfbpre` is taught the same name only for a later swap of `Lot.PlanToLot` (docs/2001); this fix does not touch its trips. So is the list of route sources (`UnseenFallbackCore.cs`, `RouteSourcesCore.cs`; offline tests `unseenfb` and `routesrc`).
- `firejobgoal` (docs/2001) swaps `PlanToLotEx` too. The swaps stack in either order: the car is allowed before the plan, the other looks at the result.
- `stairadj` (docs/876): after a failed plan to an object by a staircase the way is searched again with the landing ignored. When the answer was "no destination", this can't help, as that answer comes from the test of the object's slots, which does not read the option. All of about 580 such searches in the logs failed again. They are left out now, one search less per failure. After "no path" the search stays, although it has not helped in any logged run either. So docs/876 should not call the case "fixed + relaxed". The released body is kept as `SnrAfterPlan_v037` for Sims saved asleep in it.

Not covered: the same draw in `VisitLotWithDate` (a couple walking together) and in the visits to rabbit holes. A child out of sight still has no curfew. When a request is taken up, `GetSelfPickedUp` still hands itself to the carrier as the order that follows; the game refuses it in her arms.

## Test

`toddlerstep-force` and `farwalk-force`:

- Two toddlers stand at the two ends of a staircase of the home. The game's own idle alarm is taken off them, and right before the check they are put back at their places with no orders and no requests waiting. The game's own idle step runs for both, then the request is sent twice. The toddler on the ground floor is the control: he steps aside in both arms. That both spots are bad by the game's own test is asked first. The walk of a few metres itself is not watched.
- The staircase search is called with the two failed answers for an object by the stairs, the same in both arms.
- A grown townsperson and a child are planned to a community lot more than 300 m away with the car forbidden as after the draw. Read are the option and the parts of the way that are driven. Controls: an ordered trip, a Sim of the family, and a lot close by. The trip itself is not watched.

## Result (2027-01-01, run multi-01b and multi-01c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `toddlerstep` | A toddler at the top of the stairs asks to be carried for stepping aside, and asking twice leaves two requests waiting | He steps aside by himself, one request waits. On the ground floor nothing changes |
| `farwalk` | A townsperson and a child must walk 301 m when the draw has forbidden the car | Both may drive part of the way. Your own Sims, ordered walks and a lot 32 m away are as before |

Forced: the game's own steps and plans were run, the walks and drives were not watched.

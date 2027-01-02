# 12804. Getting off a horse for a target in a house (2027-01-02)

Status: built, not yet run in game. Sources `mods/ts3fixes/src/DismountRoom.cs` and `DismountRoomChecks.cs`. No tuning file is changed. A bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `dismountroom` | on | 126270-126273: plans into a room already known as locked (off) / such plans left out (on) / errors / rooms that answered locked |

## What happens

A rider whose next order has its target in a house first has to get off (`Sim.BeingDismounted.Run`). The game plans the rider's own way to the target. Then it goes back along that way, 2 m at a time, and asks for a whole horse plan to each point until one works. A horse may not pass an ordinary house door, so every point in the same room gets the same answer, "the way in is locked". Horse and rider stand still until the search is through.

Seen in the log of a long run on 2 January 2027: a town horse about 560 m from its target asked 21 times from the same spot, 20 of the answers were "locked". That took 200 clock ticks, about 5 minutes of game time, which is a few seconds at normal speed. It was the only long case in that run and there was none in another run of the same day. The path is the same for a played rider with an order indoors (read from the code, not seen in a log). With our background route plans each question costs about 10 ticks; in the plain game the same plans probably cost frame time instead (a guess).

## The fix

A hook on `Route.PlanToPoint`. It acts only for a horse that is just being dismounted and asks for itself. When a point in a room (lot, floor and room number, never room 0) is answered with `FailedBecauseDestinationPortalLocked`, the room is remembered for this one search. A later point in the same room is not planned: the failed answer stays and the game goes on to its next point.

- Yard, street and porch are room 0 and are always asked. So is the place where the horse stands.
- A barn with a horse door does not answer "locked", so a horse still goes in.
- "No path" and other answers are not remembered.
- No door, lock, order or place is changed, and nobody is teleported by this. The game's own ways out after a failed search stay.
- The player may save while the horse waits for a plan. The hook keeps no object of our own classes during that wait, because the game could not save the horse's task then. The notes are cleared when the world is left.
- A door unlocked during the few seconds of one search is noticed at the next order, not in the same search.

It works with and without `mountspot` (docs/12776): that one looks for another place around the horse after the search has failed, and plans to the jig and not to a point.

Not covered: the first plan into each room is still made, and so are failed plans outdoors. How many rooms the logged case had is not known, so the gain there is an estimate.

## Test

`dismountroom-force`, in a world with a community building, with Pets. A test horse and rider are set down 25 m or more from a building. The check goes round all community lots from one side first, then from the other sides, and takes the thing farthest from a door in up to 4 rooms of each. It picks a room with the game's own questions: at least 4 plans must go to a room that has already answered "locked", and a later plan outdoors must work, otherwise the answer is SETUP with the number of each reason. Then the rider gets the game's order to dismount with "go here" in that room as the next order.

- Off: 4 or more plans into a room already known as locked: BROKEN.
- On: no such plan, 4 or more left out, no outdoor point left out, and the place to get off within 3 m of the one in the off arm: FIXED.

Not in the test: a barn with a horse door, and a closed yard behind a house.

# 12783. Pets pick a place they can get to (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetPlaces.cs`, checks `PetPlacesChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petpuddle` | on | 125840-125846: the game's first puddle is not the nearest (off) / sent to one with a way (on) / errors / not asked again yet / another than the game's first / plans without a way / offers to play refused (125847-125849 spare) |
| `petrug` | on | 125850-125854: a rug with its middle taken (off) / sent to a place (on) / errors / not the middle / offers refused (125855-125859 spare) |
| `petcircle` | on | 125860-125863: the four circles are not equally good (off) / circle chosen or roaming (on) / errors / roaming instead (125864-125869 spare) |
| `petpond` | on | 125870-125877: no way (off) / at the water (on) / errors / plans without a way / more of the bank / nowhere / another spot than the game's / offers rested (125878, 125879 spare) |

## What the game does

- **Puddle** (`Sim.PetPuddleInteraction.Run`, drinking and playing): it takes the first puddle of the engine's list that has nothing standing on it. Distance and way are not looked at. People who splash sort by distance and plan up to three.
- **Rug** (`Sim.PetPlayOnCarpet`): the offer asks only whether a rug is in the room. The cat then walks to the exact middle of one, which is under the table in most dining rooms.
- **Circle** (`GameObject.CreateCircularPath`, called by `RunAround`): one of four circles is drawn by chance. Only pools are looked at, not walls or the edge of the lot. A big dog's circle has a radius of 4.3 m.
- **Pond** (`Sim.DrinkFromPondAutonomously`, `Terrain.DrinkFromPondHelper.RouteToDrinkLocation`): the first spot of the lot's water, six places on the bank around it, one plan. When it fails, the same spot is tried the next time.

## The fix

- `petpuddle`: the puddles are sorted by distance and up to three are planned, one per tick. Puppies and kittens do not try a puddle a storey away. When none has a way, the pet does not plan again for 10 minutes, unless a puddle comes or goes, and playing in a puddle is not offered to it for that time. Other pets are not affected. The game runs this order beside the queue, where the pet still carries the reason its last order ended with; that one does not stop the search. The pet stops when it is called away, leaves the lot or gets another order.
- `petrug`: the middle if the cat can stand there, else a free place half way to an edge or towards a corner, else the next rug, else the carpet as the game searches it. The offer asks the same and keeps the answer for 10 minutes per room and kind of pet. In a room without a rug everything stays the game's (and `carpetfailmemo`'s).
- `petcircle`: for each of the four circles the points in the pet's own room are counted, without a plan. One of the best is drawn. With fewer than 3 good points each way the pet roams, as it does in half of its runs anyway. When all four are equally good the choice is as before.
- `petpond`: up to three spots of the lot's water, nearest first, then once 24 places around the nearest. An animal that stands at the water drinks there. When all of that fails, drinking is not offered to this animal on this lot for 3 hours. Another animal there, which may stand on the right side of the fence, is still offered it.
- The short memories end when a door or gate of the lot is set, moved, locked or unlocked.

Only orders the game gave by itself. A player's click on a pond goes the game's way, and so does a ridden horse. Locks count as before. Nobody is moved.

Not covered:

- The offer to drink from a puddle stays while the 10 minutes run, because its test lies in a generic base class that is not swapped. Such an order then ends at once, without a plan; counter 125843 shows in a long run how often.
- The engine call for the spots of a lot's water is not read: whether one pond gives one spot or more is printed by the check. The 24 places are there for the case of one.
- The offer to drink from a pond still looks at the first spot only to tell a pond from a dry place.
- Walls inside the circle when the room reaches around a corner: points in the same room count as good.

## Test

`petpuddle-force`: three puddles on the lawn of the home lot, the first of the game's list inside a ring of 24 chairs, an own cat before the ring. It gets the game's own order to play in a puddle, started beside the queue as the game does, with the reason of an earlier order still on it. Then only the shut puddle is left, and after one try the offer is asked. `petrug-force`: an own rug on the lawn with a chair on its middle, which stands for the table; then the whole rug is covered and the offer is asked. `petcircle-force`: a dog stands where one side is open and another leads off the lot or into the house, and the circle is asked for 12 times; then in a small room. `petpond-force`: a dog by the water of a community lot, with chairs on the places the game tries. The rest of 3 hours is set by hand there, and the offer is asked with and without it. That a second animal is still offered the water is not tested: the check has one dog.

`petcircle-force` has one more step that proves nothing about these switches. It plans the walk of a dog to its ball the way the game does, at eight places, and after a failure once more with the ball ignored and once to the same point. It prints the answers, for a fault seen in the logs whose cause is open.

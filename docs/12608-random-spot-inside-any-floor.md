# 12608. A random spot inside a house, on any floor (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2272a). Source `mods/ts3fixes/src/InsideFloor.cs`, check in `InsideFloorChecks.cs`. No tuning file changes, nothing in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `insidefloor` | on | 120933-120935 |

`Lot.GetRandomPosition(insideValid, outsideValid, ...)` draws a place on the lot and walks a shuffled list of the floors 0 to 4. When only inside spots are allowed it also wants the four points half a metre around to be in the same room, so that a spot is not in a wall. That test uses `World.GetRoomId(Vector3)` with the height of the corner of the lot, not of the floor it has just picked. Upstairs the rooms never match and the spot is thrown away. docs/728 measured it (60 of 60 at level 0) and left it as a lead.

Who asks for inside spots only: burnt floors, puddles, rat holes and graves of the fire fighter, repairman and ghost jobs (`FireDamage`, `Flooding`, `Rodents`, `BurialGround`), the fires of a fire fighter job (`FireFightingJob.FindIsolatedFirePosition`), objects placed in a house by `GlobalFunctions.PlaceObjectOnLot`, bedtime at a slumber party, cats that look for prey.

Fix: for these calls the same draw is made with the neighbours asked on the same floor. The number of draws, the terrain types and a floor list given by the caller are EA's. `randposbasement` (docs/728) adds the basements as before. Lots with apartments keep EA's way, because their other rooms belong to other households. When the switch is off, or on an error, EA's own method runs.

The hook is the one of docs/728; it has one line more.

## Result (solo-2272a, Sunset Valley, simler90's core)

| | Off | On |
|---|---|---|
| 12 random inside spots in each of 26 lived-in houses | 288 on the ground floor, **0** on other floors, 24 draws without a spot | 172 on the ground floor, **134** on other floors, 6 draws without a spot |

Every spot was in a room and at the height of its floor. Errors 0.

Every house got some spot in both arms.

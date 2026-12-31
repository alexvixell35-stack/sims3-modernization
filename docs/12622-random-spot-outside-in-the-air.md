# 12622. A random spot outside a house (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2323a). Source `mods/ts3fixes/src/OutsideFloor.cs`, check in `OutsideFloorChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / ground / errors) |
|---|---|---|
| `outsidefloor` | on | 121030-121032 |

## What happens

`Lot.GetRandomPosition(insideValid, outsideValid, ...)` draws a place on the lot and walks a shuffled list of the floors 0 to 4. The first floor whose room fits wins. "Outside" is room 0, and the air above a garden has room 0 on every floor. So over open ground each floor up to the highest one of the lot is as likely as the others, and all but the ground are air: four in five on a lot with five floors. docs/12608 is the other half of this function, the spots inside.

Nobody can walk to such a spot. Callers that ask for outside spots without naming a floor:

- `LotManager.RunStuckCheckHelper`: every night a Sim who has not moved for 20 to 60 minutes gets up to 5 random outside spots (`kNumberOfPlanAttemptsForStuckSim`), three rounds long. When no walk is possible the Sim is reset. On a lot with five floors that is 0.8^15, about 3 or 4 in 100 for a Sim who can walk anywhere [calculated for a lot with open ground, not measured]
- tag, fetch (dogs and werewolves), cats that look for prey outside
- a meteor shower on a random lot, the visitors of an alien invasion
- `GrimReaperSituation`: puts the Reaper on such a spot when there is no room beside him

`stuckhbskip` (docs/163) already leaves houseboats out of the nightly check, for the same kind of failed walks.

Seen in a natural run (Isla Paradiso): one young pet had 5 failed walks out of 5 in each of three rounds on two nights, from the same place, with goals up to 11 m above it. Later it walked home from another place, so it was not stuck.

## The fix

When the spot is outside, above the ground, and has no solid floor under it (`World.HasSolidFloor`, what EA's puddles ask too), one more spot is drawn with the ground as the only floor. If the lot has none, EA's spot is kept. Balconies and roof terraces count as before. A caller that names its floors without the ground keeps EA's way.

The hook is the one of docs/728 (`RandPosBasementHook`).

## Result (2026-12-31, run solo-2323a)

Sunset Valley, simler90's core in the game, switch off then on in one load, 15 random outside spots on each of 40 lots, errors 0.

| | Off | On |
|---|---|---|
| On the ground | 315 | 592 |
| On a balcony or terrace | 11 | 8 |
| In the air | 274 | 0 |

So over a whole town 46 in 100 spots were in the air, not 4 in 5: only floors up to the highest one of the lot count. The share, and with it the chance of a nightly reset, is high on tall lots and zero on a lot with one floor. Not tested: the games and the nightly check themselves.

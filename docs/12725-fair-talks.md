# 12725. Worries of young adults, talks about snow, a wedding abroad and a revived child's school (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-03a). Sources `mods/ts3fixes/src/FairTalks.cs` and `FairTalksChecks.cs`. No tuning file changes, no type of ours in a save. Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `shareworries` | on | 123890-123892: young adults left out (off) / added (on) / errors |
| `snowtalk` | on | 123900-123902: listener loses the moodlet (off) / gets it (on) / errors |
| `tripanniversary` | on | 123910-123912: couples without an anniversary (off) / made (on) / errors |
| `revivedschool` | on | 123920-123922: revived without a school (off) / school given (on) / errors |

The first two count once per world load, not per talk.

## What happens

- **Share Worries**: the shipped talk data allows it for teens, adults and elders, on both sides. It is the only talk with these three ages that leaves young adults out. So a Neurotic young adult with a stress moodlet never gets it, by order or by free will, and nobody can share worries with a young adult. That the game's makers did not mean this is likely, not provable.
- **Talk About Snow**: in all three results the listener has "remove Small Talk" where the talks about rain, hail, fog, cold and heat have "give Small Talk". Only the speaker gets the moodlet, and a listener who had one from an earlier talk loses it.
- **Wedding on a trip** (`Relationship.CopyRelationship`): on the way home the game copies the marriage into the relationship at home, but not the wedding anniversary. In World Adventures towns there is none to copy, because there are no seasons. In Oasis Landing it stays behind. Nothing makes one later, so the couple never has an anniversary.
- **Revived child** (`Urnstone.GhostToSim`): death ends school. `GhostToPlayableGhost` gives a school back, `GhostToSim` does not. So after the genie's wish, the Reanimate spell or ambrosia there is no school until the player leaves build mode or loads the save.

## The fix

- **The two talks** are changed in memory when a world has loaded, and only while they are exactly as the game ships them. A mod that tunes them wins. With the switch off they go back at the next world load.
- **Anniversary**: after the game's copy, a pair whose wedding was in the game and that was not married at home before gets an anniversary for that day, as the game makes it at a wedding at home. No time passes at home during a trip, so that is the day of the wedding. Only at home and with seasons. That is also so for a spouse met on the trip: the game makes their relationship at home from its short notes about travelling Sims, as married already, a moment before the copy. Those notes do not say that the wedding was in the game, so the fix asks for that too. Couples who were married before the trip, or made as a couple in Create-a-Sim, are left as they are. `tripclockstamp` hooks the same method for the dates; the two do not touch each other's values.
- **School**: a moment after the revival, a child or teen without a school is given one with the game's own `SimDescription.AssignSchool`, which refuses boarding school and a friend who is still a doll. The short wait lets `savedsimkeep` hand the old school back first, with its grades. Not on trips, where there are no schools.

Not covered: couples who came home from such a trip before this fix. They look the same as couples who married before Seasons was installed. Also not covered: a couple that divorced at home and married again on a trip during which one of them aged up.

## Test

`shareworries-force`, `snowtalk-force`, `tripanniversary-force` and `revivedschool-force`, each with test Sims of its own that are taken away again. No world is left: the copy step of the way home is called directly, both ways round as the game does, with a relationship set to married. A spouse met on the trip is made with the game's own step for it. No real trip is made. The checks of the two talks first say whether the real world load of that session had changed the talk; if not, they say WRONG. Then they put it back and do the step of a load again. No snow is needed for the talk, because the weather is asked only in the menu.

## Result (2027-01-01, run multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `shareworries` | Young adults cannot share their worries | They can, with each other and with adults. A child still cannot |
| `snowtalk` | After 3 talks about snow only the speaker has the moodlet, and one the listener had is lost | Both have it. Rain already gave it to both |
| `tripanniversary` | Who marries on a trip has no wedding anniversary at home | They have one, on the right day and with its alarm, also with a spouse met on the trip. Married before the trip: unchanged |
| `revivedschool` | A child who is brought back to life has no school | Has a school again, with a place to go to |

Forced: the game's own code was called with test Sims. No real trip. The two talks were also changed by the real world load of this game.

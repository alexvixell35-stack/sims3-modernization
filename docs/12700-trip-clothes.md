# 12700. Work clothes after a trip, chess with Death, and three more slips (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2416a and solo-2416e). Source `mods/ts3fixes/src/TripClothes.cs` (checks: `TripClothesChecks.cs`). No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `tripclothes` | on | 122970-122972: work clothes emptied with the copy (off) / kept (on) / errors |
| `deathchess` | on | 122980-122983: matches without a winner (off) / put right (on) / errors / looks at which Death went on waiting |
| `lostmemories` | on | 122990-122992: pages without their Sim (off) / given their Sim (on) / errors. Repeated events count each time |
| `gossipquiet` | on | 123000-123002: pop-ups of two Sims who are not the active one (off) / left out (on) / errors |
| `shortseason` | on | 123010-123012: anniversaries missed (off) / celebrated (on) / errors |

## What happens

- **Work clothes.** A trip makes a travelling copy of the Sim. On the way back `SimDescription.MergeTravelInformation` gives the Sim at home the outfit list of that copy, the same object. At the end the copy is thrown away: `Dispose` leaves all its jobs, and `Occupation.RemoveAllExcessOccupationOutfits` empties the work clothes of the shared list and frees them. Later the game sees that there are none and puts on the standard uniform. School does the same. It also happens on the way out to a place that still keeps the family from an earlier visit.
- **Chess with Death.** `ChessTable.PlayChessWithDeath` ends Death's match at once when nobody sits opposite: the challenger cancelled, found no way, or is still walking. `GrimReaperSituation.PostChessMatch` knows only "Death has won", so every other end counts as lost by Death, and the dead Sim comes back.
- **Memories.** "Brother or sister was born" is made about the parent and then asked whether that Sim is the baby. "Copied homework" and "Slept at X's house" are made about nobody, because the event does not name the other Sim. All three are dropped.
- **Gossip.** `SocialCallback.OnGossip` shows its pop-up only when one of the two is the active Sim. `OnGossipAboutOther`, just below it, does not ask.
- **Anniversaries.** An anniversary keeps the day within its season, counted from 0. When the season was made shorter and that day is gone, `Anniversary.CheckForAnniversary` wants to take the end of the season, but its sum is never true on the last day. The yearly work anniversary with its bonus uses the same test. In a season that is cut while it runs, the same lines are true every day until its end.

## The fix

- `tripclothes`: just before a copy is thrown away, and only if its list is the same object as that of the Sim who took it over, the copy gets an empty list. The Sim's clothes are not touched or copied, so nothing is freed twice, and the copy has nothing left to free. Every way a copy is thrown away goes through the same `Dispose`: on the way home, on the way out, and for a Sim who grew up on the trip and for a grave.
- `deathchess`: Death stays at the table while the challenger still has his order, one hour at most from sitting down. Until then nobody else can take the chair opposite: the table reads as full for other Sims, also for a ranked challenge: that order marks the table for its two players at once, and the match with Death would have been booked as theirs (read from the code, not in the check). A match that ended without a winner runs the game's own `ClearChessData`, which is also what happens when Death cannot reach the table. The dead Sim stays dead. A match with a winner is as before. The fix follows each match from Death's first minutes at the table and keeps in mind only that nobody has won yet. This is not saved, so after a load a running match ends by the game's old rule, and a Sim who was won back is never lost by it. A challenger who is himself a playable ghost counts like any other. Together with `ghostspawnresurrect` (docs/5801) on the same method: that one still covers a full world of ghosts after a won match.
- `lostmemories`: the page about a birth is about the first baby. Homework is about its owner. The night is about the sleeper's partner if that Sim lives there, else the only grown person at home, else the only grown person who lives there; with two or more no page is written. A playable ghost who lives there counts like the living. The game's own question, the pause between two equal pages and the number of pages stay.
- `gossipquiet`: the rule of `OnGossip`. When there is still a trait to pass on, the game's code runs as before. Else the text is still made up, because that uses up the piece of news and can teach the listener a trait of the speaker. Only the notice is left out.
- `shortseason`: on the last day of the shorter season, once per season. A season cut while it runs celebrates once too. Nothing is celebrated again that was already celebrated before the cut, and a couple who married or a Sim who was hired in this very season has to wait a year (the job is looked up; the check covers the wedding only).

## Not covered

- Work clothes that are already lost. The favourite meal memory has the same fault, but the code does not say which Sim is meant.
- Twins give one sibling page. In a home with two grown hosts no page is written for the night.
- A Sim who already sat at the table, or was on the way to it, when the challenge was made can still play against Death in the challenger's place, and that match counts, as in the unchanged game.
- A match with Death that is saved and loaded while it runs: if nobody wins it, the dead Sim comes back as before.
- After an hour of waiting Death leaves, and the challenger's order to play stays in his queue.
- "Once per season" in a season that is cut while it runs is not remembered over a load.

## Test

`tripclothes-force`, `deathchess-force`, `lostmemories-force`, `gossipquiet-force` and `shortseason-force`. No real trip is made: the copy, the merge and both ways to throw it away are the game's own code, called by hand. No real chess match is played: Death's look at the empty chair, "somebody has won" and the end of the match are called by hand. The load during a match is played by forgetting what the fix knows.

## Result (2027-01-01, runs solo-2416a and solo-2416e)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `tripclothes` | After a trip there or back, none of the work clothes are left | All are left; everyday clothes are kept in both |
| `deathchess` | Nobody won, and the dead Sim comes back. Death stops waiting while the challenger is on his way, and a third Sim may take the chair | The dead stay dead, Death waits up to an hour, the chair is kept. A challenger who won still gets the Sim back |
| `lostmemories` | No page for a new sibling, copied homework or a night at somebody's house | One page each |
| `gossipquiet` | Two neighbours gossip: one pop-up | None. With the selected Sim one in both, and traits are learned in both |
| `shortseason` | Season of 7 days: married on day 7 or 10 is never celebrated. Cut while it runs: celebrated every day | Celebrated once, on the last day. Nothing twice, and nothing for a couple who just married |

Forced: the game's own steps were called with test Sims. No real trip, whole chess match or real season was played. The ranked challenge at a kept table wasn't tested. Not seen in a natural run.

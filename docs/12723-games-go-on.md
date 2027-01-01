# 12723. Play that goes on, wedding guests, meditation hours and bills on a trip (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-02a and multi-03a). Sources `mods/ts3fixes/src/GamesGoOn.cs` and `GamesGoOnChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `dollhousequeued` | on | 123800-123802: play of others ended (off) / kept (on) / errors |
| `weddingguests` | on | 123810-123812: guest lists with people who should not be on them (off) / cleaned (on) / errors |
| `meditatehours` | on | 123820-123822: meditations counted too long (off) / put right (on) / errors |
| `billstrip` | on | 123830-123832: bills lost (off) / put in the mailbox (on) / errors |

## dollhousequeued

The game runs `Cleanup` for every order that leaves a queue, also for one that never began. `DollHouse.Play.Cleanup` calls `StopSocialPlay` without asking whether this order had begun. Three children are told to play at a dollhouse, and two of them get the two places. When the third one's waiting order is then cancelled or finds no place, the two stop gaining relationship, although they go on playing. (On a dollhouse nobody has used yet the game stops offering the order once both places are taken. After the first finished play it may still offer it, because the game gives a place back twice. That is not changed here.)

With the fix the play stays as it was when the order never began. The rest of the cleanup runs as before. An order that began still ends the play together.

The domino table has the same fault and ends the whole game. That half is `dominoqueued` (docs/12401, pull request 1892), so it is not built here again.

## weddingguests

`ResortManager.TryHaveWedding` draws up to four guests from all people without a home: first the relatives of the couple, with no test at all, then anybody young adult or older. Neither list asks for a job, a species or what they are doing. The guests drop everything, change clothes and appear at the resort tower.

With the fix both lists hold only humans, teen or older, without an active role or service, who are in no situation (service, party, visit, group or date), not at work, not on the played family's home lot and not in the middle of something with a played Sim. When too few are left, the wedding has fewer guests, which the game allows.

The couple is drawn by another question and is not touched, so `resortweddingpair` (docs/9800) works with this in either order.

## meditatehours

`MartialArts.Meditate` adds `DateAndTime.Hour + DateAndTime.Minute / 60`. `Hour` is not rounded and already holds the minutes, so 20 minutes count as 40. The number is shown in the skill journal and decides the Master of Meditation challenge (150 hours).

The fix notes the time where the game begins to count and sets the number right after the addition, before the game looks at the challenge. Hours counted before stay as they are. The challenge takes longer than players are used to.

The noted start is not saved. When a game is saved in the middle of a meditation, closed, started again and loaded, that one meditation is counted the old way.

## billstrip

Get Mail puts the bills in the Sim's pocket. A bill is never packed for a trip (`Bill.ExportContent` is false), and on return the game empties the traveller's pocket in the home town and fills it from the trip. The bill is gone and was never paid. `Household.UnpaidBills` was set to 0 when the bill was written, so the debt is written down nowhere.

With the fix the bills in the travellers' pockets go back into the mailbox at home when the trip begins, before the town is saved. They keep their age and their one alarm, like bills that were never taken out. `tripbillsmerge` (docs/2052) carries `Household.UnpaidBills`, which is the next bill and not this one, so nothing is counted twice. Without a mailbox at home nothing changes. Bills of Sims who stay at home stay where they are. The family inventory takes no bills, so it is not searched.

## Test

- `dollhousequeued-force`: two test Sims play together at a dollhouse made for the test on the home lot, a third one's waiting order is cancelled by the game's own code. Then a player whose order had begun stops, which must end it.
- `weddingguests-force`: seven test townies, and the game's own two questions for guests. No wedding is held, so the walk from the tower and the outfit are not seen.
- `meditatehours-force`: a test Sim really meditates, is stopped at the first look after 20 minutes, and the number is compared with the clock since the game began to count.
- `billstrip-force`: two bills in two pockets, then the game's own first step of a trip with trip data made for that moment. No trip is made, so the return is read from the code only.

Each test takes its Sims, bills and dollhouse away again when it has given its counters.

## Result (2027-01-01, run multi-02a and multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `dollhousequeued` | Two play together and a third order waits. When the third is cancelled, the two stop playing together | They go on. A player who stops still ends it |
| `weddingguests` | A child, a shop worker on her shift, a friend already on the lot and a dog are asked as guests | None of them. A teenager and a free Sim are still asked |
| `meditatehours` | 21 to 25 minutes of meditation count as 47 | 25 to 29 minutes count as 28 |
| `billstrip` | A bill in the pocket of a Sim who leaves on a trip stays there | It goes back into the mailbox. Who stays keeps hers, and bills still to come are unchanged |

Forced: the game's own code was called with test Sims and objects. No real trip or wedding. The first run had no free house for the bill test; the second one showed it.

# 12715. Parents away: descendants, a firefighter, a roommate and a party (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2430a). Source `mods/ts3fixes/src/ParentsAway.cs` (checks: `ParentsAwayChecks.cs`). No tuning file changes, nothing new in a save.
Four bugs of the game around the free vacation of the parents (Generations). How that vacation works, and our older fixes for it: docs/210. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `heirsstay` | on | 123470-123472: Sims whose families of the future were dropped (off) / kept (on) / errors |
| `firevacation` | on | 123480-123482: bodies made on the vacation, pockets lost and vacations that never end (off) / prevented, given back or ended (on) / errors |
| `roommatevacation` | on | 123490-123492: times the game asked with roommates counted as parents (off) / left out (on) / errors |
| `partyvacation` | on | 123500-123502: times the game asked for an offer while a parent has a party: allowed (off) / held back (on) / errors |

## What happens

- **The family in Oasis Landing** (`FutureDescendantService.HouseholdSimRemoved`). When a Sim's body goes, `SimDescription.CreatedSim` reports it to the household as "a Sim was removed", and the household tells the descendant service. It drops every future family that starts from this Sim, alone or with the spouse: a childless Sim, as a child or a single adult is. (For a Sim further up the line it only clears an entry that is built again.) But the body also goes for boarding school and for the free vacation. The next trip finds no family for that Sim, makes a new one and deletes the old one.
- **The firefighter** (`ActiveFireFighter.RegularWorkDayGoToWorkHandle`). The work alarm belongs to the description and survives the taxi. It finds no body and makes one on a random lot. When the vacation ends, `BringAdultsBackToWorld` skips everybody who has a body, and `ResetStatics` forgets what the taxi took from the pockets. If nobody else was away, nobody drives home, and only that drive ends the vacation: it goes on for ever, and no new offer comes.
- **The roommate** (`ParentsLeavingTownSituation.TryGetAdultsAndTeens`, `HouseholdContainsValidTeenAndAdults`). Every young adult or older in the household counts as a parent, NPC roommates too. The taxi takes the roommate's body away, `RoommateManager.HouseholdSimChanged` takes that as moving out, and after two days a normal family member comes back.
- **The party** (`HouseholdContainsValidTeenAndAdults`). Only children are asked whether they host a party. When a parent is the host and the player says yes, the party ends without a word as soon as the taxi has left.

## The fix

- `heirsstay`: the service is not told while the Sim is still a member of the family. Every real way out takes the Sim off the member list first, then reports: `Household.Remove` (moving, death, deleting) and the moving screen. Those work as before.
- `firevacation`: no work call for a firefighter without a body who is on the vacation. An adult who has a body when the vacation ends, for whatever reason, gets the stored things and bot chips. Things that are in an inventory again, and chips the bot has, are not given twice, and a Sim has one phone afterwards, of whatever kind: the stored one, or the new one if it is in use at that moment. The things are also given back when the vacation is ended early by a reset. When the game makes no body at the end, so that nobody drives home, the vacation is ended, also when nothing was stored.
- `roommatevacation`: NPC roommates are left out of the travellers. A home whose only adults are roommates gets no offer.
- `partyvacation`: no offer while a parent is host of a party, planned or running, or of a visit of foreign friends. The household's own alarm asks again later. A teen's party does not count, as before. The game asks the same question for a teen's wish that the parents leave town, so that wish isn't shown either while no offer is possible.

The hooks on `BringAdultsBackToWorld` and `CleanUp` run together with those of docs/210, in either order.

## Not covered

- Descendants that were replaced before this fix stay strangers, and a roommate who has become a family member stays one.
- A roommate whose body goes for another reason is still taken off the list.
- A pregnant roommate, or one in daycare work, still holds the offer back, as before.
- A party that is planned after the yes to the vacation still ends with it.
- A parent who died or left the family during the vacation is still handled as the game does it (docs/210, `vacreturnskip`).
- A phone that was stored is lost when the Sim is using the new one as the vacation ends.
- Other things the game gives to every new body, such as a magic wand, can be there twice for a Sim who was in town already.

## Test

`heirsstay-force`, `firevacation-force`, `roommatevacation-force` and `partyvacation-force`. All Sims are made by the test. In `heirsstay-force` a child loses the body and a grown Sim really leaves the family. In `firevacation-force` a real vacation starts, the taxi's own "time is over" path takes the parent away, the game's work call runs on a stand-in job, and the vacation is ended by the game's own call; for the second half the parent is put in town by hand if the work call did not do it, and has a phone of another kind than the stored one. Two more vacations follow: one where the new phone is in use at the end, one where nothing was in the pockets. The question to the player is not shown in any of them.

## Result (2027-01-01, run solo-2430a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `heirsstay` | A child without a body at the moment, still in the family, loses the family in the future | The child's future family stays. That of a grown Sim who left the family still goes |
| `firevacation` | The work call makes the parent a new body in town. At the end the apple from the pocket is gone and the vacation never ends | The parent is not called. At the end the apple is back, there is one phone, nothing twice, and the vacation is over. Also with the phone in use and with nothing stored |
| `roommatevacation` | The roommate travels along and is no roommate any more; a home with only a roommate gets the offer | The roommate stays home and stays a roommate; no such offer |
| `partyvacation` | The offer comes although the parent has planned a party | No offer then. After the party, or for a teen's party, it comes as before |

Forced: the game's own steps were called with test Sims. No vacation was played from start to end. Not seen in a natural run.

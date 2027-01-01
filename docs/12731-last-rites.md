# 12731. The right funeral, the booth of the dead, and one duel each (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a). Source `mods/ts3fixes/src/LastRites.cs`, checks in `LastRitesChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `funeralwish` | on | 124120-124122: wrong Sim or wrong offer (off) / put right (on) / errors |
| `boothheir` | on | 124130-124132: booths about to be destroyed (off) / handed over (on) / errors |
| `duelonce` | on | 124140-124142: second calls, second duels and duels without a show (off) / left out (on) / errors |

## funeralwish

A lot remembers one dead Sim, the last who died on it (`Lot.LastDiedSim`), and nothing ever clears it. The phone offers a funeral when the field is filled, and `Funeral` takes its Sim from it. The wish "Have a funeral for X" compares that Sim with X. The wish listens only to parties its own Sim throws. So with two deaths at the same home, or a parent who died in another house, the wish cannot come true. And a funeral is still offered for a Sim who has been brought back to life.

Now `Phone.CallThrowParty.HaveParty` runs with the right Sim in the field, and the old one is put back after it. In this order:

1. the last dead Sim of the lot, if the Sim on the phone has promised himself a funeral for him;
2. another dead Sim the Sim on the phone has promised himself a funeral for; one whose funeral is arranged already comes last;
3. the last dead Sim of the lot as before, if he is still dead and not a ghost who lives in a household.

If nobody is left, the row "Funeral" is not offered.

A wish for a ghost who lives in a household does not count, as in the game's own test of that wish.

Not covered: the Sim with the wish must make the call himself, as in the game; a wish of another family member changes nothing. The player cannot choose between two wishes. A stranger who died in the house before the family moved in is still offered.

## boothheir

(Showtime) When a Sim of the played family dies, his pocket goes to the oldest family member (`Sim.MoveInventoryItemsToSim`, `Inventory.MoveObjectsTo`). Taking a DJ booth out of the pocket writes him as its owner. His body still exists, so the booth refuses the pocket of anybody else, and what is refused is destroyed. A move of one Sim out to no lot uses the same call.

Now the booth is handed over before the rest and belongs to nobody, like a bought one. A child cannot carry one: then it goes to the family inventory. A booth that was only lent goes back to its owner if he is a played Sim. The family inventory itself takes everything in the game's own code (`heirfamilyinv` uses that when there is no heir). But the booth then lies there as the dead Sim's, and nobody could put it in a pocket while his ghost is out. Now it is nobody's there too.

Not covered: the boxes, rings and balls of a magician or acrobat belong to the job: an heir does not get them, as before, and in the family inventory they stay the dead Sim's.

## duelonce

(Showtime) The host of a SimFest has three lists: duels, players, other performers. A duel puts both Sims on the first and leaves them on the others.

- `Proprietor.GetNextContestantAndRemoveFromList` does not ask whether a Sim has performed. He is called again, may not perform, and the stage stays empty until the host looks again after 10 minutes. Now it takes the next one.
- A Sim with two duels gets both judged against her last opponent, so the prize of the first can go to the wrong one. Now a Sim has one duel in a SimFest: `PerformanceCareer.CanChallengeSimToPerformanceDuel` (the talk menu and the list on the phone) says no, and so does `Proprietor.AddPerformanceDuelToSimFest`.
- If neither Sim of a duel finished a show, the last order of the SimFest reads the name of a winner who does not exist and breaks off: no good night, and later duels are not paid. Now such a duel is dropped before that order runs.

Not covered: if a Sim calls two others by phone before the first has arrived, the second one comes and stays as an ordinary performer, without a message. The menu row on the phone is still there for a Sim who has a duel, with nobody in the list.

## Test

`funeralwish-force`, `boothheir-force` and `duelonce-force`, each in one step with Sims made for it. They run the game's own funeral and wish test, its hand-over, and the host's lists, judge and last order. The phone's own `HaveParty` runs for a Sim nobody plays, who is hung up on at once; that shows that the hook is in place. The party window, a stage, a real SimFest and the two menus of the challenge are not run.

## Result (2027-01-01, run multi-05a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `funeralwish` | Your Sim wishes a funeral for Ada, Bob died last: it is for Bob, and the wish stays open. Somebody who lives again is still offered | It is for Ada and the wish comes true. Without such a wish, or when only another member has one, it stays Bob's. Nobody is offered who lives again |
| `boothheir` | The booth is gone for a grown heir and for a child | The grown heir has it. For a child it is in the family inventory, where a grown Sim may take it |
| `duelonce` | 3 of 6 calls to the stage are for Sims who had their show. Two duels for one Sim, and the first does not go to its winner | 2 calls, none twice. One duel, with the right winner |

Forced: the game's own code was called for each case. The party window and the challenge menus were not opened, and no SimFest was held.

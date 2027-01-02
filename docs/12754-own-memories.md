# 12754. Three memories that never come (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-22a). Source `mods/ts3fixes/src/OwnMemories.cs`, check `OwnMemoriesChecks.cs`. No tuning file changes. Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `hostmemory` | on | 125000-125003: events by the Sim himself that were not asked, a memory due or not (off) / memories given (on) / errors / asked, and no memory was due (on). Compare the first with the sum of the second and the fourth |
| `petmemory` | on | 125010-125014: people not told (off) / memories given (on) / errors / no text for the memory / people told who got no memory (on) |
| `wishmemory` | on | 125020-125022: wishes without a memory (off) / wishes passed on with the revived Sim (on) / errors |

The other numbers up to 125039 are spare.

## What happens

`LifeEventManager.ProcessLifeEvent(Event)` looks up the memories that belong to an event. Some are marked `SatisfiableByThirdParty`. Those are asked for everybody of the played family who is a teen or older, except the Sim who did it (`e.Actor`).

- **Host.** That is right when the memory is about the Sim who did it. Three memories are about the owner instead, and there the one who did it is left out:

| Memory | Event | Left out |
|---|---|---|
| Great birthday party (405690647) | `kPartyOver`, sent with the host | The host who aged up at the own party. A Sim living alone never gets it |
| 13 perfect fish (3074810660) | `kPutFishInFishbowl` | The Sim who puts the last fish into a bowl. A fish tank sends the event once for every person of the household, so there only a Sim living alone is left out |
| All hidden islands (256311295) | `kDiscoveredUnchartedIsland` | The Sim who finds the last one. No such event comes afterwards |

- **Pet.** The social worker takes children and pets in the same step (`GrabKidsRegularRouting.Init`). Only for a child does it send the event "taken by the social worker". The game has a memory for a pet too (191068922, with its own text), which waits for that same event.
- **Wish.** A genie's wish sends "resurrected" with the wisher as the actor and the revived Sim as the target. The memory (861743731) is made about the actor, and its test wants the target. The two are never the same Sim, so nobody gets it.

## The fix

- `hostmemory`: after the game's own round, the Sim who did it is asked too, by the game's own method for one Sim, if a teen or older and of the played family. Only for the three memories above; for most others the Sim who did it is the one the memory is about.
- `petmemory`: the event is made for each teen or older person of the household, as for a child, and given to the memories only. The celebrity system listens to the same event and would count it as a disgrace.
  - By then the pet has left the family. An ordinary pet is in the adoption pool. A pregnant pet, a ghost without a gravestone, or a pet that had to make room in a full pool is in no household, and the game could not find it by its number, so it would make no memory. The fix therefore puts the pet into the game's own record of the subject, which the game otherwise fills with that search. This part of the record is not saved; the name in the memory is.
- `wishmemory`: the memories get the event with the revived Sim in both places. The wisher and the family are then asked about the revived Sim. Wishes and everything else still get the game's own event.

The game still decides whether the memory is due, keeps it to one, shows it and saves it. The memories for the fish and the islands stay hidden unless that is the Sim's lifetime wish, as in the game.

**Beside other fixes.** `lifeeventidfirst` (docs/622) and `memoryfirst` (docs/12579) sit on the same method and call on to this one, in either order. `wishresurrect` (docs/2902) helps when the event has no target, as after ambrosia. This one is about the genie's event, which has one, and works with or without it.

Not covered: memories that were missed before. A pet that the game deletes at once, because the adoption pool did not take it, is gone before its turn; then no memory comes. The memory after ambrosia is left to `wishresurrect`.

## Test

`hostmemory-force`, `petmemory-force` and `wishmemory-force` hand the event to the game's memory system and count the pages in the books of the played family. Each first shows that the page is possible at all. During the step the pages of that memory are laid aside and the queue that shows new ones is off; both are put back, so nobody keeps a page of the test.

Simulated: the good outcome of the party and who aged up at it; "13 perfect fish" counts as 0 and the list of found islands is empty for that step; the wish is the game's event, without the lamp. For the pet, the game's own step runs with a test dog and without a social worker, so it ends before she gets an order. A second part takes the same dog while it is in no household, as a pregnant or ghost pet is; the dog itself is an ordinary one. It first shows that the game's own event gives no memory then.

## Result (2027-01-02, run multi-22a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `hostmemory` | The host ages up at the own great party: no memory. None either for the last perfect fish or the last hidden island | One memory for each, and still one when the event comes again |
| `petmemory` | A neglected pet is taken: nobody remembers it | One memory for the Sim and one for the housemate, with the pet's name, also when the pet is in no household. No disgrace is sent |
| `wishmemory` | A wish brings somebody back: no memory | One for the wisher and one for the housemate, about the revived Sim |

Forced: the game's own events and steps, sent by the check. A party, a fish bowl, a social worker and a lamp were not played. The dog was an ordinary one, and a living family member stood for the revived Sim.

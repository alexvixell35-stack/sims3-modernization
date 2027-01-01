# 12601. Five slips (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2259b). Source `mods/ts3fixes/src/FiveSlips.cs`, checks in `FiveSlipsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. The method names came from the list in `docs/data/ilpatch-convert.csv`; the causes were read in EA's code and the fixes are our own.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `energypaint` | on | 120837-120839 |
| `petdoorlock` | on | 120840-120842 |
| `thankyougone` | on | 120843-120845 |
| `ponderbuff` | on | 120846-120848 |
| `triviabooks` | on | 120849-120851 |

## energypaint

`BoundlessCreativeEnergy.OnAddition` adds the bonus to Painting (1.5 in the shipped tuning) and Street Art. `OnRemoval` (:31) takes the painting bonus off **Athletic**. The bonuses are kept in the save, so painting stays faster for good and Athletic slower, once more after every such moodlet.

Fix: after EA's method the painting bonus is taken off Painting and given back to Athletic. What earlier moodlets left behind in a save is not repaired.

## petdoorlock

`CommonDoor.RouteSimToSlotWithoutPassingThroughDoor` (:1430) sets the lock to "pets" while a pet's route to the door is planned, then puts it back with `SetLockType(kind)`. That is `SetLockTypeAndOwner(kind, null)`: the owner and the one-way side are gone. With a household lock `IsAllowedThrough` (:1189) then reads the household of no owner and throws; simler90's core (UPDATE242) checks for that and lets **everybody** through instead; with a lock for one Sim that Sim is locked out too. For a lock with a list of Sims EA also drops the listener that takes Sims who left off the list.

Callers: scratching at the front door, visiting a lot, staying over at a descendant's home, and the scratch interaction in `Sim`.

Fix: kind, owner and side are put back together, and the listener is set again. Repaired: our code set that listener by reflection, and that call throws when another fix has hooked the same method (`secondhomeorders`, #2067), so the scratch ended in a script error; it is now called through a delegate, and the check has a word `list` for a door locked with a list of Sims (1 Jan 2027, proven in game, run multi-09c). A lock that lost its owner earlier is not repaired: set it again once.

## thankyougone

`WriteThankYouNotes.OnCardComplete` (Mailbox :1306) takes the first guest off the list, looks them up, and changes the relationship without looking whether the guest was found. For a guest who is gone that throws. When it was the last one, the list stays empty instead of being cleared, and the interaction is never told to finish.

Fix: guests who are gone are taken off the list first. When nobody is left the list is cleared, and EA's own code ends the writing.

## ponderbuff

`Sim.PonderMeaningOfSelf.Run` gives the moodlet when `!RandomChance01(kBuffChance)`. The tuning comment says "Chance the robot gets the buff", 0.25. EA gives it in 75 of 100 cases.

Fix: the value in memory is turned round (1 - chance) at each world load, so EA's expression gives the tuned chance. No file is changed, and a mod's own value is respected.

## triviabooks

`Sim.TriviaChallenge.IsAnswerCorrect` (:18316) adds up the skills of the Sim who is asked, and the read books of the Sim who asks.

Fix: while EA's method runs, the asked Sim stands in for the asker. It uses the asker for the books only and does not wait.

## Result (solo-2259b, Bridgeport, simler90's core)

| | off | on |
|---|---|---|
| `energypaint`: painting / athletic bonus left after the moodlet | +1.5 / -1.5 | 0 / 0 |
| `petdoorlock`: household lock after the pet scratched | owner gone, a stranger may pass | owner kept, a stranger may not pass |
| `thankyougone`: a note for a guest who is gone | throws, the writing never ends | skipped, the writing ends |
| `thankyougone`: a note for a real guest | written | written |
| `ponderbuff`: moodlet, tuned 25 % (4000 rolls) | 75 % | 24 % |
| `triviabooks`: asker has read 150 books, right answers of 100 by the asked Sim | 100 | 25 |
| `triviabooks`: the reader is asked | 21 | 100 |
| errors | 0 | 0 |

The checks call EA's own methods directly. Not tested: whole interactions played out in the game (a pet walking up to the door, a Sim writing at the mailbox, a robot pondering, the trivia talk), and the game without simler90's core. solo-2259a failed: two test set-ups were wrong, and `triviabooks` swapped the Sim in the wrong field; both put right before this run.

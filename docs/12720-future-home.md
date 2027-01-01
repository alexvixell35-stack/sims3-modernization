# 12720. Around a trip to Oasis Landing: jobs, ambition, baby choices, paradox (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-02a and multi-03a). Source `mods/ts3fixes/src/FutureHome.cs`, check in `FutureHomeChecks.cs`. No tuning file changes, nothing new in a save. The file a trip or a move writes for a family gets up to nine more values for a pregnancy with a chosen baby; without this mod the game does not ask for them.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `futurejobs` | on | 123660-123662: offers and wishes let through (off) / refused (on) / errors |
| `futureambition` | on | 123670-123672: moodlets given (off) / held back (on) / errors |
| `babychoice` | on | 123680-123683: choices left behind (off) / unpacked (on) / errors / handed over by a merge |
| `paradoxdive` | on | 123690-123693: paradoxes lost (off) / deaths given after surfacing (on) / errors / new sickness, left or dead meanwhile |

## futurejobs

Only some jobs work in Oasis Landing (`Occupation.AvailableInFutureWorld`): school, Astronomer, Bot Arena and self-employment. For ordinary careers the game asks that question at every offer. For professions (Private Eye, Singer, Daycare and so on) it does not: an ordinary computer, a laptop from home or a newspaper offers them there. The Sim is hired, gives up the job he had, gets no work and no weekly pay, and the profession is gone after the next load.

The question is now asked at each offer: computer, laptop and newspaper, city hall, police station, science lab, lifeguard chair, salon and fire station, the stylist, the proprietor and the stage. The window of offers leaves such professions out as well, and does not open when none is left.

Self-employment stays, the bot builder included. The game marks it as working there only on the copy a Sim gets when he takes the job, not on the common entry, so the fix does not look at that mark for it.

Two wishes had the same gap. The wish to join a job without work there is not shown there. This goes for ordinary careers as well: the game hides such a wish only when the town has no workplace for it, and the hospital and the city hall in Oasis Landing count as one. And the wish to go on a trip is not shown at University and in Oasis Landing, where none can be booked. In the holiday worlds the game does this itself. The wishes wait out of sight and can come back at home.

The wish to reach a certain level of a career that has no work there is not covered. No job a Sim has is looked at, here or at home. Jobs given by the game without an offer, such as the reward of an opportunity, are not covered.

## futureambition

An Ambitious Sim who makes no progress for four days gets Anxious to Advance (mood -15, no end). At the top of a career he never does. On arrival in Oasis Landing the game takes off a job that does not exist there. Without it even the Sim at the top counts as one without success.

A visitor whose job could not come along does not get the moodlet there. Whether he had one is read from the short description the game writes of every Sim at the departure. It is saved with the world. Its title and icon tell which job it was. A visitor without a job at home, one whose job works there and who quit or lost it there, the people who live there and a Sim who works there keep the rule of the game.

Not exact: the short description is not cleared when a Sim quits at home. One who had such a job at an earlier trip and none since is spared, too. And the job need not have been at its top level, as he cannot advance in it there either.

## babychoice

The hospital in Oasis Landing lets the player choose sex, hair, eyes and traits of an unborn baby. `Pregnancy.ExportContent` packs none of this, and `Pregnancy.MergeData` does not hand it over. Back home a random baby is born. A Sim can travel only in the first day of a pregnancy, so this needs a choice and a return within that day.

The choice is now packed under keys of our own, unpacked, and handed over after the merge with the game's own `SetCustomizedBabydata`. Eyes that are not installed any more mean that the whole choice is left out, as the game's birth cannot do without eyes.

`tripregnancymerge` (docs/2037) copies other fields, before the merge. `tripgrowpreg` (docs/12248) moves the whole pregnancy, and the choice is in it by then. Neither order matters. simler90's core changes the birth, not the packing or the merge.

## paradoxdive

The last moodlet of an untreated time paradox ends with an order to die. Under water the game allows only orders made for diving, and this one is not. The refusal goes unnoticed, the moodlet is over, and the paradox has no effect.

The fix looks every 5 minutes and gives the order once the Sim has surfaced and the game allows it. Until then his own orders stay as they are. After a day without success it gives up. It stops when he has left the world, has died, or has caught a new time sickness. That one runs its own course and can be treated.

The same wait serves a performer whose paradox runs out on stage during a show, where the game refuses the order too. That case has no test of its own. Swimming above the dive site is not enough: the game refuses the death itself there, so the fix waits until the Sim is out of the water and on a lot.

Not covered: the wait is not saved. Saving and loading while it lasts ends it.

## Test

`futurejobs-force`, `futureambition-force`, `babychoice-force` and `paradoxdive-force`, in an ordinary town. The game is told that it is in Oasis Landing for one step at a time, with its own debug value. For the dive the lot and the height of a test Sim are forced for one step. A real trip and a real dive are not part of the tests.

## Result (2027-01-01, run multi-02a and multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `futurejobs` | In Oasis Landing Sims can take jobs that do not exist there, and wishes for them and for trips are shown | Not offered and not shown there. Painter and bot builder stay. At home nothing changes |
| `futureambition` | An Ambitious Sim with a job at home becomes anxious about having none in Oasis Landing | Not anxious. Without a job at home he still is |
| `babychoice` | The chosen gender and number of babies are lost on a trip | Kept, for a pregnancy from before and from the trip |
| `paradoxdive` | A time paradox that is due under water never takes effect | It takes effect after surfacing |

Forced: the game's own code was called with test Sims and a stand-in for the other worlds. No real trip, and the diving spot is a stand-in with `scubalotskip` off.

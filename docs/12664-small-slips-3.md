# 12664. Four small slips: Ask About Major, the card trick, the second bottle, the hover train (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2374a, solo-2374b). Sources `mods/ts3fixes/src/SmallSlips3.cs` and `SmallSlips3Checks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. The first one is common with University Life, the others are small or rare. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `askmajor` | on | 121520-121522: tests that gave the wrong answer (off) / answered by the right rule (on) / errors |
| `cardtrickskill` | on | 121525-121527: tricks with a level that is not the magician's (off) / with his own (on) / errors |
| `onebottle` | on | 121530-121532: second bottles that took the place of one still there (off) / not given (on) / errors |
| `traintrychoice` | on | 121535-121537: trips made with the other choice than the last one (off; the last one may be long over, so this is not a count of faults) / trips with a definition of their own (on) / errors |

## What happens

- **Ask About Major** (`AskAboutDegree.MajorDefinition`): `Test` offers the talk when the other Sim has a finished degree the asker does not know. `CreateInstance` then collects the unfinished ones to talk about, and the notice needs one of them. So an ordinary student is never asked. A graduate who studies no more is asked, and the talk ends without an answer.
- **Card trick** (`PerformanceCareer.PerformanceTrick.Run`): every trick gives its animation the level of the skill Performance Artist. For a magician without that skill this is the lowest. Of the magician's six tricks only Instant Cards has different animations by level.
- **Second bottle** (`HighChairBase.GiveBottle.Run`): the test for a bottle or a bowl is made only when the order starts. When two Sims are under way at once, the second bottle takes the place of the first in the chair's only field. Only the bottle in the field is cleared away. `GiveBabyFood` tests again after the walk.
- **Hover train** (`HoverTrainStation.WooHooSocialInteraction.PushWooHooOrTryForBaby`): the order is made from the shared `TravelToWith.ItemSingleton`, and the station, WooHoo and Try for Baby are written into it. The order reads the station when it starts, but WooHoo and Try for Baby only after the whole trip. A second couple who set off meanwhile change it for the first.

## The fix

- `askmajor`: the offer goes by the rule of the talk: a degree that is not finished and that the asker does not know. The other conditions stay (the topic During University, posture, greeting). The game shares this entry with Sims who act by themselves, so they can ask now too. The game's own data allows that.
  Side effect: the notice with the answer comes for every Sim of the active household who asks, also by free will. As the game never makes the asker remember an unfinished major, the same notice can come again for the same student. With the switch off this does not happen for an ordinary student.
  The rule is "not finished", not "enrolled now": a Sim who dropped out counts too, as in the talk itself.
- `cardtrickskill`: the level of the magician's own skill is given. A hired performer counts as level 10, as everywhere else in the same method.
- `onebottle`: tested again after the walk, before the Sim starts anything. The Sim comes to the chair and is free again.
- `traintrychoice`: each order gets a definition of its own, as the pie menu does.

Not covered: asking does not make the Sim remember the major, the game has no line for that, so the entry stays. Loose bottles in an existing save stay. A train trip under way in a save from before keeps what it had.
Left out: the pedestal that keeps its in-use look when the sale of a Plumbot falls through. The fault is in the code (`ServoBotPedestal.Sell.SellTheBot` does not set `displayHolo` back), but the game has no way to read the look of an object back, so it could not be proven by a check.

## Test

- `askmajor-force`: the game's own menu test and the talk it makes, for a Sim with the topic During University but no degree, a student, a graduate, and a student whose major is known. simler90's core mod has the right rule already; with it the game's own rule is worked out in the check and only our part answers. The line says so, and it is a simulated proof.
- `cardtrickskill-force`: a hired magician does the card trick with the game's own order, and the level is read from the running animation. For a magician of the career the trick is not played: the level it gives its animation is read, without the skill and with magic skill 10.
- `onebottle-force`: a Sim walks to a high chair with the game's own Give Bottle. While he walks another bottle is put on the chair, as the order of another Sim does. A grown Sim stands in for the toddler, so that nobody drinks in between.
- `traintrychoice-force`: the game's own end of the WooHoo social for two couples. Two stations that exist only for that moment stand in for those of Oasis Landing, so no trip is made. Read is the choice in the first couple's order.

## Result (2026-12-31, runs solo-2374a and solo-2374b)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `askmajor` (simulated) | A student; a graduate | Not offered; offered, with nothing to talk about | Offered; not offered |
| `askmajor` (simulated) | No degree yet; the major is known | Not offered | Not offered |
| `cardtrickskill` | Card trick of a hired magician; with magic skill 10 | Looks like a beginner's | Looks like an expert's |
| `cardtrickskill` | A magician without skill | Beginner | Beginner |
| `onebottle` | A bottle is given while a second Sim walks to the high chair with another | His bottle takes its place, the first stays in the world | The chair keeps the first, he is free again |
| `traintrychoice` | One couple tries for a baby, a second sets off for WooHoo | The first couple's choice becomes WooHoo | It stays Try for Baby |

`askmajor` is a simulated proof: simler90's core mod has the right rule already, so the check works out the game's own rule itself and only our part answers. Forced: the check sets up each case. Not seen in a natural run.

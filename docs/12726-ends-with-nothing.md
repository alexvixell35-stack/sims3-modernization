# 12726. Four actions that end with nothing (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a and multi-03a). Source `mods/ts3fixes/src/TasksEnd.cs`, check `TasksEndChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `eatwithothers` | on | 123930-123932: meals that did not count (off) / counted (on) / errors |
| `simfindersays` | on | 123940-123942: presses that ended in silence (off) / presses helped or answered (on) / errors |
| `cityhallaward` | on | 123950-123952: awards lost (off) / handed over, and ceremonies held for a Sim without a job (on) / errors |
| `bareblessed` | on | 123960-123962: plants left ripe and bare (off) / put back to full-grown (on) / errors |

## What happens

- **Eat at the restaurant.** Three tasks ask for a meal: "Best Food in Town" (Late Night) and the third step of "The Case of the Culinary Backstab" and the second of "The Mystery of the Mutant Fruits" (Ambitions). Their texts say "Eat at the Bistro" or "Eat at" the restaurant, never "alone". `Opportunity.InteractionCompleteDelegate` compares the class of the order exactly with `EatHere.Definition`. "With Others", a date, a group and the outdoor tables of the bistro are classes of their own, so the task stays open. In a group the entry "Alone" is not even offered.
- **Sim Finder** (`SimFinderAppModel.FindASim`, University Life). It draws a stranger and gives the order to come. When the order is refused, nothing is said. Away from home that happens when the draw falls on somebody who is on the same lot already. At home it happens when the draw falls on a Sim who was greeted there, or on anybody of that Sim's household, wherever they are. At a home with an electronic gate (Late Night) it happens always, because the gate asks for a friendship and the app only looks for strangers. When nobody in town fits, a new townsperson is made first, who then cannot come either and stays in town.
- **Award at City Hall** (Ambitions). The desk offers the award to the Sim it was kept for, sends `kSimAcceptedReward` and takes the entry off its list. `OccupationRewardInfo.ProcessEvent` then asks for the job and the level before it gives anything. After a change of job, after quitting, or at a lower level than the award needs, nothing is given and the award is lost. The awards for level 10 come with a ceremony on the next day off. A Sim who has quit by then gets none: `OccupationRewardInfoHelper.StartCelebration` reads the name of the present job for its notice and stops with an error.
- **Blessed plant.** `UnicornBlessPlant` moves a living plant on by one stage. A full-grown Omni Plant that has not been fed becomes ripe with nothing on it: it can be neither harvested nor fed. The same happens to a full-grown plant held by frost, with a blessing or with a fairy's Bloom. Nothing in the game moves a ripe, bare plant on.

## The fix

- `eatwithothers`: a meal of one of these classes is asked about once more as the plain meal. Which task it ends stays the game's own rule. The mark of a task is on the "With Others" entry too. A meal outside counts when the Sims have taken their seats, as the game's own event for a restaurant meal does, with one exception (see Not covered).
- `simfindersays`: Sims who would refuse are left out of the draw. No townsperson is made when a stranger could not come. When nobody comes, the player reads a text the game has already: "... couldn't find anything like that right now. Try again later."
- `cityhallaward`: the reward with the game's text of the presentation, in the name of the profession it was earned in. This is also what happens at the end of a ceremony. On the day of a ceremony a Sim without a job gets the same notice and the same ceremony as one who still has it, and when City Hall is busy it is tried again the next day. Points for an active career are left out when the Sim has another job now, they would go to the wrong one.
- `bareblessed`: the unicorn is not offered an unfed, full-grown Omni Plant (the game's Bloom has that rule already). A plant that comes out ripe and bare is put back to full-grown, with the growth it had.

Near: `plantbareripe` (docs/12231) frees such plants once after each load, this one keeps them from getting stuck; `comboopp` (docs/551) handles the same tasks for combined buildings; `nocityhallreward` handles towns without a City Hall. None of them is needed here.

Not covered: whether a stranger may pass an electronic gate stays as it is. A companion who has the task himself, and is taken along to the meal. Awards that are lost already. Money trees. A meal outside when the party fills the last free table to the last seat: the game then reports the meal as failed, so the task stays open.

## Test

`eatwithothers-force`, `simfindersays-force`, `cityhallaward-force` and `bareblessed-force`. The first and the third send the game's own events, nobody eats and nobody walks to City Hall. The second presses the button four times with two Sims made for it. The third takes the trophy away again, then runs the alarm of a ceremony for a Sim made for it who has no job, and calls the ceremony off. The fourth plants three plants by the mailbox and takes them away.

## Result (2027-01-01, run multi-05a, the first two multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `eatwithothers` | 3 tasks: only a meal alone and inside ends them | With others, outside and both also end them. A mere visit does not |
| `simfindersays` | Nobody is sent when the one drawn is already there or stands behind a gate. Behind the gate with nobody who fits, a new Sim is made for nothing | Somebody who can come is sent. Behind the gate nobody is made for nothing |
| `cityhallaward` | No award after a job change. The ceremony breaks off with an error | The award once, and the ceremony is held, also when City Hall is busy |
| `bareblessed` | A blessed Omni Plant and a plant in frost are ripe with 0 fruit | They stay full-grown, and the Omni Plant gets no blessing. A healthy tomato plant bears fruit in both |

Forced: the game's own events, alarms and orders were used. Nobody walked to a restaurant or to City Hall.

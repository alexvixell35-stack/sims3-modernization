# 12744. Sleep without Well Rested, and four slips with robots and machines (2027-01-01)

Status: proven in game 2027-01-02 (forced run multi-17a, multi-17c, multi-17e). Source `mods/ts3fixes/src/RestGear.cs`, check `RestGearChecks.cs`. No tuning file changes, nothing new in a save. Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `cribrest` | on | 124530-124532: Well Rested refused in a crib or a resort tower (off) / given (on) / errors |
| `plumbotnight` | on | 124540-124542: nights only a charging Plumbot keeps slow (off) / sped up (on) / errors |
| `widgetstart` | on | 124550-124552: state machines whose load could not wait, given up (off) / loaded at once (on) / still not there |
| `robotfire` | on | 124560-124562: robot firefighters without the trait (off) / given it (on) / errors |
| `footballbot` | on | 124570-124572: hovering Plumbots drawn or stored as the ranked rival (off) / left out or replaced (on) / errors |

## What happens

**No Well Rested from a crib** (every town) **or a resort tower** (Island Paradise). `BuffWellRested.ShouldAdd` takes only orders that carry the mark `ISleeping`. The sleep of babies and toddlers and the two orders "Turn In For the Night" do not carry it. Yet the energy need of babies and toddlers asks for the moodlet, each crib has its own number for it, and a stage of the tower's order is called "Well Rested".

**A slow night with a Plumbot** (Into the Future). `LotManager.SetAutoGameSpeed` goes to speed 3 when everybody in the family sleeps, or is at work or school. A Plumbot on the charging station is never set asleep, so the night stays at speed 1 while it charges.

**A widget that stands still** (Ambitions). A state machine file that is not loaded yet makes the caller wait. Where the caller cannot wait, as in the load of a save, the answer is "no result", or the one that was put down before the wait began. `StateMachineClient.Acquire` then asks the same again until the stack is full. A widget that was set to "always on" counts as on afterwards but has no machine, so its orders do nothing. The same overflow was in our logs for the tattoo chair and the hologram disc, in test calls.

**Slow robot firefighters** (Into the Future). `Service.CreateOrUpdateServiceNpc` leaves out `SetTraits` for a robot. That is where a firefighter gets "immune to fire", which makes each flame ten times as quick to put out (8 minutes against 0.8 with the shipped numbers), keeps him from catching fire and lets him walk past flames. In Oasis Landing all firefighters are robots.

**A football rival who cannot play** (Seasons with Into the Future). The draw for the ranked match asks nothing about Plumbots. The match refuses a hovering one, and a rival is changed only after a win or a death. So the ranking is stuck.

## The fix

- `cribrest`: a human Sim who is asleep in one of these orders gets the moodlet. In a crib it has the crib's number. The same order also runs on the floor: there it gives nothing, as before. In the tower it is 10, 20 or 30 for the three room qualities, which is what cheap, middle and dear beds give. The number is ours: the game has none for the tower. Pets are left alone, the moodlet is barred for them elsewhere.
- `plumbotnight`: while the game's test runs, and only then, a charging Plumbot counts as asleep. No sleep events are sent, and it stays in its group. The test is asked once more when the charge begins and when it ends, but only out of speed 1 and speed 3, so a speed you chose stays. Cancelling a second charge that still waits in the queue changes nothing. "Quick charge" is left alone.
- `widgetstart`: when the waiting call gives one of these two answers, the game's own call that does not wait is made once. It looks at the answer, not at the kind of task: the game's own question for that says yes in a nested call too. For every other answer the cost is one comparison.
- `robotfire`: the trait is added where the service sets up a new firefighter, and at the load of a world for those already in the pool. Police, repairmen and maids made as robots also miss their trait. No effect of that was found, so they stay as they are.
- `footballbot`: hovering Plumbots are left out of the football draw, and a stored one is dropped for a new draw. Walking Plumbots can still be drawn. Chess and martial arts use the same draw and are not touched.

`cribrest` and `dreampodrest` (#2446) change the same two methods for different orders, `robotfire` and `servicerobotnull` work on the same service. They work together in either order. `autospeedswitch` (#1990) has its own copy of the test for everybody asleep: changing to a family, or loading it, while its Plumbot charges is judged there as somebody awake.

Not covered: the widget of a save that is already broken heals at the next load or when it goes through a pocket. A Sim's own task that waited for a file before can get that old answer in a nested call: the game's lookup never forgets it, and this fix does not see it.

## Test

`cribrest-force`, `plumbotnight-force`, `widgetstart-force`, `robotfire-force` and `footballbot-force`, all in Sunset Valley, with test Sims that are taken away again.

- `cribrest`: a toddler really sleeps in a crib, on the floor and in a tower. The need is set to just below and into the range that asks for the moodlet. The tower is made in code and unseen. The adult's order needs a resort and is not run, only asked for its strength.
- `plumbotnight`: a Plumbot really charges. For a few calls in one step the test's own family is the selected one. A second charge that never began is cleaned up as on a cancel, and the night must stay fast.
- `widgetstart`: the wait is lost in a nested call, as in a load. Each arm needs a file this game has not loaded yet; it tries eight and says so when all are there. The off arm asks once and does not run into the overflow. The load of a save with such a widget is not run.
- `robotfire`: the service makes a human and a robot with its own code. The town counts as Oasis Landing while the robot is made. A fire in Oasis Landing is not run.
- `footballbot`: the draw 200 times among test Sims, and a stored rival. The match is not run.

## Result (2027-01-01, run multi-17a, multi-17c and multi-17e)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `cribrest` | A toddler gets no Well Rested from a crib, nor from a resort tower of any room quality | The crib gives its own 10, the tower 10, 20 or 30 by room quality. The floor still gives nothing |
| `plumbotnight` | A charging Plumbot keeps the night at speed 1 | Speed 3 while it charges, speed 1 when it ends or the Plumbot is up. A speed 2 chosen by the player stays |
| `widgetstart` | A state machine file that could not wait for its load gives no machine | The machine is there at the next try, for both answers the game can give. 20 loaded files: 20 of 20 as before, none asked twice |
| `robotfire` | A new robot firefighter and one already in the pool lack the immunity to fire that the human has | Both have it. With it a flame takes a tenth of the time |
| `footballbot` | A hovering Plumbot is drawn and kept as the ranked football rival | It is left out, and a stored one is replaced |

Forced: the tower stands on an ordinary community lot, and the energy need is set by hand. The adult's tower order was only asked for its strength. Not shown: a save loaded with an always-on widget, a real fire, a ranked match played to the end.

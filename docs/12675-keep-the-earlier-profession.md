# 12675. Saying No costs nothing, and three notices that tell the truth (2026-12-31)

Status: proven in game 2027-01-01 (forced run solo-2388a). Source `mods/ts3fixes/src/KeepWork.cs`, checks in `KeepWorkChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `prolevel` | on | 121860-121862: levels lost by a No (off) / put back (on) / errors |
| `performerprops` | on | 121870-121872: props taken too early (off) / kept (on) / errors |
| `bossquest` | on | 121880-121882: picks that are not the boss (off) / corrected (on) / errors |
| `bakereason` | on | 121890-121892: wrong reasons (off) / corrected (on) / errors |
| `mindmeldname` | on | 121900-121902: wrong notices (off) / corrected or left out (on) / errors |

## What happens

- **`prolevel`**: the game keeps the level of a profession a Sim has left (firefighter, stylist, ghost hunter, singer and so on). Coming back costs half of it. `CareerManager.AcquireOccupation` takes that half before it asks "leave the current job?" and "lose the pension?". After a No the Sim has no new job, but level 10 has become 5, after the next No 3, then 2.
- **`performerprops`**: `CareerSelectionModel.ShowActiveCareerSelection` destroys the stage props of a magician, singer or acrobat as soon as a profession is picked that the Sim had before, ahead of the same question. After a No he is still a performer, without props until the save is loaded again.
- **`bossquest`**: four opportunities name "the boss" (three private eye cases in politics and cooking, one extra shift at the Bot Arena). `OpportunityManager.FindSimInCareer` looks for the bosses of the workers, but only Sims of the played household have a boss, and exactly those are left out. So it takes any worker, also one at level 1.
- **`bakereason`**: `BakeSaleTable.FindBestBakedGood` asks for each of the three kinds of dessert whether the customer would buy it, also for kinds that are not on the table. The answer for the last kind is given as the reason.
- **`mindmeldname`**: after a friendly mind meld both Sims learn something about each other. "A knows all of the traits of B" is tested for the right pair but always written with the first pair, so for the second Sim the names are turned round. It also comes for a Sim the player does not own.

## The fix

- `prolevel`: level and experience are noted before the game's code and put back when the Sim does not have that profession afterwards, whichever way it ended (either No, a closed window, an error). A Sim who takes the profession starts at half the level as before. Props handed out for a performer's job that was not taken go back too: the game does that after one of its two questions only. So do the magnifying glass and the dusting kit that a former private eye gets before the question, when the Sim had none. Works together with `sppensionprompt` on the same method.
- `performerprops`: the early removal is left out while the Sim still has the job and looks at the job list. The game takes the props itself when the Sim really leaves. A prop that goes notes its name in the current job of its owner, and the next load makes noted props again. So a magician who becomes a singer could get the old props back. With the switch on, the props of a job the Sim no longer has lose their owner right after the game destroys them, and nothing is noted.
- `bossquest`: the own boss of the asking Sim when the career is the same, else the worker with the highest level; with several of them one is drawn. The game's other conditions for the Sim are kept.
- `bakereason`: the answers are noted while the game asks, and the reason comes from what is on the table, in the order the game has in its code: price, burnt, spoiled, demand. What is bought does not change.
- `mindmeldname`: the names are those of the Sims the notice is about, and it is left out when that Sim is not the player's, as the game does it for degrees.

Not covered: levels already halved and props already lost in a save (the game makes such props again at loading). Opportunities that were already given keep their Sim.

## Test

`prolevel-force`, `performerprops-force`, `bossquest-force`, `bakereason-force` and `mindmeldname-force`. Each runs the game's own code and puts the jobs, prices and known traits back. The questions and the job window are answered by the test.

## Result (2027-01-01, run solo-2388a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `prolevel` | A former level 10 firefighter answers No to leaving the job, No again, and No to losing the pension | 5, 3 and 5 are left | 10 each time. Who takes the job starts at 5 in both arms |
| `performerprops` | A magician looks at the job list and answers No | All props gone | All kept. Gone in both arms once he really leaves |
| `performerprops` | A singer becomes a magician | The new job notes a prop of the old one | It does not |
| `bossquest` | 40 searches for the boss, 40 for a Sim with an own boss | 8 times the highest worker, 9 times the own boss | 40 and 40 |
| `bakereason` | One chocolate plate on the table | The reasons fit none of its prices | Demand, and above the highest price the price |
| `mindmeldname` | A townsperson, then a second family Sim, knows all traits of the other | The names are turned round | No notice for the townsperson, right names for the family |

Forced. The silent case of `mindmeldname` was asked 60 times, which is why its counter shows 61. Not seen in a natural run.

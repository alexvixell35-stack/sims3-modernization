# 12665. The job from Oasis Landing, and the worth of businesses in a saved family (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2375a). Sources `mods/ts3fixes/src/FutureJob.cs` and `PropertyWorth.cs`, each with its `...Checks.cs`. No tuning file changes, nothing new in a save. The file a trip writes for the travelling family gets one more number for a job.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `futurejob` | on | 121550-121552: jobs not carried (off) / carried (on) / errors |
| `propertyworth` | on | 121560-121562: worth left out (off) / counted (on) / errors |

## futurejob: what happens

Each trip leaves a copy of the Sim on either side. `SimDescription.MergeTravelInformation` brings the one that stays up to date with the one that arrives: traits, skills, degrees, fame. The job is not among them.

- **Coming home:** a level, experience or raise earned in Oasis Landing is gone. A job taken there for the first time is gone, too.
- **Second trip:** the Sim has the job of the first trip again, or none, although he works in one at home that exists there.
- The game packs a career without its performance. So the performance (for a pupil the school grade) starts at 0 on every trip.

Trips of World Adventures and University are not concerned: no job runs there, and the degree is merged by the game.

## The rule

Only some jobs work in Oasis Landing (`AvailableInFutureWorld`): both schools, Astronomer, Bot Arena and all self-employment. The game takes every other job off the copy on arrival. That stays so.

| At home | From the trip | Result at home |
|---|---|---|
| a job | the same, further on | level, experience or performance, raise, earnings of the trip; the date of hire at home stays |
| a job | the same, behind | stays; at the same level the performance of the trip counts |
| a job | another one, or none | stays |
| none | a job that has a workplace at home, or self-employment | he gets it, with its level |
| none, draws a pension | a job | nothing: a new job would end the pension |

| In Oasis Landing from last time | At home now | Result on arrival |
|---|---|---|
| any or none | a job that works there | that job, as it is at home, also when it is lower |
| a job | none, or one that does not work there | he keeps the job he has there, unless he has quit or retired from it at home since (a job he quit long ago and took again there stays) |
| a pension, at home he works again | a job that works there | that job, and the pension ends there, too |

**School:** the same school on both sides brings the grade and the days with an A. After a birthday the game assigns the new school, as before. **Part-time jobs, active careers and all other careers** do not work there, so they stay untouched at home. **University** is left to the game. **Retirement and pension** stay as they are at home.

The level is set as `Career.SetLevel` does it, with work hours, boss and car pool, but without two of its steps: it raises the skills to those the level asks for when the Sim has no body yet, which is always so on arrival, and it replaces his work outfit by the plain uniform. A new job is unpacked the way the game does it. No reward and no skill is given, and no window opens.

**Quit since, or long ago?** The game never clears the list of jobs a Sim has quit. A job and its copy in the other world keep the same date of hire. A job in Oasis Landing ends only when the one quit at home has that date, or was not on the list of last time. In doubt it stays.

**Work outfits:** the fix removes none and brings none along. The game still drops a changed work outfit on a trip, as before: the Sim who stays shares his outfits with the travelling copy, and removing a copy that has a job or a school takes the work outfits away.

**With simler90's core mod:** in Oasis Landing that mod brings the school, the pension and the list of quit jobs along itself, with the job the Sim has at home on that list. It replaces no job there and brings nothing home, so the fix is still needed. The fix therefore notes the Sim's own school, pension and quit job before the merge. Then a job quit at home is still seen as quit, a pupil keeps his own school with its hours and gets the grade from home, and a Sim who works in Oasis Landing does not get the pension from home on top.

## propertyworth: what happens

A saved family cannot take its businesses and second homes along. `Bin.ExportHousehold` adds their worth to the copy's cash when the family is saved without its house. With the house it adds only the empty lot, and the worth is gone. `MovingWorldsModel.ValidateHouseholdFundsForMove`, which greys out the move on the phone below 20,000, forgets it as well, although the move window counts it and the game pays it. The game's own offer to move after a new world was installed uses the same check (`InWorldSubState.MovingWorldsWizardCheck`), so with the switch it counts the properties, too, and can appear for a family whose cash alone is too low.

The fix adds the worth inside the stretch in which the game has raised the family's funds for the copy. The game then puts back the number it noted before, so the family in the world gets nothing. As without the house, the copy has the cash and no property, while the original keeps both. The house the family lives in is not counted a second time.

`secondhomevalue` (docs/12659) keeps the worth of a second home up to date. It is independent of this, both work alone and together. Alone or together, furniture carried out of a second home since the last build visit is still counted when the family is saved with its house.

## Not covered

- Lost levels do not come back. A demotion on the trip does not come home.
- A Sim with another job at home does not get the one from the trip as a second one.
- A Sim who draws a pension in Oasis Landing from last time and works at home in a job that does not exist there keeps that pension there, as in the game.
- A job quit at home, taken again and quit once more there, while he also took it again in Oasis Landing on his own, stays there.
- Work outfits, see above.
- With simler90's core: a job brought along on the first trip, then quit at home, taken again and quit once more, stays in Oasis Landing.
- A trip under way when the fix is put in: the performance starts from 0 there, once.

## Test

- `futurejob-force`: `force` is the way home with six pairs of Sims, `arrive` the second arrival with ten, among them a job quit long ago, a pension and a promotion to a level that asks for a skill. For the last two the check does what simler90's core does with quit jobs and the pension, because the mod does it only in a travel world. It also checks that no skill is given, and that the work outfit stays when the Sim has no job at home. The game packs, unpacks and merges them, and removes the travelling copy. Forced: Sims without a body, a box in place of the travel file, the flags of a trip, and an office job that counts as one that works in Oasis Landing, because the test town has no workplace for the real ones. A whole trip and the school are not run.
- `propertyworth-force`: `phone` is the money check with a moved limit. `pack` and `packed` save the family with its house for real and read the cash at that moment. One family stays in the library of the test game.

## Result (2026-12-31, run solo-2375a)

Sunset Valley, simler90's core installed. All checks passed, no errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `futurejob` | A painter, level 3 at home, level 5 in Oasis Landing | Level 3 | Level 5 |
| `futurejob` | An office worker, level 2 at home, level 3 there | Level 2 | Level 3 |
| `futurejob` | No job at home, painter there | No job | Painter |
| `futurejob` | Painter at home, given up there | Painter again | No job |
| `futurejob` | Three Sims whose job must stay as it is at home | Unchanged | Unchanged |
| `propertyworth` | Phone: a move needs half of what the family has, most of it in a second home | Refused | Allowed |
| `propertyworth` | Phone: a move needs more than all they have | Refused | Refused |
| `propertyworth` | The family is saved with its house, second home worth 16,230 | The copy gets 5,700, nothing for the second home | The copy gets 21,930 |

The family that stays keeps its money in both. Forced: the steps of the trip home are run directly, no real trip to Oasis Landing is made. Not seen in a natural run.

# 12368: jobs, tables and roommates of University (`rehireround` `jobpickerlevel` `suateducation` `whiztech` `roommateparent`)

2026-12-23. Built from code, not run in game. Source: `mods/ts3fixes/src/DegreeJobs.cs`, slots 118551-118565. All five ON (EA bug fixes). [verified, decompiled + IL + shipped tuning]

| Switch | Cause | Fix |
|---|---|---|
| `rehireround` | Taking a job back gives half the old level (`kPercentLevelRehired` 0.5, "rounded up in code"; `Career.SetStartingLevelGeneric` rounds up). With University `CareerManager.AdjustParameters` works it out again, cuts off instead, and `JumpStartJob` sets that lower level last. Quit at 5, 7, 9: back at 2, 3, 4. | After EA's method: a level below the rounded one is raised to it, looked up in the old branch first and then in the base branch, as EA does. |
| `jobpickerlevel` | `CareerSelectionModel.ShowCareerSelection` copies the career again with the bonus level, which is -1 without a bonus and becomes level 1. A career nobody had is one shared object, and the first Sim who looks stays its owner, so the next Sim sees the first one's bonus. | The copy belongs to the Sim who is looking and gets the level the hiring will give: boarding school, old level, bonus, in EA's order. |
| `suateducation` | `kBusinessCareer` is "Business, Criminal". The Business degree belongs to Business, Criminal and Education; the other five majors list the same careers in both places. | Education is added in memory. EA's points per level apply. |
| `whiztech` | EA's text says Computer Whizzes benefit in Technology; the trait is missing in that row of `AcademicDegrees`. | It is added in memory. EA's 0.025 per fitting trait applies. |
| `roommateparent` | `RoommateManager.CanBeRoommate` never looks at the household. | No for a Sim who leaves only humans below young adult behind. |

## Rules

- The level is a maximum, not a sum: a degree, followers, a boarding school or `savedsimkeep` (#1920) that give more win, and nothing is added twice.
- With `rehireround` off the picker shows EA's lower level, because that is what the hiring gives.
- No body of ours changes `AdjustParameters` in main. A core mod's IL patch does (`docs/data/ilpatch-convert.csv`, the lookup of the base level); the hook calls whatever body is there. #1618 `careerdialogowner` hooks the same copy method; each calls the one before it.
- The two tables are set after each world load. Only EA's shipped row is touched: a row that reads differently, or already has the entry, is somebody's tuning and stays. No tuning file changes.
- Teenagers count as left behind too: they are not adults. That line is ours.
- The rule also covers the player's "ask to be roommate", which uses the same test: EA then hides the choice for such a parent.
- If nobody else is left, EA makes a new Sim, as it always did.
- Nothing is saved.

## Test

Queue `tools/harness/queues/degreejobs-1223.json`: five forced repros, each off and on with controls. The picker's window is not opened (its lines are run one by one), no test is taken at the kit and nobody moves in.

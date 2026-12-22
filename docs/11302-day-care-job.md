# 11302. Day care as a job (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DaycareCare.cs`, checks in `DaycareCareChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Of the fifth lead of this group, "experience ignores how much the child likes you", nothing is left to do: `daycareliking` (docs/591, ON) corrects it already.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `daycaresitterreuse` | on | 100020 / 100021 / 100022 | a babysitter made for one ride of the day care is used again for the next |
| `daycaresitterclean` | off | 100023 / 100024 / 100025 | at a load, babysitters of the day care whom nobody needs any more are deleted |
| `daycareweekendnull` | on | 100026 / 100027 / 100028 | a child who has died or moved away no longer stops every weekend of the day care |
| `daycarehugnull` | on | 100029 / 100030 / 100031 | a problem child who is cured while he is not in the world does not stop the pay-out of the day |
| `daycarehistory` | on | 100032 / 100033 / 100034 | the day care remembers five days, as tuned, not six |

100035-100049 are spare.

## daycaresitterreuse

- Cause: EA keeps a list "babysitter, has a ride yes or no" to use them again, but the branch that does so is switched off by a constant in the compiled code.
- When: Whenever a toddler is brought or fetched and no driver of his own family is in the world, which is common for the families EA makes for the day care. Each ride can leave one full Sim in the hidden household of the services, until the job is quit: a bigger save, and every search over all Sims takes longer.
- Fix: the next ride takes a babysitter from EA's list who has no ride, is not in the world and still belongs to the hidden household of the services, and puts her on the street as EA does with a new one. A new one is made only when there is none. One who has moved in with a family is never taken.

## daycaresitterclean

- Cause: the babysitters earlier rides left behind stay in the save until the job is quit.
- When: A save with a day care that has run for a few weeks before `daycaresitterreuse`.
- Fix: only babysitters on EA's own list "made for the day care" are looked at, so a resident can never be meant. Of those, one is deleted only when she has no ride, is not in the world, is still in the hidden household, has no partner, family, pregnancy or job in town, is not known to anybody of the player's household and is no more than an acquaintance to everybody else. As many stay as the day care has children. EA's own method deletes them. **Off by default:** it takes Sims out of a save.

## daycareweekendnull

- Cause: at the start of a weekend day the game asks whether each child on the weekend list is still a customer. The test reads the age of the child two lines before it asks whether there is one.
- When: Level 4 (`kCareerLevelForAfterschoolChildren`) or higher, a child was accepted for the weekend and is gone since. The work day does not start, and because the list is not emptied the same happens every Saturday and Sunday.
- Fix: for a child who is gone the answer is "no customer"; EA's own loop then takes him off the list and the day starts for the others.

## daycarehugnull

- Cause: the points of a good day can complete the cure. The hug is then ordered from the child without asking whether he is in the world.
- When: A late parent keeps the day open for one to three hours. By then the problem child is home and out of the world. The error ends the closing half way: no report, the children after him are not paid, and the job shows overtime.
- Fix: when the child is not in the world everything else of the cure happens (message, sting, the bonus of the next morning, the event for the memory), only the hug is left out. When he is there, EA's method runs.

## daycarehistory

- Cause: the oldest day is dropped only when the list is longer than the limit, and then the new one is added. Scores of a child and missed appointments both keep six days.
- When: Shipped: `kNumScoringRecordsHistory` 5 ("The number of days that we track daily scores for a child"), `kNumBadRatingsToFail` 2. Two bad days that lie five days apart lose the child, though the first one should be forgotten.
- Fix: the oldest day is dropped when the limit is reached, before the new one is added. The same for the missed appointments (`kNumMissedAppointmentsRecordsHistory`, shipped 5).

## Overlap

- simler90's core mod replaces `GetTownieBabysitterForChild` and uses babysitters again itself. `daycaresitterreuse` stands down when that core is the loaded gameplay assembly (it refers to `simler90Extras`) and says so in the applied log. Our code was written from EA's code only. The core also replaces `DisposeBabysitterPermanently`; `daycaresitterclean` calls whichever version is loaded.
- `daycarequit` (docs/562) and `daycareliking` (docs/591) work on other methods of the day care.

## Looked at and left alone

- `ProblemChildVictoryHelper.VictoryCallback` reads the owner's Sim without a test, but its alarm belongs to that Sim and goes with him.
- `DaycareWorkdaySituation.RemovePerson` uses the Sim after the base class has accepted none; no caller that passes none was found.
- Sims made for a single job elsewhere (sing-a-gram, convicts, the Sim finder app): their end was not traced.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

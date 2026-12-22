# 9200. The shared base of careers with jobs on the map (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/JobBase.cs`, checks in `JobBaseChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What changed for the other careers (firefighter, ghost hunter, investigator: docs/8801 and docs/9100 and up): `jobshiftend`, `jobreselect`, `jobontheway` and `jobendnote` leave firefighter emergencies, gigs and university classes alone; they have rules of their own. A ghost hunter gains from all of them. `jobtaskpay`, `jobcooldown`, `jobstars` and `jobxpzero` hold for every career. The investigator has no jobs on the map and gains only from the last four.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `jobtagoffhours` | on | 79000 / 79001 / 79002 | jobs the data shows outside working hours stay on the map at the end of the shift |
| `jobshiftend` | on | 79003 / 79004 / 79005 | the end of the shift does not take away the job the Sim is working on |
| `jobreselect` | on | 79006 / 79007 / 79008 | back in a household, its jobs are on the map again in working hours |
| `jobontheway` | on | 79009 / 79010 / 79011 | a job does not run out while the Sim is on the way to it |
| `jobendnote` | on | 79012 / 79013 / 79014 | a job that was started and is lost says so |
| `jobtaskpay` | on | 79015 / 79016 / 79017 | a task done by a Sim without a job does not break the pay of the worker |
| `jobcooldown` | on | 79018 / 79019 / 79020 | the waiting times between jobs hold again after the offers of the day are made |
| `jobstars` | on | 79021 / 79022 / 79023 | a badly done job shows one star, not five |
| `jobxpzero` | on | 79024 / 79025 / 79026 | the experience bar is drawn again when experience falls to zero |
| `jobpension` | on | 79027 / 79028 / 79029 | the pension after a return to an old career counts the days of both times |
| `jobnoticeall` | on | 79030 / 79031 / 79032 | a second and third job of the day are announced, too |
| `jobmusic` | on | 79033 / 79034 / 79035 | job music stops in map view after a load, and does not come back in another game |
| `jobbutton` | on | 79036 / 79037 / 79038 | the button of an offer that cannot be done now does nothing instead of an error |

79039-79059 are spare.

## jobtagoffhours

- Cause: the data has a column "show map tag in off hours" for 27 jobs; EA reads it and never looks at it, and the end of the shift hides every job.
- When: A doctor books a house call for two days, a film star has a movie to promote, a lifeguard a beach to survey: at the end of the shift the job disappears from the map, and a job that is not on the map cannot be done.
- Fix: the end of the shift leaves the tag of these jobs on the map. In a household the player leaves, all tags go as before.

## jobshiftend

- Cause: EA keeps the current job of a Sim who works late (the panel says "Working overtime"), but hides its map tag, and a hidden job cannot be finished.
- When: At 18:00 the client of a stylist walks home in the middle of the makeover, and an architect who presses Turn In gets no answer. The job was accepted and is nearly done.
- Fix: the tag of the current job stays while its Sim is on the lot or on the way there, by EA's own rule for "still at this job". When the Sim leaves after hours, the tag goes. The time limit of the job still counts.

## jobreselect

- Cause: leaving a household runs the whole end of the day for its Sims, coming back sets only the alarms again.
- When: Switch to another household for a minute at noon: the jobs of the day are gone until the next shift, while their time runs on.
- Fix: in working hours of a work day the jobs are shown again, in the way the start of the shift does it. A job whose announcement fell into the time away is announced now, with its full time.

## jobontheway

- Cause: the time limit is extended only while the Sim is on the lot of the job.
- When: The Sim drives to the job, and at the door the job disappears. EA gives a Sim who is there two more hours; now this holds for the trip, too.
- Fix: a trip the player ordered to this lot counts like being there: the job gets EA's own extension (tuned, two hours). An autonomous trip does not count.

## jobendnote

- Cause: the method that should report a job that ran out is empty for all careers but the gigs and the firefighters; a job whose set-up finds nobody to work for is removed in the same silent way.
- When: A half furnished renovation is gone after 36 hours, a house call finds no patient any more: the map tag disappears, and that is all the player sees.
- Fix: one message for a job that was begun. A client of a stylist cancels in EA's own words; for all other jobs it is one English line with EA's title of the job, because the game has no text for it. Offers nobody accepted still end in silence.

## jobtaskpay

- Cause: when the Sim who did a task has no job, the career of the played Sim answers "keep listening" but throws the handle of its listener away.
- When: Anybody without a job mops a puddle or puts out a fire. After the next change of household every task of the worker is paid twice and counts for two; after quitting, the old career goes on paying.
- Fix: the handle stays when the listener stays.

## jobcooldown

- Cause: to find a job at all, EA ignores the waiting times more often with every try, and resets this chance only after a failed try.
- When: An offer that needed five tries leaves the waiting times switched off for every career: the same client and the same job come again at once.
- Fix: the chance goes back to zero when the offers are made, whatever way the method ends.

## jobstars

- Cause: the stars over the head after a job are the experience divided by the width of the range of the level; the lowest value of the range is not looked at.
- When: The range of architects is 199 to 200. A "terrible job" gives 40 experience and shows five stars.
- Fix: experience below the lowest value of the level shows one star. Everything else stays: with the plain formula, a normal job of a firefighter or ghost hunter (200 in a range of 200 to 250) would drop from five stars to one.

## jobxpzero

- Cause: the method leaves before the step that draws the bar when experience reaches zero.
- When: A firefighter fails an emergency early in a level: the career panel shows the old experience until something else changes it.
- Fix: the bar is drawn again in this case, too.

## jobpension

- Cause: a Sim who returns to an active career gets a new hire date, but keeps the earnings of the first time and the old leaving date.
- When: The question "should this Sim retire?" offers a pension below zero. After retiring, the money of both times is divided by the days of the second one alone, so the pension is far too high. Now the days of both times count.
- Fix: the days of the first time are kept and added when the Sim leaves for good, in EA's own two date fields. Saves where the Sim is back in the old career already: the first time is unknown, so only the days since the return count, as today, but the offer is no longer below zero.

## jobnoticeall

- Cause: careers that are not active careers get the message for a new job only when it is the only one.
- When: A doctor of level 4 or higher gets up to three jobs at once: only the first one is announced. The active careers have a setting for this; doctor and film have none.
- Fix: doctor and film career get EA's message for every new job.

## jobmusic

- Cause: a job stops its music in map view through an event that is not in the save, and nothing connects it again after a load; at the end of the game nothing takes it away either.
- When: Load a game with a begun job: the music goes on in map view. Quit to the menu and load another game: leaving the map view starts the music of a job of the old game. Shells of buildings stay connected in the same way.
- Fix: the job is connected again after a load, and jobs and shells of a world that ends are taken off the event.

## jobbutton

- Cause: the button puts the trip to the job into the queue without a look whether EA made one.
- When: The message for a makeover stays open while the client is at school, in a towel or pregnant: its button ends with a script error.
- Fix: no trip, no order; nothing else is cancelled either.

## Overlap

- `perfectdayxp` (#1570) counts the open jobs before the day end hides them. With `jobshiftend` and `jobtagoffhours` some jobs stay visible at that moment, so a Sim who works late or leaves a survey open gets no "perfect day" experience, also without #1570. That is EA's rule for the bonus. The hooks sit on different methods and stack.
- docs/8801 (`firejobstay`, `fireleave`, `firepromo`) also swaps `Job.OnJobTimeout`, and methods next to these; the hooks stack in any order.
- simler90's core mod replaces `XpBasedCareer.UpdateXp`; `jobxpzero` only adds a step after it.
- Merge order: this branch first, then docs/9201 and up; none of them needs it to build.

## Looked at and left alone

- A new job ends a pension without a question (`RetirementKillPension` runs for every new job, also self-employment). EA's rule is kept. The game's texts were searched: the only warning says "if the Sim RETURNS to the career", so none fits, and nothing was added.
- The first raise after the highest level adds nothing, because its loop starts at 1. The level counts from 0, so this can be meant.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

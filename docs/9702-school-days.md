# 9702. Pupils and homework (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SchoolDays.cs`, checks in `SchoolDaysChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `schoolmovekeep` | on | 84040 / 84041 / 84042 | a new school building keeps the grades, the honour roll days and the after-school activities of its pupils |
| `homeworkbed` | on | 84043 / 84044 / 84045 | a child or teen who goes to bed by free will does the homework first |
| `homeworkwithcount` | on | 84046 / 84047 / 84048 | homework done with others or with help counts like homework done alone |
| `schoolstaylate` | on | 84049 / 84050 / 84051 | townie pupils stay for the club only on days when a child of the household does |
| `schoolclubdone` | on | 84052 / 84053 / 84054 | an after-school activity that ended with its recital is no longer called missing |
| `schoolresetday` | on | 84055 / 84056 / 84057 | a reset on the way to school does not count as a school day |
| `detentionhome` | on | 84058 / 84059 / 84060 | a pupil goes home after detention |

84061-84079 are spare.

## schoolmovekeep

- Cause: when the building of a job goes, EA moves the job to another one; a school is left and joined again instead, which starts with a new report card.
- When: The player replaces the school of a town. All adults keep their jobs, but every child and teen is back at grade C, the days with an A are zero, and scouts and ballet are gone.
- Fix: the report card moves to the new school of the same kind: grade, days with an A, the two notices, activities and finished recitals. It works in build mode and in Edit Town, also when the old building goes first and the new one comes later in the same visit. When a town is left without a school, EA ends the activities on purpose; that stays, and only the grade waits for a new school in the same session.

## homeworkbed

- Cause: homework competes with all other things to do and does not know that the evening ends; sleep wins once the Sim is tired.
- When: The child plays all evening, goes to bed, and the homework is late in the morning, unless the player gives the order each day.
- Fix: when free will is about to put a child or teen to bed at home, EA's own "Do Homework" goes first. Once an evening, only when a school day follows, the homework is in the pocket and not done, the Sim is not tired or exhausted (EA's own two moodlets), EA's stress test passes, there is no party and no order waits. Couch Potatoes, Rebellious Sims and Slobs go to bed as before. An order to sleep is never touched. The note "asked this evening" is forgotten when the world is left, so an earlier save of the same day asks again.

## homeworkwithcount

- Cause: homework done alone tells the wishes about each step and takes something off a punishment when it is done; the version with others does neither, the one with help only rewards the helper.
- When: A grounded child does the homework with the sister, which free will prefers two to one, and stays grounded as long as before.
- Fix: the two lines of homework done alone run for the other two ways, too.

## schoolstaylate

- Cause: the school notes that a child of the household has a club today, and only the end of that club clears the note. Detention, a field trip or a reset skips the end.
- When: From then on half of all townie pupils stay in school two hours longer every day.
- Fix: when townies ask at the end of the day, the note is cleared if no child of the household is in this school for a club today.

## schoolclubdone

- Cause: a finished activity stays on the pupil's list, and the texts look at the list only.
- When: After the ballet graduation the career panel says "missing after-school activity" on every old ballet day.
- Fix: questions about "today" skip activities whose recital is over, with EA's own test. The sign-up, which asks for all days of an activity, is not changed.

## schoolresetday

- Cause: the reset asks whether the pupil is about to go to school, not whether the pupil is there, and then ends the school day.
- When: The school run gets stuck and the child is reset: the finished homework is back at zero, and an A pupil has one more day toward the honour roll.
- Fix: a pupil who was not in school yet gets EA's other branch of the reset, which only puts the homework back into the pocket.

## detentionhome

- Cause: the bus leaves an hour after the bell, detention takes two; only after-school activities get a trip home.
- When: The child stands in front of the school until the player notices.
- Fix: after detention the pupil gets the trip home EA gives after a club, if nothing else is in the queue.

## Overlap

- `recitalbus` (#1440) lets the school bus take a pupil whose recital is over. It swaps `HasAfterschoolActivityOnDays`, too, for the bus only; both hooks stack, in any order. This branch closes the texts #1440 left open.
- `sleep` for Sims who dozed off before a shift is docs/9701, another method.
- EA's helper for the odds of homework works out two factors and returns 1; that is in the ilpatch list (docs/data/ilpatch-convert.csv) and not repeated here.
- simler90's core mod replaces the odds of beds (`BedSleepScoringFunction`), not the test used here, and none of the other methods.

## Looked at and left alone

- Homework of the old school: EA marks it as old when the building goes. The next school day brings new homework.
- One school day counts twice when a pupil is reset inside the school and goes back in. Rare, noted only.
- The unanswered call about a demotion: silent mercy for the player, left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

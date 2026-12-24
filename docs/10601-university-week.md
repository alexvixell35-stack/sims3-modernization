# 10601. The week of a student (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/UniWeek.cs`, checks in `UniWeekChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `firstclassnotice` | on | 93030 / 93031 / 93032 | "your first course starts soon" comes before the first course of today |
| `groupstudyseats` | on | 93033 / 93034 / 93035 | a study group takes the nearest tables, and whoever finds no chair studies too |
| `studytonekeep` | on | 93036 / 93037 / 93038 | studying begins with the tone the player chose last |
| `workouttonekeep` | on | 93039 / 93040 / 93041 | workouts and race training begin with the tone the player chose last |
| `reportcardonce` | on | 93042 / 93043 / 93044 | the report card is shown once per term, whoever is selected |
| `traitkeepneeds` | on | 93045 / 93046 / 93047 | a change of traits leaves needs and term grade as they are |
| `gradefreezekeep` | on | 93048 / 93049 / 93050 | a birthday after the last exam does not start the fall of the grade again |
| `bookgnome` | on | 93051 / 93052 / 93053 | the graduation gnome helps with a textbook, too |
| `gradestudy` | on | 93054 / 93055 / 93056 | a student with a D or F studies on his own once a day |
| `pregclasskeep` | on | 93057 / 93058 / 93059 | a class of today is not dropped when the pregnancy shows |

93060-93069 are spare.

## firstclassnotice

- Cause: the notice hangs on the first entry of the plan of the whole week, not of today; the loop right above it does look at the day.
- When: A student whose earliest hour is on another day (a lecture at 8 on Tuesday, a class at 16 on Monday) is told at half past six on Monday that the first course of the day starts soon, two or three days a week.
- Fix: the notice is set for the first course of today that is still to come, EA's 1.5 hours ahead (`kHoursBeforeFirstCourseToDisplayTNS`). Is none left today, there is no notice.

## groupstudyseats

- Cause: EA's method says "done" as soon as there is one free table, also when nobody got a chair, so its own way for a group without a table never runs; it also takes the tables of the lot in random order and never counts how many are enough.
- When: All chairs at the table are taken, or there are none: "Study with group" does nothing at all, again and again. With three chairs for five students two stand around. A group is sent to another floor while the next table is free.
- Fix: whoever got no chair gets EA's own order to study where he stands; got nobody a chair, EA's own way for a group without a table runs. The tables are taken in the order of the way: same room, same floor, then the others.

## studytonekeep

- Cause: book, computer and phone set the normal tone at the start of every session.
- When: "Study hard" is worth twice as much, but it has to be picked again for each session, about ten times a week, also when the Sim takes up his work again after lunch (`skillreturn`).
- Fix: the tone picked in the queue panel is remembered per Sim and set at the start of the next session, for book, computer and phone alike. "Study a little" is remembered, too. A tired student (moodlet Study Fatigue) still studies only a little, as in EA. The choice is kept in memory: after a load the first session starts on normal.

## workouttonekeep

- Cause: the list of tones is made new for every workout and nothing is chosen.
- When: "Don't break a sweat" or "push self" has to be picked again at every workout and every race training.
- Fix: the same for the workout tones and for race training. EA's test for each tone (athletic skill) still decides. In memory as well.

## reportcardonce

- Cause: each Sim of the household opens his own letter, and the window with all grades opens only when the reader is the selected Sim at that moment.
- When: Two students: one reads while the other is selected, then the player switches, and the second reads while the first is selected. No window, and the grades of the term are never shown. The other way round it is shown twice.
- Fix: when the last member of the household has read his letter and the window was not shown, it is shown then, with the content and the sound EA uses. A second window for the same term is left out. If the selected Sim reads his own letter, it comes at once, as today.

## traitkeepneeds

- Cause: three methods that change traits during play throw all needs away and make new ones; the term grade is such a need. At a birthday EA keeps the values (RecreateAllMotivesPreservingValues).
- When: A failed Personality Programming on the brain machine, or the Delusional moodlet: an A becomes a C, an F becomes a C, and a hungry Sim is suddenly fed.
- Fix: in these three methods the values are put back, in the way EA does it at a birthday. Needs that come or go with a trait do so as before.

## gradefreezekeep

- Cause: after the last exam EA stops the grade from falling; when the needs are made new, their values are kept, but not this stop.
- When: A student has a birthday between the last exam and the end of the term. The grade falls again, by about 13 points a day.
- Fix: if the grade had stopped falling before the needs were made new, it is stopped again. The value itself was never lost at a birthday.

## bookgnome

- Cause: the textbook adds a variable to all three tones that is never set; computer and phone put the bonus of the gnome there. The chance to win a gnome by studying hard is missing for the book, too.
- When: With a graduation gnome near, studying hard gives 5 at the computer and 2 with the book (bonus 3, "Study increase for a graduation gnome in your inventory").
- Fix: the bonus comes from the method computer and phone use (`GetGraduationGnomeStudyMultiplier`, 3 in the shipped tuning, in the pocket or within 8 tiles), and one roll for a new gnome (1 %) follows a session of hard study, as at the computer. **This is a big jump for owners of a gnome: "study hard" with the book goes from 2 to 5, the same as at the computer.** With `gradgnomestudy` (docs/12352) the gnome is worth 0.25 everywhere, so the book goes from 2 to 2.25; this fix asks the same method and follows.

## gradestudy

- Cause: EA made a need for it (UniversityStudy), but studying is advertised with so little of it that free will hardly ever picks it.
- When: A student fails the term while he watches TV. The player has to order every session.
- Fix: once a day, when an action of his has ended and nothing is in the queue, a student with a grade below C gets EA's own study action (`StudyWith`: textbook or phone from the pocket) with the low priority of free will. Only at home, only when no need and no mood is low, not tired, not in company or at a party, and only when there is time for a whole session before the next course and before EA's eight hours of sleep. Couch Potatoes, Rebellious Sims and Slobs do not think of it. With Free Will off nothing happens. The player can cancel it, and any order replaces it. The note "studied today" is forgotten when the world is left, so an earlier save of the same day asks again.
- Where: EA's tuning allows `StudyWith` in the university town only, and a term runs only there. The forced repro lifts this limit for its one call, because its town is a home town.

## pregclasskeep

- Cause: when a pregnancy shows, EA drops all jobs of the Sim. That is meant for gigs; for a student the jobs are the classes of today, and EA itself plans new ones for her the next day.
- When: The class that was already announced disappears from the map, and the grade keeps falling.
- Fix: in this one moment the classes of a student stay. Gigs and other jobs are dropped as before.

## Overlap

- #1800 (`worktonekeep`, `classtonekeep`) does the same for work, school and class and also swaps `set_CurrentITone`; the swaps stack and look at different actions.
- #1795 (`skillreturn`) takes ordered study and workouts up again after a need; with `studytonekeep` and `workouttonekeep` the session goes on with the tone of before. Both swap `DeQueue`; `gradestudy` only acts when the queue is empty, and an order that is taken up again fills it.
- #1739 (`groupstudyitem`) covers what a seated Sim studies with; #1735 the exam, the ceremony and the stuck F; #1802 (`homeworkbed`) the pupils.
- simler90's core mod: docs/data/mod-method-diff.csv lists none of the methods swapped here.

## Looked at and left alone

- `EatOutside.GetTablesToEatAt` has the same uncounted loop and random tables: a different package of leads (base jobs).
- `OccultTimeTraveler` also makes all needs new, for a Sim who was just created: harmless.
- `StartTime` of the career reads the first entry of the week, too, but only for the daily preparation.
- Laptop and police work tones start on normal as well: rarely used.
- Another term without going home: a new feature, not built.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

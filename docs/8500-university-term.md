# 8500. The University term: grades, exams, graduation (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TermFixes.cs`, checks in `TermFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load (the `OnJobTimeout` swap of `examskipped` and `classtoolate` is always installed and reads both switches per call). No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `gradestuck` | on | 72000 / 72001 / 72002 | a first term without credits no longer turns the grade of the major into F for good, and stuck grades in saves are repaired |
| `techgown` | on | 72003 / 72004 / 72005 | Technology graduates wear their own gown |
| `latestgown` | on | 72006 / 72007 / 72008 | a second degree is celebrated in its own gown |
| `gradfinale` | on | 72009 / 72010 / 72011 | the finale firework of the graduation plays |
| `gradcleanup` | on | 72012 / 72013 / 72014 | the ceremony sounds and search lights of the Annex end with the ceremony |
| `degreeage` | on | 72015 / 72016 / 72017 | only Sims from young adult up get degrees from story progression |
| `examskipped` | on | 72018 / 72019 / 72020 | an exam a Sim sits does not count as a skipped class |
| `classtoolate` | on | 116630 / 116631 / 116632 | a Sim still on the way when the class or exam ends turns back, and the class counts as missed |

72021-72029 are spare. `classtoolate` has its own block 116630-116632 (`fixes-116630`).

## gradestuck

- Cause: CommitCreditsAndGpaEarnedForTerm asks for any credits, bonus included, and then divides by the earned ones only; 0 / 0 is not a number, and every later term keeps it.
- When: A Sim with credit from the aptitude test, or with the 33% credit of an earlier degree, fails or drops out of the first term of a major. From then on the overall grade stays F, whatever he earns; the finished degree gives no career level, pay or performance bonus, and the diploma says F.
- Fix: when a term ends with no credits earned at all, the grade is the grade of that term, as EA does for a first term without bonus credit. After a load, every stuck grade with earned credits becomes a B, the one grade EA itself uses for credits whose terms were never graded (the honorary degree). The Sim's job then gets the pay and performance bonus of the degree through EA's own `UpdateCareerBonusesForDegree`, and a diploma that says F says B. A normal degree cannot have an F, because credits are only earned with D or better, so no real grade is touched.

## techgown

- Cause: GetGraduationUniform has no name part for Technology, so it asks for an outfit without a major, which does not exist; the gown of Technology is in the game and nothing uses it.
- When: A Technology student goes to the ceremony: EA asks for a missing outfit, all others get the gown of their major.
- Fix: the missing name part is added. EA's own code dresses the Sim.

## latestgown

- Cause: the academic career ends at midnight and the ceremony is at noon or later, so the major is taken at random from all finished ones, while the ceremony itself and the diploma use the last one studied.
- When: A Sim with two degrees may get the diploma of the new one in the gown of the old one.
- Fix: with more than one finished degree the gown is that of the last one studied, if that one is finished.

## gradfinale

- Cause: the effect name in FinishGraduationCeremony lacks its first letter; ep9StadiumFireWorksFinale_main is in the game.
- When: At the end of each ceremony EA asks for an effect that does not exist, and nothing is seen.
- Fix: the same code with the right effect name.

## gradcleanup

- Cause: CleanupAmbientSoundsAndVfx stops the fireworks and only adds the default sounds once more; the ceremony sounds stay and the search lights stay on.
- When: After the first graduation everyone who enters the Annex hears the ceremony for good, more layers with each term, and all search lights of the lot burn day and night.
- Fix: the old sounds are taken off before EA adds the default ones, and the search lights that were dark before the ceremony are switched off. Lights that burned before stay on. The list of lights is not saved, so a save during the ceremony leaves them on.

## degreeage

- Cause: SpecialStoryProgressionAtUniversity and AddAcademicsDegree take every human with a career manager; EnrollAcademics, the third way, asks for young adult or older.
- When: Children and teens of the university town have finished degrees after some days away.
- Fix: the test of `EnrollAcademics` (young adult or older) in both other ways. Degrees that children already have stay.

## examskipped

- Cause: OnJobTimeout looks only for the class interaction; exams run under a definition of their own, which EA asks for next to it in MissingWork and GetHoursUntilWorkString.
- When: At the end of each exam the job is booked as missed and the class as skipped, and the "Skip Class" wishes count it. With the Taking The Day Off moodlet the substitute is judged on top and can fail the exam.
- Fix: an exam in the queue goes the same way as a class in the queue: the course ends as attended.

## classtoolate

- Plain: a Sim still on the way when the class or exam ended went on to the empty building, and the class counted as attended. Now the Sim turns back and the class counts as missed, as for a Sim who never set out.
- Cause: `OnJobTimeout` looks for the class order in the queue and, when it finds one, only marks the course as attended; it does not ask whether the Sim ever got there.
- When: a Sim of the player is on the way (or the order is queued behind another) at the end hour. The order stays in the queue and the class is booked as attended.
- Fix: at the end hour, an order of this course (class or exam) in the queue of a playable Sim, which is not the running order or whose Sim is not yet inside the rabbit hole, is cancelled. Then EA's own `TimeoutOccurred` runs (judges a substitute, or books the class as skipped), the missed-job event is sent and EA's `Cleanup` runs. The end hour is marked as over first, so an error below cannot make it run twice. Anything that is not this case goes EA's way.
- Limits: only playable Sims; a Sim who is leaving another building keeps EA's way. Same method as `examskipped`; with `classtoolate` off and `examskipped` on, only the exam is handled, as before.

## Overlap

- simler90's core mod changes `TravelUtil.SpecialStoryProgressionAtUniversity`, `AddAcademicsDegree+SimSearchContext.IsValid` (it adds the same age test there) and `AddAcademicsDegree.Execute` (docs/data/mod-method-diff.csv). With that mod `degreeage` finds nothing to do in `IsValid` and still covers the other way. The other switches touch none of its methods.
- `unigradkeep` keeps the ceremony interaction and is not touched. #1360 hooks `AttendUniversityClassInRabbitHole.InRabbitHole`, not the job.
- `AcademicCourse.OnJobTimeout` is hooked by no other open PR (looked up 2026-12-23 by method name over the open PRs' branches; #1765 and #1756 hook `Job.OnJobTimeout`, #1822 and #1152 `Gig.OnJobTimeout`: other classes). #1736 (`SocializeTone.Update`), #1800 (`ConfigureInteraction`) and #1141 (`SocializeTone`, `InRabbitHole`) touch the class interactions of the same course, not this method.

## Looked at and left alone

- "The scholarship warning shows once in a lifetime": `mHasBeenWarnedOfFailure` is neither exported nor merged, so each trip to the university starts without it. No fault.
- "The graduation invitation says tomorrow" is a text of EA; the hour is a tuning value.
- `ep8PumpkinSmash` and `ep6ZStarFishBat_main` do not exist either, but the game has no effect with a near name.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`classtoolate-force` (queue `force-classtoolate-1223`, step `classtoolate_force`, ops setup | trigger | read | undo): SIMULATED, one command: a test Sim with EA's own enrolment (made in the home world) gets EA's class order, then EA's exam order, put into the queue by hand, and EA's own end of the course is called. Nobody walks. In the off arm the exam is booked as attended by our `examskipped` (EA alone books it as missed); the class is EA's own behaviour. In r24-sv01 (2026-12-24) the earlier version gave no result, because EA's queue refused the order. Off: the order stays and the course is attended = `BROKEN` (would 116630); on: the order is gone, the class counts as missed = `FIXED` (fixed 116631), errors 116632 = 0. One class and one exam case. Forced: the day of the exams, set for each case and put back, and the end hour; the watcher looks for 5 Sim minutes (our own number). `examskipped` stays at its default in both arms. Not tried in game. No verdict if the Sim was already inside, the order had gone before the end hour, or never ran.

# 8500. The University term: grades, exams, graduation (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TermFixes.cs`, checks in `TermFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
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

72021-72029 are spare.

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

## Overlap

- simler90's core mod changes `TravelUtil.SpecialStoryProgressionAtUniversity`, `AddAcademicsDegree+SimSearchContext.IsValid` (it adds the same age test there) and `AddAcademicsDegree.Execute` (docs/data/mod-method-diff.csv). With that mod `degreeage` finds nothing to do in `IsValid` and still covers the other way. The other switches touch none of its methods.
- `unigradkeep` and `gradstuck` (docs/587, 2052) keep the ceremony interaction and are not touched. #1360 hooks `AttendUniversityClassInRabbitHole`, not the job.

## Looked at and left alone

- "The scholarship warning shows once in a lifetime": `mHasBeenWarnedOfFailure` is neither exported nor merged, so each trip to the university starts without it. No fault.
- "The graduation invitation says tomorrow" is a text of EA; the hour is a tuning value.
- `ep8PumpkinSmash` and `ep6ZStarFishBat_main` do not exist either, but the game has no effect with a near name.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

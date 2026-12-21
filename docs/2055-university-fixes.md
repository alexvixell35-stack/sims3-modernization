# 2055: three EA University Life bugs (Socialize tone clock, scholarship probation, null Coworkers)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). In game: forced probes PASS (ball-1214l16, 2026-12-15).

Switches (all default on, each with a `...hh` twin on, EA bugs so household Sims too): `classsocializetime`,
`scholarshipprobation`, `academiccoworkers`. Code: `mods/ts3fixes/src/UniFix1215.cs`, rules in `UniFix1215Core.cs`, self-check
`tools/selftest/unifix1215`, status op `UniFix1215Check` (`status`, `result`). Counters 24040-24048 (would / fixed / errors per fix), nothing saved.

1. **classsocializetime** [verified]. `AcademicCourse.SocializeTone` keeps `mLastTime` as an instance field, but the tone is one object for everyone (`sClassToneList`). `Update` takes the minutes since `mLastTime` and resets it, so with N students on the tone each gets about 1/N of the time: the student LTR gain (`kStudentLTRPoints` per hour) and the `CoworkerMeetTime` countdown run slow. `Begin` resets it for everyone too. Hooks on `Begin` / `End` / `Update`: the last time is kept per `InteractionInstance` (Begin sets it, End removes it), put into `mLastTime` before EA's `Update` and read back after. A Sim already in the tone at load has no entry and uses EA's value once. No polling, no alarm. Limit: a reset interaction that never reaches `End` leaves its entry (map cleared past 256).
2. **scholarshipprobation** [verified]. `AcademicDegreeManager.RenewSholarship` sets `onProbation = true` after one term under C (gradePercentage is 0-100; the fix reads the tuned `kGradeCPercent`, which the in-game probe read as 30, D as 15; the code default C is 60) and never clears it after a passing term, so a Sim warned once loses the scholarship with no warning on any later bad term. Post-hook: when the aid is still a scholarship type, credits earned > 0 and the grade >= `AcademicsUtility.kGradeCPercent`, `onProbation` is cleared.
3. **academiccoworkers** [verified]. `Occupation.Coworkers` is created for academics only in `AcademicCareer` (the roster pass), so a student with no other student of the same degree keeps `null`. After class, `AttendUniversityClassInRabbitHole.InRabbitHole` (Socialize / Cheat / TextChat tones, in the chatty-TNS branch) loops `Actor.CareerManager.Occupation.Coworkers` with no null check: a NullReferenceException (the class credit is already given; the TNS or opportunity is lost, a script error is logged). Sibling code (`Occupation`, `CommonDoor`) checks null. A hook on `InRabbitHole` gives an academic occupation an empty list first.

## Proof status

Forced repros `classsocializetime-force`, `scholarshipprobation-force`, `academiccoworkers-force`, queue
`tools/harness/queues/force-pr1141-1221.json` (one job each, NPC Sims and throw-away objects, agent steps in
`ForceUniFix1215Handlers.cs`). Each runs EA's hooked method with the switch off, then on. Counters per fix: `<sw>_would`
(24040-24042, case seen with the fix off), `<sw>_fixed` (24043-24045), `<sw>_errors` (24046-24048); `UniFix1215Check result`
writes one line per fix to ts3native.log. The academiccoworkers case is partial: it checks Coworkers after the hook, not EA's
exception. Built from code 2026-12-21, not yet run in game.

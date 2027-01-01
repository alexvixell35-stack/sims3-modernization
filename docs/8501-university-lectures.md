# 8501. University lectures and labs (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LectureFixes.cs`, checks in `LectureFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Why `lecturestart` is off: each note taken gives 2 points of academic performance per half hour and each question 3 (interaction tuning of `TakeNotes` and `AskQuestion`), from the moment the student sits. The half hour cut off is lost performance. A trip of more than an hour ends after the start; today it has half an hour more.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `lecturequeue` | on | 72030 / 72031 / 72032 | the end of a lecture or lab keeps the orders the player gave |
| `professorwait` | on | 72033 / 72034 / 72035 | the professor goes on when the student he called on no longer asks |
| `lectureload` | on | 72036 / 72037 / 72038 | a lecture or lab loaded from a save still notices who leaves, and ends cleanly |
| `staleclassmate` | on | 72039 / 72040 / 72041 | a name on the student list that is no student any more stops no lecture and no tone |
| `lectureretry` | on | 72042 / 72043 / 72044 | an NPC student whose action failed goes on, as the professor does |
| `lecturenoboard` | on | 72045 / 72046 / 72047 | a professor without a whiteboard speaks at the podium |
| `lecturechairs` | on | 72048 / 72049 / 72050 | a hall with fewer chairs than students still works |
| `lecturestart` | off | 72051 / 72052 / 72053 | household students set out for a lecture or lab at EA's travel time before it begins, not an hour and a half before |

72054-72059 are spare.

## lecturequeue

- Cause: GivingLecture.CleanUp cancels every action of every student, and five minutes later EverybodyLeave.GoHomeAndQuit sends every student home, household Sims too; the lab does the second part.
- When: Queue something for the Sim during the lecture: at the end hour it is gone, and he goes home.
- Repair (1 Jan 2027, proven in game, run solo-1736r): a lab pushes a new action until it has ended, and that is after everyone is sent home. Until
  then the fix took this last action for an order of the player, so a household student without orders stayed on the lot after every lab.
  Now the lab's own actions do not count; EA's way home stands in the queue behind the action he is in.
- Repair (1 Jan 2027, proven in game, run solo-1736r): the same after a lecture, when its last action (still on the way to the hall, or asking a
  question) needed more than five minutes to stop. An action that is cancelled and only winds down is no order any more, and the actions
  of the lecture are remembered until everyone is sent home.
- Fix: for a household Sim with orders in the queue only the actions the lecture itself pushed are cancelled, and he is not sent home five minutes later; he leaves the lecture (role, frozen motives, attendance event, first-lecture moodlet) as EA's end does it. A household Sim without orders goes home as before.
  What the lecture or lab itself told him to do is no order, nor is a follow-up of such an action. NPC students and the professor are unchanged.

## professorwait

- Cause: AnswerQuestion waits for a flag that only the AskQuestion of the student sets; the two actions are not linked and the wait has no limit.
- When: The student is cancelled, or his half hour ends while the professor still turns and points: the professor stands there until the lecture ends.
- Fix: the wait also ends when the Sim he called on is no longer in the question he was called on for. The professor then takes his next action, as after an answer.

## lectureload

- Cause: the two handlers for Sims who leave the lot or are destroyed are added in the constructor, which does not run on a load; RemoveSim and the clean-up do not ask whether the Sim is still there.
- When: Save during a lecture and load: a student who leaves keeps his motives frozen until the end hour. If one of them is destroyed, the end throws before the saved instance is cleared, and no lecture ever starts again in that world.
- Fix: after a load both handlers are added again, once. Sims who are gone are dropped from the list, and taking such a Sim out does nothing, so the end always reaches the line that clears the instance.

## staleclassmate

- Cause: FindStudentSims, SetNewProfessor and the Socialize tone read the academic career of everyone on sAcademicSims without asking whether there is one.
- When: A Sim who left the list half (see `studentleave` for the known source) stays on it in the save: every lecture and lab of the world throws before it begins.
- Fix: before each of the three readers runs, names without a Sim or without an academic career are taken off the list. A Sim who is a student always has one: the list is filled after enrolment and emptied when the career ends.

## lectureretry

- Cause: StudentInteractionFailed and LabSituationFailed give nothing new to a Sim who is still on the lot; the professor has three tries.
- When: A student who did not reach his chair once stands around until the end hour with frozen motives.
- Fix: an NPC student still on the lot gets a next action, at most three times in a row; a finished action starts the count again. Household Sims are left alone, since their cancel is an order.

## lecturenoboard

- Cause: PushRandomProfessorInteraction asks for a podium and a whiteboard before it takes one of the two.
- When: A lecture hall of the player with a podium and chairs only: the professor walks in and does nothing.
- Fix: with no whiteboard in the room, and no student asking, he takes EA's podium action.

## lecturechairs

- Cause: each student gets a chair number up to the number of students, and the chair list is read with it unchecked.
- When: Eight students and five chairs: three of them end in a script error as soon as they arrive and stand around.
- Fix: a chair number beyond the list is dropped, and EA's own search for a free chair takes over. In a room with no chair at all nothing is pushed.

## lecturestart

- Cause: the job, and with it the lecture, is made at kHoursBeforeCourseStartToDisplayMapTag (1.5), a value that names the map tag; every student is sent off in the same moment.
- When: Players see their Sim leave, and the lecture begin, long before the time on the schedule.
- Fix: a household student who is elsewhere sets out `AverageTimeToReachWork` before the lecture or lab begins. That is EA's own travel time for work (`kHoursBeforeAutonomyPushesToGoWork`, 1 hour). An order to attend ("Attend lecture", the map tag, "Go to work") works at any time. NPC students and the professor go as before, so the hall is ready. After a load the waiting student is sent at once, because the alarm is not saved.

## Overlap

- `labobjectpush` (docs/587) swaps `PushLabSituationInteraction` too; `lecturestart` sits in front of it and hands everything else on.
- `studentleave` (open PR) removes the known way a name stays on the list; `staleclassmate` is for names already in saves. #1360 swaps `SocializeTone.Update` and an older branch `SetNewProfessor`: the swaps stack.
- simler90's core mod changes `AcademicCareer.RemoveStudent` and `RemoveProfessor` only (docs/data/mod-method-diff.csv).

## Looked at and left alone

- A lecture hall without a podium: EA's own catch ends the lecture, and there is nowhere for the professor to stand.
- The same blanket cancel in `FieldTripSituation`, `CaughtSituation`, `ImprovedProtestSituation`, `VisitSituation`, `GroupingSituation`, `UFOInvasionSituation`, `MedicalEmergencySituation` and `FirefighterEmergencySituation`: follow-up, each needs its own reading.
- A lab for a Sim without an object of his own: `labobjectpush` covers it.
- Normal classes in the rabbit holes also begin an hour and a half early. They earn by the hour, so a later start only takes performance away.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `lecturequeue-force` ends with two labs (ops `lab`, `labread`): a student with the lab's
own action only must be sent home, one who also has an order must stay and keep it. Then the same with two lectures (ops `late`,
`lateread`) that end while the action they gave still winds down.

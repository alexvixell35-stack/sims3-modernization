# 2143: a student alone in a major cannot leave the university career (studentleave)

2026-12-19. Static only: decompiled code and ilspycmd (`AcademicCareer`, `ActiveCareer`, `Career`, `Occupation`, `Household`, `AcademicDegreeManager`). Built, not run in game.

## The bug [verified, decompiled + ilspycmd]

- `AcademicCareer.LeaveJobNow` calls `RemoveStudent` before `base.LeaveJobNow`.
- `RemoveStudent` walks `AcademicCareer.sAcademicSims`, which still holds the leaving student, and calls `academicCareer.Coworkers.Remove(OwnerDescription)` on every `AcademicCareer` of the same degree. It does not check for null.
- `AcademicCareer` derives from `ActiveCareer`. `ActiveCareer.Clone` is a plain `MemberwiseClone`, so `Coworkers` starts null. Only `Career.Clone` makes a list.
- `SetUpStudent` makes the list only when another student of the same degree is already in `sAcademicSims`.
- So a student alone in their major throws `NullReferenceException` in their own `LeaveJobNow`:
  - the occupation is never cleared, and the jobs, alarms and listeners of `base.LeaveJobNow` stay;
  - the Sim stays in `sAcademicSims`.

## Who sees it

- **Term end.** `Household.OneDayPassedUniversityUpdates` calls `OnTermCompleted` → `LeaveJob` for every student of every household, inside one `try { } catch (Exception) { }`. The first throw skips:
  - every later student: no degree credit and no `LeaveJob`;
  - the "one hour left" notice and the return-home alarm. The trip then ends a day late, through the next day's fallback branch.
- **Drop out.** `AcademicDegreeManager.DropOut` sets `IsDroppingOut` and then calls `OnTermCompleted(0f)`, which throws the same way.

## Fix: `studentleave` / `studentleavehh` (off)

- A hook on `AcademicCareer.RemoveStudent` (stacked over courselistener's hook) runs before EA's body.
- Every same-degree `AcademicCareer` in `sAcademicSims` whose `Coworkers` is null gets an empty list. That is the list `SetUpStudent` would have made if the student had a classmate. EA's code then runs unchanged.
- Which switch applies depends on the leaving student: `studentleave` for NPC students, `studentleavehh` for household or selected Sims and Sims of unknown scope. The fix lets EA's own leave finish, so it changes household career state.
- Counters:
  - [10750] lists given;
  - [10751] leaves that needed one;
  - [10752] errors (EA's body still runs).
- Checks: `Ts3Fixes.Fixes.StudentLeaveCheck`, repro `studentleave-check`, and offline `tools/selftest/studentleave`.

## Overlap

- Open PR #1141 (`academiccoworkers`) gives the list in `AttendUniversityClassInRabbitHole.InRabbitHole`. That is for a different throw, and it misses a student who never attended a class. This fix guards the leave itself. The two can be on together.
- `courselistener` (docs/555 §4) hooks the same method for its listeners, and the two hooks stack.
- No NRaas, simler90 or zoezoe code is used.
- With simler90's core installed EA's fault does not show: that core has a null test of its own in `RemoveStudent`. The harness game has it, so the forced repro accepts both answers in its off arm and proves that the list is missing and then given. NRaas Career has its own enrolment and was not read for this.

## Repro

1. Use a University save with one household student alone in a major (no NPC student of that degree).
2. End the term, or choose Leave University.
3. Off: the Sim keeps the AcademicCareer, and later students get no credit.
4. On: `lists` +1, `leaves` +1, and every student leaves the career.

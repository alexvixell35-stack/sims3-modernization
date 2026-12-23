# 12367. Two University orders that promise a better grade and give none

2026-12-23. Built from code, NOT RUN in game. Read in the IL of the shipped assemblies and in the shipped XML. Code: `mods/ts3fixes/src/UniGrade.cs`. Both switches are ON by default and read per call. Counters are would / fixed / errors. No tuning value of EA's changes, in files or in memory, and no save data is added.

## followergrade (118531-118533, University Life)

- What the player sees: a student with a blog picks "Ask Followers for Help with Academics" on the smartphone. The game says that the Sim gained a wealth of knowledge from the followers' suggestions, and the order is closed for eight hours. The grade does not move. The order does give Social Networking skill.
- Cause, in two parts:
  - The order's tuning has a grade gain, but its amount is 0 (advertised 100, actual 0, per hour).
  - `AskFollowersForHelpWithSchool.Run` sets EA's follower multiplier before it begins the gains. `SetMotiveMultiplier` only changes gains that have begun, so the multiplier reaches nothing. Even an amount above 0 would not be multiplied.
- Nothing else in the order pays the grade. Skill points raise the grade of a major that lists the skill; that is EA's separate rule and stays.
- Fix: when EA's order asks for the multiplier, a gain is booked with the order: the amount times EA's multiplier. EA's own end of the order pays it, once. A run that is torn down before that end pays nothing.
- **The amount is our choice. EA ships no number for this order.** We take what one question in a lecture gives (3 points in the shipped tuning of `AskQuestion`), read from the loaded tuning, so a tuning mod for questions counts here too. EA's multiplier goes from 1.05 (under 20 followers) to 2.0 (2000 and more), so one order gives about 3.2 to 6 points.
- Conditions are EA's: an enrolled student, a smartphone, a blog with a follower, eight hours between two orders. Between terms EA freezes the grade; then nothing is booked.
- Stands down when a tuning mod gives EA's row an amount of its own, or when the row for questions is missing or 0.

## skeletongrade (118534-118536, University Life)

- What the player sees: the catalogue says that Physical Education and Science and Medicine majors "both get a boost to academic performance" from the anatomy skeleton. "Bone Up" gives it, "Test Skeletal Structure" does not.
- Cause: `TestSkeletal.Run` names both majors and asks for the gains by major, but the order's tuning has no row for the grade.
- Fix: after EA has begun the order's gains, Bone Up's row is begun too, read from Bone Up's loaded tuning (1 point an hour in the shipped file). EA's order ends it. The majors are the ones EA's order hands over.
- In the Physical Education class activity the lab gives its own grade, and this comes on top. EA does the same for Science students with Bone Up in their lab.
- Stands down when a tuning mod gives the order a grade row of its own.
- simler90's core mod replaces `TestSkeletal.Run`. Its body makes the same two calls (read in IL), so the fix works with it.

## Downsides

- followergrade: students with a blog get a little more grade than before, about one to two lecture questions every eight hours.
- skeletongrade: small effect. Students who are not played get it too, as with Bone Up.

## Together with our other fixes

- `askcooldown` (docs/8503, #1738) gives every Sim a waiting time of his own and wraps `Run` and `Test` of the same order. This fix hooks `GetIncreasedAcademicPerformance`, which both bodies reach. The code merges in either order; shared list files (counters, registry, repros) can conflict as always.
- `studybuffbonus` and `geniusiqboost` (docs/2024) change multipliers that EA sets with `SetMotiveMultiplier`. Neither gain here goes through it, so nothing is counted twice.
- No other fix of ours pays a grade for these two orders.

## Repro

Queue `unigrade-1223`: `followergrade-force`, `skeletongrade-force`, each off then on. A test Sim is enrolled by EA's own enrolment at home, and the grade is unfrozen as EA does when a course begins.

- followergrade: 600 followers. EA's order runs in the queue to its end. The grade before and after is compared, less what it moves by itself. Off: 0. On: question amount times EA's multiplier. Controls: a Sim who is no student is refused by EA and gets nothing; a student whose term is not running gets nothing; EA refuses a second order at once.
- skeletongrade: for Science the gains of EA's order are begun and ended as in its Run; for Physical Education EA's order runs in the queue to its end. Off: no grade booked. On: Bone Up's amount booked for both, and the grade rises. Controls: a Sim who is no student and a Business student get nothing; Bone Up gives its amount once and moves no counter.
- What they do not show: the class activity, a real term at University, simler90's body of the order, and followergrade together with #1738.
- Numbers of ours, for the test only: 600 followers, 20 Sim minutes to measure the grade without an order, a quarter (followergrade) and a half (skeletongrade) of the expected gain as room. In the skeleton test the order always plays its first animation and gives no skill points, because skill points raise the grade too.

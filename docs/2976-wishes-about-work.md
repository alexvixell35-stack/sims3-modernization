# 2976: Wishes about work that the Sim's job cannot fulfil

2026-12-28. Code: `mods/ts3fixes/src/WorkWishJob.cs`. Switch `workwishjob`, on by default. Test: `workwish_force`, repro `workwish-force`.

A player saw the wish "Call In Sick" on a self-employed Sim. A self-employed Sim has no such call on the phone, so the wish stays until it
times out, or for good once it is promised.

## 1. Cause

The game has three kinds of jobs: `Career` (building jobs), the professions (`ActiveCareer`, which includes the student) and the self-employed
(`SkillBasedCareer`). Six wishes wait for something that only some of them do, and their checks do not ask.

| Wish | Who can fulfil it | EA's check | Who got it wrongly |
|---|---|---|---|
| Call In Sick (202590135) | `IsEligibleForUnpaidTimeOff`: all but self-employed and students (`Phone.CallToTakeUnpaidTimeOff`) | none | self-employed, students |
| Skip work (2426637644) | `Career` only: the one sender of `kSkippedWork` for a worker is `Career.cs` | not self-employed, no student | professions |
| Slack off at work (3352278683) | `Career` only (`TakeItEasyTone`) | none | professions |
| Get demoted (4052838794) | `Career` only (`kCareerDemotion`) | none | professions, self-employed, students |
| Get fired (179258286) | `Career`, and of the professions only `Daycare` | none | the other professions, self-employed, students |
| Quit job (1910883327) | `CanQuit`: all but students | has a job | students |

"Call In Sick" is our own doing. EA's data never offers it to anyone: its two nodes score a list of jobs that is empty. `wishnolisthh`
(docs/923 §19) filled the list with every job. The other five are EA's.

**Where they come from [decompiled]:** "Skip work" follows from low fun (tree Stressed) and from the ServoBot tree, for any job. "Slack off"
follows from the first arrival at work, which a profession also reports. "Get demoted" and "Get fired" follow from a promotion of an Insane
Sim, and a level in a profession or in self-employment counts as one. "Quit job" follows from a new child in the household.

Checked and right: "Go to work" follows only from being late, which a `Career` alone reports. "Get a raise" counts the levels of a profession
too (`Occupation.OnLevelProgression`), and "Get promoted" those of every kind of job. "Work at home" asks for a `Career`, "Become friends
with boss" for a boss, "Retire" for `CanRetire`.

## 2. Fix

The three checks (`DefaultCheckFunction`, `HasNonSkillBasedCareer`, `HaveAJobCheckFunction`) first look whether the wish is one of the six and
whether the job can fulfil it. If not, the answer is `kBecomeActiveButNonVisible`, as EA's own checks answer for a wrong job. EA tests the
shown and promised wishes again every two hours, and this answer takes such a wish off the panel.

## 3. Test

In game, `workwish_force` (2026-12-28, Bridgeport, simler90's core loaded): one adult of the household gets the job of a gardener (self-employed),
fire fighter (profession), student and doctor (building job) in turn, and each of the six wishes is offered to them.

| | off | on |
|---|---|---|
| wishes shown that the job cannot fulfil | 13 | 0 |
| wishes shown that the job can fulfil | 9 of 9 | 9 of 9 |
| "Call In Sick", already on the gardener's panel | stays | goes |

## 4. Saves

Nothing is written. A wrong wish that is already shown or promised in a save goes at the next test of the shown wishes.

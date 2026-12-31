# 12657. Days off that cost too much, and a client's birthday (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2367a). Four source files in `mods/ts3fixes/src`: `LeaveDays.cs` (`matchsickday`, `weekendgraduation`) and `MakeoverBirthday.cs` (`makeoverbirthday`), with their checks in `LeaveDaysChecks.cs` and `MakeoverBirthdayChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `matchsickday` | on | 121360-121362: matches with leave that is not used up (off) / used up by the match (on) / errors |
| `weekendgraduation` | on | 121365-121367: days off for a free day (off) / taken back (on) / errors |
| `makeoverbirthday` | on | 121370-121372: birthdays of a client that the game would start (off) / left for later (on) / errors |

## What happens

- **Sick day for a match** (`ProSports`, level 5 and up): a day of leave is taken off the account by `Occupation.UpdateDaysOff`, and only the start of a regular shift runs that. Match days (Wednesday and Sunday) are not training days, and the two match alarms do nothing for a Sim who is off. So the day stays in the account. The Sim misses the match and the next training day, and the pay comes on that later day. The game's own countdown in the career panel does count a match as a used day.
- **Graduation at the weekend** (`School.GraduateSim`): everybody of the family gets a paid day off for the day of the ceremony, also those who are free that day anyway. Their day is used up on the next working or school day.
- **Birthday of a makeover client** (`AgingState.AgeTransitionWithoutCakeCallback`): a townsperson who has a birthday out of sight walks home, is taken away and comes back a stage older as a new body. The makeover hangs on the old body, so the job is lost, without a word from the game. The game holds back a birth and a change of the occult for such a client (`Stylist.IsStyleeJobTargetOfAnyStyler`), but not a birthday.

## The fix

- `matchsickday`: the start of the match takes the day as the start of a shift does, paid days first. The end of the match then runs the game's own end of a shift (`Career.RegularWorkDayEndAlarmHandler`): it pays a paid day of leave as in every other job (the pay of a normal day, not of a match), ends the sick day marks and sets the countdown. It pays once: the day is no longer in the account, and the match itself pays nothing to a Sim who is off. Unpaid leave is not paid. Leave asked for during the match is for the next shift, as in every job.
- `weekendgraduation`: after the game's own function, a job or school that had no leave before and has no shift and no match on that day loses the one day again.
- `makeoverbirthday`: while the townsperson is the client of a makeover in the list of anybody in the played family, the birthday alarm is left out. It rings again every 15 minutes, so the birthday follows after the job. Jobs run out by themselves. Cakes, wish rewards, cheats, the death of an elder and the played family are not touched.

Not covered: a day off that is already in an account from before. A birthday that has begun before the makeover came into the list goes on. An elder client who dies still ends the job.

PRs 1878 and 1881 change `School.GraduateSim` for other faults. This one works with and without them.

## Test

`matchsickday-force`, `weekendgraduation-force`, `makeoverbirthday-force`. Each does everything in one step and puts it back. The first two move the clock and use a stand-in job made from the game's own career data. The first also plays the next training day from its start to its end: that is where a second pay would come. The third makes the selected Sim a stylist with one makeover and makes the townsperson's birthday due, both for the length of the call.

## Result (2026-12-31, run solo-2367a)

Sunset Valley, simler90's core installed. All three checks passed, no errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `matchsickday` | One paid day off, taken for the match on Wednesday | Day still there after the match, nothing paid; the athlete is off for Friday's training too | Day used and paid (385 of 385) by the match; at work on Friday |
| `weekendgraduation` | Graduation on a Saturday, job from Monday to Friday | Off on Monday too; 6 others of the family get a day | At work on Monday; nobody gets a day |
| `weekendgraduation` | Graduation on a Wednesday | One day off, at work the next day | The same |
| `makeoverbirthday` | A client's birthday during the makeover | Begins during the job | Begins after the job |

Forced: a stand-in athlete, the graduation and the birthday alarm are started by the test. Not seen in a natural run.

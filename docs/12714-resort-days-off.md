# 12714. Days off for a resort stay: a game that hangs, and days that stay (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2431a). Source `mods/ts3fixes/src/ResortStay.cs`, check `ResortStayChecks.cs`. No tuning file changes. Two bugs of the game (Island Paradise). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `resortfreeze` | on | 123450-123453: bookings that would hang (off) / days counted on the field (on) / errors / days added |
| `resortdaysback` | on | 123460-123464: check-outs with days left (off) / with days taken back (on) / errors / days taken back in all / bookings noted |

## What happens

**The game hangs.** A booking gives everybody in the group unpaid days off for the whole stay (`Occupation.EnsureVacationDays`): it adds a day as long as `HoursUntilWork <= hours`. Each day raises the field `mHoursUntilWork`. But while a pager call runs, `Medical` and `LawEnforcement` answer `HoursUntilWork` with 1, or with 0 when the Sim is late for it. That answer never rises, the loop has no other end and nothing in it lets the game go on. It takes a doctor or special agent in the group, within 3 to 4 hours after the pager went off. Families of the town book with the whole household, so one of them can do it too; that was not followed to the end.

**Days that stay.** A check-out (`ResortManager.CheckOutSim`) removes the guest, but not the days off. Who books four days and leaves after one has no work and no school for the rest of them, and there is no way to take them back.

## The fix

- `resortfreeze`: when the job does not answer with the field, or a special shift runs, the same loop runs on the field. All other jobs run the game's own loop. The number of days is the same as for that Sim without a pager call. The loop also stops when two days in a row change nothing. One such day is normal: before work on a free day the first day off does not count. A plain count (the days of the stay and two weeks) ends it in any case, and after an error the game's own loop is not run either.
- `resortdaysback`: what a booking and its extensions add is noted per guest. At the check-out the days still left of it are taken back, for work and school. Days asked for by phone stay; they are used up first. When a phone request is made during the stay, nothing of the booking was left (the game takes a request only with no unpaid day left), so then nothing is taken. Never below zero. Who checks out in the middle of the working hours stays free for today. Who is still a guest at a second resort keeps the days at the first check-out; the note goes over to the other stay, and its check-out takes back what is left. An extension by the others no longer gives days to a Sim of the group who has left.

**Save.** The note is one number in the list of the group in the guest's own booking, which the game saves. The game looks up each number there as a Sim and passes over one that is nobody, so the save also works without this mod. It goes away with the booking. Bookings without the note, made before the fix or with the switch off, are left alone; an extension is noted from then on.

Not covered: the days left when a resort is closed while guests are there. A stay that runs to its end is as before. So is a second stay that runs to its end after days of a first one went over to it. That the game meant the days to end at an early check-out is our reading; no line in it says so.

Other loops of this kind: a script listed the `while`, `do` and `for` loops in the game's code whose condition asks a member by a name that some class overrides: 127. It set aside those with a wait, a count, a removal, a route or a way out in them, by these words only. The 8 that remained were read. Seven come to an end. One is a loop of this kind: the test command of `PetBowl` that empties the bowl runs as long as `HasFood`, and the bottomless bowl (`PetBowlBottomless`) always answers yes. It hangs the game, but it is only in the game's debug menu, so it is not changed here. The ones set aside were not read one by one.

The loop was also run outside the game against a copy of the game's rule for 426,720 cases (work days, weekday, hour, shift, days off before, length of stay): the same number of days each time.

## Test

`resortfreeze-force` and `resortdaysback-force`. Each makes a grown Sim of the family a doctor for one step and books at a manager that stands in for a resort. With `resortfreeze` off a copy of the loop runs for 200 steps and gives up. With it on, the real booking is called only when the case is recognised and, for the stay without a call, when the copy came to an end. Who is pregnant, at work, retired, a doctor already or has a job task is not used for the doctor. Job, days off and an earlier doctor's job are put back in the same step; small things such as the map marker of the hospital and the alarm time may differ, so do not keep the save.

## Result (2027-01-01, run solo-2431a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `resortfreeze` | A doctor on a pager call books 1 or 4 days: a copy of the loop is still running after 200 steps, so the game would freeze. The same for one who is late for the call | The real booking ends with 1 and 4 days, as without a call |
| `resortdaysback` | 4 days booked, left early: work and school stay off for 4 days | Work and the "on leave" mark are back at once. Days taken by phone stay. A child who stays longer keeps its days until it leaves; a guest of two resorts keeps them until both stays end |

Forced: the game's own booking and leaving steps were called with test Sims. Not seen in a natural run.

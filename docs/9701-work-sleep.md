# 9701. Getting up for work and school (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WorkSleep.cs`, checks in `WorkSleepChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

A sleep the player ordered: EA ends it at the wake-up time of the job when it began before that time, so such a Sim gets up for work today already. When the player sends a Sim to bed later than that, EA has no case for it. The order stands, and this branch leaves it alone.

"A time the player set by hand": the clock has no such setting. The player only chooses who is woken; EA takes the time from the job or the school.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `workwake` | on | 84020 / 84021 / 84022 | a Sim who dozed off without an order gets up when it is time to leave for work or school |
| `alarmclockjob` | on | 84023 / 84024 / 84025 | the alarm clock of a teen with a job rings for school, also after a promotion, a new job, a lost job or a load |
| `alarmclockdayoff` | on | 84026 / 84027 / 84028 | the alarm clock is quiet when the job or school it rings for has a day off |

84029-84039 are spare.

## workwake

- Cause: a sleep that begins before the wake-up time of the job ends at that time; one that begins later runs until the Sim is rested. A sleep of free will also takes the rank of an order, in a fairy house even the next higher one, so the way to work waits behind it.
- When: The Sim comes home from the night shift or stays up all night, falls into bed at 8:30 and has to be at work at 9:00: he sleeps through the shift, and the player only sees "missing work".
- Fix: when the way to work is in the queue (EA's push, the car pool or the school bus) and the running sleep was started by free will, the sleep ends the way the alarm clock ends it. EA's own lead time decides when: the average trip, or the arrival of the ride.
- Repair (1 Jan 2027, passed in game 2 Jan, multi-25b): the fix only knew the rank of an order, as in a bed. A sleep in a fairy house has the rank `High` (`FairyHouse.Sleep.Run`), so a fairy who went to bed there by free will slept through her shift. Both ranks count now; a sleep the player ordered still goes on.

## alarmclockjob

- Cause: one Sim has one ring, for the earlier of school and job. When a job begins, changes its level, is loaded or ends, EA sets the ring to the time of that job, or to 6:00, without a look at the other one.
- When: Part-time jobs start at 15:00 or later. A teen promoted at 19:00 gets the next ring the next afternoon and sleeps into school.
- Fix: the ring is set to the earlier of school and job, which is EA's own rule in the clock itself.

## alarmclockdayoff

- Cause: the clock takes its time from the job or the school, but rings on every day of the week.
- When: The clock wakes the Sim, and everybody in the room, at 6:00 on Sunday, on paid leave and on holidays. The player has to unset it each Friday and set it again.
- Fix: the ring asks EA's own tests whether the shift or school day it belongs to takes place: working days, days off, paid and sick leave, the holiday rule. If not, it is skipped, and the next one is set by EA's rule. A Sim without a job or school, a self-employed Sim and a university student keep the daily ring.

## Overlap

- `workpushretry` (#1443) asks again when the way to work was lost. It cannot help here, because the way to work is in the queue and waits. Both hooks sit on different methods.
- `gotoworkstale` (docs/574) and the household rabbit hole hooks swap `Career.RegularWorkDayGoToWorkHandle` and `Career.LeaveJobNow`, too; they stack in any order.
- `alarmclockrm` (#1193) repairs the removal of a clock, another method.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

- Naps, sofas, tents and coffins (the dream pod counts as a bed here): their sleep keeps the low rank of free will, so work ends it already.
- Firefighters and the university: they have ways to work of their own; the university has none.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`workwake-force` has one more part with the switch on (setup with `case` = `fairy`): a fairy of the played family, made for the test, sleeps in a
fairy house by free will, and her job asks her in. It needs Supernatural and room for a fairy house on the home lot.

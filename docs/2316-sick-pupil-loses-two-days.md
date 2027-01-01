# 2316. A sick pupil who turns back after the bell loses two school days

Switch `sickschoolday`, on by default. Code: `mods/ts3fixes/src/SickSchoolDay.cs`.

## What the player sees

A child or teen with germs (Seasons) sets off for school after the bell, and the trip is cancelled or fails. The game gives a sick day, and the
pupil stays home. On the next school day the pupil cannot go either: "school is not in session".

## Cause

A cancelled trip of a pupil with germs calls `TakePaidTimeOff(1)` (`RabbitHoleInteraction.Run`, `GetInCarpool.Cleanup`). That books one day to
come. The school bell takes one booked day each morning and makes that day free (`UpdateDaysOff`). Before the bell this is right. After the bell
today's turn is over, so the booked day is the next school day. The bus notice two hours before the bell is skipped for a free day as well.

## Fix

When the day is booked from the way to school, on a school day after the bell, today is marked as free and no day is booked. EA's own end of
school takes the mark back. If school is already over, nothing is booked. Before the bell, and for every other kind of day off, EA's code runs
unchanged. Only EA's own saved fields are written.

## Test

`sickschoolday-force`, Steam 1.67, NRaas mods and simler90's core loaded. Town pupils get germs, start EA's way to school at 10:30 or later,
and are cancelled two seconds after that.

| switch | days booked | today | next school day after the bell |
|---|---|---|---|
| off | 1 | free | free, may not go to school |
| on | 0 | free | a school day |

Not tested: a cancelled ride in the school bus after the bell, a trip that fails after the end of school, and the bus itself on the next day.

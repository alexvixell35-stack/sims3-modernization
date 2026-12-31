# 12648. A show, a sing-a-gram and a closing time that come a week late (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2353a). Sources `mods/ts3fixes/src/FireworkToday.cs`, `SingagramSoon.cs`, `BoothClosed.cs` and `WeekLate.cs` (shared), each with its `...Checks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `fireworktoday` | on | 121206-121209: shows a week late (off) / moved to tomorrow (on) / errors / notices held back |
| `singagramsoon` | on | 121210-121212: jobs a week late (off) / moved to tomorrow (on) / errors |
| `boothclosed` | on | 121214-121216: Sims kept after closing (off) / sent off (on) / errors |

## What happens

`AlarmManager.AddAlarmDay` sets an alarm for a day of the week and an hour. When that hour has just passed today, it takes the same day of next week. Three callers ask for "today" although the hour may be over.

- **Oasis Landing, "Schedule a DigiBlast Show"** (`CityHall.ScheduleFireworkShow`): the menu offers an hour only while it is more than an hour away, but the way to city hall and the 20 minutes there can go past it. The money is taken, the notice says that the show is taking place, and the show comes a week later. Until then no other can be booked.
- **Sing-a-gram** (`SingerCareer.SingerEventListener`): an event such as a robbery or a new baby brings a job at 18:00, tomorrow if 18:00 is over. That test uses whole hours, so an event between 18:01 and 18:59 still asks for today.
- **Kissing booth** (`KissingBooth.AttendToKissingBooth`): a Sim who arrives after closing time is to be sent off "at closing time", which is next week.

Run on the game's own clock and alarm code outside the game: a show booked for 20:00 and arranged at 20:20 comes after 167.7 hours. With the fix it is 23.7.

A show arranged less than an hour ahead is right as it is: the notice comes at once and the show on time.

## The fix

None of the three alarms can rightly be more than a day away. When one is, it is moved: the show and the job to tomorrow at the same hour, the closing time to one minute from now. For the show the notice, which would be false, is held back, and the game's own reminder is set for an hour before it tomorrow.

Not covered: the menu text for a second booking says "today" for a show that comes tomorrow, the game has no other text. Alarms that already wait for next week in an existing save are left alone. The other two faults of the kissing booth in docs/571 are not touched.

## Test

`fireworktoday-force`, `singagramsoon-force` and `boothclosed-force`. Each moves the clock and puts it back in the same step, runs the game's own code before and after the hour, and reads the time left on the alarm.

## Result (2026-12-31, run solo-2353a)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0.

| | Off | On |
|---|---|---|
| Show booked for 20:00, asked for at 20:20 | in 167.7 hours, notice at once | in 23.7 hours, notice an hour before |
| Sing-a-gram event half an hour after 18:00 | job 167.5 hours away | 23.5 hours away |
| Kissing booth reached half an hour after closing | sent off after 167.5 hours | after a minute |
| The same three in time | as before | as before |

The tests called the game's own booking steps at set hours. A whole show, song or booth visit was not played through.

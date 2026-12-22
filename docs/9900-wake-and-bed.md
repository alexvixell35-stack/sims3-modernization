# 9900. Bed time for the self-employed, the modern alarm clock, and the bed after the orders (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WakeAndBed.cs`, checks in `WakeAndBedChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How EA does it:

- `SkillBasedCareer.HoursUntilWakeupTime` is `float.MaxValue`. It is the only override. `AlarmClock` replaces that value with the hours to `Sim.DefaultWakeupTime` in two places; no other reader does. Shipped values: `kDefaultWakeupTime` 6, `kTypicalNumHoursToSleep` 8, `kNapAvailabilityHoursBeforeWakeupTime` 14 (chairs and beds), energy for bed time 50.
- `AlarmClockModern.ShouldVibrate` is false, and `AlarmWakeUpCallback` has the wake steps inside `if (ShouldVibrate)` (checked in IL). There are only two clocks.
- `GetOutOfBed.Run` pushes `BedMakeBed` as a continuation, which means next. Shipped `kChanceToMakeBed` is 0, so only Neat and Perfectionist Sims do it.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `selfemployedbedtime` | on | 86000 / 86001 / 86002 | a self-employed Sim has a bed time, counted from 06:00 as for a Sim without a job |
| `alarmmodernwake` | on | 86003 / 86004 / 86005 | the modern alarm clock wakes the Sims in its room, as the cheap one does |
| `makebedafter` | on | 86006 / 86007 / 86008 | a Neat Sim makes the bed after the orders that wait, not before them |

86009-86019 are spare.

## selfemployedbedtime

- Cause: a self-employed career answers "never" to the question when the Sim has to get up; only the alarm clock knows that this means the default hour, 06:00.
- When: Every painter, writer, gardener, musician, inventor, sculptor and so on, every day. They do not go to bed in the evening with the family but stay up until they are Sleepy, accept coffee late at night, take a nap right before the night, never sleep in, and the butler makes no breakfast for them. An NPC of this kind never thinks it is late and stays on as a visitor.
- Fix: where the career answers "never", the hours are counted to the same Sim's own `WakeupTime`, which is already right for these careers: EA's default hour, 06:00 in the shipped game. That is what EA gives a Sim without a job, and what the alarm clock does by itself. One place, so all readers follow: bed time (from 22:00, with Energy at 50 or below), late coffee and tea, naps, sleeping in, the butler's breakfast, late visitors and the late opening of venues. A teenager who is self-employed keeps the school's hour. The birthday that comes without a cake follows the same rule as for a Sim without a job (EA takes the earlier of two hours, before this fix always the later one).
- Out for the night (added 2026-12-22): in a venue that EA keeps open past midnight and that is open now (every bar, lounge and
  dance club, the performance venues), at a party, or in a group away from home, EA's "never" stays. `GoHome` adds 3000 at bed
  time (shipped `GoHomeWhenItsLate`), a bar pulls with 40-60: the first version would have sent every self-employed townie home
  from the bars at 22:00.

## alarmmodernwake

- Cause: the lines that wake the Sims stand inside the part that lets the clock shake, and the modern alarm clock does not shake.
- When: Every home with the modern clock, every morning. It rings and the Sim sleeps on. Sims with a job get up by their own clock, so it shows with everybody else.
- Fix: after EA's method, the same steps are done for the clocks that do not shake: the owner gets up when he sleeps in the clock's room, otherwise the others who sleep in that room are disturbed by the noise. A clock in another room still wakes nobody, as EA has it.

## makebedafter

- Cause: getting out of bed puts "make the bed" in front of everything in the queue, with the rank of a player order.
- When: Every Neat or Perfectionist Sim (the shipped chance for others is 0). Order one to use the toilet or go to work while asleep: the bed comes first, also with the bladder about to fail.
- Fix: when somebody gave an order, "make the bed" goes to the end of the queue as an action of the Sim's own. When the order leads away from the lot, or the bladder is about to fail, the bed stays unmade for now, and EA's autonomy or the maid makes it later. Without an order nothing changes.

## Overlap

- `alarmclockrm` (open PR) swaps the same alarm callback and cleans the list of clocks; both hooks chain, in any order.
- `bathpjpick` (open PR) asks for bed time after a wash: with `selfemployedbedtime` a self-employed Sim gets his pyjamas in the evening too.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace any of these methods. A player with that mod sees the same.

## Vampires (corrected 2026-12-22)

The default hour (6:00) puts a self-employed vampire to bed at 22:00, when his night has just begun. A grown vampire therefore keeps EA's answer here, unless `vampbedtime` (docs/10801) is in the build and on: that fix lets a vampire without fixed hours get up at sunset, and then this fix fits him too. The
switch is asked by name, so the two branches merge in any order.

## Looked at and left alone

- The alarm clock also rings on days off: EA's design.
- Sims with the "no hour" answer who go to school or have a second job: `GetNextWakeupCareer` takes the earlier real hour already.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

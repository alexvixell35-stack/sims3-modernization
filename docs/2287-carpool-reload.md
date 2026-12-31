# docs/2287: a school bus or carpool lost by a load (`carpoolreload`)

ts3fixes `CarpoolReload.cs`, switch `carpoolreload` / `kCarpoolReload`, on by default.

## What happens

Save while the school bus is on its way or waits at the lot, then load. The bus is still there while the game is paused. Within a few sim
minutes after the clock runs, the bus and its driver are gone, no other bus comes, and the child stays home.

- [verified, in game] Bus and driver were gone in every load of the runs below, also without ts3fixes, and once more without simler90's
  core and NRaas ErrorTrap. ts3native and the other installed mods were loaded in all runs.
- [verified, decompiled] The driver's `DoCarpoolPickupAndDropoff` deletes car and driver in its clean-up (`CarpoolData.NullCarAndDriver`).
- [inferred] Why that interaction ends after a load is not known.
- [verified, in game] A few sim minutes after the load, the ride's `CarpoolData` is no longer in `CarpoolManager.sScheduledCarpools`; an equal
  one is. [inferred] `Career.OnOwnerBecameSelectable` does that: it calls `ScheduleCarpool`, which drops the old carpool and plans a new one.
- [verified, decompiled] The new one has only its daily pickup alarm, and today's time has passed. For a household Sim with a carpool,
  `Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler` shows the notice instead of sending the Sim, so nothing else sends the child.

## The fix

When a world is up, rides under way are noted. Every five sim minutes, six times at most, the fix looks whether the car is gone. If so:

- there is time before the drop-off: the equal planned carpool sends another one with EA's own `PickupSims`;
- too late for that: the riders get EA's own go-to-school or go-to-work action (`Career.CreateWorkInteractionInstance`);
- EA's own pickup of the day is still to come, or another car is already on its way: nothing.

A ride the player cancelled is not sent again: the car had come, and no household Sim was in it or had "get in" queued. This is judged per car:
with two riders and one cancelled, both are asked again. With no ride under way at the load there is no alarm.

Not covered: one-shot rides (`CreateOneShotCarpool`: a visit after school, field trips, the prom limousine). They are not in
`sScheduledCarpools`.

## Test

Repro `carpoolreload-force` (`Baseline-BP-Spring`, Steam 1.67): EA's own bus, two saves, each loaded with the switch off and then on.

| Save made while | Switch | About 10:30 on that day |
|---|---|---|
| the bus is on its way | off | child at home, `verdict: BROKEN` |
| the bus is on its way | on | child at school, `verdict: FIXED` |
| the bus waits at the lot | off | child at home, `verdict: BROKEN` |
| the bus waits at the lot | on | child at school, `verdict: FIXED` |

Not run: the "too late" branch, a cancelled ride, a job carpool, the ride home, EA 1.69.

`reflect_call Ts3Fixes.Fixes.CarpoolReloadState` gives the last decision.

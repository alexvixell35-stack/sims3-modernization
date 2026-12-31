# docs/2290: waits that start again at every load (`loadwaits`)

ts3fixes `LoadWaits.cs`, switch `loadwaits` / `kLoadWaits`, on by default.

## What happens

Two alarms are `AlarmType.NeverPersisted` and are started with their full time when a world is up. They run out only after a whole sim day in
one session. [verified, decompiled; tuning from the shipped `GameplayData.package`]

| Wait | Where | Time |
|---|---|---|
| the daily chance of an evil gnome in the mail (a household Sim with enemies) | `EvilMagicGnomeUtil.PostWorldInit` | 1 day |
| the next litter in the neighbourhood | `PetAdoption.StartNeighborLitterAddingAlarm` | `kNeighborLitterAddDays`, 1 to 1 day |

A player who always plays less than a sim day between two loads gets neither.

## The fix

One sim minute after a load both alarms get a new time. EA's callbacks stay as they are and nothing is saved.

- The gnome's day ends at 10:00, the hour chosen by us. The alarm then repeats every 24 hours, as before.
- The litter comes at a midnight. With other tuning than one day, each midnight has the same chance, and the tuned time is the average. A wait
  like that does not get longer when it is drawn again at the next load.

The time a litter stays (`kNeighborLitterRemoveDays`, 3 days) has the same fault. That is not part of this fix.

## Test

Repro `loadwaits-force` (`Baseline-BP-Spring`, Steam 1.67). The litter in the save is ended with EA's own callback, then save, load with the
switch off, load with the switch on. The clock stands at noon.

| Switch | Gnome | Litter | Verdict |
|---|---|---|---|
| off | in 23.9 h | in 23.9 h | `verdict: BROKEN` |
| on | in 22.1 h, at 10:00 | in 12.1 h, at midnight | `verdict: FIXED` |

The gnome and the litter themselves were not waited for. `reflect_call Ts3Fixes.Fixes.LoadWaitsState` gives both times.

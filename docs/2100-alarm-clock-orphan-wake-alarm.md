# 2100: Alarm clock wake alarm removed through the wrong manager (`alarmclockrm`, `alarmclockrmhh`)

2026-12-19. Static (decompiled code), built, not yet run in game. Switches `alarmclockrm` (tuning `kAlarmClockRm`) and
`alarmclockrmhh` (`kAlarmClockRmHousehold`), both default off, counters 10044-10047, check
`Ts3Fixes.Fixes.AlarmClockRmCheck`, repro `alarm-clock-rm`. Source: `mods/ts3fixes/src/AlarmClockRm.cs`.

## Bug [verified, decompiled]

- `AlarmClock.SetAlarmClock.Run` adds the Sim's wake-up alarm with `sim.AddAlarm(..., AlarmType.AlwaysPersisted)` when
  `Sim.WakeupAlarm` is `kInvalidHandle`; `AlarmWakeUp.AlarmWakeUpCallback` rings every clock of the Sim and re-arms the
  same way while the Sim still has a clock. `GameObject.AddAlarm` puts a Sim's alarm on `AlarmManager.Global`.
- When the Sim's last clock goes, `AlarmClock.RemoveSim` (Unset Alarm, the Sim's own `Dispose`, a Sim that moved away)
  and `AlarmClock.Dispose` (clock sold or deleted) call the clock's own `RemoveAlarm(sim.WakeupAlarm)`.
  `GameObject.RemoveAlarm` on an object that is not a Sim removes from `mLotCurrent.AlarmManager`; every lot has its own
  manager (`Lot(ulong)` makes one), so the handle is not found and nothing is removed. EA then sets `Sim.WakeupAlarm` to
  `kInvalidHandle`.
- Unset (or sell the clock) and Set again before the old wake time: Set sees no alarm and adds a second chain while the
  first is still pending. At the wake time both callbacks ring the clocks (sound, vibrate, the sleeping Sim's exit reason)
  and both re-arm, so the clock rings twice every morning from then on; each such cycle adds another chain. The chains are
  saved with the game. They only end when the Sim has no clock left at a firing.

## Fix

Body swaps of `AlarmClock.RemoveSim` and `AlarmClock.Dispose`: the Sim's handle is noted before EA's body; when EA's body
dropped the Sim's last clock (`Sim.WakeupAlarm` now `kInvalidHandle`) and the noted alarm is still pending on
`AlarmManager.Global` (time left > 0, so never the alarm whose callback is running, e.g. RemoveSim from inside
`AlarmWakeUpCallback`), it is removed from Global, where `sim.AddAlarm` put it. A Sim that keeps another clock is left
alone. The wake alarm is saved Sim data, so household, selected and unknown-scope Sims (`IsPlayerSim`) need
`alarmclockrmhh`; with only `alarmclockrm` on they are left to EA (counted). Chains already doubled in a save are not
touched (no save/load work); they end the next time all the Sim's clocks are unset before a firing.

Counters: 10044 orphan wake alarms removed (NPC), 10045 removed (household), 10046 household Sim left to EA, 10047 errors.

## Check and repro

`AlarmClockRmCheck run`: the remove decision for an NPC and a household Sim with controls (a clock left, alarm not
pending: left alone), plus a live count of Sims with a wake alarm. Off: `verdict: BROKEN`; on: `verdict: FIXED`.
In game: household Sim with an alarm clock on the home lot; Set Alarm, Unset, Set Alarm again; sleep to the wake time.
Off: two "Alarm Clock: Wake Up Time" alarms for the Sim on AlarmManager.Global and two rings; on (both switches): one, and
10045 rises at the Unset.

## Mod overlap

None found: no NRaas, simler90 or zoezoe source touches `AlarmClock.RemoveSim`, `Dispose` or `AlarmWakeUp`
(docs/data/nraas-source-map.csv, docs/data/mod-method-diff.csv).

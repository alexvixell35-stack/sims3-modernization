# 6701. Season and moon options, moon tooltip (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MoonOptions.cs`, checks in `MoonOptionsChecks.cs`.
A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are
[verified, decompiled]; claims about the native moon clock are [verified, disassembly of the exe, hunt 1222].

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `optionsweatherkeep` | `kOptionsWeatherKeep` | on | 56020 / 56021 / 56022 |
| `moonlockapply` | `kMoonLockApply` | on | 56023 / 56024 / 56025 |
| `moontooltip` | `kMoonTooltip` | on | 56026 / 56027 / 56028 |

56029-56039 are spare.

## optionsweatherkeep

`OptionsDialog.OnOkay` runs `ApplySeasonChanges` on every OK. With Seasons installed it calls `ResetWeatherQueue` when a flag is set,
which clears the weather and the forecast and draws a new week. The flag is set by:

| Test | What it means | Re-roll now? |
|---|---|---|
| season on/off, season length | the calendar changed | yes |
| hail, rain, snow, fog on/off | the possible weather changed | yes |
| temperature unit | display only | no |
| moon cycle on/off, length, fixed phase | nothing to do with weather | no |
| tonight's phase differs from the fixed-phase dropdown | true on most days with the normal cycle, changed or not | no |

So changing only the music volume could change tomorrow's weather. Before EA's body runs, the old and new season data are compared on
the 12 season and weather fields. When none differs, that one `ResetWeatherQueue` call is skipped. Everything else in EA's body runs as
before, so every setting is still stored and applied.

## moonlockapply

Choosing "fixed phase" first writes `LunarCycle`, which clears the native lock. The phase, which sets the lock again, is written only
when the dropdown differs from its stored value or from tonight's phase. A player who picks the phase that shows tonight gets neither,
and the moon moves on the next morning. It works after the next world load, because `CreateLunarCycle` forces the phase.

Fix: when this OK switched the fixed phase on, the chosen phase is set after EA's body. Setting it twice does no harm, so the counter
counts every such switch, also the ones EA would have got right. A choice already in force is not touched.

## moontooltip

`HudModel.OnLunarUpdate` runs every morning. `SimDisplay.OnLunarCycleUpdate` rebuilds the tooltip only when the phase changed. The
native table for a 10-day cycle is 4, 1, 2, 2, 3, 0, 5, 6, 6, 7: both quarter moons last two days, so on the second day the number of
days to the next full moon is one too high. The text is now rebuilt with EA's own strings when it is wrong. The icon's change animation
still plays only for a real phase change.

## Checked, not changed

- The cycle length is applied only while the cycle is on. That is right.
- `MoonDial` reads the phase live.
- A new moon setting shows the next morning, because the native clock moves the phase at sunrise + 2 h. EA design.

## Repros

`<switch>-force`, agent steps `<switch>_force` in `ForceMoonOptionsHandlers.cs`. They call EA's methods on an Options dialog object
without its window, and `undo` puts the options back.

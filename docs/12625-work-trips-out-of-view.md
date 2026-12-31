# 12625. Trips to work out of view count with their time (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WorkTripTime.cs`, check in `WorkTripTimeChecks.cs`. No tuning file changes, no game method hooked.
This is a bug of this project, not of the game. Mutation run: skipped.

| Switch | Default | Counters (stored as no time / stored with a time / errors) |
|---|---|---|
| `worktriptime` | on | 121060-121062 |

## What happens

The game remembers how long a Sim's last five trips to work took (`Career.mHoursToReachWork`, saved) and sends the Sim off that long before the shift (`Occupation.CreateGoToWorkHandle`: start minus `AverageTimeToReachWork`, one hour when nothing is stored).

A townie out of view is put at the door of the workplace (`RabbitHoleDirect.cs`, and the older `rabbithole` shortcut). `WorkInRabbitHole.RouteNearEntranceAndIntoBuilding` measures the trip around that, so about 0 hours are stored. After five such shifts the townie is sent off when the shift begins. As long as nobody looks he is there at once. When the player looks, or plays that household from then on, the trip is real and he comes late by all of it.

## The fix

`Career.UpdateHistoryOfTimeTakeToReachWork` keeps only the first time of a shift. The shortcut calls it before it places the Sim, with the time that fits the distance (`UfPreCore.TravelMinutes`, the estimate the other shortcuts use), at most 1.5 hours; the game lets a Sim start up to 2 hours early. The game's own call afterwards changes nothing.

Times already in a save are replaced one per shift, so a save heals within five shifts. School is not affected, nothing is stored there.

`worktripmeasure` (another branch) uses the larger of the stored mean and its own measurement and works with this.

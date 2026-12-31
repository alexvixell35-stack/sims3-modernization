# 12625. Trips to work out of view count with their time (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2329b). Source `mods/ts3fixes/src/WorkTripTime.cs`, check in `WorkTripTimeChecks.cs`. No tuning file changes, no game method hooked.
This is a bug of this project, not of the game. Mutation run: skipped.

| Switch | Default | Counters (stored too short / stored with a time that fits / errors) |
|---|---|---|
| `worktriptime` | on | 121060-121062 |

## What happens

The game remembers how long a Sim's last five trips to work took (`Career.mHoursToReachWork`, saved) and sends the Sim off that long before the shift (`Occupation.CreateGoToWorkHandle`: start minus `AverageTimeToReachWork`, one hour when nothing is stored).

A townie out of view is put at the door of the workplace (`RabbitHoleDirect.cs`, and the older `rabbithole` shortcut). `WorkInRabbitHole.RouteNearEntranceAndIntoBuilding` measures the trip around that, so only the change of clothes and the way through the door are stored, about 5 minutes. After five such shifts the townie is sent off a few minutes before the shift begins. As long as nobody looks he is there at once. When the player looks, or plays that household from then on, the trip is real and he comes late by most of it.

## The fix

`Career.UpdateHistoryOfTimeTakeToReachWork` keeps only the first time of a shift. The shortcut calls it before it places the Sim, with the time that fits the distance (`UfPreCore.TravelMinutes`, the estimate the other shortcuts use), at most 1.5 hours; the game lets a Sim start up to 2 hours early. The game's own call afterwards changes nothing.

Times already in a save are replaced one per shift, so a save heals within five shifts. School is not affected, nothing is stored there.

`worktripmeasure` (another branch) uses the larger of the stored mean and its own measurement and works with this.

## Result (2026-12-31, run solo-2329b)

Sunset Valley, simler90's core in the game, two real work mornings, switch off then on in one load, errors 0. The game times are sim-minutes.

| | Off | On |
|---|---|---|
| Trips to work our shortcut took | 12 | 7 |
| Stored for them, mean | 5 min | 43 min |
| Time that fits their distance, mean | 33 min | 43 min |
| Stored with less than half of it | 10 | 0 |
| Real trips the same morning | 2 | 12 |
| Stored for those, mean | 41 min | 34 min |

The real trips are the control: what the shortcut stores with the switch on is in their range. They are few with the switch off.

A first run (solo-2329a) counted trips stored with under 3 minutes and found none; the wording "no time" was wrong and is corrected above. That a townie then comes late when seen was not played through: it follows from the start time the game computes from these numbers.

# 12710. Seasons on a trip, and a fixed full moon whose night does not stop (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b and multi-01c). Source `mods/ts3fixes/src/SeasonsGo.cs` (checks: `SeasonsGoChecks.cs`); the hook of `moonoption` is in `MoonOptions.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `seasonoptions` | on | 123300-123303: towns opened for the first time without the options of home (off) / with them (on) / errors / settings carried |
| `seasonreturn` | on | 123310-123312: season jumps (off) / seasons kept (on) / errors |
| `moonoption` | on | 123320-123322: nights of a fixed full moon that went on (off) / ended (on) / errors |

## seasonoptions

While a town is loaded, the season page of the options writes only to that town's seasons: on or off, length, kinds of weather. University and the future have seasons of their own. They are made when the town is opened for the first time, on a trip or from Edit Town, from the options of the computer, which the player did not change. Winter, switched off at home, is on there. Only a move to another town carries the settings (`GameStates.SetupPostMoveData`).

Now the settings are noted when home is left on a trip or for another town in Edit Town, and put in with the game's own setters right after the new seasons are made. What counts:

- Only the first time. A town whose seasons come out of a save keeps what it has, so a change made there stays there and does not come home.
- Edit Town counts as the first time: it opens university and the future before anyone was there, makes their seasons and saves them. From one such town to the next the settings are still those of home. What is changed at home after that does not reach the town on the later first trip.
- After "Reset Time Continuum" at the time portal the future is a new town (`GameStates.SetupLoadFileName` loads the world file and not the save). It starts with the settings of home again, and what was changed there before is gone.
- No season is begun by hand, unlike after a move. The other town begins with the season it would have begun with. When that one was switched off at home, it ends after about a day, as when the player switches it off.
- Vacation worlds have no seasons and are not touched, but the note is kept while such a world is open. It is thrown away on the way home, and before a game is loaded from the main menu.
- The note is not in the save. If the game is saved and loaded while the family is away, or while another town is open in Edit Town, and a town is then opened for the first time from there, it starts with the settings of the town just left. Those are home's, unless they were changed there or that town was visited before this fix. When the town left is a vacation world, which has no seasons, it starts with the options of the computer.
- A university or future town already visited, or opened in Edit Town, before this fix keeps the settings it got then. They can be changed there by hand.

## seasonreturn

When the family comes back to a saved university town, the clock is moved on to the next Monday morning (`SimClockUtils.OnFinishedLoadingSaveGameEventHandler`). `SeasonsManager.AdjustSeasonTimeValues` moves the end of the season along, so it still has all its days. The start of the season and the time of the last update stay. The first update then takes the skipped days for time gone by: the leaves, which follow the part of the season that is over, jump on, and snow and frost change by days at once. The day within the season is wrong too, for as long as it runs.

Now both are moved by the same number of days, never past the present. This happens before the game's own code, which draws the weather of the next week anew and asks for the start of the season.

## moonoption

The moon page can hold the moon on one phase instead of the normal cycle. This switch is only for a moon held on full: set in the options on an earlier day, or there when the game was loaded with that option (`LunarCycleManager.CreateLunarCycle`). If the player then picks another fixed phase during the night, the moon in the sky changes at once. The night does not: zombies and the red light are begun by alarms after sunset and ended by the alarm at sunrise only (`LunarCycleManager.CreateSolarEvent`). Now the game's own sunrise event runs at once when the options page was applied, the moon is no longer full, and the alarm of the zombies is still there. No more zombies come, the townspeople the moon made zombies that night turn back, and the red light goes.

With the normal cycle nothing changes. A new cycle length, or a fixed phase that is only now switched on, shows the next morning, because the native clock takes it over after sunrise (docs/6701). That is the game's design: the moon stays full that night, so its night goes on too, and no counter moves.

That event does nothing for werewolves and for the Lunacy moodlet. A werewolf whom the full moon has already changed is set free by a sunrise alarm of their own (`OccultWerewolf.OnSunriseCallback`) and stays changed until then. One who has not changed yet stays as they are: the game asks for the moon again before it changes them. Lunacy given at moonrise stays until it runs out.

The other way round is left as it is: choosing the full moon after sunset begins no events before the next evening.

The same page is hooked by `optionsweatherkeep` and `moonlockapply` (docs/6701). Their code runs first and is unchanged.

## Test

`seasonoptions-force`, `seasonreturn-force`, `moonoption-force`, each in one step. For the first two the town's own seasons are put aside and stand-ins are made, closed and opened by the game's own code. "On a trip" and "another town open in Edit Town" are set for that moment; no town is really left. The way over the main menu into another game is played the same way: the trip and Edit Town data are emptied and the game's own call before a world is loaded is made. That `SeasonsManager.Shutdown` still finds the seasons of home and the trip flag when the town has been left is read from the code and the game's own start and stop lists, not seen: the first real trip has to show it (counter 123301 goes up on the first visit). The same holds for the first time Edit Town opens the other town. Snow and leaves are not looked at, only the numbers they follow. The moon test holds the moon on full by `World.ForceLunarPhase`, as the game does when it loads with that option; the normal cycle is not tested. The color of the light in the full-moon night cannot be read.

## Result (2027-01-01, run multi-01b and multi-01c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `seasonoptions` | On the first visit winter and snow are on although home has them off. Changes in Edit Town reach neither home nor the next town | Home's settings on the first visit and in the next town. What was changed there stays on the next visit. Another game gets none of it |
| `seasonreturn` | Two days into a fall of seven, after 4 days away, 0.86 of the season is gone | 0.29, as before the trip. The days left are the same in both |
| `moonoption` | A fixed phase of the moon goes on with the next night | It stays. A moon that is not fixed goes on |

Forced: the game's own steps were called with a stand-in season. No real trip, and Edit Town is not opened, so that the options survive the loading screen is read from code only. The numbers behind snow and leaves are read, not the picture.

# 2080: small loops that ask the same thing over and over

2026-12-25, `mods/ts3fixes/src/SmallCuts.cs`. Four switches, all default on, also for the household.

## What was found

Sampling the Sims' thread for 4,649 s (Icopolis, ultra speed) shows a group of small jobs that run far more often than their answer changes. None makes a long step by itself; together they are about 90 ms of each second.

| Switch | EA code | ms a second | What it does now |
|---|---|---|---|
| `smallcuts` | `Motive.UpdateMotiveBuffs` | 15 | At each update of a need, every moodlet of that need was taken away or given again. The range of the need in which the same rules hold is remembered; inside it one update in four runs the rules. |
| `smallcuts` | `InteractionDefinitionUtilities.ScubaLotTests`, `SpecialCaseTests` | 24 | Every autonomous test of every interaction asked its object whether it lies on a sea floor, on a pedestal or on a roof, or hangs on a plant. The answer holds for one real second. What depends on the Sim or the interaction is still asked each time. A menu the player opens asks everything. |
| `smallcuts` | `Lot.RemoveRoomLookAt` | 4 | The object is looked for from the end of the room's list, by reference. |
| `smallcuts` | `SeasonsManager.TreeManager.DropLeaves` | 4 | All lots were asked on every pass whether their hours are over: every 16th pass. |
| `smallcuts` | `SimDisplay.OnSimMinuteChanged` | 4 | The "time left" texts of moodlets are written at most twice a real second. |
| `smallcuts` | `MapTagManager.Update` | 2.5 | The map tags of household Sims age twice a real second; the time that passed is added up. |
| `smallcuts` | `OutfitUtils.SetOutfit`, `AddPartAndPreset`, `AdjustPresetForHairColor`, `UIUtils.GetCustomContentType` | rare, 30 to 350 ms at once | A mod's one-time job that builds outfits, a clothes search inside a Sim's action, and EA's task that dresses a Sim for the next age pause for a frame after 5 ms of work. |
| `modalarmpace` | `AlarmManager.AddAlarmRepeating` | 19 | Mods run work "each sim minute" from an alarm, which is ten times a second at ultra speed. Such an alarm of a mod (every two sim minutes or more often) gets at most a thousandth of the time, and always one call a real second. The game's own alarms are not touched. |
| `posturefirst` | `Posture.FindTransitionInteraction` | 15 | A Sim that looks for a way into a posture (sit at this table) tested and scored every object on the lot, and then multiplied the score by a check that is 0 for all but the wanted object. The check is asked first. |
| `clerkrest` | `ShoppingRegister.TendRegister`, `BaristaBar.TendBar` | 11.5 | A clerk or barista whom nobody can see stays where they stand; the loop goes on when the camera or the household comes near. |

## What changes for the player

- A moodlet of a need can come or go up to three updates later. A need that crosses the border of a rule is always looked at right away.
- An object that is put on a pedestal or on a roof is treated as such one second later by Sims who choose for themselves.
- Mods' each-minute work comes in larger steps at the fast speeds. A mod that counts its calls instead of asking the clock counts fewer.

## Test

In game on 2026-12-25, Icopolis at ultra speed, full households: the group, together with five other switches (docs/2080 is the
larger part), on and off in turn, six blocks. Steps of the Sims' thread of 50 ms and more a minute:

| | block 1 | block 2 | block 3 |
|---|---|---|---|
| on | 21.9 | 25.1 | 18.4 |
| off | 36.1 | 34.9 | 72.2 |

The number of Sims who idle, their mood and the lots they are on were the same in both.

In game on 2026-12-26, Bridgeport at normal, fast and ultra speed, 28 minutes, all on: 1,025,398 rule passes for moodlets left out and
354,647 run, 958,653 object tests answered, 70,788 objects left out by `posturefirst` and 19,558 tested, 27,450 alarms of mods left out
and 128,660 run. Two age-ups paused 57 times; three of their steps were still over 50 ms. No crash.

The log line `smallcuts:` (once every two minutes) has the counters. `/api/v1/patches/toggle` switches each part in a running game.

# 12229. What a load takes away (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LostOnLoad.cs`, checks in `LostOnLoadChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

No number here is ours. EA's own alarms, callbacks and tuning are used; the hour of a wedding lies in EA's range (9 to 20 in the shipped tuning).

Open points, all from reading the code and none of them tried in the game:

- Finding the saved spawner alarm again after a load: it is looked up by its owner and by the name of its callback method. That both are still there after a real load is not shown yet. If they are not, the old alarm stays beside the new one and the wait starts anew. `spawner-saveload` tests this.
- Loading such a save without the mod: it should load like any other, but nobody has done it. `spawner-saveload` only loads it once with the switch off, with the mod still installed.
- The first day of use can see a second wedding at a resort, because the save doesn't say whether EA already held one that day.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `storebuffload` | on | 114500 / 114501 / 114502 | moodlets from the Store and the SpellBook curse work again after a load, and more than one Sim can be cursed at a time |
| `resortweddingload` | on | 114503 / 114504 / 114505 | the wedding of the day at a resort still takes place after a load, as long as its hour has not come |
| `spawnerwaitload` | on | 114506 / 114507 / 114508 | the places where gems, insects, seeds and other collectables appear go on with their wait after a load |

114509-114549 are spare.

## storebuffload

- Cause: what these moodlets do hangs on an alarm that is not saved and that only the moment of getting the moodlet starts: Adrenaline, Frisky, Comedy and Drama (movie screen), Own Biggest Fan (wishing well), Sports Star Workout and Inner Peace (sauna), Loose and Limber (massage table), Curiously Compulsive (cauldron) and the curse (spell book). The curse also keeps its alarm and its Sim in the one definition that all Sims share, so a second cursed Sim gets the moodlet without the effect.
- When: A Sim has such a moodlet when the game is saved. After the load the moodlet and its time are there, but it does nothing any more: the Sim with the sauna moodlet gets tired again.
- Fix: after each load EA's own setup is called for every such moodlet whose alarm is gone. For the wishing well only its alarm is made again, because EA's setup would show its message at each load. The curse gets one alarm per Sim, which calls EA's own callback for that Sim. These alarms are forgotten when another game is loaded, because alarm numbers start again from the saved count and an old one can be somebody else's alarm there. Nothing new is saved. As when the moodlet is new, the effect comes at once and then at EA's interval. Without the Store classes nothing is looked for and nothing is logged.

## resortweddingload

- Cause: the wedding is planned each morning at 7:00 for an hour between 9:00 and 20:00. That alarm is not saved and nothing plans it again at a load.
- When: The game is saved and loaded between 7:00 and the hour of the wedding: no wedding that day.
- Fix: after a load EA's daily planning runs again for a resort with an arch, but only while the hour of that day's wedding is still ahead. So that this can be known without a mark in the save, the hour comes from the day and the lot instead of from a die: each day another hour, spread evenly over EA's range, and the same before and after a load. A load after that hour plans nothing, so there is no second wedding. One exception: on the day the fix is first used, EA may already have held a wedding at an hour of its own, and that day can see a second one. A wedding that was being retried every half hour (arch in use) at the moment of the save is still lost. EA's daily chance is asked again at the load; the shipped tuning has it at 1.0, so the wedding is certain, but a tuning mod with a lower chance gets a new throw.

## spawnerwaitload

- Cause: the wait for the next object (mostly 10 to 20 hours in the shipped tuning) is not saved and starts anew at every load, and so does the time after which a full place clears its oldest object.
- When: A player who plays less than about 10 game hours between loads never sees a new object from such a place.
- Fix: the two alarms of a spawner (next object, clear the oldest) are made as saved ones, and at a load the time left is taken over; it is never longer than EA's longest wait. This is the way of `gnomehauntload` (docs/12223). The handle of these alarms is not saved, so the saved alarm is found by its owner and its callback, and then removed, so that no second one stays beside it (not shown in the game yet, see the open points). A wave after a load is not expected: the waits are as spread out as they were at the save, an overdue one starts anew, and on a trip to or from another world, where the clock jumps, every wait starts anew as in EA's game. The first load of an old save still starts the full wait, because nothing was saved. Without the mod such a save should load like any other, from the code: the saved alarm calls EA's own method, so each spawner has one more try at the old time and then goes on as EA made it; a place can hold one object too many until EA's clearing removes it.

## Overlap

- A failed wedding day that stops all later ones is already repaired by `resortweddingalarm` (docs/572, default on, in main), so nothing was added for it. Both work on the same alarm and don't disturb each other.
- `buffloadalarm` and `felicityloadalarm` (docs/6401, #1648) do the same as `storebuffload` for Soaked, Terrified and Flight of Felicity. No shared class.
- simler90's core mod replaces `TryHaveWedding` and `CanBeWedAtResort`, which are called unchanged. It replaces none of the methods swapped here.
- `CloudedReplay.cs` changes in one line: it called `UpdateSpawnAlarm` by reflection (`Invoke`), and that method is swapped here now, so it is called through `Bind`. It is the same call at the same place.

## Looked at and left alone

- Resort wear: the round that wears down resort objects comes 300 minutes after each load, so with less than 5 game hours between loads it never comes. That helps the player, so it stays.
- A reset of a Sim ("Reset Sim") removes the alarm of these moodlets as well. The next load gives it back; the reset itself is left alone.
- With a trip between save and load the spawners start anew, as before.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

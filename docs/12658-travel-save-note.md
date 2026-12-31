# 12658. A failed save on a trip that nobody hears about (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2366a). Source `mods/ts3fixes/src/TravelSaveNote.cs` with `TravelSaveNoteChecks.cs`, called from `CbSaveHook.SaveTravelHook` in `CloudedBorn.cs`. No tuning file changes, nothing new in a save.
A bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `travelsavenote` | on | 121380-121384: failed saves (off) / kept for a notice (on) / errors / notices shown / notices dropped |

## What happens

The game saves the world that is left in three places: at the start of a trip, at its end (both `GameStates.SwitchWorlds`) and on the way to or from another town in Edit Town (`EditOtherTownSwitchWorlds`). `LoadSaveManager.SaveTravel` answers 0 when that worked and an error code when not. All three put the answer in a local variable that nothing reads.

An ordinary save reads the same kind of answer and shows a message (`OptionsModel.SaveGame`). Code 12, the world file could not be written, is known from real saves (docs/67 section 31).

A travel save writes the game's working copy of that world, not the save folder. The next ordinary save copies it there (docs/15, docs/343). So after a failed one, what happened in that world since the last good save may be missing on return. What exactly is missing was not traced.

## The fix

- A failed travel save is kept with the name of the town and written to the log with its code.
- One minute into the next world the player gets a notice: the name of the town, the game's own text for a failed save with the error code in the player's language, and two English sentences. They say what may be missing, and that the saved game on disk is unchanged until the player saves again.
- The trip goes on as before. At that point the family is already packed, so it cannot be stopped safely. There is no second try: a world that fails with code 12 can fail every time (docs/67).

In Edit Town no time passes, so a notice from the way there comes after the way back. If the game is closed before the notice, only the log line is left.

The notice belongs to one saved game. It is dropped when another game, a save from the menu or a new game is loaded, so another family never sees it. Two things tell this:
- Every trip and every step of Edit Town calls `SaveTravel` first. A world that loads without that call was not reached by a trip.
- The id of the game (`LoadSaveManager.GetCurrentGameGuid`) must be the one the save failed in. The id stays the same over a trip: the engine makes a new one in one place only (`0xAAF450`, `ResetSaveLocation`), which the scripts call only when the main menu opens. A save from a trip to France holds the same id in the file of the home town and in that of France.

If the trip itself breaks off to the main menu after the failed save, and the same game is then loaded, the notice still comes.

The hook has one call more at its end. Its released body is kept unused as `SaveTravelHook_v037`, for saves made while it ran (docs/1021). NRaas Traveler calls the same `SaveTravel`, so its trips are covered too.

## Test

`travelsavenote-force`. A stand-in save manager answers the game's own `SaveTravel`, so nothing is written. The step of the next world is called directly, and the notice is looked up in the game's list and removed. Four cases:

1. The save works: no notice.
2. The save fails with code 12: a notice with the town and the code.
3. The save fails in another game, then a world of this one loads: no notice.
4. The save fails on the way to Edit Town, then a save is loaded from the menu: no notice.

A real trip was run separately, see below.

## Result (2026-12-31, run solo-2366a)

Forced test in game, Sunset Valley, simler90's core installed, switch off and on in one game. A stand-in answers the game's own travel save with error 12, so nothing is written.

| Case | Off | On |
|---|---|---|
| The save works | No notice | No notice |
| The save fails, then the next world loads | No notice | One notice with town and code |
| The save fails, then another game is loaded | No notice | Dropped, no notice |
| The save fails, then a save is loaded | No notice | Dropped, no notice |

No errors.

Real trip there and back (run tl-trip4, Sunset Valley to France, switch on): both travel saves passed through the fix. The first one was reported to the fix as failed with error 12, although it had worked. The notice came up once after arriving, naming Sunset Valley and the error, and nothing came after the way home. No errors. Three earlier trips showed nothing because the test counted wrongly: it took the fix's step after a load out and put it back, but the game kept the old one as well, so the mark was cleared before the test looked.

Not tested: a trip whose save really fails, because the error in the test was made up.

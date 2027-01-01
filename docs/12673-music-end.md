# 12673. Music that does not end, and four more slips of small objects (2026-12-31)

Status: proven in game 2027-01-01 (forced run solo-2386b and solo-2386e). Source `mods/ts3fixes/src/MusicEnd.cs` (checks: `MusicEndChecks.cs`). No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `mp3end` | on | 121770-121772: wrong ends (off) / put right (on) / errors |
| `mp3guest` | on | 121780-121782: foreign Sims allowed, or no end time (off) / refused, or end time set (on) / errors. Every look of autonomy counts |
| `potionwalk` | on | 121790-121792: potions used from afar (off) / walks given up (on) / errors |
| `torchsound` | on | 121800-121802: silent torches after a load (off) / sound started again (on) / errors |
| `spiritload` | on | 121810-121812: Sims with missing tags (off) / tags made again (on) / errors |

## What happens

- **The portable MP3 player** (`PortableMp3Player`). When a Sim puts it on by himself, an alarm ends it after `kListenDuration`. `EndAutonomyPlay` only clears `mCurrentlyPlaying`. The current song plays out, `SongComplete` orders no next one, and the ear notes and the moodlet, which has no time limit, stay. The menu then refuses a new start because of that moodlet, until a talk, a call, sleep or a swim calls `StopMusic`. With Random on the music does not stop at all: `SongComplete` also asks for Random, so the next song comes, and `StartMusic` sets the flag again.
  - The alarm's number is not kept, so a stop does not take the alarm away. It also cuts music the player chooses later.
  - Random pressed in the minute between two songs takes away the alarm for the next song. Its own "is it playing" test does not help: `Sound.IsPlaying` only says that there is a number, also after the song is over. The music stays off although the menu says that it plays.
  - Stop, Skip, a talk, a call, sleep or a swim in that minute wait for the "song is over" call that came already (up to 3000 sleeps). A new start in that time does nothing, because the old song is still held.
  - After a load `Sound.PersistPostLoad` starts the saved song again without its "song is over" call, so the music ends after that song while the menu says that it plays.
- **The same player lying in the house.** `ListenToMusic` puts it into the listener's inventory. Nobody asks whose it is, and autonomy may choose it for greeted guests, while the plain Pick Up is shut for autonomy. Picked up this way by autonomy, it also gets no end time.
- **Potions of the chemistry lab.** `ThrowPotion`, `MixPotionIntoDrink` and `DrinkMysteriousDrink` ignore the answer of the walk. `Inventory.TryToAdd` does not ask for the distance, so the potion jumps to the Sim. `DrinkPotion` in the same class stops.
- **Torches** (`LightWallTorch`, `LightFloorTorch`, `LightCeilingTorch`). The number of the sound that plays is saved. After a load it is not 0, so `StartTorchLoop` does nothing until the torch is switched off and on.
- **Spirit Positioning Device.** That the device is on is saved, the Sim's `MapTagManager` is not. On a load `Sim.PostWorldLoadInit` makes a new one (`OnBecameSelectable`, `SetupSelectableSimManagers`), and its `Reset` knows nothing of this device. Only switching it on makes the tags.

## The fix

- `mp3end`: when the time is over the game's own `StopMusic` runs, in a task of its own because it waits for the song to stop. Before music is started, old end alarms of that player are removed. Random between two songs starts the next song at once. This covers the time that never ended with Random on. When `SongComplete` has ordered the next song, the number of the finished one is cleared, so Stop, Skip and the others do not wait, and a finished song that is still held is let go before a new start. A game minute after a load, every player that was playing goes on with the next song, which has its call again. A player that is off but still holds a song (saved before this fix) is stopped. Stop, Skip or a talk within that minute lets go of the restarted song first, because its call never comes.
- `mp3guest`: autonomy may choose a player in the world only for a Sim who lives on that lot. An order is never refused. After a pick-up by autonomy the game's own `StartAutonomyPlay` is called.
- `potionwalk`: no walk, no potion. Same as `DrinkPotion`. A Sim who is not played now also keeps the glass in the hand until it is empty: `Inventory.TryToAdd` destroys it at once, so a guest who took the prank drink drank from nothing. This part has no game check.
- `torchsound`: once after a load the saved number is set to 0 and `StartTorchLoop` runs again, only for torches that are lit. The old number is not stopped: the game gives its sound numbers out anew after a start, so it may belong to another sound by now. In a new world the game starts its torch sounds after this step and finds nothing left to do.
- `spiritload`: for a family Sim with a device that is on, the missing tags are made when the game makes his map tag list (`SetupSelectableSimManagers`: on every load, and when he becomes playable again), and after `Sim.ResetMapTagManager` (a move, a change of real estate).

## Not covered

- After a load the song that was playing is not played to its end; the next one starts after a game minute. Own (custom) music is left alone, the game repeats it by itself.
- Map tags are also rebuilt by `MapTagManager.Reset` directly (leaving Edit Town, daycare, a fire job, a new home lot). The spirit tags come back with the next of the moments above.
- The apology to an imaginary friend's doll (`ImaginaryDoll`) ignores its walk too. It is not a potion and not touched.
- An MP3 player on a community lot is no longer picked up by anyone by himself.

## Test

`mp3end-force`, `mp3guest-force`, `potionwalk-force`, `torchsound-force` and `spiritload-force`. No real save and load is made for the last two: what a load leaves behind is set up by hand. For the torches our step after a load is called; for the spirits the Sim's map tag list is taken away and the game's own `SetupSelectableSimManagers` makes it anew, as a load does. That the sound of a torch is heard is not measured, only that the game gave it a new number. In `mp3end-force` the "song is over" call is made by hand with the song's number, and the minute after a load is not waited for. That the game itself makes the call with that same number is read from the code, not measured.

## Result (2027-01-01, runs solo-2386b and solo-2386e)

Sunset Valley, simler90's core installed. No errors counted. Between the two runs only the check changed.

| Switch | Case | Off | On |
|---|---|---|---|
| `mp3end` | His listening time is over | Song held, moodlet stays, can't be started again | Song and moodlet gone, can be started again |
| `mp3end` | An old end time, then music the player chose | The old end time stays | It is taken away |
| `mp3end` | Random pressed between two songs | The music stops for good | It goes on |
| `mp3end` | Stop pressed between two songs, then a new song | It doesn't start | It starts |
| `mp3end` | A restarted song after a load: next song, and Stop right away | Neither works | Both work |
| `mp3guest` | A guest wants to take the player by herself | Offered | Not offered. On your order she still may |
| `potionwalk` | Three potions that can't be reached | All used from afar | All three still there |
| `torchsound` | Lit wall, floor and ceiling torch after a load | Silent | A new sound each. A torch that is off stays silent |
| `spiritload` | Map tags of the spirits after a load and after a move | Gone | There |

Forced. No real save and load was made: the check sets up what a load leaves behind. Nobody listened to the sounds. That a guest keeps the prank drink in the hand has no game check. Not seen in a natural run.

# 12676. What a load loses: songs, a running washer, coloured bubbles (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2387b and solo-2387f). Source `mods/ts3fixes/src/LoadSounds.cs` (checks: `LoadSoundsChecks.cs`). No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `songend` | on | 121910-121912: songs without an end after a load (off) / with their end again (on) / errors |
| `jukeboxload` | on | 121920-121922: jukeboxes that fall silent (off) / put right (on) / errors |
| `gnomemusic` | on | 121930-121932: gnomes whose music never stops (off) / stopped (on) / errors |
| `washersound` | on | 121940-121942: silent running machines (off) / heard again (on) / errors |
| `bubblecolor` | on | 121950-121952: coloured columns with plain bubbles (off) / coloured again (on) / errors |

## What happens

On a load `Sound.PersistPostLoad` starts every saved `Sound` again, by its flags only. The call that the game makes when a sound is over is left out. The number of a sound is not cleared when it ends, so `Sound.IsPlaying` stays true for ever. Alarms of the kind `NeverPersisted` are gone.

- **Playing a composition** (`BandInstrument.Perform`), **a serenade** and **learning from sheet music** (`Learn`). `SongComplete` is the only thing that ends the first two by themselves, and it also counts the composition. After a load the song plays once and then the Sim goes on in silence until he is told to stop or a need breaks it off. A serenade holds both Sims. In the third the next practice piece never starts; the action still ends when the sheet is learned.
- **The jukebox.** `JukeboxSongComplete` sets the alarm for the next song. After a load the song plays out and nothing follows, while the jukebox stays on with its lights and counts as music. Turning it off or skipping can also wait for that call (`StopSong`, up to 3000 sleeps). When the game was saved in the minute between two songs, the number of the lost alarm is still there, and then even the call would order nothing.
- **The singing gnome** (`MagicGnomeElvis`). Its music is an endless sound that an alarm stops after an hour. The sound comes back after a load, the alarm does not.
- **The washing machine.** The number of its sound is a plain saved number. It is not 0 after a load, so the event that starts the sound does nothing until that wash is over. Same cause as the torches of docs/12673.
- **The bubble column.** `OnStartup` makes new bubbles and does not use the saved colour. `DoReset` in the same class does. The bubbles that come out of the save are replaced without being stopped.

## The fix

`songend`, `jukeboxload`, `gnomemusic` and `washersound` run once when the world has loaded, before anybody can press a button.

- `songend`: every Sim in the middle of one of the three actions gets his song started again with its call, which is made new from the action he is in. A Sim whose song is already over (`ExitReason.StageComplete`) is left alone: after a performance he waits up to two hours for the listeners who tip him, and a second song would be counted again. The song starts from its beginning, as it does without the fix. The volume is kept.
- `jukeboxload`: the same for every jukebox that is on. The same song goes on, then the next one follows. The number of a lost alarm is cleared first.
- `gnomemusic`: the stop is set again for the game's own hour (`kMusicPlaysFor`). How much of the hour was left is not saved, so the music can last up to an hour longer.
- `washersound`: only for a machine that is running. The sound is started again with a new number. The old number is not stopped: after a start of the game it may belong to another sound.
- `bubblecolor`: after `OnStartup` the game's own `SetColorLight` runs with the saved colour, and the bubbles out of the save are ended.

Why not one change in `Sound.PersistPostLoad`: the code of the save writes such a call and reads it back, but that it is really there after a load was not measured. With one change there it would also come to every owner of a sound, such as the message sound of a phone or the crowd at a podium.

## Together with docs/12673 (`mp3end`, `torchsound`)

The two do not touch the same objects. `mp3end` looks after the portable MP3 player: a minute after a load it goes on with the next song, while the jukebox here plays the same song to its end. `torchsound` looks after torches. Neither needs the other, and the order of their steps after a load does not matter.

`jukestay`, `jukesilent` (docs/12264) and `elvisgnomeguard` are not changed. `jukesilent` does not help here, because the jukebox counts as playing.

## Not covered

- The message sound of a phone (`PhoneCell`) and the crowd at a podium have the same fault when the game is saved in the seconds they sound: that one sound does not come again. Other raw sound numbers that are saved (TV, train set, tattoo chair, playground rides and others) were listed, not read.
- On a community lot the game itself turns the jukebox off and on when Sims leave and come. If that happens while the world loads, its song can be changed after a minute.
- That an action goes on after a load is taken from the game's code (`PlayInstrument.PersistPostLoad`), not seen in a run. That the game does not bring the plain sound of the washing machine back is inferred as well: it has its own step for saved `Sound` objects and none for plain numbers.

## Test

`songend-force`, `jukeboxload-force`, `gnomemusic-force`, `washersound-force` and `bubblecolor-force`. **None of them makes a real save and load.** For the first three a sound is stopped with its number left standing and the game's own `Sound.PersistPostLoad` starts it again, as a load does. Then our step after a load is called. The end of a song is brought on by stopping the sound: the game then makes the call if the sound has one. For the gnome the hour is a minute during that step. For the washing machine the hum is started as the game does it, then the sound is stopped and its number stays; the end of that wash is put off by a day, so that it does not end during the test. That a sound is heard is not measured, only that the game gave it a new number. The bubble column is started by its own `OnStartup` with bubbles that write down their colour, because the game's effects do not tell it; the column has the looks of a lamp and stays out of the world. Serenade and practice are not played in the test, only their call is looked up. That a song which is over is left alone is tested by setting that exit reason for one call of our step; no listeners take part.

## Result (2027-01-01, runs solo-2387b and solo-2387f)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case, after the steps of a load | Off | On |
|---|---|---|---|
| `songend` | A song that was being played on an instrument is over | Goes on playing, no composition counted | Ends, one composition counted |
| `jukeboxload` | The jukebox's song is over | No next song, the jukebox still says that it plays | The next song starts |
| `gnomemusic` | The music's time is over | Music still on | Music off |
| `washersound` | A wash is running | No hum | The hum is back |
| `bubblecolor` | Red bubbles were chosen | The colour is lost, the old bubbles stay | Red again, the old bubbles end |

A song that was already over is left alone, and bubbles without a chosen colour stay without one.

`washersound` needed several tries: the set-up of its test failed in the first run, and a later run showed that the name of the hum depends on the model of the machine. The fix was corrected for that before run solo-2387f.

Forced: the steps of a load were called, no save was loaded. Not seen in a natural run.

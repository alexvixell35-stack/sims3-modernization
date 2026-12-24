# 12264. Jukebox, stereo and DJ booth (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/JukeboxFix.cs`, checks in `JukeboxFixChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `jukestay` | on | 115553 / 115554 / 115555 | on a community lot the jukebox plays on while a Sim of the player's household is still there |
| `playlistcancel` | on | 115556 / 115557 / 115558 | Cancel in "Set Playlist" keeps the list and its place |
| `playlistfirst` | on | 115559 / 115560 / 115561 | a playlist starts with its first song |
| `jukecouples` | on | 115562 / 115563 / 115564 | couples stop dancing when the jukebox goes off |
| `jukesilent` | on | 115565 / 115566 / 115567 | a jukebox that plays nothing does not count as music |
| `djsilent` | on | 115568 / 115569 / 115570 | a DJ booth that was reset does not count as music |

115571-115582 are spare.

## jukestay

- Cause: `Jukebox.OnLotChanged` hears of every Sim who changes lots (`Sim.OnLotChangedEvent`), NPCs too, and turns off every jukebox on the community lot he left. It does not ask who is still there. The music comes back with the next Sim who arrives, as a random song; a playlist or a paid song is lost.
- What EA wants: the other half of the same method turns the jukebox on when somebody comes to an open venue, so the off half is most likely meant for a lot that has become empty. EA wrote no such test.
- Is there a rule elsewhere? No. The community stereo (`StereoCommunity`) goes by its hours, by jammers and by build mode, and never by who is there. The bar and venue code turns all music off at closing time. The other listeners of the lot event (DJ booth, consignment registers) do something else.
- **Our reading, not EA's rule:** the jukebox stays on while any Sim of the player's household is still on the lot. Pets of the household count. The one who is leaving does not. When the last of them goes, or none was there, EA's code runs as before, also with NPCs still on the lot.
- Fix: EA's own method runs without the old lot, so only its "turn on at the new lot" half is done. Closing time still turns the music off.

## playlistcancel

- Cause: `SetPlayListDialog.OnCancel` empties the result, `Show` returns it, and `SetPlaylist.Run` stores what comes back. The old list is gone, "Play Playlist" vanishes from the menu, and a playlist that was playing is switched off. Escape does the same. The Enter key ends the dialog with OK, but only the button's handler copies the list, so Enter stores an empty one too.
- Fix: any end other than OK gives back the list that was there, and a playlist that is playing goes on from its place. Enter takes the list as shown. OK with an emptied list still stores an empty one.

## playlistfirst

- Cause: `PlayPlaylist.Run` sets the place to 0, and `Play_PlayList` adds one before it plays. Song 1 comes last. A new list set while the playlist is playing has the same fault.
- Fix: the place is -1 at the start, so that EA's own step lands on the first song. Lists of one song were right.

## jukecouples

- Cause: `IsSimDancingWithJukebox` tests for the private class `Jukebox.DanceTogether`, which nothing creates; Sims get `Stereo.DanceTogetherA`. `DismissDancers` knows the right class, but only single dancers are put on its list. The dance itself does not check the music. A stereo ends its couples (`NotifyListeningSimsThatStereoIsOff`).
- Fix: when the jukebox goes off or is reset, the couples whose dance belongs to this jukebox are ended with the call EA uses for its single dancers. Orders of the player end too, as at the stereo and as for single dancers. Nothing else is cancelled: other orders on the list stay, and a couple that walks out of range while the music plays keeps dancing, as before.

## jukesilent

- Cause, four places:
  - "Change Song" turns the jukebox on before it asks. Cancel, or a song the household cannot pay, leaves it on without music.
  - `Jukebox.DoReset` turns it off and then starts the music broadcast again.
  - After the first song ever chosen by "Change Song" or custom music (and after each reset) the state is "no songs": nothing follows, and the jukebox stays on.
  - A reset during the 10 ticks after a song starts leaves `mSongQueued` set; then no song can start again and "Change Song" is hidden.
- What it does: Enjoying Music without music, "Dance Together" on offer, and sleepers in range who react to noise.
- Fix: the jukebox goes off again after a cancelled or unpaid song when it plays nothing and nothing is to come; the broadcast of a jukebox that is off is ended after the reset; after the chosen song random songs follow, which is EA's state for a jukebox that is turned on.

## djsilent

- Cause: `DJTurntable.DoReset` turns the booth off, ends its two broadcasts (music, watching the DJ) and starts both again. When a DJ stops, `StopMusic` ends both and starts neither.
- What it does: as at the jukebox, Sims in range get Enjoying Music, "Dance Together" is on offer, and sleepers are disturbed. Watching the DJ asks for music itself, so it does no harm.
- Fix: after the reset both broadcasts of a booth that is off are ended with EA's own method. `StartMusic` starts them when a DJ plays.

## The stereo classes

- `StereoCommunity`: no lot event, no playlist, its couples end, its reset ends the broadcast. Nothing to do.
- `WallMountedSpeaker`: its test for couples names the right class, and couples are on its list. No change here; two faults in how it gets its broadcast are under "Seen, not built".
- `Stereo`: the "wire house with speakers" upgrade starts the broadcast of a stereo that is off. `stereoupgrade` (docs/589 B11 §16) already cures that, so the second swap that `jukesilent` had for it was taken out.

## Seen, not built

- Wall speakers: `Stereo.SetBroadcaster` leaves out a speaker that is off or broken, but `Stereo.AddPeripheralStereoSpeaker` (a speaker comes to a lot whose stereo plays) asks only about the stereo, so a speaker that was turned off gets a broadcast without sound.
- Wall speakers: `WallMountedSpeaker.TurnOn` makes a new broadcast without ending one that runs. A move to another room calls it for a speaker that is already on. What the lost broadcast does was not followed.
- Escape in "Set Playlist" does not stop a song preview; the Cancel button does.

## Overlap

- simler90's core mod replaces none of the methods swapped here. tiny-ui-fix changes `ChangeSong.ShowChangeSongDialog` (its size only); our swap calls the body that is installed.
- docs/2041 changes the moodlet that the jukebox gives (`AddEnjoyingMusicCallback`), another method.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `jukesilent-force` covers the reset; the "Change Song" cancel and
the missing next song have no repro. Neither have the Enter key and going on from the kept place. Lines that start with `setup:` are failures of the test, `control:` is a real one.
`jukecouples-force` is simulated: for one call EA's own order to dance together counts as what the Sim is doing, then EA's `TurnOff` runs. In the
same command a single dancer is the control: EA tells him to stop. In r22-new6m and r40-big01 two Sims were asked to dance and never got to it (EA
lets a Sim refuse when the talk before was not friendly), so those runs say nothing about the fault. The off half of the reset was seen in both
runs: the jukebox that was off sent music.

## Another save in the same session

The kept place in the playlist is forgotten when the world is left. Before, the same jukebox in a save loaded afterwards could go on once from the place of the other game. Read in the code, not tried in the game.

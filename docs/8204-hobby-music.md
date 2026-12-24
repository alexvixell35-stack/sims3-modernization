# 8204. Instruments, song sheets and reading to sleep (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HobbyMusic.cs`, checks in `HobbyMusicChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `lasttip` | on | 69100 / 69101 / 69102 | a watcher who has decided to tip does it when the performance ends |
| `harpcolorkeep` | on | 69103 / 69104 / 69105 | the laser harp keeps the colours its owner picked |
| `jamstereofree` | on | 69106 / 69107 / 69108 | community stereos play again when the player who silenced them was reset |
| `violinsoundstop` | on | 69109 / 69110 / 69111 | the Store violin falls silent when its player is cut off |
| `readsleepgain` | on | 69112 / 69113 / 69114 | a child stops learning when the reading at the bed is cut off |
| `sheetrelearn` | on | 69115 / 69116 / 69117 | a song whose lesson was cut off at the very end can be learned from its sheet |

69118-69129 are spare.

## lasttip

- Cause: SongFinished has a branch for the end of the watching that only plays the reactions; ExitAndTip(false), written for that moment, is never called.
- When: The performer even waits up to two sim-hours for watchers with the tip jar still out. A Sim who decided to tip in the last song, or whom the player told to tip, walks off. Guitar, bass, drums, piano, laser harp and snake charming share it.
- Fix: at the end of the watching, a watcher with a decided tip plays EA's reaction, walks to the jar and tips with EA's own `GiveTip`, then EA's ending goes on. A watcher who was cancelled or called to something else leaves at once, as before. Players' musicians earn a little more tips than before.

## harpcolorkeep

- Cause: LaserHarp.OnStartup sets orange and green every time.
- When: OnStartup runs at every load, so "Change Laser Color" holds until the next load only.
- Fix: the stored colours are read before EA's OnStartup and put back after it. A new harp has none and gets EA's orange and green.

## jamstereofree

- Cause: playing an instrument raises mNumJammersInRoom of every community stereo of the lot and lowers it only after the loop.
- When: A player who is reset (or deleted) while playing leaves the count at 1. It is saved, so those stereos never start by themselves again. At a piano NPCs do this too.
- Fix: when a stereo asks whether it may play, a count that nobody stands behind is set to 0: no Sim on the lot has an instrument action, and no other stereo there is on. This also repairs saves. The stereo starts at its next opening hour or load.

## violinsoundstop

- Cause: Violin+Play stops its looping piece only in an animation event; neither its Cleanup nor the violin's DoReset does.
- When: A reset while playing leaves the loop on the violin.
- Fix: Cleanup stops a sound that is still there. After a finished piece there is none. A second order that is cancelled while it waits in the queue gets EA's Cleanup too; it never began to play (`StandardEntryCalled`), so the
  violin plays on. The forced repro cleans up such an order first and fails when the sound is gone.

## readsleepgain

- Cause: BookSkill.ReadPreLoop starts a skill gain for the listener; only ReadPostLoop stops it, and ReadBook.Cleanup stops the reader's gain alone.
- When: After a reset of the reader the child goes on learning from a book nobody reads, until the child itself is reset.
- Fix: when the reading had begun and did not end by itself, the listener's running skill gain is stopped.

## sheetrelearn

- Cause: the last step of practice marks the sheet as finished before DestroyBook teaches the song.
- When: A reset in between, during the last animations, leaves a sheet that can never be used again and a song that is not known.
- Fix: when EA asks whether a Sim finished a song sheet, a sheet whose song the Sim does not know counts as not finished. It has to be practised again. Not while the Sim is playing an instrument.

## Overlap

No other ts3fixes switch swaps these methods. #1671 (`loopsoundreset`, `pottygainstop`) repairs the same two shapes on other objects. #894 handles jam leavers. docs/data/mod-method-diff.csv lists none of these methods, so simler90's core mod does not replace them as far as that list shows.

## Looked at and left alone

- Gigs, jams, the piano serenade and compositions learned by level: covered by #894, #1493, #1708 or read clean.
- `Violin`, `PerformanceCareer` and `DJTurntable` have tip code of their own; not part of `lasttip`.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `lasttip-force` is simulated: EA's own Watch
order with the values it has when the music ends (tip decided, case out), and EA's two ending calls, run in the watcher's task; nobody
plays, and the only steps are the watcher's to the case.

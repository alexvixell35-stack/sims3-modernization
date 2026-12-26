# 12223. Ghosts night after night (2026-12-23)

Status: built from code. One save and load ran in game on 2026-12-23: `ghosthomeagain` repaired, `gnomehauntload` not; its load part was changed after that and has NOT RUN since. Source `mods/ts3fixes/src/GhostNights.cs`, checks in `GhostNightsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The one number that is ours is the hour between two calls home (`kGntRepeatHours`); all others are EA's, read from the loaded tuning.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ghosthomeagain` | on | 113500 / 113501 / 113502 | a ghost whose way home was interrupted is asked again every hour and after a load, so his grave can haunt again |
| `protectedcoward` | on | 113503 / 113504 / 113505 | a Coward under a promise of protection reacts to a ghost, a mummy or an angry ghost without a script error |
| `gnomehauntload` | on | 113506 / 113507 / 113508 | the haunted gnome keeps the time it has waited over a load and a reset, and rests while it is in a pocket |

113509-113529 are spare.

## ghosthomeagain

- Cause: the alarm that sends a ghost home rings once and only puts "Return to Grave" into his queue. When he is reset before that starts, nothing asks again. The next haunting is armed only at the end of the same interaction, so the grave never haunts again either, and the ghost keeps one of the fifteen places. EA repairs exactly this at load, but only for horses.
- When: A ghost is out, his time is up, and he is reset (Reset Sim, a script error in what he was doing) before he starts for home.
- Fix: after each call home the same alarm is set again for one hour later, until the ghost is gone. A call that finds "Return to Grave" already in his queue adds no second one. One minute after a load EA's repair for horses runs for everybody: a ghost without a pending call goes home after EA's usual five hours. Only ghosts that EA's spawn put into the household of the townspeople count; playable ghosts, Sims the player can select, angry ghosts and holograms are never touched. The alarm is EA's own with EA's own callback, so a save works without the mod.

## protectedcoward

- Cause: the reaction adds Scared and writes into it without a test. With "Someone to Watch Over Me" and the protector on the lot the moodlet is refused, so there is nothing to write into and the reaction ends in an error. The same line stands in the reactions to mummies and to angry ghosts; the last one scares everybody, not only Cowards.
- When: A Sim who was promised protection sees a ghost, a mummy or an angry ghost while the protector is on the lot.
- Fix: when the moodlet would be refused, he reacts like a Sim who is not scared: glad or uneasy by EA's own rules, without the moodlet and without fainting. In all other cases EA's reaction runs unchanged. The test for "refused" asks the same questions as EA's moodlet manager.

## gnomehauntload

- Cause: the wait for the next ghost (24 hours in the shipped tuning) is not saved and starts anew at every load. A reset makes a new alarm first and then deletes it, because alarms that are not saved go at a reset, so the gnome is quiet until the next load. The load also starts the wait and the fear around the gnome when it is in a pocket, where EA had stopped both.
- When: A player who saves and loads more often than once a game day never sees the ghost of the gnome.
- Fix: the gnome's alarm is made as a saved one, and at a load or a reset the time left is taken over; EA's full wait is the upper limit. EA loads an object in three steps: `OnLoad` while it has no lot, then it is put on its lot, then `OnStartup`. The saved alarm is in the lot's alarm manager, so in `OnLoad` it cannot be found or removed, and `OnStartup` starts the wait once more. The fix therefore lets `OnLoad` make no alarm and takes the time over in `OnStartup`. In a pocket the gnome gets EA's own stop again right after `OnStartup`. The first load of an old save still starts the full wait, because nothing was saved. Without the mod the save loads as before: EA's load does not see the saved alarm and makes its own beside it. The saved one calls one ghost when its time is up, restarts EA's wait and is gone.

## Overlap

- `mournghosthome` and `ghosthomeback` (docs/12220, branch `fix/afterdeath1222`) repair ghosts who lost their household. `ghosthomeagain` leaves a ghost without a household alone, because "Return to Grave" would end in an error for him. Once `ghosthomeback` has given the household back, this fix keeps calling him home. Merge in any order.
- simler90's core mod changes the return alarm to a queue call that checks for duplicates, but still calls once. His method runs unchanged inside this fix. He changes none of the other methods swapped here.

## Looked at and left alone

- `ghostdawn` (wish, the player decides): with the shipped tuning a ghost comes between 23:00 and about 6:00 and stays five hours, so some are still about at 11:00. Nothing looks at sunrise. Possible rule: ghosts of the family and of graveyards go home at sunrise at the latest; those called by a gnome, a curse, fireworks or the job keep their time.
- `ghostsleep` (open, measured first): neither the ghost's broadcaster nor the reaction tests for sleep; whether a sleeper "sees" the ghost is decided in the engine. The queue `ghostsleep-watch-1223` calls a ghost next to a sleeping Sim and counts, with EA's own range, pulse and line of sight, for how many sleeping and waking Sims the engine calls. If sleepers are called, EA's own rule for the Haunted curse (heavy sleepers and very tired Sims sleep on) is the model.
- A ghost who is destroyed in the short time between fading out and the next alarm leaves a grave without any alarm. Open.

## Repros

`ghostnights-saveload` in game (2026-12-23, all fixes on), saved with the gnome's ghost 2.9 hours away: loaded with both switches off 23.6 hours and no call home for the ghost; with both on the ghost goes home in 4.8 hours, but the gnome still waited 23.8. The fix read the time left in `OnLoad`, before the gnome had its lot. The census now gives the ghost and the gnome a verdict each and counts the calls waiting for the gnome (more than one: a saved one was left behind). `gnomehauntload-force` called `OnLoad` on a gnome that already had its lot, which a load never does; it now follows EA's order.

First run in game: no verdict for any of the three. `protectedcoward-force` took a Sim who could not get the Coward trait; the step now takes out what excludes it, or one trait when all places are taken, and gives it back at the end. In the other two the game stood still for 8.6 and 14.1 s while it answered the switch step, longer than the 8 s the harness waits. The samples of the first 0.6 s show the game's garbage collector, started by a request for a large block, most likely the test agent's own answer; what filled the rest was not sampled; none of this branch's test steps had run. Those steps now wait up to 60 s.

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

Save (2026-12-26): the hook on the reaction to an angry ghost keeps no delegate while the Sim reacts, so a save made meanwhile can write it.

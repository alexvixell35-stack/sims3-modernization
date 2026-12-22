# 8600. Showtime props, and a birthday that can stop the game (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ShowProps.cs`, checks in `ShowPropsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ringfirecancel` | on | 73000 / 73001 / 73002 | a cancelled ring of fire trick ends at once, without a hang or a forced failure |
| `ageswapyield` | on | 73003 / 73004 / 73005 | a birthday whose new body is not ready waits tick by tick, also for a Sim who is to stop |
| `stagekitlights` | on | 73006 / 73007 / 73008 | the lights and speakers of the stage kit are switched off before new ones start |
| `boxwoohoostuck` | on | 73009 / 73010 / 73011 | a partner in the Box of Mystery comes out when the other Sim is reset |
| `hiredsingerkit` | on | 73012 / 73013 / 73014 | a hired singer goes on singing in a room with a stage kit |

73015-73029 are spare.

## ringfirecancel

- Cause: the loop of the trick ignores that the wait in it was cut short, and with a reason to stop that wait returns at once without letting a tick pass.
- When: Cancel the trick, or end the show in the middle of it: every pass of the loop rolls a failure without any time going by, so the cancel ends as a public failure with the Embarrassed moodlet and lost progress. With the Born To Do This moodlet no failure can be rolled, and the game stops for good.
- Fix: the wait says when it was cut short, and then the trick is over: the Sim climbs out with EA's own exit, no failure is rolled, and a trick that was not finished gives neither progress nor a bonus. All chances and times stay EA's.

## ageswapyield

- Cause: SimBuilderTask.SwapModel waits for the new body with a wait that does not wait while the Sim has a reason to stop.
- When: A Sim ages up or down, the new body is not built yet when the animation asks for it, and something wants the Sim to stop (a call to work, a higher order, a cancel): the loop runs without letting a tick pass, so the task that builds the body never gets a turn and the game stops for good.
- Fix: while the new body is not ready, one tick passes in every round of the wait, whatever the Sim is to do. Then EA's method runs as before.

## stagekitlights

- Cause: StartSpotLightFX and StartSpeakersFX overwrite the effects that are running, so nothing can stop those any more.
- When: The show starts three light cones, the first song three more on top, and every song the same again. They stay lit until the garbage collector finds them.
- Fix: running lights or speakers are stopped with EA's own methods before new ones start.

## boxwoohoostuck

- Cause: the partner waits for a flag that only the first Sim takes down, after its animation.
- When: The first Sim is reset while both are in the box: the partner waits for ever, and is invisible.
- Fix: when the action of the first Sim ends in the middle, the flag is taken down for the partner, who then climbs out as usual, and the Sim who was cut off is made visible again.

## hiredsingerkit

- Cause: with a stage kit in the room the end of each part of a song asks the singer career for its stage; a singer who was hired by phone has no such career.
- When: Hire a singer for a party in a room with a stage kit: the first part of the song ends with a script error.
- Fix: for a singer without the career the kit is set aside while EA's method picks the next part; EA then takes its own branch for singers without a stage. The kit is given back for the end of the song.

## Overlap

- `ringfirecancel` puts a body of its own in place of `GiantRingOfFire.PerformOn.Run`, step by step the same but for the wait. docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod.
- `panicswimyield` and `brollyield` fix two other loops that never let a tick pass. All loops around DoTimedLoop, DoLoop and WaitForExitReason in the four game assemblies were scanned for this shape again: only the two here were left.
- `ageupswap` helps when the clothes swap of a birthday is refused; `ageswapyield` when the body is late. They touch different methods.
- `hecklefailscale` keeps working: the chance to fail after a heckle is read from the same place.

## Looked at and left alone

- The line for the human statue in the Box of Danger: `statueline` has it.
- The five flashes of the Flourish take five ticks, and the part of the song they belong to lasts minutes, so they cannot outlast the song.
- Other `Start...FX` methods that overwrite a running effect (ping pong table, fireplace, jetpack, teleporter, sleep pod, fortune cookie maker, moon dial, aromainator, bot making station, alchemy station and others) need two starts in a row; their callers were not traced here. Follow-up.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`ageswapyield` has none (exempt in fix-repro-check): the off arm stops the game for good, so it cannot be run; the would and fixed counters show in normal play each time a birthday meets this case.

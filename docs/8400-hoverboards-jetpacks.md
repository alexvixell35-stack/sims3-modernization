# 8400. Hoverboards and jetpacks (Into the Future) (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FutureVehicles.cs`, checks in `FutureVehiclesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `hoverboardlotmode` | on | 71000 / 71001 / 71002 | a ride on a hoverboard keeps the use mode of the board, so an NPC still takes hover cars and taxis |
| `jetpacksocialran` | on | 71003 / 71004 / 71005 | a jetpack social that never took off counts no flight, completes no goal and stops no skill gain |
| `skillgainqueued` | on | 71006 / 71007 / 71008 | cancelling a waiting "Spar" or "Take Stairs to Top" stops no skill gain that is running |
| `jetpackspotmemo` | on | 71009 / 71010 / 71011 | the jetpack menu remembers its search for room per flyer and other Sim |

71012-71029 are spare.

## hoverboardlotmode

- Cause: RidingHoverboardPosture sets "use always" when a ride begins and when it ends; a board of an NPC comes with "use on the lot" only, and "always" turns the planning of car trips off for every route (SimRoutingComponent).
- When: EA gives 30 % of the residents of Oasis Landing a board in lot mode. After the first outdoor walk of 10 m or more it is in the mode of the player's order "Start Using Hoverboard", for good and saved: they cross the whole town on it and never take a hover car or taxi.
- Fix: the mode is read when the board leaves the inventory and given back when it returns. "Always" stays when the player chose it. A board that EA gave to an NPC is put back into lot mode after its next ride, which also repairs boards in older saves.

## jetpacksocialran

- Cause: the Cleanup of the six jetpack socials never asks whether the social took place, and "Fly Around With" counts its flight twice.
- When: Cancel a jetpack social in the queue, or let the walk to it fail: the flight goes into the skill journal, "Show Off Flying Skills" sends the event of the opportunity "tricks for 3 Sims", and both Sims stop learning Advanced Technology from what they are really doing.
- Fix: if the social never took place (never started, or the two never met), only the end of EA's base class runs. "Fly Around With" counts one flight; the count in Cleanup stays, because it also covers a flight that is cut short.

## skillgainqueued

- Cause: the Cleanup of MartialArts.Spar and of the Eiffel Tower stairs stops the skill gain without asking whether the order ever began.
- When: The player queues "Spar" with a Sim who is working out and takes it back: that Sim, and the one who had the order, learn nothing more until their next workout. Spar also gives both one "look around" too many and takes the watch entry off a running match; the stairs reset the progress of the figure.
- Fix: an order that never began runs only the end of EA's base class. The elevator version of the Eiffel Tower order is left to EA, because its Cleanup settles the group's bill.

## jetpackspotmemo

- Cause: Jetpack.CheckSpaceForFlyAroundJig keeps one answer for the whole town, keyed by the place of the flyer alone, while the search goes around the other Sim.
- When: Six socials and "Fly Around" ask for each Sim in the menu; each ask makes an object, searches the ground and destroys it. Two flyers undo each other's memory. And a flyer who stands still gets the answer for one Sim shown for every other Sim, near or far.
- Fix: one answer per flyer, keyed by the place of both Sims, kept for ten sim-minutes. The search itself is EA's. EA keeps its answer for as long as the flyer stands still, so a new roof was noticed later than now.

## Overlap

- `Jetpack.FlyAround.Cleanup` and `FlyHere.Cleanup` are fixed by older switches; the six socials here are other classes.
- None of these methods is in the table of simler90's core mod (docs/data/mod-method-diff.csv).
- The branch fix/martialarts1222 works on other methods of `MartialArts` and `BoardBreaker`.

## Looked at and left alone

- Other Cleanups that send events or stop a skill gain (dance at the Spring Festival in `DanceOnCounterOrTable`, `Stereo`, `MusicalInstrument`; `InventionWorkbench`, `TrainingDummy`, `BoardBreaker`, `TutorSkillInteraction`, `ReadBook`): all test a field that is only set while they run. Clean.
- `Sim.SleepWhileStanding`: has the same unguarded Cleanup, but only autonomy can start it, and only under a chloroform moodlet. Left alone.
- Backpack, cane, umbrella and jetpack have one use mode only. Clean.
- The tube elevator searches its column a few times per menu (`TubeElevator.cs`): only on a click, not worth a cache.
- Hoverboards and jetpacks lost on a trip: EA resets the Sims before the travel save, which puts both back into the inventory. Clean.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Another save in the same session

What was noted about a board when it left the inventory is forgotten when the world is left, so a save made during a ride no longer gets the setting of the game played before. Read in the code, not tried in the game.

# 12706. A bedtime story in a small room (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-07a). Source `mods/ts3fixes/src/StoryBed.cs` (check: `StoryBedChecks.cs`); the hook is the one of `readwalk` in `ReadWalk.cs`. No tuning file changes, nothing new in a save.
A bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `storybed` | on | 123180-123182: stories given up (off) / stories that go on (on) / errors |

## What happens

`Bed.Bed_ReadToSleep.Run`, the parent's half of a bedtime story. While the child is on the way into the bed, a parent more than 5 m from it first walks to a place 3 to 5 m from the bed (`RouteToObjectRadialRange(bed, 3, 5)`). Only floor in the bed's own room counts. In a small room there is none: the plan ends with `FailedBecauseNoDestinationSpecified`, or, when a Sim or an object stood at one of the points that were tried, with `FailedBecauseNoPathToDestination`, that object as the blocker and 0 candidates (docs/101 section 4.1). The method returns false, and the child gets no story. The place beside the bed, where the parent sits to read, could be reached all the time.

Logs of earlier runs hold 375 such lines at one bed of one test family, in 110 files, with the parent coming from different places. How common such rooms are in players' houses is not known.

`readwalk` (docs/686 section 22) walks straight to the place beside the bed, but only when the child's side is known already. At a double bed it is not known yet at that moment, and in some single beds the place lies on the child's way. Then the game's walk was asked, and it failed.

## The fix

The walk to 3-5 m is only there to keep the parent out of the child's way. When the plan says that there is no such place, the parent waits where it stands, in the game's own waiting loop, and then walks to the bed as always (`readwalk` or the game's own `RouteToSlot`).

- Only for these two results. A search that found no way (it has candidates), a locked door, an aborted plan: the game's own call follows, with its failure.
- A cancel during the plan ends the story, as before.
- A parent within 5 m of the bed who stands on one of its places keeps the game's path. It could block the child there, so in a small room that story can still fail.
- A plan that succeeds is walked as it is, not planned a second time.
- The old hook of v0.3.7 is kept as `RadialHook_v037` and runs for every other walk.

## Test

`storybed-force`: a closed room of 4x4 tiles is built on the empty lot of a family made for the test (that family is selected first, and the one before again at the end) and a double bed put into it, almost in the middle: the farthest corner is 2.97 m from the bed's middle. The check asks the game's planner first: no floor 3-5 m from the bed, but a way to the bed. Then a parent outside and a child inside get the game's own two halves of the story. Both arms use the same bed; the Sims are reset between them, and the bed is only moved when nobody uses it. The line says which half ended by itself, both exit reasons, how the plan for 3-5 m ended and who was named as the blocker.

## Result (2027-01-01, run multi-07a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `storybed` | A parent outside the small room: no place 3 to 5 m from the bed, the parent gives up and the child's half is cancelled | He waits where he is until the child is in bed, then sits down and reads |

Forced: a family and a small closed bedroom made for the test, the order and the walk are the game's own. An earlier run showed a gap in the fix: with a Sim standing in the way the game reports "no path" and not "no place", and the parent still gave up. That answer is now taken too, and this run had exactly that case.

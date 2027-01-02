# 12794. A horse on a whole jumping course (2027-01-02)

Status: `coursesmooth` proven in game on 2 January 2027 (run multi-29h, Appaloosa Plains, off and on) and ON by default since then. `coursenull` PASSED in run multi-29k, off and on. Source `mods/ts3fixes/src/HorseCourse.cs`, check in `HorseCourseChecks.cs`. No tuning file changes, no native code, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `coursenull` | on (fault of the game) | 126180 null errors in a first plan (off), 126181 first plans that cleared the empty route (on), 126182 errors |
| `coursesmooth` | on | 126183 courses planned (off), 126184 courses planned (on), 126185 pauses that gave nothing (the task may not sleep, or no new tick came), 126186 pauses, 126187 / 126188 most work in one tick (off / on), 126189 longest single piece; the last three in microseconds. All stay 0 when the switch was off at load |

Who can meet this: only a rider and the horse under them. The tuning of `RunJumpingCourse` allows people from teen up with Riding skill 2 who sit on a horse. The code of the order has a branch for a horse alone, but the tuning refuses such a horse by its age row, so a free horse never takes the order.

## coursenull

`HorseJump.RunJumpingCourse.Run` calls `DoPlan` with no route (`r = null`, `bReplan` false). A ridden horse within 4.5 m of the first jump is first sent to a place 4.5 to 6.75 m before it. When the way there is 13.5 m or longer, `DoPlan` gives this up and calls `r.ClearDestinationList()`, `r.ClearPaths()` and `r.SetOption(...)`. On a first plan `r` is still null. Proven by reading the code; no log shows the error. The rider changes nothing in this: the plan runs in her task, and the distances are those of the horse she sits on, so the fault stays within reach.

The order for a single jump (`HorseJump.Jump.DoPlan`) has the same lines, but only for a replan, where the route exists. It has no fault.

Fix: a hook on `DoPlan` hands a first plan an empty route. The game clears it and goes on to plan the course without the run-up, as it does on a replan. If the game answers with the empty route because it made no plan, the hook answers null, as before.

## coursesmooth

Log of a full town (2027-01-02, one visit to an equestrian ground): 13 stall stacks inside the first plan of `RunJumpingCourse`, 9 in `InsertRouteSubPathsAtIndex` and 4 in `SmoothenSubPathConnections`, in 7 frames of 121 to 238 ms (#414, 415, 416, 418, 419, 420, 421). The stacks show where the time went when they were taken; they do not show that the whole frame was the course. One more frame of 110 ms (#417) was a replan on the way, see the limits.

`Sim.PlanRunUsingPathPoints` plans the first lap piece by piece and pauses there once every seven pieces. Then it copies the lap until 12 jumps are reached and smooths the whole run, without any pause.

Fix: a hook on `Sim.PlanRunUsingPathPoints` marks the time in which the laps are put together for a first plan. Hooks on `Route.InsertRouteSubPathsAtIndex` and `Route.SmoothenSubPathConnections` act only in that task and only inside the mark. The ride to the run-up place, which `DoPlan` makes before, is outside it: a pause there could fall between the pieces a portal puts into the route being ridden. When 4 ms have gone by since the last pause, the task sleeps one tick before the next piece. The pieces, their order and the finished course are the game's own. The game pauses in the same method itself, so a sleep there is nothing new. No pause is made where the task may not sleep (`MayYield`).

Until 2 January 2027 the setting did nothing: the hooks were put in before the settings are read, so a package with `coursesmooth` on got none. Now they are put in after that.

The three hooks are put in only when the switch is on at load, because every route of the game goes through the two route methods. Turned on later, the switch does nothing until the next start.

Limits:

- One piece cannot be split. How long the longest one is, above all the smoothing at the end, is not known yet; 126189 measures it. A frame with a long smoothing stays long.
- A course starts some ticks later.
- A replan on the way runs inside the game's callback and is left alone; the 110 ms frame stays.
- That `Simulator.Sleep(0)` always gives a new tick is likely, not proven; 126185 counts the times it does not. That every tick gets a frame of its own is not proven either.
- The worker thread (as `petlegs` does) was left out: none of the 13 stacks was the planning of a way; the one that was belongs to the replan.
- Training posts use the same method. No stall of theirs is logged, so they are not covered.

Another fix, `coursefun`, hooks the same `DoPlan`. Both hooks call what stood there before; either order works.

## Test

Both checks make their own horse and a grown rider with Riding 6, who is put in the saddle with the game's own test order `Debug_Mount`, without a walk. The order goes to the rider. She is mounted in `make` and, when she has got off, again in `force`. The order is called off once the plan is read.

What stopped the run of 2 January 2027: `coursesmooth-force` found no hooks (see above), and `coursenull-force` gave the order to a horse without a rider, which the game refuses. `coursesmooth-force` would have failed the same way next.

`coursenull-force`: one jump on a community lot without jumps, and a U of chairs around the place before it. The set-up counts only when the plan for the run-up, asked with the same destination and with the jump's footprint switched on as the game does, is 13.5 m or longer. Then the rider gets the game's own order.

- Off: null error, BROKEN.
- On: the empty route was cleared and no error came, FIXED.

`coursesmooth-force`: three jumps, so four laps. The switch has to be on at load (it is by default); without the hooks the answer is SETUP.

- Off: at least three pieces begin later than 4 ms after the last pause, BROKEN.
- On: none does, pauses were made, each gave a new tick, and the most work in one tick is less than in the off arm, FIXED.

Both read the numbers of the test rider's own plan, not the counters of the town. Both need Pets and a town with a jump to copy.

## Run of 2 January 2027, multi-29h

Appaloosa Plains, four laps over three jumps, with a rider.

| | Off | On |
|---|---|---|
| Pieces begun although 4 ms had gone by | 20 | 0 |
| Pauses | 0 | 17 |
| Most work in one tick | 176.9 ms | 31.2 ms |
| Longest single piece | 35.1 ms | 31.2 ms |
| Errors | 0 | 0 |

One piece cannot be split, so 31 ms is what stays.

## Run of 2 January 2027, multi-29k

Appaloosa Plains, the one jump at the closed end of two rows of chairs, with a rider.

| | Off | On |
|---|---|---|
| Way to the run-up place | 36.2 m | 35.1 m |
| Script errors in DoPlan | 1 | 0 |
| Empty routes cleared | 0 | 1 |

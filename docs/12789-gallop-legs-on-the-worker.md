# 12789. The legs of a gallop on the worker thread (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-29d). OFF by default until a run has shown clean counters. Source `mods/ts3fixes/src/PetLegs.cs`, check in `PetLegsChecks.cs`. No tuning file changes, no native code, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petlegs` | off | 126070-126079, below |

| Counter | Meaning |
|---|---|
| 126070 | legs planned on the game's thread (off) |
| 126071 | legs whose answer came from the worker (on): the answer took less than 3 ms |
| 126072 | errors |
| 126073 | legs planned on the thread all the same (on): the worker did not take them, or the answer took 3 ms or more |
| 126074 | of 126071: legs the worker found shut, planned a second time on the thread |
| 126075 | of those, the thread found a way. Must stay 0 |
| 126076 | further legs left out because the horse was told to stop |
| 126077 | longest plan of a leg on the thread, microseconds (both) |
| 126078 | longest answer to a leg the worker had accepted, microseconds |
| 126079 | 1 = switched itself off for this session |

## What happens

`GameObject.CreateRoamingPathInternal` puts a gallop together from legs, and plans each with `Route.PlanFromPoint`. `routableasync` lets a `PlanFromPoint` go to the worker only for the game's own "can he get off this spot" question, and never for an animal. So every leg is planned on the game's thread. In 1835 s with a full town there were 32 stalls of 80 to 107 ms with `GallopAround` on the stack. About a third of these frames also hold a wait for a route job, so not all of it is the legs.

`gallopturn` and `legpause` (docs/12766) let a tick pass between the legs. Each leg is still one stop.

## May the worker take such a plan?

Yes, by the code of `native/ts3native`:

- A job of this kind runs the game's whole `IC_Route_PlanFromPoint` with its own copy of the start point (`a10.cpp`). The goal with its ring and cone and the kind of body are part of the route, which the game's code reads in the job as it would on its own thread.
- The START refuses a caller that may not sleep, a route that needs rays (`ForcePhysicsBasedRaycast`), a route that is being followed, and a world that is busy. Nothing in it asks for the kind of animal or the shape of the goal.
- Plans of animals to a ring already run there, as `Route.Plan` (kind 0), which has no rule about animals.
- `[RouteAsync] Kinds=2` with `H2Ic` and `RefcountGuard` is on in the released settings, and `KdOwnPlanFromPointMs=0` means that a leg is not cut short.

Read, not yet seen in the game.

An accepted START does not prove that the worker planned the leg. When the job was skipped, went stale or never began, `ts3native` plans the leg on the thread when the answer is fetched, and does not say so. Handing over a finished answer is a copy; a plan was measured at 9 to 20 ms. So a leg whose answer took 3 ms or more is counted as planned on the thread (126073).

## The fix

A second swap on `Route.PlanFromPoint`, over the one in `RouteBackoff.cs`. It takes a leg only when the horse is grown, nobody rides her, the order that runs is her own `GallopAround` and the plan is made in her own task. It sends the START itself, sleeps until the answer is there, and calls the older hook, whose call of the game fetches the answer. So all notes and memories about plans work as before.

- The game's rules for doors are asked before the START, as for the other jobs, and again when the answer is fetched.
- A START that is refused is tried on three ticks, then the leg is planned on the thread as before. After ten such legs in a row one try is enough.
- No START and no retry when the plan is made inside a call from the game's own code, where a sleeping task would end the game (`MayYield`). Such a leg is planned on the thread as before.
- If the horse is moved while her gallop is planned, the gallop is dropped. Its legs begin at the old place, so all further legs are answered with "no way", and so is the route the game joined the found legs to. She does not follow it, and the order ends as it does for a gallop without a way.
- If she was told to stop, no further leg is planned and the legs found are enough. The first leg is always planned, because a gallop without a way would show a failed walk. An order that only waits behind the gallop does not end it; that is the game's rule too.
- The first 20 legs the worker finds shut are planned again on the thread, and the thread's answer counts. When one differs, all are planned twice. After 5 different answers the fix switches itself off for the session.

The bodies of the older hooks are not changed, because Sims asleep in them are in saves.

With and without `gallopturn` and `legpause`: both only change who asks for the legs. With `petlegs` on, their own counters for the longest stretch (125304, 125324) also hold the time a horse sleeps in a plan. They no longer say how long the game stood still; 126077 and 126078 do.

Without `routableasync` every such plan goes to the worker by the older way, and `petlegs` does nothing.

Not covered: riders, foals, dogs, cats, boats and birds. Joining and smoothing the legs stays on the thread. A gallop starts some ticks later than before.

## Test

`petlegs-force`. An own horse on a community lot gets the game's own order to gallop, up to 20 times, until 40 legs were planned. The place is tried first with the order's own lengths: in at least two of four directions the game must find a whole gallop. She gallops in those directions only.

- Off: all legs on the thread, and at least half of them take 3 ms or more. Otherwise the answer is NOBUG, because a plan could not be told from an answer of the worker.
- On: at least 90 % of the legs answered by the worker; a shut leg that is planned twice on purpose stays the worker's and is printed by itself (126074). No different answer and no error. A gallop that is ended while she waits for a plan ends. A horse put 4 m aside while a later leg is planned does not go back to the old place.

Not tested: a gate that is locked while the legs are planned. The walk itself asks the gate again, as for every plan of the worker.

Before the switch goes on by default: a long run with many horses, with 126075 and 126072 at 0, and fewer than 8 stalls of 80 ms with `GallopAround` on the stack in half an hour.

## Result (2027-01-02, run multi-29d)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `petlegs` | 7 gallops: all 42 pieces planned while the game waits, each 3 ms or longer, the longest 52.8 ms | 7 gallops: all 41 pieces planned in the background, none while the game waits, no different answer, no error |

Forced: the game's own gallop, ordered by the test with one grown horse in a big park. With the switch on, a horse told to stop or put elsewhere during the planning dropped that gallop. A gate that is locked during the planning is not part of the test. The switch stays **off by default** until a long run with a full town has clean counters too.

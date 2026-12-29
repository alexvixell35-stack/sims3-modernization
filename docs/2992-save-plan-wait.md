# 2992: a save first lets the open route plans finish (`saveplanwait`)

2026-12-29. Caused by our own off-thread route planning. Switch `saveplanwait` (tuning `kSavePlanWait`, default on). File
`mods/ts3fixes/src/SavePlanWait.cs`.

## What happens

The game saves what a Sim is doing by writing its sleeping script task, frame by frame. It gives up on the whole task at the first
thing it cannot write. The Sim then starts over after the load: the running action is gone.

In the game a route plan never sleeps. Since ts3native plans off the sim thread (docs/18), the Sim's task sleeps inside `Route.Plan`
until the worker is done. Every frame above the plan has to be writable then, and many are not:

| Frame above the plan | What the game cannot write |
|---|---|
| `RouteBackoffHook.UfPlanBody` | a pointer on the evaluation stack (`r = UfInner(...)` with `out r`) |
| `SemRoutable` (docs/12532) | our own class `SemLot` |
| the search for a parking spot off screen, waiting for a worker job | `ScriptCore.World` |

The first row is new. The engine rebuilds the evaluation stack of each frame (`0xD83DD0`); an entry that is a managed pointer ends the
whole read (`0xD8431B`). The savefail report (docs/1041) then has no frames and counts the task as `savefail_unknown`.

## How often

A local build paused the game 39 times per run, at normal and ultra speed. Each time it asked the game's own test save
(`LoadSaveManager.TestTaskSave`) for every Sim. Sims that a save would have lost because of a plan: 10 in Bridgeport (about 85 to 110
Sims), 29 in Icopolis (about 120 to 135 Sims).

Real saves in Icopolis at ultra speed, with the savefail report's count of unreadable tasks (`savefail_unknown`):

| | Saves | Sims lost in a plan |
|---|---|---|
| Without the fix | 13 | 16, eight of them in one save |
| With the fix | 7, four of them with open plans (41 plans, 35 in one save) | 0 |

The other losses in those saves were in other mods: a store clerk's walk in a private core mod, a restaurant mod's own action.

## What the fix does

`OptionsModel.SaveGame` locks the speed to pause and then calls `LoadSaveManager.SaveGame`. Our hook on it (`CbSaveFlush`) looks for
tasks that are asleep in `RouteBackoffHook.AsyncWait` or in one of the two `StepAside` waits. With none open it does nothing.

A Sim's task runs only on a tick of the game's clock. A paused game has no ticks, so there the plans never finish, however long the save
waits. A first version waited without ticks: 9 plans open, 9 left after 3 seconds. The save's own task runs on every pass.

So the clock runs at normal speed until no plan is open for two ticks, at most 3 seconds:

- Only `GameUtils.SetGameTimeScale` and `SetGameTimeSpeedLevel` are used. The game's speed lock, the player's speed and the speed
  buttons stay as they are.
- `sSpwSaving` is set meanwhile. `AsyncEligible`, `ForeignEligible` and `MayYield` then say no, so a new plan runs on the sim thread
  and no Sim falls asleep in the next one.
- A task that was reset or destroyed during its wait is recognised (no open plan, or no task) and not waited for.

This also covers frames of the game and of other mods, which cannot be rewritten one by one.

## Effect on saves

A Sim whom an older version saved asleep in `StepAside` starts over once, because that method changed. Nothing new is written.

A save with open plans happens 11 to 37 ticks later (at most one minute of game time) and took 0.03 to 0.6 seconds longer. That happens
behind the "Saving" window, also when the player had paused the game.

## Not covered

- An action that waits for something else while a frame of ours holds one of our objects (PR #2147).
- Traffic cars on the road: the game never writes their drive.
- The save before a trip to another world, when the town is already closing.

## Test

`saveplanwait-force` waits for a moment with at least two open plans, locks the pause as the game's save does, and asks the game's own
test save for each Sim that waits. Then it runs the wait and asks again. It also checks that the clock stood before and after the wait.
It writes no save.

Forced, one game per town, the pause locked as the game's save does it:

| Town | Switch | Sims asleep in a plan | Of them not writable | When the game writes | Verdict |
|---|---|---|---|---|---|
| Bridgeport | off | 2 | 1 | 1 | BROKEN |
| Bridgeport | on | 8 | 3 | 0 | FIXED |
| Icopolis | off | 2 | 1 | 1 | BROKEN |
| Icopolis | on | 12 | 5 | 0 | FIXED |

The clock stood still before and after the wait each time. Real saves: see the table above. A save made with the fix on was loaded and
played on. Loaded core mod: a private build of simler90's core with more fixes. Not run: a save while travelling (the fix is off there).

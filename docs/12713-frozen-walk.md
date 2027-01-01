# 12713. A walk that was cut off without waking the Sim (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a). Source `mods/ts3fixes/src/FrozenWalk.cs`, check `FrozenWalkChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `frozenwalk` | on | 123430-123433: frozen walks seen (off) / ended (on) / errors / put back in the list (on) |

## What was seen

On the first morning of a new Bridgeport or Isla Paradiso one or two townspeople stand still for more than 3 sim-hours in an order that only walks them somewhere (the trash, the mail, a visit). Cancelling does not reach them. In the one run that wrote down the script stack (Bridgeport, 1 January 2027) the thread sat in `FollowRouteAction.PerformRoute` at its endless sleep, while `IsRouting` was false: the list of route actions was empty.

Counted on that day in our test setup, which has NRaas ErrorTrap installed: 6 of 20 new Bridgeport starts, 0 of 114 Sunset Valley runs. There was no run without ErrorTrap. The difference between the towns is not explained.

## Who can empty the list

**The cause is not shown.** The code has two roads to this state.

1. `RoutingComponent.OnReset` marks the walk as cancelled, asks the engine to stop, takes the walk's listener for "stopped" off and empties the list. It does not wake the sleeper, because in a real reset of the Sim his thread is ended anyway. This is the suspected road: it also explains the cancel without effect, because the walk counts as cancelled already. NRaas ErrorTrap calls `OnReset` alone, without a reset of the Sim, but only when a left-over reference to a destroyed object leads to the Sim's routing (`DerefRoutingComponent`, for `OnRoutingEvent`, `OnRoutingObstaclesEncounteredEvent` and `mPreviousRouteAction`; `DerefSimRoutingComponent`, for `LockedDoorsDuringPlan`, `mPusherSim`, `mDynamicFootprint` and `mOwnerSim`). That clean-up begins a sim-minute after every load.
2. `RoutingComponent.DoRoute` empties the list when it begins. A second walk of the same Sim, by another task, so drops the first one. That does not explain the stall: the first walk's listener stays on, so the events of the second walk wake it.

ErrorTrap's `DereferenceFollowRouteAction` can empty the list as well, but only for a Sim who already has a walk outside his list.

What speaks for ErrorTrap: the stall begins a few minutes after the town starts. What does not support it: the log of that run has 24 `etderef` lines (what ErrorTrap found destroyed, and who holds it), and none names a routing component, a steering adaptor or a route action. The lines stop at 24 and show direct holders only, so this does not rule it out.

To narrow it down, the first look at a frozen walk writes one log line: `marked ended Cancel` speaks for road 1, `marked ended None` means another cause we do not know. It also gives the minutes since the town began.

None of our fixes empties the list of a Sim. Three come near it: `BoatFixes.cs` calls `OnReset` for a houseboat, `Batch582fLogic.cs` for a car that waits to drive off, and `LaneWaitSpot.cs` takes only the queued walk after the current one out of a Sim's list, never the one that sleeps.

## The fix

- A walk that sleeps while its Sim's list is empty, and whose Sim has not moved between two looks, is ended as a cancelled walk (`Kill(Cancel)`, `OnStopEventSent`). The order ends as after any failed walk. Nobody is moved. Only the walks under way are looked at, every 10 sim-minutes, so a Sim stands for 10 to 20 minutes instead of hours.
- `DoRoute` reads the first entry of the list right after the walk returns and only then asks whether the list is empty, which is an exception. So the walk is put back in the list before it is woken.
- A walk that was only taken out of the list, and is not marked as ended, is put back at the first look and goes on. It is ended only when the Sim still has not moved at the next look.
- A second walk of the same Sim does not make the fix forget the first one. While another walk stands in the list nothing is touched.

Not covered:

- A Sim who is already frozen when the town is saved (in the 10 to 20 minutes before the wake, or in a save made without this fix). After the load nothing leads from the Sim to his walk, and he stands until he is reset.
- A walk of a car or a boat.
- A walk only taken out of the list that ends before the first look: it still gives the exception.
- The place that empties the list is not changed.

## Test

`frozenwalk-force`: a grown Sim of the family walks a few metres, and as soon as the walk sleeps `RoutingComponent.OnReset` is called alone. Then the same again, with a second walk of the Sim before the looks. Before every walk the check clears the Sim's exit reasons, as EA does before every order: a cancelled order leaves `UserCanceled` on him, and then each walk ends before it sleeps. The check makes the frozen state. It does not show what makes it in play.

## Result (2027-01-01, run multi-05a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `frozenwalk` | His list of walks is emptied. 10 and 12 sim-minutes later the Sim is still asleep in the walk | After 9 and 12 sim-minutes the walk has ended as a failed one, without an error. Also right after a second walk |

Forced: only the routing part of a walking Sim was reset, as is suspected of ErrorTrap. What empties the list in a real game is still not shown.

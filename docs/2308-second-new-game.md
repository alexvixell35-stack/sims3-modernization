# 2308. A second new game in one session loses the town's service Sims

Switch `stalefuture`, on by default. Code: `mods/ts3fixes/src/StaleFuture.cs`. Needs Into the Future and NRaas Traveler (seen with v90).

## What the player sees

Start a new game, go back to the main menu, start another new game without closing the game. In the second one:

- the town's own maids, repairmen and the like (24 in Sunset Valley) belong to a household that was never set up. The game makes a new, empty
  service household beside it. Later calls on these Sims fail, for example `RealEstateManager.IsVacationLotOwned`.
- the report of NRaas pull request 58 adds that premade dead Sims stand on lots as living families.

## Cause

`Household.Remove` calls `FutureDescendantService.HouseholdSimRemoved`, which reads `sPersistableData.ActiveDescendantHouseholdsInfo` without a
null check. In the game alone the service does not exist yet at that point of a world load, so the call is skipped.

Traveler's background task asks for the service and makes one when there is none. The order in a traced run:

1. The world shuts down and destroys the service.
2. Traveler's task makes a new one.
3. `GameStates.ClearStaticsOnReturnToMainMenu` clears the service's data, not the service.
4. The next new game runs `Household.Startup`. It makes a new service household and moves the town's service Sims over. The first
   `Household.Remove` throws a `NullReferenceException`, and the rest of `Startup` and `FixHouseholdsInWorld` does not run.

`Urnstone.WorldBuilderDeathProcessSim` uses `Household.Remove` too, which fits the dead Sims.

## Fix

`HouseholdSimRemoved` ends at once when the service has no data. Without data there is no descendant to forget.

NRaas pull request 58 repairs Traveler itself. With that version the guard never acts.

## Test

Steam 1.67, NRaas Traveler 90 and simler90's core loaded, Sunset Valley.

| test | without | with `stalefuture` |
|---|---|---|
| `stalefuture-force`: a Sim leaves a household while the service has no data | `NullReferenceException` | no error |
| several new games in one session: town service Sims in a dead household | 24 in each of the 4 later games of two runs | 0 in the second and third game |
| the same runs: Sims in the world shortly after the start | 67 to 73 in the first game, 96 to 101 in the later ones | 67 to 71 in all three |

What the tests do not show: who the 30 extra Sims were (the dead Sims of pull request 58 fit the number, but were not listed by name), and the
game without Traveler. There the trace suggests that nothing goes wrong, as the service is destroyed in time.

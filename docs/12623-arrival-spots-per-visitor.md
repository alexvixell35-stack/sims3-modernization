# 12623. Arrival spots are remembered per kind of visitor (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SpotWho.cs`, check in `SpotWhoChecks.cs`. No tuning file changes, nothing new in a save, no game method hooked.
This is a bug of this project, not of the game. Mutation run: skipped.

| Switch | Default | Counters (would / kept apart / errors) |
|---|---|---|
| `spotwho` | on | 121040-121042 |

## What happens

A townie out of view who travels to a far lot is put on a spot there instead of walking (`ShortcutToLot`). `SafeSpot` picks a spot from which the game's own `Sim.IsPointInLotSafelyRoutable` says the Sim can walk on. That check is a full route plan, so `SpotVerdicts` remembers the answer for a sim-day, per lot, 0.5 m cell and route options.

The answer also depends on who asks: residents walk through their own house, visitors find its doors locked. The route options do not show that. So a roof terrace that was approved for a resident on the way home was handed to the next visitor.

The same memory answers the stuck watchdog, which therefore believed that this visitor could leave and did not help.

Seen in a natural run (Isla Paradiso, 48 minutes): five times a visitor on `GoToLot` arrived on the same terrace of a home (level 4, room 0), from where every walk failed with `FailedBecauseDestinationPortalLocked`. Two different Sims, spots 2 m apart. That the resident's answer was the cause there is [inferred] from the code; the log does not show who had the spot approved.

## The fix

One memory per lot and kind of visitor: resident (`Lot.CanSimTreatAsHome`), greeted guest, stranger; on public lots staff and everybody else. The active household's lot has one per Sim, because the player can lock a door per Sim. A lot with apartments has one per household.

Cost: the first visitor of each kind per lot and day needs a check of his own.

Not covered: locks a townie household set for single Sims.

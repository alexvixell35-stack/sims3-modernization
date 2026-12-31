# 12623. Arrival spots are remembered per kind of visitor (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2325b). Source `mods/ts3fixes/src/SpotWho.cs`, check in `SpotWhoChecks.cs`. No tuning file changes, nothing new in a save, no game method hooked.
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

## Result (2026-12-31, run solo-2325b)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0. The game's own routability plan is the judge.

| | Off | On |
|---|---|---|
| Terrace spot that a resident can leave and a visitor cannot | found | found |
| Arrival spot given to the visitor | the same spot (0 m away) | another one (3 m away) |
| The visitor can leave it | no | yes |

The two arms ended at different houses: the check walks through the homes in order and skips a house where the visitor gets no arrival spot at all, most likely that happened at the first house with the switch on (the visitor would then walk there, as in the game without the shortcut). Nobody was moved in this check. A whole trip with a real arrival was not played through, and the five arrivals of the natural run were not repeated with the fix on.

A first version of the check (solo-2325a) looked inside houses and found no such spot in 48 tries: from inside a house a visitor may walk out. Only balconies and terraces trap one.

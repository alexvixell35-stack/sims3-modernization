# 12623. Arrival spots are remembered per kind of visitor (2026-12-31)

Status: both parts proven in game 2026-12-31 (forced runs solo-2325b and solo-2325e); the natural case is gone in a 48-minute run (ar-rs4). Source `mods/ts3fixes/src/SpotWho.cs`, check in `SpotWhoChecks.cs`. No tuning file changes, nothing new in a save, no game method hooked.
This is a bug of this project, not of the game. Mutation run: skipped.

| Switch | Default | Counters (would / kept apart / errors) |
|---|---|---|
| `spotwho` | on | 121040-121042 |

## What happens

A townie out of view who travels to a far lot is put on a spot there instead of walking (`ShortcutToLot`). `SafeSpot` picks a spot from which the game's own `Sim.IsPointInLotSafelyRoutable` says the Sim can walk on. That check is a full route plan, so `SpotVerdicts` remembers the answer for a sim-day, per lot, 0.5 m cell and route options.

The answer also depends on who asks: residents walk through their own house, visitors find its doors locked. The route options do not show that. So a roof terrace that was approved for a resident on the way home was handed to the next visitor.

The same memory answers the stuck watchdog, which therefore believed that this visitor could leave and did not help.

Seen in a natural run (Isla Paradiso, 48 minutes): five times a visitor on `GoToLot` arrived on the same terrace of a home (level 4, room 0), from where every walk failed with `FailedBecauseDestinationPortalLocked`. Two different Sims, spots 2 m apart. The first version took the resident's answer for the cause. That was wrong for this terrace, see "What the first version missed".

## The fix

One memory per lot and kind of visitor: resident (`Lot.CanSimTreatAsHome`), greeted guest, stranger; on public lots staff and everybody else. The active household's lot has one per Sim, because the player can lock a door per Sim. A lot with apartments has one per household.

Cost: the first visitor of each kind per lot and day needs a check of his own.

Not covered: locks a townie household set for single Sims.

## What the first version missed

The long run was repeated with the first version on (ar-rs3): eight arrivals on the same terrace, against five without it. So a check asked every Sim in town about that spot in a new game (ar-rw1):

| Asked | Answer "can leave" |
|---|---|
| 46 visitors without a job there, each where he was | 43 yes, 3 no |
| 7 of them, moved onto the spot for the question | 2 yes (both ghosts), 5 no |
| The same 7, back where they were | 7 yes |

No door of that house is locked. Before each plan the game forbids an uninvited Sim who stands **outside** on somebody's lot every front door of it (`SimRoutingComponent.cs`, around line 2078). A roof terrace is outside. While the visitor is elsewhere the rule does not apply to the starting lot, and the plan from the terrace runs through the house.

Second part of the fix, same switch: `SafeSpot` refuses a spot outdoors more than 1.5 m above the ground on a home when the visitor is neither a resident nor invited (`SwoTrap`); it searches on, and without a spot the Sim walks as in the game. Answers asked on the lot and from elsewhere are kept apart, so the stuck watchdog no longer reads the one from afar.

Not covered: a closed courtyard at ground level.

## Result of the first part (2026-12-31, run solo-2325b)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0. The game's own routability plan is the judge.

| | Off | On |
|---|---|---|
| Terrace spot that a resident can leave and a visitor cannot | found | found |
| Arrival spot given to the visitor | the same spot (0 m away) | another one (3 m away) |
| The visitor can leave it | no | yes |

The two arms ended at different houses: the check walks through the homes in order and skips a house where the visitor gets no arrival spot at all, most likely that happened at the first house with the switch on (the visitor would then walk there, as in the game without the shortcut). Nobody was moved in this check. A whole trip with a real arrival was not played through.

A first version of the check (solo-2325a) looked inside houses and found no such spot in 48 tries: from inside a house a visitor may walk out. Only balconies and terraces trap one.

## Second part: result (2026-12-31)

Forced run solo-2325e, Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0. Lots looked at 5, spots asked 50.

| | Off | On |
|---|---|---|
| Arrival spot of an uninvited visitor, with a terrace offered | the terrace, 3 m above the ground | 10 m away, on the ground |
| He can leave it | no | yes |

Natural runs, Isla Paradiso, 48 minutes each, all fixes on; visitors seen standing on the locked terrace (level 4) of the same home:

| Run | `spotwho` | Seen there |
|---|---|---|
| ar-rs1 | not in the build | 4 |
| ar-rs3 | first part only | 9 |
| ar-rs4 | both parts | 0 |

One run per row and towns differ from run to run, so the size of the difference is not exact.

Merging with #2465 (1 Jan 2027): `Verdicts(Lot)` stays beside `Verdicts(Lot, Sim)`, because `gohomeindoor` calls it with the lot only. Without it both pull requests together do not compile. Nothing else changes; compiled together, not run in game again.

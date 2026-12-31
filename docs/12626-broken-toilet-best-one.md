# 12626. A broken toilet is not the best one (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2330a). Source `mods/ts3fixes/src/FacilityBroken.cs`, check in `FacilityBrokenChecks.cs`. No tuning file changes, nothing new in a save, no game method hooked.
This is a bug of this project, not of the game. Mutation run: skipped.

| Switch | Default | Counters (counted / left out / errors) |
|---|---|---|
| `facilitybroken` | on | 121070-121072 |

## What happens

`facilityplan` (docs/686 §36) compares all toilets, showers, baths and sinks of a lot by the time until a Sim could use them. The score of an object that frees clearly later than the best one is multiplied by 0.1 (`FpPick`).

A broken object has no user, so it was free at once and often the best one. No Sim can use it. The working ones farther away lost 90% of their score, for household Sims too (`facilityplanhh`).

The planner's search for a Sim in a line and the one for the next step of a chain already skip broken objects. Only the pick did not.

## The fix

`FpPick` leaves broken objects out of the comparison (`FbrSkip`).

Not covered: a working object the Sim cannot get to still counts.

How much later Sims went to the toilet because of this is not measured. The score is one of several; a Sim with an urgent need usually goes anyway.

## Result (2026-12-31, run solo-2330a)

Sunset Valley, simler90's core in the game, a lot with two toilets, switch off then on in one load, errors 0. The planner itself was asked for a townie standing at the near toilet.

| Score factor of the working toilet, 13 m away | Off | On |
|---|---|---|
| Near toilet works | 0.1 | 0.1 |
| Near toilet broken | 0.1 | 1 |

Not tested: which toilet a Sim then walks to and when.

# 12570. Opportunities with several places (2026-12-28)

Status: proven in game on 2026-12-28 (Moonlight Falls, forced). Source `mods/ts3fixes/src/OppPlaces.cs`, check in `OppPlacesChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] (`OpportunityManager.SetupHelper`, `GetSetupObject`); the list of opportunities is read from the shipped tables. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `oppplaces` | on | 120597 / 120598 / 120599 | an opportunity that names several places uses all of them |

## Cause

`GetSetupObject` splits the target data at the commas and reads the first word as the type of the rabbit hole. It looks at the second word only for `NotWorkplace`, `University` and the kind of restaurant (`Restaurant,Bistro`). In a real list the other places are never read, so the opportunity always goes to the first one, and it cannot be given in a town without it. Six opportunities have such a list:

- Game developer: Shipping Party, Attending a Trade Conference, Promoting a New Game, Advertising Partner Deal.
- Art appraiser: the third pick-up side job.
- University day job: Grade Tests.

## Fix

A hook on `SetupHelper`, the only caller. For a real list it picks a place by chance and calls EA's code with that one place; when the town does not have it, the next one is tried. `Bistro` and `Diner` are kinds of restaurant, so they are passed as `Restaurant,Bistro`. Everything else runs EA's code. The save holds the chosen building, as before. `SetupHelper` can wait (it also looks for Sims), so a saved frame is remapped as for every hook (`savedstacks`, docs/242); the new part itself never waits.

## Combined buildings

A combined building (docs/551) holds its places as parts, and EA's list of rabbit holes has those parts. The requirement check counts them, and `GetSetupObject` returns the building of the part. So a town whose only theatre is inside a combined building has a theatre here too, before and after this fix. The steps that end at a part are `comboopp` (docs/551).

## Not done

About 15 opportunities ask for one kind of place in their requirements and then use another (for example a detective case that asks for a fishing spot and uses an art gallery). It only matters in a town that has one but not the other.

## Test

`oppplaces-force` (University Life, a selected Sim): EA's choice, 60 times on a copy that is never given. Off: a theatre every time, `verdict: BROKEN`. On: three or more kinds of building, `verdict: FIXED`. Control: a hospital named gives a hospital, `Restaurant,Bistro` only restaurants. Run it in a town with combined buildings (Moonlight Falls); the line says whether they were used.

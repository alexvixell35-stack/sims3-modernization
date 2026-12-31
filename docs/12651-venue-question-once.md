# 12651. A search for a place to go asks once where the household is (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VenueAskOnce.cs`, check in `VenueAskOnceChecks.cs`. No tuning file changes, nothing new in a save.
Speed only, the answers are the game's. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `venueaskonce` | on | 121260-121265: answers from the set / sets made / walks by the game / compared / different / errors |
| `venueaskonceverify` | off | test runs only: compares every answer with the game's |

## What happens

When a Sim looks for a place to go, `MetaAutonomyTuning.IsSomeActiveHouseholdSimAtTheVenueInternal` asks for every venue whether somebody of the active household is there or on the way. Each question makes the list of the household's members and reads where each of them is. The game keeps the answers only during its hourly count.

In two profiles of a full town (one minute each, all fixes of this project in one build) this was 1.1 and 1.3 % of the samples of the simulation thread.

## The fix

The household is walked once, into the set of lots its members are on or go to. Each venue then looks itself up.

The set answers only while venues are being scored (`Autonomy.ScoreInteractionsForMetaObject`, which never waits). It is dropped at the start of each search and holds for one task, one tick and one household, so a search that gives way to others makes a new one. Everything else is answered by the game's own code: other callers, venues that are neither a lot nor a rabbit hole, worker threads, a paused game, errors.

## Not known

- How many questions share one set in a real search. A search may give way after every five venues, which is the worst usual case.
- That a search which gives way goes on in the next tick and not in the same one is inferred in docs/04a. If it were wrong, a compare run with `venueaskonceverify` would show differences.

## The lot's own question (`detailprio`, docs/74) stays off

It looked like the same case. But its set is kept for a tick for all lots, and a member who changes lots or enters a rabbit hole within that tick is missed. A lot that is not active sleeps 30 ticks, so the late answer can last that long, not one tick.

## Test

`venueaskonce-force` compares all venues of the town with the game's answers: as it is, with one member on other lots, for up to 20 other households, and after a change of household. `time` measures a question both ways.

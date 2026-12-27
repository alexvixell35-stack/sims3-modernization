# 12566. Walk of Shame ends at home, the injured wait for their lifeguard (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ShoreLife.cs`, checks in `ShoreLifeChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`BuffWalkOfShame`, `BuffInstance`, `Sim`, `Lifeguard`, `Interaction`); simler90's core has the same bodies. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `walkshamehome` | on | 120570 / 120571 / 120572 | the moodlet and its walk end for every Sim who comes home |
| `cprwait` | on | 120573 / 120574 / 120575 | an injured beach visitor stays down while a lifeguard is on his way to him |

## `walkshamehome` (Late Night)

- One `BuffWalkOfShame` object serves all Sims and puts one listener on `Sim.OnLotChangedEvent`. The first Sim who loses the moodlet takes that listener off, so the others keep moodlet and walk at home until the time runs out.
- After a load nobody puts the listener on again: `BuffInstance.OnLoadFixup` does not call `OnAddition`.
- Fix: a listener of our own from world load to world quit. It compares the lot first and does nothing while EA's listener is there. No EA method is replaced.

## `cprwait` (Island Paradise)

- `Lifeguard.FakeInjury.InjuryDelegate` lets the injured Sim get up after `kInjuryTimeout` (45) minutes, also when a lifeguard is already running to him. The drowning Sim (`DrownDelegate`) keeps waiting in that case.
- `LoopData` is a struct that `DoLoop` fills again each round, so EA's `mLifeTime = 0f` in `DrownDelegate` changes nothing; only its early return helps.
- Fix: while a Sim runs `GiveCPR` on him, EA's callback is left out for that round, up to three times EA's time. Counted once per injury.

## Not covered

- A Sim who is already at home with the moodlet when the save loads keeps it until it runs out or he comes home again.
- A CPR that is only queued, or a lifeguard who is still looking, does not make the injured Sim wait.
- The time limit EA sets for unseen Sims still ends an injury.

## Test

- `walkshamehome-force`: two Sims away from home get the moodlet, the first loses it. Then EA's and our listener are called with the second one's home as the new lot; he is not moved, so a real arrival is not proven. Off: `verdict: BROKEN`. On: `verdict: FIXED`. Control with one Sim.
- `cprwait-force`: a real injury and a real CPR interaction that never run; EA's callback gets a time over the limit. Off: `verdict: BROKEN`. On: `verdict: FIXED`. Control: before the time, without a lifeguard, CPR only queued, after three times the time.

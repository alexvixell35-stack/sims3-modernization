# 12571. Places inside combined buildings that EA's code misses (2026-12-28)

Status: proven in game (Appaloosa Plains, 2026-12-28, four forced repros, off BROKEN, on FIXED, controls OK); the visitor's way over a part (building without a venue kind) was not seen. Source `mods/ts3fixes/src/ComboTown.cs`, checks in `ComboTownChecks.cs`. No tuning file changes, nothing new in a save. Follows docs/551 (rows 31-33).
Code claims are [verified, decompiled] unless marked. Mutation run: skipped (small fixes).

| Switch | Default | Counters (would / fixed / errors) |
|---|---|---|
| `combovisitors` | on | 120600 / 120601 / 120602 |
| `combotopics` | on | 120603 / 120604 / 120605 |
| `comborecital` | on | 120606 / 120607 / 120608 |
| `comboplace` | on | 120609 / 120610 / 120611 |

## Cause

A `ComboRabbitHole` makes each of its places as a part outside the town (docs/551). Code that asks a lot, or the building itself, about its places sees only the building.

- **`combovisitors`**: the people EA sends into buildings around town never went to a combined building. Now they do; there are not more of them.
- **`combotopics`**: a restaurant, bookstore or theatre gives Sims on its lot something to talk about. One inside a combined building did not.
- **`comborecital`**: at a school inside a combined building the child waits a full hour although the family is already there, and another child with the same recital gets no credit.
- **`comboplace`** (rare): a Sim who works in the building could be called there by an opportunity on a work day, and an opportunity that belongs to the lot was cancelled after building there.

## Fix

- `combovisitors`: `FakeMetaAutonomySituation.HasMetaAutonomyCheck` and the lot list `FmsEaLot` (`FakeMetaSeen.cs`) also ask the parts. EA's own lot list in `FakeMetaAutonomy.FindAssignment` runs only with both `fakemetaseen` and `fakemetabackoff` off (docs/854); there it stays as it was. The limit on the number of visitors is EA's. The visit itself needs a target with a venue kind; most combined buildings have none, so `RouteToRabbitHole.Init` then sends the visitor to the part (it leads into the same building).
- `combotopics`: after `Lot.UpdateActiveTopics` the topics of the parts are added.
- `comborecital`: EA compares the building a family member is in with the part, so nobody is ever "here". That test is private in a generic class and cannot be swapped safely; the two overrides of `AttendRecital` around it are. While the performer waits, a look every two Sim minutes starts the recital once everybody who is coming is inside (the waiting time itself is a getter that the game inlines, so it cannot be swapped), and those inside are put back on the list before `OnCompletion` gives the credit.
- `comboplace`: `GetCaught.ShouldPushOnSim` and `OpportunityManager.CheckTargetLotRequirement` also look at the parts.

## Not done

At the end of the recital EA still stops the family's own interaction a moment early. The teen hangout weight (docs/551 row 23) is not touched.

## Test

Appaloosa Plains (six kinds of combined buildings), a household of two. Each switch has a forced repro with an off arm, an on arm and a control. `combovisitors-force` also lets EA's service make a visitor for such a lot and waits until the visitor is inside. `combotopics-force` first reads the topics as the town loaded them. `comborecital-force` places the family member inside and runs the look and EA's two methods; it does not play a recital.

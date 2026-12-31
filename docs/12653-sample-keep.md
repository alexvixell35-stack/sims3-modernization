# 12653. Science samples that vanish on trips (2026-12-31)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/DnaSampleKeep.cs`, `SampleCollector.cs`, checks in `DnaSampleKeepChecks.cs`. No tuning file changes, no new type in a save.
Code claims are read in the decompiled scripts. Mutation run: skipped (small fixes).

| Switch | Default | Counters |
|---|---|---|
| `dnasamplekeep` | on | 121300-121305: lost at an import (off) / kept (on) / errors / kept at the validity check / named in the tooltip / cloning refused |
| `samplecollector` | on | 121310-121312: written without the collector's key (off) / with it (on) / errors |

## `dnasamplekeep`

On arrival `DnaSampleSubject.CreateFromImport` looks for the donor's `SimDescription` in the new world and finds none. The import counts as failed and `Inventory.ImportContent` destroys the sample, without a message. The way back uses the same code, so a sample of somebody met on the trip is lost at home. `ScientificSample.IsDataValid` would remove it a moment later anyway.

Fix: the sample stays while the game's own record of Sims in other worlds (`MiniSimDescription`) knows the donor and this is not the donor's home world. A donor missing at home is really gone and stays the game's case.

Such a sample can't be cloned where its donor is not: greyed out in the pocket, not offered at the research station, refused at the start of the action. That refusal is installed first; without it no sample is kept. It does not ask `IsDataValid`, so by reading it holds beside #1737 (`samplenobody`) in either merge order.

## `samplecollector`

`ExportContent` leaves the collector's key out when there is none, and `ImportContent` counts the missing key as a failure. A sample carried by somebody else loses its collector on the way out and is destroyed on the way back. The game has a tooltip text for a sample without a collector, so that state is meant to be allowed.
Fix: the key is written as 0, which the import reads as "no collector".

## Not covered

- The game records only Sims who know a traveller. A sample of a donor nobody in the travelling household has a relationship with is still lost.
- All DNA samples share one stack. If the first one's donor is away, the action on the stack in the pocket is greyed out; the others can still be cloned at the research station.
- After a move to another town for good a sample of somebody from the old town now stays, can't be cloned there and can be sold.

## Test

- `dnasamplekeep-force`: a donor whose record says another world, exported and imported with the game's code, then the game's validity pass some seconds later.
- `samplecollector-force`: a sample with and without a collector, exported and imported.
Both work in one world; a real trip is still to be tested.

# 12653. Science samples that vanish on trips (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2356b). Sources `mods/ts3fixes/src/DnaSampleKeep.cs`, `SampleCollector.cs`, checks in `DnaSampleKeepChecks.cs`. No tuning file changes, no new type in a save.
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
Both work in one world; the real trip is below.

## Result (2026-12-31, run solo-2356b)

Forced tests in game, Sunset Valley, simler90's core installed, each switch off and on in one game. Both pass, no errors.

| Switch | Off | On |
|---|---|---|
| `dnasamplekeep`, donor lives in another world | The import fails, and the game's check at world start takes the sample out of the pocket | Imported with the same donor and name, still in the pocket after the check. The cloning station doesn't offer it here |
| `samplecollector`, collector not in this world | The import fails | Imported, collector unknown |

In both cases a sample of a donor who is here works as before, and a sample of somebody the game has no record of is still lost.

The forced test calls the game's export, import and world start check itself. The first run (solo-2356a) stopped because the test looked for the sample in the step it was made in.

## A real trip (2026-12-31, run tl-trip1)

Sunset Valley to France for two days and home again, with everything the game saves and loads on the way. Test build with this branch and three others (docs/12649, 12652, 12658) together, simler90's core installed. Switches on only; the off case is in the forced run above.

| Sample in the pocket | Before | In France | At home |
|---|---|---|---|
| DNA of a townsperson who stays at home | there | there and valid | there and valid, its donor is back |
| Fish sample found by a townsperson who stays at home | there | there, without its collector | there |

Counters: 1 DNA sample kept at an import and 2 at the check of a world start, 1 sample written without its collector, 0 errors.

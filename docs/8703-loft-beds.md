# 8703. Loft beds (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LoftBeds.cs`, checks in `LoftBedsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `loftbedgone` | on | 74090 / 74091 / 74092 | a loft bed that is sold or put away stops taking part in route plans |
| `loftbedslotcheck` | on | 74093 / 74094 / 74095 | a slot check near a loft bed rebuilds the list of its neighbours only when something moved |

74096-74119 are spare.

## loftbedgone

- Cause: BunkBedContainer hangs itself into Route.AboutToPlanCallback, which every route plan in town runs through, and into the slot checks of its neighbours. Dispose takes none of it back, and RemoveFromWorld even adds it again.
- When: Sell a loft bed, put it into the family inventory or load another game: until the game is closed, every route of a child or toddler in town asks the bed that is gone. The bed has no lot then, so this can end in a script error and a failed route.
- Fix: the bed takes its callbacks back with EA's own code when it is destroyed or leaves the world. A bed left over from another game takes itself out the first time it is asked. A bed that is only moved gets its callbacks again when it is put down.

## loftbedslotcheck

- Cause: BunkBedContainer.IsSlotUnobstructedCallback ends every slot check with SyncSubObjects, which also takes all callbacks of the bed down and builds them again.
- When: A bedroom with a loft bed: every test whether a desk, a chair or a dresser within 5 m can be reached looks at all objects in 5 m, at every routing slot of each, and rebuilds the static delegate lists. Autonomy asks this for every such object of every Sim.
- Fix: after a check the two footprints that stepped aside come back, as before. The list is built again only when an object within 5 m came, went, moved or turned, or the bed itself did. EA's rebuild looks at exactly these objects, so the answers are the same. The gain was not measured.

## Overlap

- No other branch swaps a method of `BunkBedContainer`, and simler90's core mod does not replace one (docs/data/mod-method-diff.csv). `bunkmakebed` and `spbedfit` work on the parts of the bed.

## Looked at and left alone

- The other users of the static route callbacks (horse jump, training posts, sharks, stroller, Go Here With, `Sim` at 9718) take theirs back.
- Slumber party guests and the tree house: a hunt note said the guests never join the host there because the house is "in use". `Treehouse.InUse` is true only with four Sims in it, so they do join. No bug.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

# 2900. A trip drops the progress list of counted wishes (wishtravellist, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `wishtravellist` (tuning `kWishTravelList`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/WishTravelList.cs`, check `Fixes.WishTravelListCheck run|result`. Found by the
2026-12-22 deep wish-system read (lead B1).

## EA's code [verified, decompiled]

A trip (vacation, university, future, the return home, a passport visit) carries each Sim's wish nodes in `DnPExportData`
(`GameStates`, `PassportPickupSituation`, `SimDescription.ExportContent`). For an active or sleeping wish node:

- `ActiveDreamExport(ActiveDreamNode n)` stores `mDataList = n.DataListNew`, the list a "N different ..." wish uses to remember which
  items already counted (`DataListContains` / `AddToDataList`; 20 feedback functions, e.g. drinks at N bars, N perfect meals, N hot
  spots, WooHoo in N places, "Eat ice cream and spaghetti" with `DataListCount >= 2`).
- `ExportContent` writes the list (`kDataListCountKey` + one child per entry) and `ImportContent` reads it back.
- `mDataList` has no accessor. `DreamsAndPromisesManager.SetupFromExport` -> `DreamExport.CreateNode` builds a fresh node (empty
  `DataListNew`) and calls `ActiveDreamNode.SetupFromExport`, which copies `TimeActive`, `RepeatTimer`, `InternalCount` and the
  promise slot only.

So after every trip `InternalCount` survives while the list is empty: the same bar, meal, venue or Sim counts again, and a two-part
wish loses the half already done. The save format already holds the list; only the copy is missing.

Sibling check: `TimerDreamExport` (the other export) has accessors for both its fields and `ActiveTimerNode.SetupFromExport` reads
both (clean). `NodeSubject.ImportContent` reads an `Object` subject's object id into a discard; object ids are world-local (an id from
the vacation world names nothing, or another object, at home), so keeping it is not provably right and it is left as EA has it.
`MiscData` and `WasPromisedAndBroken` are not exported at all; carrying them would need new save data (out of scope).

## Fix

After EA's `ActiveDreamNode.SetupFromExport`, the export's own list entries (EA's `DataListEntry` objects, read from
`ActiveDreamExport.mDataList`, compared with EA's `DataListEntry.Equals`) that the node does not hold yet are appended to
`DataListNew`, in export order, each once. An empty or unreadable list, or the node's own list object, changes nothing. All Sims:
this restores EA's result and adds no teleport, fake or save data (CLAUDE.md, docs/1024). No tuning value changes.

- Cost: the hook goes in only when the switch is on at load; it runs once per carried wish node per trip.
- Efficiency: none added; the path runs once per trip.

## Counters

| Slot | Meaning |
|------|---------|
| 30400 | nodes whose list was restored |
| 30401 | entries restored |
| 30402 | would: a non-empty exported list dropped with the runtime switch off |
| 30403 | errors (EA's result kept) |
| 30404-30409 | spare |

## Proof status

Forced repro `wishtravellist-force`, queue `tools/harness/queues/force-wishtravellist-1222.json`. The agent step
`wishtravellist_force` builds EA's own `ActiveDreamExport` from a household Sim's active wish node, gives it a fresh two-entry list
(promise slot -1, staging off, so the rebuild touches no slot) and makes the same two EA calls a trip makes (`CreateNode`,
`SetupFromExport`). Off must show `would` 30402 up and no entry kept; on `restored` 30400 up and both entries kept; errors 30403 at 0.
Built from code, not yet run in game.

Overlap: docs/210 covers picking the export up, not its content. NRaas Overwatch cleans `DnPExportData` (flag only; nothing copied).

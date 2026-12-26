# 2183. A dead Sim's inventory with no heir in the world (heirfamilyinv, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `heirfamilyinv` (tuning `kHeirFamilyInv`), default ON: it is an
improvement that goes beyond what EA's code does, not a restored EA behavior, and ON because it is a clear improvement. Source `mods/ts3fixes/src/HeirFamilyInv.cs`,
check `Fixes.HeirFamilyInvCheck run|result` (`HeirFamilyInvChecks.cs`).

## How EA does it

- [verified, decompiled `Sim.MoveInventoryItemsToAFamilyMember`] Called when the Grim Reaper takes a Sim
  (`GrimReaperSituation`) and when a playable ghost goes back to its grave (`Urnstone`, two sites); all three callers require
  an active household. It returns on an empty inventory, then picks the heir: the oldest other Sim in `Household.Sims` that
  is alive (or a playable ghost) and on the same side of the NPC roommate line. `MoveInventoryItemsToSim(heir)` then destroys
  `INotTransferableOnDeath` items, keeps the Sim's own imaginary friend dolls with the Sim, moves the rest with
  `Inventory.MoveObjectsTo` and shows the notice `Urnstone:TransferredInventoryTNS`.
- [verified, decompiled `Household.Members.GetActorsOfType`] `Household.Sims` is built from the member descriptions and keeps
  only those whose `CreatedSim` is not null: members that are not in the world right now are not in the list.
- [verified] With no heir, `MoveInventoryItemsToSim(null)` returns at once. There is no fallback: the items stay in the dead
  Sim's inventory and go with it.
- [verified, decompiled `BoardingSchool`] a member at boarding school stays in the household with `CreatedSim == null`
  (`IsEnrolledInBoardingSchool() && CreatedSim == null` is EA's own test for them). [inferred] the free vacation and the
  SimPort leave members in the same state.

So when a Sim dies while every other human member is away, the household lives on but loses everything that Sim carried.

## The rule with the switch on

A swap of `Sim.MoveInventoryItemsToAFamilyMember` (method-body swap with an original stub). Before EA's code runs:

- inventory not empty, EA's own heir test finds nobody (`HfiEaHeir`, the same conditions over `Household.Sims`),
- the household has another living human member (`HfiOtherMember`, the same conditions over `Household.SimDescriptions`),
- the household has a family inventory

then the items go to the household's family inventory in EA's own order: `INotTransferableOnDeath` items destroyed, the Sim's
own imaginary dolls kept with the Sim, the rest through EA's `Inventory.MoveObjectsTo`. That method destroys what the target
refuses; [verified] the family inventory (`IgnoreInventoryValidation`) refuses only `ICanNotAddToFamilyInventory` objects.
EA's original then runs as always and still finds no heir.

Why this is in EA's spirit: [verified] EA makes the same move for a sold Plumbot (`ServoBotPedestal`: the bot's inventory to
`Household.SharedFamilyInventory`), and EA's evident intent at death is that the household keeps the items.

Not changed:

- an heir EA finds: EA's code runs untouched;
- a household with no other living human member (the last Sim dies);
- the move-out path: `GameplayMovingModel` calls `MoveInventoryItemsToSim` itself and only when it found a Sim; with nobody
  staying in the world the leaver keeps its own things, which is a reasonable outcome, so it is left alone;
- save/load, travel and boarding-school storage.

No notice is shown: EA's notice text names the heir Sim, there is none here, and the string table could not be read offline
to check how the text reads without one. EA's Plumbot move is silent as well.

- Scope: the callers run only for the active household; nothing is teleported, faked or skipped.
- Cost: the hook goes in only when the switch is on at load; the method runs once per death.
- Unbounded worlds: per-call work on one household's member list; nothing tied to world size.
- simler90's core mod: no overlap found for this method in the behaviour notes we keep; not checked against its binaries.

## Counters

| Slot | Meaning |
|------|---------|
| 28816 | would: no heir in the world, another living member, runtime switch off (EA's result kept) |
| 28817 | inventories moved to the family inventory |
| 28818 | items that arrived in the family inventory |
| 28819 | errors (EA's result kept) |

28820-28823 are spare. The slots were taken by hand above every reservation and origin branch: the contributor counter
range is full (`tools/registry.ts reserve --contributor fixes` has no free block).

## Proof status

Forced repro `heirfamilyinv-force`, queue `tools/harness/queues/force-heirfamilyinv-1222.json` (the default
package: the switch is on at load, so the hook is in). The agent step `heirfamilyinv_force` makes a
throwaway household of two young adults, puts one in the world with three toy boats and calls EA's method on it; no real
Sim is touched and nobody dies. Off must show `would` 28816 and the items still with the Sim; on must show `fixed` 28817,
every item EA would hand on in the family inventory (the Sim's items minus its `INotTransferableOnDeath` items, which
EA's own order destroys first, heir or not), the Sim's inventory empty, at least the three toy boats, and errors 0.

First run (2026-12-22, Bridgeport): off BROKEN; on arm Sim 8 -> 0, family 0 -> 7, fixed 1, items 7, errors 0. The read
expected all 8 items to arrive. The eighth was the new Sim's cell phone (`PhoneCell` is `INotTransferableOnDeath`), which
EA destroys in the same step of `MoveInventoryItemsToSim` for any heir. The fix was right; the read now counts those items
before the call and leaves them out. Needs a rerun of the on arm.

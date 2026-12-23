# 12308. A Sim who left early and had used a consignment register stops the family's trip home (`earlyconsign`)

2026-12-23. Built from code, not yet run in game. Switch `earlyconsign` (tuning `kEarlyConsign`), default on: crash guard.
Counters 116633-116642 (registry). Code: `mods/ts3fixes/src/EarlyConsign.cs`, called by the four hooks of
`ConsignReturn.cs` (docs/2099).

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- A Sim who leaves before the others (drop-out at university, "return home" for one Sim on a holiday) is taken out of the
  household and put on `GameStates`' early list. His `Household` is then null. [verified]
- `GameStates.ReturnFromVacationWorld` raises `PreReturnHome` first and puts the early leavers back only afterwards. [verified]
- The `OnPreReturnHome` of `ConsignmentRegister`, `PotionShopConsignmentRegister`, `BotShopRegister` and `FruitVeggieStand`
  is the same code: for each Sim with an entry it reads the family inventory of his household before it looks at an item.
  `SimDescription.Find` also looks through the early list, so it finds him: null reference, even with an empty entry (an
  entry stays when everything is sold or taken back). [verified]
- The same happens for a household Sim who died on the trip and lies in an urn: `Find` returns him with no household. [verified]
- An event stops at the first handler that throws, and `ReturnFromVacationWorld` has a `finally` but no `catch`: the photos,
  the early leavers, the move-out and the world switch are all skipped. [verified] The family stays, probably behind the
  loading screen. [inferred]
- The midnight check calls it again every night after the last day. Without the fix it meets the same entry and fails again;
  with it, the retry goes through, also in a save that is already stuck. [inferred]

## 2. Whose things, whose money

- Money: nothing is owed. The daily sale skips a Sim who is not in the active household, so nothing is sold and nothing
  ages after he has left. [verified for ConsignmentRegister and BotShopRegister]
- Things: EA's handler gives them to the Sim, else to his family. He is put back into the household before the export, so
  what is in his own inventory comes home with him.
- `Inventory.TryToAdd` destroys most items given to a Sim who is not selectable and still returns true; an early leaver is
  such a Sim. We use `TryToAddTemporary`, which stores the item, and check that it is there. [verified]

## 3. The fix

1. Before EA's handler, each entry whose Sim has no family inventory is settled: items to the Sim, else to the travelling
   family, and the entry is removed. An item already in that inventory is not added again. EA's handler then runs unchanged
   for everyone else. Entries of Sims that `Find` does not find stay EA's (it destroys those items). `consignreturnhh` turns
   the items' interactions back on, as for the others.
2. While `ReturnFromVacationWorld` runs, the handlers of the event are called one by one. One that fails is counted
   ([116639]) and logged with its exception, and the others and the rest of the trip still run.

An item that neither inventory takes is counted ([116637]) and logged; EA has no place for it either.

## 4. All handlers of `PreReturnHome` [verified]

| Handler | Reads the household of an early leaver? |
| --- | --- |
| the four consignment registers | yes, fails (this fix) |
| `UniqueObject` (relics) | compares it, does not fail. But a relic of an early leaver that lies outside his inventory is given to him with `ForceAdd` -> `TryToAdd`, which destroys it: separate find, not fixed here |
| `Mailbox` | no, uses the active Sim |
| `PostBoxJobBoard` | no |
| `RoleTourist`, `RoleExplorer`, `FutureHobo` | only of the role's Sim, null-checked |
| `TimeTravelerRole` | no |

## 5. Other mods

simler90's core changes neither the four handlers nor `ReturnFromVacationWorld` (docs/data/mod-method-diff.csv). NRaas
Consigner runs its own register handlers instead of EA's: then only part 2 acts.

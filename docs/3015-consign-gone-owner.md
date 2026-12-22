# 3015: consigned items of a deleted or dead Sim stay consigned for good (consigngoneowner, consigngoneownerhh)

2026-12-22. Decompiled, built, NOT RUN in game. Switches `consigngoneowner` (ON) and `consigngoneownerhh` (off).
Code: `mods/ts3fixes/src/ConsignGoneOwner.cs`, check `ConsignGoneOwnerChecks.cs`, repro `consigngoneowner-force`
(queue `tools/harness/queues/force-consigngoneowner-1222.json`). Counters 31720-31725.

## 1. Bug [verified, decompiled]

Consigning removes the item from the Sim's inventory (`ConsignableUIItem`), disables its interactions and keeps it, out
of the world, only in the register's list: `sConsignedObjects`, a `[PersistableStatic]`
`Dictionary<SimDescriptionId, List<ConsignedObject>>` in `ConsignmentRegister` (Ambitions), `PotionShopConsignmentRegister`
(Supernatural) and `BotShopRegister` (Into the Future), and the per-stand `mConsignedObjects` of the store
`FruitVeggieStand`.

The daily alarm `OnDailyAlarm` (same code in all four) starts each key with

    if (simDescription == null || simDescription.CreatedSim == null || !simDescription.CreatedSim.IsInActiveHousehold) continue;

- A deleted Sim: `SimDescription.Find` returns null for good (SimDescription ids are never reused).
- A dead Sim: found through its urnstone (`Household` null), with no `CreatedSim`.

Nothing else clears those keys: only Cancel Consigned Items by the same Sim, a sale or the expiry return inside this
loop, and `OnPreReturnHome` in a travel world. The items never sell or come back; the entry and its out-of-world objects
stay in the save. EA's own `OnPreReturnHome` already destroys the items of a key whose Sim it cannot find.

## 2. Fix

A hook on each `OnDailyAlarm` runs before EA's body (EA's loop is not changed; keys are only removed before EA iterates):

| Case | Rule | Switch |
|---|---|---|
| no SimDescription, not travelling, no mini description homed in another world | orphan: objects destroyed (an object found in the world or an inventory is only released, interactions on), key dropped | `consigngoneowner`, ON |
| dead, in no household, urnstone names a household that exists (`Urnstone.OriginalHousehold`, EA's resurrect target) | items into that household's family inventory, interactions on (as EA's expiry return), key dropped; an item the inventory refuses stays listed | `consigngoneownerhh`, off |
| any living Sim (any household, instantiated or not); dead Sim still in a household; dead Sim with no household known | kept, as EA keeps it | - |

Defaults: `consigngoneowner` only removes entries nothing can reach any more (as EA's travel path does), so it is ON.
`consigngoneownerhh` moves items into a family's inventory, a save change for a household (AGENTS.md: paths that change
household save data stay opt-in), so it ships off. A dead Sim with no known household is not destroyed: a resurrection
would bring EA's own handling back.

Hooks go in only when one of the two switches is on at load. Counters: 31720 would (orphan objects, base switch off at
run time), 31721 fixed, 31722 errors, 31723 would hh, 31724 fixed hh, 31725 keys dropped.

## 3. Overlap

- `consignmentlastday` (GetValueOfSale / GetChanceOfSale), `consignmentstockleak` (ItemDictionary / OnMagicHourAlarm) and
  `consignreturnhh` (open branch `fix/consignreturn`, OnPreReturnHome): different methods, no shared hook.
- NRaas Consigner replaces the daily alarms with its own; with it installed this hook does not run.

## 4. Repro

`consigngoneowner-force`: the agent step consigns one new guitar under an id no Sim has and one under a new townie made
dead the way EA leaves one (added to a townie household, `Urnstone.CreateGrave`, death style set, removed from the
household), then calls EA's `OnDailyAlarm` once. Off: both stay (BROKEN). On: the first is destroyed, the second is in the
household's family inventory, both keys gone (FIXED).

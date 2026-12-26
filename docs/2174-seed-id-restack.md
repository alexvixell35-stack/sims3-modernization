# 2174. Garden Station Identify Seeds leaves seeds that cannot be found (seedidrestack, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `seedidrestack` (tuning `kSeedIdRestack`), default ON: it is a fix for an EA
bug and restores how EA's inventory is meant to work. Source `mods/ts3fixes/src/SeedIdRestack.cs`, check
`Fixes.SeedIdRestackCheck run|result` (`SeedIdRestackChecks.cs`).

## The bug

- [verified, decompiled `Sims3StoreObjects`, `GardenStation+IdentifySeeds.DoIdentifySeeds`] Identify Seeds walks the Sim's
  inventory and sets `PlayerKnowledgeOfPlantableType = Exposed` on every seed. Each seed stays in the stack it is in.
- [verified, `PlantHelper.ShouldStack`, `Ingredient.StacksWith`, `PlantableNonIngredient.StacksWith`] concealed seeds stack
  by rarity only ("Unknown Special Seed"). Exposed seeds stack only with the same ingredient (or the same type).
- [verified, `Inventory.FindItem(IGameObject)`, `Inventory.FindItemStack`] both look only inside stacks whose top item
  "stacks with" the object asked for.
- So after Identify, a stack that held unknown seeds of different plants is a stack of exposed seeds shown under the top
  seed's name, and every seed of another plant in it can no longer be found by object. `TryToRemove`, `SetInUse`,
  `SetNotInUse`, `GetStackNumber` and `Contains` all miss it.
- [verified, `DoPlant.UnreservePlantablePlantingSucceeded`] planting ignores the result of `TryToRemove`: the plant is made
  and the seed stays in the inventory, so it can be planted again. Selling or moving such a seed by object fails silently.
- [verified, whole-tree search] EA's only other in-place change of a stack key, `Rock` analyze, calls
  `Inventory.StackStateChanged`. Identify Seeds does not. The other writers of the field (`CrystalBall` gift, `Plant`) work
  on objects that are not in an inventory.
- Reach: owners of the store Garden Station. The class ships in every game's `Sims3StoreObjects`, so the hook target is
  always there; without the object the method never runs.

## Fix

A swap of `GardenStation.IdentifySeeds.DoIdentifySeeds` (method-body swap with an original stub; the nested type is looked
up by name, and a missing type is logged and skipped). After EA's method:

- each stack of the actor's inventory that holds a seed its top item no longer stacks with (EA's own `StacksWith` test) is
  taken apart with EA's `Inventory.TryToRemoveStack` (it walks the stack's own list, so it needs no key lookup);
- every item of it is added again with EA's `TryToAddTemporary` (the add without the NPC purge), which files it under its
  new key: one stack per plant, merged with a stack of that plant the Sim already has;
- a stack with an item in use is left alone (`TryToRemoveStack` refuses it) and counted;
- if an add is refused (not expected: a Sim's inventory has no size limit and the item was valid a moment ago), EA's
  `ForceAdd` puts the item next to the Sim instead of leaving it in no inventory, and the error counter goes up.

`StackStateChanged` is not used: it starts with `FindItem`, which returns null for exactly these items.

- Same idiom as EA: `StackStateChanged` is also "remove, then `TryToAdd`". Like it, the re-add fires EA's inventory events
  for the moved items (`kInventoryObjectAdded`, the item component's add/remove callbacks).
- Success path of everything else is unchanged: stacks that still hold together are not touched.
- Scope: all Sims (the interaction's actor). An inventory repair; no teleport, fake or save-format change. No player order
  is blocked or changed.
- Not covered: stacks already broken in a save by an Identify before this fix. They are repaired the next time that Sim
  runs Identify Seeds (the whole inventory is checked), and `SeedIdRestackCheck run` counts them.
- Cost: one pass over the actor's stacks per Identify Seeds. The hook goes in only when the switch is on at load.
- Unbounded worlds: per-interaction work on one inventory; nothing tied to world size.
- Overlap: no other ts3fixes hook on this class. simler90's core mod has no reference to `GardenStation` [verified, local
  decompile of the mod, not committed].

## Counters

| Slot | Meaning |
|------|---------|
| 28784 | would: mixed seed stacks left as EA left them (runtime switch off) |
| 28785 | stacks restacked |
| 28786 | items added again |
| 28787 | errors |
| 28788 | stacks left alone because an item is in use |

Slots 28784-28791 were taken by hand above every reservation and origin branch: the contributor slot range is full.

## Proof status

Forced repro `seedidrestack-force`, queue `tools/harness/queues/force-seedidrestack-1222.json`. The agent step
`seedidrestack_force` puts two concealed seeds of different plants and one rarity into a household Sim's inventory (one
stack), calls EA's `DoIdentifySeeds` for that Sim and asks EA's `GetStackNumber` for both seeds, off then on. Off must show
one seed with stack number 0 and `would` 28784 counting up; on must show two stacks and `fixed` 28785, errors 28787 at 0.
`SeedIdRestackCheck result` logs the counter line. Built from code, not yet run in game.

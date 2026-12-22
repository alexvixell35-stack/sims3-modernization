# 3700. Alchemy Station brews a potion with an ingredient missing (alchemyreserve, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `alchemyreserve` (tuning `kAlchemyReserve`), default ON: it fixes an EA bug
and restores what the recipe data asks for. Source `mods/ts3fixes/src/AlchemyReserve.cs`, check
`Fixes.AlchemyReserveCheck run|result` (`AlchemyReserveChecks.cs`).

## The bug

- [verified, decompiled `Sims3GameplayObjects`, `AlchemyStation+MixPotion.ShowMixPotionDialog`] the recipe dialog asks
  `AlchemyStation.FindAlchemyIngredient` once per line, each line on its own, and offers the recipe when every line finds
  some item. Nothing is reserved between lines.
- [verified, `MixPotion.Run`] Run asks again line by line, removes each item it found, and when a line finds nothing it
  just goes on: the success flag stays true and the potion is brewed with that line missing.
- [verified, `AlchemyRecipe` parser] every `Mushroom:` line parses to "Any" mushroom.
- [verified, recipe data] five recipes pair an "Any" line with a named ingredient the "Any" line also accepts:
  PotentSleepPotion (Mushroom + Red Toadstools), PotentEnlightenmentPotion (Mushroom + Red Toadstools), PotentBlissPotion
  (Ingredient Any + Red Toadstools), ZombifiedPotion and MagicPowerPotion (Mushroom + one named ingredient).
- So with one Red Toadstool and no other mushroom, the dialog offers PotentSleepPotion, the Mushroom line (first) takes the
  toadstool, the named line finds nothing, and one item makes the potion.
- Sibling in the same finder [verified, `Inventory.FindAlchemyIngredient`]: the "Any" and Mushroom branches skip an in-use
  stack but never an in-use item (the named branch tests the item), and the station drops a result that is on a use list
  (`InUse`) instead of looking for a free copy.
- Checked, not affected: `Recipe.BuildIngredientList` (cooking) works on copies and removes as it goes;
  `MagicCauldronRegency.IsInCauldronInventory` only feeds a random "needed items" list.

## Fix

Three method-body swaps, made only when the switch is on at load:

- `AlchemyStation.FindAlchemyIngredient(Sim, info)`: the lines of the info's recipe are filled together. Named lines go
  first, then "Any" lines; each line takes an item no earlier line took (Sim inventory first, then the family inventory,
  as EA), and an item on a use list is skipped rather than ending the search. The asked line's item is returned. The
  assignment is made when the recipe's first line is asked (the dialog and Run both ask in recipe order) and kept for its
  later lines, so Run, which removes each item before asking for the next line, takes the items of one assignment.
- `Inventory.FindAlchemyIngredient(info, checkInUse)`: EA's rules per branch, with the in-use item test in every branch.
- `MixPotion.ShowMixPotionDialog`: a picked recipe whose lines cannot all be filled is answered "Invalid", EA's own cancel
  value (Run exits before it takes anything). A backstop: with the station hook the dialog already shows such a recipe as
  missing an ingredient.

Gameplay change: a recipe whose lines share one item is now shown with the missing ingredient and is not brewed. This is
what the recipe data asks for (two lines, two items). Nothing else changes: recipes whose lines fill are brewed from the
same items EA picks, except that a named line now gets its item before an "Any" line can take it.

- Scope: all Sims (the player picks the recipe). No teleport, fake or save change. No player order is redirected: the
  player still picks; a pick EA would brew short is cancelled the way EA cancels a closed dialog.
- Cost: one pass over the Sim's and the family's stacks per recipe line, as EA; the dialog does this once per recipe.
- Unbounded worlds: per-interaction work on two inventories; nothing tied to world size.
- Overlap: no other ts3fixes hook on these methods. simler90's core mod does not touch them [verified, search of a local
  decompile of the mod, not committed].

## Counters

| Slot | Meaning |
|------|---------|
| 35800 | would: a recipe whose lines each find an item alone but cannot all be filled (switch off) |
| 35801 | fixed: the same case with the switch on (the short line reported missing) |
| 35802 | dialog picks refused (Run exits before taking anything) |
| 35803 | in-use items the inventory finder skipped |
| 35804 | errors |
| 35805 | joint checks run |

35806-35807 spare.

## Proof status

Forced repro `alchemyreserve-force`, queue `tools/harness/queues/force-alchemyreserve-1222.json`. The agent step
`alchemyreserve_force` keeps the household Sim's and the family's mushrooms aside, gives the Sim one Red Toadstool, makes an
Alchemy Station out of world and asks EA's station finder for both PotentSleepPotion lines in recipe order, off then on.
Off must show both lines answered with the one toadstool and `would` 35800 up; on must show the mushroom line empty, the
named line the toadstool and `fixed` 35801 up; errors 35804 at 0. Built from code, not yet run in game.

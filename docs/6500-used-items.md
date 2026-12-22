# 6500. Used-up items that stay in the save (fairydustdestroy, fairydustcheck, useditemleak, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/UsedItems.cs`, checks in `UsedItemsChecks.cs`. Each fix has
its own switch, all ON (EA bug fixes). Swaps are installed, with original stubs, only when on at load. No tuning value changes.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `fairydustdestroy` | `kFairyDustDestroy` | 54000 / 54001 / 54002 |
| `fairydustcheck` | `kFairyDustCheck` | 54003 / 54004 / 54005 |
| `useditemleak` | `kUsedItemLeak` | 54006 / 54007 / 54008 |

54009-54019 are spare. All code claims are [verified, decompiled].

## The shape

`Inventory.TryToRemove` and `RemoveByForce` only take an object out. `RemoveInternal` clears the inventory flag and calls
`World.AddObjectToScene`; the object stays at `OutOfWorld`, not in the world. A caller that used the object up must destroy it.
The callers below never do, so each use leaves an object nothing can reach, saved with the world.

## fairydustdestroy

Both fairy dust uses remove the jar and stop there. Fix: after EA's run, the jar that left the inventory is destroyed.

## fairydustcheck

Both uses ignore the result of `AddElement(FlightOfFelicity)`. The moodlet is refused for a pregnant Sim, a Sim that is aging up or
has an outfit pending, a Sim whose clothes cannot change, a baby or toddler (EA's moodlet data allows child and older), and under a
stronger transformation. The jar is lost all the same. "Use on Self" has no test, and the picker offers babies and toddlers.

Fix: the refusal tests of `BuffManager.AddBuff`, asked first.
- Use on Self is not in the menu for a Sim the moodlet refuses.
- The picker leaves those Sims out.
- A queued use does not start if the Sim changed since. If it changes during the animation, the jar goes back.

## useditemleak

| Method | Item |
|---|---|
| `NectarMaker.NectarFinishTask` | every ingredient of every batch |
| `SculptingStation.CreateSculpture.Run` | the scrap of a metal sculpture |
| `FutureTrashPile.CleanWithNanites.Run` | the nanite terrarium |
| `MarineLifeSurfaceSpawner.SurfaceAttack.Run` | the food a shark takes |
| `Urnstone.GhostToPlayableGhost` | the diploma |
| `SaunaClassic.SteamVeggies.Run` (Store) | the vegetables |
| `LemonadeStand.Purchase.Run` (Store) | the drink ingredient |

Fix: the candidates are listed before EA's method. After it, those that are not destroyed, in no inventory, not in the world and have
no parent are destroyed. EA's later reads (quality, rarity, the nectar skill's fruit list) are over by then.

## Checked and not built

- `PotOfGold` and `HarvestMoneyBag`: clean, the sold stack is destroyed a few lines later.
- `OccultWitch.OnRemoval` (hidden broom): belongs to the witch fixes (`witchcureclean` lead).
- Objects already orphaned in a save are not swept: nothing tells them from objects a script holds on purpose.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`: a real Use on Self by a household
Sim, EA's own test for a Sim the moodlet refuses, and a real metal sculpture that is cancelled once its scrap is used. Off must read
`verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. The other six methods of `useditemleak` share the
same code and are not forced.

Repro built, not yet run in game.

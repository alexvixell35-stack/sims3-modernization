# 2115. Omni Plant: the fed item is lost on Re-Feed and left behind when the plant goes away (`omnifedleak`)

Date: 2026-12-22. Status: built from decompiled code, NOT RUN in game. Switch `omnifedleak` (tuning `kOmniFedLeak`), default ON.
Source: `mods/ts3fixes/src/OmniFedLeak.cs`, check `OmniFedLeakChecks.cs`. Counters 27412-27415 (block `fixes-27400`).

## Cause [verified, decompiled OmniPlant, HarvestPlant, Plant]

An Omni Plant (World Adventures) keeps the item it was fed in the field `OmniPlant.FedObject`. `OmniPlant+DoFeed.Run` takes
the item out of the Sim's inventory, stores it in the field, sets its position to the plant's and removes it from the world.
The only code that destroys it is `OmniPlant.PostHarvest`.

1. Re-Feed. `Feed` is offered on any living Mature plant; when the plant is already fed only its name changes ("ReFeed").
   `DoFeed.Run` then assigns the new item over the old one. The first item is not destroyed and not given back: it stays
   out of the world, in no inventory, saved with the game. The player loses the book, fish or ingredient they fed first.
2. Plant removed. `OmniPlant` has no `Dispose`. `HarvestPlant.Dispose` removes its alarm and `Plant.Dispose` destroys the
   soil and the seed; neither touches `FedObject`. A fed plant that dies and is disposed of, or is sold, deleted in Build
   mode or bulldozed, leaves its fed item behind the same way.

Each case leaves one orphan object in the save for good.

## Fix

- After `DoFeed.Run` (also when a reset cuts the animation, because EA has replaced the field by then): if this run
  replaced `FedObject` and the old item exists, is not in the world and is in no inventory, it goes back to the Sim's
  inventory with EA's `Inventory.TryToAdd`; if the inventory refuses it, it is destroyed. The new item is never touched.
- Before `HarvestPlant.Dispose` on an `OmniPlant`: a `FedObject` that exists, is not in the world and is in no inventory is
  destroyed, as EA's `PostHarvest` does, and the field is cleared.

Nothing is blocked or redirected; the feed a player orders runs exactly as EA wrote it. The hooks are installed only when
the switch is on at load. It applies to every Sim and lot, the household included: cleaning up an item is not a teleport,
a fake, a route change or a save-format change.

Default ON: it restores what EA's own code does at harvest (the plant's fed item does not outlive its use) and gives the
player back an item EA's code drops.

## Not built

Lead: "a fed toy is `IDeletedIfOutOfWorldOnLoad`, the load pass destroys it, and the plant still counts as fed".
`LotManager`'s load pass destroys such an object only when its floor position is the out-of-world position. EA sets the
fed item's position to the plant's (`DoFeed.Run`, and again in `InternalOnSetRoomAndLevel`), which reads as EA guarding
against exactly that pass. Whether an object removed from the world still reports that position is native behaviour and
could not be confirmed from the managed code [inferred, not confirmed], so no code depends on it. The check's census line
counts fed plants whose fed item is destroyed, so a game run would show the case if it exists.

## Counters

| slot | meaning |
|---|---|
| 27412 | would: a leak seen with the runtime switch off (either site) |
| 27413 | re-feed: old fed item given back to the Sim or destroyed |
| 27414 | plant disposed: fed item destroyed with it |
| 27415 | errors |

## Forced repro

`omnifedleak-force` (tools/harness/repros.json), queue `tools/harness/queues/force-omnifedleak-1222.json`, agent step
`omnifedleak_force` (ForceOmniFedLeakHandlers.cs).

- Setup: a Mature Omni Plant 1.5 m in front of the selected Sim, made the way EA's own code makes a plant outside the Plant
  interaction (GardenSoil, Omni Plant seed, `Plant.CreatePlantFromSeed`, `SetGrowthState`), fed an apple with the three
  statements of `DoFeed.Run`.
- Dispose arm (the proof): EA's `Destroy` on the plant. Off: the apple still exists in no world and no inventory, would
  27412 up, `verdict: BROKEN`. On: the apple is destroyed with the plant, fixed dispose 27414 up, `verdict: FIXED`.
- Re-feed arm: a second fed plant and EA's own `DoFeed` queued on the Sim with a second apple. Off: the first apple is
  orphaned (BROKEN). On: it is back in the Sim's inventory (FIXED), fixed refeed 27413 up. The Sim has to walk to the plant,
  so this arm may report NOTRUN (plant spot not reachable); the queue's rules use the dispose arm only.
- The queue requires the `kOmniFedLeak` setting line, the off result line with would >= 1, the on result line with fixed
  dispose >= 1, and forbids errors.

In normal play the counters stay at 0 until a player re-feeds a plant before it grows (27413) or a fed plant is removed
(27414).

## Overlap

- `omniseedquality` (PR #1238) fixes the quality of rewarded Omni Plant seeds: a different path, no shared method.
- `Batch593Logic.cs` swaps `HarvestPlant.CreateHarvestablesLoop`; not touched here.
- NRaas ErrorTrap notes the `FedObject` field in a dereference list and does not remove it. simler90's core mod: no patch
  of `OmniPlant+DoFeed.Run` or `HarvestPlant.Dispose` found in the method diff.

## Larger or streamed worlds

No world-size assumption: the hooks act on one plant at the moment it is fed or disposed of.

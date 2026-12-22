# 5004: treehousetrait, the treehouse baby trait no longer needs a selected parent (2026-12-22)

Status: built from code, not yet run in game. Switch `treehousetrait` (tuning `kTreehouseTrait`), **default ON**
(restores EA intent). Counters 43640-43649. Files: `mods/ts3fixes/src/TreehouseTrait.cs`, `TreehouseTraitChecks.cs`,
agent step `treehousetrait_force`, repro `treehousetrait-force`, queue `tools/harness/queues/force-treehousetrait-1222.json`.

## Cause [verified, decompiled 1.67]

`Treehouse.TryForBaby.OnWooHooFinished` (Generations treehouses: Castle, Space, Club venue):

    ShouldImpregnate(...) && Pregnancy.Start(...) && (SelectedActor == Actor || SelectedActor == mLinkedActor)
      -> sting sound; pregnancy.SetForcedBabyTrait(random of Target.RandomPregnancyTraits)

The selected-Sim test belongs to the sound but also gates the trait. Every other forced-trait site sets it whoever is
selected: `Shower`, `HotTubBase`, `AllInOneBathroom`, the bed `WooHoo`, `LeafPile`. So an NPC couple, or a household
couple while another Sim is selected, gets a baby without the treehouse's trait.

## Fix

After EA's `OnWooHooFinished`: if it started a pregnancy (neither parent pregnant before, one now), neither parent is the
selected Sim (so EA set no trait) and no trait is forced yet, EA's own `SetForcedBabyTrait` is called with a random trait
from the treehouse's own `RandomPregnancyTraits`. The roll, its tuning and the sound stay EA's.

Overlap: not in simler90's UPDATE242 method diff.

## Counters

| slot | meaning |
|---|---|
| 43640 | trait set (on) |
| 43641 | would: runtime switch off |
| 43642 | errors |

## Proof status

Not run in game yet. Baseline saves have no treehouse, so the forced repro `treehousetrait-force` drives the part after
EA's roll. EA's `Pregnancy.Start` runs on an NPC couple; neither is selected, so EA's line sets no trait. Then the
hook's after-step (`Fixes.TreehouseTraitAfterStart`) runs with TreehouseCastle's trait list. Off: no forced trait, would +1,
BROKEN. On: a Castle trait forced, fixed +1, FIXED. Cleanup clears the pregnancy. The hook's own path (the
`OnWooHooFinished` swap) needs a treehouse lot; a run on such a save shows it in counter 43640.

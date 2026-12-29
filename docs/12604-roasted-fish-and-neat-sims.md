# 12604. Roasted fish and neat Sims (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2263a). Source `mods/ts3fixes/src/RoastTrash.cs`, checks in `RoastTrashChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. The method names came from the list in `docs/data/ilpatch-convert.csv`; the causes were read in EA's code and the fixes are our own.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `roastfish` | on | 120900-120902 |
| `trashtrauma` | on | 120903-120905 |

## roastfish

`FirePit.Roast.RunInternal` takes the food out of the inventory and calls `AddToWorld` on it. Other food is then parented to the skewer and goes with it. For a fish, `Skewer.AddItem` makes a `FishFilet`, parents that, and only notes the fish in it. After the meal `Cleanup` destroys the skewer: the filet goes, the fish does not. Nothing refers to it any more, and it is saved with the town. One object more for every fish roasted.

Fix: before EA's `Cleanup` every fish behind a filet is destroyed unless it lies in an inventory again, which is what a roast cancelled before the food was done does. Fish left behind earlier are not removed: they cannot be told from a fish somebody put down.

## trashtrauma

The moodlet Traumatized by Trash (a failed time travel, Into the Future) makes the Sim neat for its time. `OnAddition` does not ask whether the Sim is neat already; `OnRemoval` takes Neat away and gives back the trait it had replaced, if any. A Sim who was neat before loses the trait for good.

Fix: for a Sim who is neat already the noted trait is Neat itself, so EA's own `OnRemoval` gives it back. When travel adds the moodlet again, nothing is noted anew: Neat may be the moodlet's own then, and the first note is kept.

The moodlet draws the replaced trait with `TraitManager.GetRandomElement`, which can take a hidden one: `wildtraits` (docs/12603) repairs that.

## Result (solo-2263a, Sunset Valley, simler90's core)

| | off | on |
|---|---|---|
| `roastfish`: the roasted fish after the meal | still in the world | gone |
| `roastfish`: a fish given back by a cancelled roast | in the bag | in the bag |
| `trashtrauma`: a neat Sim after the moodlet, ten times | loses a trait | keeps all five |
| `trashtrauma`: another Sim after the moodlet, ten times | keeps all five | keeps all five |
| errors | 0 | 0 |

The checks set up the skewer as EA's code does and call its `Cleanup`, and give and take the moodlet through the game's `BuffManager`. Not tested: a whole roast at a fire pit, a real failed time travel, travel while the moodlet runs, and the game without simler90's core.

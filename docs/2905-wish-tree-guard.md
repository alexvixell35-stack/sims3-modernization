# 2905. Wish tree without a root stops a Sim's wish setup (wishtreeguard, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `wishtreeguard` (tuning `kWishTreeGuard`), default ON: a crash guard that changes
nothing with clean data. The hook goes in only when the switch is on at load (ApplyTuned). Source `mods/ts3fixes/src/WishTreeGuard.cs`,
check `Fixes.WishTreeGuardCheck run|result`. Lead T1 of the 2026-12-22 deep wish sweep. Docs 2900-2929 and counter slots
30400-30799 are the wishes/traits 12-22 wave's; this doc uses slots 30520-30529.

## 1. EA's code [verified, decompiled]

- `DreamsAndPromisesManager.ParseDreamTreeByKey` adds the tree to `sDreamTrees` first, then each `InstanceNode` through
  `ParseNodeInstance`, which returns null when the node's `PrototypeId` is not in `sNodePrimitves` (a pack not installed, a
  primitive a patch dropped, a third-party tree). A null node is not added. In the second pass `SetRoot` is called only for a node
  that exists, so a tree whose root did not parse keeps `mRootNodeId` 0 and `DreamTree.Root` (a `TryGetValue`) is null; its
  children are orphaned without a log line. `StartupTree.CreateRecursively` accepts a null root, so parsing goes on.
- `DreamTree.ActivateTreeForSim` calls `Root.CreateNode(s, null, activateListener: true)`: NullReferenceException.
- Its callers loop over every tree for one Sim: `DreamsAndPromisesManager.SetupForNewSim` (a new Sim, or a load with no active
  nodes) and the post-load fixup that re-activates changed trees. The exception leaves the loop, so every tree after the bad one
  is never set up for that Sim, and the lifetime-wish pick after the loop is skipped.
- Shipped data with all packs: 492 trees, 0 without a root (static scan of the DMTR resources, 2026-12-22). So this is latent for a
  full install and real for partial installs and tree mods.

## 2. Fix

Before EA's `ActivateTreeForSim`: a tree whose `Root` is null activates nothing (an empty list, the same answer EA gives for a
tree that does not apply to the Sim). A tree with a root runs EA's body untouched. All Sims (a crash guard; nothing is skipped
that EA could have run, nothing is faked or saved). Cost: one dictionary lookup per tree activation.

## 3. Not built, with the reason

The parse-time items of lead T1 (try-add on duplicate ids in `DreamTree.AddNode`, `ParseEquivalentNodes`,
`ParseSpecialValidityNodes`, a duplicate tree id on hot install in `ParseDreamTreeByKey`, the `checked((byte)...)` cast of
`NextDreamSelectionProbability` in the `DreamNodeInstance` constructor, `SetupMajorDreams`' null root, a count of dropped nodes)
all run inside `ParseDreamsAndPromises`, which the game calls from native code at app start (the only managed caller is the
`OnRefreshDreamsAndPromises` cheat). Whether ApplyTuned's swap goes in before that call cannot be shown from the code, and
`Fixes.Patch` refuses an already compiled target; a refused default-ON hook would show as a failed patch on every load. With
caching on, trees also come from `CacheManager` instead of the parser. Left as leads until the order is measured in game (a
`Compiled()` read of `ParseDreamTreeByKey` at ApplyTuned answers it).

## 4. Efficiency

No efficiency change: `ActivateTreeForSim` looks the root up once per tree activation (one dictionary lookup) and runs once per
tree per Sim setup; nothing there rescans or recomputes per tick.

## 5. Counters

| Slot | Meaning |
|------|---------|
| 30520 | rootless trees skipped (switch on) |
| 30521 | would (runtime switch off: EA's body ran and threw) |
| 30522 | errors (EA's body ran) |
| 30523-30529 | spare |

## 6. Proof status

Forced repro `wishtreeguard-force`, queue `tools/harness/queues/force-wishtreeguard-1222.json`. The agent step `wishtreeguard_force`
builds a tree with EA's public `DreamTree` constructor (base game, human, no nodes: what the parser leaves when the root's primitive
is missing; it is never added to EA's table) and calls EA's `ActivateTreeForSim` for the active Sim. Off: EA throws
NullReferenceException, would 30521 up; on: an empty list, fixed 30520 up; errors 30522 at 0. `WishTreeGuardCheck run` covers the
decision rows and counts rootless trees among the parsed ones (0 expected on a full install). Built from code, not yet run in game.

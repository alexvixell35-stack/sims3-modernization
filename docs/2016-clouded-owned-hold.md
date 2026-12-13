# 2016. Household-owned objects keep their lot in (`cloudedownedhold`)

2026-12-13, branch `feature/clouded-owned-hold-1213`, from preview `31018a672`. Built.
In-game check: `cloudedownedhold-check`, queue `coh-1213a`.

## The gap

Team rule: "household Sims, selected Sims and their things are never touched; unknown counts as household".

Two places ignored who owns an object.

**Re-cloud.** `RcObjectsRefusal` (CloudedRecloud.cs) refuses Sims, Sim-held objects, Sim inventories, objects in use and pinned types. It has no owner test.

**Census.** The census counts household-owned objects in (`CloudedCore.ForeignOwnedOut`: household-owned = counted, strict). So a household guitar, tent, easel or book left on a park went out with the park: destroyed by the drop, then made again at page-in [verified, code read].

**Born-lot hold.** `CldHeld` (CloudedBorn.cs) keeps a born lot in with the world only for:
- a household Sim;
- a Suitcase;
- a household vehicle.

Found by the 2026-12-13 split-pairs audit. Item 1 of its list: it breaks the rule outright.

## The fix (`CloudedOwnedHold.cs`)

`OhHousehold(g, lot)` is true when the object's EA owner lot (`GameObject.GetOwnerLot`, persisted, set at its first lot) meets all of these:
- it is not this lot;
- it has a household;
- that household is the active one, or the active household is unknown (then any household counts, per the rule).

Where it acts:
- **`RcObjectsRefusal`**: such an object refuses the re-cloud ("owned by a household lot"), after the `in use` test.
- **`CldHeld`**: such an object holds a born lot like a household vehicle does. The vehicle test is unchanged.

**Switch:** `cloudedownedhold` (`kCloudedOwnedHold`). Default ON as a clouding feature. It only narrows clouding: more lots stay in. Nothing is saved.

## Check

Repro `cloudedownedhold-check`:
1. It uses the load steps of `recloud-sv-move`: two Sunset Valley loads, the second a born game, every born lot filled.
2. `CloudedOwnedHoldCheck("probe")` finds a loaded lot the re-cloud pick accepts (`RcPickOk`), with a free object on it.
3. It gives the object the household home as owner lot and asks the pick again.
4. It puts the owner lot back and asks once more.

Nothing is re-clouded. Expected: `after=object <id>: owned by a household lot restored=ok`.

Test side effect: `SetOwnerLot` also sets the owner of objects slotted on the picked one. The restore gives them the picked object's old owner. That only matters on the harness copy of the save.

## Not covered

From the same audit, in order:
- Live NPC deep references past `CiWalkHits` depth 4 (buffs, inventory).
- Library books (`Book.mMyShelf`).
- `UniqueObject` spawner caches.
- Fishing from outside the lot edge.

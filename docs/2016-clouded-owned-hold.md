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

## Part 2: things the owner lot does not show (`CloudedHouseholdMade.cs`)

Made on the lot, put down by a household without a home, or put into a container of the lot: EA names the lot itself as owner. Those
things are remembered by object id and go to the played sidecar right after EA's write (in the `LoadSaveManager.SaveGame` hook, so also for a save that was only queued), with a mark of the saved `.nhd` (its bytes). Only a load
of that same file has a whole record; else every carriable thing of unknown origin holds its lot. A travel save writes no save file, so
the stored list stays. The `Sim.OnLotChangedEvent` handler is attached only when EA's field carries no `PersistableStatic`; the line
`ownedhold: record ... handler=` says which. Not run in the game yet. Details: `docs/handoff/dalexlol-clouding-prs-1214.md`.

## Census of what holds (`census`, 2026-12-14)

`OhHousehold` returns the reason a thing holds its lot (`CloudedCore.kOwn*`, first in its order): `grave`, `recorded`, `unknown-origin`,
`no-owner`, `household-owner`, `empty-or-bought-home`; `none` = it does not hold. The reasons only name the answer: `OwnedReason` holds
exactly when `OwnedHold` does (all 128 inputs in the self-check), so household and unknown owners stay held. Both callers hold on any reason.

Test op `reflect_call Ts3Fixes.Fixes.CloudedOwnedHoldCheck("census")` reads the current world with the take-out's own test (every
thing on the lot and inside things; a visited lot is settled first, as the take-out does) and prints, one line each, no object ids:
a head line (`on`, `record whole`, `stored`, `failed`), then `lots` (other households' and community lots), `community lots`,
`lots out` (clouded), `lots held ... community=`, `lots whole` (in, no household thing), and `reason <name> lots=` per reason (a lot
counts once per reason it has). The lines also go to ts3native.log. Purpose: if the held lots are nearly all community lots, narrow
the rule afterwards. Self-check: `tools/selftest/householdexempt` (a case and a mutant per reason, census wiring). Not compiled here.

## Not covered

From the same audit, in order:
- Live NPC deep references past `CiWalkHits` depth 4 (buffs, inventory).
- Library books (`Book.mMyShelf`).
- `UniqueObject` spawner caches.
- Fishing from outside the lot edge.

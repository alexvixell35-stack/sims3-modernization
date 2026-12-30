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

## Part 3: the household's leftovers (`cloudedleftovers`, 2026-12-24, branch `feature/household-leftovers-1224`)

Approved by Rodney 2026-12-24. Built, **not run in game**. Default ON (`Instantiator.kCloudedLeftovers`).

- Switch off: the hold, the record and the sidecar write of parts 1-2 (unknown counts as household).
- Switch on: only household-owned things hold a lot (`CloudedLeftoversCore.Who`): its grave; owner lot = the active household's home or deeded
  property; or taken out of its inventory. Unknown and other things page out with the lot, unchanged.
- At the take-out's last owner test (`CloudedLeftovers.cs`), all or nothing per lot: things owned by the home or a deeded property go to
  the family inventory; `TrashPile` and spoiled or finished food are deleted. Grave, vehicle, plant, a thing holding something or with
  something on it, in use, in an inventory, or known only by the taken record: stays, and so does the lot. Then that attempt is refused
  "(retry)"; one message per lot per session names what was returned.

Static review: diff read against this section (act only at write = true; returns verified in the inventory before any delete).
Pre-mortem: (1) `TryToAdd` that returns false leaving the object unparented [inferred it stays]; (2) a later gate (`RhRecloudGate`,
`CiOutGate`) refuses the retry, so things were returned and the lot still stays; (3) `CoHolds` scans all lot objects per held thing
(cost not measured); (4) without a whole sidecar record most things are unknown and now leave with the lot: unchanged after page-in and
save/reload is what the queue tests.

Selftests: `cloudedleftovers` 42/0, mutants 36/0 [verified]. A take made while the active household is unknown is kept as household 0 = ours (memory only). Queue `tools/harness/queues/household-leftovers-1224.json` (repro
`cloudedleftovers-sv`), not armed. Not covered in game: delete path, books, spoiled food.

### Test hook: forcing a thing of unknown owner (2026-12-27, branch `bugfix/cloudedleftovers-unknown-1227`)

`CloudedOwnedHoldCheck("unknown")` (`OhPickUnknown`, `CloudedOwnedHold.cs`) is a test-only op. rerun1 failed at step 22: on a
freshly loaded world nothing qualified as unknown (the sidecar record is whole and ownerless things are skipped). The hook now marks
one lot-owned thing as made, so it counts as unknown. It changes no hold, take-out or page-out rule.

Game run 2026-12-26 (queue `household-leftovers-rerun2-1227`, job `sv-cloudedleftovers`, build 6282f2bc60, Sunset Valley):
PASS [verified], [results](data/results/2026-12-26-queue-household-leftovers-rerun2-1227.md). The household guitar went to the
family inventory and the park then paged out; the unknown-owner thing (the test hook's case) kept its id and owner after page-in
and after save and reload; the guitar was still in the family inventory after the reload. Correctness only, timing invalid. Not run
in game: the delete path (trash, spoiled food), books, and a thing that is unknown without the hook.

Static review: the mark is written only from this check op, which normal play does not call; it picks only a lot the re-cloud pick
accepts and a thing owned by that lot.
Pre-mortem: (1) the mark is kept in memory for the rest of the session, so that thing counts as made after the test; with
`cloudedleftovers` off, `HmRecorded` also counts it, so `HmSave` (`CloudedHouseholdMade.cs`) writes it to the sidecar record, which
outlives the session; that errs toward holding the lot and loses nothing; (2) a marked
thing is not the same as a naturally unknown one, so a pass shows how unknown things are handled, not how they arise; (3) no lot may
offer such a thing, and the op then answers `ownedhold: none unknown`.

# 2015. Page-in objects for mods' kBoughtObject listeners (`cloudedmodbought`)

2026-12-13, branch `feature/clouded-mod-bought-1213`, stacked on `feature/clouded-lot-events-1213` (docs/2014). Built.
In-game check: `cloudedmodbought-check`, queue `cmb-1213a`.

## The gap

Many script mods add their interactions on two paths:
- a world-load walk over every object of a type;
- an EventTracker listener for `kBoughtObject`, for objects the player buys later.

A clouded lot is out during the walk. A page-in raises no `kBoughtObject`. In EA's code the only senders are build/buy
purchases (`GameObject` new-purchase loop, one event per household Sim) and `ShoppingRabbitHole` [verified,
decompiled]. So a paged-in lot's objects come back without those mods' interactions.

`CloudedModPlaced` (docs/376 §11.12) covers `World.OnObjectPlacedInLot` subscribers only. It does not raise
`kBoughtObject`, despite its header's wording [verified: the file calls only that event's invocation list].

Static audit of 2026-12-13 (one player's 295 mod assemblies, decompiled) found these mods using only the listener path:
- PutAwayBooks, Bookshelf (body read: it dedups itself);
- FloTheory_DinnerTogether;
- HaveCoffeeWithMe;
- Savanita Pregnancy / Baby / Toddler interactions;
- spherefish_OneWithNature;
- CherryTS3_ToddlerInteractions;
- ani_TheWoodcuttersTree (fireplace);
- Twinsimming_New_Scholarships.

The listeners are [verified]. What each body does is [inferred], except PutAwayBooks.

## The fix (`CloudedModBought.cs`)

**Before `CbFinish`**, `CmbNote` keeps a re-clouded lot's dropped ids. `RcFinish` forgets them inside `CbFinish`.

**After `CbFinish`**, `CmbQueue` lists the objects the page-in created, with their container inventories, Sims left out:
- a born lot: every object;
- a re-clouded lot: only the dropped ids. An object kept through the page-out was seen before, so it is never shown twice (`skipped-kept=`).

**Each clouded tick**, `CmbStep` hands each listed object once to the `kBoughtObject` listeners whose code is in a mod assembly:
- The filter is `CloudedModPlacedCore.IsModSubscriber`: not EA, not ours, not the harness agent.
- The event is `new Event(kBoughtObject, Sim.ActiveActor, obj)`, as EA's first purchase call.
- A listener keyed to one Sim hears only that Sim, as in EA's `ProcessEvent`.
- `EventTracker.SendEvent` is not used: it would run EA's listeners, and opportunities, wishes and collections would count the objects as bought.
- Budget and household rule are the same as CloudedModPlaced (`CloudedModPlacedCore.Take`, `MpAtOnce`).
- No active Sim (unknown scope): the lot waits.

**Safety:**
- Each call has its own try/catch. Throws are counted, and the first thrower is logged.
- A listener that answers `ListenerAction.Remove` is removed, as EA does.
- The listener list is a copy, so a listener may add or remove listeners while it runs.
- Memory only, nothing saved, no Sim touched.

**Switch:** `cloudedmodbought` (`kCloudedModBought`). Default ON as a clouding feature; needs `cloudedborn`.

**Lines:**
- once: `cloudedmodbought: listeners n= [...]`
- per lot: `cloudedmodbought: done lot= objects= skipped-kept= listeners= calls= mode= ticks= ms-max= throws= [first-throw=]`

No counters: the contributor ranges are full.

## Risks

- **A mod whose `kBoughtObject` handler does purchase-only work** (charges, notices) would do it for paged objects. None was seen in the audit, but only PutAwayBooks' body was read. Turning the switch off is the escape.
- **Duplicates:** a mod without its own duplicate check gets one call per page-in of a re-created object. That is the same as one purchase, and the object is new, so it has no earlier copy of the interaction.

## Check

Repro `cloudedmodbought-check` uses the steps of `cloudedlotevents-check`. A counting listener (`CloudedModBoughtCheck("arm")`) stands in for a mod.

| Stage | Expected status |
|---|---|
| born fill | `calls>=1 objects>=1 dup=0` |
| after a drop | `calls=0` |
| after `recloud-in` | `calls>=1 dup=0` |

## Not covered (same audit)

**D2: mods that re-add on `LotManager.ExitingBuildBuyMode` per lot:**
- AniNoFridgeShopping
- icarusallsorts Bartending / EatOutsideRestaurant / MakeHotBeverages / AutonomousFunInTheSun
- TheRandomizerBase caches

These need an allowlisted build/buy replay.

**D3: mods with a world-load walk only:**
- AutoPayBills
- wexxamsims.SupernaturalSeasons
- Twinsimming_School_Expulsion
- TheRandomizerBase CityHall / Hospital

**Type B mods that act on absence:**
- NRaas Overwatch `RepairImaginaryFriends` (a second doll for a friend whose doll is on an unloaded lot)
- ani_TheWoodcuttersTree `SpawnTree` (counts trees world-wide)
- LibraryAddDoors / StudentUnionAddDoor (University only)

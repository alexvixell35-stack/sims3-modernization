# 394. Clouded NPC houseboats while they sail: moving imposter, port reservation, saves (2026-12-08, design only)

Design only (Rodney 2026-12-08: "We design it now but don't implement it"). Nothing was built or run for this doc. The evidence is static:
the decompiled Steam 1.67 script DLLs (`game-copy/decompiled`, local only) and capstone reads of `game-copy/Bin/TS3W.exe`. EA 1.69
was not checked. It builds on docs/370 §44 (houseboat units), §30 (hull pins), §42 (UnloadDesim), docs/248 §10 (unseen boat
shortcut, houseboat starts), docs/853 (gangway rescue), docs/382 (clouded lot imposters, veto `0xAE6080`), docs/44 §6 (EA imposter
builder), Boundless Atlas `docs/021` (imposter show path), docs/100 §1 item 7 and §8 (houseboat lots in routing space), docs/345 /
docs/355 / docs/900 (far-Sim). Ledger: docs/51 §749.

**Revision r2 (2026-12-08, Rodney's decisions):** the real hull pages out too (no live hull while sailing). The visual is one
imposter of the whole houseboat (hull plus its lot) that moves along a recorded water route, built from EA's own models and
resources only (no CC from others). Residents stay far-Simmed "at home" for the whole trip, the unit never pages in mid-trip,
port-to-port paths are recorded once per world into our own data file, and arrival is a clouded docked unit at the destination
through a memory-only pairing override. r1's recommendation B0 ("the real hull sails, only the lot pages out") is now a rejected
alternative (§2.5).

## 0. Answer

- **Verdict: HARD. Park it for the next release candidate** (§13). The visual needs a small piece of new native scene-graph code
  (ours, not Apex's: §2.4), and arrival adds new EA state (a hull whose dock is not the one its world-file layer names, §3.4). It
  also stands on docs/370 §44 / §42 / §55, which are built but have never run.
- **How EA makes lot imposters [verified]:** per lot, not per world tile. EA renders each lot's own objects into a texture and a
  low-poly lot model at runtime (`LotImposter_Build 0xADAF60`, `LotLODCreator_* 0xADA460`-`0xADFE70`) and stores the result in
  the world package or the save, keyed by lot id. Houseboat lots get theirs at creation (`World_CreateHouseboatLot` calls
  `Lot_RebuildWorldImposter 0xAB2A90`) and again at each save when dirty. Every lot with a renderer keeps its imposter resident
  (docs/382 §3).
- **Recommended imposter path: (a) EA's own houseboat-lot imposter plus EA's own hull model, drawn as one unit under one scene
  node that we move per frame along the recorded waypoints** (§2.3). Both parts are already EA resources: the lot imposter is
  resident (about 0 MB extra) and the hull model is the hull's own EA model. We create no game object and write nothing to a save.
  Runtime bake (b) would bake hull geometry into a resource EA then saves (mod data in saves) and needs changes inside EA's imposter
  builder. Offline bake (c) needs an out-of-game renderer for EA models and ships EA-derived art. Both are rejected (§2.3).
- **Can an imposter move? Yes [verified chain, effect inferred]:** the imposter's scene objects hang under the lot renderer's node
  `+0x264` (`0xAD9B60` adds them through `0x6E84B0`). For a houseboat lot EA re-parents that node, plus `+0x268`, `+0x26C` and the
  node list `+0x278..`, under a holder node `+0x2A0` that a constraint `+0x2A4` binds to the hull's scene object
  (`LotRenderer_HouseboatAttachment 0xAE3CD0`, re-called each update from `0xAEA20F`). With no hull, `0xAE3CD0` returns early at
  `0xAE3D28` because the scene-object lookup fails. So we cannot feed a position "where EA reads the hull position": EA reads a scene
  object, not a position. We have to drive the holder node's transform ourselves on the main thread (§2.4, I-749-8).
- **Reservation:** loaded destination = EA's exact order (`SetPortGangway` on the live gangway). Clouded destination = our memory
  table, written at departure (§3).
- **Saves:** unseen trip = finish it (unit docked at the destination, EA's normal state saved). Seen trip = open question (§6, §12).

## 1. EA's houseboat model (Steam 1.67) [verified, decompiled unless marked]

| Fact | Where |
|---|---|
| The hull is `Houseboat` (`ICanExistNotOnLot`, `IHasWorldBuilderData`, `IBoat`). Its fields: `mHouseboatLotId`, `mPortGangwayId`, `mDriver`, `mStatus` (`Docked` / `Routing` / `StationaryAtSea`), `mAutopilotRoutes`, `mSafeToMoveTime` | `Houseboat.cs:28`, `:1197-1230` |
| NPC port move: an alarm on the hull, `NeverPersisted`, added in `OnStartup`, is `NpcMovePortCallback`. It returns for an active household. With probability `kNpcMovePortDailyChance` (0.15) it picks a random young-adult-or-older household Sim **on the boat lot** and pushes `MoveToPort(GetRandomValidPortForHousehold)`. If the dice fail and the boat is `StationaryAtSea`, it pushes `ReturnToPort`. Next check at 8-20 h on another day | `:1329`, `:2153-2226` |
| `PushSimToMoveHouseboatToPort` queues `Helm.MoveToPort` on the preferred helm of the Sim's `LotHome` (priority `NonCriticalNPCBehavior`, `AddNextIfPossible`) | `:1860-1870` |
| `MoveToPort.Run`: `LeavePort(Actor)` if docked, then `SetPortGangway(destination gangway)`, then `ReturnToPort` as a continuation | `Helm.cs:516-553` |
| `ReturnToPort(driver)`: route to the gangway's lead slot, `EnableDockingFootprint` (pushes Sims off), back into the docking slot, `SetDocked` | `Houseboat.cs:1663-1708` |
| `SetPortGangway` unsets the old gangway's back-reference and sets the new one without any check. `Gangway.SetHouseboat` just writes `mHouseboatId` | `Houseboat.cs:1978-1993`, `Gangway.cs:78`, `:203-206` |
| **Disposing the hull deletes its houseboat lot** (`DetachAndDestroyHouseboatLot` -> `World.DeleteHouseboatLot`) | `Houseboat.cs:1388-1396`, `:1902-1910` |
| EA's own houseboat teleport precedent: `DEBUG_Teleport` moves the active houseboat and turns `Docked` into `StationaryAtSea` | `:889-930` |
| The lot is parented by object id: `Lot.ParentToHouseboat` -> `World.ParentLotToHouseboat(lotId, hullId)`, re-applied in `Lot.PostWorldLoad` from the saved `mHouseboatParent` | `Lot.cs:9544-9556`, `:3979-3983` |
| The hull is not an object of its houseboat lot (`ICanExistNotOnLot`; Sims test `LotCurrent.LotId != GetHouseboatLotId()` to route onto it) | `Houseboat.cs:98`, `:2088` |
| Route sampling exists: `Route.GetRouteLength()` and `GetPointAtDistanceOnRoute(dist, ref tangent, ref node)`. No script tunable sets houseboat speed: it comes from the walk style `HouseboatObjectWalk` / `HouseboatObjectRun` (`GetBoatWalkStyle`) | `ScriptCore/Route.cs:1288`, `:1305`; `Houseboat.cs:1489-1496` |

Native [verified, capstone]: `IC_World_ParentLotToHouseboatImpl 0x7888B0` -> `Lot_SetHouseboatParent 0xAB9C40` (boat id `Lot+0x460/+0x464`,
flag `+0x444`, display offsets `+0x470..+0x4AC`), `Lot_GetHouseboatDisplayTransform 0xAB33F0` (17 direct callers) (docs/100 §8).

## 2. The moving visual

### 2.1 EA's lot imposters: source and scope [verified unless marked]

- **Per lot, built at runtime, stored as resources.** `LotImposter_Build 0xADAF60` runs a main-thread job (`LotImposterJob_Step
  0xADAE50`) that renders the lot's objects into a render target (`LotLODCreator_Render 0xADA460`, `_CreateRTT 0xADDEA0`) and
  builds the lot model and textures (`_BuildImposterModel 0xADFE70`: `imposterTexture`, `...AOandSI`, `...Water`) (docs/44 §6).
  For an inactive lot it copies the lot's own object id list first.
- **Stored by lot id:** the show path `0xAD9F80` builds its keys from the lot id at `imposter+0x30/+0x34` with lot model type
  `0x01661233` (plus pond and holiday-light models) and asks the resource manager (`0x4AFD20`, vtable `+0x44`) (`0xAD9FE3`-`0xADA04F`).
  World lots ship it in the world file; a save holds rebuilt ones (`Lot_Save 0xACB8A0` -> `Lot_BuildImposter 0xAE0540`, gate
  `0xAD9730` copies an unchanged lot, Atlas 021 §3).
- **Houseboat lots:** `World_CreateHouseboatLot` calls `Lot_RebuildWorldImposter 0xAB2A90` (docs/44 §6), so EA bakes a houseboat
  lot's imposter when it creates the lot and again at a save when it is dirty. The bake covers the lot's objects only; the hull is
  not one of them (§1 row) [inferred: the builder's list is the lot's own object list, I-749-9].
- **Resident:** every lot with a renderer holds its imposter for the session, 0.33-0.41 MB mean (docs/382 §3, Atlas 021 §4).
- **Our clouded visual:** the veto on `LotRenderer_SetRequest 0xAE6080` keeps a clouded lot on its stored imposter (docs/382 §8,
  `[Clouded] ImposterVeto`, built, not run).

### 2.2 How a houseboat lot's imposter reaches the hull [verified, capstone]

1. `0xAD9F80` creates up to three scene objects of `0x2D0` bytes (`0x4E3FB0`, constructor `0x6F5B40`) at `imposter+0x8/+0xC/+0x10`,
   sets each one's transform from renderer `+0x1F0` (`0xAD9CE0`, vtable `+0x20`), then `0xAD9B60` adds every object that has no
   parent yet (`obj+0x30 == 0`) under renderer node `+0x264` through `0x6E84B0` (`0xAD9B74`, `0xAD9B8F`). The renderer is
   `imposter+0x28` [inferred: consistent with the node it reads]. This closes r1's I-749-1 on the static side.
2. `LotRenderer_HouseboatAttachment 0xAE3CD0` returns unless flag `+0x3D5` and boat id `+0x2A8/+0x2AC` are set (`0xAE3CE1`-`0xAE3CFA`)
   and the boat's scene object is found (`SceneObjMgr_GetGlobal 0x6FDE10`, `SceneObjMgr_FindObjectPtr 0x6FE3B0`, `0xAE3D28`).
3. It then makes a holder node `+0x2A0` (`0x50` bytes, constructor `0xA44320`) and a constraint `+0x2A4` (`0x220` bytes, constructor
   `0xA44230`, its `+0x210` = node `+0x264`), binds the constraint to the boat's scene object through `0x6FC860` (mode 2 with index
   `+0x2F0` when it is >= 0, else mode 4), links holder, constraint and the offset transform `+0x2B0` (`0xA443D0`), and re-parents
   nodes `+0x264`, `+0x268`, `+0x26C` and every node in the list `+0x278..+0x288` under the holder (`0x6FAA90`, `0xAE3F25`-`0xAE3FAD`).
4. The per-update call at `0xAEA20F` repeats this, so the lot follows the hull every frame. With the hull gone, the lookup fails and
   nothing moves. Apex's source notes that a scene node's destructor (`0x6FD930`) detaches its children through `0x6FC860`
   [Apex source comment, `docs/data/apex-address-map.json`]; what the holder shows after its hull's scene object dies is not read
   (I-749-11).

### 2.3 Options for "one baked imposter of the whole houseboat"

| | (a) EA lot imposter + EA hull model, one moved node (recommended) | (b) runtime bake from the live unit before page-out | (c) offline bake per houseboat lot |
|---|---|---|---|
| Deck | EA's stored houseboat-lot imposter, already resident (§2.1) | EA's builder, with the hull id added to its object list | rendered outside the game from the world file |
| Hull | the hull's own EA model, shown by one EA scene model object (`0x2D0` object as `0xAD9F80` makes, model by resource key) with no game object behind it [inferred, I-749-10] | baked into the imposter textures | baked |
| Fidelity | real hull mesh, deck from the last bake (no deck animation, no Sims on deck) | one projected box: hull sides below deck level likely poor [inferred: the lot model is built over the lot footprint] | as (b), offline |
| Save | nothing ours is a game object or a resource; nothing reaches the save | the hull-baked imposter is a lot resource that `Lot_Save` writes: **mod data in saves**, and a look EA never produces | our shipped package; not in the save |
| Work | native, ours: holder node + one model object + a per-frame transform (§2.4) | native, inside EA's builder job (`0xADAB00` object list, projection bounds) plus a save-time strip | a new offline renderer for EA models and shipping EA-derived art |
| Memory | about 0 MB for the deck; one hull model per sailing boat (its EA model, loaded while the hull was live anyway) | ~0.4 MB per boat | ~0.4 MB per boat, on disk |
| Verdict | **take** | rejected (save data, builder surgery) | rejected (tool cost, licensing) |

### 2.4 Driving the transform with no hull (option a)

- EA cannot be fed a position at `0xAE3CD0`: it reads a scene object by id (§2.2 step 2). Feeding the lot's display transform
  (`Lot_GetHouseboatDisplayTransform 0xAB33F0`) is not enough either, because the renderer's nodes take their placement from the
  holder, not from the lot record [inferred from §2.2 step 3].
- **Design (`HbSailVisual`, native, main thread):** at page-out of a sailing (or docked, §2.6) unit: clear the renderer's houseboat
  flag `+0x3D5` so `0xAE3CD0` stops touching the nodes, create our own holder of EA's class (`0xA44320`, as `0xAE3CD0` does),
  re-parent `+0x264` / `+0x268` / `+0x26C` / the `+0x278` list under it (`0x6FAA90`), and add one `0x2D0` model object with the
  hull's model under it. Each frame, set the holder's transform from the trip record (waypoint index, fraction, heading) through the
  node's transform call (vtable `+0x20`, as `0xAD9CE0` uses it) [inferred role, I-749-8]. At page-in: remove our model object,
  restore the flag and let EA's attachment re-parent the nodes to the real hull.
- **Ownership:** EA's in-process scene graph, the same layer as our imposter veto (`0xAE6080`, `clouded.cpp`). It is not the D3D9
  device or the bridge, so it is ours; **no Apex PR**. Apex hooks none of `0xAD9F80`, `0xAD9B60`, `0xAE3CD0`, `0xAE54B0`, `0xAEA20F`,
  `0x6FAA90`, `0x6FC860` (`docs/68`, `docs/data/apex-sites.csv`; `apex-address-map.json` names `0x6FC860` only as a reference)
  [verified, grep]. We call EA functions; we patch none of them, so there are no bytes to overwrite.
- **Thread:** all of it on the main thread (renderer update), fed by a sim-thread trip record through a seqlock (as the veto's push).

### 2.5 Rejected alternatives

- **r1 B0, "the real hull sails, the lot pages out":** dropped by Rodney's decision. Reason: EA deletes the houseboat lot when it
  disposes the hull (`Houseboat.cs:1392`), so a live hull over a paged-out lot is a new EA state that any hull destroy path turns
  into a lost lot; and the live hull keeps its object, footprint and routing for the whole trip.
- **r1 A2 (move the imposter, no hull mesh):** a deck floating with no hull. Option (a) is A2 plus the hull model.
- **r1 B1 (a fake proxy game object that EA routes):** an extra script object that must leave every save, and in practice a second
  `Houseboat`.

### 2.6 Docked clouded units have no boat visual today [inferred, I-749-7]

A clouded §44 unit pages out the hull with the dock (the hull is a product of the dock's layer, docs/370 §44.1). With no hull,
`0xAE3CD0` cannot place the houseboat lot, so its imposter stays at the off-map slot; the dock lot's imposter is very likely
without the hull (vanilla would otherwise show a ghost hull at an inactive dock after a boat leaves). So a clouded docked houseboat
most likely shows no boat at all. `HbSailVisual` fixes that with the same node: a docked clouded unit is a trip with one waypoint.

## 3. (a) Port occupancy and reservation

### 3.1 How EA marks a port taken [verified]
- Taken = the dock lot's first `Gangway` (`Lot.GetGangway`, `Lot.cs:9577`) has `mHouseboatId` set. There are no docking-slot
  reservations: `EnableDockingFootprint` only pushes Sims while a hull moves in or out (`Gangway.cs:213-231`).
- A port with no live `Gangway` object (a clouded dock) reads as **not unoccupied**, so nobody lists it (docs/370 §44.1).

### 3.2 Vanilla: two boats, one port [verified code path, frequency inferred, I-749-2]
`MoveToPort.Definition.Test` checks `IsUnoccupiedPortLot` (`Helm.cs:493`), but `Run` writes the reservation only after
`LeavePort` (`Helm.cs:545-547`), which yields. A second NPC boat tested in that window passes the same test, and the last
`SetPortGangway` wins. This is an EA bug window, not a design input.

### 3.3 Our reservation (Rodney 12-08)
- **Destination loaded:** EA's exact order at departure: the old gangway is released and `SetPortGangway(dest)` writes the live
  destination gangway, as `MoveToPort.Run` does, before the hull pages out. Every lister then sees vanilla results.
- **Destination clouded:** a memory-only table `port lot -> unit`, written at departure. EA's listers already skip a clouded port
  (no live gangway); ours (far-Sim picks, the move dialog after `CbPageAll`) treat a reserved port as taken. Cleared at world load
  and quit; never saved.
- The household sees no difference: while it lives on or stands on a houseboat every port stays loaded (docs/370 §44.2), and the
  move dialog pages ports in first (`CbPageAll`), which must apply pending arrivals before it lists them (T8).

### 3.4 Arrival: memory-only pairing override [design; EA-state risk]
- §44 pairs hull and dock from the world file: the hull is a product of the origin dock's layer [docs/370 §44.1]. After a trip,
  the origin dock's layer would bring the hull back at the origin on page-in, and the destination dock's layer has no hull.
- Override (memory only): `hull id -> destination gangway`. Applied at page-in of either the destination unit or the origin dock:
  page in the origin dock's hull product together with the destination unit, then put the hull at the destination docking slot
  (EA's `DEBUG_Teleport` precedent), `SetPortGangway(dest)`, `SetDocked`, and re-parent the lot (`ParentToHouseboat`). The unit is
  then destination dock + hull + houseboat lot; the origin dock becomes a unit of 1.
- Before every save the override must be applied (unseen) so EA saves its own state (§6). [inferred, I-749-12] §44's world-file
  pairing is already wrong for any save where a boat moved port in vanilla play; that needs the same fix (pair from the live
  hull's `mPortGangwayId` at load) and is a prerequisite.

## 4. (b) Path and ETA

- **Recorded once per world** (Rodney 12-08): a harness step in one live IP session plans a route for each hull size class
  between every pair of ports (10 docks: 90 ordered pairs x 3 sizes) without sailing, samples it every few metres with
  `GetPointAtDistanceOnRoute` (`ScriptCore/Route.cs:1305`) and writes waypoints, length (`:1288`) and docking slot pose to our data
  file (`data/hbsail-routes-<world>.json`, shipped with ts3fixes, never in a save). The same session times one real trip per
  speed (I-749-6) to set metres per sim-minute.
- **ETA** = path length / recorded speed + a fixed leave and dock time. The imposter's position at sim time t is the sampled
  point at distance `speed x (t - start)`, heading from the tangent. Accuracy is enough for unseen boats (far-Sim is plausible).
- A pair with no recorded path (other world, new port) refuses the trip; EA's vanilla path runs.

## 5. (c) No page-in mid-trip

- **Rule (Rodney 12-08):** the unit stays clouded until it docks; the camera only ever sees the moving imposter.
- The houseboat lot never moves in routing space (off-map 72 m slot, `WorldManager_FindHouseboatLotSlot 0xC6ACB0`, docs/100 §8)
  and camera scoring sees its slot, not its display position [inferred, I-749-5], so the camera does not activate it mid-trip.
- **A household Sim targets the boat mid-trip** (visit, call): the gate refuses trips while any household target exists, but one
  can start mid-trip. Then the trip completes at once (unit docked at the destination, §3.4), and the normal page-in follows at the
  destination. If the moving imposter is on screen, that is a visible snap: same open question as the seen save (§12 Q1).

## 6. (d) Saves (no mod data in saves)

| State at the save | Action before EA writes | Result |
|---|---|---|
| Trip, imposter unseen | finish the trip: apply the arrival override (§3.4) with the unit paged in hidden, save, re-cloud after the save | EA state equals a finished vanilla trip |
| Trip, imposter seen | **open question (§12 Q1):** visible snap / delay the save until it docks / revert to the origin | - |
| Docked clouded unit with an applied-in-memory arrival | as the unseen trip row (the hull is placed at the slot where our imposter already shows it, so it is not a visible change) | EA state |
| Reservation table, trip records | memory only | nothing saved |

The household is never part of a trip (§7), so its save results are vanilla.

## 7. (e) Gates

A trip starts in our mode only if **all** of these hold. Otherwise EA runs its vanilla `MoveToPort` and the unit stays or pages loaded.
- The houseboat lot's household is not active, not of unknown scope (`HhExempt`, `Fixes.HouseholdExempt`), and none of its members
  is selectable or selected.
- No household, selected or unknown-scope Sim is on the houseboat lot, on the source or destination dock lot, or heading to any of
  them (unreadable = refuse, as docs/382 §8 `ClImpWhy`). No odd Sim on board (docs/370 §42.1 D7 `UdOdd`), no de-sim in flight.
- Hull, source dock and destination dock are unseen at the start (15 m hull test of docs/248 §10, `TownieUnseen` for the lots).
- A recorded path exists for (source, destination, size class).
- The game is live: not paused, not in CAS, Build/Buy, Edit Town, travel or a menu.
- **HouseholdToo never applies** (the unit page-out, the far-home residents and the arrival placement are fakes/teleports).
- Switch needs `kCloudedBorn`, `kCloudedHouseboats`, `kCloudedDesimStub` and `[Clouded] ImposterVeto`. Off: everything stays vanilla.

## 8. (f) Far-Sim interface (Dalexlol's track; docs/900 FX-1 surface not built)

| Direction | What |
|---|---|
| We give | trip start and arrival events: household id, hull id, houseboat lot id, from/to port lot ids, start sim time, ETA. Residents stay `FarHome` on the boat for the whole trip (Rodney 12-08: no travelling state) |
| We take | for clouded docked units (no hull, so no EA alarm: it is on the hull and `NeverPersisted`, `Houseboat.cs:1329`): `stay` / `move to port P at time t` with EA's odds (`kNpcMovePortDailyChance`, the 8-20 h window); P is never reserved, taken or loaded-and-occupied |
| We take | at page-in: go-live of the residents (docs/355), placed on the houseboat lot after its objects are bound (D4 hook) |
| Today | **a clouded NPC houseboat never moves port** (no live hull, no alarm) [verified]. Without far-Sim, only boats that start loaded (EA's alarm on the live hull) can sail in our mode |

## 9. (g) Gain (offline, `tools/clouded-world-scan.ts --houseboats --desim`, 2026-12-08)

- Only **Isla Paradiso** has houseboats among the 14 installed worlds [measured, offline].
- IP: **10 houseboat lots, 1,406 objects** (mean 141, min 50, max 358), 10 hulls (3 small, 4 medium, 3 large), 10 dock lots with
  295 objects. At a new game 6 houseboat lots hold a household (docs/370 §44.4).
- **What sailing adds** over docs/370 §44: a sailing NPC unit (lot ~141 objects, hull, residents) stays out for the trip instead of
  forcing the unit loaded, and clouded units can move at all. A trip happens at most once a day per NPC boat (p = 0.15/day), so the
  time-averaged object gain is small; the value is behaviour, plus the docked-unit visual fix (§2.6).

## 10. (h) Failure modes, logs, counters

| Failure | Guard | Log line (light) |
|---|---|---|
| A hull destroyed by a path that runs `Dispose` while paged (EA deletes the lot, `Houseboat.cs:1392`) | the native page-out must not run script `Dispose` on a hull (I-749-4, §44 prerequisite) | `hbsail: hull-destroy-blocked hull=.. lot=..` (must never print) |
| Our holder or model object outlives the renderer (lot teardown, world quit) | drop both on renderer teardown and at `ClImpQuit`; never keep raw pointers across frames without the renderer's id check | `hbsail: visual drop lot=.. why=..` |
| Hull model key not resolvable | draw the deck imposter only; count it | `hbsail: hull-model-miss hull=..` |
| No recorded path | refuse the trip (vanilla runs) | `hbsail: refuse why=no-path from=.. to=..` |
| Destination taken at arrival (EA's double-book, §3.2) | never write over a non-null `mHouseboatId`; return to origin (override dropped) | `hbsail: port-taken port=.. by=..` |
| Household target mid-trip | complete the trip, then page in (§5) | `hbsail: complete why=household-target seen=0/1` |
| A save during a trip | §6 rows | `hbsail: save finish|<seen policy> hull=..` |
| A stale reservation after a world quit | the table is cleared at world load and quit | - |
| The household touched | the gate | `hbsail: household-touched` (must never print) |

Counters to reserve at build time (not allocated): trips started, trips refused (household, seen, odd Sim, desim in flight, no
path, not live), arrivals, arrival overrides applied at page-in, applied at save, port-taken refusals, household-target completions,
visual drops, hull-model misses, household-touched (guard). About 14 ts3fixes slots plus 4 native (`node tools/registry.ts reserve`).

## 11. Task table (wall-clock with agents; game runs listed apart)

| # | Task | Effort |
|---|---|---|
| T0 | Static RE: holder transform call (`0xA44320` class, vtable `+0x20`), culling/cell update on move, what `0x6FD930` leaves on the holder, hull model key from its object definition, imposter builder object list (I-749-7/8/9/10/11) | ~1-2 h (one RE agent) |
| T1 | Path recorder harness step + data file format + loader + selftest | ~1 h (1-2 builds) |
| T2 | `HbSailCore` rules: trip record, ETA, reservation table, override table + selftest | ~45 min (1 build) |
| T3 | `HbSailVisual` native: holder, hull model object, per-frame transform, teardown; docked units too (§2.6) | ~2-3 h (2-3 builds) |
| T4 | Trip start on `NpcMovePortCallback` for loaded units (gate, EA reservation order, unit page-out) | ~1 h (1-2 builds) |
| T5 | Arrival override at page-in + §44 pairing from the live hull (I-749-12) | ~2-3 h (2-3 builds, new EA-state risk) |
| T6 | Save hook: finish unseen trips and apply overrides; seen policy once decided | ~1 h (1-2 builds) |
| T7 | Far-Sim decision for clouded docked units | blocked on Dalexlol's FX-1 surface (docs/900, not built) |
| T8 | Move dialog / `CbPageAll`: apply pending arrivals before listing ports | ~30 min (1 build) |
| Runs | path record (IP, 1), forced unseen sail + arrival (1), save mid-trip unseen + reload (1), docked-unit visual + sailing visual check (1), arrival page-in round trip + reload (1), seen-save policy (1, after the decision), §44 vanilla-moved-boat reload (1) | 7 game runs, ~10-15 min each |

Total about 10-14 agent builds and one RE pass, no Apex PR. Prerequisite: `clouded-lever2-1205` (docs/370 §44) green, then §42
(`clouded-desim-gapf2-1205`) and §55; the imposter veto queue `clouded-imposter-veto-1206` green.

## 12. Open questions for Rodney

1. **Seen save (and a household target while the imposter is on screen):** (i) a visible snap to the destination, (ii) delay the
   save until the boat docks (the save waits up to the trip's ETA, 1-120 sim-min), or (iii) revert to the origin (the boat
   jumps back to where it started). Recommendation: (ii) with a short cap, then (i).
2. The hull model draws at full detail while the deck is an imposter. OK, or should the hull use its lowest EA LOD?
3. The vanilla double-booking fix (§3.2): a separate EA-bug switch (household-visible)?
4. Docked clouded units get the same visual (§2.6) in the first build, before sailing works?
5. Clouded units never sail until far-Sim T7 lands. Add our own stand-in alarm with EA's odds meanwhile (memory only)?

## 13. Verdict: HARD (park for the next release candidate)

- **Effort:** about 10-14 agent builds (T1-T6, T8), one RE pass and 7 game runs, with T7 on another lane. More than "a few".
- **Renderer:** new native scene-graph code (holder node, hull model object, per-frame transform). It is ours, not Apex's: it
  lives in EA's in-process scene graph next to our imposter veto and needs no bridge or D3D change.
- **New EA-state risk:** yes. A hull docked at a port whose world-file layer does not hold it (§3.4), and the page-in/save
  application of a memory-only override.
- **Still inferred:** the holder transform moves the imposter and culls correctly (I-749-8), the hull draws as a plain EA model
  object (I-749-10), docked clouded units show no boat today (I-749-7), camera scoring (I-749-5), the speed (I-749-6), §44's
  world-file pairing after a vanilla move (I-749-12).
- **Path to a smaller EASY slice:** after the §44 run and T0, "docked clouded units show hull + deck" (T0 + T3 only, about 3 builds
  and 1 run, no new EA state) is EASY on its own and is the first stage of this feature.

## 14. Built (2026-12-08, branch `feature/houseboat-docked-visual-1208`, NOT RUN)

Low priority (Rodney 2026-12-08: houseboats are out of this RC; `kCloudedHouseboats` stays default off). Two pieces, both behind
`kCloudedHouseboats` (the managed mark makes the units); the visual also behind its own native switch.

### 14.1 T0 static RE (Steam 1.67, capstone; retail 1.67 rows checked by bytes) [verified unless marked]
- **§2.2 had the two objects the wrong way round.** `0xA44320` (0x50 bytes, vtable `0x105EAB0`) is a refcounted transform
  link (`+4` refcount, `+8` the 0x220 object, `+0x10..+0x4F` offset matrix). `0xA44230` (0x220 bytes, base ctor `0x6FD710`) is the
  real scene object that `0xAE3CD0` attaches to the hull's scene object; its `+0x210` is a raw pointer to group `+0x264`.
  `0x6FAA90` sets a group's `+0x50` to the link; a member's world matrix = its local `+0x80` times link-get `0xA44430` (offset times
  the 0x220 object's `+0x80`, `0x6FAF40`); a link with no 0x220 object gives identity. Allocator `0x4E3F90` (cdecl size, name, 0 x4).
  The 0x220 object's transform setter is vtable `+0x20` = `0xA44260` (base `0x6FCF50`: rows at `+0x80`, then bounds `0x6FCBD0` and
  spatial update `0x705B70`), so the culling / cell update follows a set (I-749-8 static side).
- **I-749-11:** the scene object destructor `0x6FD930` detaches the 0x220 object (`0x6FC860(child, null, ...)`); link, `+0x2A0`,
  `+0x2A4` and flag `+0x3D5` stay. Holder not freed.
- **I-749-7, partly confirmed:** with the hull absent all session (born-paged unit) `+0x3D5` stays set and `0xAE3CD0` returns at
  `0xAE3D28` every update; the lot's groups have no link, so nothing places the deck at the dock and nothing draws a hull. Whether
  the dock lot's own imposter bake holds the hull is still open (the bake list is the dock lot's object vector `+0x14..+0x18`,
  `0xADAFB2`); a clouded lot draws its stored imposter only with `[Clouded] ImposterVeto=1` (default 0).
- **The call site:** the renderer update calls `0xAE3CD0` at `0xAEA20F` (retail `0xAE862F`, the 0x24 bytes before it equal), only
  while `+0x3D5` is set and the boat id `+0x2A8/+0x2AC` is non-zero. The other caller is `SetHouseboat 0xAE54B0` (`0xAE554F`).
- **Pose and model key of a hull that is never live in the session: not readable** (`0xAB33F0` bails out without the hull; Lot
  `+0x470/+0x480` are offsets). Hence the capture at the mark below.

### 14.2 `[Clouded] HouseboatVisual` (ts3native.ini, default 0; needs `Born=1`; files `clouded-hbvis.inl`, `clouded.cpp`)
- **Mark (sim thread, hull live and docked):** ts3fixes calls `Mark` op 10 for the houseboat-lot row of every whole unit with a hull
  (`cloudedhouseboats: visual capture unit=N lot=... rc=`). Native reads the hull's scene object (SceneObjMgr `0x6FDE10` / find
  `0x6FE3B0`; class check vtable `0xFF97F8` [inferred: the hull is a 0x2D0 model object]) for its model key (`+0x238..+0x247`,
  `{instLo, instHi, type, group}`) and pose (`+0x80`), and EA's 0x220 object pose (`+0x80`) for the deck; they ride in the skip
  list as `h` lines (our own file under `lw/clouded/skip`, never the save; old readers skip `h` lines). Off: op 10 returns -1.
- **Show (main thread):** our call at `0xAEA20F` runs EA's attach first, then for a listed lot that is still clouded, whose hull EA
  cannot find, and whose renderer names the listed hull: EA's own link and 0x220 object are made as `0xAE3CD0` makes them (`+0x2A0`
  / `+0x2A4`), groups `+0x264`, `+0x268`, `+0x26C` linked, the 0x220 object set to the captured deck pose; one 0x2D0 model object
  (`0x6F5B40`, key `0x6F4860`, scene add `0x6E84B0` in the default group) at the captured hull pose. Lines `clouded: hbvis shown`.
- **Hide:** when EA finds the hull again or the lot leaves the clouded set, the model leaves the scene (`0x6E4920`) and is released;
  EA's attach re-binds its `+0x2A4` to the fresh hull (it reuses non-null `+0x2A0` / `+0x2A4`, T0). Lines `clouded: hbvis hidden`.
- **Household:** units are household-exempt at the mark (`Candidate`); native never shows ours on the household lot (WM `+0xB0`),
  the active lot (WM `+0x170`) or with no world (unknown scope); the household-sails rule pages every unit in.
- **Faults:** the step runs under SEH; a fault logs once and stands the switch down. Quit line `clouded: hbvis quit shown= hidden= faults=`.
- **Shortcuts (in code):** at a world quit our <= 16 model refs are not released (no main-thread quit point read yet); the
  renderer's `+0x278` group list is not relinked (EA links later groups to `+0x2A0` itself, `0xAE5F1D`).
- **[inferred, open]:** the hull scene object is the 0x2D0 class and its `+0x80` is world space (top-level); LOD 0 for the hull
  model; the deck's groups `+0x268` / `+0x26C` may not refresh without `0x6FAAD0`; the resource-manager lookup (`0x4AFD20` vt `+0x44`)
  returns non-zero for a loadable key. All checked by the one IP run (§14.4).
- **Steam 1.67 only** (clouding is Steam-only, `#ifndef TS3A_TABLE`). Addresses are `TS3A(...)` with retail 1.67 rows (T0, bytes
  checked); EA 1.69 rows are 0 (unresolved): handoff `docs/handoff/hbvis-ea169-1208.md`.

### 14.3 I-749-12: pairing from the live hull (ts3fixes, behind `kCloudedHouseboats`)
- The mark (`HbBuildUnits`) and the unit re-cloud gate (`RcUnitGate`) paired a dock with the hull named by its gangway's
  back-reference (`Gangway.mHouseboatId`). Both now take the live hull whose own port (`Houseboat.mPortGangwayId`, read with
  `GetPortGangway`, the save state `MoveToPort` sets) is this gangway (`HbHullAt`, rule `CloudedHouseboatsCore.PairHull`):
  one claim = that hull; two claims (vanilla double booking, §3.2) = the port stays loaded (`two hulls claim the gangway`; a
  household claimer is the one the household rule sees, so the household rule still answers first); no claim = the back-reference
  only when its hull names no other port (the pre-394 rule), else an empty dock. Switch off: the back-reference as before.
  Line `cloudedhouseboats: pairing gangway=... hull=... from the live hull's port (back-ref ..., claims N)` when the two differ.
- [verified, decompiled] `Houseboat.LoadWorldBuilderData` sets `mPortGangwayId` from the world file and `SetPortGangway`s it; the
  page-in replay (`CloudedReplay`, StartupComplete step) runs it for the objects on the paged lot. [inferred, open] a born unit
  page-in therefore brings a moved hull back at its world-file dock; the layer that owns a moved hull is still the world-file
  dock's. Not in this queue: a forced vanilla port move + save + reload step (no repro step exists yet; ledger I-749-12 test).
- Self-check `tools/selftest/cloudedhouseboats`: +10 rule checks, +6 glue shapes, +4 mutations (two claims, live claim ignored,
  stale back-ref used, conflict clouds), all killed; `householdexempt` sites updated.

### 14.4 Queue (NOT in any chain; runs after the static-lot chains, on Rodney's go)
`tools/harness/queues/clouded-hbvis-ip-1208.json`, one Isla Paradiso job: builds `ts3native.asi.hbvis-1208` +
`ts3fixes.package.hbvis-1208` (clouded-cost-1208h tuning, `kCloudedHouseboats` on), ini `Clouded.HouseboatVisual=1`,
`Clouded.ImposterVeto=1`; the lever-2 IP repro; read-backs for the switch, the capture, the list and `hbvis shown`; forbids
`hbvis fault`, `threw`, script errors. Dry-run clean.

## 15. Sailing lane 2026-12-11 (branch `feature/clouded-hb-sailing-1211` off dev `feature/far-clouding-1208y-1211` @e4c464d6f)

Rodney took the lane back from Dalexlol (12-11); target the clouding release Thu 12-17. Reserved: ts3fixes 6251-6264
(`fixes-6251`), native v236 `0x6D14-0x6D2B` (`native-v236`), docs/51 §811.

### 15.1 Rodney's §12 answers (2026-12-11)
1. **Seen save, or a household target mid-trip:** wait for the dock with a short cap, then snap to the destination
   (`HbSailCore.SavePolicy`, cap `kSeenWaitCapMinutes` = 30 sim-min).
2. **Hull detail:** full-detail hull model.
3. **Vanilla dock double-booking (§3.2):** its own EA-bug switch, default ON (`kHbDockDoubleBookFix`, `HbSailCore.MayClaimGangway`).
4. **Docked visual first** (§13 easy slice; §14, already built).
5. **No far-sim yet:** our own stand-in sail alarm with EA's odds, clouded NPC boats only (`HbSailCore.Fires` / `NextCheckHours`).
   T7 stays blocked.

### 15.2 T0 static RE (Steam 1.67, capstone + decompiled, 12-11) [verified unless marked]
- **Bug in §14.2 `HouseboatVisual`:** `0x6FCF50` copies the pose with `movaps` (aligned loads); `ClHbv.hm` / `cm` are not 16-byte
  aligned (168-byte rows, odd rows 8 off), so a show could fault and stand the switch down. Fixed on this branch: the pose goes
  through an `alignas(16)` local copy (`clouded-hbvis.inl`). Compiled, native selftest ok; not run.
- **Per-frame pose:** `0xA44260` (0x220 object vtable `+0x20`) returns at once for an unchanged matrix; a change runs `0x6FCF50`
  (rows, bounds `0x6FCBD0` -> spatial `0x705B70` only when in a scene, children `0x6FC9E0`). Group `+0x264` refreshes through the
  `+0x210` group's vtable `+0x10` = `0x6FAAD0`; `+0x268` / `+0x26C` do not [inferred: call their `+0x10` after a set]. The hull model
  (vtable `0xFF97F8`) setter is `+0x20` = `0x6F51C0`, same path, no re-add; it does nothing while `+0x1F8 == +0x1FC` [meaning inferred].
- **No main-thread quit point:** `ClQuitImpl` runs from the sim-thread script call. [inferred] adding the hull model into group
  `+0x264` (`0x6E6480` takes its own ref) lets EA's renderer teardown free it.
- **EA's NPC move (`Houseboat.cs:2168-2226`, `Helm.cs:1530-1556`, `Lot.cs:9597-9604`):** re-arm first (8-20 h, +24 h on the same
  day); return for a null or active household; roll 0.15; candidates = YA+ household Sims **with `LotCurrent` = the boat lot** (a
  de-simmed crew never moves in vanilla); valid ports = commercial `kEP10_Port` lots minus home, `IsUnoccupiedPortLot` (gangway
  exists, `GetHouseboat()==null`). `MoveToPort.Run` does not re-test before `SetPortGangway` (`Helm.cs:543-549`).
- **Driverless sailing exists in EA:** autopilot `RouteToRadialRange(null)` / `ReturnToPort(null)` (`Helm.cs:711`, `:1674`); every
  driver use is null-guarded (`Houseboat.cs:1605`, `:1612-1640`, `:1654-1659`). The Helm is not used on that path. `ReturnToPort`
  needs a live destination gangway (`:1666`).
- **Path planning without sailing:** `CreateRoute()` + `PlanToSlot(gangway, GetInfo(Size).LeadSlot)`; only `DoRoute` moves (`:1567-1589`).
  Needs a live hull and gangway. Speed: walk-style enum only, measure.
- **Placing a hull at a dock:** `SetPortGangway(g)`, `SetPosition(slot)`, `SetForward(...)` [heading inferred], `SetDocked()`;
  the lot follows by object id [inferred].
- **No managed-only visual:** a script object needs a package resource key; the runtime-baked imposter has none.

### 15.3 Hybrid evaluation (coordinator 12-11: live hull through a keep row, cloud deck + dock only)
**Verdict: partly feasible, recommended over §2.4 if one IP check passes.**
- (a) The hull can sail and dock with no driver and no Helm (EA's autopilot path). Blockers: the destination gangway must be live
  (keep kind 4, `02870d6d3`, keeps empty-port gangways: matches), call `LeavePort(null)` before `SetPortGangway`, and the kept hull
  must never be disposed while its lot is paged out (`Houseboat.cs:1388-1396` deletes the lot).
- (b) No crew Sim is needed; EA's own alarm still never moves a boat whose crew is de-simmed, so a stand-in alarm stays (Q5), but it
  only calls EA's driverless path (no path recorder, no fake).
- (c) EA's attach `0xAE3CD0` links group `+0x264`, where the stored imposter models sit (`0xAD9B74` / `0xAD9B8F`), so the deck
  imposter should ride the live hull with **no new native code** if a clouded lot keeps its renderer with `+0x3D5` / `+0x2A8` set
  [inferred: the IP check below].
- (d) Q1-Q3 hold; saves mostly become EA's own state (the hull is live), the deck lot pages in through save-complete as today.
- Revised tasks and estimate: lane handoff `docs/handoff/hb-sailing-1211.md`.

### 15.4 Options A / B / C1 / C2 compared (coordinator 12-11, Rodney's option C)
- **How EA carries the deck [verified, capstone, §2.2 / §14.1]:** the lot renderer's groups `+0x264` / `+0x268` / `+0x26C` (lot
  object scene nodes and the stored imposter models, `0xAD9B74` / `0xAD9B8F`) are linked under a transform link whose 0x220 object
  `0xAE3CD0` binds to the hull's scene object each update (`0xAEA20F`); lot-space reads go through `Lot_GetHouseboatDisplayTransform
  0xAB33F0`. So yes: the deck rides the hull through the renderer link, not through per-object moves.
- **C1 (one stand-in object whose model is the bake):** the bake already is a model resource in the resource manager, keyed by lot
  id (type `0x01661233`, show path `0xAD9F80`), and it already sits in group `+0x264`, the group that rides the hull. So C1's
  "model that moves with the hull" is what EA does for the stored imposter today; that is option B. A *game object* on top adds a
  script object on a clouded lot (must leave every save: mod data risk), needs our own OBJD/catalog entry pointing at an EA-derived
  key, and is pickable / inventory-able by household Sims. Writing the bake into our own cache `.package` is not needed (the key
  exists) and would ship EA-derived art. **Smallest native piece for C1 = none beyond B.** Drop C1 as a separate option.
- **C2 (no rendering; deck clouded only while unseen, page in near the camera, seen-NPC 2 s rule):** no visual code, the hull is
  live as in B. Costs a houseboat-lot page-in (~141 objects mean) when the camera nears, a page-in while the hull moves (lot space
  is the off-map slot, so placement is lot-local [inferred]), and a bare hull at distance unless B's imposter shows. Good fallback.

| | Size | Risk | Household safety |
|---|---|---|---|
| A native per-frame (§2.4) | ~10-14 builds, 7 runs | path replay, arrival override (new EA state), I-749-8/10 | gate only; hull gone, no household reach |
| **B hybrid (keep hull, EA's attach)** | ~5-6 builds, 4 runs; 0 native if I-811-3 holds | hull `Dispose` deletes the paged lot (guard), I-811-3/4 | gate; hull live = household interactions vanilla |
| C1 stand-in game object | B + OBJD + save strip | mod data in saves, pickable object | worst: household can touch it |
| C2 unseen-only, page in near camera | B minus visual, + page-in trigger | page-in stutter near the camera | gate; seen boat always real |

**Recommendation: B, with C2 as the fallback if the H0 run shows the imposter does not ride the live hull (I-811-3); A only if both
fail.** C1 dropped.

### 15.5 Boat-level interactions on a clouded boat (Rodney 12-11: same menu as a real houseboat; pick = page in, ~5 s edge wait, hand to the real object, run as vanilla)
- **Where the boat menu comes from [verified, decompiled `Houseboat.cs`, `Helm.cs`]:** the hull (`Houseboat`) adds `GoBelowDeck`
  and `Helm.HouseboatProxy` at startup (`Houseboat.cs:1331-1332`); its own classes `RouteOntoHouseboat` / `RouteOffHouseboat` /
  `EnterExitWater` (`:98`, `:339-500`); `GoBelowDeck.LotDefinition` also lists on the houseboat **lot** (`:228-245`). The sail
  options (move to port, sail out, return) are the **Helm's** (a deck object): `HouseboatProxy.AddInteractions` lists
  `GetPreferredHelm(actor, houseboatLot)`'s interactions on the hull (`Helm.cs:392-401`). Visit / Go Here come from the lot.
- **A proxy cannot list the real interactions faithfully:** each definition's `Test` / `AddInteractions` takes the real target
  (helm, hull, lot); a proxy with no real target can list names from a fixed catalogue only, so greyed-out entries and per-Sim
  answers would differ from vanilla until the retarget re-tests them [inferred from the signatures].
- **Effect per option:** B keeps the hull live, so hull and lot entries are EA's own; only the helm-proxied sail entries are
  missing while the deck is clouded. C1 needs the whole catalogue (hull + helm + lot) on a stand-in. C2 shows a real boat whenever
  it is seen, so the menu is vanilla, at the cost of a page-in near the camera.
- **Reuse:** the household page-in on target with the accepted ~5 s edge wait (`CloudedSliced.cs` / `CloudedSlicedCore.cs`,
  `CloudedPageInCost.cs`) already pages a clouded lot when a household Sim targets it. For B the smallest addition is one
  ts3fixes definition on the live hull, listed only while its deck is clouded and only for household / selected Sims (unknown scope
  = household), naming the helm entries; a pick pages the unit in through that path, waits, then re-lists on the real helm and
  pushes the matching entry exactly as vanilla (dropped with a line if the real `Test` refuses).

| | Menu fidelity on a clouded boat | Extra work |
|---|---|---|
| A | none until page-in (no hull); needs a full proxy | full catalogue proxy |
| **B** | hull + lot entries vanilla; helm sail entries via one proxy definition on the live hull | ~1 build |
| C1 | all entries via catalogue proxy on a stand-in object | catalogue + object + save strip |
| C2 | vanilla (always real when seen) | page-in trigger |

**Recommendation unchanged: B (+ the helm proxy definition), C2 as fallback, then A; C1 dropped.**

### 15.6 Built (Session 3, 2026-12-11; ts3native 0.36.342-hbs1211, NOT RUN)
- **ts3fixes `CloudedHbSail.cs`** behind `kCloudedHbSail` (default ON, needs `kCloudedHouseboats`) and `kHbDockDoubleBookFix`
  (EA fix, default ON, independent of clouding). Counters 6251-6264: trips, refused, arrived, failed, save snaps, hand-off waits,
  hand-off snaps, rolls fired, double-book refusals, dispose page-ins, hand-offs pushed, hand-offs dropped, H0 probes, sail units kept.
- **Keep row:** `HbBuildUnits` records an NPC-owned hull unit (`HsMarkUnit`, gate `HbSailCore.Gate`); `HbMarkUnits` ORs
  `kFlagKeeps` into the port row and clouds every dock object except hull, gangway and their children (`HsKeepDock`, Mark op 6);
  the deck row skips the Mark(10) visual capture. Vacant boats stay whole.
- **Hooks:** `Houseboat.SetPortGangway` (double-book guard: refused when another live hull names the gangway as its port; the boat
  keeps its old port), `Houseboat.NpcMovePortCallback` (Orig first, then the stand-in roll on a born deck: `HbSailCore.Fires` at
  0.15, destination `Helm.GetRandomValidPortForHousehold`, at sea with no pick = home), `Houseboat.Dispose` (born deck pages in first).
- **Trip:** a `LoopTask` fiber runs EA's driverless `LeavePort(null)`, `SetPortGangway(dest)`, `ReturnToPort(null)`; a failed route
  snaps the hull to its port. **Save:** `CslBeforeSave` calls `HsBeforeSave` first: every boat under way snaps (Rodney 12-11).
- **Helm hand-off:** `HsHelmHandOff` on every live hull (added at world load), listed only for household / selected / unknown-scope
  Sims (`HouseholdExempt`) while the deck is born, user-directed only. Labels are EA's own (`GetInteractionName` of `MoveToPort`,
  `ReturnToPort`, `GoCruising`, I-812-1); no new strings. A pick waits up to 30 sim-min for a trip to dock, then snaps, pages the unit
  in, and pushes the matching real helm entry as a continuation (dropped with a line if EA's Test refuses).
- **Native H0 probe:** Mark op 14 (`ClHbH0`, clouded-hbvis.inl, read-only, `__try` -> -9), `CL_IC_VERSION` 13; ts3fixes calls it at
  world load per born deck: line `hbsail: H0 lot=... bits=N` (bits per §15 Session 2 handoff, I-812-2).
- **Not built:** keep kind 4 (H0 and the sail jobs pick a live, unclouded port; `census=differs` at the old dock is allowed in those
  jobs only); household-target waits other than the helm hand-off (the existing page-in on target path covers them).

### 15.7 Live sailing test (branch `feature/clouded-hbsail-live-1211`, queue `clouded-hbsail-live-1211`, NOT RUN)
- **Jobs:** `ip-hbsail-live-h0` (repro `clouded-hbsail-live-h0`), `ip-hbsail-live-save` (`clouded-hbsail-live-save`). Throwaway new-game Isla
  Paradiso; only the second job saves (harness save `Recloud-hbsail`, mid-trip, then a reload). Both need `clouded-hbdock-live-1211` PASS.
- **Pass:** pairs `hulls=10 ok=10 bad=0` before, with the deck out, after the trip and after the page-in (or the reload); three h0 polls
  some seconds apart with `docked=0 moved>=10 deckout=1` and the imposter linked; native H0 lines with `dist` at most 1.0 m at least 3, at most one above
  (the line just after the page-out), so an imposter left behind fails; docked again, within 0.05 m (bit 16, H0 job only).
- **Not hollow:** no kept hull with its deck out in 1500 s, no trip in 180 s, or under 10 m sailed = FAIL; the save job also needs `savesnap>=1`.
- [verified, code] `follows=1` needs bit 16 (0.05 m) and 20 m; the jobs read `dist` and `moved` instead, one frame of lag is no failure. [verified, code] RecloudKeep exists
  on this base (native and the 1208z test ini, =1); the queue reads it, KeepObjects, kCloudedHbSail and kCloudedHbSailLive back.
- The docked queue's born-load requires (born list, marked, pagein ...) are left out: a first visit has no born load to prove them.

Pre-mortem:
- The renderer may update the imposter one frame after the hull: allowed up to 1.0 m; a faster boat at a low
  frame rate could still pass 1.0 m ([inferred], the positions are in the log).
- The forced trip takes the first NPC hull with a clouded deck; with several out it may be another one than the h0 line names first
  (every kept hull is in the line, so a follow still shows).
- A short hop between ports could end before the third h0 poll: fails as not following, read the positions before blaming the link.

Static review (gate, 2026-12-12): diff `merge/1208z-1211...feature/clouded-hbsail-live-1211` read against §15 and §15.7. The new switch
`kCloudedHbSailLive` is `false` in Instantiator.cs and `False` in the build-fixes tuning (both pinned by tools/selftest/hbsail). Household,
selected-Sim and unknown-scope boats, ports and passengers are refused by RcUnitGate (the re-cloud) and HsStandIn (the trip); the live-feed
port check reads `HbPortHousehold` and treats a read failure as household (CloudedHbSailLive.cs). `RecloudCore.WithoutIds` is the only new
core logic: tested in tools/selftest/recloud (checks and 4 mutants, 162 of 162 caught, recorded with gate-check). No behaviour is on by default.

# 660. Ghost footprint blockers: what the "no object" blocker id is (2026-12-10, offline; no game run)

Player report (12-09 / 12-10 sessions, Platform lot with 0.2 m step-stairs): household Sims stand outside near the steps and every
plan fails `FailedBecauseNoPathToDestination`, even to their own spot. Our routefail lines named the blocker
`Object 0x1ABAFF0A........ no object`; four such ids were seen (`...A6C3FE7F`, `...715F434F`, `...76ADC45F`, `...AAEB2A0F`), new
ones after build edits.

## 1. The blocker id is a footprint key, often the complement of the owner's id [verified decompile + log]

- `0x752620` (PlanCommon's failure mapper) reads the failing path's blocker list (vtable `+0x160` count, `+0x164` entry) and,
  for record kind `0x14` (and 1 / 9), writes the entry's id into `mBlockerObjectId` and `mBlockerType = Object` unchanged
  [verified decompile]. The id is the footprint record's key (footprint vtable `+0x7C`).
- A grid record whose class mask is not all ones is keyed by the complement of its owner's id; readers decode it back
  (docs/107 §3.1 step 3, `0x627780`). Grid removal `0x62D9F0(lot, id)` drops both forms (first pass `~id`, second `id`) of one
  lot's records [verified decompile].
- The four player ids complement to `0xE54500F5593C0180`, `0xE54500F58EA0BCB0`, `0xE54500F589523BA0`, `0xE54500F55514D5F0`: the
  same id space as every object in that save (Sims `0xE54500F5...` / `0xE54500F6...`, the Platform `0xE54500F5C9DFA890`).
  `GameObject.GetObject(key)` is null for them whatever the owner's state, so "no object" said nothing about staleness.
- Two of the ids (`A6C3FE7F`, `715F434F`) are in both sessions, across a save and reload. EA's world-load pass `0x639B40` drops
  footprint entries with no object (docs/89 §17), and a live owner re-adds the same key at load. So these owners were most
  likely live objects (Platform / step pieces whose ledge footprint blocks only some agent classes) [inferred, medium].
  The log cannot show it: no line printed the complemented ids.

## 2. Ours is not keeping it [verified code]

- `[LotRemoveGuard]` / `[RouteSnap]` at `0x635700`: flushes a pending remove, then always calls the original (routesnap.cpp
  `LrGuardHook`). `[RouteSnap]` at `0x62D9F0` counts and passes through; it was off in the player's ini anyway.
- `[Discourage]` deferral: D-X destroy apply and dead-id sweep already cover deferred removes of destroyed objects (docs/84 §7.2).
- No ts3fixes line moved, reset or blocked the Sims in either session (player log review, 12-10).

## 3. Where an entry can outlive its object [verified decompile, inferred reach]

- `0x635700(lot, id)` removes the lot's quadtree entries for the id, then always `0x62D9F0(lot, id)`. With lot 0 it walks the map
  M for the id but its grid call only drops lot-0 records. A record filed under lot X and removed with lot 0 (or another lot)
  stays in the grid until the next load. Destroy does not remove routing footprints by itself (docs/84 §7.2); event 0xA does
  (docs/89 LostRemovalFix).
- `UpdateTerrainFootprints 0x831710` removes through `0x637900`, which skips the quadtree removal when the lot is not in the lot
  table or the level index is out of range, but still runs the grid removal.

## 4. The changes (default off, not run in game)

- **Logging (routefaillog, gohere lines):** `BlockerOwner` (GhostFootprint.cs) resolves the key, then its complement. A
  complemented hit prints `footprint of <Type> 0x<owner> (complemented key) at <pos>`; a miss prints `no object (key or
  complement)`. The next player log names the owner.
- **`ghostfootprint`** (ts3fixes, default off) + native `[GhostFootprint] Enabled=0` (ghostfp.cpp): on a no-path plan with an
  Object blocker whose key and complement are both no script object, ts3native `GhostFootprintNative.Sweep(key, lot)` checks the
  object service for both forms (a native-only owner answers 2: nothing touched), then with no route job running, under
  `+0x918`, calls EA's `0x635700` for both forms on the Sim's lot and on lot 0, then `world+0x994 = 0` as EA's removers do.
  Once per key per 30 s; "not now" answers retry at the next failure. No Sim is moved, reset or redirected.
- **`ghostfootprinthh`**: household and selected Sims' failures trigger the sweep too (all of the player's cases).
- Counters 8830-8839 (`ghostfootprint_*` in the agent's patch counters). Native log `ghostfootprint: key ... lot ...` (16 lines).

## 5. Proof status and repro

Built from code, not run in game. EXEMPT from a forced repro: there is no known in-game recipe for an orphan entry (deleting or
moving a Platform in build mode goes through EA's removers; a failed lot routing load is the one known path, docs/89 §17). The
first proof step is the decoded log: run the player's lot (or any Platform + step-stairs lot) with `routefaillog` on and read
the owner type of each complemented blocker. If owners are live, the stuck is a Sim standing inside a live partial-class
footprint (a separate lead: start-inside-footprint recovery after the 2-3 s grace). If an owner is gone,
`ghostfootprint_removed` (8834) > 0 and the next plan of that Sim succeeds.

## 6. Siblings: our own lookups now decode the key (post/footprintescape-1210)

Every ts3fixes read of `mBlockerObjectId` goes through `BlockerOwner` (the key, else its complement), under each fix's existing
switch (a correctness fix of our code, not a new behaviour):

- **clipwait** (ClipWait.cs, failed-plan obstacles): a complemented live blocker was null and dropped without a count, so a wait
  whose real blocker is an object (`Others` 0) could be judged as Sims only and clip past the Sims nearby while the object kept the
  plan failing; a complemented pet floor jig was never passed. Now the object counts (`kKeptObject`, the game's wait) and a jig
  resolves to its pet.
- **petrelax** (PetRelax.cs `PrxPlanJig`): a lying pet's floor jig named by a complemented key was not found, so the walker never
  stood the grace and planned through the pet. Now it is.
- **standwait** (StandWait.cs `SwfBlockers`): the plan's own blocker Sim under a complemented key was missed (only the radius
  searches could still find it). Now it is a candidate.
- **blockeduse** (BlockedUse.cs `BuBegin`): a Sim blocker under a complemented key with blocker type Object read as "no Sim", so
  blockeduse could clip a case that is standwait's. Now `blockerIsSim` holds and the case is not blockeduse's.
- Logs only: socialreplanlog's "blocker is the partner", boat taxi memo's "(the rider)/(the boat)", the agent's stove-wall
  `SwWho`. `BtBlockerBoat` (BoatTrip.cs) already tried both forms; it now calls the helper.
- Lead, not changed: `CcNextBlocker` (ChoreClip.cs, post/blockedtargets-1209, not on this base) reads the raw key: a complemented
  blocker falls back to the nearest-object guess. EA's `SimRoutingComponent.GetRouteFailPath` / `DoRouteFailureBehavior` read
  the raw key too (EA code, left).

## 7. footprintescape / footprintescapehh (default off, built from code, not run)

The §5 lead: a Sim standing inside a live object's Sim-blocking footprint fails every plan, even to his own spot.

- **Where:** the first step of BlockedUse.cs's failed-plan chain (`RouteBlocked` → `RouteEscape`), for the first plan and for
  a replan that ended the walk. No new hook; the DoRoute hook is always installed.
- **Case:** `FailedBecauseNoPathToDestination`, blocker type Object, `BlockerOwner` gives a live object, and one of its footprints
  (`World.ObjectGetFootprintNameHashes` + `World.ObjectFootprintContainsPoint`, as EA's Bed uses them) holds the Sim's position.
  Then a probe plan to a ring 0.25-1 m round him; a plan there = he can step away, kept.
- **Act (narrowed 2026-12-10):** the shared grace (`HhGraceMs`, 2-3 s real time; a cancel ends it with the game's answer), the
  route planned again (a plan is walked as it is). Still no path: a separate short **step route** with that one object ignored
  (`Route.AddObjectToIgnoreForRoute` on the step only; walls, doors, locks and Sims still block) to the nearest spot just
  outside the object's footprints, at most 1.5 m away, on no Sim and in no crib (candidates on rings 0.35-1.5 m, 8 directions,
  nearest first, at most 8 plans). The step is walked; then the original route is planned again **with nothing ignored** and
  EA walks it when it has a plan (a new failure goes on to the next rules). The original route never ignores the object, so
  the walk to the destination keeps every EA obstacle. No step spot: the failed plan goes on to the next rule.
- **Where the end point came from:** every successful plan (while `footprintescape` is on) records where its path ends; the
  line names the Sim's distance from his last planned end. About 0 m = the route ended where it was planned (EA's goal or slot
  pick put him inside the footprint); far = a route cut short or a portal exit (docs/699 §4).
- **Never ignored:** Sims, cribs, objects out of the world, the route's `DestObj` or the running interaction's target, and
  every portal object that is not a floor piece (doors, gates, stairs, ladders, elevators, pools, ...). One try per Sim and
  object per 30 s.
- **Scope:** `footprintescape` = Sims the player does not control; `footprintescapehh` adds household and selected Sims and
  needs `footprintescape` (`FootprintEscapeCore.Scope`). Off: the case is counted as "would" (no probe plan).
- **Unlike unstuck** (docs/686 §18): unstuck waits for several failed plans over 2.5+ sim-minutes and passes through all objects
  to a ring; this acts after the 2-3 s grace and ignores only the one object the planner names.
- Counters 8850-8861 and 8890-8899 (registry), log `footprintescape: <Sim> inside <Type> 0x<id> [(complemented key)] at <pos>
  [, <m> m below its top] (<last planned end>): ...`. Offline: tools/selftest/footprintescape (45 checks). Repros
  `footprintescape-counter-check` (setup puts the selected Sim on the nearest counter or table) and
  `footprintescape-platform-check` (setup puts him at the floor height under the nearest Platform's origin); both run off/on
  arms in one job and gate on `stuck`.

### 7.1 Level refresh first (2026-12-10, stacked on post/platformstrand-1210)

This branch merges post/platformstrand-1210 (levelpin, docs/699). Before the grace, `FePlan` asks levelpin's native refresh
(`LpRefresh`, the shared helper in LevelPin.cs; ts3native `[LevelPin] Enabled=1`, Steam 1.67): a route's level pin left on
the Sim (flag 0x80 of his location record) is cleared and EA's own location refresh recomputes his level, room and heights
from his position. Nothing moves. Native code 1 / 2 (pin cleared): the route is planned again at once and walked when it
has a plan (counter 8891). Code 0 (not pinned) or no native (-3, `[LevelPin]` off or an older ts3native): on to the grace
and step. The refresh needs only `footprintescape` (and `[LevelPin]`), not `levelpin`: levelpin itself acts only when the
engine level differs from the floor level, and the 1210c strand B Sim's level (0, outside) matched the floor under him.

### 7.2 Floor pieces: Platforms and step pieces (2026-12-10)

- **Which portals:** an object whose `PortalComponent` is EA's `PlatformPortalComponent` (by type, not by name): every
  `Platform`, including the 0.2 m step pieces built from them. Its portal is a step onto a floor (`Platform.GetUp/GetDown`,
  `PlatformGetUpDown`), with no lock and no level change, so a clip through its edge is a clip at a portal: allowed at once.
  Its lanes' `LockRoutingLane` is a crossing reservation, not a player lock. Every other portal class (`Door`, `Stairs`,
  `Ladder`, elevators, gates, pool ladders, ...) stays never ignored (`FootprintEscapeCore.Ignorable`).
- **No grace** for a floor piece (`GraceMs`); the re-plan before the step still runs.
- **Same level, walkable height:** every candidate spot (all objects, not only floor pieces) takes its height from EA's floor
  query on the Sim's level, `World.SnapToFloor` (the floor of the level found from the spot, plus EA's 0.1875 m when
  `World.IsOnPlatform`), and is skipped unless it is within 0.25 m (one Platform step) of the Sim's height (counter 8898).
- **Top or beside:** a spot inside a floor piece's footprint counts as free of it when EA's query says it is on its top
  (`FootprintEscapeCore.Free`); spots are tried nearest first, so the step goes on top or beside, whichever is nearer and
  plans. The line says which (`on its top` 8896 / `beside it` 8897).
- **Sunk:** a Sim whose own spot's EA floor height is more than 0.1 m above him stands below the Platform's top (8895, the
  line says by how much). 1210c strand B fits: Diego stood at y 15.5 on a lot whose Platforms top out at 15.7.
- **A route, not a teleport:** the step is a planned `Route` walked through `RouteOrig` (EA's DoRoute), like any other step.

### 7.3 Where the stranding end point comes from (lead, not proven)

- 1210c strand B: Diego's last walk before the strand was `MaintainObject` on the `FireEngine` (cmd 262): one plan,
  `Succeeded`, 13.9 m, `route ok`, ending 3.3 m from the engine's origin at 396.4,15.5,262.5: the route's own end, i.e.
  `Sim.RouteToSlotAndCheckInUse(FireEngine, RoutingSlot_4)` (MaintenanceComponent, FireEngine's maintenance data). Every
  following plan failed NoPath with the key `0x1ABAFF0AAAEB2A0F` (complement `0xE54500F55514D5F0`, a live id in the save's
  space whose object the log never names). The same key blocked Maya's `PlanFromPoint` inside room 7 at 394.0,15.7,271.4,
  9 m away, so the owner spans both spots: a floor piece, not the FireEngine.
- Reading: EA's slot pick put the goal on a slot at ground height under a Platform, and the follower walked him there (the
  planner may ignore floor pieces for a slot goal; not checked in the native planner). No code change at the source: the slot
  is the object's own data and the planner is native. Diagnostic instead: while `footprintescape` is on, every successful
  plan whose end is more than 0.1 m below EA's floor height there (on a Platform) is counted (8899) and logged
  (`footprintescape: <Sim>: planned path ends at <pos>, <m> m below a Platform's top`). If every plan onto a Platform counts,
  the planner reports floor heights and the count says nothing; if only slot goals count, the slot pick is the source.
Raw `GameObject.GetObject(mBlockerObjectId)` with no complement decode: ClipWait.cs `ClwAddObstacle`, PetRelax.cs (blocker
object), StandWait.cs `SwfAdd`, BlockedUse.cs (blocker is a Sim), and EA's own `SimRoutingComponent.GetRouteFailPath` /
`DoRouteFailureBehavior` (no fail-path plans for a complemented key). Each would see the owner with `BlockerOwner`; that changes
those fixes' behaviour, so each needs its own switch and proof.

**EA's route-fail, built (branch `post/routefailowner-1210`, on this branch; default off, NOT RUN in game).**
`routefailowner` / `routefailownerhh` (RouteFailOwner.cs, counters 9010-9013): at the start of `DoRouteFailureBehavior`
(new swap, installed only when on) and in the existing `GetRouteFailPath` hook (RouteFixes.cs; the second pass plans again),
a key that names no object while its complement does is rewritten to the owner's id, as EA itself rewrites the blocker to
the locked door it picked. EA then plans the Sim to 1-3 m of the blocker, turns it to the object, shows its thumbnail, and
skips the show for an NPC blocked by a Sim. Ghost keys (neither form) are untouched. Key rule: tools/selftest/routefailowner.
Our own sites (ClipWait, PetRelax, StandWait, BlockedUse) are on `post/footprintescape-1210`. Still raw (leads):
`ReplanRouteInterruptAction.PerformAction` and `ObstacleEncounteredRouteInterruptAction` (forced initial replan) pass a
`Replan()` result's raw key to `PlayRouteFailureIfAppropriate` (thumbnail and the NPC-blocked-by-Sim test only).

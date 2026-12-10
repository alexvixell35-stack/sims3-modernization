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

## 6. Siblings (leads, not changed)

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
Our own sites (ClipWait, PetRelax, StandWait, BlockedUse) are on `post/footprintescape-1210`.

**Replan siblings, built (same switches, counter 9014; NOT RUN in game).** `ReplanRouteInterruptAction.PerformAction` and
`ObstacleEncounteredRouteInterruptAction.PerformAction` (forced initial replan) pass a failed `Replan()` result's raw key to
`PlayRouteFailureIfAppropriate` (thumbnail, NPC-blocked-by-a-Sim skip). With `routefailowner` on at load, the tail of our
`ScriptCore.Route.Replan` hook (RouteBackoff.cs, after routefaillog and ghostfootprint read the raw key) rewrites a Sim
follower's failed result, and the route's stored `PlanResult`, the same way. A grep of `mBlockerObjectId` over the
decompiled gameplay code finds no other reader (ChairDining / ChairBarStool only write it).

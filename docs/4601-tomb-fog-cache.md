# 4601: tomb and hidden-room fog: household list, portal cache, adjacent-room skip

Date: 2026-12-22. Status: built from decompiled code, self-checks pass, NOT RUN in game. Code: `mods/ts3fixes/src/TombFogCache.cs`,
check `TombFogCacheChecks.cs`, agent step `tombfogcache_force`, repro `tombfogcache-force`, queue `force-tombfogcache-1222`.
Counters 41220-41249 (docs/registry.md).

Scope: lots with a `TombRoomManager` (World Adventures tomb lots, Bridgeport apartment buildings with `HiddenRoomMarker`
units, any lot with a placed tomb marker). Works with docs/3201 `tombfogskip` (PR #1458): that gate answers the static fog
questions at once in worlds with no such lot; this doc speeds up and fixes the lots that have them. No method is hooked by
both (tombfogskip owns `IsObjectInAFoggedRoom` / `IsObjectInATombOrHiddenRoom` / the point variants; this owns
`IsRoomFogged(short, bool)` and the methods below). Tomb fixes of docs/2062 (`fix/tombs-1215`) touch traps and jars only.

## Switches (all ON by default)

| switch | lead | kind | what changes |
|---|---|---|---|
| `tombfogactor` | A2 | bug | the cached fog test reads the household ids of the Sim whose autonomy pass runs, not the selected Sim's stale cache |
| `tombfogalloc` | C2 | speed, same answer | `IsRoomFogged`'s uncached path gets a kept id list, no new `List<ulong>` per call |
| `autcachehh` | C4 | speed, same content | `Autonomy.CacheValuesToOptimizeTestFunctions` stores the kept list, no new list per autonomy pass |
| `tombportalcache` | C1 | speed, same portals | `AddForbiddenPortalsToRouteForLot` adds a kept per-lot list of door and stair ids |
| `tombadjskip` | C3 | speed | `UnfogAdjacentRooms` returns at once when no room of the lot is fogged for the active household |

## Findings [verified, decompiled TombRoomManager, Autonomy, SimDescription, InteractionDefinitionUtilities]

- A2. `IsRoomFogged(room, useCachedValues: true)` (asked by `CommonTests` for every interaction test, pie menu and autonomy)
  reads `PlumbBob.SelectedActor.Autonomy.CachedSimHouseholdMembers` whenever that field is not null. The field is filled
  only by the selected Sim's own autonomy pass. Every other Sim fills its own field and never reads it. After a household
  switch (`PlumbBob` change, `TombRoomManager.OnChangeHousehold` refogs by the new household) the selected Sim's field
  still holds the previous household's ids until that Sim runs autonomy, so objects in explored rooms are greyed "in fogged
  room" and objects in unexplored rooms are usable. It is the only `SelectedActor.Autonomy.*` read in the game code.
  Fix: inside an autonomy pass (the current task's Sim with `Autonomy.IsCacheActive()`) the test uses that Sim's own
  cache; outside one it uses the selected household's current ids (what the uncached path computes). Equal lists change
  nothing (no counter).
- C2/C4. `SimDescription.HouseholdMembers` builds a new list each call. `IsRoomFogged` calls it per room (door scans call
  `IsRoomFogged` twice per door per route plan), and every autonomy pass of every Sim calls it in every world. A getter hook,
  active only inside those two scopes and only for the selected Sim's description, returns one kept list, rebuilt whenever
  its ids differ from `Household.AllSimDescriptions` (checked on each use: never stale). Away from the home world EA's other
  branch (the `MiniSimDescription` list) runs unchanged. `AutShadowLocal` compares the cache by reference; it now changes
  only when the ids change.
- C1. `AboutToPlanRouteCallback` runs `AddForbiddenPortalsToRouteForLot` for the Sim's lot and the goal lot on every plan
  (docs/74: 0.95% of managed time on such lots): two `GetObjects` queries, `GetRoomConnections` per door, `IsRoomFogged`
  per room. The kept list holds the ids of the doors and stairs EA's own `DoesObjectConnectAtLeastOneFoggedRoom` flags, in
  EA's order; the hook adds them minus EA's two exceptions (the door or stairs the Sim is using). It is rebuilt when a
  stamp moves: a visit is recorded (`TombRoomInfo.SetWhetherOrNotHouseholdHasBeenToThisRoom`), the tomb table is re-read
  (`RetrieveTombRoomInfoFromTombRoomMarkers`: build/buy exit, import), a build/buy/Edit Town sub-state ends (doors, stairs
  and rooms only change there), world load; or when the selected household's id list or the lot's manager object changes.
  Not seen: the debug-only `ToggleFog` interaction used in live mode (picked up at the next stamp). After a tomb is explored
  the list is empty and the hook adds nothing.
- C3. `UnfogAdjacentRooms` runs on every room change of every Sim on these lots and on door changes: a scan of every
  `CommonDoor`. When no room of the lot is fogged for the active household the scan cannot unfog anything. Difference from
  EA: rooms seen through an open arch are then not recorded as visited for the walker's household when it is not the active
  one, or when the room's fog is turned off; the active household's fog is unchanged (the first-visit awe chance is the only
  other reader).
- Not done (C3 rest): the dead `HouseholdMembers` read and the five buff removals in `OnSimsRoomChanged` need a rewrite of
  that method; `buffremovenoop` already makes the removals cheap.

## Household Sims

No teleport, no fake, no save change. Every hook returns EA's answer (or the right one, A2) faster; applies to all Sims.

## Proof status

Not run in game yet. Forced repro `tombfogcache-force` (Baseline-BP-Spring): off arm must show every would counter and the
stale-cache answer "fogged" (BROKEN); on arm every fixed counter, answer "not fogged", portals equal to 3x EA's count
(FIXED); errors 0. The repro marks the lot's rooms visited for the active household and unmarks exactly those afterwards.

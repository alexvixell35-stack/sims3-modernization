# 5802. `Urnstone.FindGhostsGrave` serves the urn EA's own scan found (`ghostgravecache`)

2026-12-22. Built from code, not yet run in game.

| | |
|---|---|
| Switch | `ghostgravecache` (tuning `kGhostGraveCache`), **default ON** |
| Why ON | It returns the answer EA's scan would give, and skips the scan. It applies to every Sim. |
| Counters | 48440-48443 (`fixes-48440`) |
| Code | `mods/ts3fixes/src/GhostGraveCache.cs`, with the harness check `GhostGraveCheck` |
| Repro | `ghostgravecache-force`, queue `force-ghostgravecache-1222` |

## 1. Cause [verified, decompiled]

`FindGhostsGrave(Sim)` and `FindGhostsGrave(SimDescription)` both end in `FindGhostsGrave(ulong)`. That method calls
`Queries.GetObjects<Urnstone>()` (every urnstone in the world) and returns the first one whose `DeadSimsDescription` has the
id. It runs on every call. Callers:

- The Eat Test of a ghost on Ambrosia (autonomy scoring and pie menus).
- `OccultGenie`'s wish list, once per friend.
- `AgingManager`, `Sim.Destroy` and `SocialCallback`.
- `Lot`, `Passport`, `Opportunity` and `TimeMachine`.

Gain: small (lead C1, leads-lifecycle-1222).

## 2. Fix

- The urn EA's scan returned for an id is kept in a map. Misses are never kept.
- A kept urn is served only after EA's own match test: the urn still exists, and its `DeadSimsDescription` has that id.
  Anything else clears the map and runs EA's scan.
- The map is also cleared after EA's `Urnstone.OnCreation`, before `Dispose` and after `SetDeadSimDescription`. A new or
  reassigned urn is therefore always found by EA's scan, in EA's order.
- Hooks: `FindGhostsGrave(ulong)` (static), `OnCreation`, `Dispose` and `SetDeadSimDescription`. They are installed only when
  the switch is on at load.

Limit: EA writes `DeadSimsDescription` directly in two places, `BinCommon` (travel import) and `GameStates` (sets it to
null). The null write is caught by the match test. The answer can differ from EA's only if two urns hold the same dead Sim
and a direct write makes the second one match. Even then the urn returned is a valid urn of that Sim.

## 3. Counters

- [48440] lookups served from the map.
- [48441] would (switch off).
- [48442] map cleared.
- [48443] errors.

The patches dump names them `ghostgravecache_fixed / _would / _cleared / _errors`.

## 4. Lead C2 (`SimsReactedToGhost` grows without bound): not built

Already covered by `ghostreactdeadsim` (DeadSimHolders.cs, counter 2075, ON since v0.2.11). Its hourly pass removes destroyed
Sims from every live ghost's list.

## 5. Siblings

Full `Queries.GetObjects<T>` scans per Test of other types are tracked in leads-perfpatterns-1222. They are not fixed here.

## 6. Forced repro (`ghostgravecache-force`, not run yet)

- Setup: `kill_sim` x2 leaves urns.
- Each arm runs `GhostGraveCheck lookup`. Every urn's id is looked up twice through EA's method and compared with EA's
  first-match rule, plus one unknown id. The result must be `mismatches=0`.
- The on arm also runs `GhostGraveCheck invalidate`. One urn's field is blanked by a direct write, as `GameStates` does: the
  lookup must give `null`. The field is then put back: the lookup must give the same urn.
- Off: would 48441 goes up. On: served 48440 goes up. Errors 0.

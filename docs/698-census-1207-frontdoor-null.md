# 698: soak census 2026-12-06 and frontdoornull

Status: census measured (read-only scripts over run logs); `frontdoornull` / `frontdoornullhh` built, default off,
live check s2460 (Sunset Valley): off BROKEN, on FIXED (§2.1). Not soak-timed.

## 1. Census

Inputs: the last 7 days of run output (2026-11-29 to 12-06), 221 phase runs with a ts3native log (natural soaks and
spool jobs; forced repros skipped: any job with repros or forcing steps such as build_layout, start_fire, stair_force,
route_storm), the `sim_health` snapshots of the spool soaks, and 33 script-error files. Hitches count from the first
live-mode line of each log (load hitches left out). Attribution uses the stall watch's script stack. Past live mode it
holds the innermost frame only, so callers are named only where a full stack was logged.

### 1.1 Main-thread hitches >= 100 ms (1,450 frames, 395 s)

By cause: sim-cpu 267 s, lock918 82 s, sync-plan 24 s, job-wait 16 s, mixed 5 s.

| innermost script frame | s | frames | runs | covered by |
|---|---|---|---|---|
| no script stack (sim-cpu) | 65.4 | 348 | 28 | native, unattributed |
| no script stack (lock918) | 30.1 | 164 | 20 | docs/670 lock918 work |
| `AutShadowNative.ImageSha` (ours) | 23.6 | 20 | 20 | lead §3 (one-off per load, ~1.2 s) |
| `World_FindGoodLocation` | 18.4 | 62 | 18 | fgl* switches (docs/675, docs/682) |
| `Query_GetObjects` | 15.0 | 40 | 18 | callers not logged |
| `Route_PlanFromPoint` / `Route_Replan` / `Route_Plan` / `Route_GetOption` | 40.5 | 167 | 14 | routing work (docs/18, docs/183, docs/670) |
| `World_GetConnectedRoomsImpl` | 13.2 | 14 | 7 | lock side `[ConnRoomsRO]` (docs/670 §15); repeat side **frontdoornull (§2)** |
| `Object.GetType` | 12.8 | 56 | 22 | callers not logged (lead) |
| `World_GetLotWorth` | 8.6 | 7 | 6 | EA daily appreciate/depreciate `UpdateCachedCost` (by design) |
| `Query_CountObjectsOnLot` | 7.9 | 26 | 13 | callers not logged |

The UI `LoadLayout` and CAS outfit loads (34 s together) are dialogs and outfit changes, not sim work.

### 1.2 Repeated route failures (autonomy retry loops)

| interaction, result | fails | runs | max per Sim and run | covered by |
|---|---|---|---|---|
| ServingContainer_CleanUp, DestinationPortalLocked (household, plates behind a locked door) | 1,612 | 95 | 128 | objfailmemo (NPC), objfailmemohh (open PR #927) |
| SocialInteractionB, NoPathToDestination (blocker Object) | 1,154 | 110 | 43 | socialreach / pairsnap / autonomyfailcooldown |
| SocialInteractionA, NoPathToDestination | 512 | 114 | 19 | as above |
| UseToilet, NoPathToDestination | 444 | 101 | 16 | bathroom/facility switches |
| WatchTV, NoDestinationSpecified | 163 | 5 | 154 (one run) | lead (one household) |
| Play (DollHouse), NoPathToDestination | 158 | 5 | 154 (one run) | objfailmemohh (#927) |

### 1.3 Sims in one interaction past 3 sim-hours while routing (`sim_health`)

| interaction | snapshots | Sims | worlds | covered by |
|---|---|---|---|---|
| VisitCommunityLot (NPC) | 49 | 40 | BP, IP, SV, AP | lead: the same Sims run other interactions in between, so the metric may join several instances (needs an instance id in `sim_health`) |
| GoToLot (raccoons, wild horses) | 34 | 16 | every world | wildstuck / wildlotskip (partly) |

### 1.4 Script errors (33 files)

25 are ErrorTrap "destroyed object" corrections. 6 are `Motive.UpdateMotiveWithDecay` IndexOutOfRange in Sims
University (covered: termlenguard, docs/692 §2). 1 is `ActiveTopic.CompareTo` reaching the interpreter depth limit
inside `Array.Sort` (lead). 1 is a SACS timeout in `Bed_BeReadToSleep`.

## 2. frontdoornull / frontdoornullhh

**Bug [verified decompiled Lot.cs].** `Lot.GetFrontDoor` caches its answer in `FrontDoorCalculatedValidated`. EA
clears the flag at build/buy exit (LotManager), lot import and `SetFrontDoor`. EA caches every outcome but one:

- a found door is cached (`SetFrontDoor` + flag);
- an override ask with no door is cached (`FrontDoorOverrideValidated = true; return null;`);
- the calculated path has the early exit `if (FrontDoorCalculatedValidated) return null;` for a cached "no door".

The one it misses: when the calculated search finds no door (every door's room fails `ValidateRoomForFrontDoor`, or
there is no door) and there is no shell door, it returns null with the flag still clear. Every later
`FindFrontDoor` on that lot then repeats the whole search: `GetObjects<Door>`, two `GetRoomConnections` per door,
and per room `ValidateRoomForFrontDoor`, which walks `GetInformationAboutRoom` / `GetConnectedRooms` and runs three
`CountObjects` queries. `FindFrontDoor` runs on every community visit, GoHome, doorbell and route to a lot.
EA's sibling `Lot.PlanRouteIntoLot` caches its "none" the same way the fix does: the flag is set first and the
location stays `Invalid`.

**Measured.** The only full stacks for the 14 `World_GetConnectedRoomsImpl` frames (~0.94 s each, 7 runs) are
`VisitCommunityLot.Run > FindFrontDoor > GetFrontDoor > ValidateRoomForFrontDoor > GetConnectedRooms`. How many lots
are searched again is unknown until the first run; counter 8112 in the off arm measures it.

**Fix.** A swap of `Lot.GetFrontDoor(eFrontDoorType)` calls EA's body and then sets EA's own flag when the search
ran and found nothing (`FrontDoorNullCore.Decide`). The next call takes EA's early null exit, so the answer is the
same as EA's (null). Exemptions:

- a lot with an electronic gate is left to EA, because the search skips open gates and a gate's state changes outside build/buy;
- the player's household lot (or any lot while no household is active) needs `frontdoornullhh`;
- calls on the AutShadow worker are not touched.

**Propagation.** AutShadow's tier-2 front-door answer (`AutShadowCore.T2FrontDoor`) aborts while the calculated
flag is clear. A lot cached by this fix is answered null on the worker instead. A semgrep rule
`cache-flag-only-on-hit` (tools/static/ea-gameplay-logic.semgrep.yml) finds this shape. Over the decompiled gameplay
assemblies and mods/ts3fixes it hits only `Lot.GetFrontDoor`. Semgrep parses about a quarter of the decompiled C#,
so this is a lower bound. `Lot.FindApartmentDoor` is uncached by design, because it reads `door.IsLocked`.

**Counters** 8110-8116 (8117-8129 spare): 8110 nulls cached, 8111 calls answered by EA's flag on a lot this fix
cached, 8112 would cache (off), 8113 gate lots left to EA, 8114 household lots without hh, 8115 errors, 8116 lines.
Log: `frontdoornull: <lot> (<n> doors): no front door, cached after search <k>` (on), or `... search <k> (off: EA
searches again)` at searches 1, 2, 10 and 100.

**Checks.** Offline: `node tools/selftest/frontdoornull/run.ts`. Live: repro `frontdoornull-check`
(`FrontDoorNullCheck run`, FindFrontDoor twice per lot; off BROKEN or N/A, on FIXED). Soak evidence: 8112 in the off
arm is the number of repeated searches the fix removes.

### 2.1 Game run s2460 (Sunset Valley, package with the switch on at load, then off, then on)

- In the first minute with the switch on, 11 lots were cached and EA's flag answered 301 calls (8111) that would
  otherwise each have been a full search.
- Off arm, 4 minutes of fast play: 12 natural repeat searches (8112), plus 72 from the check. Check verdict
  `BROKEN (36 of 47 lots searched again)`.
- On arm: `FIXED (47 lots answered from the flag)`. 8111 reached 373. Errors (8115) 0, gate lots 0, household
  lots 0.
- Sunset Valley has 47 lots without a front door. Most have no door at all, where a repeat search is cheap
  (`GetObjects<Door>` comes back empty). The costly ones are lots with doors whose rooms all fail validation:
  Central Park 2 doors, Landgraab Industries Science Facility 5, Le Petit Shark Pool Center 4, Hogan's Diner 2,
  Outstanding Citizen Warehouse 1.
- The hitch time this saves is not measured yet. That needs a timed off/on soak.

## 3. Leads (not built)

- `AutShadowNative.ImageSha` (ours): the SHA-256 of the game modules at the first GuardSweep, ~1.2 s on the sim
  thread once per load (20 runs after live mode, 92 in total). It could hash on a worker or cache by module
  size/MVID. This is a native change (CI).
- `Lot.ValidateRoomForFrontDoor` marks a room as visited when it is popped, not when it is pushed. A room reached
  from two rooms in the stack is counted twice in the quadrant total and the connected-room count, so marginal
  rooms can pass. Fixing it changes which door EA picks, so it needs a run.
- `Object.GetType` / `Query_GetObjects` / `Query_CountObjectsOnLot` hitches (36 s, 22 runs) have no caller in
  live-mode logs. A soak with full live-mode script stacks would name them.
- VisitCommunityLot hours-long in `sim_health` (§1.3): add an interaction instance id to `sim_health` first.
- `ActiveTopic.CompareTo` interpreter depth limit inside `Array.Sort` (1 file).

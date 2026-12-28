# 960. Hot-call caller census: who calls `World_FindGoodLocation` and `Query_GetObjects` in play (docs/901 B4) (2026-12-04)

Status: built, default off. Census `hotcallcensus` run in game (s1400, s1401). Fixes `safespotnonestop`, `watchdogactors`,
`horseshoeactors` measured off/on in one storm pair (s1401); `safespotradius` measured in two storm pairs (s1402, no
clear gain); `carpetfailmemo` / `carpetfailmemohh` and `paparazziradius` built from code + census, **not yet run in game**.
Run s1403 (SafeSpot: `safespotnonestop` + the existing `safespotnospot`, two pairs) was queued, not read here. Counter slots 5720-5739. Data: run logs under the local run folder (not committed).
Tools: `tools/harness/hotcall-join.ts` (join with docs/872), `reflect_call Ts3Fixes.Fixes.HotCallCheck result|fixes|reset`.

2026-12-28: `safespotnonestop`, `watchdogactors`, `horseshoeactors` are ON by default (measured in s1401, §5). Repro `cheapown-force`
(Isla Paradiso) compares the two passes' lists with the full world search, also with a player at a court; passed in game 2026-12-28 (solo-2210d): Sims 3,224 -> 3 us, 0 missed; courts 5,250 -> 48 us, found while a Sim comes or queues.

## 0. Short answer

- The stall watch cannot name these callers: in 1,201 run logs, 1,770 of 1,866 `World_FindGoodLocation` stall samples
  end at the call itself (no managed frame above it) [measured]. A managed census can.
- **In an Isla Paradiso route storm, 83 % of `FindGoodLocation` time is ours**: `Fixes.SafeSpot` (the landing-spot
  search of the trip shortcuts) took 15.3 s of 18.5 s in 10 min (s1400), with 97 calls >= 50 ms and one of 464 ms
  [measured]. By caller tag (s1401 off arm): `visit` 5.4 s, `gohome` 2.9 s, `gotolot` 0.9 s, `visitlot` 0.5 s.
- `Query_GetObjects` has no single hitch-sized caller in play (max 19 ms per call); its cost is steady: ~3 ms per call
  whatever the type, because the native query walks every object of the world [measured: GetObjects<Sim> 3.1 ms,
  GetObjects<HorseshoeCourt> 2.9 ms per call; inferred: walk cost].
- Of the 41 top callers (top 30 by total + top 30 by max, merged), **33 are not covered by docs/872** (§3). The top three
  by total are all ours, and three cuts of them are built (§4); off/on: GetObjects time -31 % (5.3 -> 3.6 s per 10 min),
  failed SafeSpot searches halved (36 -> 18), SafeSpot FGL time -9.5 % (9.8 -> 8.9 s). No hitch change shown (§5).
- EA callers with the longest single calls (hitch-sized, not covered): `CaregiverRoutingMonitor.TeleportChildHome`
  (291 ms), `Sim.AttemptToFindSafeLocation` / `FindPositionNearFrontDoor` (286 / 296 ms), `FollowCelebrity.RouteCloseToSim`
  (241 ms), `SpiritMaker.MoveToNewLocation` (89-219 ms, 78 of 125 calls fail). Not fixed here (§6).

## 1. Method [built]

`HotCallCensus.cs` swaps the three managed bodies that hold the two script-to-native calls:
`ScriptCore.World.FindGoodLocation`, `ScriptCore.World.FindGoodLocationOnWorld` and `ScriptCore.Queries.GetObjects(Type)`.
Each call is timed (µs); the stack is walked for every call >= 1 ms and for 1 in 8 shorter ones (weighted x8). Key: the
first two frames above the wrappers (`ScriptCore.*`, `Sims3.SimIFace.*`, `Sims3.Gameplay.Queries`, our pass-through hook
frames); a `GlobalFunctions.FindGoodLocation*` helper on the way is kept as "via"; a `SafeSpot` caller gets its shortcut
tag (`[visit]`, `[gohome]`, ...). Per row: calls, total ms, max ms, calls >= 50 ms, failed searches. One `hotcall:` log line
per call >= 50 ms (capped). Swaps go in only with tuning `kHotCallCensus` (a test package); `swap-stack-audit`: no path to
a yield. Overhead: 4,321 stack walks in 10 min cost 22 ms [measured, counter 5725].

Runs: Isla Paradiso, new game from the world file, ts3native ci-47036744316 + shipped ini + stall-watch / hitch keys,
ts3fixes at upstream-main defaults + census, route storm (seed 156, 40 Sims, repeat 30 s), census reset at storm start,
read after 10 min. s1400: census only. s1401: arm a census only, arm b + `safespotnonestop watchdogactors horseshoeactors`.

Check against the hitch report (B4 proof rule: within 20 %) [measured]: s1400 census calls >= 50 ms = 15.4 s vs the
report's `World_FindGoodLocation` sampled share 12.3 s (-20 %, at the limit). s1401 arm a: 7.8 s (>= 50 ms) and 2.7 s
(>= 150 ms) against 4.9 s; the report's share (hitch frames >= 150 ms, shared over their samples, load included) sits
between the two cuts, so the rule holds for s1400 only. The census measures calls, the report frames: several SafeSpot
searches can share one frame.

## 2. Callers, s1400 (10-min storm), merged top 30 by total and by max

| # | call | via | caller < caller2 | calls | total ms | max ms | >= 50 ms | docs/872 |
|---:|---|---|---|---:|---:|---:|---:|---|
| 1 | FGL | FindGoodLocation | `Fixes.SafeSpotBody < Fixes.SafeSpot` (ours) | 795 | 15345 | 464 | 97 | no |
| 2 | GetObjects<Sim> | - | `StuckWatchdog.Simulate` (ours) | 384 | 1206 | 19 | 0 | no |
| 3 | GetObjects<HorseshoeCourt> | - | `Fixes.HsPass` alarm (ours, horseshoesolo) | 396 | 1163 | 12 | 0 | no |
| 4 | GetObjects<IBoat> | - | `AlarmTimerCallback.Invoke < Lot.Simulate` | 267 | 744 | 8 | 0 | no |
| 5 | GetObjects<Sim> | - | `CallPet.Definition.FindPetsForSimPicker < Test` | 257 | 741 | 6 | 0 | no |
| 6 | GetObjects<Urnstone> | - | `SimDescription.Find < CauseEffectService.IsTimeTravelerInUse` | 232 | 732 | 6 | 0 | yes (Find) |
| 7 | GetObjects<MinorPet> | - | `InsectSpawner.SpawnObject < ObjectSpawner.TriggerSpawn` | 188 | 658 | 9 | 0 | no |
| 8 | FGL | - | `Fixes.RrNearby < FindGoodLocationNearby` (ours, fglnonescan) | 33 | 606 | 225 | 3 | no |
| 9 | FGL | - | `SpiritMaker.MoveToNewLocation < MakeSpirit` | 99 | 597 | 89 | 3 | no |
| 10 | GetObjects<Wildflower> | - | `InsectSpawner.SpawnObject < TriggerSpawn` | 163 | 575 | 7 | 0 | no |
| 11 | FGL | - | `CaregiverRoutingMonitor.TeleportChildHome < AlarmCallbackInternal` | 7 | 533 | 291 | 3 | no |
| 12 | GetObjects<RabbitHole> | - | `Fixes.RhHolesOfType < CcStatic.GetRabbitHolesOfType` (ours) | 126 | 532 | 10 | 0 | no (row is EA's) |
| 13 | FGL | FindGoodLocation | `FollowCelebrity.RouteCloseToSim < RunInteractionWithoutCleanup` | 23 | 517 | 241 | 3 | no |
| 14 | GetObjects<Urnstone> | - | `SimDescription.Find < GetIMiniSimDescription` | 156 | 501 | 7 | 0 | yes (Find) |
| 15 | GetObjects<MinorPet> | - | `SeedSpawnerRarity.SpawnObject < TriggerSpawn` | 133 | 474 | 7 | 0 | no |
| 16 | GetObjects<Wildflower> | - | `SeedSpawnerRarity.SpawnObject < TriggerSpawn` | 126 | 456 | 7 | 0 | no |
| 17 | GetObjects<UnchartedIslandMarker> | - | `UnchartedIslandMarker.GetDiscoveredAndUnchartedLots` | 130 | 381 | 6 | 0 | yes (AP-4 #4) |
| 18 | FGL | FindGoodLocation | `Sim.AttemptToFindSafeLocation < Placeholder.Rematerialize` | 13 | 352 | 286 | 1 | no |
| 19 | FGL | - | `Sim.FindPositionNearFrontDoor < Sim.AttemptToFindSafeLocation` | 4 | 309 | 296 | 1 | no |
| 20 | GetObjects<Urnstone> | - | `SimDescription.IsSimDescriptionIdUnique < MakeUniqueId` | 65 | 240 | 17 | 0 | docs/356 only |
| 21 | FGL | - | `Fixes.FglnScan < Fixes.RrNearby` (ours) | 12 | 220 | 110 | 2 | no |
| 22 | GetObjects<ServingContainer> | - | `Fixes.DpcPass` (ours, dish piles) | 64 | 215 | 5 | 0 | no |
| 23 | GetObjects<Urnstone> | - | `SimDescription.Find < HaveNFriendsOrBetterMajorDreamCheckFunction` | 71 | 214 | 6 | 0 | yes (Find) |
| 24 | GetObjects<MooringPost> | - | `Fixes.VlParkPass < VlHourly` (ours) | 66 | 208 | 5 | 0 | no |
| 25 | GetObjects<GameObject> | - | `Fixes.Objects < DeadRefSweepRun` (ours) | 57 | 204 | 6 | 0 | no |
| 26 | GetObjects<ParkingSpace> | - | `Fixes.VlParkPass < VlHourly` (ours) | 66 | 203 | 6 | 0 | no |
| 27 | GetObjects<Urnstone> | - | `SimDescription.Find < CelebrityManager.get_Owner` | 65 | 199 | 10 | 0 | yes (Find) |
| 28 | GetObjects<Urnstone> | - | `SimDescriptionEnumereator.Reset < .ctor` | 62 | 195 | 5 | 0 | no |
| 29 | GetObjects<DaylightLight> | - | `DaylightLight.OnUpdateLighting < AlarmTimerCallback.Invoke` | 49 | 193 | 6 | 0 | yes |
| 30 | GetObjects<Sim> | - | `Fixes.ExitCbSweepPass` (ours) | 66 | 190 | 5 | 0 | no |
| 31 | GetObjects<IRoleGiver> | - | `RoleManagerTask.FillRoleGiverObjects < Simulate` | 44 | 146 | 9 | 0 | yes (AP-4 #5) |
| 32 | GetObjects<MinorPet> | - | `RockGemMetalSpawner.SpawnObject < TriggerSpawn` | 39 | 146 | 7 | 0 | no |
| 33 | GetObjects<Sim> | - | `Ts3Agent.Handlers.StormCandidates` (test harness) | 40 | 129 | 11 | 0 | no |
| 34-41 | FGL | various | `FollowCelebrity` (loop), `SocialInteractionB.Run`, `SendSimHome`, `BeReanimatedSolo`, `MagicGnomeBase.WarpTo`, `DoReset`, `Homework` | 1-19 | 14-104 | 11-64 | 0-1 | no |

Calls are estimates for rows of short calls (1 in 8 walked, x8). s1401 arm a adds one EA row not seen in s1400:
`PetPlayOnCarpet.GetCarpetLocation < Run`, 32 FindGoodLocationNearby calls, 986 ms, **32 of 32 failed** (§4.4).

## 3. Join with docs/872 [measured, `hotcall-join.ts`]

Covered by docs/872's AP table: `SimDescription.Find` (rows 6, 14, 23, 27: `simdescindex`, docs/359),
`UnchartedIslandMarker.GetDiscoveredAndUnchartedLots`, `DaylightLight.OnUpdateLighting`,
`RoleManagerTask.FillRoleGiverObjects`. In docs/356 only: `SimDescription.IsSimDescriptionIdUnique`.

`RhHolesOfType < CcStatic.GetRabbitHolesOfType` is EA's `RabbitHole.GetRabbitHolesOfType` under our pass-through hook,
so it is docs/872's row too (the join matches a renamed hook by its unique method name).

Not covered (32 rows). Ours (11): SafeSpot, StuckWatchdog, HsPass, RrNearby / FglnScan, DpcPass, VlParkPass
(x2), DeadRefSweep, ExitCbSweepPass, the agent's StormCandidates. EA (21): the `FindGoodLocation` callers of §0 and rows
34-41; `GetObjects` from `Lot.Simulate` alarms (IBoat), `CallPet.FindPetsForSimPicker` (a pie-menu / autonomy test),
the spawners (InsectSpawner, SeedSpawnerRarity, RockGemMetalSpawner: MinorPet, Wildflower), `SimDescriptionEnumereator`.

## 4. Fixes (§4.1-4.3 ON since 2026-12-28, the others default off)

### 4.1 `safespotnonestop` (Fixes.cs `SafeSpotBody`; counters 5730 stopped / 5731 would)
SafeSpot makes up to three fresh `FindGoodLocation` tries from the same start. `safespotdedupe` (ON, docs/808) stops a
retry that repeats a found spot, not one that repeats "none". With no yield between tries (`safespotyield` off) the retry
is the same deterministic search [verified in s1401 arm a: 24 retries after none, 0 found a spot (counter 1479)], so
after a fresh search finds nothing the fresh tries stop. Exact: same answer, fewer whole-lot searches. SafeSpot is only
reached for unseen townies (trip shortcuts), so no household variant.

### 4.2 `watchdogactors` (RouteFixes.cs `WatchdogSims`; counter 5732)
The stuck watchdog (ours) ran `Queries.GetObjects<Sim>()` every 10 sim-minutes. It now copies EA's `LotManager.Actors`
(every Sim placed in the world, dropped on destroy [verified, decompiled: `LotManager.AddObjectToLot` /
`RemoveObjectFromLot`]). Same Sims for every case the passes act on (a never-placed Sim is not routing, and `CheckIdle`
skips Sims not in the world); only the order differs, which decides which still NPCs get the 16 route checks of a pass
first. Household Sims are skipped by both passes, so no household variant.

### 4.3 `horseshoeactors` (HorseshoeSolo.cs `HsCourts`; counters 5733 passes / 5734 courts / 5735 errors)
The horseshoesolo pass (ours) ran `Queries.GetObjects<HorseshoeCourt>()` every 10 sim-minutes, even with nobody
playing. It now reads the courts that a Sim's running or queued interaction targets, plus courts that still had a queue at
the last pass. Gap [inferred]: a court whose queue holds only Sims that left before any pass saw them, with nobody coming,
is read again once a Sim comes to play there (nobody waits on it meanwhile). The pass's actions are unchanged.

### 4.4 `carpetfailmemo`, `carpetfailmemohh` (CarpetFailMemo.cs; counters 5736 memo answers / 5737 stored / 5738 household exempt / 5739 errors)
[verified, decompiled] `Sim.PetPlayOnCarpet`'s test passes when the pet's room has any carpeted tile, but `Run`'s
`FindGoodLocationNearby` (same position / same room, locator on carpet) can find no free spot; `Run` fails and the pet
picks it again later (a fail loop: 32 of 32 failed in 10 min, s1401 arm a). The swap of `GetCarpetLocation` remembers a
failed search per (lot, room, species, age) for 10 sim-minutes and answers false at once, only in rooms with no rug (so
EA's body makes no random draw it would skip). A success forgets the key. Household and selected pets keep EA's search
unless `carpetfailmemohh` is on. Staleness: a carpet spot freed inside the window is found up to 10 sim-minutes later.
**Built from code + census, not yet run in game**: the case showed up in one of three storms, so a storm off/on would
likely be hollow; it needs a pet household repro (a room with carpet tiles all blocked).

### 4.5 `safespotradius` (Fixes.cs `SafeSpotParams`; tuning `kSafeSpotRadius` 12 m; counter 5729)
SafeSpot's searches get `MaximumSearchRadius` = 12 m. [verified, docs/671] the native spiral tests the radius per tile before
the placement tests, so a spot within 12 m is the same spot; a farther one is not used and the caller runs the game's trip.
Measured (s1402, two pairs, §5.1): no clear gain. Max single SafeSpot call stayed 253-299 ms (a 12 m disc still holds
hundreds of tiles x 8 facings), and 46-52 spots per 10 min that EA's search finds lie past 12 m (lost shortcuts, more EA
trips). Kept, off; not recommended.

### 4.6 `paparazziradius` (PaparazziRadius.cs; counts in `HotCallCheck fixes`, no counter slots left)
[verified, decompiled] `RolePaparazzi.FollowCelebrity.RouteCloseToSim` searches from the celebrity (room-bound, a managed
`IsValidPaparazziPosition` check per candidate, no radius; 241 ms single calls in s1400). The follow loop routes again
as soon as the paparazzo is farther than `kRefollowCelebrityRange` (10 m) from the celebrity, so a spot found farther out
buys a walk and a new search at the next check (a futile re-route loop). The swap runs EA's step order with the search
bounded to that range: the same spot when EA's lies within it, else EA's own no-spot path (wander and idle, or end the
follow). NPC actors only (household, selected and unknown-scope actors keep EA's body). **Built from code + census, not yet
run in game**; needs a celebrity household with paparazzi (EP Late Night) to show.

## 5. Off/on, s1401 (same package, same seed, arm b = the three switches of §4.1-4.3) [measured]

| | arm a (off) | arm b (on) |
|---|---:|---:|
| GetObjects ms / calls (census, 10 min) | 5,283 / 4,041 | 3,634 / 3,414 |
| watchdog GetObjects<Sim> row | 893 ms | gone (459 passes on Actors) |
| horseshoesolo GetObjects<HorseshoeCourt> row | 791 ms | gone (473 passes, 0 courts in play) |
| SafeSpot FGL ms (visit + gohome + gotolot + visitlot) | 9,791 | 8,861 |
| SafeSpot failed FGL searches | 36 | 18 |
| fresh retries after none / stopped | 24 / 0 | 0 / 18 |
| FGL ms, all callers | 12,482 | 12,299 |
| errors (census, fixes) | 0 | 0 |
| hitches >= 150 ms, whole session (load included) | 60, 49.2 s | 69, 52.2 s |
| `World_FindGoodLocation` leaf hitches | 4, 1.7 s | 5, 2.6 s |

Reading: the GetObjects cut (-1.65 s per 10 min, about 0.3 % of the sim thread) and the SafeSpot repeats are gone as
designed. Hitches did not move outside run-to-run noise (one pair, whole-session report including the world load); no
smoothness claim is made from them. FGL in arm b also had 1.6 s of `FglnScan` (ours, `fglnonescan`), absent in arm a:
storm variation in which lots the shortcuts hit.

### 5.1 `safespotradius` off/on, s1402 (two pairs, same seed; b/b2 = `safespotnonestop safespotradius`) [measured]

| arm | SafeSpot FGL ms | max ms | calls >= 50 ms | failed | spots past 12 m (off) / none within (on) | hitches (whole session) | FGL leaf hitches |
|---|---:|---:|---:|---:|---:|---:|---:|
| a (off) | 9,446 | 212 | 65 | 30 | 46 | 55, 44.3 s | 4, 1.3 s |
| b (on) | 8,340 | 253 | 55 | 51 | 53 | 72, 50.2 s | 4, 1.8 s |
| a2 (off) | 15,234 | 408 | 103 | 66 | 52 | 132, 80.6 s | 11, 5.3 s |
| b2 (on) | 9,322 | 299 | 62 | 63 | 57 | 71, 68.0 s | 3, 1.4 s |

Reading: the two off arms differ by 60 % (9.4 vs 15.2 s) on the same seed, so one pair proves nothing; the means (off 12.3 s,
84 slow calls, max 408; on 8.8 s, 58.5 slow calls, max 299) lean to the switches but within that spread. The radius does not
bound the worst call as hoped, and it turns far finds into failures (51-63 failed searches on vs 30-66 off).

Stability (user request 2026-12-04): no script error or exception names any census caller in s1400 / s1401; the only
stale-state pattern seen is the pet carpet fail loop (§4.4). Census errors 0.

## 6. Next, and the EA single calls looked at

- SafeSpot remains the real FGL budget. The four ideas, against what exists: a per-lot spot cache is `safespotreuse`
  (exists, off, unproven); spreading over frames is `safespotyield` (exists, off; it splits one call's searches over ticks
  but not a single 300 ms search); the failure memo across calls is `safespotnospot` (exists, off, hollow repros); a cheaper
  first search is `safespotradius` (§4.5, no clear gain). Next: the queued s1403 (`safespotnonestop` + `safespotnospot`) and
  then `safespotreuse`, each with two pairs, since one pair is inside run-to-run spread (§5.1).
- `CaregiverRoutingMonitor.TeleportChildHome` and `Sim.AttemptToFindSafeLocation` / `FindPositionNearFrontDoor` /
  `FindRoutablePointInsideNearFrontDoor` [verified, decompiled]: the reset / rematerialize / child-home placement near the
  front door of the Sim's lot, unbounded. Rare (4-13 calls per 10 min), they place household Sims and children where the
  player sees them, and no exact cut exists (a radius changes where they land). Not built.
- `SpiritMaker.MoveToNewLocation` [verified]: up to 20 tries, each from a new random point (`Lot.GetRandomPosition`) with
  `StayInRoom`; the 62 % failures are random points in full rooms. A cut would change the random draws (EA design). Not built.
- `FollowCelebrity.RouteCloseToSim`: built, §4.6.
- The other ours-and-uncovered GetObjects passes (RhHolesOfType, DpcPass, VlParkPass, DeadRefSweep, ExitCbSweepPass) each
  cost ~0.2 s per 10 min; the same "list instead of world query" shape applies (docs/901 §1.1 "a whole-world scan where a
  lot or a list would do").

## 7. Siblings (user rule 2026-12-04)

Rules in `tools/static/`: `hotcall-siblings.semgrep.yml` (hc-world-scan: world-wide `GetObjects<T>()`) and
`hotcall-fgl-retry.astgrep.yml` (hc-fgl-retry-loop: a placement search inside a loop, the §4.1 shape).
- hc-world-scan over `mods/ts3fixes/src`: 139 sites in 60 files, most in on-demand checks. Hot in play by the census (each
  ~0.2 s per 10 min on Isla Paradiso), leads, not fixed: `DpcPass` (dish piles, ServingContainer), `VlParkPass` (MooringPost,
  ParkingSpace), `DeadRefSweepRun` (GameObject), `ExitCbSweepPass` (Sim). The two hot ones are fixed (§4.2, §4.3).
- hc-fgl-retry-loop over `mods/ts3fixes/src`: 2 hits (HiddenRoomChecks, EventChecks), both test aids that take a new start per
  try: not the shape. SafeSpot's loop is not matched (its start is chosen in the loop) and is fixed by §4.1.
- hc-fgl-retry-loop over the local decompile (Sims3GameplaySystems + Objects): 48 sites. The only one hot in the census is
  `SpiritMaker.MoveToNewLocation` (new random start per try: not the shape). The rest are leads for a census in other worlds
  (spawners, meteors, weather stone, time portal, resort, carry systems).

## 8. What this does not claim

- One world (Isla Paradiso) and one off/on pair; calm households call SafeSpot less.
- The hitch-report match of B4 holds for s1400 (-20 %), not for s1401 (§1).
- `carpetfailmemo` and `paparazziradius` have not run in game; `safespotradius` showed no clear gain.
- s1402 shows that one 10-min storm pair is inside run-to-run spread for SafeSpot time; s1401's §5 numbers are one pair.

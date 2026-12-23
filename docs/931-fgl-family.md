# 931. The FindGoodLocation family: native search, managed wrappers, callers, bugs, and `fglnmemo` / `fglnadjroom` / `fglropfloor` / `fglsocialmid` (2026-12-04)

Status: built, default off. `fglcensus` (measurement only), `fglnmemo` / `fglnmemohh`, `fglnadjroom` / `fglnadjroomhh`,
`fglnsaneany` / `fglnsaneanyhh`, `fglropfloor` / `fglropfloorhh`, `fglsocialmid` / `fglsocialmidhh` (ts3fixes,
`FglFamily.cs`, `FglFamilyCore.cs`). Counter slots 6100-6135 (6136-6139 reserved). Runs s1590 (storm off/on).
Branch `post/fgl-1204`. Scope split: docs/960 (post/hotcall-1204) owns our SafeSpot search and the EA callers
`TeleportChildHome`, `AttemptToFindSafeLocation` / `FindPositionNearFrontDoor`, `FollowCelebrity.RouteCloseToSim`,
`SpiritMaker.MoveToNewLocation` and `PetPlayOnCarpet` (`carpetfailmemo`); this doc owns the search itself and every
other caller. Earlier work it builds on: docs/671 (`[FglProf]`, `[FglFacing]`, `[FglMemo]`), docs/682 (`[FglInside]`,
`fglinbound`), docs/675 (`fglnonescan`, ON since 2026-11-28; `fglnnearspot`, parked), docs/872 and docs/676 (no FGL
rows: their world-loop and precompute work does not touch this search).

**Proof status: built from code + log evidence, NOT YET RUN IN GAME** (user 2026-12-04: build now, test later). Offline:
Roslyn build, `tools/selftest/fglfamily` (memo, room, floor and social-step rules), fix-repro-check, proven-fixes,
swap-stack-audit (one new swap, `GlobalFunctions.PlaceObjectOnLot` for `fglropfloor`, with a stub; the rest live in the
existing `FindGoodLocationNearby` swap), pr-preflight. Queued, not read: s1590 (Isla Paradiso
10-min route storm, arm a `fglcensus`, arm b + `fglnmemo fglnmemohh fglnadjroom fglnadjroomhh`; driver
`FglFamilyCheck result` -> `s1590-fgc-<arm>-10min.txt`). `fglnsaneany` is in that package but off in both arms.

## 0. Short answer

- The native search is a square spiral from the start tile that never stops at the radius and ends only after
  8 x (larger lot side) steps in a row off the lot; every in-lot tile that passes the cheap tile checks gets up to 8
  placement tests (one per facing). A failed search therefore walks every tile of the lot plus one ring outside and
  places the object up to 8 times on every free-looking tile: 50-650 ms per failed search on a 64 x 64 lot [verified,
  Ghidra `0xB470C0`; measured docs/671, docs/682]. The avoidable native cost is the facings; `[FglFacing]` (docs/671 §10)
  already removes it, proven (docs/680: 21,752 shadow compares, 0 differences) but `Enabled=0` in the shipped ini.
- `GlobalFunctions.FindGoodLocationNearby` (~150 EA call sites, 96 with the 3-argument "All" overload) can run up to
  five such whole-lot searches per call (same room, indoors, outdoors, same lot, anywhere); `fglnonescan` (ON) merged
  three of them. What is left: repeats of the same failing call, an EA bug in the adjoining-rooms stage, and a last
  stage that drops every constraint.
- **EA bug (verified)**: the adjoining-rooms stage reads `obj.RoomId` of the object being placed, which is -1 for an
  object never placed (`GameObject.mRoomId = -1`, set only by `InternalOnSetRoomAndLevel`). Every jig is made with
  `CreateObjectOutOfWorld`, so for jigs the stage never runs; for a reused object it searches next to its old room.
  -> `fglnadjroom`.
- **Repeats (logs)**: s1401 arm b, one jig, 4 calls of 232-246 ms in a row, "0 spots passed, EA's anywhere stage failed";
  docs/671 profile: `UseLaptopHere` 4 x 51-58 ms from one start, 0 passing tests on 1,300 tiles. -> `fglnmemo`.
- **Unconstrained fallback (logs)**: 22 gameplay-jig calls (one count per phase log, all phases to 2026-12-04) reached
  EA's "anywhere" stage after the lot had no spot under the caller's rules (Jig 10, SocialJigOnePerson 11,
  SocialJigTwoPerson 1); 8 of them "found one", i.e. a spot that failed `Routable` or `PreferEmptyTiles`; 14 failed
  outright after up to four whole-lot walks. -> `fglnsaneany`, `fglnmemo`.
- **`PlaceObjectOnLot` 100 % fail (logs + code)**: EA's caller, most likely the Play Catch jig; outdoor-only placement
  with no floor given starts most tries in the air above the yard. -> `fglropfloor` (+ census rows that name it).
- **Outdoor social jig from the mailbox (code)**: no mailbox, no social; with one, the Sims walk to it. -> `fglsocialmid`.

## 1. The native search [verified: Ghidra DecompileTo of `0xB470C0`, `0xAFE3B0`, `0xB0E130` on the repack exe]

Entry `World_FindGoodLocation*` IC -> `0xB0E130` (builds the record, docs/671 §2) -> `0xB470C0(record, outPos, outFacing,
outAngle)`.

- **Start**: the lot of the record (`+4`); `0xAF90F0` converts the start to lot tile coordinates; the tile's light-
  blocking and platform room ids are read once (`0xB499D0(.., 2|3, 1)`); a start outside `RequiredRoomID` with
  `StayInRoom` fails at once. `InitialSearchDirection` (`+0x18`) picks one of 8 spiral variants.
- **Walk**: `0xAFE3B0` steps a square spiral by `OffsetScale` tiles (ring by ring; with `DirectionToSelect != -1` a
  straight line that stops at the lot's bounds instead). Tile coordinates are **bytes** (`(char)offset + (char)base`):
  lots up to 127 tiles a side; a ring past 128 wraps to negative and counts as off-lot.
- **Stop**: only on success, or when the count of consecutive off-lot steps reaches `8 x max(lot width, depth)`
  (`local_484`). An in-lot tile resets the count **before** the radius test, so `MaximumSearchRadius` does not end the
  walk: tiles past it are stepped over one by one (cheap: lot test + one float compare). Steps for a failed search from a
  point at distance D from the farthest lot edge: about `(2D+1)^2 + 8 x side` (12,154 visited for a 64 x 64 lot from
  (31, 54), docs/682 §1).
- **Per tile, in order** (fail-fast, all cheap): in the lot (`0x869360` / `0x807B30`, `ret 4`), radius, `0xB4AE00`,
  `PreferEmptyTiles` (`+0x2E`: `0xB44B00`, objects on the tile), the start-lot tile check (`+0x2C`), `StayInRoom`
  (`+0x2D`: same light-blocking room as the start), `RequiredRoomID`, `StayInPlatformRoom`, `+0x30` (`0x634F10`, surface),
  then not on a portal/door tile unless `AllowInFrontOfDoors` (`0xAB2420`).
- **Placement tests**: a tile that passes gets up to 8 tests `0xB47040` (facing mask, random first facing `0x4FA840(8)`),
  or one with `ForceSameDirection`; each is the full footprint test of docs/671 §2 (seven checks per footprint part).
  The managed `PlacementCheckFunc` (IsInside / IsOutside / a caller's own) is asked only after a test passed.
- **Why a failed search is expensive**: no early exit exists for "this object fits nowhere": the walk covers every tile of
  the lot and tests every free-looking tile in every facing. With a managed check that refuses most passing spots (the
  indoors stage) it also pays the full test for every spot it then throws away (docs/682 §2).

What is avoidable natively, and what is already built:

| waste | share of a slow search | status |
|---|---|---|
| 7 more facings on a tile whose first facing failed the footprint test | 87 % of all tests (s152, docs/671 §10) | `[FglFacing]` v2, exact, proven in shadow (21,752 / 0) and on set (docs/680), **`Enabled=0` shipped**: recommend default on |
| placement tests on tiles the managed check refuses (IsInside) | 196 refused spots / 3,344 tiles (guitar) | `[FglInside]` + `fglinbound`, proven s227/s228, off |
| the walk past `MaximumSearchRadius` | lot test + compare per tile, < 1 ms | not worth a native patch: 6 EA sites set a radius (ObjectSpawner, MarineLifeBase, Jetpack, boat turn-around, Houseboat) |
| the same failed search repeated by its caller | 232-675 ms per repeat | managed, per caller: `fglnmemo` (this doc), `safespotnospot`/`safespotnonestop`, `carpetfailmemo`, `spawnerskip` |

No new native fix is built here: the one native waste worth a patch is already patched; turning `[FglFacing]` on is a
default change for the maintainer.

## 2. The managed family [verified, ilspycmd]

| wrapper | what it does | native searches per call |
|---|---|---|
| `World.FindGoodLocation(id, params, [ignore], out, out)` | the IC | 1 |
| `GlobalFunctions.FindGoodLocation(obj, params, out, out)` | IC on obj.ObjectId (88 sites) | 1 |
| `GlobalFunctions.PlaceAtGoodLocation(obj, params, deleteOnFailure)` | FindGoodLocation + SetPosition/AddToWorld (54 sites); swapped by `SpkPlaceHook` | 1 |
| `PlaceObjectOnLot` / `CreateObjectOnLot` | up to `MaxTries` (20) random `lot.GetRandomPosition` starts, PlaceAtGoodLocation each, `StayInRoom` | up to 20 |
| `CreateAtGoodLocation` | create + PlaceAtGoodLocation | 1 |
| `FindGoodLocationNearby` (7 overloads -> one body; ~150 sites) | up to 17 `TestObjectPlacement` probes at the point, then same room (`StayInRoom`), adjoining rooms (one search per door of the lot), indoors (IsInside), outdoors (IsOutside), same lot, anywhere (constraints `None`) | up to 4 + doors (3 + doors with `fglnonescan`) |
| `FindGoodLocationInSameRoom` | FGLN with SamePosition, SameRoom (14 sites) | 1 |
| `FindGoodLocationAlongRoute` | FGLN SamePosition every `step` metres along a route, `Sleep(0)` every 20 m | many |
| `FindGoodLocationOnWorld[AtCustomDepth]` | the off-lot IC (boats, sea) | 1 |
| `Sim.AttemptToFindSafeLocation` / `FindPositionNearFrontDoor` | reset / rematerialise placement (docs/960's scope) | 1-3 |

Social jigs: `SocialInteractionB.PlaceSocial` builds `SocialJigTwoPerson.CreateJigForTwoPersonSocial` out of world and
runs FGLN with `SamePosition | SameRoom` (`StayInRoom | Routable | TemporaryPlacement`) from the target, then from the
initiator (each refused past `kSocialJigPlacementLimit`), then `AdjacentRooms | SameLot` (indoors) or `SameLot` from the
lot's **mailbox** (outdoors), then gives up (`SocialResultCode` path-plan failure). One-person jigs (`UseLaptopHere`,
`Homework.CreateSoloJigAndRoute`, instruments `BandInstrument.MoveJigToGoodSpot`) use FGLN with `All`.

## 3. Callers, cost, fail rate

From docs/960's census (s1400, s1401: Isla Paradiso storm, 10 min each, FGL calls by managed caller) plus the
`fglnonescan:` lines of every logged phase (2026-11-20..12-04) and the docs/671 / 682 profiles. SafeSpot and the five EA
callers owned by docs/960 are listed for the whole picture only.

| caller | calls / 10 min | total ms | max ms | failed | owner |
|---|---:|---:|---:|---:|---|
| `Fixes.SafeSpot` (ours, trip shortcuts) | 795 | 15,345 | 464 | 36 (a) | docs/960 |
| FGLN through `fglnonescan` (`RrNearby` / `FglnScan`; jigs, guitars, laptops, homework, pets) | 33-45 + 1-12 | 418-2,228 | 614 | 17-26 | **here** |
| `SpiritMaker.MoveToNewLocation` | 82-125 | 263-597 | 219 | 54-78 | docs/960 |
| `CaregiverRoutingMonitor.TeleportChildHome` | 4-7 | 46-533 | 291 | 0 | docs/960 |
| `FollowCelebrity.RouteCloseToSim` | 13-42 | 76-621 | 241 | 0 | docs/960 |
| `Sim.AttemptToFindSafeLocation` (< `Rematerialize`, `DoReset`, NRaas) + `FindPositionNearFrontDoor` | 18-50 | 140-680 | 296 | 2 | docs/960 |
| `PetPlayOnCarpet.GetCarpetLocation` (FGLN) | 32 | 986 | 36 | **32 of 32** | docs/960 (`carpetfailmemo`) |
| `GlobalFunctions.PlaceObjectOnLot < CreateObjectOnLot` | 43-80 | 26-121 | 64 | **43 of 43, 80 of 80** | **here** (caller below the key: census `PAGL` row names it) |
| `SocialInteractionB.Run` (FGLN, social jigs) | 14-31 | 32-44 | 19 | 4 of 31 | **here** |
| `Sim.MoveToRoutablePointInsideNearFrontDoor < SendSimHome` | 3-8 | 35-138 | 63 | 2 of 5 | **here** |
| `Homework.CreateSoloJigAndRoute` | 2-9 | 8-83 | 65 | 1 of 4 | **here** |
| `Urnstone.GhostSpawn`, `HaveBabyHome.Run`, `MagicGnomeBase.WarpTo`, `BeReanimatedSolo`, `SnowWaterFight.TryCreateJig` | 1-11 | 7-84 | 84 | 0-1 | **here** |

Per-call cost of a failed FGLN: 20-250 ms (`fglnonescan:` lines, one scan; EA's stages before it add one same-room scan
outdoors). The `FglnScan` row's slow calls are guitar jigs (614 ms, a 21.4 m outdoor spot) and one jig failing 4 times in
a row (232-246 ms). Harness placements (`TVWall`, wall bulletin boards, `AnatomySkeleton`, `MobileRadioStation`,
`BeachTowel`, `BrainEnhancingMachineCollege`: ts3agent `buy_object` / `place_objects`) make most of the remaining
`fglnonescan:` lines and are not gameplay.

`fglcensus` (this branch) keys `FindGoodLocationNearby` and `PlaceAtGoodLocation` calls by the first two gameplay frames
(GlobalFunctions and our hooks skipped), so the hidden callers of the `RrNearby` and `CreateObjectOnLot` rows get names.
Read: `reflect_call Ts3Fixes.Fixes.FglFamilyCheck result` (rows `fgc calls | fails | total ms | max ms | >=50ms | memo |
key`), `reset`, `fixes` (counters). Measurement only: one stack walk per call (FGLN calls are 10s per minute).

## 4. Bugs

1. **Adjoining-rooms stage reads the placed object's room** [verified, ilspycmd `FindGoodLocationNearby`,
   `GameObject.RoomId` / `InternalOnSetRoomAndLevel`, `RoomConnectionObject.GetAdjoiningRoom`]. `GetAdjoiningRoom(-1)`
   answers 36863 for every door, so for a fresh jig the stage is dead and the call falls through to the lot-wide stages
   (the nearest free tile of the lot in spiral order, through walls, or the indoors stage's whole-lot walk). Hits every
   FGLN call with `AdjacentRooms` on a new object: the 96 three-argument and 36 `All` call sites, `SocialInteractionB`'s
   indoor fallback (`AdjacentRooms | SameLot`), `UseLaptopHere`, homework, instruments. Not counted in logs (no line
   names the stage); the fix's counters 6108/6111 count it.
2. **The same failing search repeated** [logs]: one jig 4 x 232-246 ms (s1401 b); `UseLaptopHere` 4 x 51-58 ms from one
   start (docs/671 profile); `PetPlayOnCarpet` 32 of 32 (docs/960). Callers re-pick the interaction and pay the
   whole-lot walk again with nothing changed.
3. **The last stage drops every constraint** [verified + logs]: `fglParams.BooleanConstraints = None` clears `Routable`
   too; 8 of 22 gameplay-jig calls in the logs ended with a spot from that stage after the lot had none under the caller's
   rules. Such a spot need not be reachable; the Sim's route to the jig then fails and the interaction ends after the
   walk attempt. Not counted in logs beyond the 8 lines (no route-fail line names the jig's stage).
4. **`PlaceObjectOnLot` failing 100 %** [measured, docs/960 census: 43/43, 80/80 FGL calls; caller inferred from code
   and logs]: the caller is EA's, most likely `PlayCatchObject.TryCreateJig` (Play Catch with a football, flying disc,
   beach ball or baseball: `CreateObjectOnLot(jig, actor.LotCurrent, ropParams)`). Why it: of the 26 `CreateObjectOnLot` /
   `PlaceObjectOnLot` callers, it is the only one an NPC reaches by autonomy on the lots the route storm sends townies to
   (the rest are scenarios the player accepts, opportunities, gnome alarms on the active lot, careers, telescopes); the
   storm (`lot`, `home`, `meet`, `boat`, `nopath`) only routes Sims, it never creates objects; and
   `PlayCatchSocialInteraction` runs in the same phases (s1402 phase logs). Not our harness. The census row `POOL ...`
   (this build) names it for sure in the next run. Cause [verified code, in-game share not measured]: its params are
   outdoor-only with no `ValidFloors`, so `Lot.GetRandomPosition` draws the level from 0-4 and returns the first level
   whose room at the point is outdoors (room 0, true on every level), with the ground's terrain type and then the
   height of that level: about 4 of 5 starts hang in the air above the yard. EA's other outdoor callers pass `{ 0 }`
   (`Rodents`, `InsectSwarms`, `MagicGnome`, `Telescope`, `AlchemyStation`, `BotMakingStation`, `Lot`); Play Catch,
   `HelpTimeTravelerOpportunity1`, `MeteoriteObject`, `BurialGround`, `Wildflower` and `AlienSituation` do not. Air
   starts alone would give about 80 % failed calls, not 100 %: a second cause on ground starts is open (lot kind:
   the jig is searched on `actor.LotCurrent`, which is the street's world lot on a sidewalk). The census counters
   6128-6134 split it: starts by level, starts with no solid floor, found / failed per level, world-lot calls.
   -> `fglropfloor`.
5. **Social jig outdoors goes to the mailbox** [verified, ilspycmd `SocialInteraction.SetupTwoPersonSocial` step 2]:
   two Sims outdoors whose spot is too close to a wall or object get their jig searched from the lot's mailbox
   (`SameLot`, any distance, no `kSocialJigPlacementLimit` check), so they walk to the mailbox to talk; on a lot
   without a mailbox (`Lot.FindMailbox` null: most community lots, the street) the social ends there
   (`PathPlanToToSocialTargetFailed`). Steps 0 and 1 search from each Sim's feet but keep a spot only within 6 m of the
   partner. Not counted in logs (no line names the step); counters 6119-6124 count it. -> `fglsocialmid`.

## 5. Fixes (ts3fixes, all default off, NOT YET RUN IN GAME)

All in the one `FindGoodLocationNearby` swap (`FglInBound.cs` `FibNearbyHook.NearbyHook` -> `FglFamily.cs FgfNearby`),
order census > memo > sane fallback > adjoining rooms > the existing chain (`fglnonescan` / `fglnnearspot`, `fglinbound`,
EA's body). With every switch off `FgfNearby` calls the chain at once (three switch reads). Household, selected and
unknown-scope Sims (the Sim whose task runs the search, `Fixes.HouseholdExempt`) keep EA unless the `hh` switch is on.

### 5.1 `fglnadjroom`, `fglnadjroomhh` (EA bug, exact to EA's intent)
When EA's stage would run (adjoining rooms asked, on a lot, start in a light-blocking room > 0) and the object's
`RoomId` differs from the start's placement-blocking room: EA's body runs the probes and the same room, then the stage runs
here word for word (doors of the lot, `GetAdjoiningRoom(startRoom, PlacementBlocking)`, rooms > 0 not yet searched, one
search per door from the door with `RequiredRoomID`, `StayInRoom` cleared), then the remaining stages through the chain.
Seen: a jig that does not fit in the Sims' room goes to the next room through a door, as EA wrote it, instead of the
nearest free tile of the lot (which can be behind a wall) or a far indoor room. Cheaper too when it hits: room-bound
searches test only that room's tiles. Counters 6108 runs, 6109 found, 6113 none, 6111 object in another room, 6110 exempt.

### 5.2 `fglnmemo`, `fglnmemohh` (spot cache + failure memo; "better, not identical")
Key: object type + OBJD instance (+ species/age for a Sim), ignore list, lot, start **tile** (x, z, level), strategies,
constraints, offset. Every stage past the probes is a native search from the start tile, so the key fixes the scan.
EA's probes at the exact point always run first. Then a spot stored < 60 sim-minutes ago is re-tested with
`World.TestObjectPlacement` and the call's own constraints (EA's probe test) and returned if it passes, else dropped and
the search runs; a failure stored < 10 sim-minutes ago answers false. Entries die on any build/buy enter
(`Fixes.sBbEpoch`, counted in `GameSpeed78.cs BbLockHook.EnterHook`), a lot move, a world load; 512 entries max.
Never returns a spot that fails the game's test now. Can differ from EA: a spot found earlier for the same start where
EA's scan could now find an earlier tile; a spot freed inside the 10-minute window is found later. Counters 6100 fail
answers, 6101 spot answers, 6102 stale spots, 6103/6104 stored, 6105 exempt, 6107 search ms saved, 6114 probes found first.

`fglnmemodrop` (2026-12-09, branch `post/searchstalls-1209`, own switch, default off, not yet run in game): a stored failure
also ends when an object within 6 m of the start (our number, not EA's; Sims, the placed object and the ignore list left
out) was added, removed or moved. Price: one object query of that radius per failure stored or used. Off = no query, a
failure ends only as described above. Counter 8784, `FglFamilyCore.NearPart` (self-check).

### 5.3 `fglnsaneany`, `fglnsaneanyhh` (relaxed but sane fallback)
Only for calls that ask for the anywhere stage with `Routable`: after every other stage failed, one lot search from the
start with the caller's constraints minus `PreferEmptyTiles` and `StayInRoom` (footprint test and `Routable` kept;
`IsOutsideEvenOnWorldLot` kept when outdoors was asked, as EA's stage does), then EA's stage if it fails too. Seen: the
jig on a free, reachable spot that may share a tile with a small object, instead of an unconstrained one. Cost: one
more lot walk on a path that already failed four; with `fglnmemo` it is paid once per window. Counters 6115 runs, 6116
found, 6118 EA's stage after, 6117 exempt.

2026-12-09 (log leads 1209b #6, branch `post/searchstalls-1209`, built from code, not yet run in game), own switch
`fglnsaneskip`, default off (off = the search always runs): the search is skipped when it cannot find more than EA's same-lot stage did: the caller did not ask for `PreferEmptyTiles` and the
searches include `SameLot`. Then its constraints are the same-lot stage's (EA clears `StayInRoom` before that stage,
`RequiredRoomID` -1, no check) or tighter (the outdoor check), and that stage already failed from the same start in this
call; a failed search walks every lot tile (§1), so the answer is the same failure. Counter 27362 skipped, 27363 would (switch off),
`FglFamilyCore.SaneUseful` (self-check). Not the PassOut storm case below: its jig asks for `PreferEmptyTiles`.

Read of the 12-07 IP runs (0226:2969-3038): `BuffExhausted.PassOut.Run` asks FGLN for its sleeping jig from the Sim's
feet up to three times per Run, and the Run repeats: four requests in about a minute from the same tile, each ~350 ms
(one scan 61 ms, 0 spots passed; the sane search ~110 ms; EA's anywhere stage 176 ms, nothing found). The three stages
are not repeats of each other (each has looser constraints than the one before, `PreferEmptyTiles` set); the repeat is
across requests, which is `fglnmemo`'s failure memo (off in those runs).

### 5.4 `fglcensus` (measurement only), §3.
Also a `POOL/<world|res|com>[/floor0] <object type> | <caller < caller>` row per `GlobalFunctions.PlaceObjectOnLot`
(new swap, `FgpPoolHook`, below `CreateObjectOnLot`) and, for each `PlaceAtGoodLocation` inside it, the start's level:
6127 calls, 6135 placed, 6134 on the world lot, 6128 starts above level 0 (6129 with no solid floor), 6130/6131 level-0
starts found / failed, 6132/6133 upper starts found / failed.

### 5.5 `fglropfloor`, `fglropfloorhh` (EA bug, bug 4; built 2026-12-04, NOT YET RUN IN GAME)
Swap `GlobalFunctions.PlaceObjectOnLot(IGameObject, Lot, RandomObjectPlacementParams)` (stub `PoolOrig`; it yields
when `ropParams.Yield`, row in docs/data/swap-stack-audit.csv). When the params are outdoor-only and give no
`ValidFloors`, `ValidFloors = { 0 }` (EA's own value in its careful callers), then EA's loop. Covers every sibling of
the shape at once (Play Catch, time-traveler power cell, meteorite, burial-ground weeds, wildflowers, alien drop).
Exempt unless `hh`: the task's Sim is household or unknown (`HouseholdExempt`), or the lot is the active household's
(or no active household is known). Seen: the Play Catch jig (and the others) on the ground of the lot instead of a
failed try in the air or a spot on a roof / balcony level. Counters 6125 set, 6126 exempt.

### 5.6 `fglsocialmid`, `fglsocialmidhh` (EA bug, bug 5; built 2026-12-04, NOT YET RUN IN GAME)
In the FGLN chain (no new swap; first in `FgfNearby`). A call is `SetupTwoPersonSocial`'s when the object is a
`SocialJigTwoPerson` with both Sims registered (`SocialJig.SimA` / `SimB`), the constraints carry `TemporaryPlacement` and
`Routable`, the partner is outdoors, and the start is exactly the starter's feet with `SamePosition | SameRoom` (step 1)
or the partner's lot mailbox with `SameLot` (step 2). The midpoint of the two Sims is used only when it is on the
partner's lot and outdoors (light-blocking room 0; `StayInRoom` keeps the search there).
- Step 1: EA's search runs first; its spot is kept if within `kSocialJigPlacementLimit` (6 m, read from the game) of the
  partner. Else one search from the midpoint (`SamePosition | SameRoom`); its spot is returned if within the limit,
  else EA's answer. This is what saves the social on a lot with no mailbox (counter 6124).
- Step 2: the midpoint (`SamePosition | SameRoom | SameLot`) first, EA's mailbox start if it finds nothing.
Exempt unless `hh`: either Sim household or unknown. Seen: the outdoor chat happens next to the two Sims instead of
ending or moving to the mailbox. Calls go through `fglnmemo` when that is on. Counters 6119 step-1 runs, 6120 midpoint
kept, 6124 of those on a lot with no mailbox, 6121 step-2 runs, 6122 midpoint before the mailbox, 6123 exempt.

## 6. Siblings (`tools/static/fgl-siblings.semgrep.yml`)

Five rules over the decompiled gameplay assemblies and `mods/` (semgrep with `--no-git-ignore`: `game-copy` is ignored).
Bug 4: `fgl-outdoor-rop-no-floors` 4 hits (`PlayCatchObject`, `HelpTimeTravelerOpportunity1`, `BurialGround`,
`AlienSituation`; `MeteoriteObject` and `Wildflower` have the shape through a helper / loop the rule does not follow, read
by hand): all fixed by `fglropfloor`'s one swap; none in `mods/`. Bug 5: `fgl-search-from-mailbox` 15 hits; only
`SocialInteraction` searches a jig spot from it; the others use the mailbox as EA's lot arrival point on purpose
(visitors, service Sims, carry drop, travel, UFO, thumbnails, `BinCommon` / `GameStates` placement), no sibling.
Bug 1:
`fgl-adjoining-room-of-object-roomid` (11 hits), `fgl-required-room-from-object-roomid` (6 sites),
`fgl-outofworld-jig-room` (0). Triage [verified, each site read]: every hit except `GlobalFunctions.FindGoodLocationNearby`
takes the room of a **placed** Sim or object that is also the search start or the door's own side (`CheckForMonsters`,
`BonehildaCoffin`, `SnakeCharmingBasket`, `TraitFunctions`, `PoliceSituation`, `SimQueue`, `Door` / `Turnstile` locks,
`PoolRoomCheckBroadcaster`, `SimUpdate`, our `AutOffload`; `ImaginaryDoll` x2, `Pregnancy`, `Cane`, `TownieMaker`,
`RolePaparazzi` start the search at the same object whose room they require). No confirmed sibling: the one bug site is
fixed centrally and covers all ~150 FGLN callers. Bug 2's shape (a caller repeating a failed search) has its sibling
memos already: `safespotnospot`, `safespotnonestop`, `carpetfailmemo`, `spawnerskip`, `poolfailmemo`, `objfailmemo`.

## 7. Test plan (not run)

- Next storm: `fglcensus` on, `fglropfloor` off then on: the `POOL` row names the 100 % caller; 6128-6133 off show the
  air-start share; on, 6125 > 0 and the row's fails fall. `fglsocialmid` off then on: 6119-6124.
- s1590 (queued, its result files are read with `FglFamilyCheck result`): census rows a vs b, failed-call ms per caller,
  memo answers and ms saved (6100-6107), adjroom runs / found, hitch report `World_FindGoodLocation` frames, invariants
  (stuck Sims, Sims in walls), script errors. Pass: FGLN failed-call ms down, no new stuck or invariant line, errors 0.
- A second storm with `fglnsaneany` on, and a forced repro for `fglnadjroom`: two Sims chatting in a small room whose
  neighbour room is free (expect counter 6109 > 0 and the jig in the neighbour room).
- Household arms (`*hh`) on a played household save before any default change.

## 8. Leads, not built

- `[FglFacing]` default on (native, proven in docs/680): the biggest remaining native saving for every caller.
- Bug 4's second cause on level-0 starts (if 6131 stays high with `fglropfloor` on): a world-lot `actor.LotCurrent`
  (6134) or the jig's footprint at `OffsetScale` 6; decide from the census.
- docs/960's EA callers (TeleportChildHome, AttemptToFindSafeLocation, FollowCelebrity, SpiritMaker) get `fglnmemo`'s
  shape for free only where they go through FGLN; they call `GlobalFunctions.FindGoodLocation` directly.

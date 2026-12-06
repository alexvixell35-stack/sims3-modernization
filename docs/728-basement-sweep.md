# 728. Basement sweep: EA code that assumes floors are 0 and up (2026-12-06)

Status: **built from code, not yet run in game** (game run s2450 pending). Two switches, both ts3fixes, default off, not
household behaviour (they act on lots and objects, the same for every lot), so no `hh` variant:
`randposbasement` (tuning `kRandPosBasement`) and `sprinklersnowshelter` (tuning `kSprinklerSnowShelter`).

Background: docs/745 (`sprinklerbasement`, PR #1001) fixed `Sprinkler.PlacePuddleIfSprayable`, which walked floor levels
`b >= 0` and so did nothing on a basement level (< 0). This doc sweeps for the same bug in its other forms.

## 1. Sweep [ast-grep, all decompiled gameplay code and `mods/`]

Rule file `tools/static/basement-blind.astgrep.yml`:

```
ast-grep scan --no-ignore vcs --no-ignore parent -r tools/static/basement-blind.astgrep.yml game-copy/decompiled mods/
```

| rule | shape | hits |
|---|---|---|
| `level-eq-zero` | level `== 0` / `!= 0` | 46 |
| `level-gt-zero` | level `> 0`, `>= 1`, `<= 0`, `< 1` | 22 |
| `level-ge-zero` | level `>= 0` / `< 0` | 23 |
| `level-loop-from-zero` | `for` over floors from 0 | 1 (`Lot.GetRandomPosition`) |
| `level-clamp-zero` | level clamped at 0 | 0 (skill / career clamps filtered) |
| `lotlocation-level-zero` | `new LotLocation(x, z, 0, r)` | 0 in EA gameplay code |
| `random-pos-default-floors` | `GetRandomPosition` inside allowed, no floor list | 31 call sites |

Each hit was read where the rule points. Results, ranked by effect on play:

1. **`Sprinkler.PlacePuddleIfSprayable`** walks `b >= 0`: no watering, no fire put out, no puddle in a basement. Fixed by
   `sprinklerbasement` (docs/745, proven s2431).
2. **`Sprinkler.TurnOnUpgradedSprinkler`** (the 5 am auto-water alarm) runs only while no snow lies
   (`!SeasonsManager.Enabled || CurrentSnowLevel == None`), for a sprinkler in a basement or greenhouse too. EA's own shelter
   rule (`Plant.UpdateSeasonalState`: `World.IsPosInsideGreenhouse(Position) || (!IsOutside && IsShelteredFromPrecipitation)`)
   keeps those plants out of winter dormancy, so they still need water and wilt; `Autonomy` (heavy-snow block for
   `IDisallowInteractionsInHeavySnow`) also exempts sheltered objects; the manual Turn On has no snow test. So the skip is
   meant for outdoor sprinklers: a bug for sheltered ones. **Fixed: `sprinklersnowshelter`** (§2.2).
3. **`Lot.GetRandomPosition`** with no `validFloors` uses EA's static `sRandomLevels`, built by
   `for (sbyte b = 0; b < 5; b++)`: floors 0-4, never a basement. 31 EA call sites allow inside spots without a floor list:
   lot scenarios (`FireDamage`, `Flooding`, `Rodents`, `BurialGround`: `insideValid` only, `LotFloor`), the firefighter job
   (`FireFightingJob`), cat hunting, minor pet start spots, cat toys, `SpiritMaker`, `MagicWand`, sky-is-falling runs,
   `ResortManager`, `SlumberParty`, `NpcParty`, genie sparks. EA's list is "every floor" (it holds levels with no floor on
   most lots and EA's loop tests each one), basements were left out. **Fixed: `randposbasement`** (§2.1).
4. Sim greeting and low-autonomy hiding: `Sim` room-change (`GreetSimOnLot`) and `SimUpdate` (`WasHiddenForLowAutonomy`) test
   `IsInside(...) && Level >= 0`. A swimming Sim is on level -1 (route logs: `GetInPool` Sims at `level -1`), so this
   most likely excludes indoor-pool swimmers on purpose; a Sim who enters a lot through an outdoor basement stair is greeted
   only once it reaches level 0. Lead, not changed (cannot tell basement from pool there without a posture test).
5. EA design, no change: outdoors = room 0 **and** level 0 (`GlobalFunctions.FindGoodLocationAlongRoute` outdoors-only,
   `SimScriptAdaptor` outfit change, `Sim` terrain tests, `AlienUtils`, `PetSurfacePosture`, `BuildableShell`), which
   correctly treats a basement as inside; `Lot.HasPublicRooms` / `Terrain` apartment test `level < 1` = public (lobby and
   below); `Meteor` crater on level 0; services use the level-0 elevator; diving lot level 0 = surface; nectar cellar
   `Level < 0` (intended basement test); `Houseboat` `Level < 0` = below deck; `MailboxWall` floor number; `PathAdaptor.ValidReplanPoint`
   (`mLevel != -1`) has no callers.
6. Ball fallbacks (`DogBall`, `HorseBall`, `Jetpack`, Grim Reaper scuba jig) retry at `GetLevelHeight(x, z, 0)`: the same
   for upper floors, not basement-specific; left.

Room / outside checks: `GlobalFunctions.IsInside` is `GetRoomId > 0` and `LotManager.RoomIdIsOutside` is room 0 or -1; a
basement room has its own room id, so no hit treats a walled basement as outside.

Logs: route-cause lines with a Sim on a basement level over all runs under the runs folder (208 lines) are pool entries,
`RouteAway` outdoors-only from inside (same on levels 0 and 1: not basement-specific) and a few `DisposeOutside` from a
basement trash pile (layout, no code shape). No script error points at a basement shape.

`mods/`: our hits are diagnostics or already basement-aware (`AutOffload` "upper" is `Level != 0`; `SplashRoof` is roofs
only). Tidied: `PetHomeCensus` counted horses with `Level > 0` as "above ground"; now `Level != 0` (off the ground floor,
basement included), report text to match.

NRaas Tempest `SprinklerEx` copies EA's `b >= 0` loop (listed only; we never copy NRaas code; no NRaas PR: it only affects
players running Tempest with a basement sprinkler).

## 2. Fixes (`mods/ts3fixes/src/BasementSweep.cs`, rules in `BasementSweepCore.cs`)

### 2.1 randposbasement

Swaps `Lot.GetRandomPosition(bool, bool, TerrainType, Corners, params sbyte[])` (every overload ends there). A call that
allows inside spots and gives no floor list, on a lot whose lowest display level (`World.LotGetDisplayLevelInfo(lot).mMin`)
is below 0, gets EA's 0..4 plus the basement levels as its floor list; EA's own body shuffles and picks. Outdoor-only calls
and calls with their own floor list are EA's. A returned point on a basement level that is not inside a room (an "outside"
tile below ground) is refused and the call is redone with EA's list, so the fix never returns an underground outdoor spot.
Counters: [8090] calls given basement levels (on), [8091] would (off), [8092] basement points returned, [8093] refused.

Open question for the game run: for `insideValid != outsideValid` EA checks the four neighbour points with
`World.GetRoomId(Vector3)` at the corner height, not at the picked level; whether a basement (or an upper floor) can pass
that is native behaviour the check measures (the `inside` and `floor` shapes below).

### 2.2 sprinklersnowshelter

Swaps `Sprinkler.TurnOnUpgradedSprinkler` (stub holds EA's body, it can yield through `TurnOnSprinkler`). EA's body runs
first. Only when Seasons is on and snow lies (EA skipped): an auto-water sprinkler that is off and not changing, and that
is sheltered by EA's plant rule above, is turned on with EA's `TurnOnSprinkler`, and its private `AutoTurnedOn` is set so
EA's 8 am `TurnOffUpgradedSprinkler` turns it off again. Outdoor sprinklers keep EA's skip. Spray, water and times are EA's.
Counters: [8094] turned on (on), [8095] would (off), [8096] outdoor ones left off (EA's skip), [8097] errors.

## 3. Test

Offline: `node tools/selftest/basementsweep/run.ts` (decisions, level lists, the basement-point rule).

Game: repro `basement-sweep` / spool job s2450 (Isla Paradiso, Collins house, `stair_force` basement dig as in docs/745).
`BasementSweepCheck "randpos off|on"` draws 60 points for each EA inside call shape (`inside`: `(true, false)`, `both`:
`(true, true)`, `floor`: `(true, false, LotFloor)`) and reports the levels hit; `"snow off|on"` puts an auto-water sprinkler
in a basement room and one outdoors, sets deep snow (EA's debug setter), runs the alarm call on both, then the off alarm,
restores the snow level. Expected: randpos off NOBASEMENT, on BASEMENT with no basement point outside a room; snow off
basement OFF / outdoors OFF, on basement ON / outdoors OFF.

Case check: `TurnOnUpgradedSprinkler` has no fallback (one test, then `TurnOnSprinkler`); `GetRandomPosition` has none
either (20 tries over the shuffled list, then `Vector3.Invalid`), so the off arms show the case on any lot with a basement.

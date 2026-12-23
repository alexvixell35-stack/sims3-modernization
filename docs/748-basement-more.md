# 748. Basement sweep, part 2: walk-in greeting on a basement level (2026-12-07)

Status: **proven in game (s2532, 2026-12-09)**: `basementgreet` basement visitor off NOTGREETED / on GREETED, ground-floor control GREETED in both arms, errors 0. Two switches, ts3fixes, default off:
`basementgreet` (tuning `kBasementGreet`, NPC visitors) and `basementgreethh` (tuning `kBasementGreetHh`, the player's
household Sims visiting another lot). Stacked on docs/728 (`post/basementsweep-1206`, PR #1002), whose helper it extends.

Background: docs/745 (`sprinklerbasement`, PR #1001: `Sprinkler.PlacePuddleIfSprayable` walks `b >= 0`) and docs/728
(`randposbasement`, `sprinklersnowshelter`, PR #1002). This doc propagates the shape (level loops or tests that stop at 0
where a basement level < 0 is valid) over the rest of EA's code.

## 1. Sweep [ast-grep `tools/static/basement-blind.astgrep.yml`, all decompiled gameplay code and `mods/`]

New rule `level-loop-down-to-zero` (a floor loop counting down with `>= 0` / `> -1`): one hit, the known
`Sprinkler.PlacePuddleIfSprayable` (docs/745). Re-run of the docs/728 rules (74 non-randpos hits) and a grep for
`Level > -1`, `GetLevelHeight(x, z, 0)`, `GetObjectsOnLevel(0)`: every hit docs/728 did not classify was read where the
tool points. Fire spread (`Fire`, `FireManager`) and puddles (`PuddleManager`) carry the source tile's own level
(`LotLocation`), no floor loop: not affected.

Ranked by what a player sees in a basement:

| # | site | shape | effect | verdict |
|---|---|---|---|---|
| 1 | `Sim.RoomChanged` greeting | `IsInside && Level >= 0 && ... && !IsOnAGreetedLot` then `GreetSimOnLot` | a visitor who walks in through a basement door (walk-out basement, sunken entry) is not greeted: its household is not marked greeted on the lot and its allowed rooms are not recalculated, so it stays kept out of the house's other rooms until it reaches level 0 | **fixed** (`basementgreet`, `basementgreethh`) |
| 2 | `SimUpdate` low-autonomy hide | `IsInside && mSim.Level >= 0` then `SetOpacity(0)` | a non-selectable Sim inside another residential lot is hidden for low autonomy except in a basement | lead: visual only, under ground |
| 3 | `PlayTagSituation.RunSomewhereLoop` | `Actor.IsOutside && Actor.Level > 0` | a tag player on an outdoor basement tile (sunken patio) gets the ground-floor run (6 m ring) instead of the upper-level re-pick | no change: the ground branch works there |
| 4 | `Lot.ShouldKeepSpawnerAfterBulldoze` | `spawner.Level >= 0` | basement spawners go with a bulldoze | EA design (the basement goes too) |
| 5 | `Lot.IsBetterLocation` / `FindApartmentDoor` | prefer lowest level >= 0, else highest < 0 | apartment door pick | EA design |
| 6 | `SimUpdate.CalculateSimEnvironmentScore` | `Level >= 1` drops floor coverage | basement scored like the ground floor | tuning, not changed |
| 7 | `Windows.TestCanBeSetOnFire` / `CanExtinguish` | `Level >= 2` / `< 2` | basement windows burn and are put out like ground ones | EA design |
| 8 | `TombRoomManager.CanChangeLotCameraLevel`, `LotManager` display level, `Autonomy` closed-venue test | `== 0` / `< 0` / `!= 0 \|\| !IsOutside` | basement counts as inside | correct already |

The rest are docs/728 §5 (EA design) or not floor levels (skills, careers, celebrity, DJ, dirt, BoxStall dirt level).

## 2. Fix: basementgreet / basementgreethh (`mods/ts3fixes/src/BasementSweep.cs`, rule in `BasementSweepCore.cs`)

`Sim.RoomChanged` already has one swap, AptLeave's `AlRoomHook` (docs/553); it now calls `BgAfter(sim)` after EA's body
when the Sim is below level 0 (one int test per room change otherwise). `BgAfter` repeats EA's greeting test with the level
part read as "a basement level of this lot" (shared `BasementSweepCore.IsBasementLevel(level, lowest)`, lowest =
`BswLowest(lot)` = the lot's lowest display level, also used now by `randposbasement` and the docs/728 checks), and the Sim not
in water: a swimming Sim is on level -1 (route logs, docs/728 §4), so `IWaterPosture` or `World.IsInPool` keeps EA's skip.
Then EA's own `GreetSimOnLot`. Player Sims (`IsPlayerSim`) need `basementgreethh`, others `basementgreet`.

Counters: [8200] basement visitors greeted (on), [8201] would (off), [8202] swimmers left to EA, [8203] errors, [8204]
household Sims greeted (of 8200). 8205-8209 spare.

Case check: EA's greeting in `Sim.RoomChanged` has no fallback; the other greeting paths (front-door greet social,
`GreetSimOnMyLotIfPossible`, visit situations) need the host to act and do not run in the check's window.

## 3. Test

Offline: `node tools/selftest/basementsweep/run.ts` (adds `IsBasementLevel` and `DecideGreet`: basement, pool level -1
without a basement, swimmer, below the lowest level, level 0 and up).

Game: repro `basement-greet` (the docs/728 setup: Isla Paradiso, Collins house, `stair_force` basement dig).
`BasementSweepCheck "greet off|on"` takes an NPC (`AlPickNpc`) not living on the lot, ungreets it, puts it in a
ground-floor room (control: EA's path) and then in a basement room, lets the engine's own `RoomChanged` run, and reads `IsGreetedOnLot`
and how often `BgAfter` saw the case (`hook +n`); restores the Sim's place and greeted state. Expected: ground GREETED in
both arms; basement off NOTGREETED, on GREETED.

## 4. Results

s2532 (Isla Paradiso, Colonial Casa with a dug basement, lowest level -1, CI asi ci-47492466162, one load, verdict PASS,
Bin pair restored). NPC Lopita Alto; s2530 FAILED in a reflection fallback the check no longer has, and s2531 was cut off
mid-load (VOID).

| place | off | on |
|---|---|---|
| ground L0 room 14 (control, EA's path) | GREETED, hook +0 | GREETED, hook +0 |
| basement L-1 room 16 | NOTGREETED, hook +1 (would +1) | GREETED, hook +1 (greeted +1) |

`basementgreethh` shares the path (only the switch name differs) and was not run separately.

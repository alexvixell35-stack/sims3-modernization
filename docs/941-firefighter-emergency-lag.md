# 941. Firefighter emergency: the hitch before it starts (measured, no fix)

2026-12-04. Player report: "there was lag before fire fighting emergency, this time it was the epic science rescue at a
combo rabbit hole" (Ambitions active career). Static read of EA's emergency setup (decompiled, local only) plus four short
in-game runs with a new harness step. Result: **no stall in the epic rescue path at a combo was reproduced**. The
largest sim-thread gap any emergency setup made was 273-388 ms (large fires); the epic rescue setup takes 1-3 ms. No
fix ships. Claim marks as in CLAUDE.md.

## 1. What runs when an emergency starts [verified, decompiled]

| step | EA code | work |
|---|---|---|
| pick | `Occupation.InitializeBaseJobCreationSpec` (+ `combojob`'s swap for jobs whose rabbit hole is only inside combos) | random rabbit hole / lot of the job's type |
| create | `TryCreateJobForCustomer` -> `AddJob`, spawn alarm at the start time | - |
| spawn | `FireFightingJob.MakeMapTagForRandomJobVisible` -> `ActiveFireFighter.StartAlarms` -> station alarm on the Sim's lot -> `UpdateMapTag` | game speed to normal, `MapTagManager.Reset` (all lots, rabbit holes, shells, relationships), 60 sim-minute respond alarm |
| go | `GoToOccupationJobLocation.Run` -> `job.SetupTasks()` before the Sim leaves | large fires / earthquakes: `Lot.GetRoutableIndoorPositions` (a plan per candidate fire position per room); fires: `FindIsolatedFirePosition` (up to 15 random spots, a plan each, x5 retries per fire); trapped Sims moved and doors locked; rabbit hole jobs: `RabbitholeRescue` swapped in, effect started; then `FirefighterEmergencySituation` (every Sim on the job lot becomes a victim, `PlaceSimTask` + `Panic` next tick) |
| drive | `RespondToEmegency.Run` | `Lot.PlanToLot` (car allowed), uniform spin, fire engine made out of world, `CarNpcManager.DriveToLotInCar` |
| arrive | `PushOnLotInteraction` | `RabbitholeRescue` into the building (rabbit hole jobs) |

The epic rescue (`RabbitholeFirefightingJob`) skips every fire-spot search: its `SetupTask` only swaps the rabbit hole's
interactions and starts the effect. At a combo the job exists only through `combojob` (docs/551 row 19): EA's picker
tests the piece's own lot (the world lot) and offers nothing [measured: vanilla s1260/s1264 off, "picker found no lot"].

## 2. Harness step `ff_emergency` (ts3agent, `FireEmergencyHandlers.cs`)

`join` (firefighter, level), `create` (EA's public picker `TryCreateJobCreationSpec`, so a mod's swap runs too; fallback
spec at the job's rabbit hole type), `setup` (times `Job.SetupTasks` and counts the script route plans inside it),
`plan` (times the `PlanToLot` the drive starts with), `respond` (EA's go-to-job push, or the drive interaction the way
`GoToOccupationJobLocation.Run` pushes it for a job already set up), `plan_watch` (route plans in a window through
`Route.AboutToPlanCallback` / `PostPlanCallback`), `state`, `end`. Pair with `hitch_watch` (sim-thread gaps >= 100 ms).
Pitfalls found on the way: calling `MakeMapTagForRandomJobVisible` by hand makes EA drop the job (the spawn alarm calls it
again and sees a second active job); a reflection call into a swapped method throws `TargetException` (s1261).

## 3. Measurements [measured, Appaloosa Plains, Steam Deck, one household firefighter at level 10]

Runs s1260-s1264 (local run logs, not committed). off = no ts3native, no ts3fixes; cj = upstream defaults + `combojob`.

| emergency | arm | setup ms | plans in setup (failed) | longest gap in setup window | respond window (150 s): gaps >= 100 ms, longest |
|---|---|---|---|---|---|
| EpicScienceRescue at ComboHospitalScienceLab | cj (s1262-s1264, 4 runs) | 1-3 | 0 | <= 71 ms | 0, <= 88 ms (Sim arrives, up to 21 victims) |
| EpicScienceRescue (fallback spec, piece) | off (s1264) | 1 | 0 | 101 ms | 10, 132 ms |
| LargeFires (residential) | off (s1264) | 463 | 24 (5) | **273 ms** | 3, 133 ms |
| LargeFires | cj (s1262, s1264) | 1475-2517 | 37 (26) | **204-388 ms** | 0 |
| SmallFires | off (s1264) | 163 | 27 (27) | 176 ms | 1, 111 ms |
| SmallFires | cj (s1263, s1264) | 567-1436 | 20 (20) | <= 67 ms | 0 |
| GenericRabbitholeRescue (combo building) | off (s1260) | - | - | < 100 ms | - |

Other steps: picker 0-8 ms (with `combojob`'s piece search 6-8 ms), job create 0-2 ms, `MapTagManager.Reset` 38-109 ms,
`PlanToLot` 1-10 ms off / 66-134 ms cj (ts3native's async route serve spreads it over ticks, no gap). In the vanilla
arm, ticks of 100-130 ms happen in every window with or without an emergency (background world).

Reading:
- The epic rescue at a combo does not stall here. `combojob`'s own work (`RhJobAtPiece` in the pick, `RhMoveJobEffect`
  in setup) is inside the 6-8 ms / 1-3 ms above.
- The only setup gap worth the name is large fires: 0.27-0.39 s in one tick, the fire-spot plans and placements before
  `TrappedSims`' first `Simulator.Sleep(0)`. Its plans are short (max 13-30 ms each, 179 ms in all off), so the gap is
  mostly the placement tests (`FindGoodLocationInSameRoom` with an out-of-world fire tile), not routing [inferred: plan
  time measured, the rest by difference].
- What the player felt at the epic rescue is still open. Candidates not reproduced here: the station alarm path
  (`UpdateMapTag` drops the game to normal speed at once, EA design; Appaloosa Plains has no fire station, so the forced
  runs skip it), a bigger save (more Sims inside the combo turn into victims at once: 21 here, no gap), or a hitch from
  another system at the same moment.

## 4. Open lead (not a lag): small fires whose every spot plan fails

All `FindIsolatedFirePosition` plans of the forced small-fire jobs failed (27 of 27 off, 20 of 20 cj, 0.7 ms each), so
`SetupTasks` returned false and EA cleaned the job up: the emergency vanished. Not yet known whether a normal game hits it
(the forced job was set up while the Sim sat across town reading; EA does the same from `GoToOccupationJobLocation`) or
only the harness. Next: log the plan result type in `plan_watch`, and run one natural emergency in a world with a fire
station (Twinbrook).

## 5. Status

Measured, no fix. A switch was not built because no confirmed cause of a visible stall in the reported path was found;
the large-fire gap is EA work of the same size as ordinary background ticks on this machine.

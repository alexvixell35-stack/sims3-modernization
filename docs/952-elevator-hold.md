# 952. Elevator cars held for riders who cannot come (`elevhold`, `elevholdhh`)

2026-12-04, `post/hhwait-1204`. Built from code and run logs, **not yet run in game**. Default off. Counters 6180-6189.
Rules: `mods/ts3fixes/src/ElevHoldCore.cs`; game side: `ElevHold.cs` (armed from ElevSkip.cs `EskRideHook`, no new swap).
Offline check: `node tools/selftest/elevhold/run.ts` (18/18). Live check: `ElevHoldCheck run`.

## 1. What EA does [verified, decompiled `ElevatorInterior.ElevatorPortalComponent`, `ElevatorDoors.ElevatorDoorsPortalComponent`]

- A boarder's doors `OnPortalStart` calls `RegisterSim(s)`: the car's hold alarm is (re)started at
  `kMinutesToHoldElevator` = 5 sim-min unless more than 5 is already left. Riders then sit in the car's
  `OnPortalStart` loop until `OnSimApproachTimeout` sets `mbRequiredTimeElapsedBeforeLaunch` and every rider sleeps.
- The car hops one floor per portal. At each floor the riders re-register with a hold of 5 ticks, or the full 5 sim-min
  when that floor's `mbElevatorRequested` is set.
- `mbElevatorRequested` is set by `RequestElevator()` from `GetStartSlotsForApproachingSim` when a Sim's doors refuse it
  (the column is in use) and the direction matches. It is cleared only by `RegisterSim(s)` (one-arg, a rider boarding
  there) or its own `kElevatorGiveupTime` (30 sim-min) alarm. A requester that gives up, replans, or is set through by
  `elevskip` leaves the flag set, so for up to 30 sim-min every car passing that floor holds 5 sim-min for nobody.
- While the car is held every other floor of the column is refused: `AddElevatorColumnToUseList` puts each rider on the
  use list of every other floor's car object, and the doors refuse their lane while that car is `InUseIgnoringWooHoo`.

Nowhere does the hold ask whether a rider could still come.

## 2. What the logs show [verified, `elevtriplog` "car launch" lines of every run log in the runs folder to 2026-12-04]

| Launches | Riders per launch | Mean wait in the car | Launches that waited >= 4.9 sim-min |
| --- | --- | --- | --- |
| 23,040 | 1.05 (22,009 alone, 921 with 2, 80 with 3, 30 with 4-6) | 6.1 sim-min | 21,145 (92 %) |

So almost every hold runs to its end and almost none of them picks anybody up. Each such hold costs the rider
about 4-5 sim-min and blocks the rest of the column for as long.

## 3. Fix

Per held car (one per floor), every 0.5 sim-min while riders sit in it (`EhdCheck`):

- **joiner** = a Sim on that lot and floor, not riding, whose current route has a portal path through these doors (or
  this car) and goes the car's way (`IsSimGoingUp == IsElevatorGoingUp`); toddlers, kittens and puppies never count (they
  never board). ETA = straight-line walk to the doors at 1.5 m per sim-min (never longer than the real walk, so the
  estimate leans toward EA's hold). A Sim sleeping through the doors' 7 sim-min arrive effects counts (ETA ~0).
- `ElevHoldCore.Decide`:
  - EA's hold already ran out, or ends within the step: EA's code.
  - A rider is still stepping in, or the last one sat < 1 sim-min ago: keep.
  - A joiner EA's hold catches: keep (one ride for both).
  - A joiner EA's hold just misses: move EA's own alarm to ETA + 0.5 sim-min, at most 2 sim-min more per car (grouping).
  - Nobody, or nobody a 2 sim-min stretch could catch: EA's own `OnSimApproachTimeout` now. The riders launch the
    game's way (leave effects, doors, hops), the column is freed at once.
- Scope: `elevhold` when every rider is an NPC; `elevholdhh` for cars with household or selected riders. A rider of
  unknown scope counts as household. Off = compare mode: one "would" per held car and the sim-minutes it would save.

Not touched: Sim positions (no teleport), doors, use lists, the request flag, travel effects (the 7 sim-min arrive /
leave effects stand for the car's travel), door locks, player orders (a hold is not an order).

The stale request flag is not cleared: with elevhold on, a car stopping at such a floor finds no joiner and launches after
1 sim-min, which removes its cost without touching EA's state.

## 4. Counters and lines

6180 launched now, 6181 stretched for a joiner, 6182 would (off), 6183 household exempt, 6184 sim-min saved x10,
6185 would-save x10, 6186 checks, 6187 kept for a joiner, 6188 errors, 6189 held cars seen. With `elevtriplog` on:
`elevhold: car launched now, level N, ...` / `hold stretched ...` / `would ...`.

## 5. Siblings (rule `tools/static/hhwait-siblings.semgrep.yml`, run over the decompiled gameplay code and mods/)

- `hhwait-request-flag-alarm-only`: 1 hit, `ElevatorInterior.RequestElevator` (this bug). No other request flag cleared only by a give-up alarm.
- `hhwait-fixed-hold-for-joiners`: 4 hits: the two elevator hold alarms (this fix); `ShowStage` (a delay before an
  autonomous push) and `Sphinx` (a door-open delay) are timed effects, not holds for joiners. No other fix needed.
- Lead, not changed: Futures `TubeElevator` lines (`CutAheadOfLowerPrioritySims`); a separate transport with its own
  per-tube line, no hold alarm.

## 6. How to prove it in game

Bridgeport storm (the docs/686 §33 s560 setup), A/B with `elevtriplog` on: B adds `elevhold` (and `elevholdhh` in a
household arm). Expected: "waited in the car" drops from ~6 to ~1-2 sim-min, `lanewait` elevator waits drop, riders
per launch do not fall. Watch for script errors in `EhdCheck` (counter 6188) and stuck riders (the 30 sim-min failsafe in
EA's loop resets a rider: must not rise).

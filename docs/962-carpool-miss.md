# 962. carpoolmisshh: a failed carpool or school bus ride leaves the Sim at home

2026-12-04. Status: **built from code + log evidence, not yet run in game.** Default off. Offline proof:
`node tools/selftest/career/run.ts` (rule table), `CarpoolMissCheck run` (repro `carpoolmisshh-check`).
Source: `mods/ts3fixes/src/CarpoolMiss.cs`, `CarpoolMissCore.cs`. Counters 6920-6928. Evidence census and leads: docs/966.

## 1. The bug [verified, decompiled 1.67]

- `Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler`: for a selectable Sim whose level has a carpool
  (`mbCarpoolEnabled && HasCarpool`) EA shows the "carpool is coming" notice **instead of** `CreateGoToWorkHandle()`.
  That day the Sim has no go-to-work alarm. `ScheduleCarpool` only runs for selectable Sims, so this is household-only.
- The only push to work is then `CarpoolData.DoCarpoolPickupAndDropoff.Run`: it drives the car to the lot and queues
  `GetInCarpool` on each rider.
- EA re-pushes the work interaction in two cases only: a rider that should skip the car
  (`CheckIfSimShouldSkipCarpool`), and a rider still in the car's reference list when it leaves
  (`mData.mArrivedDelegate(sim, lot2, false)`).
- Not covered:
  - **A.** `GetInCarpool.Run` fails before the Sim holds the car: the route to the car fails or the seat is refused.
    The interaction is gone, the Sim is not in the reference list, nothing is queued. The Sim stays home and misses
    work or school unless the player notices.
  - **B.** The car never reaches the lot: `CarNpcManager.DriveToLotInServiceCarWithinTime` returns false and `Run`
    ends before any rider is asked. Every rider stays home.

## 2. Evidence

- Route-fail lines with `GetInCarpool` as the interaction: **733 lines in 241 logs** (phase logs and player logs,
  `ts3native.log` only). 478 are `PlanFromPoint sync ... NoPathToDestination blocker None`, 2-3 m from the car;
  57 are `Replan`, 72 are async plans. Riders are household children, teens and adults (school bus and career cars).
- The logs do not say whether a given ride ended without a seat (no line for the interaction's result), so the number of
  missed work days is **not measured**. Case A is shown by code plus these lines; case B by code only.
- No script error names Career, Occupation or Carpool frames (docs/970 buckets, 1,195 runs).

## 3. The fix

Both hooks call EA's body first and act only when it returns false.

- **A** (`GetInCarpool.Run`): the rider gets the career's (school's) own work interaction, `Career.CreateWorkInteractionInstance()`,
  added at the **end** of the queue with `InteractionQueue.Add`, as EA's `RegularWorkDayGoToWorkHandle` does for a Sim
  without a carpool.
- **B** (`DoCarpoolPickupAndDropoff.Run`): the same for every rider whose home lot is the start lot.
- Too early for the work interaction's test (`IsAllowedToWork` false): EA's own alarm, `Occupation.CreateGoToWorkHandle()`.
- Left alone (`CarpoolMissCore.Rider`):
  - the ride worked, a take-home ride, a Sim that is not selectable, a Sim seated in a vehicle;
  - a ride ended by choice: `UserCanceled`, `HigherPriorityNext`, `PriorityOverride`, `CanceledByScript`,
    `InterruptionRequested`, `SuspensionRequested`. **A player's cancel is never overridden**;
  - prom rides, a day off, a special work day, a Sim without that job, a work interaction already queued.
- Nothing queued is moved or cancelled. No Sim is moved or teleported. No pay, performance or timing value changes.
- The hooks are installed only when the package has `kCarpoolMissHh` True. Both hooks yield (rows in
  `docs/data/swap-stack-audit.csv`).

## 4. Counters

| slot | meaning |
|---|---|
| 6920 | work pushed after a failed ride (A) |
| 6921 | would have pushed (switch off at run time) |
| 6922 | left alone: chosen exit |
| 6923 | left alone: not a work ride, day off, already queued |
| 6924 | riders handled after a car that never arrived (B) |
| 6925 | cars that never arrived |
| 6926 | go-to-work alarm set instead (too early) |
| 6927 | the queue refused the push |
| 6928 | errors |

## 5. Forced repro (2026-12-21)

Repro `carpoolmisshh-force`, queue `tools/harness/queues/force-pr931-1221.json` (job `force-carpoolmisshh`). Agent step
`carpoolmisshh_force` boxes a household Sim in at home with eight fridges, puts one of EA's NPC cars 15 m away and queues
EA's own `GetInCarpool` (pick-up). The route to the car fails. Off: nothing is queued after the ride (`verdict: BROKEN`,
`carpoolmisshh_would` 6921). On: the work interaction is queued, or EA's alarm is set when too early (`verdict: FIXED`,
6920 or 6926). `CarpoolMissCheck result` logs one line: `carpoolmisshh result (switch on|off): would 6921=n, fixed 6920=n,
errors 6928=n, alarm 6926=n, ...`. Built from code, not yet run in game.

## 5a. Game check still to do (case B, player cancel)

A package with `kCarpoolMissHh` True, a household with a carpool job and a school child, the front path blocked before
the car arrives (a fence around the Sim). Expect 6920 > 0 and the Sim leaving for work once the path is free; with the
player cancelling the ride, 6922 and no push. Case B needs a lot the service car cannot reach.

## 6. Siblings

Rule `tools/static/career-transport-gate.semgrep.yml` (the pickup sits inside `if (the service car reached the lot)`
with no else): 3 hits in EA code, 0 in ours.

| site | state |
|---|---|
| `CarpoolManager.cs:141` (career carpool, school bus, prom, field trip, ProSports game day) | work and school fixed here; prom, game-day and field-trip rides are left alone (not a ride to regular work): leads |
| `Core/DriveToLotInServiceCar.cs:170` (service NPC arrival) | lead: the service's own retry was not read |
| `Situations/BarBrawlSituation.cs:588` (police arrival) | lead: situation, not careers |

Active firefighters use the same carpool but are not a `Career`; they are left alone (lead for the active-career owner).

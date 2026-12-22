# 2808. Check In from off the lot: say why it failed (`checkinnobody`)

2026-12-22. Decompiled, built, offline checks only, NOT RUN in game. Improvement beyond EA's code, switch `checkinnobody`
(tuning `kCheckInNobody`), **default ON**: it only adds a notice; nothing is skipped, retried, pushed or cancelled, so it cannot
strand a Sim or change a result. Counters 30180-30189. Source: `mods/ts3fixes/src/CheckInNobody.cs`, check
`CheckInNobodyChecks.cs`, agent step `checkinnobody_force` (`ForceCheckInNobodyHandlers.cs`), repro `checkinnobody-force`, queue
`tools/harness/queues/force-checkinnobody-1222.json`.

## Cause [verified, decompiled]
- `ResortFrontDesk.AskToCheckInOffLot.Run` (the player's "Check In" on a resort front desk, menu entry shown when no clerk is at the
  desk; `Test` refuses autonomous use) routes to the desk, then loops `WaitForExitReason(1)` until a clerk is in the
  `AttendingResortFrontDesk` posture or `kTimeoutDuration` (shipped 90 sim-minutes, tunable) has passed.
- With no clerk, Run calls `EndCommodityUpdates(false)` and returns false. No notice, no tooltip: the order is gone and the player
  does not learn why.
- EA has the reason as a string: `Gameplay/Objects/Miscellaneous/ResortFrontDesk:NobodyManning`, used as the greyed-out tooltip of
  `AskToCheckInOffLotDisabledInteraction` when the desk is closed or has no shift now.
- Clerks come late in normal play (resorts-1222 leads A1 and B1: one hire per staffing pass every 25-30 sim-min, plus a 10 sim-min
  wait inside the tower), so the wait can run out, but with 90 minutes
  mostly only when several hires are due before the desk clerk or no clerk can reach the desk. The notice is therefore rare.

## Fix
Hook `AskToCheckInOffLot.Run` (one swap, installed only when the switch is on at load). After EA's Run returned false, the hook
decides whether that was the clerk wait running out: the Sim is on the desk's lot, Run took at least `kTimeoutDuration` (read from
EA's field), no exit reason (`ExitReason.Default`: cancel, route failure and the like) is set and nobody is attending the desk. Only
then it shows EA's `NobodyManning` string once (`StyledNotification`, game message, actor and desk as the notice's objects). The
order, the Sim's queue and EA's return value are untouched. The `WithDefinition` twin (check-in with the group) uses the same
interaction class, so it is covered too.

Household rule: the order is always the player's; the change is a notice only (no skip, cap or redirect), so no exemption applies.

## Counters
| slot | meaning |
|---|---|
| 30180 | would: the clerk wait ran out with the runtime switch off (silent drop, EA's behaviour) |
| 30181 | fixed: notice shown |
| 30182 | errors (hook caught an exception; EA's result returned) |
| 30183-30189 | spare |

## Forced repro `checkinnobody-force`
Save Baseline-IP-Spring (Isla Paradiso). Per arm: `patches` sets the switch; `checkinnobody_force setup` picks an unattended front
desk on a resort lot and puts the active Sim next to it with EA's Teleport Me Here; `trigger` sets `kTimeoutDuration` to 3
sim-minutes **for the test only** (restored by `undo` and by cleanup) so the wait runs out before the staffing pass can send a
clerk, then pushes EA's AskToCheckInOffLot on the desk at UserDirected priority, as the player's click does; `read` gives
`verdict: BROKEN` (off: would up, no notice) or `FIXED` (on: fixed up). A clerk arriving or the order still running reads NOBUG
(void arm, not a pass). The shipped code never changes the tunable.

## Efficiency
None: `AskToCheckInOffLot.Run` has no repeated scan or allocation worth a switch (its wait loop asks one desk once per sim-minute).

## Siblings (leads, not fixed)
Grep for interactions that wait for a worker with `WaitForExitReason` + `ElapsedTime` timeout and return false silently:
`ResortFrontDesk.AskToCheckIn` itself starts only with a clerk; bar and food-stand orders go through the worker social and fail
visibly. No twin with a silent timeout was found in the resort code read here.

## Bigger or streamed worlds
Per-order work only (one desk, one Sim); nothing scales with the world.

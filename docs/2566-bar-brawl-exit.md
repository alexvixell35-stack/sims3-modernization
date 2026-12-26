# 2566. Bar brawl never exits when the start interaction ends early (barbrawlexit, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `barbrawlexit` (tuning `kBarBrawlExit`), default ON: a stuck-NPC and
leaked-situation cleanup through EA's own path. Source `mods/ts3fixes/src/BarBrawlExit.cs`, check
`Fixes.BarBrawlExitCheck run|result` (`BarBrawlExitChecks.cs`).

## The bug

[verified, decompiled `BarBrawlSituation`]

- `Create` makes the jig and the situation, sets `BarBrawlStateLoop` (a duration alarm owned by the root), and pushes
  the paired `StartBrawl` (master on the initiator, slave on the target).
- The root has two exit paths:
  - the end of the master's `StartBrawl.Run`: `SetState(BarBrawlStatePoliceLecture)`. Its constructor exits at once
    when no cop was called; otherwise the cop lectures the initiator and drives off (`OnCopShouldLeave` ->
    `DriveAwayInServiceCar` -> `OnExitSituation` -> `Exit`);
  - those cop callbacks.
- The master's `Run` leaves before that line when `StartSync` fails (the target's `StartBrawl` was cancelled, for
  example by the player, or never started), or when the master is reset or cancelled mid-loop. `StartBrawl.Cleanup`
  then destroys the jig, and nothing exits the situation. The Loop state's duration alarm moves it to
  `WinnersAndLosers` / `Camaraderie`, which have no exit, so the root stays in `Situation.sAllSituations` for good.
- If 7 or more Sims had reacted (`kPoliceInterventionRequiredAmount`, shipped 7), `CallPoliceAndJoinBrawl` had already made a cop
  and a cop car, and pushed `AttemptToSedateBrawl` with null callbacks:
  - the cop's `JoinBrawl` target (the jig) is gone;
  - nothing ever sends the cop off;
  - the car, destroyed only in the root's `Dispose`, stays.

## Fix

A swap of `StartBrawl.Cleanup`. After EA's body, on the master (`StartBrawl.SingletonA`), when the situation has not
exited and its state is not already `BarBrawlStatePoliceLecture`, the hook sets EA's `BarBrawlStatePoliceLecture`, EA's
own next step at the end of `Run`:
- no cop: EA's `Exit` at once;
- a cop: EA's lecture with `OnCopShouldLeave` on success and failure, the drive-off, then `Exit`, and `Dispose`
  destroys the car.

- A brawl that ended normally is already in PoliceLecture or exited, so it is untouched.
- No buffs or outcomes are given: EA's `RunExitBehavior` runs only for a brawl that finished.
- No teleport, fake or save change; no Sim is moved by us (CLAUDE.md, docs/1024).
- Cost: the hook goes in only when the switch is on at load; it runs once per brawl.

## Counters

| Slot | Meaning |
|------|---------|
| 13560 | leaked brawl ended (no cop: EA's Exit) |
| 13561 | leaked brawl ended with a cop sent off |
| 13562 | errors |
| 14420 | would: the master's cleanup left a live brawl outside PoliceLecture (switch off) |

## Proof status

Built from code, not yet run in game. Forced repro `barbrawlexit-force`, queue
`tools/harness/queues/force-barbrawlexit-1221.json`: agent step `barbrawlexit_force` starts EA's brawl between two NPCs
(`BarBrawlSituation.Create`) and cancels the target's `StartBrawl` before it syncs. Off: the brawl stays listed with the
jig gone, `barbrawlexit_would` (14420) counts. On: the brawl exits, `barbrawlexit_fixed` (13560) counts,
`barbrawlexit_errors` (13562) stays 0. The cop case (13561) is not forced.

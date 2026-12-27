# 2584. Resort worker keeps its work motive after the shift (resortworkermotive, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `resortworkermotive` (tuning `kResortWorkerMotive`), default ON because it
restores EA's intended behavior (NPC service). Source `mods/ts3fixes/src/ResortWorkerMotive.cs`, rule
`ResortWorkerMotiveCore.cs`, offline self-check `tools/selftest/resortworkermotive`, agent check `Fixes.ResortWorkerMotiveCheck`.

## What EA does

- [verified, decompiled `ResortWorkerSituation.Working`] `Init` creates the `RolePerformObjectService` motive and sets
  `Worker.WorkMotive = RolePerformObjectService`. `CleanUp` removes the motive and sets
  `WorkMotive = RolePerformObjectService` again: a copy-paste of the Init line.
- [verified, whole-tree search of `WorkMotive =`] every sibling service situation sets `CommodityKind.None` in its CleanUp:
  Maid, Repairman, ResortMaintenance, Bartender, Dancer, TimeTraveler, UniversityMascot and the scenario workers.
- [verified, `InteractionDefinition.Test`] an interaction whose tradeoff satisfies the Sim's `WorkMotive` skips the
  `DisallowAutonomous` flag and `Autonomy.CheckAvailability`. After its shift the ex-worker keeps passing those checks for the
  resort bar, front desk and food stand jobs until another service sets the field or the Sim is destroyed. [inferred] the
  visible effect is small because the motive itself is removed.

## Fix

A swap of `ResortWorkerSituation.Working.CleanUp` (method-body swap with an original stub): after EA's body, a worker whose
`WorkMotive` is still `RolePerformObjectService` gets `None`, as the sibling services do. Resort worker NPCs only; nothing
teleported, faked or saved differently. The hook goes in only when the switch is on at load.
Counters 13640 work motives cleared (fixed), 13641 errors, 14530 would (switch off, EA's CleanUp left the shift motive).

## Proof status and forced repro (not run yet)

Repro `resortworkermotive-force`, queue `tools/harness/queues/force-resortworkermotive-1221.json`. The agent step
`resortworkermotive_force` runs EA's `Working.Init` and `Working.CleanUp` on one NPC. Off: `WorkMotive` stays
`RolePerformObjectService` (counter `resortworkermotive_would`, 14530). On: `None` (`resortworkermotive_fixed`, 13640).
`ResortWorkerMotiveCheck result` logs the counters. Built from code, not yet run in game.

## Overlap

None in the repo, the switches or the PRs (#1150 and the resort fixes touch other members). simler90's core mod: the class
is the same as EA's.

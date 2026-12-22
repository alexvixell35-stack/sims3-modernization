# 5502. Robots singed by four failed repairs (robotrepairshock, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `robotrepairshock` (tuning `kRobotRepairShock`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/RobotRepairShock.cs`; check `Fixes.RobotRepairShockCheck
run|result` (`RobotRepairShockChecks.cs`).

## EA's code

[verified, decompiled; every `Origin.FromFailedRepair` site in all assemblies was checked for an `IsRobot` branch]

Most failed electrical repairs branch on `SimDescription.IsRobot`. A robot gets `BuffNames.Energized` (from
`Origin.FromElectricity`) and the site's shock animation instead of `BuffSinged.SingeViaInteraction`. That covers 17
sites: TV, Stereo, WallMountedSpeaker, Dishwasher, KaraokeMachine, ScienceResearchStation, VendingMachine,
TrashCompactor, HotTub, TimeMachine, Teleporter, and the store objects (Pinball x2, Gumball, SleepPod, FootMassageChair,
PetFeedingStation, RoutineMachine). Frankenstein Sims get the same treatment.

Four repair interactions have no such branch and singe a robot (Singed outfit, `SingedElectricity`):

| Interaction | Repair call |
|---|---|
| `Computer.RepairComputer` | the `StartRepair` false branch |
| `WashingMachine+Repair` | the same |
| `NectarMaker+Repair` | the same |
| `TattooChair+RepairBase` | the same |

The three `ElectroDanceSphere` shocks also pass `FromFailedRepair`, but they are not repairs. They are left to EA.

## Fix

`BuffSinged.SingeViaInteraction(IOutfitChangeInteraction, Origin, IGameObject)` is swapped, with an original stub, only
when the switch is on at load. The 2-argument overload calls this one. The swap acts only when all three are true:

- the origin is `FromFailedRepair`;
- the actor is a robot (`IsRobot`, the majority's test);
- the interaction is one of the four types above.

In that case it calls EA's `BuffManager.AddElement(BuffNames.Energized, Origin.FromElectricity)`, the majority's call,
instead of the singe. Each site keeps its own animation. Nothing else changes:

- No tuning value changes.
- The swap applies to all Sims. A buff choice is not a teleport, a fake or a save change (docs/1024).
- Unbounded worlds: there is no world-size state.

## Counters

| Slot | Meaning |
|------|---------|
| 46630 | would: a robot singed by one of the four, with the switch off at runtime |
| 46631 | Energized instead |
| 46632 | errors |

## Proof status

- Forced repro: `robotrepairshock-force`.
- Queue: `tools/harness/queues/force-robotrepairshock-1222.json`.
- Setup (agent step `robotrepairshock_force`):
  - It finds a robot NPC. If there is none, it makes one with EA's `MakeRobot`, as the makeRobot cheat does.
  - It breaks a computer and, for the test only, sets that computer's electrocution chance to 100.
  - It queues EA's real `RepairComputer`.
- Off arm: the robot is singed and `would` 46630 counts up.
- On arm: the robot is Energized and `fixed` 46631 counts up.
- Errors (46632) must stay at 0.

Repro built, not yet run in game.

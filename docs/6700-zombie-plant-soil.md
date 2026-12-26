# 6700. The hidden soil a zombie's plant attack leaves (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ZombieGarden.cs`, checks in `ZombieGardenChecks.cs`.
A swap is installed, with an original stub, only when its switch is on at load. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `graaiinsdummy` | `kGraaiinsDummy` | on | 56000 / 56001 / 56002 |
| `graaiinssweep` | `kGraaiinsSweep` | on | 56003 / 56004 / 56005 |

56006-56019 are spare.

## graaiinsdummy

`Plant.GetStateMachine` makes a hidden `Soil` (`IsDummyIk`) for every garden animation and puts it in the world. `Plant.Graaiins`
(a zombie attacks a plant) keeps it in `mDummyIk` and has no `Cleanup`, so it stays, also after a cancelled attack. The 12 other
users of that soil destroy it in theirs (seven in `Plant`, `HarvestPlant`, `OmniPlant`, `DoPlant`, two in `ForbiddenFruitTree`).

Fix: the soil is destroyed in the attack's Cleanup, which is `InteractionInstance.Cleanup`. The hook tests the class and leaves every
other interaction alone. That way a reset and a cancel are covered too, as in EA's other classes.

Effect of the leak: one more object per attack in the lot and in the save [inferred: a normal object with no "never saved" mark], and
rain walks over all soils in the world.

## graaiinssweep

`Plant.CleanupGardeningObjects` runs once per world load (EA's initializer list), destroys empty soils and skips every dummy soil.
After it, the sweep destroys a dummy soil only when all of these hold:

- it holds no plant, is not in use, is not attached to anything and is in no inventory;
- no Sim's queued, running or transition interaction has it in a field of type `Soil` (EA's `mDummyIk`, or any name in a mod's class);
- it is more than 1 m away from the target of every interaction whose class has such a field. A dummy stands exactly on its plant's
  soil, so this keeps one that was made and not stored yet.

A dummy soil has no other use: it is only an animation target, is hidden and cannot be bought or picked. In Edit World mode nothing is
swept, as in EA's body. What is kept by the last rule goes at the next load.

**Save data:** this deletes saved objects, so a save made with it on has fewer hidden soils. It is on by default because the rules above
leave no soil that anything can still reach. A save and reload check belongs to the game run.

## Repros

`graaiinsdummy-force`, `graaiinssweep-force` (agent steps `<switch>_force`, `ForceZombieGardenHandlers.cs`). The sweep's step also
queues an attack that holds a soil; that soil must stay in both arms, or the step fails.

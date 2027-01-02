# 2318. Plastic surgery in work clothes with MasterController Integration

Switch `surgeryclothes`, on by default. Code: `mods/ts3fixes/src/SurgeryClothes.cs`.

## What the player sees

NRaas MasterController Integration is installed. A Sim goes to the hospital for plastic surgery in a work uniform, outdoor clothes or a costume.
A message says that a common outfit is needed, the operation does not happen and the money comes back.

## Cause

The mod replaces the operation by its own (`PlasticSurgeryEx.StartPlasticSurgeryCAS`). Like EA's, it only opens the operation screen in everyday,
formal, sleep, swim or sports clothes. A fix on EA's method is never reached.

## Fix

The Sim changes into the everyday clothes without a spin, the mod's own code runs, and the Sim changes back. In the five outfits above nothing
changes. Without the mod nothing is hooked.

## Test

`surgeryclothes-force`, Steam 1.67, MasterController Integration and simler90's core loaded. A household Sim in outdoor clothes, a face operation,
started at the mod's own step.

| switch | operation screen | clothes afterwards |
|---|---|---|
| off | does not open, the step answers no | outdoor |
| on | opens | outdoor |

Not tested: the whole visit to the hospital, a body operation, a changed face that the player accepts (the test closes the screen without a
change), a uniform or a costume.

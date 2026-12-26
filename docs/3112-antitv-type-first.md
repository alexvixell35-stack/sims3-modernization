# 3112. Technophobe object-disposed callback tests the type first (antitvorder, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `antitvorder` (tuning `kAntiTvOrder`), default ON: the same answer
with less work. Source `mods/ts3fixes/src/AntiTvOrder.cs`, check `Fixes.AntiTvOrderCheck` (`AntiTvOrderChecks.cs`).
Counters 32296-32298 (32299-32303 spare).

## What EA's code does

- [verified, decompiled `TraitListener`] a Sim with the Technophobe trait (`TraitNames.AntiTV`) registers a global
  listener on `kEventObjectDisposed` with no target, so `OnObjectDeletedForAntiTV` runs for every object
  `GameObject.Dispose` destroys anywhere in the world.
- [verified] its test is `e.TargetObject.LotCurrent == mSim.LotCurrent && e.TargetObject is ITelevision &&
  mSim.IsAtHome`: two `LotCurrent` reads (each a parent-chain walk with native lookups), one of them on the object that
  is being disposed, before the type test that is false for nearly every object.
- [verified, `EventTracker.ProcessEvent`] a callback that throws is removed for the session; a throw from `LotCurrent`
  on a half-disposed object that is not a TV would end the Sim's TV-destroyed reaction until the trait is added again.

## Fix

One swap of the callback, installed only when the switch is on at load. An object that is not an `ITelevision` answers
Keep at once: EA's `&&` chain is false for it whatever the two lots are, so the answer is the same. A TV runs EA's
body unchanged. No EA tuning value changes; no Sim behaviour changes.

Siblings read, no change needed: `OnTVBrokeForCouchPotato`, `OnTVBrokeForAntiTV`, `OnComputerBroke` and
`OnComputerImproved` are reached only from repair / upgrade sends that pass the live object as target.

## Counters

| slot | meaning |
|---|---|
| 32296 | would: a non-TV disposal reached the callback, runtime switch off (EA's body runs) |
| 32297 | non-TV disposals answered without EA's two `LotCurrent` reads |
| 32298 | errors |

## Forced repro

`antitvorder-force` (tools/harness/repros.json), queue `tools/harness/queues/force-antitvorder-1222.json`, agent step
`antitvorder_force` (`ForceAntiTvOrderHandlers.cs`): the callback is called by reflection on a bare, unregistered
`TraitListener` with a non-TV target on the Sim's own lot (so only the type test stops EA's chain) and with a TV.
Off arm `verdict: BROKEN` (the non-TV call reached EA's body, 32296 +1); on arm `verdict: FIXED` (32297 +1); the TV
call moves neither counter; errors 0. Not covered: a real disposal, and the time saved (not measured).

## Larger worlds

The saving is per disposed object per Technophobe Sim, so it grows with lot unloads on larger or streamed worlds.

# 3104. "Make $n simoleons from photos" never counts (photosold, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `photosold` (tuning `kPhotoSold`), default ON: restores EA's intended
behavior. Source `mods/ts3fixes/src/PhotoSold.cs`, check `Fixes.PhotoSoldCheck run|result` (`PhotoSoldChecks.cs`).
Counters 32232-32234 (32235-32239 spare).

## What EA's code does

- [verified, decompiled `DreamsAndPromisesDelegateFunctions.MakeNSimoleonsFromPhotosFeedbackFunction`] the wish adds to
  its count only when the event is an `IncrementalEvent` whose target is a `Photograph`; it adds `Increment`.
- [verified, `GameObject.SendObjectSoldEvent(Sim, float)`] the only sender of `kSoldObject` in the game sends a plain
  `Event` (seller, object) and does not use the value it was given. No code creates an `IncrementalEvent` with this id.

In play the wish never counts a sale and stays until it times out or is dismissed.

## Fix

One swap of `SendObjectSoldEvent(Sim, float)`, installed only when the switch is on at load. For a `Photograph` it
sends `new IncrementalEvent(kSoldObject, seller, photo, valueUsed)` in place of the plain event. `IncrementalEvent` is
an `Event` with the same id, actor and target, so every other `kSoldObject` listener sees what it saw before. EA's
second send in that method is for fruit and vegetables only. Every other object runs EA's body. No EA tuning value
changes. Gameplay change, stated plainly: the wish can now be fulfilled, for every Sim, as EA wrote it.

## Counters

| slot | meaning |
|---|---|
| 32232 | would: a photo sale event with the runtime switch off (EA's plain event) |
| 32233 | photo sale events sent with the value |
| 32234 | errors |

## Forced repro

`photosold-force` (tools/harness/repros.json), queue `tools/harness/queues/force-photosold-1222.json`, agent step
`photosold_force` (`ForcePhotoSoldHandlers.cs`): calls `SendObjectSoldEvent(activeSim, 25)` on a bare `Photograph`
object (never in the world, nothing is sold) while a listener of its own reports the event type. Off arm
`verdict: BROKEN` (a plain `Event`, 32232 +1); on arm `verdict: FIXED` (an `IncrementalEvent`, Increment 25, 32233 +1);
errors 0. Not covered: a real sale and the wish's own count (the step shows the event the wish needs).

## Larger worlds

One type test per sold object; nothing scales with the world.

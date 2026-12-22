# 2111. Room decor: the room-size weighting runs backwards (decorroomsize, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `decorroomsize` (tuning `kDecorRoomSize`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/DecorRoomSize.cs`, check
`Fixes.DecorRoomSizeCheck run|force|result` (`DecorRoomSizeChecks.cs`).

**Gameplay change, as EA tuned it:** in rooms between 5x5 and 15x15 tiles, the best decorative object now counts more
in a smaller room and less in a larger one. Ordinary bedrooms and living rooms score higher on decor than before; very
large halls score lower.

## What EA's code does

[verified, decompiled `SimUpdate.CalculateContributingObjectScore`; shipped `EnvironmentScore` tuning, not committed]

The best object in a room counts with a "contribution percentage"; each further object counts less, down to
`kMinimumContributionPercentage`. The percentage depends on `side = sqrt(room area)`:

| Room | EA's code | Shipped value |
|------|-----------|---------------|
| `side <= kTilePartsOfSmallRoom` (5) | `kContributionPercentageSmallRoom` | 1 |
| `side >= kTilePartsOfLargeRoom` (15) | `kContributionPercentageLargeRoom` | 0.6 |
| between | `Min(small, large) + t * (Max(small, large) - Min)`, `t` = 0 at the small room | 0.6 at t = 0, 1 at t = 1 |

The tuning comments read "Contribution percentage of the best object in the smallest room" and "... in the largest
room". The Min/Max form is only right when the small-room value is the lower one. That holds for the object count on
the next line (5 and 15), but not for the percentage (1 and 0.6).

Why this is a bug and not a design choice:

- The between branch contradicts both of EA's own end branches. At the small end the weight is 1, a hair above it 0.6.
  At the large end it is 0.6, a hair below it 1. A tuned curve does not jump by 40% twice and run against its end points.
- The count on the next line uses the same Min/Max shape and comes out right only because its small value is the lower
  one. The shape was written for "small is lower" and reused for a pair where small is higher.
- The older, deprecated tunables in the same file describe the intent in words: "The amount of environment score that
  objects contribute scales down with the size of the room."

In play (shipped tuning): a 6x6 room weights its best object 0.64 instead of 0.96; a 14x14 room 0.96 instead of 0.64.
The Decoration score feeds the decorated-room moodlets.

## Fix

A swap of `SimUpdate.CalculateContributingObjectScore` (method-body swap with an original stub), installed only when
the switch is on at load. For an inside room between the two sizes, when EA's form and the small-to-large form differ,
the hook computes percentage and count as `small + t * (large - small)` and adds the objects up with EA's own formula
and clamps. Outside areas, small rooms and large rooms run EA's body unchanged.

- EA's tunables are read at use. No tuning value changes. With a tuning where small is the lower value, nothing differs
  and EA's body runs.
- Scope: all Sims, household included. The score is a mood input: no teleport, fake or save change.
- The same static is called by `InteriorDesigner`'s room scoring and by the autonomy offload worker (docs/208). The hook
  keeps no state besides its counters.
- Unbounded worlds: per-call arithmetic on one room's list.

## Not changed: InteriorDesigner's room area

`InteriorDesigner` passes `roomData.sizeInTileQuadrants` where `SimUpdate` passes `sizeInTileQuadrants / 4`. The lead
called that a 4x error. It is not clearly one: EA's tuning comments give the unit of both size tunables as "Tile parts",
and the deprecated comment next to them defines a tile part as about a quarter of a floor tile, which matches the
designer's call, not the Sim's. Which caller EA meant cannot be told from the code, so neither is changed.

## Overlap

None known.

## Counters

| Slot | Meaning |
|------|---------|
| 28420 | room scores computed with EA's intended weights |
| 28421 | would: a between-size room seen with the runtime switch off (EA's result kept) |
| 28422 | errors (EA's body ran) |

## Proof status

Forced repro `decorroomsize-force`, queue `tools/harness/queues/force-decorroomsize-1222.json`. `DecorRoomSizeCheck force`
calls EA's static for one object of score 100 in a 36-tile and a 196-tile inside room, off then on. Off must show
`verdict: BROKEN` (64 and 96 with the shipped tuning) and `would` 28421 counting up; on `verdict: FIXED` (96 and 64) and
`fixed` 28420; errors 28422 at 0. Built from code, not yet run in game.

# 2993: the terrain paint of a placed lot lies half a tile beside the house

`[PaintShift]`, default 1. Native, `native/ts3native/paintshift.cpp`.

## What the player sees

A lot from the Library is placed on a plot that is bigger than the lot. Paths, flower beds and other terrain paint do not line up with
the walls, the fences and the objects: all paint lies half a tile to one side, and its edges are ragged. It happens when the sizes
differ by an odd number of tiles, for example 20x30 on 25x30.

## Cause

[verified, capstone] The game puts a smaller lot in the middle of the plot (`kLotPositionCenter`, what every EA caller passes).
`0x00CB3120` works out where that is: the offset of a side is `(plot - lot) >> 1`.

- Objects, walls, heights and posts use tile corners (tiles + 1). For 20 on 25 the offset is 5 >> 1 = 2 tiles.
- The terrain paint has 4 samples a tile and makes its own transform at `0x00AF36ED`, on `tiles * 4 + 1` samples. For 20 on 25 that is
  20 >> 1 = 10 samples = 2.5 tiles.

An even difference gives the same place for both. So do the corner positions and the turns.

[inferred] The paint is kept compressed in blocks of 4x4 samples. An offset that is not a multiple of 4 also cuts through the blocks, so
the edges of the paint get ragged in addition (measured below, the cause of it was not traced).

## Fix

The call at `0x00AF36ED` runs EA's `0x00CB3120` twice: for the paint as before, and for tile corners as the objects do. The paint then
gets 4 times the offset of the objects. In every other case the numbers are the ones EA had, and nothing is written.

## Proof

In game (Sunset Valley, 2026-12-29, a local test, not in the repo): a house of the town with much paint is stored and placed on an empty
plot with an odd difference in size. The test finds the turn and the offset of the house from its objects, then compares the paint
(`World.GetTerrainSurfaceType`, 4 points a tile) of the old and the new lot.

| lot on plot | objects in place | same paint under the house, off | on | best place of the paint, off |
|---|---|---|---|---|
| 30x40 on 36x47, turned by 180 degrees | 74 of 76 | 90.3 % | 99.7 % | 0.25 tiles beside (91 %) |
| 36x47 on 60x60, turned by 180 degrees | 74 of 76 | 92.0 % | 97.7 % | 0.25 tiles beside (93 %) |
| 20x30 on 25x30 | 79 of 79 | 88.1 % | 99.7 % | 0.25 tiles beside (90 %) |

With the switch off 0.25 and 0.5 tiles fit about equally well: half a tile of offset, blurred by the blocks. The log of the fix names
the offset itself: "paint moved by 0,-2 quarter tiles".

Selftest: `TestPaintShift` calls a copy of EA's transform for plots of 20 to 26 tiles, all turns and positions, before and after the
patch. Without the patch the paint is wrong in the odd cases, with it never.

simler90's core has no part in this (native code).

## Limits

- Lots that were placed before keep their paint as it is. Placing the lot again puts it right. Files in the Library are fine.
- EA 1.69 and retail 1.67: the addresses are entered as 0, so the fix stays off there.

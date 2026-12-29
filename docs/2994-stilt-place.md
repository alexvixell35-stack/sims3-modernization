# 2994: a foundation placed beside a stilted one takes its posts away

`[StiltPlace]`, default 1. Native, `native/ts3native/stiltplace.cpp`.

## What the player sees

A stilted foundation stands on the lot. The player places a normal foundation or a deck so that it touches one side. The posts on that
side of the stilted foundation disappear. When the new foundation is taken away again they do not come back: that side hangs in the air
for good.

## Cause

[verified, capstone] `0x00CAECA0` places a foundation. For a kind without posts it calls `0x00CA7E00` at `0x00CAEDA9`, which takes away
every post in the new rectangle, its border included. The argument "test the neighbours" is 0, and the new tiles are written only later
(`0x00CAAC80` at `0x00CAEEA4`).

Taking a foundation away (`0x00CAEF90`) works the other way round: tiles first (`0x00CAF11F`), then `0x00CA7E00` with the test on
(`0x00CAF1BB`). A post on the border goes only when no stilted tile touches it any more (`0x00C1ABE0`).

## Fix

The call at `0x00CAEDA9` keeps its arguments. The last call of the function, `0x00CA76B0` at `0x00CAEF5F`, first runs `0x00CA7E00` with
these arguments and the test on, then EA's call. All paths pass there. If the tiles were not written (`[esp+12h]` = 0) nothing is taken
away. `0x00CA76B0` at that place is also reached with nothing kept back (stilted kinds, upper levels): then only EA's call runs.

The corners of the rectangle are copied, because `0x00CAEDC2` overwrites one of them for decks on level 1. Only changing the 0 to a 1
would be wrong: the test reads the tiles, and at that moment they are still the old ones.

## Proof

In game (Bridgeport, home lot 40x40, 2026-12-29). The foundations were drawn and taken away with the player's own tool; a local probe
listed the posts of the lot. "Concrete Stilted Foundation" of 3x6 tiles, 8 posts, then something of 3x6 tiles beside it:

| | posts, switch off | posts, switch on |
|---|---|---|
| stilted foundation alone | 8 | 8 |
| normal foundation beside it | 4 | 8 |
| normal foundation taken away again | 4 | 8 |
| deck beside it | 4 | 8 |
| deck taken away again | 4 | 8 |
| normal foundation over its last row of tiles | 4 | 4 |

Undo and redo of the placing with the switch on: 8 posts after each step.

The last row is EA's own limit, not changed here: posts are made only when a stilted foundation is drawn, so the new edge of a part that
was built over gets none.

The rows with the switch on come from a build with the probe, where the fix was put in while the game ran. The code is the same as here.

Selftest: `TestStiltPlace` runs a small copy of the function with its frame and both calls, before and after the patch. simler90's core
has no part in this (native code).

## Limits

- Posts that a save has already lost do not come back. Take the stilted foundation away and draw it again.
- EA 1.69 and retail 1.67: the addresses are entered as 0, so the fix stays off there.

## Looked at and not done

The posts are filed in blocks of 8x8 tiles, and the last block is missing for posts at tile corner 40 or 64 (`0x00C1F7DB`). The tool never
puts a post there: on a lot of 40x40 tiles they end at corner 39 on every side (tried on four sides). So nobody can reach it.

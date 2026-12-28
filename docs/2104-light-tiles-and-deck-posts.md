# 2104: lamp light under long objects, posts of a diagonal deck

Two entries of issue #2099 about shapes on a lot, each in one function: `[LightCells]` (EA-223, EA-224) and `[StiltBorder]` (EA-156). Both default 1.

## `[LightCells]`: which tiles an object covers

File `native/ts3native/lightcells.cpp`.

[verified, capstone] A room keeps two maps of the lamp light on its floor. One has the shadows of furniture in it and is for the floor. The other one leaves them out and is for the furniture itself, so that a thing is not darkened by its own shadow. The second map is only worked out for the tiles near furniture: `0x006A0430` asks every shape that blocks light (a rectangle or a disc, from the object's LITE resource) for its range of tiles, adds one tile on each side and marks them. `0x006A3500` leaves out every tile without the mark, and that tile stays black in the second map.

Two of the answers are too small:

| | function | mistake |
|---|---|---|
| EA-223 | rectangle, `0x0069BCF0` | the two side directions have length 1 and are added without the lengths of the sides (`+0xC0`, `+0xC4`). Every rectangle counts as 1 by 1. Its two sister functions (`0x0069B1D0`, `0x0069C740`) do multiply |
| EA-224 | disc, `0x0069C390` | with no largest part in the direction of the disc (an upright disc on an object turned by 45 degrees) both side directions become that direction itself: the range is a line. It also leaves out the second disc of a pair (two wheels) |

### Does it happen?

Yes. All 1880 LITE resources of the game that have such shapes, placed by EA's own functions in an emulator: with the one tile more on each side, 50 of them still have tiles left out when they stand straight, and 94 when an angle of 45 degrees counts too. These are the big things: cars, stage backdrops, fountains, a trampoline, big hot tubs. For most furniture the extra tile, or a second shape of the same object, hides the mistake.

In the game (2026-12-28, Bridgeport, the Empress hot tub turned by 45 degrees, the same spot in both runs; a local probe read the tiles):

| | tiles under the tub | marked | black in the furniture map |
|---|---|---|---|
| off (`lcr-1228a`) | 38 | 36 | 2, one of them where the floor map has light |
| on (`lcr-1228b`) | 38 | 38 | 0 |

The same tub standing straight in another room, switch off: 46 tiles, 42 marked, 4 black, all four on lit floor. The lamps there were dim, so screenshots of both runs show no difference.

### Fix

Both functions are replaced by a detour at their entry: the corners of the rectangle with the real lengths and the thickness, and the true reach of a disc, both discs of a pair. An answer can only get larger or stay the same, so a few more tiles of the second map are worked out. Refused unless the first 12 bytes of each function are EA's. Nothing is stored in the save.

## `[StiltBorder]`: posts of a diagonal deck

File `native/ts3native/stiltborder.cpp`.

[verified, capstone] When a part of a foundation on posts is taken away, `0x00C1F810` collects the posts in that rectangle. A post on its border may still carry the part next to it, so those are looked at again before they go. For a rectangle turned by 45 degrees the question "is this point on the border?" is `0x00AFEAB0`. The sides of such a rectangle are lines of equal x + y or equal y - x, but the function never reads y of the point: it compares the sides with 2x and with -0.0. Its sister `0x00AFE990` ("is it inside?") has both right.

EA's function in an emulator, every whole point inside the rectangle:

| corners | points inside | on the border | EA says on the border |
|---|---|---|---|
| (10,10) to (16,12) | 23 | 12 | 23 |
| (10,10) to (12,18) | 39 | 16 | 1 |
| (3,20) to (9,22) | 23 | 12 | 0 |

With "all", nothing goes wrong: a post inside has no floor around it any more and goes anyway. With "none", the posts on the shared side go although the part next to them still stands there.

In the game (2026-12-28, Bridgeport, "Concrete Stilted Foundation", turned by 45 degrees; the part taken away with the player's own tool, Ctrl and drag; a local probe logged every call of `0x00C1F810`):

| | part taken away | its posts | put back |
|---|---|---|---|
| off (`hld-1228a`) | (10,2) to (10,4) | (11,3), (9,3), (10,2) | none: the rest of the deck has no post at its corner (9,3) |
| on (`hld-1228b`) | (9,2) to (9,4) | (10,3), (9,2), (8,3) | (8,3): the corner of the rest keeps its post |

Two decks with the same small end piece, one tile apart. The missing and the kept post are plain to see in the screenshots. Every part taken away in these runs had its corners in the order where EA's test says "none".

### Fix

The function is replaced by a detour at its entry: the same test with x + y and y - x. Refused unless the first 5 bytes are EA's. Posts that went missing in a save before do not come back by themselves: build that part again.

## Test

Selftest: `TestLightCells` (a rectangle, a turned one, an upright one with thickness, over the edge of the lot, before it, a disc flat, upright and at 45 degrees, a pair of wheels) and `TestStiltBorder` (the three rows above; EA's own test, written out in C++, fails them as the table says).

EA 1.69 and retail 1.67: the addresses are entered as 0, so both stay off there.

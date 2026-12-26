# 2071. Objects that go up or down can vanish at some camera angles

Status: `[QuadHeight]` (`quadheight.cpp`), on by default. EA-219 of issue #2099. Steam 1.67 only. Tested in game on 2026-12-26 (§3).

## 1. What is wrong

The scene finds what the camera sees with a tree of flat cells (`SceneQuadtree`). Each cell has a height range (`+0x24` lowest, `+0x28` highest), and
`SceneQuadtree_QueryFrustum 0x705CB0` leaves out the whole cell when the box of that range is out of view. [disassembly]

The range takes in an object only where it enters the cell (`0x7062C0`). `SceneQuadtree_UpdateObject 0x705B70` returns at once when the object stays in
the same cell (`0x705C7F`). So an object that rises or sinks inside its cell can be outside the range, and with the camera so close that the old range
is off the screen it is not drawn.

It happens in normal play. [measured, Icopolis, ultra speed] In 25 minutes 558 moves left the range of their cell,
of 14.5 million moves inside a cell, by up to 265 m.

## 2. The fix

Both callers of `0x705B70` (`0x6FAD86`, `0x6FCC43`) go through our function: EA's update runs first; when the cell stayed the same, its range and that
of the tree take in the new box, cut at the bounds of the tree as in `0x7062C0`. A range never shrinks, as in the game.

`selftest` (`quadheight-test.h`): the range grows up and down, stays when the box is inside, and is cut at the top of the tree.

## 3. In game

Icopolis, ultra speed, 25 minutes with the fix on: both calls taken over, 558 ranges widened, no script error, no crash, and no more slow
frames than the run before. That an object vanished before was not watched on the screen; it follows from the code of the query.

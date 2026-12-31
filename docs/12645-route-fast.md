# 12645. Two small functions of the route search without waits (`[RouteFast]`, 2026-12-31)

Status: **`RayTri` compared and timed in game (2026-12-31), default on. `CellCopy` compared, not timed, default off.** Native only
(`ts3native.asi`). All runs were without Apex Radiance. Effect on the frame rate: not measured.

## What costs time [verified disassembly, Steam 1.67]

A processor cannot hand a read the data of several smaller writes that are still on their way to the cache. The read waits until they are
written. Both functions build a value from small writes and read it back in one wider piece.

| Address | What it is | Where it waits |
|---|---|---|
| `0x67E2B0` | `RayTriangle_Int16`: a ray against one triangle of the terrain. The innermost test of every terrain height ray (`0xC2A570` -> `0x67EDE0` -> `0x67EA80` -> `0x67E740`, the only caller, at `0x67E8A8`) | builds three vectors from four 4-byte writes each and reads them as 16 bytes |
| `0x61B7C0` | copies the position record of the in-room search (`+4` to `+23h`), bit field by bit field | a one-byte write in front of a 4-byte read of the same place, twice |
| `0x66A100`, `0x66A13F`, `0x66A210` | three places of the child step `0x66A040` | writes a byte and reads 4 bytes back to clear the other three |

## What changes

- `RayTri`: `native/ts3native/routefast.cpp` `RfRay` does the same packed operations in the same order with the same early exits, but puts
  the vectors together in registers. It reads its arguments and writes the answer only on a hit, so any thread may run it. The call at
  `0x67E8A8` goes to it; the game's function stays whole.
- `CellCopy`: the sum of the copy's steps is a plain copy of 8 DWORDs, so it is one. The child step writes 4 bytes at once. Same length, in
  place, all four places or none. One difference that cannot come up: a signalling NaN in `+10h` / `+14h` stays one.

| Key | Values |
|---|---|
| `RayTri` | 1 on (default), 0 the game's, 2 the game answers and ours is compared, 3 both in turns of 256 calls, one call in 16 timed |
| `CellCopy` | 0 the game's (default), 1 on, 2 the game's copy runs and is checked to be a plain copy |

## Tests

- `routefast-test.h` (`TestRouteFast`): the game's own bytes of both functions against ours on random input, also infinities and NaN.
- In game, below.

## Result (2026-12-31, Isla Paradiso, one run each, build with other modules, without Apex)

| Run | What | Calls | Wrong | Game | Ours |
|---|---|---|---|---|---|
| ar-ef5 | `RayTri=2`, compared | 371,326,976 | 0 | | |
| ar-ef5 | `CellCopy=2`, compared | 287,698,671 | 0 | | |
| ar-ef6 | `RayTri=3`, in turns | 25,296,896 | not compared | 156 cycles a call | 80 cycles a call |

The cycles are averages of 788,408 (game) and 788,428 (ours) timed calls and include the timer itself. ar-ef6 was short: the numbers are
its last line in the log.

Not measured: the gain of `CellCopy` (it was switched on in ar-ef6, without a timer), its child step against the game's in the game (only in
the selftest), the share of the ray test in a frame, a run with Apex.

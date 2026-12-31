# 12633. The way round another Sim that passed the test is the one that is walked (`[DodgePoint]`, 2026-12-31)

Status: **proven in game (2026-12-31).** Native only (`ts3native.asi`), default on. Origin: a read of the engine's walking code for wrong answers (not speed).

## The mistake [verified disassembly, Steam 1.67]

When a walking Sim comes near another Sim, `0x85D980` asks `0x85C590` / `0x85BFC0` for each new path point, and these call
`0x85B670` to turn the point round that Sim. R is the size of the circle to keep clear (`R^2` at `[esp+6Ch]`), the circle's centre is at
`[esp+40h]`. The function tries:

| Try | Turn | Where the point is | Test | Stored for later use |
|---|---|---|---|---|
| 1 | 2.0 a | `xmm2` | `0x85BA7F` | yes, `[esp+100h]` at `0x85BA2E` |
| 2 | 2.4 a | `xmm2` before `0x85BBDF` | `0x85BC0A` | **no** |
| 3 | 2.0 a, other side | `xmm1` before `0x85BD6F` | `0x85BD94` | **no** |

A try that passes jumps to `0x85BD9F`. From there on everything uses `[esp+100h]`: the footprint test `0x85B470`, the same-level
test `0x85AD90` and the write to the path at `0x85BF8D`. So when try 2 or 3 passes, the path gets the point of try 1, the one just
found to be too close. The only other store to `[esp+100h]` is the half turn after a footprint hit (`0x85BF5E`).

What a player can see is not measured yet: a Sim passing another one closer than the engine meant to, or, when the other
Sim walks too, going on towards the side that was found blocked.

## The fix

`native/ts3native/dodgepoint.cpp`: the two 5-byte instructions at `0x85BBDF` and `0x85BD6F` become jumps to stubs that store the
point in `[esp+100h]` and then run the replaced instruction. If the test fails, the next try overwrites the value or the function
returns 2 without using it, as before. The turns, the circle and the order of the tries stay EA's.

A third jump at `0x85BF8D` only counts: points written outside the circle, points written while still inside it (must be 0 with the
fix), and half turns after a footprint hit (not tested by the game either). One log line every 10 minutes.

`[DodgePoint] Enabled`: 1 on (default), 0 the game's behaviour, 2 test mode (off and on in turns of 60 s, one line per turn).

Addresses for the EA 1.69 and retail 1.67 builds follow from the constant offset of the neighbouring mapped addresses on both sides
(`0x85B57E` and `0x85F6CB`: -0x1350 and -0x950) [inferred]; the bytes are compared at start, and a difference means "not installed".

## Not changed (seen in the same read)

- `0x85C590` returns after the first Sim that gives an answer, so a point moved away from one Sim can end inside the circle of another.
- After a footprint hit the half turn is not tested again.

## Result (2026-12-31, run ar-ef1)

Isla Paradiso with all fixes, a natural run in test mode: the fix is switched off and on in turns of about a minute. Counted is every point the function gave.

| | Dodge points | Still inside the other Sim |
|---|---|---|
| Off | 2,367 | 181 (7.6 %) |
| On | 1,218 | 0 |

Off turns: 683/31, 360/60, 230/36, 1094/54 (points/inside). On turns: 354/0, 294/0, 570/0. The turns are natural play, so the number of meetings differs.
Not measured: how often two Sims are then seen walking through each other; `0x85C590` still looks at one other Sim per point.

## Tests

- `dodgepoint-test.h` (`TestDodgePoint`): the stubs on a frame like the game's, both arms, the count, all three sites or none.
- In game: test mode in a busy town; compare "still inside" between the off and on lines.

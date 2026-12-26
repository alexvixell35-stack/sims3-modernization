# 4706. Dead native call per leaf tile in the rake search (rakedeadpos)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Waste [verified, decompiled 1.67]
`LeafPile.Rake.GetClosestLeafPuddle(lotId, start)` walks `World.GetLeavesTiles(lotId, start)`. For every tile in the start tile's room and level it calls `World.GetWorldPosition` (native) and then never reads the result: the distance comes from the tile's X / Z.

It runs:
- once per rake cycle (`TryFindNextLeafPuddleAndRoute`);
- in `AutonomousRake.Run`.

In Fall a lot can have hundreds of leaf tiles.

## Fix (rakedeadpos, ON)
The same loop without the dead call:
- same tiles, in the same order;
- same squared tile distance;
- the first closest tile still wins.

The result is exact. The hook goes in only when the switch is on at load.

## Counters 41860-41863
- 41860: native calls saved.
- 41861: native calls EA makes for nothing (switch off).
- 41862: errors.
- 41863: check runs whose answer differed from the reference loop (must stay 0).

## Proof
- Forced repro: `rakedeadpos-force`.
- Queue: `force-rakedeadpos-1222.json`.
- `RakeDeadPosCheck("force")`:
  1. Uses a lot that already has leaf tiles. If none has any, it first drops leaves from trees on up to 20 lots with EA's `World.DropLeavesFromTrees`.
  2. Calls EA's `GetClosestLeafPuddle` from the first leaf tile.
  3. Compares the answer with the reference loop.
- Expected: off arm shows would > 0, on arm shows saved > 0, and both give the same answer.
- Not yet run in game.

# 2121: Streak passes its dance radii in the wrong order (streakradius)

Status: built from code, default **ON** (routing fix; ON because it is a clear improvement), **not yet run in game**. Switch `streakradius`, tuning `kStreakRadius`. Counters 28512-28514 (28515 spare, reservation `fixes-28512`, `kCounterSlots` 28516). Found by the 2026-12-22 value-semantics sweep (min and max arguments in each other's slot).

## 1. EA code [verified, decompiled]

`Sim+Streak.StreakLoop` (University Life). With `kChanceToTryToDance` per loop pass, the streaking Sim picks the first stereo on the lot that is on and calls:

`Actor.RouteToObjectRadialRange(mRadioToDanceWith, kMaxRadiusToDance, kMinRadiusToDance)`

The callee is `RouteToObjectRadialRange(IGameObject destObj, float minRadius, float maxRadius)`. The two tuned radii (shipped 2 and 8) arrive in each other's slot: the route asks for min 8, max 2.

- `Sim.RouteToObjectRadialRange` forwards to `RoutingComponent.RouteToObjectRadialRange(destObj, min, max)`, which plans a radial range with those values.
- What the engine does with max below min is **not traced** [inferred: it treats the range as "at least 8 m", like `RouteToObjectRadius`, which passes max -1]. In a room smaller than that ring the route fails and the dance never plays; in the open the Sim dances far from the stereo instead of 2-8 m from it.

## 2. Fix

`StreakRadius.cs` swaps `RoutingComponent.RouteToObjectRadialRange(IGameObject, float, float)`. The hook passes the radii on in order only when all of these hold:

- max is a real radius below min;
- the component's owner is a Sim whose current interaction is `Sim.Streak`;
- the target is an `IStereo`;
- the two values are Streak's `kMaxRadiusToDance` and `kMinRadiusToDance` (read at call time) in each other's slot.

Every other call goes to EA's body unchanged (one float compare first). No tuning value changes. A mod that already swapped the two tuning values to work around the bug is left alone: its call arrives in order.

`Sim.RouteToObjectRadialRange` is already swapped by the read-walk fix, so this hook sits one level below it, on the routing component.

The route yields inside EA's body, so a saved frame can sit in the hook: the hook method is a pass-through with the same arguments (swap-stack audit row: yes, keep, stub remap).

Rules: the dance spot is the interaction's own choice, not a player order; no teleport; no lock or portal is touched. Default off because it changes where a Sim walks.

The hook installs only when `kStreakRadius` is True at load. The runtime switch decides per call.

## 3. Not the same as the Streak teen-check fix

Another branch adds a separate switch for Streak's check of nearby Sims (who stops a streak). That fix and this one touch different methods and have their own switches and counters.

## 4. Counters

- 28512: Streak dance routes with the radii swapped, switch off (EA's call kept).
- 28513: routes passed on in order.
- 28514: errors (EA's call kept).

## 5. Checks

- Offline: `node tools/selftest/streakradius/run.ts` (range forms, Streak's call with shipped and default tuning, wiring by source text, 5 mutants).
- Forced repro `streakradius-force` (queue `tools/harness/queues/repro-streakradius-1222.json`, the default package: the switch is on at load): `streakradius_arm` queues EA's real Streak on the active Sim with a stereo on and the dance roll forced to 1; after 45 s `streakradius_force` reads the counters and undoes everything. Off: would 28512 up. On: fixed 28513 up. Errors 0. Built, not yet run in game.
- Not covered by the repro: the engine's result for min 8, max 2 in a given room.

## 6. Unbounded worlds

Nothing here depends on the world size: one float compare per radial-range route.

## 7. Overlap

No NRaas, zoezoe or other third-party code was used. simler90's core mod does not replace `Sim+Streak` or this routing method.

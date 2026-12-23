# 745. Sprinklers do not water plants in a basement (2026-12-06)

Status: **PROVEN in game (s2431, 2026-12-06)**: off arm basement plant stays dry, on arm watered, 0 errors. Switch `sprinklerbasement` (ts3fixes, tuning
`kSprinklerBasement`, default off). Not a household behaviour, so no `hh` variant.

## 1. Report

A player's indoor cellar (stone walls, wine racks, a brewing tank): a raised soil bed with edging, the sprinkler's spray
visible over the bed and the floor, and the plants at the back wilted.

## 2. Cause [verified, ilspycmd IL]

`Sprinkler.SetPuddles(bool)` takes the sprinkler's own `LightBlocking` room id and sends every tile in the spray square
(`kRangeOfSpray` 3 m each way) to `PlacePuddleIfSprayable(lotID, loc, pos, set, startingRoomId)`. That method walks down
the floors:

```
for (sbyte b = loc.mLevel; b >= 0; b--)
    if (GetRoomId(b) == startingRoomId) { OnSprinkled() on every ISprinklable on the tile; puddle on the first solid floor; }
```

IL: `IL_0000 ldfld mLevel; stloc.0; br IL_00a8` ... `IL_00a8 ldloc.0; ldc.i4.0; bge IL_000d`. A basement tile has
`mLevel < 0` (EA's own basement tests use `Level < 0`, e.g. the nectar cellar count), so the loop body never runs:

- no `Soil.OnSprinkled` (plant `WaterLevel` to 100): basement plants dry out under a running sprinkler;
- no `Fire.OnSprinkled` / `Fireplace.OnSprinkled`: a basement sprinkler puts out no fire;
- no puddle.

EA's intent is that a sprinkler works in its own room (the room test against the sprinkler's own room); level 0 as the
lower bound only means "do not walk below the ground floor". Every way a sprinkler runs ends here: the Turn On interaction,
the auto-water upgrade (`TurnOnUpgradedSprinkler` -> `TurnOnSprinkler` -> `ProcessSprinklerCallback` -> `SpawnPuddles`),
and the debug Add / Remove Puddles.

Other suspects checked:
- Soil parented in a slot (planter bowl, soil rug): `World.GetObjects(lot, tile)` is native; whether it lists slotted
  children was not measured. A player-placed garden plot (the report's bed with edging) is a world object on its tile, so
  it is not the cause here. Lead.
- Edging or a fence splitting the room: the walk uses `eRoomDefinition.LightBlocking`, which fences do not block
  [inferred]; the check prints both room ids. Not reproduced, lead.

## 3. Fix

`SprinklerBasement.cs` swaps `PlacePuddleIfSprayable` (stub `PlaceOrig` holds EA's body). EA's body runs first and is
unchanged. For a tile below ground (`loc.mLevel < 0`) the hook, with the switch on, walks the levels EA skipped, down to
`min(0, level)` (so only the tile's own level): the same room test, the same `OnSprinkled` calls and the same puddle rule
(EA's `b != 0 || terrain` part is always true below ground). Spray range, water amounts and timing are EA's. Level 0 and
up take no switch lookup.

Counters: [8060] basement tiles walked (on), [8061] would (off), [8062] sprinklables sprinkled below ground, [8063] of
which soil, [8064] puddles set or cleared below ground, [8065] errors (logged as `sprinklerbasement: error`).

## 4. Propagation and siblings

Rule `tools/static/basement-level.astgrep.yml` (ast-grep, all decompiled gameplay code, `mods/`, NRaas source):

- `level-walk-stops-at-ground` (a `for` walking down from a level with `>= 0` as the bound): only
  `Sprinkler.PlacePuddleIfSprayable` in EA code (fixed here). NRaas Tempest `SprinklerEx` copies the same loop (lead,
  not our code). Two career-level loops (Dresser, FairyHouse) are not floors.
- `level-scan-from-ground` (`new LotLocation(x, z, 0, r)` in puddle, sprinkler, fire, weather or garden code): no hits.
- By hand from the same search: `Lot.GetRandomPosition` with no `validFloors` picks among levels 0-4 only, so random
  inside positions never land in a basement (lead: who relies on it for indoor spots); `SeasonsManager` lightning uses
  level 0 on purpose (outdoors). The searches found no other level-0 bound in fire, puddle, weather or plant code.
- `TurnOnUpgradedSprinkler` skips the auto-water run while snow lies outside, for an indoor basement sprinkler too
  (EA design, not changed; lead).

## 5. Test

Offline: `node tools/selftest/sprinklerbasement/run.ts` (the bound, the levels walked, no double walk from level 0 up).

Game: repro `sprinkler-basement` / spool jobs s2430, s2431 (Isla Paradiso, Collins house): `stair_force` (post/staircombo-1205
agent) digs a basement under the house (tiles 5,3-16,9); `SprinklerBasementCheck "off|on L0|L-1"` sets the switch and
starts a task of its own (`"result"` reads it) that puts a catalog
sprinkler and a planted soil one tile apart in one room (L0 = ground-floor indoor control), sets the plant's water to 10,
runs EA's `TurnOnSprinkler` + `ProcessSprinklerCallback` + `TurnOffSprinkler` + `SetPuddles(false)` and reads the water.
Expected: L0 watered in both arms, L-1 dry off and watered on.

Results:
- s2430: VOID for the fix. The first check ran EA's sprinkler path inside the agent's `reflect_call` and hit the
  interpreter's stack depth limit (StackOverflowException) before any result. Since then the check runs in its own task.
- s2431 (Isla Paradiso, Colonial Casa, CI asi ci-47492466162, one load):

| level | arm | water | counters |
|---|---|---|---|
| L0 (ground-floor room 12, control) | off | 10 -> 100 WATERED | none |
| L0 | on | 10 -> 100 WATERED | none (no lookup from level 0 up) |
| L-1 (basement room 14) | off | 10 -> 10 DRY | would +75 |
| L-1 | on | 10 -> 100 WATERED | tiles walked +75, soil +3, puddles +45 |

  Errors 0 (counter 8065 and the job's mustNot list), verdict PASS, Bin pair restored.

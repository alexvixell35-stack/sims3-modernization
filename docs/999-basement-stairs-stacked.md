# 999. Basement stairs under the ground-floor stairs: start end per level, EA's placement rules (2026-12-05)

Player report (docs/871, docs/988): a basement flight directly under the flight to the first floor breaks. Sims go down
and come straight back up, or cannot get back up, depending on the orientation, and build mode refuses stacked flights.
The player asked for the game to "look for basement and second floor in a more correct way" and to relax the stair
placement so that basements work, without visual breakage. Status: **built from code, not yet run in game.**

## 1. Fix: `stairend` / `stairendhh` (ts3fixes `StairEnd.cs`, counters 7720-7724)

[verified, decompiled] When a Sim reaches stairs, `PortalComponent.GetFreeRoutingLane` asks the stairs for the start
slots of a Sim at `preferredPos`:

- `Stairs.StairsPortalComponent.GetStartSlotsForApproachingSim` answers the `Bottom<n>` or the `Top<n>` slots, whichever
  is nearer to `preferredPos` in plain 3D distance;
- `StaircaseSpiral.StaircaseSpiralPortalComponent` answers `RoutingSlot_0` or `_1` the same way;
- `OnPortalStart` then takes the walking direction from the two slot heights.

`preferredPos` is the route's portal start when the next route action is the portal (`PortalAction`). In the other branch
of `AcquireLaneRouteAction.AcquireLane`, and in `PrivacySituation`, it is the Sim's own position.

A straight flight is about 4 m long and one level (3 m) high. A Sim standing one level above or below the far end is
nearer in 3D to the end on the other level. Stacked flights produce exactly that spot: the ground flight's bottom landing
lies right over the basement flight's bottom end (3 m below, against about 5 m to the basement flight's top end).

The lane then starts at the end on the wrong level: the Sim walks the flight the wrong way (down and straight back up,
or up when it wanted down). Whether the landing lies over the far end depends on how the two flights are turned, which
matches "depends on the orientation".

Other portals, not affected:
- ladders: `Ladder.IsPositionAtBottom`;
- firefighter poles and tube elevators: a bottom/top position test;
- elevators: by floor.

The fix:
- When the flight's two ends are 1 m or more apart in height, the start is the end whose height is nearer
  `preferredPos`'s height. Ends on one level keep EA's 3D pick and tie rule.
- Only the slot list changes. Each slot is replaced by its lane partner (`GetPairedSlot`), in EA's lane order. The lane
  search, the lane locks and the walk stay EA's. Nothing moves a Sim, and no player order is redirected.
- `stairend` covers NPCs and is off by default. `stairendhh` covers household and selected Sims; it defaults on but acts
  only when `stairend` is on.
- Counters: other-level end used (7720), would, off (7721), household exempt (7722), asks (7723), errors (7724). With
  `stairtimelog` on, every change also writes a `stairend:` line.
- Check: `StairEndCheck "run"` / `"result"` (repro `stairend-check`).
- Offline selftest: `tools/selftest/stairend` (11 checks; the repro geometry gives EA's wrong end and the fix's right one).

Proof status: built from code (decompiled lane selection). The repro geometry is checked offline. Not yet run in game.
It is the likely cause of "down and straight back up" only when the lane is chosen from the Sim's own position. If the
player's test still shows the reversal with `stairend` on, the next suspect is the native route (section 4).

Forced repro (2026-12-21): `stairend-force`, queue `tools/harness/queues/force-pr953-1221.json`. The agent step
`stairend_force` asks EA's straight-stairs start pick for a Sim one level above a flight's bottom end, in four arms
(NPC off / on, household with `stairendhh` off / on). `StairEndCheck "result"` logs
`stairend result (switch on|off): would 7721=n, fixed 7720=n, errors 7724=n, ...`. Built from code, not yet run in game.

## 2. Placement: EA's rules for stacked flights (verified static) and `Relax`

The stair tool's validator is `0xCB9C80` (22 cdecl args; callers `0xCBBF86`, `0xCF6CCE`, `0xCF8AE8`, `0xCF8C0B`,
`0xCF9264`, `0xD370B5`). In order, the steps that matter for stacking are:

1. **stairs**, `0xB199A0` (call `0xCBB9FA`, on the stairs manager `[lot+0x2B4]`): EA's own stair-against-stair test.
   - For every existing flight whose box overlaps the new one, it takes the 8 corners of the overlap box.
   - At each corner it compares the two step surfaces: the top end's height minus 0.75 per metre from the top end
     (`0x106ACFC` = 0.75, the stair slope).
   - It refuses when the surfaces are less than **2.5 m** apart at any corner (`0x106AD28`), or when they lie on both
     sides of each other (a crossing).
2. **objects**, `0xCB97B0` (call `0xCBBA46`): objects in the steps' headroom (docs/871), then any object in the 4 m strip
   over the flight on its top level, where the flight cuts its hole.
3. **side**, `0xCB5B30` (call `0xCBBA68`): a flight from a basement level needs floor beside its top end.
4. **terrain**, `0xCB5E50` (call `0xCBBA8F`): terrain above the steps.
5. A tile loop (`0xCBBB14`, `0xB17F00` stair-at-tile): a one-level flight on the tiles one level under the new flight's
   start tile, reaching that level. This is the "two flights on the same tiles" rule. Its guard (`0xCBBAA5`: start level
   above 0 or unequal to the end level) skips it for ground and basement starts.

What this means for a basement flight under the ground flight:
- **Same direction, ends aligned:** the two surfaces stay exactly one level (3 m) apart everywhere. Step 1 passes, since
  EA's own geometry allows a Sim's headroom there.
- **Same direction, shifted:**
  - With the basement flight shifted so that its top end lies under the upper flight's run, the gap there falls below
    2.5 m (3 - 0.75 per metre of shift). Step 1 refuses: a Sim would hit the upper flight.
  - Shifted the other way, the gap only grows.
- **Opposite directions on the same tiles:** the surfaces cross. Step 1 refuses.
- docs/871 placed 8 basement flights under an existing ground flight and all were refused. The agent could not say
  which step refused. Its flights were placed by a click with the top end one tile toward -x, so most positions were
  shifted (refused by step 1, rightly). Whether the aligned position was among them is not recorded.

### Relaxation: `[StairStack] Relax` (native, default 0)

The player allowed visual clipping at stairs and doors (2026-12-05). EA's other steps refuse real clashes for Sims:
- an object in the hole or in a Sim's headroom;
- a missing floor beside the top;
- landings that are not free.
Those stay. The 2.5 m surface clearance of step 1 is the one rule that only keeps meshes apart.

`Relax=1` points the operand of the one compare in `0xB199A0` (`movss xmm1,[0x106AD28]` at `0xB19C5C`; the bytes are
checked first) at our own 2.0 m. The other reader of `0x106AD28` (`0xB18826`) keeps EA's 2.5 m.

| Stack | Gap between surfaces | EA | Relax |
|---|---|---|---|
| Aligned, same direction | 3.0 m | placed | placed |
| One tile further under the upper flight | 2.25 m | refused | placed (the upper flight's underside may clip a tall Sim's head or the railing: visual only) |
| Two tiles | 1.5 m | refused | refused |
| Crossing (opposite directions on the same tiles) | surfaces on both sides | refused | refused |

Every other step is unchanged, including landing tiles: a flight's exit must still be free on its level. So the
relaxation cannot create an exit inside another object [inferred from the landing tests `0xCB4570` / `0xCB0860`; not
run in game]. Doors keep EA's rules. Not yet run in game.

### `[StairStack] Log` (native `stairstack.cpp`, ts3native.ini, default 0, log only)

- Hooks the validator's 6 callers and its steps 1-4 (call-site rewrites; every site is checked for its expected
  `call` first).
- Writes one line per refused placement:
  `stairstack: refused by <step>: flight ends (x, z, level n) and (x, z, level n), direction d`.
- The step is one of:
  - `stairs`, `objects`, `side`, `terrain`;
  - `earlier`: landings, level height or edit zone, before step 1;
  - `later`: must reach ground, flatten.
- Lines are deduplicated (same step and same ends as the last line) and capped at 400 per session.
- No result changes.
- Steam 1.67 only (EA and retail rows 0: SKIP).
- Native self-check `TestStairStack`. Compile-checked with clang-cl `/Zs` (Steam, EA and retail tables). The MSVC
  build comes from CI; never run a clang build in game.

## 3. Test steps for the player (Steam build, CI asi from this branch)

1. Install the branch's ts3fixes package and the CI `ts3native.asi`. Set `[StairStack] Log=1` in ts3native.ini, and
   `Relax=1` for the relaxed arm (game restart between arms).
2. On an empty lot:
   - build a ground floor and a first floor with a ground-to-first flight;
   - dig a basement under it.
3. Placement:
   - In the basement, place a flight **directly under** the upper flight, ascending the same way, ends aligned.
   - Then try it shifted one tile each way, and turned around.
   - Expected from the code:
     - aligned and same direction: placed in both arms;
     - shifted one tile under the upper flight: refused with Relax=0 (step `stairs`), placed with Relax=1;
     - two tiles, or turned around: refused in both arms.
   - Each refusal writes a `stairstack: refused by ...` line in the ts3native log. Send those lines: a refusal of the
     aligned stack by any step but `stairs` is the next fix.
4. Routing:
   - Switch `stairend` on (ts3fixes tuning `kStairEnd`, or the agent `patches {stairend: true}`); `stairendhh` is
     already on.
   - Send a household Sim from the first floor to the basement and back, and from the ground floor to the basement and
     back, a few times each, with both flights stacked.
   - Expected: no "down and straight back up".
   - With `stairtimelog` on, each corrected start writes a `stairend:` line. `StairEndCheck "result"` shows the counters
     (7720 = starts corrected).
5. Control: the same walks with `stairend` off. Counter 7721 ("would") counts the starts that would have been corrected.

A text map for build_layout is not given: the layout needs a first floor, a basement and a turned stair flight, and
build_layout has no upper-floor, basement or stair-rotate step (docs/871 §"Not reproduced"). The steps above are for
the player's own build.

## 4. Siblings

The same 3D-nearest-end shape (`GetStartSlotsForApproachingSim` by `LengthSqr`) was checked across all 24 overrides:
- Straight stairs and spiral stairs: fixed (`stairend`).
- Ladders, firefighter poles, tube elevators, elevators, pools, platforms, doors, houseboats: they decide by a
  bottom/top or side test, not affected.

The other stacked-layout lead stays open, not built: a flight's exit cell inside another flight's routing footprint
(docs/988, the native route). With EA's 2.5 m rule a buildable stack does not put one flight's landing under another
flight's run, so it can only come from layouts that EA refuses.

Static rule: `tools/static/stair-end-3d.semgrep.yml` (a start-slot pick by 3D distance). Over the decompiled game it
hits 5 files, and our mods/ have none:
- `Stairs.cs` and `StaircaseSpiral.cs`: fixed.
- `Ladder.cs`: the left/right lane on the ladder's own end, which is one level.
- `SlidingBookcase.cs` and `BoxStall.cs`: both ends on one level.

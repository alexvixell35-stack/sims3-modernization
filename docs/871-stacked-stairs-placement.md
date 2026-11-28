# 871: stacked stairs (basement flight under a ground flight) and the stair placement test

Status 2026-11-28: investigation only. Multi-Sim and basement trials (s713-s715): every drop, late Sim and reversal was in the off arm; the planned-on portal set removes them, so no new switch. No fix: bug 1 was not reproduced (EA-built stacked pairs route correctly on every level; true same-footprint stacking is refused by EA's placement test), and
the placement test in bug 2 is EA's intended strictness as far as the code shows. Two community reports:

1. A basement flight placed directly under the flight to the next floor breaks routing: Sims go down and come straight back
   up, or cannot get back up. Players say it depends on the stairs' orientation.
2. Build mode refuses stairs unless nearly every nearby object is moved away, windows included.

## Earlier stair work (not duplicated)

Searched upstream PRs and issues for "stair":
- #525 stair wait deadline (`StairDup82.cs`);
- #637 ladderfoot;
- #648 sharelanes, angleentry;
- #651 petrelax;
- #737 stairflow (open).

Other repo pieces: `LevelLink.cs` (level links, reused here) and `LaneSnap*`. None of them touches stacked flights or the build-mode placement test.

## Bug 1: what the game does (verified in game, Sunset Valley new game, session s710, 2026-11-28)

- **Portal ends.** `Route.AddStairPortals` (IC `0x74B440`, `0x82F770`, `RoutingWorld_AddObjectPortals 0x82D2E0` kind 3)
  builds the portals from the object's `StairsHelper` slots. The per-kind lane loop sits behind an unrecovered jump table
  (`0x82DC4C`) [verified static].
- **Script side.** `Stairs.StairsPortalComponent` reads lane-0 ends from `RoutingSlot_Stairs_Bottom/Top<n>`.
  `GetStartSlotsForApproachingSim` picks the end by 3D distance. `OnPortalStart` sets the direction from the slot heights
  [verified, decompiled]. Each flight is its own object, so two stacked flights share no script state.
- **`StairStackCheck` (read-only, `mods/ts3fixes/src/StairStack.cs`).** Per level link it lists:
  - both lane-0 ends, with the level and room the game reads at each end;
  - flights whose ends lie within 1.5 m of each other;
  - with `"plan"`, a plan (no walk) from the selected Sim to 1 m outside every end, path by path (kind, portal object, start and end).
- **What we placed.** The basement tool digs (build UI state 16, tool 26, mode 0, drag on level 0). The stair tool places
  basement flights on level -1, always ascending toward lot -x: the tool's default facing, and no agent step rotates it.
- **Under an existing flight: always refused.** In "Condor Museum Lofts" (an L0->L1 flight ascending -x), the tool refused
  every basement flight whose run lies under the upper flight: 8 positions with the default (same) orientation. This held even
  after the upper flight's script object was destroyed.
- **Beside it or in line: placed and routing fine.**
  - Flights in line with the outdoor flight (basement top exit next to its bottom end) were placed.
  - So was one flight beside it.
  - Every plan succeeded: basement to L1 goes down the upper flight, then down the basement flight, with no down-and-up.
  - The flights that are placed and fully routable are therefore not the reported layout.
- **Not reproduced.** The reported layout cannot be built with the agent's tools:
  - no step rotates a stair;
  - build tools act on the level-0 plane (or level -1 inside a basement) whatever `build_level` shows, so no floor can be
    built on level 1 to take a new upper flight;
  - so the stacked pair cannot be built in the opposite orientation, nor by placing the upper flight after the basement one.

  Open lead [inferred, not measured]: with both flights ascending the same way, the basement flight's top end lands on L0
  inside the upper flight's L0 footprint (the space under its high end). A Sim arriving there can only go back down, which
  matches "down and straight back up" and "depends on orientation". It needs the layout built (a stair-rotate step and an
  upper-level build step in the agent) before any fix.

## Bug 1: EA-built stacked flights on upper floors (session s712, 2026-11-28)

The scope widened to ground/1st and 1st/2nd pairs, so the agent's `stair_stacks {}` step scanned every lot in Sunset Valley.
It lists pairs where the lower flight's top level is the upper flight's bottom level and their runs overlap in plan view
(each run widened by 0.45 m to each side).

- **Pairs found: 3.**
  - "Plus Plus" and "28 Hour Wellness Gym": L0->L1 under L1->L2, crossing at right angles, with 0.08 m² and 0.02 m² overlap.
  - "Wagner's Repose": L2->L3 under L3->L4, ascending the same way, with 3.9 m² overlap.
- **Wagner's Repose, walked in game** (new household, autonomy off, Go Here orders):
  - `StairStackCheck "plan"` succeeded to both ends of every flight. The one failure was the 1 m probe point past the L4
    top, which lies off the L4 floor; it was not a stair fault.
  - Level 1 to the L4 landing arrived on L4 by way of both stacked flights.
  - L4 back to level 1 went down every flight, through level 2, and arrived. No down-and-up, and no stall.
  - EA's own same-direction stacked pair routes correctly both ways.
- **True same-footprint stacking cannot be built.**
  - The stair tool's ghost on level 1 under the L2->L3 flight was red. Furniture stood under it, and the upper flight's
    steps fill the headroom over the lower flight's high end in either orientation.
  - EA's placement test (bug 2) keeps a flight's steps out of another flight's headroom. The pairs that can be built are
    offset or crossing, and those route correctly.
- **Verdict: not reproduced.** No fix was built, under the bug-fixes-only rule. A player save with the failing layout is
  the next step. Read it with `StairStackCheck` (and `"plan"`) before writing any code.

## Multi-Sim and basement trials (sessions s713-s715, 2026-11-28)

Agent step `stair_trial` (`mods/ts3agent`, hot-reloadable) runs the trials:
- Each Sim first walks to its start with a Go Here, one Sim at a time. That walk is not measured and nobody is placed.
  (Placing a Sim on an upper floor leaves it with a stale routing level, so the s714 batches that placed Sims are not
  counted below.)
- Then every Sim gets a timed, user-directed Go Here, and the game is sampled every frame.
- Counted per Sim:
  - arrival, within 30 sim-min (a single Sim takes 5-13 sim-min, so a 5 sim-min cap would mark every walk late);
  - Go Here dropped early (a route fail);
  - level reversals x,y,x (down then back up, or up then back down);
  - stand-waits: 1 s or more without moving, within 2.5 m of a flight end.
- Arms run back to back for each mix:
  - off: everything off;
  - on: the planned-on portal set (`sharelanes`, `simpass`, `angleentry`, `standwaitfix`, `standwaitlocked`,
    `clipwait`, each with its hh switch).
- `stair_stacks {basements: true}` found no basement flight on any Sunset Valley lot. The basement was dug on an empty
  lot, with three basement flights: L-1 to L0, about 4.8 m long.

Results. Runs = Sim walks. Waits = stand-waits and their total length.

| Case | Arm | Runs | Arrived | Dropped | Late | Reversals | Waits (total) |
|---|---|---|---|---|---|---|---|
| Wagner's Repose L2->L3->L4, up+down (s715) | off | 20 | 20 | 0 | 0 | 1 (setup) | 0 |
| | on | 20 | 20 | 0 | 0 | 0 | 0 |
| Wagner's Repose, down+down (s715) | off | 20 | 20 | 0 | 0 | 0 | 19 (29.7 s) |
| | on | 20 | 20 | 0 | 0 | 0 | 19 (23.4 s) |
| Wagner's Repose, up+down (s713) | off | 20 | 19 | 1 | 0 | 0 | 25 (49.5 s) |
| | on | 20 | 20 | 0 | 0 | 0 | 11 (12.0 s) |
| Wagner's Repose, 4 Sims (s713) | off | 40 | 31 | 6 | 3 | 0 | 52 (122 s) |
| | on | not run (a Sim died in a fire) | | | | | |
| Basement, single up / single down | both | 5 each | all | 0 | 0 | 0 | about 1.3 s per trip |
| Basement, up+down | off | 20 | 20 | 0 | 0 | 0 | 38 (94.5 s) |
| | on | 20 | 20 | 0 | 0 | 0 | 20 (34.0 s) |
| Basement, down+down | off | 20 | 20 | 0 | 0 | 0 | 33 (48.0 s) |
| | on | 20 | 20 | 0 | 0 | 0 | 24 (33.6 s) |
| Basement, up+up | off | 20 | 20 | 0 | 0 | 0 | 34 (58.7 s) |
| | on | 20 | 20 | 0 | 0 | 0 | 22 (50.2 s) |
| Basement, 4 Sims | off | 40 | 37 | 2 | 1 | 2 (one Sim: 0>-1>0>-1) | 126 (385 s) |
| | on | 40 | 40 | 0 | 0 | 0 | 52 (98.2 s) |
| Basement object (one Sim to a basement bookshelf, one Sim up) | off | 20 | 13 | 7 | 0 | 0 | 20 (43.9 s) |
| | on | 20 | 20 | 0 | 0 | 0 | 22 (31.1 s) |

The level-reversal check also catches a setup that did not finish. The one "up+down off" reversal in s715 followed two
setup walks that failed.

What the logs show (`routefaillog`, `lanewaitlog`):
- **EA's lane rule.** EA gives one lane to one direction at a time (docs/686 §8.1), and Wagner's stacked flights have
  one lane each. Sims meeting at the shared landing wait up to 5 sim-min for the lane (`lanewait` lines), and a Sim in
  the dead-end L4 turret gets plan fails while the lane is held. That explains the s713 off-arm drops and late Sims.
- **Basement drops.**
  - In the object case, 7 off-arm Go Heres from the basement up were dropped at plan time with
    `FailedBecauseNoDestinationSpecified` while the other Sim came down to the bookshelf. Cause not traced.
  - One basement Sim went down, back up and down again (0>-1>0>-1) in a 4-Sim off trial.
- **On arm.** Every multi-Sim on arm ran with 0 drops, 0 late Sims and 0 reversals, and the stand-wait time fell by
  25-75 %.
- No snap lines. No `clipwait` line for a household Sim; `simpass` walk-throughs are not logged one by one.

Verdict:
- The failures players describe (drops, down-and-back-up, Sims stuck at a landing) show up only in the off arm, at
  low rates. They come from EA's one-direction lane rule on narrow flights and in small landings, with basements and
  stacked flights alike, not from the stacking itself.
- The planned-on portal set already removes them. No new switch was built.
- Not reproduced: a wrong entry or exit level on a basement flight. Every flight end read the right level and room,
  and every plan to level -1 succeeded.

## Bug 2: the placement test (verified static)

- `0xCB97B0` (scratch name `ModularStairsPlacementHelper/DoesModularStairsIntersectObjects`) walks the flight step by step.
  Each step below the level's headroom height goes to `0xCB8C30` (`objectsToTest` / `objectsOnTile`).
- `0xCB8C30` gathers candidates in two ways: a physics range query over the step box, and the objects on the step's tiles. It
  passes each one to `0xCB5810`, which first compares flat AABBs: the object's bounds at `+0x44/+0x48/+0x50/+0x54` against
  the step box.
- An object whose AABB overlaps the step box blocks the stair only when its 8 box corners straddle the stair's sloped
  surface: some corners at or above it, some below.
  - An object entirely under the steps does not block, nor does one entirely above them (a ceiling lamp, a high shelf).
  - A window whose box spans the step surface does block.
- Then the strip over the flight's own footprint on the upper level is queried (`0xAC9460`, `Lot/GetObjectsWithinRect`,
  footprint-polygon test on). Any object there blocks, because the flight cuts a hole in that floor.
- Error strings live in the table at `0x1183230`:
  - `ModularStairsCantPlaceTop` / `Bottom`;
  - `CantReserveSpaceOnUpperFloor`;
  - `CantPlacePortal`;
  - `BlockedByWall`;
  - `CantIntersectModularStairs`.
- **Verdict: EA's design.** Every test compares the object's real bounds with the stair's step volume or the hole it cuts.
  Windows block when their box spans the steps, which is EA's intended strictness.
- **One oddity, not a confirmed bug.** The four flat AABB comparisons in `0xCB5810` (`comiss; ja` at `0xCB58EA`, `0xCB58F9`,
  `0xCB5904` and `0xCB5913`) count boxes that only touch as overlapping. Whether a real object's bounds ever exactly meet a
  step box (both are tile-aligned) was not measured: the in-game test (bookshelf beside a stair spot) did not get the shelf
  placed. Until a measurement shows placements refused by touching boxes only, this stays EA's behaviour; the fix would be
  `ja` -> `jae` (0x87 -> 0x83) at those four sites.

## Agent steps added for this (`mods/ts3agent`, hot-reloadable)

- `tool_drag {tiles, screen: true, dx?, dz?, dy?, dwell?}`:
  - pixels from `World.GetScreenSpacePos`, the game's own projection, at a tile corner plus an offset;
  - build_layout's drag, with a hover first and wall-clock ticks, so it works while build mode is paused;
  - the old floor-pick path failed with calibration errors over 20,000 px.
- `floor_grid {level, x0, z0, x1, z1}`: a solid-floor and wall map per level.
- `stair_lots {}` and `{home: true}`:
  - without `home`, vacant residential lots with an L0->L1 flight not on a foundation;
  - with `home: true`, the home lot's flights with their ids and end tiles.
- `destroy_object {id}`.
- `stair_trial {legs, trials, timeout_min, landings}`: timed multi-Sim Go Here trials measured every frame (see the
  multi-Sim section); `{result: true}` reads them, `{stop: true}` ends a batch.
- `stair_stacks {}`: stacked flight pairs on every lot (lower top level = upper bottom level, plan overlap, relation
  same / opposite / cross); `{basements: true}` lists every flight whose bottom is below level 0.

Basement repro steps:
- `reflect_call Sims3.UI.BuildController.sController.SetItemState [16]`;
- `tool_select {tool: 26}`;
- `reflect_call Sims3.SimIFace.UserToolUtils.SetUserToolMode [0]`;
- `tool_drag {tiles, screen, dx: 0, dz: 0}` corner to corner, on display level 0.

Stairs: `tool_select {tool: 16, product: "first"}`, then a one-point `tool_drag` on display level -1. The flight's top end
lands one tile toward -x of the click.

# 723. Upper bunk Make Bed (bunkmakebed, 2026-12-11)

Status: forced repro `bunkmakebed-force` PASSED in game (job bunkmakebed1212, 2026-12-12); both ON in the v0.3.5 RC. Switches `bunkmakebed` (Sims the player does not control) and
`bunkmakebedhh` (household and selected Sims), both ON in the v0.3.5 RC; the hook goes in only when one of them is on at load.
Counters 9520-9529 (`kCounterSlots` 9530, reservation `fixes-9520`). Code `mods/ts3fixes/src/BunkMakeBed.cs`, rules
`BunkMakeBedCore.cs`, check `Fixes.BunkMakeBedCheck run|result|lot`, self-check `tools/selftest/bunkmakebed`, forced repro
`bunkmakebed-force`.

## 1. The bug

Player logs 1211c §2.3: Maya's `BedMakeBed` on `BunkBedUpper` fails Plan NoPath twice. The goal is at the upper bunk's
height and the router names `BunkBedLower` as the blocker. The upper bunk stays unmade, `GetOutOfBed` pushes Make Bed again
after each sleep (`Bed.ShouldMakeBed`), and the definition's `Test` keeps offering it to autonomy.

[verified, decompiled] `BedMakeBed.Route` builds the slot list of the unmade free parts and calls
`Actor.RouteToSlotList(Target, slots)`: the slots are looked up on the bed object itself. Every other bed part walk uses
the part's `RouteTarget`: `Bed.cs:150` (sit), `Sim.cs:38010`, `SimRoutingComponent.RouteToUnusedPart` /
`PlanToUnusedPart` (get in to relax or sleep). `PartData.RouteTarget` is the container for a plain bed.
`BunkBedUpper.BunkBedSetup` sets `BunkBedUpperData.mRouteTarget` to the `BunkBedContainer` for both parts, so the upper
bunk's own get-in walk goes to the container's `RoutingSlot_0/1`. Make Bed alone asks the upper bunk object, whose own
`RoutingSlot_0/1` sit at its height (the log's goal). The lower bunk routes on its own `RoutingSlot_4/5` and is not
affected. Loft beds (`BunkBedCheapLoft`, lower bunk hidden) have the same upper part.

[verified, RSLT of the container in `DeltaBuild0`, instance 0x7A47FBB0469738FF] the container's rig has exactly two routing
slots, `RoutingSlot_0` and `RoutingSlot_1` (the upper parts' names), at x = -0.919 / +0.919, y 0, z 0.886 on their
bones, facing each other: the two long sides at floor level.

[verified, JAZZ `BedMakeBed`] the state machine has no `IsUpperBunk` parameter (it reads `MakeOppositeSide`, `x`,
`bed`): every bed plays the same `a2o_bed_make_*` clips. The Sim's clip binds the `bed` actor to a slot (one actor slot
entry on the `a2o_bed_make_pat_x` play node), so whether the Sim stays on its floor slot while the upper bunk is the
`bed` actor cannot be told offline [open]. `BunkMakeBedCheck result` reads the Sim's height over the slot it walked to
during the clip ("on its slot" / "lifted"), and the repro fails on "lifted".

EA's `Route` has no fallback: one `RouteToSlotList`, then `false` (or `FailedToStart` with no slots). Only autonomy and
`GetOutOfBed` retry, with the same plan.

## 2. The fix

A swap of `BedMakeBed.Route` (stub `RouteOrig`, yields: the walk; swap-stack row added). At its start, read-only: the
unmade free parts, the slots, and each part's `RouteTarget`.

- No such part, or every part routes on the bed: EA's `Route` (plain beds, the lower bunk, tents, pods).
- Parts route through different objects, or the object is gone or out of the world: EA's `Route` (counted).
- Every part routes through one live object: the same slot list is walked on that object (`RouteToSlotList`), then EA's
  own pick: `GetPartWithSlot`, not in use, `SetContainedObject`, else `FailedToStart`. A part that is not found ends the
  same way (EA would throw on it).

Scope per Sim with `BlockedUseCore.Decide` (shared with blockeduse and makebedboth): off for that Sim = counted as
"would", EA's walk. No teleport, no clip, no player order redirected: the player's Make Bed walks to the slots EA's own
get-in uses. The rest of `BedMakeBed.Run` is EA's (made flag, continuation, events). `BedSingleData` copies "made" to the
other part, so one make covers the bunk.

Propagated: `MakeBedBoth.MbPlan` (and its lot report) and the agent's `bed_setup` planned a part on the bed too; both
now plan on the part's `RouteTarget` (no change for plain beds). Sibling search in decompiled gameplay code (routes to a
part's `RoutingSlot` on a bed): only `BedMakeBed.Route`. `PartComponent.GetClosestEmptyPart` measures distance on
`Container` (a lead without effect: both upper parts share the container's x/z). `WooHoo`, `StartBedCuddleB`,
`BedDreamPod` route on `BedMultiPart` (double beds: RouteTarget is the bed).

| Counter | Meaning |
|---|---|
| 9520 | Make Bed runs whose free unmade parts route through another object |
| 9521 | on: walked to that object's slot and put in the part |
| 9522 | on: the walk failed |
| 9523 | on: the part was taken during the walk (FailedToStart) |
| 9524 | would: switch off for this Sim (household without `bunkmakebedhh`, NPC without `bunkmakebed`) |
| 9525 | EA's walk: parts route through different objects, or the object is gone |
| 9526 | errors in the read-only start (EA's walk then) |
| 9527 | "lifted" reads by the check (the Sim more than 0.5 m off its slot) |

## 3. Proof status

- Offline: `tools/selftest/bunkmakebed` (rules, scope, 6 hand mutants all caught; source rules: default ON in the v0.3.5 RC, tuned gate,
  hook only when on at load, ShortcutOn cases, counters covered, RouteTarget walks). ts3fixes builds.
- In game: forced repro `bunkmakebed-force`, job `bunkmakebed1212` (2026-12-12): **PASS**, one firing, one load, one
  run per arm. Package built `--on bunkmakebed --on bunkmakebedhh`; the off arm turns both off at run time. A bunk bed
  in the middle of a 7x6 room, both upper parts flagged unmade, setup gate `plan own=False via=True` (else HOLLOW), the
  active household Sim ordered Make Bed.
  - Off: the upper bunk stays unmade (both parts `made=false`), `would` 1.
  - On: "on its slot (0.00 m) during BedMakeBed", both upper parts `made=true` (read twice), routed 1, walk failed 0,
    part taken 0, errors 0; no "lifted" read.
  - An earlier job, `bunkmakebed1211`, was VOID (the on-arm check regex could not match the second part); it is not
    counted.
- Not tested: NPC-only scope (`bunkmakebed` without `bunkmakebedhh`), autonomous Make Bed, other bunk bed models, a
  long soak with the switches on.

Pre-mortem: if the on arm reads "lifted", EA's clip frame is the upper bunk and the Sim floats while making; the fix must
then stay off (or play the clip against the container), and EA's bug stays as it is.

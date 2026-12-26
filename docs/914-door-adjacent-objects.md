# 914: Objects next to a door or arch (`dooradjport`, `dooradjslot`, `dooradjsnap`, `dooradjjig` + `hh`; 2026-12-04, `post/dooradj-1204`, built, default off, not yet run in game)

Community report: "chairs and other objects placed next to doors or arches can't be used, even without MoveObjects."
Code `mods/ts3fixes/src/DoorAdj.cs`, rules `DoorAdjCore.cs`, selftest `tools/selftest/dooradj` (34 checks), repro
`dooradj` (`tools/harness/repros.json`), sibling rules `tools/static/dooradj-siblings.semgrep.yml`. Counters 5920-5947.

## 1. What was there already

- Dining chairs and bar stools: `doorseat` / `seatreach` / `seatsnap` (docs/686 §39, ON since the 2026-11-28 import).
  Their cause is the chair's own pull-out / feet test (`World.TestObjectPlacement`) counting the door's keep-clear area.
  Forced repro s682: off 26/36 seated, on 36/36. A chair the buy tool slots without MoveObjects was usable in s682
  (the buy-mode test refuses the slot facing the opening).
- Any object whose slot an NPC cannot reach: `blockeduse` (docs/686 §10, ON for NPCs, `blockedusehh` off).
- So the open part of the report is the non-seat objects (counter, stove, fridge) and household Sims next to a door.

## 2. Cause [inferred from code; the in-game check is the `dooradj` repro, s1540, queued]

[verified, decompiled] Object use walks to the object's routing slots (`RoutingComponent.RouteToSlot`, one slot or a
list; counter tops through `SurfaceSlotWithRoutingSlots`, which already turns the slot obstruction test off). EA's
planner has a route option for exactly this cause, `RouteOption.IgnorePortalTunnelFootprintsAtDestination`
(`0x80000000000000`; read in the IC closure, docs/92), set by EA only for the horse stall and the mysterious device
door. [inferred] A slot whose Sim footprint reaches into a door's or arch's tunnel area is refused as a destination,
so the plan answers "no destination" / no path while the Sim could stand there. Slot reservation is not the cause (a
Sim blocker keeps the game's answer in all rules below); the approach check (route-fail shrug after the walk) is the
chair-only `CanScootBack` already covered by doorseat.

`DoorAdjCheck lot` decides between the three candidates in game: per routing slot of every object within 3 m of a door,
the plan as the game makes it, again with the doorway area ignored, and through objects without the slot obstruction
test; plus EA's `RouteToObjectRadius(o, 0.7)` ring (counter "Clean" and kin). A slot that plans only with the doorway
area ignored confirms the portal-clearance cause.

## 3. What is built (all default off, each with an `hh` variant for household and selected Sims)

Order after a failed plan (`RouteBackoff.cs` Plan / Replan hook) to an object with a door or arch within 1.5 m of a
wanted slot (2.5 m of the object for ring routes), no Sim blocking, no locked portal:

1. `dooradjport` / `dooradjporthh`: the plan is made again with `IgnorePortalTunnelFootprintsAtDestination`. The walk
   is the game's own plan; only the end may reach into the doorway area (clipping at portals is allowed). Also for ring
   routes to an object (sibling, §5).
2. `dooradjslot` / `dooradjslothh`: a caller that wanted one slot also gets the object's other routing slots on the same
   face (within 1 m, facing within ~45 degrees, same level), the wanted one first. List callers are left alone: they read
   the chosen slot's index and would refuse another slot.
3. `dooradjsnap` / `dooradjsnaphh`: blockeduse's rules for this case even with `blockeduse(hh)` off: a 2.5 s grace and
   the game's plan again, the walk through objects (at most 6 m), then the snap onto the nearest wanted slot, faded when
   seen; the way out is blockeduse's.

A locked door is never bypassed: a "destination portal locked" plan keeps the game's answer, no retry or snap runs for
a Sim outside a room the player locked against it (`HhDoorLockedAgainst`, docs/686 §41). Off = compare mode: counted
("would"), nothing changed. Optional build-mode warning for an unreachable slot: not built (lead).

Counters: failed object plans by a door (5920) / would (5921) / out of scope (5922) / doorway area ignored tried (5923),
planned (5924) / other slot tried (5925), planned (5926) / kept: locked portal (5927), Sim blocks (5928) / snap cases
(5929) / walked after the grace (5930) / clip (5931) / snap (5932) / faded (5933) / errors (5934) / lines (5935) /
still failed (5936) / check orders (5937) / ring routes (5938).

## 4. Repro `dooradj` (queued as spool job s1540, not yet run)

Room 11x7, inner wall with a door (x1), an arch (x5) and a door (x9). Tables in front of and beside the door and the
arch; counter + stove beside the x9 door above the wall, fridge + counter beside it below. Chairs slotted the buy-tool
way (`DoorSeatCheck furnish`, no MoveObjects). Steps: `DoorSeatCheck lot`, `DoorAdjCheck lot` (root cause per slot),
then per arm (off / all six on) each object by a door used (fridge snack, seats sit; `DoorSeatCheck seated`), a stove
recipe cooked from the fridge, `DoorAdjCheck seen` (cases, food objects, what the Sims do), counters. `routefaillog`
on for the whole load. Pass reading: off arm lists failed slots with the doorway area as the only refusal; on arm
5924 > 0, those uses succeed, no new `routefail:` lines elsewhere, no stuck Sims, errors 0.

## 5. Siblings (`tools/static/dooradj-siblings.semgrep.yml`, run over the decompiled gameplay code and `mods/`)

- `dooradj-portal-tunnel-option`: EA sets the option at 2 sites only (horse stall, mysterious device door).
- `dooradj-object-radial-route`: 359 EA sites route to a ring round an object (not a slot). Same destination test, not
  seen by the slot retry: **fixed** by extending `dooradjport` to these plans (same switch, counter 5938, not yet run).
- `dooradj-usetime-placement-test`: 20 EA methods take a Sim and call `World.TestObjectPlacement` (seeds `ChairDining`
  x2, `ChairBarStool` matched; covered by doorseat). Each lead read in the decompiled code:

| lead | test | on refusal | door keep-clear the cause? | result |
|---|---|---|---|---|
| `Umbrella.RouteToUpgradeJig` | upgrade jig on the umbrella's spot, `Routable`, umbrella + Sim ignored, no `AllowInFrontOfDoors` | route-fail balloon, the upgrade ends | yes: an umbrella placed legally beside a door is refused | **fixed**, `dooradjjig(hh)` |
| `SocialJigTwoPersonHorseKick.PlaceJig` | kick jig behind the horse, `TemporaryPlacement`, no flag | balloon + "not enough space" notice | yes: a horse standing by a door | **fixed**, `dooradjjig(hh)` |
| `GardenGnome.RouteToGnome` | the gnome itself at the slot it is kicked to | that slot dropped | no: the gnome would land in the doorway (refusal is right) | kept |
| `PoolLounger.TestCanPlace` (drift) | the lounger's drift jig | that drift dropped | no: the lounger itself moves (refusal is right) | kept |
| `Terrarium` (2), `RidingSkill.CreateAndPlaceJig`, `DanceFloorStore` | a jig at the Sim's spot | `FindGoodLocation` nearby | no failure (another spot is found) | kept |
| `TombTrap.GetCrossableRoutingSlots` | the Sim at the crossing slots | slot dropped | EA already passes `AllowInFrontOfDoors` | kept |
| `PlatformPortalComponent.DoAdditionalLaneChecks` (4) | lane slots | next lane | EA already passes `AllowTunnelPortalIntersection` | kept |

  `CarrySystem.PutDownOnSpot` / `PetCarrySystem` and our `PutDownPlace` refuse a put-down spot in a doorway on purpose
  (not a bug). Our `SeatClash` scoot test allows only Sims and runs after doorseat's door retry (no sibling bug).

`dooradjjig` / `dooradjjighh` (`DoorAdjJig.cs`, counters 5939-5947, default off): swaps of the two methods set a scope
(their own task only: the methods can yield); swaps of the two `World.TestObjectPlacement` overloads they use pass
through outside a scope. Inside it, a refused test without the flag and with a door or arch within 2.5 m of the spot is
made again with EA's own `TestObjectPlacementBooleans.AllowInFrontOfDoors` (0x200, which EA passes for the tomb trap,
pushable statues and outdoor trash cans). The jig is temporary; door locks are not a placement question and stay. Off =
compare mode (the retry is counted as "would pass", the game's answer returned). `DoorAdjCheck jig` tests the umbrella
upgrade jig on every door-adjacent object's spot of the repro lot, with and without the flag (cause check). The horse
kick is not exercised by the repro (needs a horse).

## 6. Proof status

- Built from code (decompiled EA routing + existing doorseat data); ts3fixes and ts3agent compile with Roslyn on Linux;
  selftest 34/34. Not yet run in game: the repro s1540 is queued in the slot spool.
- Forced repros (2026-12-21): `dooradjport-force`, `dooradjslot-force`, `dooradjsnap-force`, `dooradjjig-force`, queue
  `tools/harness/queues/force-pr907-1221.json` (one job each). Each job copies a fridge (slot: an object with two approach
  slots on one face; jig: the umbrella upgrade jig) to a spot by a door where the game's plan or placement test fails and
  the fix's retry passes, checks that again (setup gate), then runs an NPC and a household Sim with the switches off
  (`verdict: BROKEN`) and on (`verdict: FIXED`). Log lines `<sw> result (switch on|off): would, fixed, errors`; new
  counters 26070 (snap would, counted with the switch off) and 26071-26077 (household part of would / fixed).
  Since 2026-12-24 each arm is one direct call (simulated): the household Sim and an NPC stand by the door only while the
  command runs, and go back to where they were, so the active Sim may be at work. For `dooradjsnap` the failed plan is
  handed to `BuBegin`, which shows only that the fix takes the case; the grace time, the walk through objects and the snap
  are read in code, not forced.
  No arm has run in game: all four stopped at the old set-up step in job r24-on201. The 12-05 `dooradj` run never made the case (6 of 9 objects placed).

Save (2026-12-26): the two jig hooks of `dooradjjig` hold only a `SaveHold` number while EA's methods wait, so a save made meanwhile can write them. After a load in between the game's own answer stays.

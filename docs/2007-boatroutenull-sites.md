# 2007. boatroutenull: the other null boat routes (interaction sites, the helm cruise, the kraken, GetOutIntoWater)

Switch `boatroutenull` (tuning `kBoatRouteNull`, default off; the swaps below go in only when it is True at load, from
`ApplyBoatRouteNull2`). On the fork these parts were docs/385 §1 (branch `fix/leadsA-1211`), docs/812 §4
(`fix/unseenlotfail-1212`) and docs/385 §4 (`fix/boatgetout-1212`). Counters 9460-9462, 9652-9653, 9662-9664.

## 1. boatroutenull: BoatAround and WaterskiDrive (inside `boatroutenull`, no new switch)

**EA** [verified, decompiled `Boat.cs`, `GameObject.cs`]: `GameObject.CreateRoute()` is `RoutingComponent?.CreateRoute()`,
so a boat disposed while its driver still sits in it (the state of all 7 natural `boatroutenull` hits, `destroyed True,
inWorld True`) gives a null route. Two more bodies use that route at once:
- `Boat.BoatAround.Run` (line ~406): after the roam's `Target.DoRoute(route)` (yields) it calls
  `Target.CreateRoute().SetOption2(...)`. Its first step, `CreateRoamingBoatPath -> CreateRoamingPathInternal`, also uses
  `CreateSubPath`'s null route without a check. `BoatAround.Definition.Test` refuses a boat with no RoutingComponent, but
  Run is not tested again.
- `Boat.WaterskiDrive.Run` (line ~1231): pushed onto the driver by `WaterskiHere` / `Waterski.Run`, so it runs after the
  driver's current interaction ends; its Test is `true`. With a destination it starts with
  `Target.CreateRoute().SetOption(...)`, otherwise the same roam.

**Fix** (switch on): a boat with no RoutingComponent at entry gets EA's failed-plan answer (BoatAround: false, its result
when the roam plan fails; WaterskiDrive: its own failed-plan tail: `Finished` exit reason, `FinishLinkedInteraction(false)`,
`WaitForSyncComplete`, false, so the skier's linked interaction ends as after any failed plan). A `NullReferenceException`
out of either body while the boat is gone now returns false (WaterskiDrive also finishes the link); any other exception,
or one with a live boat, goes on. BoatAround rides boatroamcap's `BrcRunHook` (always installed); WaterskiDrive's hook
goes in only with `kBoatRouteNull` on at load. Switch off: counted in 9462, EA throws as before. Rules:
`BoatRouteNullCore` (also used by the older `RouteBoatToLandOnWayToPosition` hook now). Self-check
`tools/selftest/boatroutenull` (8 hand mutants).

Pre-mortem: a disposed boat with its driver still seated is the bug state itself; answering false leaves the Sim in it as
the older hook does (12-07 natural hit with the switch on: the Sim got out through GetOutOfBoat). A BoatAround whose
second plan threw after a good roam now ends false instead of true: only commodity scoring differs, and EA's
`Cleanup` ends the commodity updates. No natural hit of these two sites is in our logs (none searched up); the shape is
the same as the seven. Forced repro not feasible (a boat must be disposed under a seated driver between push and run).

## 2. boatroutenull: Helm.GoCruising and PositionBoatForAttack (slots 9652-9653, built, not run in game)

Found in the survey of unseen NPCs' on-lot plan failures (docs/2005 in the unseenlotobj PR).

Under the existing switch `boatroutenull` (§1 above; hooks go in only with `kBoatRouteNull` on at load,
`ApplyBoatRouteNull2`). [verified, decompiled]

- `Helm.GoCruising.Run` (the helm's map-view cruise for a houseboat): `houseboat.CreateRoute().IsPointRoutable(hit)`, then
  `Houseboat.RouteToRadialRange`, which plans with `CreateRoute()` again after `LeavePort` and `WaitForSafeToRoute` (both
  yield). A houseboat with no RoutingComponent gets EA's own "no houseboat" answer (false) at entry; a
  NullReferenceException out of the body while it is gone returns false. Hook `BrnCruiseHook` (the class is private: patched
  through `GetNestedType`). Counter 9652.
- `PositionBoatForAttack.Run` (the kraken pushes it on a boat's driver): `Target.CreateRoute().SetOption2(EndAsBoat)` then
  `PlanToSlot`; the same answers (EA's failed-plan false; the failure callback `KrakenHelper.AttackFailed` ends the attack).
  Hook `BrnKrakenHook`. Counter 9653.
- `Terrain.ModifyRouteForSpecies` (follower placement): its `boat.CreateRoute()` branch is dead code: the method returns at
  `if (boat != null || ...)` before it, and `boat` is never set again. No site.

Shared body `BrnRun` (BoatRouteNullCore.Entry / Swallow, other exceptions rethrown). Check: `node
tools/selftest/boatroutenull/run.ts` (rules + the sites' wiring). Swap rows in `docs/data/swap-stack-audit.csv`.

## 3. boatroutenull: GetOutIntoWater with an empty routing-slot list (inside `boatroutenull`, no new switch)

Fork branch `fix/boatgetout-1212`. Counters 9662-9664. Built from code,
offline self-checked with hand mutants, **not yet run in game**.

**Hit** (2026-12-12, `hbnodest1212-ip`, Isla Paradiso, switch off): an NPC on an autonomous Go Home threw
`ArgumentException: The list is empty` in `RandomUtil.GetRandomObjectFromList(Slot[]) < Boat.GetRoutingSlotForSeatSlot <
Boat.GetOutIntoWater < Boat.GetOut < Boat.GetOutOfBoat.Run`, posture `SittingInBoat`. Our hooks on that stack
(`BoatGetOutDiagHook`, `BoatLandStuckHook`) pass the arguments through unchanged and the throw is inside EA's
`GetOutOfBoat.Run` (before boatlandstuck's own step), so it is EA's.

**EA** [verified, decompiled `Boat.cs`, `BoatTaxi.cs`]: `GetOutOfBoat.Run` sends a passenger who can swim
(`ShouldGetOutIntoWater`: `Driver != Actor`) to `GetOut(..., tryWaterFirst: true, ...)`. `GetOutIntoWater` with no specific
position maps the seat to a routing slot: `ContainmentSlot_1..6` by a fixed switch, any other seat to a random entry of
`GetRoutingSlots()`. `BoatTaxi.AddToVehiclePassenger` seats every passenger in `Slot.None`, so a water-taxi passenger
always takes the random pick, and a boat model with no routing slots throws there, after `GetOut` has faded the Sim out
and cleared its routing parent (EA's finally releases the seat; the Sim keeps the boat posture until a reset).
[inferred] the boat was a water taxi (the only EA boat that seats in `Slot.None`; no override of
`GetRoutingSlotForSeatSlot` exists in EA's code).

**Fix** (switch on; the `Boat.GetOutIntoWater` swap goes in only with `kBoatRouteNull` on at load): when there is no
specific water position, the seat is not one EA maps, the boat type keeps EA's `GetRoutingSlotForSeatSlot` and
`GetRoutingSlots()` is empty, `GetOutIntoWater` answers false before its body, its own answer when no water spot is
found. `GetOut` then takes its land branch (`GetOutOntoLand` at the shoreline spot `GetOutOfBoat.Run` passed in), as
after any failed water exit. Every Sim (an exception becomes EA's failed answer); no teleport beyond EA's own land exit.
Counters [9662] answered false, [9663] errors (EA's body ran), [9664] compare mode (armed, switch off after: the case met, EA's body runs). Rule: `BoatRouteNullCore.WaterEntry`;
self-check `tools/selftest/boatroutenull` (6 more hand mutants, 14 in all).

Pre-mortem: if `GetOutOntoLand` also fails (no valid shoreline spot), EA's GetOut pops the posture where the boat is,
the same end EA gives a failed water and land exit. Siblings (leads, no hit in our logs): `DrillHole` (two random picks
of `GetRoutingSlots()` on EA's own fixed model); rabbit-hole `EnterSlots` picks are guarded in `RabbitHoleDirect.cs`.
Forced repro `boatgetout-force-off` / `-on` (not yet passed; Isla Paradiso). Run 1217 showed a live water taxi has 4
routing slots, so the list is empty only for a destroyed boat (`GetRoutingSlots()` reads `Slots.GetRoutingSlotNames` of
the object id): the natural boatroutenull state of a Sim seated in a disposed boat. The soak hit came through
boatlandstuck's `GetOut` (`boatlandstuck: pass threw ArgumentException: The list is empty`). Agent `boat_taxi_getout`
(TEST-ONLY): EA's water taxi, two NPCs of one household board it (the second in `Slot.None`), the driver gets out (the taxi
stays for the passenger), the taxi is destroyed under the passenger, then EA's `Boat.GetOut(passenger, land spot,
tryWaterFirst: true)` in a one-shot task. Gate: routing slots 0 after the destroy. Off: [9664] and EA's throw (caught and
named by the stage); on: [9662], GetOut returns and the passenger is on land. Run 2: the gate wording (the line now says
destroyed from our own destroy call: HasBeenDestroyed still read false a poll later, with the routing slots already 0),
and an object left in hand by the teleport made EA's boarding throw in CarrySystem (now a setup gate: hands free). Run 3: off proved
EA's throw; on, the taxi read 0 routing slots 2 s after setup, before anyone boarded, and every BoardBoat was refused (no
boatroutenull site runs before a Sim sits in a boat; its counters were 0). Setup now queues the driver's boarding itself, and
a taxi lost before boarding is remade (twice at most) and named in the line.

## 4. Soak runs with the switch on [measured: one load per arm]

`boatroutenull` was on in both arms of the combo soaks from combo-1211g on (§1 since g, §2 and §3 since combo-1211l):
Isla Paradiso arms g, i, k, m and Sunset Valley arms g, k, m. No site fired in any of them: 9460-9462 (read from combo-1211i on), 9652-9653 and
9662-9663 all read 0, as did the older hook's 3982-3984, and no `boatroutenull:` line was logged. So every hook installed
and ran without an error, but the cases themselves never came up: the fix of each site is untested in game.

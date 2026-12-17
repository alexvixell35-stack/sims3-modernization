# 385. Leftover leads 12-11: boat null routes in two interactions, the dancing-jig walk, paparazzi through arches

Branch `fix/leadsA-1211` (off `test/combo-1211`). Counters 9460-9479 (by hand above every branch's `kCounterSlots`,
docs/registry.md). Every part is built from code, offline self-checked with hand mutants, **not yet run in game**. The
tendclip privacy part of the same branch is docs/895 §2c.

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

## 2. dancejigfail / dancejigfailhh (default off)

**EA** [verified, decompiled `Stereo.cs`, `DanceFloorStore.cs`, `Sim.cs`]: `Stereo.DanceSolo.RouteToAndPlaceDancingJig`
(BaseRun of every stereo, dance floor, fairy house and violin dance; `MusicalInstrument` too),
`DanceFloorStore.RouteToAndPlaceDancingJigIgnoringFloor` and `Sim.RobotDance.RouteToAndPlaceDancingJig` search a jig
spot in the Sim's room when it cannot dance where it stands, then walk with
`!route.PlanToPoint(spot).Succeeded() || !actor.DoRoute(route)`.

**What the Sim does after the failed plan:** the interaction ends false. No stuck jig: `DanceSolo.Cleanup` destroys both
jigs and takes the Sim off the stereo's listeners, the floor's use list and the speaker's dancers (RobotDance's Cleanup
destroys its stereo and jig). But `SimRoutingComponent.DoRoute`'s failure path is skipped: no `DoRouteFailureBehavior` and
no `ExitReason.RouteFailed`. `InteractionQueue` calls the target's `UpdateBlockTime` only when an `ExitReason.CausesBlocking`
bit (0x10687, RouteFailed among them) is set on an autonomous interaction, so the stereo is never blocked and autonomy
picks the same dance at once: walk to the stereo, fail the jig plan, end, again. Route logs: `Stereo.DanceSolo` 285
household jig plan failures (docs/882 §7, the one pre-planned site "with weight"). autonomyfailcooldown (NPCs) can only
see it through the per-Sim plan record.

**Fix:** with the switch on and the Sim in scope (NPC humans; household and selected Sims with `dancejigfailhh`), a
failed jig plan goes to `actor.DoRoute(route)` like every other failed walk: EA's rate-limited route-fail reaction and
`RouteFailed` (EA's own block time on the stereo for an autonomous dance), and the DoRoute rules (blockeduse, clipanim,
reachuse2) see the plan. A DoRoute that walks places the jig as a planned walk would. The three methods are swapped with
EA's step order and the one change (`DjWalk`), only when `kDanceJigFail` is on at load. Off: counted (would). Rules
`DanceJigCore`, self-check `tools/selftest/dancejigfail` (6 hand mutants, default-off check).

Pre-mortem:
- A player-ordered dance that cannot reach its spot now shows EA's route-fail reaction where it was silent (EA's reaction
  for any failed walk); the order is not redirected.
- A dance on a closed floor that a DoRoute rule could clip through: only rules already on for their own policy act; none
  lists DanceSolo today, so in practice the change is the reaction and the block time.
- EA's spot search itself (an unreachable island of the room picked while a reachable spot exists) is not changed.
- Not fixed, noted: `DanceSolo.BaseRun` calls `mReservedJig.SetHiddenFlags` before its null check (CreateObjectOutOfWorld
  returns a FailureObject, not null, on failure, so it does not throw).
- Forced repro not built: a layout must make every spot `FindGoodLocationInSameRoom` can pick unreachable (fix-repro-check
  EXEMPT names the soak counters).

## 3. papaoutside (default off; NPC paparazzi only, so no hh variant)

**EA's intent** [verified, decompiled]: `SimRoutingComponent.AboutToPlanRouteCallback` forbids every `CommonDoor` of a
residential lot (except `IAmNotAFrontDoor`, open electronic gates, public-room doors) to a Sim that does not own the lot
and is not greeted. `RolePaparazzi.FollowCelebrity.RouteCloseToSim` plans into the celebrity's room; when that fails, Run
wanders, idles and sleeps `kPaparazziFailedIdleTicks`, whose tuning comment reads "Used when paparazzi are waiting outside
the house for the sim". A paparazzo EA means to let in is greeted (`CallOverPaparazzi`: `GreetSimOnLot` +
`VisitSituation.SetVisitToGreeted`). `Sim.RoomChanged` greets any Sim that stands indoors on a residential lot it does not
own (EA's general rule, kept for everyone else).

**Gaps** (player-logs-1211b): an arch is no portal, so the ban never covers it; and once inside by any path (an arch, an
async plan before the pre-call, which `preplancbgreet` closes) RoomChanged greets the paparazzo household-wide for as long
as it stays on the lot, and the ban no longer applies.

**Fix** (switch on, a paparazzo NPC, not a visit guest):
- `RouteCloseToSim` (rides paparazziradius's `PrHook`): with the celebrity indoors (not in a public room, not in a rabbit
  hole) on a residential lot the paparazzo neither owns nor is greeted on, no plan into the house: EA's failed-walk branch
  (waiting outside). If the paparazzo already stands indoors there, it first walks out with EA's
  `Lot.RouteToFrontDoorOrMailbox(wantToBeOutside: true)` at GoToLot's visitor distances. Never a teleport.
- `Sim.GreetSimOnLot` (swapped only with `kPapaOutside` on at load): the call from `RoomChanged` (aptleave's per-Sim
  room-change context `sAlRooms`, the Sim in the room it names, the lot it stands on) for such a paparazzo is withheld.
  Every other greet is EA's.
Rules `PapaOutsideCore`, self-check `tools/selftest/papaoutside` (9 hand mutants, default-off check).

Pre-mortem:
- EA's failed-walk branch wanders with `limitOutdoors: false`, so a paparazzo can wander in through an arch again; it is
  not greeted, and its next follow walks it out. The loop is paced by EA's own sleep (250-750 ticks) per follow.
- A paparazzo that is a household's friend and walks in uninvited through an arch is now kept out; invited ones (a visit)
  and called-over ones (greeted) are not touched.
- The greet hook reads aptleave's room-change context; if `Sim.RoomChanged`'s hook did not go in, no greet is withheld
  (safe side: EA's).
- Other roles: no other EA role says it waits outside, so the scope is paparazzi only.
- Forced repro not feasible in one short load (role spawn, celebrity, arch house); fix-repro-check EXEMPT.

## 4. boatroutenull: GetOutIntoWater with an empty routing-slot list (inside `boatroutenull`, no new switch)

Branch `fix/boatgetout-1212` (off `test/combo-1211k`). Counters 9662-9664 (reservation `fixes-9662`). Built from code,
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

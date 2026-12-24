# 11100. A family and its boat (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FamilyBoats.cs`, checks in `FamilyBoatsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `gohomeboat` | on | 98000 / 98001 / 98002 | "Go Home" after a boat trip takes the passengers along although a car stands at home |
| `boathomereturn` | on | 98003 / 98004 / 98005 | the boat of a Sim who came home another way comes home too |
| `boathomepark` | on | 98006 / 98007 / 98008 | a boat in the pocket is moored at home when a post is free |
| `boatreboard` | on | 98009 / 98010 / 98011 | a driver who swims beside his occupied boat climbs back in before a trip by boat |
| `diveboatwait` | on | 98012 / 98013 / 98014 | the boat, its passengers and the claim wait while the driver dives or windsurfs |
| `boatkidshome` | on | 98015 / 98016 / 98017 | who waits in a boat whose driver does not come back gets home |
| `shorehouseboat` | on | 98018 / 98019 / 98020 | "Return to Shore" goes to the houseboat the boat came from |
| `npcboatowner` | on | 98021 / 98022 / 98023 | the new boat of an NPC belongs to his home from the first trip on |

98024: `boathomepark` found no mooring post after EA's `Park`, the boat is back in the pocket (no error). 98025-98029 are spare.
Each kind of error is written to ts3native.log once, with its text.

## gohomeboat

- Cause: Sim.MakeSimGoHome asks for a car first and for the boat only when there is none; the car knows nobody of this trip.
- When: The family goes to the beach in its boat, a car stands on the drive. The driver presses Home: he goes alone, everybody else stays at the beach. Without a car it works.
- Fix: when EA's order has no followers and the boat the Sim came with has passengers of its last trip on this lot, they become the followers, as they do without a car. Sims who sit in the boat already are left out. Nothing else changes.

## boathomereturn

- Cause: EA parks the reserved car at home when its driver arrives (Sim.InternalOnSetLotCurrent), but not the reserved boat.
- When: He goes out by boat and comes home by car, taxi or carpool: the boat stays at the port, holds the mooring post, and at home the family gets the water taxi.
- Fix: when a Sim enters his home lot from another lot, his reserved boat takes EA's `Park(home, sim)`, the line EA has for the car, and the reservation ends. Not when somebody sits in it, when a swimmer counts on it, or when another teen or adult of the family is still on the lot where it lies (they need it for their way home).

## boathomepark

- Cause: EA parks a vehicle at home only when it is not in the inventory, and a trip that ends at a lot without a post puts the boat there.
- When: After a trip to the beach the boat is in the pocket of the driver. He comes home by taxi: nobody else of the family can use the boat although the post at home is free.
- Fix: on the same event every boat in the pocket that belongs to this home takes EA's `Park(home, sim)` when a post is free. A boat that was in the pocket when he left home stays there (the player put it there), and so do windsurfing boards and the made-up boats of NPCs.
- How: the mooring runs in a task of its own, not inside the lot-change event: `MooringPost.ParkVehicle` pushes Sims off the footprint and waits for them. The task asks everything again. One try: when the boat has no post afterwards, or EA's code throws, it goes back into the pocket, a post reserved by the try is freed, and the boat is left alone until the Sim's next trip.
- Soak of 2026-12-22 (first version, mooring inside the event): 1 fixed, 31 counted as errors. That counter mixed "no post after Park" with exceptions; which of them it was is not known. They are counted apart now.
- Free play of 2026-12-23 (Bridgeport, 152 Sim hours): 588 errors, 0 fixed, all the same InvalidCastException at the first line of `FmbMoorLater`. EA's `Inventory.FindAll<IOwnableVehicle, BoatOwnable>` gave a vehicle that is no boat, although its code asks `obj is U`; why the game's Mono does that is not known. So a Sim with another vehicle in the pocket threw at each homecoming, before any boat was looked at. The same line ran when he left home, outside a `try`: the exception would then end EA's lot change early (from the code, not seen in the log). Now all vehicles in the pocket are taken with the one-class `FindAll` and asked with `as BoatOwnable`, and the leaving part has its own `try`.

## boatreboard

- Cause: Sim.GetOwnedAndUsableBoat drops the reserved boat when somebody sits in it, even when it is only asked, and looks for another boat or a water taxi.
- When: Dad jumps in for a swim, the children wait in the boat. Home: Dad leaves in a taxi, the children sit in a boat without a driver, and nobody under teen can take the helm. EA has the way back into the boat (shipped kDistanceAttemptToSwimBackToReservedBoat 50), but only Boat Here uses it.
- Fix: two parts. A mere question no longer costs the claim: within EA's distance the own boat is the answer, else EA's answer stands and the claim is given back. And before a route that needs a boat begins, EA's own way back into the boat runs (`Boat.RouteToAndGetIn`, what Boat Here does), then the same route goes on from the boat with the options EA sets after a boarding on the way. Swim Here, dives and windsurfing are left alone. Without a way to the boat, or after a cancel, EA's code runs.

## diveboatwait

- Cause: SwimmingInPool.OnExitPosture clears the boat of a driver who goes ashore, and it also runs when a dive or windsurfing ends the swim posture.
- When: The family watches from the boat, Dad dives: every passenger is sent into the open sea by an order nobody can cancel, and the boat goes home or into his pocket.
- Fix: for a dive or windsurfing the reservation is hidden for the one call of `OnExitPosture` and given back after it. Boat, passengers and claim stay; when the diver comes up he swims beside his boat again. Only while `boatkidshome` is on, so nobody can be left behind.

## boatkidshome

- Cause: nothing in EA's code that was read brings passengers home when their driver travelled, was reset or stays away; nobody under teen can take the helm.
- With simler90's core the boat of a Sim who is removed from the game is moored or sold by that mod (`BoatSimDisposeFix`; who calls it was not read). It does not ask whether somebody sits in the boat.
- When: With diveboatwait the passengers keep their seats. If the diver is gone, or stays away longer than EA's longest dive (shipped kDiveTimePerLevel, 420 minutes at level 10), children would sit at sea for good.
- Fix: a boat that waits for its driver is looked at every ten sim-minutes (also after a load). The wait is over when the driver is not in the water any more in two looks, or when children have waited longer than the longest dive. Then EA's own means: a teen or adult of the home takes the helm (`BecomeDriver`), children get EA's Go Home (they leave the boat into the water and EA calls the water taxi), an empty boat is parked at home. A Sim with an order of the player is left alone until it is done. A driver who swims near his boat starts the time anew. After the children were sent home the boat is watched until it is home too, also when EA has forgotten its driver (it does when he goes ashore while somebody still sits in it); while a passenger swims in the sea it waits. "Fixed" for the empty boat means it lies at a post or in a pocket (corrected 2026-12-23, read in the code, not tried in the game; repro `boatkidshome-empty-force`).

## shorehouseboat

- Cause: Boat.ReturnToShore takes the nearest land to the lot the boat came from, also when that lot is a houseboat.
- When: A Sim who lives on a houseboat at sea sails out and orders Return to Shore: he lands on some beach and needs a second order to get home.
- Fix: when the lot the boat came from (or the home, as EA falls back to) is a houseboat, EA's own way from a boat onto a houseboat runs: `RouteBoatNearHouseboat`, then everybody gets out onto it and the boat is parked there. No way: EA's Return to Shore runs.

## npcboatowner

- Cause: Sim.GetNpcBoat sets the home of the new boat but not its owner lot; Board Boat asks for the owner lot.
- When: An NPC jumps off his new boat for a swim: he cannot climb back in, and drownboardboat (docs of #1363) cannot use the boat either. The first stay in a pocket sets the owner.
- Fix: an owner lot is set when the new boat has none, the same value EA sets when the boat first lies in a pocket.

## Overlap

- simler90's core mod sets the owner lot in `Sim.GetNpcBoat` already (docs/data/mod-method-diff.csv): beside it `npcboatowner` has nothing to do, it acts only when the owner lot is empty (EA's own code). The table lists none of the other methods swapped here; it changes `BoatOwnable.TryMoorBoat` and `BoatMultipleOccupancy.OnRouteFinished`, which are only called.
- `boatdriverhandoff` (#1349) swaps `SwimmingInPool.OnExitPosture` too: a driver who goes ashore hands the helm over, a driver who dives keeps his boat. Either order of the two hooks gives the same result (its branch was corrected for this on 2026-12-22).
- `limogohome` (#922), and `witchspells`, `resortopen1222`, `aclothome` (open) swap `Sim.MakeSimGoHome`: they change who goes or how, this one only fills in missing followers after EA's order stands. Hooks chain.
- `carhomepark` (#1355) leaves boats out on purpose; `boathomepark` is its boat half with the same rule. `vehresetpocket` (#1421) heals boats whose "in use" mark stayed on; it now leaves a boat with a swimmer alone.
- `drownboardboat` (#1363) sends a drowning Sim to his boat; with `npcboatowner` that also works for an NPC on the first trip, and with `diveboatwait` the boat is still there after a dive.
- `blockeduse` swaps `SimRoutingComponent.DoRoute` too; hooks chain. `carseats1222` (#1762) chooses cars for groups, not boats.
- `broompickusable` (#1291) and `vehrespectowner` (#1422) swap the same vehicle pick: a model of both hooks over all lists of up to five vehicles gives one answer in either order since the correction of #1422 on 2026-12-22 (before, a free broom nobody can ride could hide the free car).

## Looked at and left alone

- The reverse of `gohomeboat` (came by car, own boat at home) is right: EA asks for the car first. Trips by taxi have no list of passengers in EA's code.
- `SetReservedBoat` has no "pocket the old one" step as `SetReservedVehicle` has; `boathomereturn` covers what that leaves behind.
- A passenger (not the driver) who dives: he leaves the boat's list of swimmers, as in EA's code, and is not called back when it starts.
- The windsurfing board itself never becomes the reserved boat, so the family boat stays reserved through it.

## Repros

`<switch>-force` for every switch but `shorehouseboat` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `boatkidshome-empty-force` has only the on part. `boathomepark-force` has a third part: switch on, a home without a free post,
expected `verdict: KEPT` (the boat stays in the pocket, no counter moves). A car lies beside the boat in every part, the read line says what
EA's two-class `FindAll` gives for that pocket, and in the on arm he leaves home again with the car in the pocket (`leave`, `left`:
`verdict: KEPT` when EA's lot change ran to its last line).
- `gohomeboat`, `boathomereturn`, `boathomepark` and `npcboatowner` are SIMULATED since 2026-12-24, nobody walks or is teleported.
  Homecoming: the Sim counts as on a community lot (`mLotCurrent`), then EA's own `Sim.InternalOnSetLotCurrent` runs for his home.
  Go Home: driver and passenger count as on a community lot for one command, EA's car search must find a car, then EA's
  `Sim.MakeSimGoHome` runs. New NPC boat: a boat as EA's `GetNpcBoat` leaves it (home set, no owner) goes through the fix's own step,
  because the test game holds simler90's core mod; the line also says what the installed `GetNpcBoat` gives.
- Run of 2026-12-24 (first form, switch off, Isla Paradiso): both homecoming cases counted would 1 and the boat was neither moored nor
  brought home, but the Sim had left home again before the reading, so no verdict. `npcboatowner`: the owner was set already.
  `gohomeboat`: the passenger was taken along; why EA took the boat and not the car then is not known.
- `boatreboard`, `diveboatwait` and `boatkidshome` are SIMULATED in one command too since 2026-12-24: nobody walks, swims or sits in a boat, the
  passenger is only listed in it, and everything is put back. These forms have not run in game.
  - `boatreboard`: the driver counts as swimming beside his boat, then EA's `Sim.GetOwnedAndUsableBoat` is asked. FIXED = the answer is his
    own boat and the claim stays; 98010 counts real boardings only and stays 0. The way back into the boat before a trip is read in the
    code, not forced.
  - `diveboatwait`: a dive counts as the driver's action, then EA's `SwimmingInPool.OnExitPosture` runs with EA's wait for the passengers
    set to 0. Judged: does the boat still wait for its driver. EA's order that sends the passengers into the sea is read in the code, not
    shown: its test wants a passenger who really sits there. The on part needs `boatkidshome` on (default).
  - `boatkidshome`: a child counts as alone in a boat away from home, the driver on land, and the fix's own look (`FmbLook`) runs twice.
    `boatkidshome-empty-force`: EA has forgotten the driver; three more looks, then the empty boat must lie at a post or in a pocket.
    An earlier run (r24-ip01b) showed the off part BROKEN; no run has shown the on part FIXED yet.
- `shorehouseboat` has no repro: read in EA's code. The off part was seen in game on 2026-12-24 (the Sim did not end on the houseboat). The
  fixed way is not forced, because it needs a real boat trip and people getting out.

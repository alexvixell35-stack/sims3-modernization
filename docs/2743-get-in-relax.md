# 2743. getinrelax: a Sim that cannot reach the car door ring boards from where EA already allows it

2026-12-22. Logic improvement from a code read, built, offline checks pass, NOT RUN in game. Switches `getinrelax`
(NPCs) and `getinrelaxhh` (household), both default ON (user decision 2026-12-22 for car and taxi logic, smooth
clipping allowed). Counters 29930-29938. Forced repro `getinrelax-force`, queue
`tools/harness/queues/force-getinrelax-1222.json`.

## 1. EA today [verified, decompiled]

`Vehicle.RouteToAndGetIn(sim, driver)` calls `PrePutIn(sim)`:

- Sim outdoors and within `kPrePutInDistance` (10 m; boats 15 m) of the car: no route. RouteToAndGetIn fades the Sim
  out, seats it (`PutIn`) and fades it in.
- Any other Sim: `CreateGetInRoute` builds ONE route to a ring of 2 m to `kVehicleGetInRadius` (3.5 m) around the car
  centre, and `DoRoute` walks it. A plan that fails or a walk that ends short makes PrePutIn false; RouteToAndGetIn
  returns false. Nothing tries again.

A car against a fence, a hydrant, another parked car or the edge of a narrow road leaves no free point in that thin
ring. Callers that then give up: the group ride (`GoHereWithSituation` drops the follower), carpool / school bus /
pickup situations (the rider misses the ride), `GetInCarPassenger`, `CarNpcManager.DriveAwayInNpcCar` (the service
driver stays), police and arrest cars.

## 2. The rule

`GetInRelax.cs`, hook on `Vehicle.PrePutIn`. Only after EA's own PrePutIn answered no:

1. Skip boats (own path), a Sim without posture, and a Sim that has one of the route's interrupt exit reasons
   (a cancelled order stays cancelled).
2. Build one more route exactly as `CreateGetInRoute` does, with the ring's outer radius set to
   `Vehicle.kPrePutInDistance`, read at use.
3. Walk it only when it plans and its end point is outdoors.
4. If the Sim then stands outdoors within that distance, PrePutIn answers yes. EA's RouteToAndGetIn boards by its
   usual fade.

Why this stays inside EA's rules:

- No new distance: 10 m outdoors is the state from which EA boards a Sim with no route at all.
- No teleport: the Sim walks a real route. A locked door stays locked, an unreachable car stays unreachable.
- The fade into the car is EA's own boarding, used for every boarding today.
- No tuning value changes.
- A direct player order is helped, never redirected: the same car, the same seat rules.

Where results differ from EA: a get-in that EA fails now succeeds when the wider ring is reachable. A get-in EA
completes is untouched (the hook does nothing after a yes).

Scope: `getinrelaxhh` for household Sims (`IsPlayerSim`), `getinrelax` for everyone else.

## 3. Counters

| Slot | Meaning |
|---|---|
| 29930 | boarded after the wider route, NPC (fixed) |
| 29931 | boarded after the wider route, household (fixed) |
| 29932 | would, NPC: switch off, the wider route planned to an outdoor spot (not walked) |
| 29933 | would, household |
| 29934 | errors |
| 29935 | EA ring failures the rule looked at |
| 29936 | wider route did not plan |
| 29937 | wider spot indoors, not walked |
| 29938 | wider walk ended short or indoors |

29939 spare. The slots were written by hand under the registry lock: the contributor counter range is full.
In normal play 29935 shows how often EA's ring fails at all, and 29936-29938 how often the wider ring cannot help.

## 4. Proof

Forced repro `getinrelax-force` (agent step `getinrelax_force`):

- setup: instead of placing blockers, the step searches a car centre near the active Sim whose 2 / 2.75 / 3.5 m rings
  are not Sim-routable in the world's own routing data (shore, cliff, world edge). It puts a driverless NPC taxi there
  and the Sim 14-20 m away, and keeps the spot only when EA's own `car.CreateGetInRoute(sim)` does not plan while the
  10 m ring plans to an outdoor point. It refuses when the save has no such spot. The search runs as its own script
  task and the repro polls `op status` until `state` is `ready` (at most 240 s): `Route.Plan` waits for the route worker
  and yields, and the first run (2026-12-22, two loads) ran it on the agent's mailbox task, which then never answered
  (every later step "previous request still pending"). No arm ran then; the fix was not reached;
- trigger: EA's `GetInCarPassenger` as a player order;
- off: the Sim is not in the taxi, `would hh` 29933 up, verdict BROKEN;
- on: the Sim is seated, `fixed hh` 29931 up, verdict FIXED; errors 29934 = 0;
- undo: the seated Sim is reset, the taxi destroyed, the Sim put back.

Harness check: `Ts3Fixes.Fixes.GetInRelaxCheck("run" | "result")`.

Open for the first game run: whether EA plays its route-failure reaction before the wider route starts (the hook runs
after EA's failed route), and how the walk-then-fade looks on screen.

## 5. Siblings checked

- `Boat.RouteToAndGetIn` / `Boat.CreateGetInRoute`: same shape with its own ring and `kPrePutInDistanceForBoat`. Left
  to the boat work (getinboat leads); the hook returns EA's answer for boats.
- `GetInHoverTrainPassenger` uses the same `RouteToAndGetIn` and is covered.
- `GoHereWithHoldingInteraction` already uses `kPrePutInDistance` as its own "close enough" test: no change needed.

## 6. Larger worlds

No world-size assumption: one extra route plan per failed get-in.

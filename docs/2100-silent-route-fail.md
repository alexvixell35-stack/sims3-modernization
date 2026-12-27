# 2100: an order that ends without a word

Switch `silentroutefail` (`kSilentRouteFail`, default on). File `SilentRouteFail.cs`. Found while looking for siblings of docs/2096.

## What a player saw

An order leaves the queue at once. The Sim does not move, and there is no route failure (arms in the air, balloon) that tells why.

## Why

[verified, decompiled] EA shows the route failure in one place: `SimRoutingComponent.DoRoute`, when it gets a route whose plan failed. Two kinds of order never get there:

1. **The interaction looks at the plan itself.** `if (!route.Plan().Succeeded()) return false;` and its mirror image, `if (route.Plan().Succeeded()) { return Actor.DoRoute(route); } return false;`. A search over the decompiled code finds 92 such places, more than 60 of them in interactions that a player can order. Examples: `BoatHere`, `Ocean.RouteToEdge` and `PondManager.RouteToShoreline` (swim), `VisitLot`, `SneakIntoHouse`, `Sim.RouteToAndPlaceJig` (dances and other single Sim actions), `DanceFloor`, `DJTurntable.RouteInFrontOfTable`, `MagicWand` (fire and ice blast, practice), `DoggyGetInPool`, `MysteriousDeviceDoor`, `SocialInteraction.RouteSimsToSocial`.
2. **The posture cannot be reached.** `InteractionQueue.ProcessOneInteraction` tries posture steps (sit, get into bed, get into the pool). When they run out it calls `OnValidInteractionFailed`, which only takes the order out of the queue. For the Sim's own ideas that path had a fix already (`autonomyfailblock`, docs/565 §3); an order had none.

## Fix

- `NotePlanResult` (`RouteFixes.cs`) sees every route plan. When a plan fails in the task of a Sim of the played household whose running interaction is an order, that order is remembered (one weak reference per Sim). A later plan that works takes the mark back.
- `InteractionQueue` ends a failed order in one of two ways: `ShouldUpdateBlockTime` (after `Run` returned false) or `OnValidInteractionFailed` (posture). When the order carries the mark, EA's own `SimRoutingComponent.PlayRouteFailureIfAppropriate` runs there, with the order's target in the balloon.

Not shown:

- a second time: `Sim.PlayRouteFailThoughtBalloon` notes that the Sim has reacted during this order;
- when `DoRoute` has answered the failed plan (exit reason `RouteFailed`), also when EA muted it with `Route.DoRouteFail = false`;
- for a cancelled order, for the Sim's own ideas, for Sims of other households;
- when the failed plan is older than ten sim minutes: it did not end the order.

The route itself is not changed. Nothing is stored in the save. Cost: a dictionary look-up for a failed plan of the played household; nothing for a plan that works while no order is marked.

`AfbHook.FailedHook` got one line, its released body is kept as `FailedHook_v036` (docs/1021).

Counters: [63013] route failures shown for such an order, [63014] route failure balloons of the played household.

## Test

Repro `silentroutefail-force` (Bridgeport): an order whose route goes to the middle of a bed. EA's own queue, planner and route failure run.

| order | switch off | switch on |
|---|---|---|
| gives up when its plan fails | no reaction: BROKEN | 1 route failure: FIXED |
| dropped by the queue (`OnValidInteractionFailed`) | no reaction: BROKEN | 1 route failure: FIXED |
| control: leaves the failed plan to `DoRoute` | 1 | 1 (no second one) |
| control: the Sim's own idea | 0 | 0 |
| control: the plan works, the order fails for another reason | 0 | 0 |

The dropped order was dropped by its own test, in which the plan fails. A posture out of reach takes the same way out; that case was not staged.

## Not covered

`ReplanRouteInterruptAction` and `ObstacleEncounteredRouteInterruptAction` read the id of the thing in the way as `DoRouteFailureBehavior` did before docs/2096. The route failure shows there; only the picture of the thing is missing from the balloon when it is the edge of a platform.

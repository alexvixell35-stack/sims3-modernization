# 5700: the butler's or roommate's group meal calls sleeping and busy Sims to the table (mealcallgroup)

Status: built from code, default ON, **not yet run in game**. Switch `mealcallgroup`, tuning `kMealCallGroup`. Counters 47800-47805 (slots 47800-47809 assigned by hand). Sibling of `mealcallbusy` (docs/2810, same branch `fix/mealcallbusy`): the same busy rules, on the home group meal call.

## 1. EA code [verified, decompiled]

- `ServingContainerGroup.PushFollowUpEatOrPutDownAfterFinishedPreparation`: when the meal's destination is `SurfaceAndCallToMeal`, it pushes `CallToMeal.GetCallToMealInteractionForEveryone(cook, dish)` on the cook as a continuation.
- `GetCallToMealInteractionForEveryone` lists every Sim of the cook's household on the lot and every greeted guest with a household (residents count as greeted on their home lot, `Sim.IsGreetedOnLot` -> `CanSimTreatAsHome`). There is no sleep, queue or busy test.
- `CallToMeal.Run` queues `ServingContainerGroup_GrabAServing` at `UserDirected`, not autonomous, with `AddNext` on every listed Sim. `AddNext` inserts at the head (behind a locked head only), so it preempts what the Sim is doing and every order the player queued.
- No player click reaches this path when the cook is not selectable:
  - `ButlerSituation.ButlerCook.BeginCooking` cooks a group meal with `SurfaceAndCallToMeal` when more than one household member is hungry (`butlercookpath`, docs/2493, makes this the normal butler path);
  - the roommate "Make Meal" chore (`SocialCallback`, `AskRoommateTo` `MakeMeal`) cooks a group meal with `SurfaceAndCallToMeal`.

In play: the butler finishes a group dinner and the household's sleeping children and adults get out of bed for a plate; a Sim doing the homework or shower the player queued drops it for the plate; a visiting NPC leaves a talk with the player's Sim.

## 2. Fix

One swap of `CallToMeal.Run` (installed only when the switch is on at load). Only for a call whose cook is not selectable; a selectable cook's call stays EA's (the player chose to serve). Per listed Sim, before EA's body:

| Sim | Result |
|---|---|
| asleep (`IsSleeping`) | not called; it eats on its own later, the platter stays |
| NPC talking with a selectable Sim (`McbSocialWithPlayer`, mealcallbusy's rule) | not called |
| selectable Sim with a non-autonomous entry in its queue (a player order) | EA's GrabAServing queued behind (`Add`, not `AddNext`) |
| anyone else | EA's `AddNext`, unchanged |

EA's interaction, priority and list stay; nobody is added. The swap chains with `storecalltomeal`'s swap of the same `Run` (docs/2112); that one trims store calls, whose cook is selectable, so the two never act on one call.

Counters: 47800 would (runtime switch off), 47801 skipped asleep, 47802 skipped NPC talking with a selectable Sim, 47803 queued behind player orders, 47804 errors, 47805 automatic calls seen. Check: `MealCallGroupCheck run|result`.

## 3. Where results differ from EA

Only for a non-selectable cook's call: sleepers and NPCs talking with the player's Sim are not called; Sims with player orders get the plate after those orders instead of before. No EA tuning value changes.

## 4. Forced repro

`mealcallgroup-force` (agent step `mealcallgroup_force`), queue `tools/harness/queues/force-mealcallgroup-1222.json`: a group dish, a human NPC as the cook, two player Chats queued on the active Sim, EA's `CallToMeal` run once. Off: the serving lands ahead of the second Chat (would up, `verdict: BROKEN`). On: behind it (behind up, `verdict: FIXED`). The asleep and NPC-talk rules are not forced; their counters show them in play.

## 5. Siblings and overlap

- `Cake.ServeCakeSlice` queues GrabAServing with `Add` (not `AddNext`) on every child-or-older Sim in the cake's room; it does not jump ahead of player orders, but a sleeper in the room is woken when the entry reaches the head. Follow-up, not fixed here.
- `BarAdvanced` group order: a player order, left as is.
- `ResortBuffetTable.PushSimToEat`: covered by `mealcallbusy` (docs/2810).
- Wedding cake cut and store food shouts: list scope covered by `weddingcakecall` / `storefoodshout` (docs/2112); a sleeper test there is a possible follow-up.
- No NRaas, zoezoe or simler90 code; none of them patch `CallToMeal.Run` as far as checked.

Default ON (2026-12-22): it restores EA's evident intent for automatic meal calls and follows the rule that a fix never overrides player orders.

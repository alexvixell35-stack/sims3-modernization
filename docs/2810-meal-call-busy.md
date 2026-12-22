# 2810. mealcallbusy: the resort meal call skips busy NPCs

2026-12-22. Decompiled, built. No verdict from the game yet (2026-12-22: 15 s after the set-up the two Sims did not talk yet; the step now cancels the active Sim's queue too and polls until they do, at most 120 s). Switch `mealcallbusy` (tuning `kMealCallBusy`), **default ON**:
an improvement beyond EA's code that is closer to EA's intent and strands no Sim (a skipped NPC eats on its own later).
Counters 30200-30204 (`kCounterSlots` 30205; 30205-30209 spare). Code: `mods/ts3fixes/src/MealCallBusy.cs`,
check `MealCallBusyChecks.cs`, agent step `mealcallbusy_force`, repro `mealcallbusy-force`, queue
`tools/harness/queues/force-mealcallbusy-1222.json`.

## Cause [verified, decompiled]

- `ResortManager.SendNPCsToFeed` (private static) runs from three daily alarms (breakfast, lunch, dinner). For every
  resort lot with buffet tables it groups the Sims on the lot that are not selectable, not `ResortWorker` /
  `ResortMaintenance` service Sims and have a hunger motive, by household; per table it draws a household and calls
  `table.PushSimToEat(sim)` for each of its Sims.
- `ResortBuffetTable.PushSimToEat` creates `DineHere` at `UserDirected` priority and calls `InteractionQueue.AddNext`.
  `AddNext` inserts at the head (index 0 unless the head is locked or must run) and `InsertInteraction` then runs
  `RemoveLowerPriorityInteractions`, which drops the Sim's autonomous head.
- EA's only test is the hunger motive. So a guest who sleeps in a bungalow is pulled out of bed, an NPC talking with the
  player's Sim walks off mid-talk, and wedding, party or date guests at a resort leave their event for the buffet.

## Fix

`ResortBuffetTable.PushSimToEat` is swapped (only when the switch is on at load, `ApplyTuned`). When the table is
served (EA's `DineHere` test fails on an empty table anyway) and the Sim is an NPC (`IsPlayerSim` false), the push is
skipped if the Sim:

1. is asleep (`Sim.IsSleeping`);
2. talks with a selectable Sim (`Sim.Conversation` has a selectable member, or its current `SocialInteraction` has a
   selectable actor or target);
3. is in any situation other than `FakeMetaAutonomySituation` (the `ServiceSituation` meta autonomy puts every resort
   guest in; counting it would turn the feature off).

Everything else, EA's priority and EA's household pick stay. Player Sims always get EA's push. With the runtime switch
off the hook counts a busy NPC that EA pushes (would) and calls EA's body.

## Counters

| slot | meaning |
|---|---|
| 30200 | would: busy NPC pushed (runtime switch off) |
| 30201 | skipped: in a situation other than FakeMetaAutonomySituation |
| 30202 | skipped: asleep |
| 30203 | skipped: talking with a selectable Sim |
| 30204 | errors |

## Forced repro

`mealcallbusy-force` (save Baseline-IP-Spring): the step picks a resort buffet table (serves "lunch" on it for the test
when it is empty, put back in undo), a hungry human NPC, puts it next to the active Sim and queues an EA Chat to the
active Sim; after 15 s it calls EA's `PushSimToEat` once (the call `SendNPCsToFeed` makes) and looks for the queued
`DineHere`, which it takes out again at once. Off: DineHere queued, would 30200 up (verdict BROKEN). On: none queued,
30203 up (verdict FIXED). Errors 0. Needs a buffet table in the world [inferred: Isla Paradiso's resort lots have one;
the step fails with a clear message otherwise].

## Efficiency

None: no clear waste. `PushSimToEat` is two calls. `SendNPCsToFeed` builds a table list, a household dictionary and a
throwaway `new List<Sim>()` per table before `TryGetValue`, but only three times a game day over a handful of lots.

## Unbounded worlds

No fixed sizes; the hook looks only at the one Sim and table EA hands it.

## Sibling leads (not fixed)

- `WoodFireOven` (Store, around line 367) and `TeppanyakiGrill` (Store, around line 324) build
  `ServingContainerGroup.CallToMeal` for all actors after cooking; check whether they pull busy NPCs the same way.
- `ServingContainerGroup.CallToMeal` ("Everyone" / "Guests") is a player order: out of scope.

Sibling (2026-12-22): `mealcallgroup` (docs/5700) applies the same busy rules to the butler / roommate group meal Call To Meal.

# 3400. Stylist and Interior Designer jobs from household events (careerhhevent)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `careerhhevent` (tuning `kCareerHhEvent`), default ON. Counters 34000-34004 (block 34000-34009). Code: `mods/ts3fixes/src/CareerHhEvent.cs`.

## 1. Cause [verified, decompiled]

The Ambitions Stylist and Interior Designer each keep one static event listener (`Stylist.StylistEventListener`, `InteriorDesigner.InteriorDesignerEventListener`). Each `ProcessEvent` finds the client from `e as SimDescriptionEvent`, else from `(e.Actor as Sim).SimDescription`, then picks a job id by `e.Id` and queues a job for the client's home lot.

`HouseholdUpdateEvent` is built with `base(id, null, null)` and carries only a `Household`. So the client is null for it, and the job switch is skipped. Ids that EA registers, handles in the switch, and sends only as `HouseholdUpdateEvent`:

| Career | Event id | Sender | Job |
|---|---|---|---|
| Stylist | `kFamilyMovedToTown` | `CreateHousehold` (story progression) | `StylistFamilyMovedToTown` |
| Interior Designer | `kHouseholdMerged` | `GameplayMovingModel` | `NewRoommateAddition` / `NewRoommateRedesign` |
| Interior Designer | `kStoryProgressionMergedHouseholds` | `MergeHouseholds` | the same |

The designer also listens to `kHouseholdCreated`, `kHouseholdSplit` and `kFamilyMovedInToNewHouse`, but its switch has no case for them; they stay as EA has them.

Effect: these job kinds are never queued, so the event-driven job pool is smaller than EA's tuning.

Sibling in the same two handlers: `(e.Actor as Sim).SimDescription` throws for an actor that is not a Sim. The tracker's catch then removes the static listener for the rest of the session, which ends every event-driven job of that career until a load.

## 2. Fix

A swap of each `ProcessEvent`, installed only when the switch is on at load:

- For a `HouseholdUpdateEvent` with a handled id, EA's body gets a `SimDescriptionEvent` of the same id for one member. That is the first young adult or older, else the first member. EA's own tests then run unchanged: NPC household, valid description, home lot, the duplicate test, `PrunePendingJobData`, the queue cap and `SelectParentAsClient`.
- For an event whose actor is not a Sim and that is not a `SimDescriptionEvent`, the hook answers `Keep`, which is what EA's body does for an event without a client.
- Every other event runs EA's body as sent.

No EA tuning value changes. Gameplay change: Stylists can get "family moved to town" makeover jobs, and Interior Designers can get new-roommate jobs, as EA's job table intends.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34000 | would: a handled household event, runtime switch off (no client) |
| 34001 | fixed: household events given a member as client |
| 34002 | errors (EA's body then runs with the event as sent) |
| 34003 | non-Sim actor answered Keep |
| 34004 | non-Sim actor, switch off (EA throws) |

## 4. Repro

`careerhhevent-force` (queue `tools/harness/queues/force-careerhhevent-1222.json`), agent step `careerhh_force`. It hands EA's static Stylist listener one `HouseholdUpdateEvent(kFamilyMovedToTown)` for an NPC household. The event is not sent through the tracker, so there are no notifications or parties. The step then counts the `StylistFamilyMovedToTown` jobs queued for that lot and removes them again.

- Off arm: 0 jobs, `verdict: BROKEN`, would 34000 +1.
- On arm: 1 job, `verdict: FIXED`, fixed 34001 +1.

`CareerHhEventCheck run` checks the decision table offline.

## 5. Overlap

No other ts3fixes switch swaps these two methods. `designercookmetric` touches a different designer path. NRaas Careers and simler90's core were not checked.

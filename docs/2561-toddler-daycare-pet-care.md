# 2561. Toddler daycare: an adult pet counts as caring for the toddlers (toddlerpetcare, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `toddlerpetcare` (tuning `kToddlerPetCare`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/ToddlerPetCare.cs`, check `Fixes.ToddlerPetCareCheck run|result`
(`ToddlerPetCareChecks.cs`).

## The bug

- [verified, decompiled `ToddlerDaycareChildMonitor`] `UpdateChild` refreshes `mTimeLastCaredFor` while `IsCaredFor`
  is true. Once it has been false for more than `Daycare.kChildNeglectTimeMinutes` (120), EA shows
  "ChildWithdrewDueToNeglect" and calls `TriggerSuspension`.
- [verified] `IsCaredFor` walks `LotCurrent.GetObjectsInRoom<Sim>(childSim.RoomId)`. That is every `Sim` object in the
  room, pets included (pets are `Sim` objects; only `Lot.GetSims()` and `Household.Sims` keep humans apart). A Sim counts
  when it is in the owner's household, `TeenOrAbove`, and within `kChildNeglectRadiusMeters` (12 m).
- [verified, decompiled `SimDescription`] `TeenOrAbove` tests only the age bits (Teen/YoungAdult/Adult/Elder). Adult and
  elder pets carry Adult/Elder, so they pass.
- Effect: the owner's adult dog or cat in the toddlers' room is a "carer". The toddlers can be left with the pet all
  day and EA's neglect rule never fires.
- EA's other carer checks for daycare use human-only lists (`Household.Sims`).

## Fix

A swap of `ToddlerDaycareChildMonitor.IsCaredFor` (an internal class, found by name). When EA's answer is true, the
hook asks the same question with humans only: EA's loop with `IsHuman` added, EA's `Daycare.kChildNeglectRadiusMeters`
read at use. If only pets passed, it returns false. EA's false is returned as is.

- Scope: all Sims. The toddlers are NPC children; the result is EA's neglect step for the owner's daycare. It is not a
  teleport, a fake or a save change (CLAUDE.md, docs/1024).
- Gameplay change, stated plainly: with the switch on, a daycare owner must have a human (teen or older) near the
  toddlers, as EA's code intends. A pet no longer stands in.
- Cost: the hook goes in only when the switch is on at load; the second loop runs only when EA's answer is true.

## Counters

| Slot | Meaning |
|------|---------|
| 13510 | pet-only care not counted (false returned) |
| 13511 | errors (EA's answer kept) |
| 14370 | would: switch off at run time (hook in), EA counted pet-only care |

## Proof status

Built 2026-12-21 from code, not yet run in game. Forced repro `toddlerpetcare-force`, queue
`tools/harness/queues/force-toddlerpetcare-1221.json`. A grown dog is adopted next to the selected Sim, then the agent step
`toddlerpetcare_force` asks EA's `IsCaredFor` with only that dog near. Off: true, would 14370 counts. On: false, fixed
13510 counts. Errors 13511 stay 0.


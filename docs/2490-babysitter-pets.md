# 2490. Pets are neither parents nor children for the babysitter (babysitpets, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `babysitpets` (tuning `kBabysitPets`), ON by default: it restores EA's intended behavior. Source
`mods/ts3fixes/src/BabysitPets.cs` (rules in `BabysitPetsCore.cs`, self-check `tools/selftest/babysitpets`), agent check
`Fixes.BabysitPetsCheck`. Counters 13120-13124.

## 1. Cause

[verified, decompiled `Sims3.Gameplay.Services`, `Sims3.Gameplay.Core.Lot`] The babysitter's checks walk the household's
Sims and test only their age. Pets are household members. An adult or elder dog, cat or horse is `TeenOrAbove`, and a
puppy, kitten or foal (pet age Child) is `ChildOrBelow`.

| EA method | What it asks | With a pet |
|---|---|---|
| `BabysitterSituationBase.ParentsAreHome` | a teen or older member on the sitter's lot | an adult pet on the lot is a parent at home: the sitter never reaches `ParentsHaveLeft` while the parents are out, and leaves at `TimeToLeave` (23:00 or 3 h) with the toddler alone |
| `Babysitter.ChildrenExist` | any child or younger member | a puppy or kitten is a child: the phone offers a sitter to a pets-only household, and her `ServiceTerminated` never ends the job there |
| `Lot.CheckIfLotNeedsBabysitter` | at home: a child and nobody older | a toddler home with only an adult pet gets no sitter; a puppy alone gets one (household switch, placement) |
| `Babysitter.CanAttendToSim` | at home and child or younger (or in a daycare) | `Babysitting.CheckForChild` attends a hungry or lonely puppy before the real children: human food, a human Chat pushed at the pet, every 10 minutes; `ValidHungryHouseholdMembers` counts it |

EA's intent: its own `GrimReaperSituation.GetHouseholdInfo` sorts a household with `IsPet` first, then `ChildOrBelow`, then
`TeenOrAbove`.

## 2. Fix

Four method swaps, installed only when the switch is on at load:

- `ParentsAreHome`, `ChildrenExist`, `CheckIfLotNeedsBabysitter`: when the household (for the first two EA's
  `Babysitter.GetExtendedHouseholdSims`, daycare children included) has no pet, EA's own body runs. With a pet, the same
  test with pets skipped (`IsPet`). `CheckIfLotNeedsBabysitter` then makes EA's own request
  (`Babysitter.Instance.MakeServiceRequest(lot, true, invalid, immediate)`).
- `CanAttendToSim`: EA's answer, except false for a pet.

Every lot, household included: an EA bug fix, nothing teleported, faked or saved differently. No player order is blocked.
A toddler left home with only a pet now gets EA's sitter request on a household switch; that request charges EA's fee.

## 3. Counters and check

13120 `ParentsAreHome` answers changed, 13121 `ChildrenExist` changed, 13122 `CheckIfLotNeedsBabysitter` changed, 13123 pets
refused by `CanAttendToSim`, 13124 errors (EA's body ran). `Fixes.BabysitPetsCheck(what)`: hooks n/4, switch, and per world
the household lots with a pet whose parent or child answer the fix changes.

## 4. Not covered (lead)

`CaregiverRoutingMonitor.CountBabiesToddlersAndCaregivers` and `AlarmCallbackInternal` have the same shape in several places
of one long method: the caregiver count, the nearest caregiver sent back for the toddler, and the adult-at-home test before a
sitter is called. Changing only the count would make the monitor send a pet back for the toddler, so the monitor is left to
EA. A fix there needs all of those sites at once.

## 5. Proof plan (forced repro, not run)

Household with a toddler, an adult and an adult dog. Hire the sitter with the adult home (`MakeServiceRequest(lot, true,
invalid, true)`), then send the adult off the lot (the dog stays). Off: the sitter stays in `ParentsAreStillHome`. On:
`ParentsHaveLeft` within 3 sim-minutes, counter 13120 grows. Second case: a household with an adult and a puppy only:
`Babysitter.ChildrenExist(lot)` off true, on false (13121).

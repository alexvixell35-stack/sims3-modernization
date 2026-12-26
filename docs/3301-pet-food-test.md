# 3301: Gourmet pet food test builds the pet list before it checks for an empty bowl (`petfoodtest`)

Status: decompiled, built, NOT RUN in game. Branch `fix/petfoodtest`. Counters 33410-33412 (block 33410-33419).

## What EA does (verified in code)
`PetFood.FeedPetGourmetFood.Definition.Test` calls `PetBowl.FeedPet.GetCatDogToFeed(a)` first. That method runs
`Household.GetSimsOfType` and copies the cats and dogs on the actor's lot into a new list. Only when that list is not empty does
the test scan `a.LotCurrent.GetObjects<PetBowl>()` for a bowl without food. It answers true only when both hold. Both parts are
read-only. So every test on a lot whose bowls are all full, or that has no bowl, still pays for two list allocations and a
household scan.

## Fix
`petfoodtest` (tuning `kPetFoodTest`), default ON as an exact speedup. A hook on the Definition's `Test`, installed only when the
switch is on at load, runs EA's bowl scan first. When no bowl is empty it returns EA's answer, false, without building the pet list.
Otherwise, or when `LotCurrent` is null, EA's body runs unchanged. The answer is identical for every Sim, so there is no household
exemption.

Counters: 33410 answered early, 33411 would (switch off), 33412 errors.

## Efficiency
Saves the household scan and two allocations per test on lots without an empty bowl. The gain is small: lead C3 in the 12-22 life
leads. No measurement yet.

## Proof
Forced repro `petfoodtest-force` (queue `force-petfoodtest-1222.json`): `PetFoodTestCheck("force")` calls EA's hooked `Test` for up
to 40 Sims and compares each answer with EA's rule computed from its two parts. Off: would 33411 with 0 mismatches. On: answered
early 33410 with 0 mismatches.

## Overlap
No other ts3fixes switch hooks this Test; AutShadow lists only `FeedPetGourmetFood::ConfigureInteraction`. No third-party code used.

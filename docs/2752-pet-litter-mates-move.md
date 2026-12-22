# 2752. Pets that move together are marked litter mates (petlittermove, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `petlittermove` (tuning `kPetLitterMove`), default ON because it restores EA's intended behavior (a relationship label only). Source: `mods/ts3fixes/src/PetLitterMove.cs`. Counters 28760-28767.

## Cause

[verified, decompiled `Household.Add`, `PetPregnancy`, `SimDescription` family label]

- `Household.Add` time-stamps every non-human it adds (`mPetAddedToHousehold`). In its member loop, a pet added within `kMinutesToBeConsideredLitterMates` (shipped 10 Sim minutes) of another pet gets the relationship bit `AreLitterMates` with it.
- That is how the pets of one birth become siblings: `PetPregnancy` makes the newborns and adds them one after the other.
- The same `Add` runs when pets that already live together change household: a household split or merge, a move-in, the re-add after a trip (`PostTravelingFixUp`). All movers are added in the same minute, and pets adopted or moved in up to 10 minutes apart count too, so two unrelated pets, a dog and a cat too, get the bit.
- The only reader is the family label: the relationship panel shows the pair as siblings (`Sibling_Pet`). Nothing ever removes the bit.

## Fix

After EA's `Household.Add`: for a pet pair that already had a relationship before the add, without the bit, the bit EA's rule just added is taken off again (EA's own `RemoveInteractionBit`). Left to EA:

- pets with no relationship before the add: a newborn litter (the relationship is first made inside `Add`), strangers adopted together;
- pairs that were already marked.

A label only: no teleport, no fake, no gameplay block depends on the bit. The hook goes in only when the switch is on at load; `Household.Add(SimDescription)` is already swapped by `doorgen`, the two hooks chain.

Not done: a species test (a dog and a cat adopted together as strangers are still EA's litter mates). EA's world importer uses the same bit for siblings of different species, so the bit is not limited to one species by design.

## Counters

| Slot | Meaning |
|---|---|
| 28760 | would: switch off, an add marked pets that already knew each other |
| 28761 | fixed: the mark taken off |
| 28762 | errors |
| 28763-28767 | spare |

## Proof status

Not run in game yet. Forced repro `petlittermove-force` (queue `tools/harness/queues/force-petlittermove-1222.json`, needs the Pets pack) is built but not yet run.

The step makes three adult dogs with EA's `GeneticsPet.MakeRandomPet` (descriptions only), gives two of them a relationship, and adds all three to a temporary household (not in the household list) with EA's `Household.Add` in the same Sim minute. Off: the acquainted pair is marked (would 28760). On: not marked (fixed 28761). In both arms the stranger must be marked (EA's litter rule kept). The dogs are disposed without a MiniSim and the household is destroyed.

## Siblings checked

`AreLitterMates` has two writers (`Household.Add`, the world importer's `siblingof` rule) and one reader; `mPetAddedToHousehold` is used nowhere else. No other time-window relationship rule was found in `Household`.

## Overlap

None in this repo's fixes or open PRs (docs/620, #1127, #1243 do not touch `Household.Add` or pet relationships).

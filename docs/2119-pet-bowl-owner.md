# 2119: a stray or visiting pet takes the family's pet bowl (`petbowlowner`, `petbowlownerhh`)

Status: built from code, default off, not yet run in game. Read with ilspycmd and the decompiled source.

## 1. The bug [verified]

`PetBowl.EatFood.Run` calls `PetBowl.SetOwner(Actor)` on every lot that is not a dog park or cat jungle. `SetOwner` is:

- if `newOwner` is a pet, is not a wild animal (a deer or raccoon) and is not the owner already:
  - release `newOwner`'s other bowls on the lot;
  - `mOwner = newOwner`;
  - `mOwner.Household.HouseholdSimsChanged += HouseholdSimsChanged`.

So:

- **A stray takes the family's bowl.** Strays are cats and dogs in `Household.PetHousehold`. A stray that eats from the family's bowl, or a friend's dog on a visit, becomes its owner. Then:
  - The pie menu's Feed Pet reads "Feed <stray>" (`FeedOwnerDefinition.GetInteractionName` names `target.Owner`).
  - Whoever clicks "Feed <stray>", expecting the family pet, calls the stray over (`FeedPet.Run` takes the owner). The family does not
    do that by itself: in the shipped tuning "Feed..." has a pull for Bonehilda only and "Feed <owner>" none (corrected 2026-12-22).
  - The family pet loses the 1.5x score for its own bowl (`PetBowlEatScoringFunction`).
- **Handlers pile up.** The old owner's household handler is never removed. Every owner change adds one more copy of the bowl's handler to a household's `HouseholdSimsChanged`. Two family pets that take turns at one bowl add one copy per turn.
- **A pet with no household throws** at the subscribe.

EA's intent is that an owner lives on the bowl's lot:

- The bowl's own `HouseholdSimsChanged` handler releases an owner whose household no longer lives on `LotCurrent`.
- The sibling `BedSingle.ClaimOwnership` takes an owner only when `Household.LotHome == LotCurrent`.

## 2. The fix (`PetBowlOwner.cs`, rule `PboCore` in `PetBowlOwnerCore.cs`)

There is one swap, `PetBowl.SetOwner(Sim)`, installed only when `kPetBowlOwner` or `kPetBowlOwnerHh` is True at load. When EA's own test would take the new owner:

- **The pet's household does not live on the bowl's lot:** EA's call is skipped and the current owner stays.
- **A resident pet takes the bowl from another owner:** the old owner is released first through EA's `RelinquishOwnership`, which unsubscribes the old household. Then EA's call runs.
- **Any other case:** EA's call is unchanged.

Scope:

- `petbowlowner` covers NPC lots and NPC pets.
- `petbowlownerhh` also covers the active household's home lot and player pets. It changes which pet owns a household bowl, which is household data.

There is no save-path code and nothing is added to a save.

## 3. Counters

| slot | meaning |
|---|---|
| 10350 | non-resident owners refused |
| 10351 | old owners released before a resident took the bowl |
| 10352 | would (a case seen with the switch off, or household scope without `petbowlownerhh`) |
| 10353 | errors (EA's call runs) |

10354-10399 are spare. `kCounterSlots` is 10400.

## 4. Repro (not run)

1. Set up a household with a dog, a full pet bowl on the home lot, and a stray dog spawned on that lot.
2. Push `PetBowl.EatFood` on the bowl for the stray.

Off arm: `bowl.Owner` is the stray, and the bowl's Feed menu names it. On arm with `petbowlowner` and `petbowlownerhh`: the owner is unchanged and 10350 goes up by 1.

Second arm: two family dogs eat from the bowl in turn. Off arm: the household's `HouseholdSimsChanged` invocation list grows by one per turn. On arm: it stays at one, and 10351 counts the turns.

Forced repro `petbowlowner-force`, queue `tools/harness/queues/force-pr1203-1221.json`: the agent step `petbowlowner_force`
uses a bowl on a residential lot that is not the active home (created when none) and an NPC cat or dog of another household,
and calls EA's `PetBowl.SetOwner` once per arm, switch off then on. `PetBowlOwnerCheck result` logs one line (would 10352,
fixed 10350, released 10351, errors 10353) to ts3native.log. Built from code, not yet run in game.

## 5. Checks

- `node tools/selftest/petbowlowner/run.ts`: the rule, the wiring by source text, and 5 hand mutants.
- Overlap: NRaas ErrorTrap `DerefPetBowl` only clears an `mOwner` that points to a deleted Sim. No other mod changes `SetOwner`.
- `PlanterBowl.SetOwner` has the same shape, but nothing calls it.

# 12262: a roasted fish is gone once it is eaten, and a tub away from home offers the pets that are there

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/FirePitFish.cs`, checks `FirePitFishChecks.cs`,
repros `ForceFirePitFishHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `firepitfish` | on | 115523 / 115524 / 115525 | a roasted fish that has been eaten at the fire pit is deleted |
| `petbathhere` | on | 115526 / 115527 / 115528 | a bathtub away from home offers the pets that are there, not those at home |

115529 counts fish on a skewer that `firepitfish` left alone. 115530-115537 are spare.

## firepitfish

- Cause: `FirePit.Skewer.AddItem` hangs other foods on the skewer themselves. For a fish it makes a filet and keeps the fish only in the
  field `Filet.Fish`. `Roast.Cleanup` destroys the skewer and with it what hangs on it: the other foods and the filet. Nothing destroys the
  fish. Marshmallows are also destroyed by hand.
- When: every fish roasted, up to three per order. Only on the player's order.
- Can the player see it? By the code, no. An inventory puts its objects at `Vector3.OutOfWorld` (-20000 on each axis). `Roast` takes the
  fish out and marks it as in the world, but gives it no new place, so it stays there. It cannot be seen or clicked; it is one more object
  in the town and in the save.
- Fix: `Roast.Cleanup` notes the fish on the skewer, EA's clean-up runs, then the used-up fish are destroyed.

A fish counts as used up when the skewer was roasted or burnt, and the fish is not in an inventory, is not held, and is at
`OutOfWorld`. The ends:

| End | EA | With the fix |
|---|---|---|
| eaten | fish stays outside the map | deleted |
| cancelled while eating | the same; other foods are destroyed | deleted, like the other foods |
| cancelled before it is roasted | EA puts it back into the inventory | the same, not touched |
| the Sim leaves, dies or is reset after the roasting | fish stays outside the map | deleted: every end goes through `Cleanup` |
| reset before the roasting is through | fish stays outside the map, the other foods are lost | not touched: it was not eaten |
| the fish was put down by the player before the Sim began | the Sim eats a filet, the fish stays where it lies | not touched: it has a place in the world |

**Fish already in old saves are not cleaned up.** They carry no mark that tells them safely from a fish that is meant to exist, and
nothing is deleted from a save without one. The fix works for fish eaten from now on. It removes nothing but the eaten fish and writes
nothing.

## petbathhere

- Cause: `Bathtub.BathePet.GetPossibleTargets` gets only the Sim and goes through the animals on his home lot. The tub's lot is never asked.
- When: a tub on any lot but the Sim's home. The dog he brought along is missing; the cat at home is offered.
- What the order does today with a pet at home, as read in the code: it is accepted. `BatheSmallPetInTub` lets every pet through, and
  the pet has to be picked up first (`PickUpPet`), which is an ordinary two-Sim action: the Sim has to go to the pet and then back to the tub.
  A large dog is called with a social in the same way. No step compares the lots. How it ends in the game was not run.
- Fix: for a tub on another lot the list holds the cats and dogs on that lot, adult or older, which belong to the Sim's household or have
  been let in there. The second half is EA's test in the pet's own menu entry.
- Large dogs: EA's order for them (`Sim.PushBathOnLargeDog`) also wants a tub at the Sim's home and a dog that is welcome there. Without them
  the order would come to nothing, so such a dog is not offered. That rule of EA's is not changed.
- At home, and for a Sim without a home, the list is EA's.
- The list function does not know the tub, so its three callers (test, picker, menu entry) leave the tub's lot for it during their call.

## Overlap

`firepitchair` (docs/546) deals with the fire pit's test chairs, another leak. `docs/data/mod-method-diff.csv` has no row for the fire pit
or the bathtub.

## Test

Repros `firepitfish-force` and `petbathhere-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `firepitfish-force` runs EA's skewer and clean-up for an NPC, with fish taken from his inventory the way `Roast` does it. Nobody sits down
  and eats. Controls: an unroasted fish is back in the inventory, a fish on the ground stays. Still to do by hand: a real meal.
  The result is read one step after the clean-up, because the game takes destroyed objects away only at the end of the tick.
- `petbathhere-force` places a tub near an NPC who is away from a home without pets, makes a cat there and a small dog beside him, and asks for
  EA's menu entry. Nobody is bathed. The pets and the tub are removed afterwards.

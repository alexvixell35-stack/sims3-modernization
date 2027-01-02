# 12802. Cats and dogs: needs looked after when they are free, used furniture, digging from a porch (2027-01-02)

Status: built, not yet run in game. Mutation run: skipped. Builds on docs/12798 (`ScratchAgain.cs`), which goes first.

| Switch | Default | Counters (would / done) |
|---|---|---|
| `needafterwake` | ON | 126250 / 126251 |
| `scratchwanted` | ON | 126252 / 126253 |
| `digfromground` | ON | 126254 / 126255 |

126256 errors of all three; 126257 searches of `needafterwake` that found nothing; 126258 spots found from a second place; 126259 cures that ended with the need still at -60 or lower. Code: `NeedAfterWake.cs`, checks: `NeedAfterWakeChecks.cs`.

## 1. needafterwake

- [decompiled] `BuffManager` looks for a cure only when a moodlet is added. It does not look when the current order satisfies hunger, energy or bladder, and it makes no note of that. The moodlets of CatScratch and DogDestruction come at -61 and -99. An animal that passes both asleep gets no search at all.
- Now: `InteractionQueue.DeQueue` of an adult cat or dog. When such an order has ended, or an order for the need itself, and the need is still at -60 or lower, the game's own search runs once more and its order goes into the queue the game's way.
- Limits: at home; the moodlet is there; free will allows it; no order of the player, no half of a social led by another and no order that must follow in the queue; no order of feeding, rest or relief next; no order for the need in the queue; not carried; no fire on the lot; not within 60 sim-minutes of the last search (the game's own counts); after three searches without a rise of the need nothing more until it is above -60. When one of these stands in the way, it is asked again when the next order has ended.
- The player's cancel wins: when the player clicks away an order, nothing is looked for in that moment. After an order for the need, a rest or a meal that the player stopped, nothing is looked for during an hour.
- Nobody is woken and no animal is polled. The walk is the game's, so locked doors count.
- The first 60 cures per world that end with the need still low write a line `needafterwake: ... ended ..., need still ..., reason ...`. Not counted: orders the player stopped, and `DogDigAutonomy`, which only puts the real dig behind itself.

## 2. scratchwanted

- The worn-out post (`mDurability` 0) cannot be used and only the player replaces it. What is left is furniture, which the tables offer weakly.
- First plan: the scale a cat with `NonDestructivePet` has since docs/12798 (20 at -60 to 100 at -100). The values of run multi-29m show that this changes nothing: a cat without the trait already has 72.8 at -80, the scale gives 59.6.
- Built instead: 50 points more, up to 100. 50 is the strength the game's motive table gives `TraitDestructivePet`, and the amount measured the other way round for `NonDestructivePet`. Whether the game's table of `ScratchObject` itself names `TraitDestructivePet` was not read; the check prints the offer to a cat with that trait.
- Only for scratched things, at home, at -60 or lower, without a usable post or condo. Not for cats with `NonDestructivePet` (docs/12798) or `DestructivePet`. Whole things keep the game's score. Needs `scratchagain`.

## 3. digfromground

- [decompiled] `DogDig.Run` takes the dog's own place as the start of the search when she is outside. The native search (docs/931) stays on the level of its start. A porch is outside but not on level 0, so it finds nothing; `dogdigsearch` and `dognospot` then keep the dog from digging there for two hours.
- Now: for a dog's own idea that starts above level 0, the start is a random point of the yard, as the game does for a dog indoors. It is changed before `fglnmemo` is asked. A miss, a spot where the game would not let her dig, or one without a way (a locked gate) gives one second point. Without a point in the yard the game's search runs as before.
- A low platform on level 0: the game's own search runs first, because it should reach the grass beside it (follows from docs/931, not measured). The yard is asked only after a miss.
- `ScaSpot` (the search for a cure) goes the same way, with the same second point. The player's click on the ground is left alone.
- `dognospot` (DogNoSpot.cs, another branch) is not needed here and works with it: its search is called with the new start. When the first point misses and the second finds a spot, `dognospot` may already have made its note; this dig goes on all the same.

## Not covered

- Strays and animals on other lots; puppies and kittens.
- A new post: that costs the family money.
- A lot without grass, dirt or sand.
- How much of the long hours at -100 each part takes away is not measured. In the log the failed digs carry neither name nor place; only one of four fits a dog known to be on the porch.

## Checks

`needafterwake-force` (a cat relieves itself while the need falls to -100; then the limits; the verdict asks only that the order is there and counted, the need afterwards is told), `scratchwanted-force` (the offers), `digfromground-force` (a real order from a raised place; needs a home with a porch or balcony above level 0 that has a way down, else SETUP). Each has an off arm (BROKEN) and an on arm (FIXED). The check of `needafterwake` uses a cat; a dog goes the same way in the code.

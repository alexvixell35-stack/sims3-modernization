# 12802. Cats and dogs: needs looked after when they are free, used furniture, digging from a porch (2027-01-02)

Status: run in the game on 2 January 2027 (multi-30a): `needafterwakelow-horse-force` passed; the checks of the other parts below were repaired after it and have not run again. Mutation run: skipped. Builds on docs/12798 (`ScratchAgain.cs`), which goes first.

| Switch | Default | Counters (would / done) |
|---|---|---|
| `needafterwake` | ON | 126250 / 126251 |
| `scratchwanted` | ON | 126252 / 126253 |
| `digfromground` | ON | 126254 / 126255 |
| `needafterwakelow` | ON | 126300 / 126301 |

126302 searches of `needafterwakelow` that gave no order; 126303 its errors. 126256 errors of the first three; 126257 searches of `needafterwake` that found nothing; 126258 spots found from a second place; 126259 cures that ended with the need still at -60 or lower. Code: `NeedAfterWake.cs`, checks: `NeedAfterWakeChecks.cs`.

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

## 4. needafterwakelow (people and animals of the played family, free will on Low)

Code: `NeedAfterWakeLow.cs`, checks: `NeedAfterWakeLowChecks.cs`. It uses the `DeQueue` hook of `needafterwake` and the hook on the search for a cure (`ScaCureHook`, docs/12798).

- [decompiled] `BuffManager` asks for a cure once, when a moodlet with `AttemptAutoSolve` comes. During an order that feeds, rests or relieves it does not ask. At work it asks, is refused, and the empty note in `mAutosolvableBuffs` blocks the next question until the moodlet goes. The same note stays after a search that found nothing (an empty trough) or an order that was broken off.
- At full free will (level Three) the ordinary search makes up for it. On Low (level Two, set separately for people and pets) there is no ordinary search. Dehydrated (-99) is the only moodlet of a horse's thirst that asks, so a horse that gets it asleep stands by the full trough until the player orders a drink. Very Hungry (-61) is followed by Starving (-81) about 25 sim-hours later. A mermaid's Flakey (-61) is followed by the collapse at -100 about 12 hours later.
- Now: when an order of a played Sim (child or older) or adult pet has ended, such a moodlet is there and no order for it is in the queue, the game's own search runs again and its order goes into the queue the game's way, with a new note. Needs: Hunger, Bladder, VampireThirst, HorseThirst, MermaidDermalHydration, Maintenence. Extreme moodlets first. When the search for one need finds nothing, the next open need is tried in the same moment; at most one order is given.
- Limits: level Two only; at home; free will allows it (not at work); no order of the player, no half of a social, no order that must follow and no food, rest or relief in the queue; not carried, riding or ridden; not dying or collapsed; no fire on the lot. An hour after the game's own question, after each search and after an order for the same need; after three searches without a rise of the need six hours.
- The player's cancel wins: nothing in that moment, and after a rest, a meal or an order for the need that the player stopped, nothing for an hour.
- On Low the queue can stay empty for long, so no order ends. The alarm is therefore also set when the game itself asks (`NalAsked`, every search passes `CreateInteractionForAutoSolveBuff`, also a refused one). While a need waits, one alarm per Sim asks again after an hour; it ends when the moodlet is gone.
- The alarm is not saved. One sim-minute after loading `NalSweep` goes once through the played family and sets it for everybody on Low who has such a moodlet; no search in that moment.
- At full free will: one comparison per ended order and per search for a cure, and one short look after loading that ends at the setting; no list, no row, no alarm per Sim. Collapse, the three hours on the ground and the death of a mermaid are not touched.

## Not covered

- `needafterwakelow`: when the player changes the setting to Low, or changes the played family, while an idle Sim or animal already has the moodlet, nothing is set until its next order ends or the game is loaded again.
- Strays and animals on other lots; puppies and kittens.
- A new post: that costs the family money.
- A lot without grass, dirt or sand.
- How much of the long hours at -100 each part takes away is not measured. In the log the failed digs carry neither name nor place; only one of four fits a dog known to be on the porch.

## Checks

`needafterwake-force` (a cat relieves itself while the need falls to -100; then the limits; the verdict asks only that the order is there and counted, the need afterwards is told), `scratchwanted-force` (the offers), `digfromground-force` (a real order from a raised floor, at home or, if the home has none, at the home of another family, which the dog joins; none in town is SETUP). Each has an off arm (BROKEN) and an on arm (FIXED). The check of `needafterwake` uses a cat; a dog goes the same way in the code.

`needafterwakelow-horse-force` (nap with the thirst at -99.5, the horse must drink; then idle with a dry trough that is filled later: no order ends, the alarm must come from the game's own question and give the order) and `needafterwakelow-people-force` (a copy of a fridge stands in the yard; sleep with hunger at -65; the order must be there, the meal is not waited for; in the off arm the game's own search must find food when asked afterwards). Both ask the limits and the look after loading in the on arm. The alarm's function is called by the check, the hour is not waited for. Work, vampires, mermaids and robots go the same way in the code and have no check of their own.

### What run multi-30a showed (2 January 2027, Sunset Valley, home Mosquito Cove 1br 1ba)

- **`needafterwake-force`**: off BROKEN. On: the cat got the order `ScratchObject` and the need rose, but the verdict was WRONG, because "with an order of the player" and "led by another" were answered with yes. The fault was in the check. Both questions used the cat's order to relieve itself. The game's table allows that order only at -40 or lower and never to the player, so the queue refused both and was empty when the fix was asked. The fix itself refuses when such an order is in the queue (read in code; the repaired check will show it). Now the need is set to -60 for the half of a social, the player's order is to scratch the whole chair (made whole again first, if the cat broke it before), and each must be seen in the queue, else SETUP.
- **`digfromground-force`**: SETUP, no raised place found. Run multi-29t had dug from a point that may have hung in the air. Both came from random points. The need was only -76 after that dig because another order with a higher priority pushed it aside (log: `reason HigherPriorityNext, InterruptionRequested`); which order is not known, the check now names it. In the on arm it tries up to three times and tells each round; pushed aside three times is SETUP, never digging stays WRONG. Raised floors outdoors are real: the build tools have deck foundations with a level, the spot before a front door can be on level 1 (seen in multi-29i), and the game's own code handles a cat that relieves itself outdoors on a floor. The search for a spot walks over the tiles of the start level only (docs/931), so the fault is expected, **but not yet shown in the game**. The check now asks every tile for a solid floor, at home and then at the homes of other families. If the off arm digs from a real floor, the switch is not needed and should go.
- **`needafterwakelow-people-force`**: stopped at the set-up, no free spot for a fridge in the small house. The check now puts one in the yard and the Sim beside it; it tries three places and four sides of each, and last the entry of the lot, until both are on the home lot.

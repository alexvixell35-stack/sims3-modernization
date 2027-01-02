# 12798. Cats and dogs can cure the need to scratch and chew (2027-01-02)

Status: two game runs on 2 January 2027 (multi-29i and multi-29m, Sunset Valley). Three of the four passed. Mutation run: skipped.

| Switch | Off | On | State |
|---|---|---|---|
| `dogeveningdig` | BROKEN, as wanted | FIXED | passed (multi-29i) |
| `scratchagain` | BROKEN, as wanted | FIXED | passed (multi-29m), with the corrected score for the trait |
| `petfightboth` | BROKEN, as wanted | FIXED | passed (multi-29m) |
| `dogdigsearch` | the check crashed the game | not reached | open; check repaired, not run again |

Changed after multi-29m: in the fix, the test of the spot in `dogdigsearch` (it now asks for the same ground as `DogDig`). The code of the other three fixes is the same as in that run. The checks were changed too.

| Switch | Default | Counters |
|---|---|---|
| `scratchagain` | on | 126220 offers it would allow (off) / 126221 allowed (on); 126229 offers for a cat with `NonDestructivePet` |
| `dogdigsearch` | on | 126222 searches it would change (off) / 126223 changed (on) |
| `dogeveningdig` | on | 126224 offers it would raise (off) / 126225 raised (on) |
| `petfightboth` | on | 126226 fights it would change (off) / 126227 changed (on) |

126228: errors of all four.

## What the game does

- **Scratching** (`ScratchObject`): the test refuses a thing that is scratched, and the loop ends the order at its first damage check when the thing is scratched. `NonDestructivePet` lowers the offer of furniture. The table says -200; the scores of the run show 50 (the need is worth 90 at -95, the offer was 39.2). Why it is 50 is not known. Once the post is used up (durability 0), such a cat is refused all furniture until the need is down to about -76 (calculated from the curve of the need and the 50). Below that she takes whole furniture and ruins it. Only when everything in reach is scratched does she stay in need for good.
- **The search for a cure** (`BuffManager.CreateInteractionForAutoSolveBuff`): it never scores solo orders. Digging is one, so a dog in need gets the sofa or nothing. Ordinary free will does see digging.
- **The night**: `DogDestruction` falls 15 per hour, asleep too, and the wish is zero while the need is above 0.
- **A fight** (`Sim.FightPet`): the tuning row has `CatScratch` first and `DogDestruction` third, both 200 per hour. `Run` looks only at the first output for the attacked animal.

## The fix

- `scratchagain`: for an animal's own idea the test allows a scratched thing when nothing else speaks against it. An order that starts on a scratched thing has no damage check: it runs its full time and no break is counted. Scratched things score a quarter above the same whole one, and at least 10 points while the need is below 0. A cat with `NonDestructivePet` gets 20 (need -60) to 100 (need -100) for scratched things, or the game's own offer plus the quarter when that is more: a worse need never makes the wish smaller. This holds only on her home lot, and only when it has no post with durability left and no condo (asked once an hour per lot). Whole furniture keeps the game's own offer, so a scratched thing is always preferred to it. `BestBehaviorPet` stays refused.
- `dogdigsearch`: when the game finds nothing or `ScratchObject`, the dog is at home and digging scores above 0, digging is taken with the same priority, if the game's own search finds a spot on the home lot where `DogDig` will dig, and a way to it can be planned (asked once, right before the order is given). Toys still win. It is scored as a search of free will, so the pause after failures (`autonomyfailcooldown`) counts. The flag `mForceScoreSoloInteractions` is not used: our `moodletclick` tells a player's click by it.
- `dogeveningdig`: from 20 to 23 h, at home, need below 60, and hunger, energy, bladder and company above -40: digging scores 80 minus the need, 95 at most, a chew toy 5 more. No more digging in rain. Every other offer costs one comparison of types.
- **A dog that cannot dig here**: `DogDigAutonomy` always passes its test, while the `DogDig` behind it is refused under `PetSkillFatigue` and ends at once without a spot or a way (a locked door). `DogDig.Cleanup` shows this: a hole object, but no state machine. Orders cancelled by the player or for something more urgent do not count. Such a dog gets no dig order from `dogdigsearch` and no evening score for digging on that lot for 2 sim-hours; a tired dog gets none while the moodlet lasts. The game's own score is not touched (that is `dognospot`, a different branch, not needed here).
- `petfightboth`: when the fight begins, `DogDestruction` is begun for an attacked dog as well. The game ends it with the rest.

The scores are changed in `Autonomy.CalculateScoreForObjectInteraction`, which the game reaches only after the tests, so an order that a test refused never comes back. Some refusals are part of the game's sum. The scores of our own (the cat with the trait, the chew toy) are therefore lowered in the same way: by a route that failed in the last 30 sim-minutes, by use, by rain outside, and to nothing in a room the animal may not enter.

## What digging does to the garden

Nothing that lasts. `DogDig` places a hole object that is taken away by an alarm after the digging time and a fade of 5 sim-minutes (values in code). The code does not touch the ground paint, and `DogDig` does nothing to a plant. The place must be grass, dirt or sand, routable, not on a platform or in a puddle; empty tiles are preferred. The dog loses a little hygiene. All of this is as before; there can be somewhat more holes at the same time of the day.

## Not covered

- A usable post or condo that the cat cannot reach (locked door) still counts as usable.
- Whether the planned way sees every locked door is not proven. If it does not, the first dig fails and the two-hour note follows.
- A dog on a raised porch or deck: `DogDig` starts its own search for a spot where the dog stands, so it can find none there although the garden has grass. The fix then keeps the order the game had found and notes the lot for two hours.
- A dog indoors: `DogDig` picks a random place to start its search, and not the one the fix tested. It can still fail; then the two-hour note follows.
- How many scratched things in a real home can be reached is not known.
- A dog that is full at 20 h still falls to about -50 by 6 h. The evening helps, it does not remove the morning need.

## Checks

`scratchagain-force`, `dogdigsearch-force`, `dogeveningdig-force`, `petfightboth-force`: each makes two animals (one for `dogdigsearch-force`) and two chairs (none for the fight), off arm BROKEN, on arm FIXED. The hour of the evening check is handed in, and the chew toy is made by the check. `dogdigsearch-force` answers SETUP on a lot with no spot to dig. Also asked: the score shortly after a failed way, a cat without a need, and both dig switches after a failed dig.

### What the first run of 2 January 2027 (multi-29i) showed

- **`scratchagain-force`**: the cat at -80 scored the scratched chair 73.3 and the whole one 58.5; the cat with the trait at -95 scored 49 and 39.2, 19.6 after a failed way, and -38.5 at -40. The check had asked that the whole chair is refused to her at -95: that was a wrong belief about the game, and the answer could not have been FIXED. It is now asked at -65 and -70.
- The 49 also showed a fault in the fix: its own offer for the trait was about 50 at -75, but only about 13 at -77, where the game's own offer begins (calculated). Now the larger of the two counts.
- Her order was over within seconds and the need stayed at -95.4, so she scratched for less than a sim-minute or not at all. What ended the order is **not known**. That no break was counted says nothing: with the switch on there is no damage check. No failed route plan of hers is in the log. Ruled out in code: the exit for fun (off in the table), the exit for stress (it does not ask for the need to scratch), the time limit for animals out of sight (360 sim-minutes by day), and a cure order that pushes hers away (not searched while free will is off).
- The tables give 150 an hour for 45 to 60 sim-minutes (the 25 to 30 in the code are replaced by the table). So the need has to get from -95 to above -20, which takes 30 sim-minutes of scratching.
- An order that ends on the way is now given again, five times at most. One that reached the scratching is judged as it is. The answer names the minutes, the reason, how far she went and how far from the chair she ended: no step means no way or a refusal at the start, an end at the chair means the turn failed. If she never gets there, a cat without the trait is sent to the whole chair: if that works the verdict is WRONG, if not SETUP.
- **`dogdigsearch-force`, `petfightboth-force`**: the log shows the dogs of the fight on level 1 of the lot, outdoors: a raised porch. Digging needs the ground (level 0). That the dog of the dig check stood there too follows from the same starting point. All animals now start on open grass, dirt or sand. The dig check tries up to twelve more places before the free will of the dog is switched on, empties her queue before the order, and counts only a digging that was seen. The fight has no chairs beside it and gets up to ten tries in four minutes; the answer says whether a fight began.
- **`dogeveningdig-force`**: at need 20 and 21 h digging scored 60 and a chew toy 65; at noon 0 and 0.1; 0 after a failed dig, when hungry, and at need 90.

### What the second run of 2 January 2027 (multi-29m) showed

- **`scratchagain-force`**: passed. Off: the scratched chair is refused to both cats. On: the cat at -80 scored it 72.8 and the whole chair 57.3. The cat with the trait scored it 89.6 at -95, 35.9 after a failed way, 59.6, 39.6 and 29.6 at -80, -70 and -65, and -38.8 at -40; the whole chair was refused to her at -65 and -70. Her own order ran 56.2 sim-minutes and ended as finished, the need went from -95 to 41.4, no break was counted. Why her order ended at once in the first run is still not known.
- **`petfightboth-force`**: passed. Both dogs began at -50. Off: attacker -12.6, attacked dog -54.1 (second try). On: -2.3 and -2.8 (fourth try).
- **`dogdigsearch-force`**: no answer. The report says "HUNG", but the game had crashed: access violation at `0x00E549BA`, in the script stack `SccDigSearch` -> `ScaCureFn` -> `CreateInteractionForAutoSolveBuff` with no object (receiver 0), and the process was gone. The fault was in the check. It called the game's private method through a delegate bound to null, with the `BuffManager` as first argument, and the method then ran without an object. The game itself and the fix call it on a real object. The check now binds it to the dog's own `BuffManager`, as other checks here do.
- It was not a loop. The search for a spot had already found one before the crash. In the decompiled code `GetRandomPosition` stops after 20 tries, `FindGoodLocationNearby` asks a fixed number of turns and then each room once, and `DogDig.Run` gives up after one search. The engine's own `World.FindGoodLocation` was not read.
- The check also ends by the clock now: a new place is tried at most twelve times and not begun after 60 seconds, with a sleep after every position that did not fit, and a digging that is not over after 200 seconds is cancelled.

### What a review found afterwards (built, not run in the game yet)

- **In the fix**: the last turn of `FindGoodLocationNearby` ("anywhere") drops the demand for grass, dirt or sand, and `DogDig` checks the ground only after the walk. On a lot without free grass, or with puddles, the sofa order could be given away for a dig that walks off and fails. The fix now asks beforehand what `DogDig` asks at the end: level 0, no platform, no puddle, one of its seven kinds of ground; and the place must be on the home lot. Found in code, not seen in a run.
- **In the check**: a digging that was not over after 200 seconds could still pass, because the need is above -70 after a few sim-minutes. It must now have ended. Only her digging is waited for, not other orders.
- **In the check**: the game's search also counts orders offered by other animals, and a fight cures the same need. A second dog beside her could have won the search (SETUP). `dogdigsearch-force` makes one dog only. The place for the animals of all four checks asks for the same ground as the fix.

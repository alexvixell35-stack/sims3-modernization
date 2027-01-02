# 12798. Cats and dogs can cure the need to scratch and chew (2027-01-02)

Status: built from code, not yet run in game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `scratchagain` | on | 126220 offers it would allow (off) / 126221 allowed (on); 126229 offers for a cat with `NonDestructivePet` |
| `dogdigsearch` | on | 126222 searches it would change (off) / 126223 changed (on) |
| `dogeveningdig` | on | 126224 offers it would raise (off) / 126225 raised (on) |
| `petfightboth` | on | 126226 fights it would change (off) / 126227 changed (on) |

126228: errors of all four.

## What the game does

- **Scratching** (`ScratchObject`): the test refuses a thing that is scratched, and the loop ends the order at its first damage check when the thing is scratched. `NonDestructivePet` adds -200 to furniture, while the need is worth 100 at most. Once the post is used up (durability 0), such a cat has no offer left above 0, except under the moodlet `WhackedOut`.
- **The search for a cure** (`BuffManager.CreateInteractionForAutoSolveBuff`): it never scores solo orders. Digging is one, so a dog in need gets the sofa or nothing. Ordinary free will does see digging.
- **The night**: `DogDestruction` falls 15 per hour, asleep too, and the wish is zero while the need is above 0.
- **A fight** (`Sim.FightPet`): the tuning row has `CatScratch` first and `DogDestruction` third, both 200 per hour. `Run` looks only at the first output for the attacked animal.

## The fix

- `scratchagain`: for an animal's own idea the test allows a scratched thing when nothing else speaks against it. An order that starts on a scratched thing has no damage check: it runs its full time and no break is counted. Scratched things score a quarter above the same whole one, and at least 10 points while the need is below 0. A cat with `NonDestructivePet` gets 20 (need -60) to 100 (need -100) for scratched things only, only on her home lot, and only when it has no post with durability left and no condo (asked once an hour per lot). `BestBehaviorPet` stays refused.
- `dogdigsearch`: when the game finds nothing or `ScratchObject`, the dog is at home and digging scores above 0, digging is taken with the same priority, if the game's own search finds a spot and a way to it can be planned (asked once, right before the order is given). Toys still win. It is scored as a search of free will, so the pause after failures (`autonomyfailcooldown`) counts. The flag `mForceScoreSoloInteractions` is not used: our `moodletclick` tells a player's click by it.
- `dogeveningdig`: from 20 to 23 h, at home, need below 60, and hunger, energy, bladder and company above -40: digging scores 80 minus the need, 95 at most, a chew toy 5 more. No more digging in rain. Every other offer costs one comparison of types.
- **A dog that cannot dig here**: `DogDigAutonomy` always passes its test, while the `DogDig` behind it is refused under `PetSkillFatigue` and ends at once without a spot or a way (a locked door). `DogDig.Cleanup` shows this: a hole object, but no state machine. Orders cancelled by the player or for something more urgent do not count. Such a dog gets no dig order from `dogdigsearch` and no evening score for digging on that lot for 2 sim-hours; a tired dog gets none while the moodlet lasts. The game's own score is not touched (that is `dognospot`, a different branch, not needed here).
- `petfightboth`: when the fight begins, `DogDestruction` is begun for an attacked dog as well. The game ends it with the rest.

The scores are changed in `Autonomy.CalculateScoreForObjectInteraction`, which the game reaches only after the tests, so an order that a test refused never comes back. Some refusals are part of the game's sum. The scores of our own (the cat with the trait, the chew toy) are therefore lowered in the same way: by a route that failed in the last 30 sim-minutes, by use, by rain outside, and to nothing in a room the animal may not enter.

## What digging does to the garden

Nothing that lasts. `DogDig` places a hole object that is taken away by an alarm after the digging time and a fade of 5 sim-minutes (values in code). The code does not touch the ground paint, and `DogDig` does nothing to a plant. The place must be grass, dirt or sand, routable, not on a platform or in a puddle; empty tiles are preferred. The dog loses a little hygiene. All of this is as before; there can be somewhat more holes at the same time of the day.

## Not covered

- A usable post or condo that the cat cannot reach (locked door) still counts as usable.
- Whether the planned way sees every locked door is not proven. If it does not, the first dig fails and the two-hour note follows.
- How many scratched things in a real home can be reached is not known.
- A dog that is full at 20 h still falls to about -50 by 6 h. The evening helps, it does not remove the morning need.

## Checks

`scratchagain-force`, `dogdigsearch-force`, `dogeveningdig-force`, `petfightboth-force`: each makes two animals and two chairs, off arm BROKEN, on arm FIXED. The hour of the evening check is handed in, and the chew toy is made by the check. `dogdigsearch-force` answers SETUP on a lot with no spot to dig. Also asked: the score shortly after a failed way, a cat without a need, and both dig switches after a failed dig.

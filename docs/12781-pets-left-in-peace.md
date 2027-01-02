# 12781. Pets left in peace (2027-01-02)

Status: first game run on 2 January 2027 (run multi-29b, Sunset Valley). `petcalm-force` PASSED, both arms. `bathpick-force` did not pass then, because its check was wrong; with the repaired check it PASSED the same day, both arms (run multi-29e). A third switch for spoiled food was taken out: the bug it was for does not exist. Source `mods/ts3fixes/src/PetCalm.cs`, checks in `PetCalmChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petcalm` | on | 125770-125774: reactions in the way (off) / left out (on) / errors / asleep or filling a need / the same source again |
| `bathpick` | on | 125780-125782: baths nobody needs or that come to nothing (off) / left out or given the dirtiest pet (on) / errors |

`bathpick` counts every time the game asks, so its numbers are higher than the number of baths.

## What happens

- **Mere reactions.** Many places give an animal one of three orders (`ReactNeutralPet`, `ReactNegativePet`, `ReactPositivePet`) without asking what it does: singing, instruments, noise of machines and toys, somebody who smells, freak-outs, a lunatic under the full moon, gnubb, insects, a dirty plate, rats at the trash, a person going through the trash can, a stink bomb, dancers, auras, birthdays, a medical emergency, the repo man and the crowds at city hall. People who sleep are left out by the game's own reaction code; for animals there is no such test.
- **The bath** (`Bathtub.BathePet`): a Sim's own idea to bathe a pet asks neither whether one is dirty nor which one. With two or more grown cats and dogs at home no pet is filled in and the idea ends in nothing. With one small dog it is bathed clean. The game's own limit, hygiene -60 (`kHygieneLevelToAllowAutonomousWash`: -60 in the tuning, -40 only as the start value in the code), is tested only for a large dog and, in the order on the animal itself, for a small dog, not for a cat.

Measured in a run of 8.8 sim-days (the played family has six animals): the log shows their last four orders each time a need was very low or an animal stood about. Of 112 orders in 28 such lists, 16 were one of the three reactions (14 %), in 12 of the 28 lists. All 16 belong to the four dogs and cats of the family, whose lists hold 92 orders (17 %), and 8 of the 12 lists also hold sleep or lying down. The log has no list of all orders, so **the number per day is not known**, and it does not say which reaction ended which sleep.

## The fix

- `petcalm`: all orders pass `InteractionQueue.AddInteraction`. One of the three reactions is not added when the animal sleeps with energy below 50, eats with hunger below 20, or is just filling another need below -60 (energy, bladder, thirst, hygiene, social, fun, scratching, chewing, a horse's exercise). What an order fills is read from its tuning. An animal's traits are motives in the game too and stand near -100 most of the time; they do not count, so a playful dog after its ball or a lazy cat lying down still reacts. The same source makes the same animal react once in 3 hours.
- Danger always counts: a fire, a burning bag, the burglar alarm, a burglar, a zombie, somebody on fire, and the noise of a pet fight (the same order with the fighting animal as its source). Startles, the fight itself and every order of the player are other orders and are not touched.
- `bathpick`: by free will the bath is offered only when a pet of the home is at or below the game's own limit, and the dirtiest is taken. A pet that sleeps, whose order fills hunger, thirst, bladder or energy, or that cannot be spoken to just now is passed over, because the bath of a small pet asks for none of this. The order on a cat or small dog itself has the same rule by free will. What the player picks stays as it was.

`petbathhere` (docs/12262) swaps the same test and only changes the list of pets away from home. It calls the one before it, so that order does not matter. `ordersfirst` swaps the same `AddInteraction` and puts some orders into the queue **without** calling the hook before it. So `petcalm` must be applied after it: `ApplyPetCalmQueue` stands at the end of `ApplyTuned`, after `ApplyQueueOrders`, and has to stay there when branches are merged.

Not covered:

- `WakeUpSim`, `PetFollow` and the guard at the bowl. These are the animal's own ideas or part of a situation, not a reaction. They begin after the sleep or meal.
- The order with which the noise of a television drives a sleeping animal with the trait Quiet away. That is what the trait is for.
- A cat or dog with fleas that is not dirty is no longer bathed by the family's own idea. The game has the same rule for dogs.
- An animal whose first reaction to a spoiled plate was left out does not look at the plate later in the same stay: the game gives it the moodlet Disgusted all the same.

## Test

`petcalm-force` and `bathpick-force`, in Sunset Valley with Pets. Each makes a woman, a small dog and a cat, puts them into the played family for the time of the test and takes them away again. The plates, their rings, the callbacks, the order code and the tests of the bath are the game's own. Simulated: the sleep (the flag) and the meal (an order set at the head of the queue, at a level the reaction does not throw out). So the check shows which orders reach the queue; that such an order ends a sleep is read from the code. `petcalm-force` also shows that these still count: a rested sleeper, a burning bag, a fight (the order at the head of the cat's queue, not run), and a dog that lies down only because it is lazy. `bathpick-force` also asks with the dirtiest pet asleep.

## First game run (2 January 2027, multi-29b)

- `petcalm-force`: PASS. Off: nine orders in nine cases, BROKEN. On: the reaction again at once, asleep and tired, and at the bowl were left out; the six that must still count came through, FIXED.
- `bathpick-force`: off BROKEN as expected, on WRONG. With the cat asleep the bath was ordered for nobody instead of the dog. **Cause, from the game's tuning file:** the limit is -60, and the check had the dog at -50, so the dog was not dirty and the fix was right to leave it. The check now reads the limit from the game, sets the cat 20 and the dog 5 below it, and prints the limit. The fix itself is unchanged. Not yet run again.
- Spoiled food (`PreparedFood.AddDisgustedBuff`): switch off gave one order on arrival and none after it, NOBUG. **Cause, from code and data:** the moodlet Disgusted holds back the next reaction. It was taken for a moodlet of people only, because its row names no species. But a row without that column takes the value of the table's first row, and that is `All`. So a dog, cat or horse gets the moodlet with its first reaction and keeps it, paused, as long as it stays near the plate. The run fits this; the moodlet itself was not printed. The game does not call the animal again and again, so the switch `petcalmfood`, its check and its texts were removed. One order on arrival can still reach a sleeping animal; `petcalm` leaves that out when the animal is tired.

## Second run (2027-01-02, multi-29e)

`bathpick-force`, Sunset Valley, with the cat at -80 and the dog at -65 (limit of the game -60):

| | Off | On |
|---|---|---|
| Both pets clean | the woman has the idea | no idea |
| Cat and dog dirty | bath ordered for nobody | for the cat |
| The cat asleep | for nobody | for the dog |
| Only the sleeping cat dirty | idea True | no idea |

Verdict off BROKEN, on FIXED.

# 12791. A family can adopt back the pets the social worker took (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-29d). Source `mods/ts3fixes/src/PetPoolKeep.cs`, checks `PetPoolKeepChecks.cs`. No tuning file changes. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petpoolkeep` | on | 126140-126145: a taken pet in a full pool (off and on) / another one made room (on) / errors / one with relatives gave way / the longest kept gave way / dead numbers dropped (126146-126149 spare) |
| `petpoolnight` | on | 126150-126154: taken pets in the pool at the nightly change (off and on) / kept (on) / errors / known by talks only / day of the visit read from the adoption ban, both switches (126155-126159 spare) |

## What happens

When the social worker takes the pets, each one goes into the adoption pool of its kind (`PetAdoption.PutPetBackToPool`). There it keeps its name, traits and friendships, and the phone and the computer offer it like any other. Every teen or older of the family may not adopt for 5 days (`SocialComponent.kDaysSimCannotAdopt`). Two things of the game take the pet away before that:

- **A full pool.** It holds 6 pets a kind, 8 in Appaloosa Plains. For a new one the game drops any pet of the pool (`PetPool.RandomRemovePet`), also the brother it took a minute ago. The list is normally full in the daytime: after midnight the game adds one pet every 30 minutes until it is (read in the code, not measured).
- **The nightly change.** At midnight `PetAdoption.RefreshCallBack` drops 1 to 3 pets of each kind, and all of them when the pool has no more than that (`PetPoolManager.RefreshPool`). Over five nights few pets stay (from a full list of 6 about 1 in 8). So as a rule the family cannot get its pet back, also when the pool was never full.

A dropped pet has no household any more. `petpoolorphan` (docs/534) deletes it when it has no relatives, simler90's core when it has some; without them it stays in the save without a home. In each case it is gone for the player.

## The fix

A pet is **kept** for the 5 days and 3 more. It counts as taken when it came in through `PutPetBackToPool`; that is remembered in memory only. After a load the save tells it, for the pool's own pets know nobody:

- **The 5 days run:** the pet knows a Sim who may not adopt yet (`SocialComponent.CanAdoptPets`; the game saves it with the alarm that ends it). Then it is kept, however long ago they talked. The alarm also tells the day of the visit, so the 3 days more are counted from there as well.
- **No such Sim:** it has talked to somebody who has a home within the last 8 days. This is the rule for a game loaded after the 5 days, and for a pet that was given away.

- `petpoolkeep`: before the game's own code runs, a pet that is not kept makes room: one without relatives and without a body, else any other. When all are kept, the one kept longest goes, so the pool never gets bigger than the game allows.
- `petpoolnight`: kept pets are out of the pool's list while the game changes it, and back right after. The game drops as many others as before, or fewer.

The dropping itself stays the game's `RandomRemovePet` and `ClearAllPets`; `petpoolorphan` and `petpoolghost` (docs/588) work on them as before. Another fix or core that changes these two is used, not replaced.

**Saves:** nothing new is written. The pool's list and the pet household are the game's own saved data, and they hold other animals than without the fix. An old save needs nothing, and one saved with the fix loads without it.

## Limits

- A game saved and loaded after the 5 days are over, but within the 3 more: a pet that talked to nobody in the last 8 days is not recognised and may be dropped.
- The note of the ban is on the Sim. When none of the family's teens and adults is in the world (moved away, died, travels), only the talks count after a load.
- A second visit within the 5 days makes the ban last longer, but the pets of the first visit are still kept for 8 days only.
- While a Sim may not adopt, other pets in the pool that know this Sim are kept too.
- A pet the player gave away is kept the same way: the game uses the same call for it.
- The 5 days without adoption stay as they are. Until they are over the family sees its pet in the list, and the worker refuses.
- A pregnant pet is taken but never put into a pool (`MoveSimDescriptionToNewHousehold`); ghosts and unicorns have ways of their own. Not touched.
- Horses sold at the equestrian center go into another pool and are not kept.
- Another family that adopts, or old age, can still take the pet.

## Test

`petpoolkeep-force` and `petpoolnight-force`. The second one also plays a load within the 5 days: a cat without a note, last talk 9 days ago, whose human was banned 4 days ago by the game's own call. The ban and its alarm are taken back at once. Each makes its own cats without bodies and puts a pool of its own in the place of the town's cat pool for one moment, so no real pet is touched. The game's own methods do the work, and its own `IsAdoptablePet` says what is offered. SIMULATED: no social worker comes, the pool has two places in the first test, and the game's draw is set to the family's cat, so that the result does not depend on luck.

## Result (2027-01-02, run multi-29d)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `petpoolkeep` | The list is full (2 places in the test). When a second cat of the family is taken, the first one is dropped | The town cat makes room, and both cats of the family are offered. With only taken cats in the list, the one that waited longest goes |
| `petpoolnight` | At the nightly change the town cat and both cats of the family are dropped | Only the town cat goes. After 9 days the family cats may go too. A cat loaded from a save within the 5 days also stays |

Forced: the cats were put in the list and the nightly change was called by the test. The social worker did not come, and nobody adopted a cat back in the test.

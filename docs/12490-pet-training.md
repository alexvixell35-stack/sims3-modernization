# 12490: four slips in the training of pets and the hairball moodlet

Status 2026-12-25: decompiled and read, built, NOT RUN. Code: `mods/ts3fixes/src/PetTrain.cs`. Each has its own switch, all ON. No tuning is changed, nothing of ours is saved, nothing already saved is rewritten.

| Switch | EA | Now |
|---|---|---|
| `praisekeeps` | A praise can take away the very trait it is for. | A praise never takes away its own trait. |
| `agetraitrecord` | The bad trait a neglected young pet gets when it grows up is gone after one scold or one praise. | It has to be trained away like any other. |
| `kittybagtrain` | A cat hiding in the kitty bag can't be praised or scolded for it. | It can, as under furniture. |
| `hairballtimeout` | A hairball that times out sets the count to 0. | It is set to EA's `kCountIfTimeout`. |

## Notes on each

How training works: the two traits of a pair share one number from -100 to 100, a trait is gained at 50 on its side. The shipped values: a chosen trait stands at 100, one praise or scold moves the number by 10, more with a good mood, a good friend or some traits. An order the player gives counts as a praise.

- **praisekeeps** (`PetReinforcementManager.ReinforceTrait`): after a change EA asks only whether the number is short of the threshold and the trait is held, not which way the number moved. Example: a Non-Destructive dog is ordered to dig 7 times (100 to 30). It keeps the trait, because only the trained one (Destructive) is looked at. Then it is praised for chewing its own toy: 40, still short of 50, and Non-Destructive is gone. Now the number is stored and the trait stays. EA's numbers and thresholds stay, and one scold from there still ends the trait. The mirrored slip, a scold that takes away the opposite trait, doesn't exist: EA looks only at the trait that is judged.
- **agetraitrecord** (`AgingManager.AssignNewTraitsAfterAgeUp`): EA adds the trait without telling the training record. The trait picker does tell it (`AddedOrRemovedTraitWithPicker`), and we make the same call. Only for a pet that already has a record; without one EA builds it later from the traits. Pets that have grown up before keep their number.
- **kittybagtrain** (`KittyBag.HideInKittyBag.Run`): its tuning marks Skittish as trainable, but the order never begins or ends its outputs, as `HideUnderObject` does. We begin and end only the trainable output, once the cat is in the bag. The tuned Fun gain stays unused, as before. An order by the player now also trains Skittish by one praise.
- **hairballtimeout** (`BuffHairball`): `OnTimeout` sets the count to `kCountIfTimeout` ("what to set hairball count to if buff times out before cat vomits"), and the removal right after it sets 0. Rare: the moodlet lasts 3 hours and the cat coughs from the 5th minute on, so it needs a reset or a busy cat.

## Read and left alone

- **Smelly pet, other pets near it** (`BuffSmellyPet.OnEnterBroadcastCallback`): it lacks the pet branch of `BuffSmelly`, but nothing comes of it. The Disgusted moodlet has no species in its data, which means humans only, and the smell reaction has human animations only.
- **Other trainable behaviours**: scratching furniture, jumping on counters, newspaper (fetch, shred, eat, lie on), knocking over the trash can, trash piles, dog in the pool, fallen produce and lying on a Sim all begin and end their outputs. The dog's "get in the pool" hands over to the swim, which does.
- simler90's core changes none of these methods (`docs/data/mod-method-diff.csv`).

Counters (found while off / done / errors): 120291-120293 `praisekeeps`, 120294-120296 `agetraitrecord`, 120297-120299 `kittybagtrain`, 120300-120302 `hairballtimeout`.

## Test

Queue `pettrain-1225`: `pettrain-praise`, `-age`, `-bag`, `-ball`. SIMULATED: a pet is made for the call and put into the household of ownerless animals (without one its own data does not find it), EA's own method is called on it, and the pet is gone again. One command per arm, with a control in each. For the kitty bag only our step after the order is called: the cat doesn't walk and the animation doesn't run. No save test is needed: the numbers and counts are EA's own saved ones.

By hand: a cat that is sent into the kitty bag, then the praise and scold entries in the menu.

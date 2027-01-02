# 12774. Two needs of animals that the game never uses (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetRest.cs`, check `PetRestChecks.cs`. No tuning file changes, no new kind of data in a save. Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petlierest` | on | 125510-125514: wishes to lie down left without an offer (off) / offers weighed in (on) / errors / needs of an old save given a start / offers held back |
| `wildgraze` | on | 125520-125523: wild horses without their need (off) / given it (on) / errors / needs taken away again |

## What happens

**Dogs and cats never lie down just to rest.** `Motives.CreateMotives` gives each of them the need `LieDown`. It has its own tuning with a strong wish (400) and its own daily curve. None of the 4,128 shipped interaction tunings offers it. `LayDownHere` offers `TraitLazyPet` and `RoleRaccoon`, the pet bed and the pet house offer `Energy` and `TraitLazyPet`. So only lazy pets lie down by themselves, and others only when they are tired.

**Wild horses have no wish to graze.** The shipped tuning of grazing (40), drinking at a pond (30) and chase play (10) offers `RoleWildHorse`. No code gives a horse that need. Deer get `RoleDeer` through their role, wild horses have no role. At ease a wild horse therefore behaves like one from a stable.

The tuning of digging (`HorseDig`, 20) offers the need too, but a horse left to itself never chooses that order. It chooses `HorseDigAutonomy`, which offers only `BeHorse` and `Hunger` and then starts `HorseDig`.

Two more tunings offer the need: eating a garden plant (`EatFromHarvestPlantPet`, 40) and eating picked food from the ground (`EatHarvestablePet`, 20). Both use up something of the player; a growing plant is gone afterwards. The fix leaves these two out, see below. The other six of the 12 tunings that name the need use up nothing of the player: two more orders to drink at a pond, `WildHorseRunAway`, which only a social starts, and three in the box stall (drink, hay, nap) that count against it and keep a wild horse away.

## The fix

**`petlierest`.** In memory, before the objects of a world are made, the lie-downs on the floor, in both kinds of pet bed and in the pet house offer the need. Resting, napping and sleeping fill it. When any of these tunings already names the need, for example through a tuning mod, nothing is added.

How often and how long, from the game's own numbers:

- The need loses its 200 points in 8 hours and is wanted below -60. That is 6.4 hours after it was full.
- The game's own curve for animals out of view fills it at 8:00, 14:06 and 21:28, so about every 6 to 7 hours.
- A rest therefore fills it completely. That gives about two rests by day beside the night's sleep, fewer when the pet naps.
- On the floor the game keeps a pet down for up to an hour (`kTimeToStayInPeSurfacePosture`). Pet bed and pet house have no end of their own, so a rest there that the pet chose itself also ends after an hour. Lazy pets stay as long as before.

Held back:

- while hunger or bladder is below -40, or any need has its worst moodlet;
- on the floor while it rains, hails or snows on the pet. The game weighs rain for objects, but not for a lie-down where the pet stands. Beds outside keep the game's own rain rule;
- beside a door or on stairs. With `petrelax` (on by default) the pet first walks off that place; without it, it waits until it stands elsewhere.

With the switch off at run time the offer weighs nothing. What a lazy pet or a raccoon wants is unchanged in every case.

Old saves: nothing ever filled the need, so every pet in view has it at the very bottom. At the load such a pet gets a random value between -50 and 100, otherwise all would lie down at once. The bottom value itself is the mark, nothing else is saved.

Together with other fixes: `petbedroom` (#2478) changes the place after a failed try and hooks another method; more lie-downs mean more use of it, so both belong together, but neither needs the other. `petrelax` and `petnewbed` work on the way to the same lie-down and apply to these rests too.

**`wildgraze`.** A horse of the wild pool gets `RoleWildHorse` after the game has set up its needs, when it joins the pool while it is in the world already, and once per load. The second case is a horse ghost brought back to life for whom the family has no room or that the player turns down. It neither sinks nor fills. It is taken away when the horse leaves the pool, as at an adoption, and at a load from any horse that is not wild. Worked out from the curves, grazing scores about 27 at ease instead of about 2. The wish to dig stays as it was, so next to grazing it is chosen less often than before.

**Garden plants and picked food: hunger alone decides, as before.** A wild horse that is not hungry does not eat them because of the new need. In memory, before the objects of a world are made, the offer of `RoleWildHorse` is taken out of those two tunings. No other animal has the need, so nothing changes for deer, for the family's pets or with the switch off. A hungry wild horse eats plants as it does without the fix.

## The wild foal: not changed

A wild foal on screen can only get hungry. Grazing is tuned for grown horses. Nursing needs the foal's mother in the family tree, and the pool never sets one (`SetupNewHerdMother` is never called). Its tuning also allows it on no lot but the foal's own home, and a wild foal has none. The bottle refuses wild foals on purpose (`BottleFeedFoal`, both definitions). So the game has no way for a wild horse that fits a foal. Writing family ties into the save and opening a tuning would be a new feature. Out of view the game fills its hunger.

## Test

`petlierest-force` makes an adult dog and cat on the home lot and asks the game's own scoring with the need low, full, and low while hungry. Then the dog lies down in the game's own order, and the place and the need are read. After that a pet house and a pet bed are made, in this step and not earlier, so that no other pet lies there first. The cat's wish for a made pet house and a made pet bed is scored, the dog gets the order for the house and the cat the one for the bed. When each lies there, the alarm that ends the rest is set forward to ring in a minute, and the order must be over. The full hour is not waited for. When a place is in use or an order ends before its pet lay there, the step says so at once (`SETUP`). The small pet bed is not tested; its order has the same code and its own tuning. `wildgraze-force` puts a made horse into the wild pool, compares its wish to graze with that of a family horse, takes it out of the pool and puts it back while it stands in the world. As a control it scores a made tomato plant and a picked tomato for the wild horse with the need and without it, at ease and hungry: both must be the same. Drinking and chasing are not tested. How often pets really rest over a day was worked out from the numbers, not measured.

# 11000. A week with a dog, a cat and a horse (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetWeek.cs`, checks in `PetWeekChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The shipped values quoted here are from the tuning XML of the game packages, not from the code.

To check in the game first: whether a completely fenced garden counts as "outside" (`World.IsPositionOutside`). If it does not, the pet goes on to the front door as today; it does not get worse.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `petwayout` | on | 97000 / 97001 / 97002 | a pet that has to go out takes the nearest outside door that has a way, not only the front door |
| `petpeeoutside` | on | 97003 / 97004 / 97005 | a pet told to pee while it is outside does it there, it does not roll for "inside" |
| `sniffclock` | on | 97006 / 97007 / 97008 | the time for sniffing runs from the start of a dog's hunt, not from the click |
| `tricktraits` | on | 97009 / 97010 / 97011 | Dog Person and Shy Pet speed up the skill of the dog that learns or does a trick |
| `ledhorsestays` | on | 97012 / 97013 / 97014 | a hungry, tired or thirsty horse does not tear loose while it is led to the hitching post or where the player wants |
| `puppybowlsound` | on | 97015 / 97016 / 97017 | a puppy's second bite sounds like the food in the bowl |
| `grazefull` | on | 97018 / 97019 / 97020 | "Graze Here" goes on until the horse is full or something else waits |
| `dogfindpickup` | on | 97021 / 97022 / 97023 | the Sim picks up what the dog brings after a hunt the player ordered |
| `feedpetaway` | on | 97024 / 97025 / 97026 | "Feed Rex" is offered only while Rex is on the lot of the bowl, as "Feed..." is |

97027-97029 are spare.

## petwayout

- Cause: to get outside the pet asks for the front door, or the mailbox when that fails (Sim.DogPee, Sim.CatPee, CatHuntingComponent.LocatePrey). EA has a way to the nearest outside door too and uses it for a sick pet and for a Sim who flees from a fire.
- When: A dog in the kitchen, right at the garden door. It walks through the house to the front door. When that door is closed to pets and the garden is fenced, both ways fail: the order ends, and later the floor is wet.
- Fix: before EA's method runs, the outside doors of the lot are sorted by distance and up to three are tried, with EA's own method for "to this door and out" and its own distances (2 to 5 m, `kMinDistanceFromDoorWhenGoingIntoYard`, `kMaxDistanceFromDoorWhenGoingIntoYard`). The first one with a way is taken. EA's method then finds the pet outside and plans nothing. When the front door is the nearest one, or no other door has a way, everything is as before. A door above the ground floor whose way ends on a built floor (a balcony) is left out: the game counts a balcony as outside, but the pet would stay up there and leave a puddle (repro `petwayout-balcony-force`, not yet run in game). Door locks count as always: a door that is closed to the pet has no way. Nothing teleports. Also for "Locate Prey" of cats without a clicked place outside.

## petpeeoutside

- Cause: the action rolls "inside or outside" also for a pet that is outside, and the action for "inside" refuses a pet that is outside. The order then ends without a message.
- When: The player lets the puppy out and orders it to pee: with the shipped chance of 30 (`kPuppyPeeInsideChance`, "Base chance for a puppy to choose to pee inside") 3 of 10 orders vanish. Kittens 5, grown pets 1.
- Fix: a pet that is outside answers "outside". Piggy pets keep EA's roll, since they may pee anywhere.

## sniffclock

- Cause: the end of the sniffing is set when the action is made, that is at the click, and the loop compares it with the clock.
- When: Queue "Sniff Out" behind a meal, or three hunts in a row: the dog starts to dig at once. It still finds something, but without the 20 to 45 minutes of hunting (shipped `kMinimumTimeToWander` 20, `kMaximumTimeToWander` 45) that give the skill.
- Fix: when a hunt starts with less time left than the shortest time EA draws, EA's own set-up of the hunt runs once more, so a new time is drawn from now on, with the same tuning. A hunt that starts at once is not touched. "Hunt and bring it to me" and "Locate" (5 to 10 minutes) use the same method.

## tricktraits

- Cause: the two bonuses for tricks are put on the human's action, which gives no trick skill; the dog's action has it. The hunting lesson puts them on the dog's action.
- When: Every trick lesson and every command by a Dog Person (shipped `kPreferredPetSkillGainBoost` 1.25, "Dog person with a dog doing tricks or hunting") or by the favourite Sim of a Shy pet (`kShyPetSkillGainMod` 1.15).
- Fix: the factor is put on the dog's action with the call EA uses for the hunting lesson. Teaching gets the Dog Person factor too, as the comment of the tunable says, and commanding the Shy Pet factor.

## ledhorsestays

- Cause: at each change of the need a led horse with the moodlet tears loose. The only exception is the way into a box stall.
- When: The player leads the hungry horse to the hitching post, where hay and water are. It tears loose on the way and "Tie Up" fails.
- Fix: the same exception for a leader who ties the horse up, or is on his way to do it, and for a walk ordered by the player. The need is asked again at its next change, so the horse tears loose as before when the leader only stands around.

## puppybowlsound

- Cause: the names of the wet and the dry sound are swapped in one of the eleven events of the bowl; the first bite has them right.
- When: Every meal of a puppy.
- Fix: that one event plays the right name; both names are in the sound data of the Pets package. All other events stay EA's.

## grazefull

- Cause: the action is one loop of a fixed time. Hay, trough, stall and pond go on until the horse is full.
- When: Shipped: 15 minutes (`kGrazeLoopTime`) at 75 hunger an hour, so 19 points of 200 per order. A hungry horse needs about seven clicks.
- Fix: an order of the player repeats EA's 15 minutes in the same place, with the head down, until hunger is full. It ends after the running round when anything waits in the queue of the horse or its rider, and at once when it is cancelled. A click on the Hungry moodlet of the horse that ends in grazing counts as an order, too. Grazing by free will, deer and wild horses stay as they are.
- Repair (1 Jan 2027, passed in game 2 Jan, multi-25b): the click on the moodlet was taken for free will and gave one round, because the game marks what its second search finds as autonomous (`Autonomy.AutoSolveCommodity`). It gives it the rank of an order, though, and that is asked now.
- Test repaired (2 Jan 2027, passed in game 2 Jan, multi-25b): `grazefull-force` froze the hunger of the horse, and then the game drops every change of it. The horse was never filled up, and the run with the switch on said FIXED while the meal had not ended. So it was never shown that the horse stops when it is full. Now each value is read back and FIXED needs the end of the meal with a full horse.

## dogfindpickup

- Cause: after "Hunt and bring it to me" the dog drops the find, the Sim cheers and walks away from it.
- When: Every such hunt: the player has to look for the stone in the grass and pick it up.
- Fix: when the hunt was ordered by the player, the find still lies there and nothing else waits in the Sim's queue, EA's own "Put in Inventory" follows. A new order cancels it. If EA does not let this Sim take it (somebody else's lot), it stays where it is.

## feedpetaway

- Cause: the order for the owner of the bowl does not ask where he is. The one next to it, "Feed...", lists only the pets on the lot.
- When: The dog is in the park with the children and somebody at home clicks "Feed Rex": it leaves the park and comes home. Below hunger -25 (`kHungryValToCancelInteraction`) EA also cancels everything it was doing.
- Fix: "Feed Rex" and its gourmet version are left out of the menu while the pet is on another lot. "Fill Bowl" stays. An order that is in the queue already is not dropped when the pet walks away.

## Overlap

- #1754 (`petcallorders`) puts the meal of a called pet in front of the player's orders, also for a pet that is away. `feedpetaway` removes that case. Different methods, any merge order. #1203 (`petbowlowner`) changes who owns a bowl.
- #1144 (`dogdigweight`) and #1176 change what the dog finds, not how long it looks for it.
- #1759 changes other parts of the box stall, and its `lookatsback` the end of every action. No shared method.
- simler90's core mod changes none of the methods hooked here (docs/data/mod-method-diff.csv).

## Looked at and left alone

- Other users of "to the front door or the mailbox": visits, pizza, taxi and trick-or-treat mean the front door. `GoOutToYard` and `GoOutside` (NPCs who are asked to step out) and the Sim who watches a harmless fire from outside may mean it too, so they are left alone.
- A walk to the park ends at the park. An automatic way home would be a decision for the player.
- The family opens a box stall only for a rested horse. A lonely or restless horse leaves by itself, so that is mostly fine.
- EA gives "Go for Walk" no pull for the family; only townies do it. Left as designed.
- "Go for Walk" and "Call Pet" look at all lots or all Sims of the town to decide on one menu line. `landmemo` (#922) already makes the expensive half cheap. Left alone until a census shows it.
- Five other actions read the clock at the click (computer, two in the annex, stadium, prom). They measure the time until a fixed hour, so at most a progress bar is off.
- The sounds of a cat with gourmet food have odd names (`petbowl_dry_wet_lpa_cat`), but they are in the sound data of the Pets package, so they are right.
- Actions with a fixed time that refill a need were not searched for in the whole game; trough, pond, bowl, hay, stall and post go on until the need is full.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `petwayout-force` and `petwayout-balcony-force` give the outdoor action as EA's `DogPeeStart` does, as autonomous: its tuning refuses it as an
  order of the player (`Tuning_DisallowUserDirected`), and that stopped both tests in the game.

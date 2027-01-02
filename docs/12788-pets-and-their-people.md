# 12788. Pets and their people (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetLove.cs`, checks in `PetLoveChecks.cs`. No tuning file changes, nothing new in a save, nobody is teleported. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petcompany` | on | 126030-126037: own follows of the game's length (off) / shaped (on) / errors / ended beside a person who stays / lay-downs ordered / begging held / failed walks noted / offers held back |
| `petwelcome` | on | 126040-126046: greetings missed or given to a busy pet (off) / greetings added (on) / errors / whinnies / busy pets left alone / arrivals / given up because the person did not get indoors |

The counters of offers held back count every time a pet searches, so they are higher than the number of follows.

## What happens

- **Following** (`Sim.PetFollowSimAround`): a pet's own idea to walk along with somebody lasts 60 minutes, fills no need and is offered for everybody alike. The function for loyal dogs hangs on another order (`PetFollow`), which free will never picks, and it would raise every person alike while the favourite is on the lot. When the person sits down to read, the pet stands beside the chair until the hour is over, and then may begin again. With a low need it makes its sounds every ten minutes, and orders the next answer from the person as soon as the last one is over.
- **Coming home** (`Sim.RunPetGreetBehavior`): the game passes over every pet that is outdoors. It does not ask whether the others sleep or eat, and its order is almost as strong as one of the player, so it ends both. Horses are not in the tuning of the greeting at all.

## Which ways home the game greets at all

`RunPetGreetBehavior` runs on every change to the home lot, and then looks at the order the person is carrying out:

| Way home | Greeted by the game |
|---|---|
| Go Home, also after work, school, parties and outings, on foot, by car or by bicycle (all end in the same order `GoHome`) | pets indoors are called to the front door, when there is one. They are glad only on homes where the middle of the lot, at ground height, lies in a room: the greeting asks the room of her order's target, and for Go Home that is the lot itself. On other homes it ends without joy as long as Go Home runs (nobody has counted how many homes that is) |
| Go Here or Go Here With, to a place in a room of the house, through a door | yes |
| Go Here to a place in the garden | no |
| Any other order at home: a click on the fridge, the bed or the mailbox while she is away, riding home | no |
| People who are not in the played family | no |

`petwelcome` covers all these ways for the played family, as long as the person gets indoors: we wait while she is on her way, then 10 minutes more, 40 at most. An earlier long run counted 9 finished greetings in 64 days. Counter 126045 now counts the arrivals, so greetings per arrival can be read from the next one.

## The fix

`petcompany` (only the pet's own idea; a follow the player ordered keeps the game's length and its end):

- Whom: the favourite person counts double, the family as before, others 0.3. A loyal dog's favourite counts five times, the game's own number for loyal dogs (`kLoyalDogPetFollowScoringMultiplier`). The favourite is looked up once a day, since the game answers with a random one when several are liked alike. This is a scoring function in memory on the order's own tuning; a function that is there already is kept and multiplied.
- How long: 20 minutes, 30 for loyal and friendly pets, 8 for shy and independent ones.
- Pause: no new follow for 3 hours, 1 hour for a loyal or a hungry pet. The game gives up after three failed walks in a row; that now really ends the follow, and the pet does not follow that person for 2 hours.
- Begging: the sounds once per follow. The follow ends after the person's answer, with hunger after the second one, because the bowl is filled first and the pet is called to it next.
- End: when the person has stayed within 1.5 m for 5 minutes and the pet is in the same room within 3 m, the follow ends as done. Dogs and cats then lie down there (`LayDownHere`, free-will priority), unless hunger, bladder or energy is below -20, a door is within 1.5 m or another order waits. Horses just end.

`petwelcome` (played family, own home):

- Who greets stays the game's rule: its list of traits and its draw, never shy or independent pets.
- A pet that sleeps, eats, drinks, relieves itself, is ridden, is busy with somebody or has an order of the player is left alone, also by the game's own greeting.
- At most two dogs or cats per arrival, those that like the person most, and each greets the same person once in 6 hours.
- The ones the game gives no order get the same greeting (`PetGreetSim`) when the person is indoors. Before that the game drops the joy. On homes where the game's own order would end without joy (see the table) nobody gets that order, and all chosen pets are sent this way. We look once a minute. Looks while she is still on her way in do not count; we give up after 10 others, or 40 altogether. This greeting stands just above free will, so every order of the player goes first.
- One horse or foal within 25 m that likes her (50 or more) whinnies where it stands, unless it is ridden or in a stall.

Notes are kept in memory only. After loading, a pet may greet or follow again at once.

Together with other fixes: `littledoggreet` (docs/2038) swaps the same `RunPetGreetBehavior`, but acts only for visitors. Either order works; `ApplyPetLove` stands after `ApplyPetFix`. `smallways` (docs/12784) swaps the same loop of the follow and works in either order. A lying pet keeps lying for about an hour by the game's own rule, which these switches do not change.

Not covered:

- The ten minutes of walking along after a greeting are the game's and another order (`PetFollow`); they are not shortened.
- Greetings of visitors by the animals of a house.
- The one begging while the person is busy with an order of the player: then only the sounds are made, as in the game.

## Test

`petcompany-force` and `petwelcome-force`, in Sunset Valley with Pets. Each makes its own Sims, puts them into the played family for the time of the test and takes them away again.

- `petcompany-force` asks the scoring function for a favourite and a second woman, for a playful and for a loyal dog, reads the length of a follow the player ordered and of the dog's own, lets a hungry dog beg once, and then watches a follow beside a woman who stays where she is, outdoors and away from doors (no pet lies down by a door).
- `petwelcome-force` puts the woman on the road and gives her the game's order to go home. One dog and the horse are outdoors, a second dog is awake behind the front door, and the cat sleeps there (simulated: the flag). With the switch on she comes home a second time.
- Not tested in game: the failed walk, the follow of a cat or a horse, the limit of two greeters, and ways home other than Go Home.

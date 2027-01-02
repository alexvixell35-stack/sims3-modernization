# 12788. Pets and their people (2027-01-02)

Status: first game run on 2 January 2027 (run multi-29d, Sunset Valley), NOT PASSED yet; repaired after it, not yet run again. See "First game run" below. Source `mods/ts3fixes/src/PetLove.cs`, checks in `PetLoveChecks.cs`. No tuning file changes, nothing new in a save, nobody is teleported. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petcompany` | on | 126030-126037: own follows of the game's length (off) / shaped (on) / errors / ended beside a person who stays / lay-downs ordered / begging held / failed walks noted / offers held back |
| `petwelcome` | on | 126040-126046: greetings missed or given to a busy pet (off) / greetings added that began (on) / errors / whinnies / busy pets left alone / arrivals / given up, because the person did not get indoors or no greeting began in the looks after that |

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
- The ones the game gives no order get the same greeting (`PetGreetSim`) when the person is indoors. Before that the game drops the joy. On homes where the game's own order would end without joy (see the table) nobody gets that order, and all chosen pets are sent this way. We look once a minute. A queue takes an order without testing it; the test and the route plan come when its turn is there, and an order that fails them is gone without a word. So a pet is noted as having greeted only when its greeting has begun, and a chosen pet that is busy, or whose greeting was dropped, the game's own or ours, is asked again, at up to five looks with her indoors. A greeting the player takes away is not repeated. Looks while she is still on her way in do not count; we give up after 10 others, or 40 altogether. This greeting stands just above free will, so every order of the player goes first.
- Our greeting stays marked as the pet's own idea, so the game also asks whether the pet may be in that room. The game's own order skips that question, but it would count as an order of the player for everything that leaves such orders alone, and so would the walking along after it.
- One horse or foal within 25 m that likes her (50 or more) whinnies where it stands, unless it is ridden, in a stall, or whinnied a short while ago (the game's own test). It is noted when the order is given, as it does not have to walk.

Notes are kept in memory only. After loading, a pet may greet or follow again at once.

Together with other fixes: `littledoggreet` (docs/2038) swaps the same `RunPetGreetBehavior`, but acts only for visitors. Either order works; `ApplyPetLove` stands after `ApplyPetFix`. `smallways` (docs/12784) swaps the same loop of the follow and works in either order. A lying pet keeps lying for about an hour by the game's own rule, which these switches do not change.

Not covered:

- The ten minutes of walking along after a greeting are the game's and another order (`PetFollow`); they are not shortened.
- Greetings of visitors by the animals of a house.
- The one begging while the person is busy with an order of the player: then only the sounds are made, as in the game.

## Test

`petcompany-force` and `petwelcome-force`, in Sunset Valley with Pets. Each makes its own Sims, puts them into the played family for the time of the test and takes them away again.

- `petcompany-force` asks the scoring function for a favourite and a second woman, for a playful and for a loyal dog, reads the length of a follow the player ordered and of the dog's own, lets a hungry dog beg once, and then watches a follow beside a woman who stays where she is, outdoors and away from doors (no pet lies down by a door).
- `petwelcome-force` puts the woman on the road and gives her the game's order to go home. One dog and the horse are outdoors, a second dog is awake behind the front door, and the cat sleeps there (simulated: the flag). The pets get a minute to settle after they are put there, and the dog outdoors has to be free when the woman sets off; otherwise the answer is SETUP. With the switch on she comes home a second time.
- Not tested in game: the failed walk, the follow of a cat or a horse, the limit of two greeters, and ways home other than Go Home.

## First game run

2 January 2027, run multi-29d, in Sunset Valley, together with other checks in one game.

| Check | Switch | Answer |
|---|---|---|
| `petwelcome-force` | off | BROKEN, as expected: the dog and the horse outdoors take no notice, the sleeping cat is called |
| `petwelcome-force` | on | WRONG: the horse whinnied, the sleeping cat was left alone, the dog indoors greeted and was glad, but the dog outdoors did not greet, and somebody was greeted at the second arrival soon after |
| `petcompany-force` | off | SETUP: the dog's own follow order never began, so the follow could not be watched |
| `petcompany-force` | on | not run, the check had stopped before |

What is known and what is a guess:

- The limit of two greeters is almost certainly not the cause (by code): the two test dogs fit into it, the cat slept, the horse is not counted, and another pet of the home would push a test dog out only if it liked the woman more than 80. The check now prints how many other pets the home has.
- Proven by code, two holes, both repaired. A chosen pet was asked only once, at the first look with the woman indoors; when it was busy at that moment, its greeting was lost. And a greeting was noted for six hours as soon as it was in the queue, although the game tests the order and plans the route only later; when one of these failed, the pet was never asked again.
- Not known: whether one of these holes is what happened to the dog outdoors. The repair may not be for the cause of this run.
- From the log: in the whole part with the switch on there is no start of a walk for the dog outdoors, neither at the first nor at the second arrival. The other greetings that walked have such a line. So at the second arrival either the check ended before the walk began, or the greeting was queued and then dropped.
- First candidate, busy: a pet that was sent was noted and not sent again, so a second greeting by this dog fits a dog that was never sent the first time. But with the switch off, the same set-up counted two missed or wrong greetings (126040=2), which fits one for the sleeping cat and one for this dog, free and chosen. That makes "already busy on arrival" less likely, without ruling it out. If it was busy on arrival, it is not chosen, as intended, and the repair does not help.
- Second candidate, queued but dropped at its start (room test, another test, or no route). If the reason lasts, asking five times does not help and the check will still say WRONG.
- The old answer did not say who was greeting the second time; it could also have been the horse. The check now says it.
- The follow order was accepted and did not begin within five minutes. Why is not known. Both the dog and the woman had just been put in their places, and the woman still moved 0.4 m. The check now waits a minute, takes away what they have been given to do, and waits until neither walks. Whether that is enough is open: `petcompany-force` may answer SETUP again, then with a reason.

Both checks now print what decides it: the orders, posture and room of the dog, the name of the game's test result, and whether its own order was refused, dropped or kept waiting. For the arrival they print the changes in what the dog outdoors does and whether it counts as free; once the woman is indoors, the result of the greeting's test (as the pet's own idea and as the game orders it), whether the dog may be in her room, and the result of the route plan; then the counters, the greetings dropped before they began and why, and who greeted the second time. What counts as FIXED or BROKEN is unchanged.

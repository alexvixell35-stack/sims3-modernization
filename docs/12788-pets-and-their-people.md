# 12788. Pets and their people (2027-01-02)

Status: five game runs on 2 January 2027 in Sunset Valley. `petcompany-force` PASSED (run multi-29e) and `petwelcome-force` PASSED (run multi-29l), both with the switch off and on. Source `mods/ts3fixes/src/PetLove.cs`, checks in `PetLoveChecks.cs`. No tuning file changes, nothing new in a save, nobody is teleported. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petcompany` | on | 126030-126037: own follows of the game's length (off) / shaped (on) / errors / ended beside a person who stays / lay-downs ordered / begging held / failed walks noted / offers held back |
| `petwelcome` | on | 126040-126047: greetings missed or given to a busy pet (off) / greetings added that began (on) / errors / whinnies / busy pets left alone / arrivals / given up, because the person did not get indoors or the pet stayed busy or was not glad in five greetings of ours / our greetings that ended without joy and are asked again |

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
- The ones the game gives no order get the same greeting (`PetGreetSim`) when the person is indoors. Before that the game drops the joy. On homes where the game's own order would end without joy (see the table) nobody gets that order, and all chosen pets are sent this way. We look once a minute. The route is planned only when the order's turn comes, and an order that fails there is gone without a word. So a pet is noted as having greeted only when the game's greeting has begun, or at the joy of ours. A chosen pet whose greeting was dropped (the game's own or ours), or whose greeting by us ended without joy, is asked again, until five greetings of ours have ended that way. A chosen pet that is busy is waited for, at up to 15 looks. A greeting the player takes away is not repeated. Looks while she is still on her way in do not count; nothing new is sent after 10 others, or 40 altogether, or 40 with her indoors. A greeting of ours that runs then is still watched to its end, because only then is the joy asked about the place of the pet. This greeting stands above free will and above every talk that somebody begins with the pet of their own accord, and below every order of the player. A pet that somebody is about to talk to is not sent.
- Our greeting is glad only beside her: in the same room and within 5 m. The game asks before the joy only about the person, so a pet whose walk was broken off would be glad where it happens to stand, also outside behind the wall. Now it ends without joy and the pet is asked again.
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
- `petwelcome-force` puts the woman on the road and gives her the game's order to go home. One dog and the horse are outdoors, a second dog is awake behind the front door, and the cat sleeps there (simulated: the flag). The dog and the horse are put at least 4 m from every end of the stairs, and the horse at least 6 m from the dog and 3 m from its way to the stairs and the front door. The pets get a minute to settle after that. The answer is SETUP when an animal stands at the stairs then, or when one of the two dogs is not free when the woman sets off. With the switch on she comes home a second time. The watch ends 15 minutes after she is indoors, but a greeting still under way then, or one the fix will ask for again, is watched to its end, 30 minutes more at most. FIXED needs the joy of the dog outdoors to begin beside her. SETUP, not WRONG, when that dog was never sent because somebody talked to it as she came home, or all the time she was indoors. The second arrival counts only when the fix was told of it and both dogs were free as she came onto the lot; otherwise the answer is SETUP, because a busy dog is passed over before the six hours are asked. Before the second arrival the check ends what the dogs and the horse are doing, also the walking along that the game orders after the joy.
- Not tested in game: the failed walk, the follow of a cat or a horse, the limit of two greeters, and ways home other than Go Home.

## Third game run

2 January 2027, run multi-29f, in Sunset Valley, together with other checks in one game.

| Check | Switch | Answer |
|---|---|---|
| `petwelcome-force` | off | BROKEN, as expected |
| `petwelcome-force` | on | WRONG: the dog outdoors greets her but "is glad False". The horse whinnied, the sleeping cat was left alone, the dog indoors greeted and was glad, nobody greeted at the second arrival |

Proven by the log and the code:

- The dog's greeting was ours. It began about a minute after the woman was indoors and walked. 5 minutes into it somebody of the home wanted to talk to the dog, and the dog got its part of the talk (`SocialInteractionB`) into its queue. Who it was the log does not say.
- The game raises that part to `NonCriticalNPCBehavior` (`SocialInteraction.CreateSocialB`). Our greeting had `Autonomous`, one step lower, and the queue cancels what ranks lower than an order behind it (`RemoveLowerPriorityInteractions`, exit reason `HigherPriorityNext`). Two minutes later the dog no longer walked. It was in room 0, outdoors, from the start of the greeting to its end. She was in the house all that time.
- The order to walk along, by which the check knows the joy, was refused for the same reason: `AddNextIfPossible` takes it only when it ranks above the next order in the queue, and that was the talk.
- The game asks before the joy only about the person. After the walk was broken off the greeting lasted 6 more minutes.

So the check was right that the greeting was not a good one. Most likely, but not shown by the log: in those 6 minutes the dog played its joy outdoors, with the wall between them, and then did not follow her. The exit reason itself was not printed either; it follows from the code and the order of events.

Repaired in the fix:

- Our greeting now has `NonCriticalNPCBehavior` with the highest value there is. The level alone is not enough: `CreateSocialB` keeps the score of the talk as its value, the queue compares values when the levels are equal, and scores of 9.8 and 19.6 were seen for other ideas of a pet's own. (A first repair with value 1, never run, would have failed there.) A talk somebody begins of their own accord no longer stops the greeting, and the walking along is accepted in front of the talk, which waits meanwhile or gives up, as with the game's own greeting indoors. Orders of the player still go first. The score of the talk in this run is not known; the answer printed only the level.
- The joy only beside her, and the pet is asked again when its greeting ended without joy (see "The fix").
- Waiting for a busy pet no longer uses up the five tries, and a greeting of ours that still runs is no longer forgotten when the looks are over.

Repaired in the check; nothing that was WRONG becomes FIXED by it:

- FIXED also needs the joy of the dog outdoors to begin beside her.
- The places of the dog and the horse keep clear of the stairs (see "Test").
- SETUP instead of a verdict when the fix was not told of the second arrival, when a dog was busy at that moment, or when the dog outdoors was never sent because of somebody's talk.
- The watch also waits for a greeting that will be asked for again, and goes by the game's clock (its minutes were counted by hand and a fifth too short: 17 counted, 13.7 real).
- The changes now show the value of each order, where the dog and the horse are, how far the dog is from her, its exit reason, and who stands at the stairs while it walks. A long walk is noted every 2 minutes.

The second arrival went as intended in its answer (nobody greeted), but in this run that says little: the dog outdoors was spoken to again when the woman was indoors, and may have been left alone for that reason.

Open:

- The repaired fix has not run in the game.
- Why the dog was still outdoors after almost 7 minutes of walking, 5 of them undisturbed.
  - Proven by the log: just as the woman came in, and again in the second round, a Sim or an animal blocked one of the two lanes at the foot of the stairs to the front door, 2 m from the dog. With the switch off and in run multi-29e both lanes were free. The dog stood at 1221.0, 1196.6 before its greeting and at 1220.8, 1197.1 in the second round, so it ended up no nearer to the door.
  - Guess: it was the horse. The check put the dog and the horse one after the other at the nearest free places in front of the door and did not look at the stairs. The log does not name who stood there, and the second lane was free, so this alone may not explain it.

## Second game run

2 January 2027, afternoon, run multi-29e, in Sunset Valley, together with other checks in one game.

| Check | Switch | Answer |
|---|---|---|
| `petcompany-force` | off | BROKEN, as expected: both women count alike, the dog may beg again after 10 minutes and still stands there |
| `petcompany-force` | on | FIXED: the favourite counts double (five times for a loyal dog), 20 minutes, one begging, the dog lies down beside her, the next follow has to wait. Two follows shaped, no errors |
| `petwelcome-force` | off | BROKEN, as expected |
| `petwelcome-force` | on | SETUP, no verdict: "second time: Dot has orders that do not end, the first PetFollow" |

Proven by the log and the code, for the last line:

- The dog outdoors did greet this time. Its greeting was ours (the pet's own idea, priority 1) and ran for 16.4 minutes.
- The check stopped that greeting. Its watch ended 15 minutes after the woman was indoors, while the greeting was still running, and it then took the dog's orders away. The log says so: the greeting ended as cancelled and the next order was `PetFollow`.
- The game's question before the joy (`ShouldCancelInteraction`) looks only at the woman, not at the dog. Our greeting has no door to wait at, where a cancelled dog would stop. So a greeting whose dog is cancelled at any time after the route plan, walk included, still goes on to the joy and orders the follow. The check had asked only once for the orders to end, waited 10 minutes, and gave up.
- How far the greeting was when it was stopped, still walking or already in its joy, the log does not say. Its end reason "Finished" shows only that the dog had come close to the woman at some point. The repair covers both.
- The check knows the joy by the follow ordered after it, and had not seen that yet when it stopped watching. Had it only ended the follow, the answer would have been WRONG with "is glad False", because of the short watch and not because of the fix.

Repaired, in the check only: the watch goes on until a greeting under way has ended, orders are taken away again until none is left, and a SETUP answer prints the whole result of the first arrival. It also prints how long it watched, and when, how far from the woman and in which room the dog had its joy behind it. What counts as FIXED or BROKEN is unchanged; only the time to watch is longer.

Not known: why the dog outdoors greeted in this run and not in the first. The repair of the two holes named below fits, but the lines that would show it were not printed. Also open: when the woman had just come in, one route plan for the dog failed at the front door. That was most likely the check's own trial plan, since the dog had no order then. The greeting began shortly after.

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
- Not known: whether one of these holes is what happened to the dog outdoors. The repair may not be for the cause of this run. (In the second run the dog did greet.)
- Corrected after the third run: that the log has no start of a walk for the dog outdoors proves nothing. Those lines are written only for orders that are not a Sim's own idea (`RouteFailLog.cs`), and our greeting is marked as the pet's own idea. The game's own greetings have them.
- First candidate, busy: a pet that was sent was noted and not sent again, so a second greeting by this dog fits a dog that was never sent the first time. But with the switch off, the same set-up counted two missed or wrong greetings (126040=2), which fits one for the sleeping cat and one for this dog, free and chosen. That makes "already busy on arrival" less likely, without ruling it out. If it was busy on arrival, it is not chosen, as intended, and the repair does not help.
- Second candidate, queued but dropped at its start (room test, another test, or no route). If the reason lasts, asking five times does not help and the check will still say WRONG.
- The old answer did not say who was greeting the second time; it could also have been the horse. The check now says it.
- The follow order was accepted and did not begin within five minutes. Why is not known. Both the dog and the woman had just been put in their places, and the woman still moved 0.4 m. The check now waits a minute, takes away what they have been given to do, and waits until neither walks. In the second run that was enough.

Both checks now print what decides it: the orders, posture and room of the dog, the name of the game's test result, and whether its own order was refused, dropped or kept waiting. For the arrival they print the changes in what the dog outdoors does and whether it counts as free; once the woman is indoors, the result of the greeting's test (as the pet's own idea and as the game orders it), whether the dog may be in her room, and the result of the route plan; then the counters, the greetings dropped before they began and why, and who greeted the second time. What counts as FIXED or BROKEN is unchanged.

## Fourth game run

2 January 2027, run multi-29j. `petwelcome-force` gave no verdict (SETUP) before the switch was on: the stricter places put the dog or the horse into the fenced yard of the house. Such a yard is outdoors but has a room number. The game's own round greets from there by itself (it leaves out pets in room 0 only), so it is no place to show the fault. The check now wants room 0 for outdoors and a room under a roof for indoors, and looks at more places. The same mix-up was in the fix at one place: a pet in a fenced yard that does not like her was not left alone. Corrected, built, not yet run.

## Fifth game run

2 January 2027, run multi-29l. `petwelcome-force` PASSED.

| | Off | On |
|---|---|---|
| Dog outdoors | takes no notice | walks in, greets her, glad 1.9 m from her in the same room |
| Dog indoors, awake | greets, glad | greets, glad |
| Horse | silent | whinnies |
| Sleeping cat | called | left asleep |
| Comes home again soon after | not tried | nobody greets again |

Counters with the switch on: done 1, errors 0. The dog needed about 9 sim-minutes for the 9 to 10 m with the stairs, with nothing in its way. So the almost 7 minutes of the third run were the normal pace of a small dog and need no other cause.

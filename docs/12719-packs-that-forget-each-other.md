# 12719. Packs that forget each other (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a and multi-02a). Sources `mods/ts3fixes/src/RightSims.cs` and `RightSimsChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `stakeouthuman` | on | 123620-123622: stakeouts with an animal (off) / with the animals left out (on) / errors |
| `dreampodrest` | on | 123630-123632: refusals of Well Rested plus mornings with something due (off) / Well Rested given plus such mornings served (on) / errors. Due means sore muscles to come, or a moodlet whose trait and hours are there; its chance still decides |
| `broomfriend` | on | 123640-123642: times nobody asked about friends (off) / asked (on) / errors |
| `notentmonster` | on | 123650-123652: tents, igloos and upper beds with monsters (off) / without (on) / errors |

## What happens

- **Stakeout of a private investigator** (`PrivateEyeInteractions.Stakeout.InitiateCrimeToWitness`, Ambitions and Pets). The two who meet for something shady are drawn from `Household.AllSimsLivingInWorld`, which has the pets too. The only test is the age, and a grown cat, dog or horse passes it. In a case the one drawn is kept as the suspect of the next steps.
- **Dream pod** (`BedDreamPod.DreamPodSleep`, Into the Future). `BuffWellRested.ShouldAdd` wants an order marked `ISleeping`. `BedSleep` has the mark, `DreamPodSleep` does not, so Energy reaches 100 without Well Rested. `BedSleep.Run` ends with `GrantBuffsAfterSleeping`: the morning moodlets of Lucky, Unlucky, Grumpy and Unstable Sims, and the sore muscles of a workout. The pod never calls it. `BedSleep` refuses the pod, so every sleep in it, with or without a dream, goes through `DreamPodSleep`.
- **Friends after school** (`School.PickUpYoungsters`, Supernatural). A pupil who carries a vehicle is sent home with it and is not asked about friends. Every witch from child age on carries a hidden broom, which counts as one.
- **Check for Monsters** (`CheckForMonsters.TypeIsRestricted`, Supernatural with tents or the igloo). The list of beds without monsters names `Tent` and compares with `==`. `Tent` is only the common base of the real tents, so no tent is ever left out. The igloo came later and is not in the list. The lines just above in `Bed.OnStartup` leave out both with `is`.

## The fix

- `stakeouthuman`: while the game draws the two, the list of residents has people only. A Sim the case asks for and its rule about jobs stay as they are. With nobody left the game's own "no candidate" follows, which `privateeyecase` turns into a failed stakeout.
- `dreampodrest`: the order in the pod counts for Well Rested, with the strength of this bed. The morning part runs once, at the place where a bed has it: right before the question about the mood swing of a teen. The hours, chances and traits are those of `BedSleep`.
- `broomfriend`: a witch who carries only the hidden broom is asked once a day, as the others are. With a guest both take the bus; with an invitation she goes along. On a day without either she flies home as before. A broom or bicycle one can see is the player's choice and keeps its effect, and so does a ride home that was already in her queue. Nothing changes with a club, detention or while grounded.
- `notentmonster`: tents, the igloo and upper beds are never offered for the search, and a Sim who was frightened by one before may sleep there again.

Not covered: the fairy house, the treehouse, the sarcophagus and the altar give no morning moodlets either. Whether that is meant was not looked into. A case that has already kept an animal as its suspect stays as it is.

## Test

`stakeouthuman-force`, `dreampodrest-force`, `broomfriend-force` and `notentmonster-force`. The dream pod test is a real sleep from Energy 90 until the Sim wakes; a sleep that ends below Energy 93 counts for nothing and is started again. The others call the game's own code. In the one for the witch a pupil and a classmate count as being on a lot away from home for that step, because the game refuses a ride home to a Sim who is at home; a brother or sister is not asked. Vehicles, lots and school fields are put back afterwards; the two pupils stay acquainted. The test game is never saved.

## Result (2027-01-01, run multi-05a, the last three multi-02a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `dreampodrest` | After a full sleep in the pod: no Well Rested, no Feeling Lucky, sore muscles still to come | Well Rested with the strength of the pod, Feeling Lucky and sore muscles |
| `stakeouthuman` | 100 stakeouts: an animal is among the two | No animal. Always two to watch |
| `broomfriend` | A witch with the hidden broom gets no friend | She brings a friend and takes the bus. With a broom and a bicycle of her own she rides home in both |
| `notentmonster` | Monsters under a tent and an igloo, and the tent is greyed out for a child who was afraid of it | None, and the child can sleep there. Under a bed they stay |

Forced: the Sim really slept in the pod, with the chance for the lucky moodlet set to 100 %. For the others the game's own code was called.

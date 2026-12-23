# 12282: births, and rubbish a pet did not eat

2026-12-23. Read in EA's decompiled code, built, not yet run in game. Code: `mods/ts3fixes/src/Births.cs`. All three switches are ON by default (EA bug fixes). Counters are would / fixed / errors. No tuning value changes.

## birthleftfollower (116093-116095)

- **Cause:** `TakeToHospital` and `GoToHospital` put a companion on the followers list of the mother's birth order. Nothing takes him off again when his order is cancelled or he never arrives. At the birth `HaveBabyHospital.InRabbitHole` hands one newborn to the mother and one to each teen or older on the list with a free hand, wherever he is, and `AfterExitingRabbitHole` takes the list along on the way home.
- **Second case, same list:** a companion who is in the hospital, lives elsewhere and likes the mother less than `kLikingToGoHomeWithMother` is left behind by EA, with a newborn in his arms.
- **Fix:** before EA's `PregnancyComplete`, everybody from child age up is taken off the list who is not on the hospital's lot, or is on his way out (his order for this birth was called off, or has run and he is outside again). Who is inside, at the door or walking in on the lot stays on it. So does a companion who came with the mother when the baby was already due: EA's order for him then fails its own test at the door, and he stands there with her. After it, and only with two or more babies, companions EA will not take home are taken off too; they still get the moodlet. Who is still travelling through the town when the baby comes is taken off (EA would put a baby into his arms on the road). If he arrives while the mother is still inside, EA's own code puts him on the list again.
- **No baby gets lost:** EA compares the number of babies with the number of carriers. With enough carriers each holds one. With fewer, EA puts **all** babies, not only the second, into one baby basket in the mother's arms; she goes home, goes inside, puts the basket down and takes the babies out one by one. So with twins and nobody else there, both come home in the mother's basket.
- **What changes besides:** a companion who is not there no longer gets the moodlet as a follower. The father still gets his, as the father.

## pregdadback (116096-116098)

- **Cause:** `Pregnancy.Continue` looks for the father's body when the mother's is made. In a household that moves in, bodies are made in list order; if she comes first, `mDad` stays null and is saved so. EA's repair `CheckForDad` is called only when two pregnancies are merged.
- **Fix:** before each hourly step of a pregnancy (Sims and pets), if the father is not known or his body is gone and the Sim with his id has a body, EA's `CheckForDad` runs. For a visible pregnancy he also gets the talk topic `Continue` would have given him.
- **Old saves:** healed within an hour of the game, if the child is not born yet. A birth that is already due when the mother's body is made runs before the next hourly step and is not healed.
- **Never the wrong Sim:** the id is the one EA enters as the father in the family tree. On a move EA translates it to the new id, or sets it to 0 when the father was not in the household. With 0 nothing is done. EA's own conditions stay (male, young adult or older). A dead father is left alone, also when his ghost is out for the night; a playable ghost counts. A father who has left town has no body here: nothing is done.
- **Fathers left out by EA:** a pregnancy started without a father has the id 0 and stays as it is. A father who had no body when the child was conceived has his id; EA already uses it for the genes and the family tree, and now he is also told, gets the moodlet and may take the mother to the hospital once he has a body.
- **Cost:** one comparison per pregnancy and hour. The search through the town's Sims runs only for a pregnancy whose father has an id and is not known.

## trasheatcancel (116099-116101)

- **Cause:** `PetBaseInteraction.Run` calls `PostInteractionRun` whatever its loop returned. A pet stopped at once has eaten one size of the pile and gets the 65 % nausea roll.
- **Fix:** the start of the loop is noted. EA's own test at the end of `DoTimedLoop` (more than the tuned `kMinutesToRunInteraction` since the start, 10 in the shipped tuning) is asked again; when the time was not over, EA's `PostInteractionRun` is left out: the pile keeps its size and stays on the ground, no nausea roll. A pet stopped after the time, during the last movement, has eaten. A meal EA itself ends early (`Finished`) counts as eaten, as before.
- No number of our own: the minutes are the order's, the sum is EA's.
- `catstealshare` (#1947) works on `StealFoodPet` and the platters. No method is shared; both stack in any order.

## Works with

- simler90's core replaces `CreateNewborns` and `PregnancyComplete`. The installed body always runs; the list is only corrected around it.
- `birthroute` (docs/558) hooks `HaveTheBaby`, `Cleanup` and `AfterExitingRabbitHole`: other methods.
- The `deadrefs` sweep (docs/205) handles a destroyed father only.

## Decided, no switch

The father may order the hospital again at the next contraction after the player has cancelled it (`ReactToContraction`). That is EA's design; the order can be cancelled each time.

## Same pattern elsewhere (read, not built)

- **Baby from the hospital's machine** (`Hospital.CreateBabyWith.AfterExitingRabbitHole`, the future world): the partner stays on the list when she is called off before she enters, and is taken home with the other one. No baby is involved: EA makes it only when both were inside. Not the same lines: there is no point before the list is read except EA's whole method.
- **Restaurant** (`RestaurantInteraction.LoopCallback`): every guest on the list is fed each step, also one who is still on the way or has left. The bill and the relationship gain do ask whether he is eating there. The class is generic, one body for each kind of order, so it needs its own hooks.
- **Wedding:** the audience list keeps guests, but the steps ask `IsAudienceMemberValid...` before an order. Fine.
- **Funeral:** only gives a talk topic to the guest list. Fine.
- **Field trip:** students who are not at the start are taken off. Fine.
- **Prom:** participants are only taken off when they are deleted; the date pick can choose one who is not there. Only read in part.
- **Graduation:** not followed to its end.

## Test

Repros `birthleftfollower-force`, `pregdadback-force`, `trasheatcancel-force` (queues `force-<switch>-1223`), save test `pregdadback-save` (queue `pregdadback-save-1223`). Expected: off BROKEN, on FIXED, errors 0. The waits are estimates. In the run of 2026-12-23 `birthleftfollower-force` was BROKEN with the switch off and had no baby in the second half: after the first birth the two like each other, EA then sends the father to the hospital too, and the repro waits until he is elsewhere. His liking is now put just under EA's gate for the test and put back after it (read in the code; not run since). In `birthleftfollower-force` the companion is put on the list when the mother is inside, because on the list before he would travel with her.

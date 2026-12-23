# 12282: births, and rubbish a pet did not eat

2026-12-23. Read in EA's decompiled code, built, not yet run in game. Code: `mods/ts3fixes/src/Births.cs`. All three switches are ON by default (EA bug fixes). Counters are would / fixed / errors. No tuning value changes.

## birthleftfollower (116093-116095)

- **Cause:** `TakeToHospital` and `GoToHospital` put a companion on the followers list of the mother's birth order. Nothing takes him off again when his order is cancelled or he never arrives. At the birth `HaveBabyHospital.InRabbitHole` hands one newborn to the mother and one to each teen or older on the list with a free hand, wherever he is, and `AfterExitingRabbitHole` takes the list along on the way home.
- **Second case, same list:** a companion who is in the hospital, lives elsewhere and likes the mother less than `kLikingToGoHomeWithMother` is left behind by EA, with a newborn in his arms.
- **Fix:** before EA's `PregnancyComplete`, everybody from child age up is taken off the list who does not have the order "Go to hospital" for this birth, is not inside, or has been called off. After it, and only with two or more babies, companions EA will not take home are taken off too; they still get the moodlet. A companion who arrives later puts himself on the list again, by EA's own code.
- **No baby gets lost:** EA compares the number of babies with the number of carriers. With enough carriers each holds one. With fewer, EA puts **all** babies, not only the second, into one baby basket in the mother's arms; she goes home, goes inside, puts the basket down and takes the babies out one by one. So with twins and nobody else there, both come home in the mother's basket.
- **What changes besides:** a companion who is not there no longer gets the moodlet as a follower. The father still gets his, as the father.

## pregdadback (116096-116098)

- **Cause:** `Pregnancy.Continue` looks for the father's body when the mother's is made. In a household that moves in, bodies are made in list order; if she comes first, `mDad` stays null and is saved so. EA's repair `CheckForDad` is called only when two pregnancies are merged.
- **Fix:** before each hourly step of a pregnancy (Sims and pets), if the father is not known or his body is gone and the Sim with his id has a body, EA's `CheckForDad` runs. For a visible pregnancy he also gets the talk topic `Continue` would have given him.
- **Old saves:** healed within an hour of the game, if the child is not born yet. A birth that is already due when the mother's body is made runs before the next hourly step and is not healed.
- **Never the wrong Sim:** the id is the one EA enters as the father in the family tree. On a move EA translates it to the new id, or sets it to 0 when the father was not in the household. With 0 nothing is done. EA's own conditions stay (male, young adult or older). A father in an urn is left alone.

## trasheatcancel (116099-116101)

- **Cause:** `PetBaseInteraction.Run` calls `PostInteractionRun` whatever its loop returned. A pet stopped at once has eaten one size of the pile and gets the 65 % nausea roll.
- **Fix:** the start of the loop is noted; when the shipped 10 minutes are not over, EA's `PostInteractionRun` is left out. A pet stopped after them, during the last movement, has eaten.
- **Our own number:** 0.1 minutes of tolerance for the rounding of the game clock.
- `catstealshare` (#1947) works on `StealFoodPet` and the platters. No method is shared; both stack in any order.

## Works with

- simler90's core replaces `CreateNewborns` and `PregnancyComplete`. The installed body always runs; the list is only corrected around it.
- `birthroute` (docs/558) hooks `HaveTheBaby`, `Cleanup` and `AfterExitingRabbitHole`: other methods.
- The `deadrefs` sweep (docs/205) handles a destroyed father only.

## Decided, no switch

The father may order the hospital again at the next contraction after the player has cancelled it (`ReactToContraction`). That is EA's design; the order can be cancelled each time.

## Same pattern elsewhere (read, not built)

- **Baby from the hospital's machine** (`Hospital.CreateBabyWith.AfterExitingRabbitHole`): the partner stays on the list when she is called off before she enters, and is taken home with the other one. No baby is involved. Another assembly and another order.
- **Restaurant** (`RestaurantInteraction.LoopCallback`): every guest on the list is fed each step, also one who is still on the way or has left. The bill and the relationship gain do ask whether he is eating there.
- **Wedding:** the audience list keeps guests, but the steps ask `IsAudienceMemberValid...` before an order. Fine.
- **Funeral:** only gives a talk topic to the guest list. Fine.
- **Field trip:** students who are not at the start are taken off. Fine.
- **Prom:** participants are only taken off when they are deleted; the date pick can choose one who is not there. Only read in part.
- **Graduation:** not followed to its end.

## Test

Repros `birthleftfollower-force`, `pregdadback-force`, `trasheatcancel-force` (queues `force-<switch>-1223`), save test `pregdadback-save` (queue `pregdadback-save-1223`). Expected: off BROKEN, on FIXED, errors 0. The waits are estimates.

# 12285: somebody called off stays on a list used later

2026-12-23. Read in EA's decompiled code, built, not yet run in game. Code: `mods/ts3fixes/src/CalledOff.cs`. Both switches are ON by default (EA bug fixes). Counters are would / fixed / errors. No tuning value, no price and no number of our own.

EA's buildings keep a followers list on the leader's order (`RabbitHoleInteraction.mSimFollowers`). It drops only Sims whose body is gone. Nobody is taken off when his own order ends. `birthleftfollower` (docs/12282, `fix/births1223`) is the same fault at a birth.

## babymachineleft (116163-116165)

- **Where:** `Hospital.CreateBabyWith`, the baby machine of the future world (shipped tuning: 240 minutes, 5000 Simoleons).
- **Cause:** `Run` puts the partner on the list before he has an order. If his order is called off before both are inside, `InRabbitHole` gives up: no baby, nothing paid. `AfterExitingRabbitHole` still greets everybody on the list on her home lot and hands the list to `GoHome`: he is walked home with her.
- **Second effect, same place:** `AfterExitingRabbitHole` first waits, without an end and deaf to a cancel, until the partner is in no building. If he was called off to go to work, she stands at the hospital until he leaves work.
- **Fix:** after EA's `InRabbitHole`, and only when no baby was made (`mBabyIsMade`), the partner is taken off the list when his order is no longer in his queue or is marked as cancelled. When it is gone, `mTargetDescription` is set to her own id, so that she does not wait for him. EA reads the field after that only for the friendship of a made baby and to cancel his order, which is gone.
- **Who takes part:** whoever still has the order in his queue: inside, at the door, walking or driving there, or with something else to do first. So when **she** is called off while he is on his way, or the DNA window is closed, he is taken home with her, as in EA's code. Whether EA meant that is not known; it is left alone.
- **No baby gets lost:** the switch does nothing once a baby is made. The baby goes on the list after that, by EA's own `AddFollower`, and is never looked at here.
- **Left alone:** when she is called off, EA also gives the partner an exit reason, even if he has long been doing something else. That interrupts him once.

## mealguestleft (116166-116168)

- **Where:** the restaurant buildings, `EatHere` and `GetDrinks` with others. The bistro tables are other code (#1949).
- **Cause:** `RestaurantInteraction.LoopCallback` feeds everybody on the list at each step, wherever he is. A guest whose order has ended (work, a reset, no way in, a more important order) is full at the end of the meal without having eaten.
- **Fix:** when a guest's order `EatInRestaurantWith` ends (`Cleanup`) while the host still eats (`DoneEating` false), he is taken off the host's list, and a child in his arms with him. An order that EA only interrupts and puts back (`ShouldReenque`) keeps him on it. The list is replaced, not changed, because EA gives out the orders in a loop over it.
- **Who stays a guest:** everybody whose order is still in his queue: still walking there, or busy with something before it. He is fed as EA does it, also from afar.
- **How often:** EA makes the guests' order not cancellable by the player, so the guest leaves through work, school, a reset, a failed route or an order of higher priority, not by a click on the queue.
- **Plate:** there is none; the meal in the building is only the hunger of the Sims.
- **Bill and moodlet, EA's code, not changed:** at the end `AddCostAndBuffsForOtherSims` asks each follower for `CurrentInteraction is EatInRestaurantWith`. Only such a guest gets the meal moodlet, full hunger and the friendship. The host pays for himself and for those of them who live in his household; guests of other households cost nothing. Discount Diner, owners and cooks pay less by `GetCostForSim`. A guest who left costs nothing, with the switch off and on.
- **What changes besides:** a guest who left this meal and eats with another host at its end is no longer counted here (EA would bill him twice). A host whose guests have all left and who cannot pay gets no "embarrassed" moodlet for company that is not there.

## Works with

- simler90's core changes none of the hooked methods (`docs/data/mod-method-diff.csv`). The installed body always runs.
- `RestaurantInteraction<T>` is a generic class, which our swap does not take. The hook on the guest's own order covers both meals and costs nothing per step.
- `CreateBabyWith.InRabbitHole` waits, so a save made inside holds our hook on the stack; `SavedStacks.cs` maps it back as for the other waiting hooks. The fields written are EA's own.
- #1949 (`reviewgroupmeal`) hooks `EatHere.InRabbitHole`: no method is shared.

## Repros

`babymachineleft-force`, `mealguestleft-force` (`ForceCalledOffHandlers.cs`). Each has a second Sim whose order still waits in his queue. He must stay on the list with the switch off and on; if not, the step fails with "control:".

- The baby machine is not run: EA's `InRabbitHole` is asked with an owner who is already called off. The walk home is not covered.
- The meal is one step of EA's `LoopCallback` with an order that nobody has queued. Bill and moodlet are not covered.

## Same pattern, looked at, not built

- **Prom:** the participants list is filled when a teen takes part. `OnCleanup` sends only those home who are still on the lot. The draw of a prom date from the list does not ask whether the teen is still there: he may have gone home. Only a chance, not followed further.
- **Not read:** graduation, boarding school pick-up, group outings, bachelor party, shared taxi and limo rides.

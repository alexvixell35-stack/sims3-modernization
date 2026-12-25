# 12408: watching at the arcade, family dinners

Status 2026-12-25: decompiled, built, NOT RUN. No tuning value changes.

## arcadewatch, arcadewatchhh (EA bug, both ON)

Code: `mods/ts3fixes/src/ArcadeWatch.cs`.

- EA has two scoring functions with one name, `WatchGameScoringFunction`: one for upright machines (`ArcadeMachineBase`), one for arcade tables (`CocktailTableArcadeMachine`). `Autonomy.FindAllScoringFunctions` stores them by the bare name, so the type listed last wins: the table's.
- For an upright machine the table's function answers 0. The score is multiplied by it, so nobody ever watches there by free will, although EA's data allow it. Arcade tables and orders work.
- Now the table's function hands an upright machine to that machine's own EA function (weight 0.5 to 1.75 in the shipped tuning, by the time already played).
- simler90's core: read in its dll, the table is listed after the upright machine there too (types 7607 and 8481), and the search is the same. So the table wins there as well. The repro prints the winner.
- Free will of played Sims: `arcadewatchhh`. The function is only used for free will, so orders are not affected.
- #2084 (`watchjoin`) lifts EA's cut to a fifth for watching an object in use, also for upright machines. It cannot lift a 0: without `arcadewatch` it does nothing there. The two do not touch the same method.
- The background autonomy worker does not run this function (`kSfAllow` in `AutShadow.cs`).

## familydinner (beyond EA, ON; homes of townspeople only)

Code: `mods/ts3fixes/src/FamilyDinner.cs`.

- EA: with more than one member or greeted guest at home, a Sim's own meal is made family-size (`Fridge_Have.Initialize`). At the end of cooking (`ServingContainerGroup.PushFollowUpEatOrPutDownAfterFinishedPreparation`) people are called only when the order said "and call to meal". Free will never says so: the cook eats alone, hungry members have to find the food by themselves.
- Now that cook uses EA's own Call To Meal, with our list instead of EA's. EA's list takes everybody: sleeping, full or busy.
- Who is called: members of the cook's own family, child or older, on the lot, with one of EA's three hunger moodlets (Hungry, Very Hungry, Starving: EA's own "hungry" in the same method), awake, not in a talk, no order or duty in the queue, not eating or cooking, not in their work or school hours. No guests.
- When not: the played household, a cook who is not at home, on service, or cancelled; a burnt or empty dish; a cook who was told to call (EA's call runs), to put the food away or only to put it down.
- EA's call gives the cook a plate as well, also when the cook is not hungry. The plate EA had queued for a hungry cook is taken out, or it would be the second.
- Called members leave what they do by free will, as with every call of EA's.
- Also for a family meal from the food replicator: the same method.
- Save: only EA's own orders in the queue. No number of ours.

Other PRs: #1437 (`mealcallgroup`) looks through every call of a cook who is not played when the call runs; both hold together, and a member who has fallen asleep meanwhile is taken out there. #1344 (`storecalltomeal`) knows the store's calls by their empty name; ours has EA's name. #1781 decides whether a family meal is made and which one. simler90's core changes only EA's own list (`GetCallToMealInteractionForEveryone`), which is not used here.

## Proof

Queue `npchome-1225`, both simulated:

- `arcadewatch-force`: machines that exist only in memory, EA's own list asked. Not shown: a Sim who walks over and watches.
- `familydinner-force`: a prepared family off the map, EA's end of cooking called, the cook's queue read. Not shown: members who walk to the food and eat.

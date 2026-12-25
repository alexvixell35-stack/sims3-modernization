# 12411: townspeople's birthdays and retirement

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/NpcLifeCourse.cs`. NPCs only; the played household keeps EA's rules. Both go beyond EA, no tuning value changes, no number of our own.

| Switch | EA | Now |
|---|---|---|
| `npcchildtrait` | `AgingManager.AssignNewTraitsAfterAgeUp`, birthday to child: with walking, talking or potty training learned, the new trait may be bad, neutral or good; with none of them only bad. | A town child who learned none draws from all three kinds, as EA lets an NPC teen with a C. |
| `retiredstay` | `GetJob+SimSearchContext.IsValid` takes any NPC of the right age without a job, also a retired one. `AcquireOccupation` then calls `RetirementKillPension`. | A retired elder is no candidate and keeps the pension. |

## npcchildtrait

- The three skills come only from being taught (`TeachToWalk`, `TeachToTalk`, `PottyChair`) and from the store's walker and playpen. All are interactions of Sims who are in the world. Homes nobody watches run no free will, and potty training is closed to free will in EA's tuning. `AssignRandomSkills` starts at Teen.
- So most town toddlers have none of the three. That is read, not counted: no log we have lists toddler skills.
- Every birthday of a Sim ends in `AgingState.AgeTransitionCompleted`, which calls the method above: `AgeUp` (cake, party, an NPC's own birthday at home) and `PreInstantiateSim` (an NPC who was not in the world). `AgeVacationWorldSims` ages people of other worlds and gives no trait at all.
- Hook: `AssignNewTrait`. "Bad only, no choice" for a child is asked for in this one case of EA. A toddler with any of the skills never gets there with these terms.
- Traits already given are not changed.

## retiredstay

- Who counts as retired: `RetiredCareer` is set and he is an elder, or a SimBot (EA lets those retire at any age). An ex-elder made young again may work.
- EA has no exception for poor households. Its one word on retired people is in `ChooseRandomCareer`: not the career he retired from. So EA does expect some of them to work again; the change is a choice, not a repair.
- simler90's core replaces `IsValid` and has its own rule for retired people. With it ours stands down (119896).
- `RhLiveGetJobHook` (`rhlive`) is on the same method. Both only say no, so the order doesn't matter.
- Story progression steers by the share of working elders. In a town whose jobless elders are all retired the share stays below EA's target.
- Not changed: EA may still hire a retired neighbour as boss (`Career.AddBoss`) or coworker (`Occupation.AddCoworker`) when nobody else is there. Taking them out would make EA create new households instead.

## Save

Nothing of ours is saved. A trait given at a birthday is an ordinary EA trait and stays when the switch is off.

## Counters

119891 npcchildtrait would (switch off), 119892 all kinds allowed, 119893 errors; 119894 retiredstay would (switch off), 119895 left in retirement, 119896 left to simler90's rule, 119897 errors; 119898-119920 spare.

## Tests

Queue `npclifecourse-1225`: `npcchildtrait-force`, `retiredstay-force`, both simulated in one command with a test Sim of their own.

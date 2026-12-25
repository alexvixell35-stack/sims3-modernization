# 12405: neighbours earn grades and pick a fitting career branch

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/NpcLife.cs`. NPCs only; nothing of the played family changes.

| Switch | Kind | EA | Now |
|---|---|---|---|
| `npcgrades` | beyond EA | `Career.UpdatePerformance` returns for an NPC, so every neighbour's child is a C pupil for life. | When an NPC pupil finishes a school day, EA's own formula is added up once for that day. |
| `npccareerbranch` | beyond EA | `Career.PromoteIfShould` tosses a coin for an NPC's branch. | The branch whose own skill he knows best; none or a tie: EA's coin. |

## Rules of npcgrades

- The metrics of EA's school level with a neutral mood, plus EA's bonuses for Ambitious, Schmoozer and Multitasker.
- Homework from EA's own speeds: Workaholic, Bookworm, Perfectionist, Multitasker, vampires, the Logic skill. EA has no school term for Genius or Rebellious, so they count nothing.
- Our one number: the time spent on homework, as long as a pupil at base speed needs for the 50 % EA rates as average (90 minutes).
- A day at or below zero changes nothing, so nobody gets a D or an F by this: EA punishes pupils for those.
- Calculated from the shipped values: Ambitious +12 a day for a child, +10 for a teen (an A after 8 or 9 school days); Workaholic or Bookworm about +11 and +7.
- Who reads the grade: the trait at the birthday, the days with an A, the Honor Student moodlet, the parents' topic, valedictorian, the diploma. EA's valedictorian is the pupil with the most days in a row with an A, so a neighbour can now beat a played pupil. A tie goes to the played one.

## Rules of npccareerbranch

- Only skills that ONE of the two branches asks for count. EA gives every NPC the skills of the levels before the fork, so comparing all skills would send every cop to the same branch.
- Art Appraiser has no such skill: always the coin.
- While EA's method runs, both entries of the level's list of next levels are the chosen branch; afterwards the list is as before, also after an error.

## Other fixes and mods

- simler90's core replaces neither `UpdatePerformance`, `PromoteIfShould` nor `FinishWorking`. It replaces `AddPerformance` (one more factor); the installed body runs, so the factor counts for NPC pupils.
- `spcareerskill` (#1567, docs/4006) changes `GetJob.ChooseRandomCareer`: which career a jobless NPC gets. `npccareerbranch` changes the later promotion. No shared code. Together: a career that fits, then a branch that fits.

## Not done

Neighbours asleep in bed when the player arrives at night. EA has no call that puts a Sim into a bed lying down: the posture comes from `EnterSleeping`, which walks to the bed side and plays the climbing-in animation.

## Save

`npcgrades` writes EA's own saved performance and count of days with an A; nothing of ours is stored. `npccareerbranch` writes nothing EA would not write.

## Tests

`npcgrades-force`, `npccareerbranch-force`, then alone `npcgrades-save` (save and load in one session), queue `npclife-1225`. SIMULATED: EA's `FinishWorking` and `PromoteSim` are called directly, the second on a job nobody holds that keeps only EA's choice of the branch. Not covered: a school day lived in town, the birthday, graduation, a promotion of a Sim with a job in town, the town after weeks.

# 12383. Neighbours who show who they are: old enemies, skills for new townspeople, birthday skills by trait (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/NpcPerson.cs`. The swaps always go in; the switches are read at each call. No tuning value changes. Code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `oldenemies` | on | 119031 / 119032 / 119033 | "Old Enemies" count as enemies in six places that know only "Enemy" (EA bug fix) |
| `npcskills` | on | 119034 / 119035 / 119036 | a grown-up EA makes for the town starts with a few skills (beyond an EA fault) |
| `npcbirthskill` | on | 119037 / 119038 / 119039 | the skill EA gives an NPC at a birthday fits his traits first (beyond an EA fault) |

119040-119060 are spare.

## What is EA's and what is our choice

- EA's: the list of 14 skills, how many and how high per birthday (shipped tuning), the draw itself (`AgingState.IncrementSkills` is called), the link from trait to skill.
- Ours: that a new grown-up gets those birthdays at all, that all of them up to his age are made up for in one go, and that fitting skills come first. No number of our own.
- The link from trait to skill is EA's skill bonus, read by calling EA's `TraitManager.AddTraitSkillGainModifiers` for each trait the Sim has, into an empty table; his real table is put back at once. Of EA's 14 skills that covers Artistic (Painting, Guitar, Writing), Charismatic, Genius (every skill EA files under "mental"), Green Thumb, Handy, Perceptive (Logic) and Virtuoso (Guitar). Brooding slows its skills down (0.9 in the shipped tuning) and Absent-Minded changes nothing (1), so neither counts. One line is read off EA's code by hand: Natural Cook has no bonus, but EA gives him the cooking book (`Sim.AddSkillBookForTrait`). A Sim without such a trait gets EA's blind draw.
- Not asked is what the Sim has booked (`GetSkillGainModifier`), as this fix did until its first game run (12-23, "would 0" for eight handy Sims): only `SimDescription.AddTrait` books a bonus. The traits of everybody EA makes for the town come from `TraitManager.AddElement`, which books none; it appears when the skill itself is added or, if he has nothing booked at all, at the next load.
- A horse that hates jumping is left out: `AddTraitSkillGainModifiers` books its malus with the wrong sign (+0.5 with the shipped 0.5; `Jumping.OnSkillAddition` subtracts it).

## oldenemies

- Cause: a relationship in the state Enemy turns into Old Enemies after 14 days. `Relationship.AreEnemies()` accepts both. Six places compare with Enemy alone: `TrashcanOutside.KnockOver` (may tip over the can of an enemy), `Sim.DeathReaction.Run` (fun and its own animation at an enemy's death), and four tests for watching a performance: `Sim.WatchTippablePerformance`, `PerformanceCareer.WatchPerformForTips`, `DJTurntable.WatchDJForTips`, `MusicalInstrument.WatchDefinition`.
- Fix: the tests ask EA's or the core mod's body first and add the second state. The death reaction decides in its middle, so the pair counts as Enemy while that one reaction runs and is put back afterwards. A save made in those minutes can keep "Enemy", which EA itself sets for such pairs too.
- The instruments' test is in a generic class our swap does not take. The hook sits on the last question it asks, `CelebrityManager.CanSocialize`, and only looks up the caller for a Sim at an instrument and an old enemy.
- Rare: only pairs that have been enemies for 14 days.

## npcskills

- Before: `Genetics.MakeSim` and the trait draw give no skill. Only a birthday does, so a Sim made as a grown-up has none.
- Who: young adults and older made by `SimUtils.SimCreationSpec.Instantiate(world, outfits)` (families moved in by story progression, roommates in the town, role Sims, tourists) and service Sims (`Service.SetRandomTraits`), once, right after they got their traits.
- Who not: a Sim made or moved in by the player, the active household, pets, robots, the Grim Reaper, children and teens, grown-up descendants made from two parents, roommates who move in with the player, everybody already in a save.
- How much: the birthdays to teen, young adult, adult and elder up to his age, with the shipped amounts. For a young adult that is 1 to 2 levels in one skill, perhaps 1 in another, then 1 to 3 and 0 to 2 levels on those and 1 to 5 levels in a new one.
- Job: none of these Sims has a job when he is made. EA gives the skill a career level asks for itself, on the appointment, and only raises (`Career.GiveCareerLevelSkills`, `ForceSkillLevelUp`), so nothing is built for jobs.
- What the player may feel: chess games (the Logic and Chess level of the opponent), foosball (EA's bonus is 5 % per level of difference between the teams). Ranked chess: EA already lifts a weak opponent to the rank, a stronger one now stays stronger. This list comes from a search for the 14 skills on the other Sim; it is not proof that there is no further place. Story progression's own choice of a job does not look at skills in EA's code. Contests and the celebrity ladder were not read to the end.

## npcbirthskill

- `AgingState.IncrementSkills` picks blindly from the list. Now every draw is made by the same method among the fitting skills, if there are any left, else among all. Same number of draws, same amounts. It also holds for "improve what he has", and for pets (hunting, racing and jumping traits).
- EA calls this only for Sims who are not played.

## With simler90's core mod

None of the hooked methods is replaced there: the six enemy places, `CelebrityManager.CanSocialize(Sim, Sim)`, `AgingState.IncrementSkills` and `AssignRandomSkills`, `SimCreationSpec.Instantiate(world, outfits)`, `Service.SetRandomTraits` (docs/data/mod-method-diff.csv, and the decompiled core for the last four). It does replace `HouseholdCreationSpec.Instantiate`, `CreateHousehold.Execute`, `AddSim` and `AgeTransitionCompleted`; the first two and the last still lead into the hooked methods, so the fixes work through its bodies. It gives new grown-ups no skills itself at these places. Its own path in `AddSim` was not followed to the end. Nothing stands down, and every hook calls the installed body.

**Saves.** The skills stay in the save as EA's own skills, also without this mod. Nothing of ours is saved.

## Repros

- `oldenemies-force`: a neighbour asks whether he may tip over a household's trash can, as old enemy, enemy and friend. Enemy (yes) and friend (no) are the controls. Not shown: the death reaction, the four watching tests, and that the state is reached by itself after 14 days.
- `npcskills-force`: six new grown-ups are made by the town's own maker. Controls: a new child and a grown-up made another way stay at zero, the played family's skills don't change. Not shown: a real move-in, a service Sim.
- `npcbirthskill-force`: EA's birthday step on eight handy young adults. Controls: the number of skills stays one each, eight without a fitting trait get one too. Not shown: a real birthday.

# 12325: singing at a karaoke machine teaches the singing skill without the singer career

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SingingSkill.cs`, checks `SingingSkillChecks.cs`,
repros `ForceSingingSkillHandlers.cs`. No tuning value, no skill data and nothing in the career changes; no numbers of our own.
Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `karaokeskill` | on | 117026 / 117027 / 117028 | a Sim who sings alone gets the singing skill first, so that EA's own gain counts |
| `duetskill` | on | 117029 / 117030 / 117031 | the duet gives both singers the singing skill at the rate of EA's "Sing with" order |

117032-117055 are spare.

The report: "you can't increase the skill to sing without your Sim being in the profession. Even with cheats."

## The skill

`SkillNames.Entertainer`: hidden, 10 levels, teen to elder. Its only text is the name, and the name is "Singer Career". It has no
description and no icon. `PerformanceCareer` adds it when a Sim takes the job.

## karaokeskill

- Cause: the shipped tuning of `KaraokeMachine.SingAlone` lists `SkillEntertainer` 10 (steady gain). `Run` adds only the Karaoke skill,
  and `SkillManager.StartSkillGain` does nothing for a skill the Sim does not have.
- Fix: when `StartSingingSolo` has said yes, the skill is added, for ages that EA's `SkillManager.SimCanLearnSkill` allows. EA begins,
  counts and ends the gain itself.
- Robots, service Sims and visitors: as EA does for the Karaoke skill in the same order, nobody is left out. A robot needs the musician
  chip for the order; without the chip that lets robots learn, EA's `AddPoints` refuses the points.

## duetskill

- Cause: the tuning of `SingWith` lists `SkillEntertainer` 10 too, but its `Run` only starts a `Sing` order for both Sims and never
  begins the updates of its own list. `Sing` lists only the Karaoke skill, fun and social. A duet teaches singing to nobody, singers
  in the career included.
- Fix: each singer's `Sing` order gets one more update, with the entry from the loaded `SingWith` tuning, right before EA begins the
  others. It is in the order's own list, so `EndCommodityUpdates` and `Cleanup` end it with the rest: end of the song, cancel, reset,
  partner gone.
- The other values that `SingWith` lists and never uses (fun 40, social 25) are left alone: `Sing` has its own.
- That EA wants the duet to teach singing is read from this list only; both files are marked "First Pass Tuning".

## How slow it is

EA's rate is 10 points per game hour, before traits and moodlets. Level 1 needs 400 points: 40 hours of singing. Level 2 needs 900 in
all, level 3 1500, level 10 12400 (1240 hours). One song is three segments of 15 minutes plus its animations.

## Even with cheats

- EA's cheat order "Add Skill Or Set Skill Level" on a Sim (`DEBUG_AddSkillOrSetLevel`) lists the skill, in green because it is hidden,
  as "Singer Career". It adds it to any Sim and sets the level; no step asks for the career.
- That players with cheats on are offered this order in the game was not traced; only the order's own steps were read.
- Nothing lowers it when the Sim joins or leaves the career, or on load. `AddElement` returns the skill the Sim already has, and
  `PerformanceCareer` reads its level.
- The level cannot be seen: hidden skills are not in the skill panel. A switch that shows it was left out, because the skill has no
  icon and no description in the game.

## What else changes

- A Sim who has the skill is drawn a little more to orders that teach it, and to big show venues, which list it.
- EA lists the skill among the fairy skills: a fairy gets more points for the same song.
- No message or sound comes from the skill: EA checks for hidden in each of them. Wishes were not followed up: EA has wish checks that can
  include hidden skills (`DreamsAndPromisesDelegateFunctions.cs`, `HaveASkillLevelStartFunctionHidden` at line 6673, and line 7054), so a wish
  could react to the skill.
- Saves: the skill is EA's own and stays without the mod.

## Repros

`karaokeskill-force` (control: a Sim with the singer career gains with the switch off too), `duetskill-force` (with a cancel arm),
`singcheat-check` (cheat steps to level 3, join the career, leave it). Queues `force-karaokeskill-1223`, `force-duetskill-1223`, `singcheat-check-1223`.

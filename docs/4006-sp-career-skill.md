# 4006. Story job picks and the Sim's skills (spcareerskill, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spcareerskill` (tuning `kSpCareerSkill`), default ON (logic fix).
Source `mods/ts3fixes/src/SpCareerSkill.cs`, check `Fixes.SpCareerSkillCheck run|result` (`SpCareerSkillChecks.cs`).

## The problem

- [verified, decompiled `GetJob.ChooseRandomCareer`] When story progression gives a jobless NPC a job, EA builds one
  candidate per installed, age-fitting career with a work location and draws one by weight. The weight looks at the
  town only: 1 / the workers already in the career, times `kDowntownWorldPTJobAttractivenessMultiplier` for part-time
  jobs downtown, divided by the Sim's old level when re-joining a career.
- [verified, decompiled `CareerLevel.Metrics`, `MetricSkillX`, `SkillManager`] Every career level lists the skills its
  performance measures (`MetricSkillX` rows), and EA keeps the Sim's skill levels and each skill's maximum. None of it
  is asked: a level-10 Logic Sim is as likely to become a chef as a scientist. Values EA already has and does not use
  here read as a shortcut.

## Fix

A swap of `GetJob.ChooseRandomCareer` that draws twice with EA's own method (EA's weights unchanged) and keeps the draw
whose career fits the Sim better:

- fit = the Sim's best level, over the skills that career's levels measure (every branch and level), as a share of that
  skill's maximum level (`SkillManager.GetMaximumSupportedSkillLevel`);
- ties keep the first draw. A Sim with no relevant skill gets EA's draw unchanged; the town weights still drive both
  draws, so crowded careers stay less likely.

No new numbers and no EA tuning value changes. Cost: one more EA draw per GetJob action built; the skill lists are
cached per career.

Third-party: simler90's core mod replaces `ChooseRandomCareer`. When its assembly is the loaded one, nothing is
swapped: the fix applies to EA's code path and has no effect where that mod replaces it.

## Counters

| Slot | Meaning |
|------|---------|
| 37660 | would: the second draw fits better, runtime switch off (EA's first draw kept) |
| 37661 | second draws kept |
| 37662 | errors (EA's first draw kept) |

## Proof status

Forced repro `spcareerskill-force`, queue `tools/harness/queues/force-spcareerskill-1222.json`. The agent step
`spcareerskill_force` picks an NPC adult whose best skill some careers measure and others do not, and calls EA's
`ChooseRandomCareer` 200 times by reflection (it only builds candidate objects; no job is taken). Off must raise
`would` 37660 with no second draw kept, on raise 37661, errors 37662 at 0; the line also shows how many draws landed in
a career that measures one of the Sim's skills. Built from code, not yet run in game.

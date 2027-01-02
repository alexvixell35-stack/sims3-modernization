# 2319. Skill elixirs are wasted on a full skill

Switch `elixirskill`, on by default. Code: `mods/ts3fixes/src/ElixirSkill.cs`.

## What the player sees

A Sim drinks a Skill Booster and no skill moves. There is no message and the bottle is gone. Or the moodlet of an Enlightenment elixir disappears
when the Sim falls asleep, and no skill has gone up. The more skills the Sim has mastered, the more often it happens.

## Cause

Both elixirs, in the normal and the strong version, raise a random skill from `SkillManager.GetRandomVisibleSkillSimHas`. It only leaves out hidden
skills. A skill at its highest level can be drawn, and then nothing is added.

## Fix

A full skill is drawn only when the Sim has no other. If all are full, EA's own draw answers, because one caller starts a new skill when it gets no
answer. The third caller, a reward that lifts a random skill to a level, profits too.

Left as it is: a skill that needs a task before the next level can still be drawn, and the Skill Booster adds 20 or 50 percent of the points a Sim
has, which is nothing for a skill just begun.

## Test

`elixirskill-force`, Steam 1.67, simler90's core loaded (it does not change these methods). A household Sim with painting at level 3 and six full skills.

| switch | full skill drawn | painting after three Enlightenment elixirs |
|---|---|---|
| off | 170 of 200 | +0 |
| on | 0 of 200 | +3 |

The test calls what the game does when the Sim falls asleep; drinking and sleeping were not played. The Skill Booster uses the same draw and was not
tested by itself.

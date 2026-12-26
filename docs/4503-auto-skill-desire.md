# 4503. AddAutomaticSkill skips EA's AddElement steps (autoskilldesire)

Status: built from code, NOT RUN in game. Switch `autoskilldesire` (tuning `kAutoSkillDesire`), default ON: it runs EA's
own steps on EA's shortcut path (better logic over an EA shortcut). Source `mods/ts3fixes/src/AutoSkillDesire.cs`;
counters 40630-40633 (block 40630-40639).

## Cause [verified, decompiled SkillManager, Motives]

- `SkillManager.AddAutomaticSkill` (used by `SetTakenClass` for skill classes, Telescope Logic, RockBand x3, the Pianist
  role) adds a missing skill with `Clone`, `InitSkill`, `mValues.Add`, `OnSkillAddition` and the level-1 bump.
- `SkillManager.AddElement` goes through `InternalAddElement` instead, which also:
  1. gives the Sim the skill's desire motive (`AddDesireIfNecessary` -> `Motives.CreateMotive(skill.Commodity)`);
  2. refreshes the skills panel (`UpdateSkillUI`);
  3. updates the Sim's preferred venues (`MetaAutonomyManager.UpdatePreferredVenuesForSim`) unless a character import
     runs.
- So a Sim who learns a skill in a class has no autonomous pull to practise it and no venue preference for it until the
  next load (`Motives` load path calls `SkillManager.AddDesires`).
- `AddAutomaticSkill` also indexes the static skill table with `[]`, which throws `KeyNotFoundException` for a skill
  whose pack is missing (before its own null test).

## Fix

Around EA's `AddAutomaticSkill` (swap only when the switch is on at load):
- a skill missing from the static table returns quietly (counted) instead of throwing;
- when EA's call added the skill, the same three steps `InternalAddElement` runs (EA's private `AddDesireIfNecessary`,
  `UpdateSkillUI`, `UpdatePreferredVenuesForSim` with EA's import check). Already-owned skills: unchanged.
- Gameplay difference: class-learned (and other automatic) skills now pull autonomy to practise them right away, as
  `AddElement`-learned skills always did. Applies to all Sims. No player order is involved.

## Counters

| slot | meaning |
|---|---|
| 40630 | fixed: desire, UI and venues added |
| 40631 | would (switch off: skill added without them) |
| 40632 | missing skill skipped (EA would throw) |
| 40633 | errors |

Check: `Ts3Fixes.Fixes.AutoSkillDesireCheck("result")`.

## Repro

`autoskilldesire-force`, queue `tools/harness/queues/force-autoskilldesire-1222.json`, agent step
`autoskilldesire_force`: EA's `AddAutomaticSkill` for a skill with a desire commodity a human Sim lacks, then
`Motives.HasMotive`. Off: no motive (BROKEN, would 40631). On: motive present (FIXED, fixed 40630). Undo: EA's
`RemoveElement`.

## Overlap

simler90's core mod calls `AddAutomaticSkill(RockBand)` (SocialCallback); it does not patch it. NRaas: none known.

## Unbounded worlds

Per-Sim; `UpdatePreferredVenuesForSim` cost is EA's own, once per added skill.

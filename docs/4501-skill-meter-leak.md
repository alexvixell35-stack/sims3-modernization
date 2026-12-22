# 4501. Skill meter leak on a second visible skill gain (skillmeterleak)

Status: built from code. One off arm in game (2026-12-22): the hook counted the overwritten live meter (would 1), so EA's overwrite is real; the step's own count read 0 because it searched with `GetObjects` (corrected: it keeps the first meter by reference). The on arm has not run. Switch `skillmeterleak` (tuning `kSkillMeterLeak`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/SkillMeterLeak.cs`; counters 40610-40613 (block 40610-40619).

## Cause [verified, decompiled SkillManager.ShowSkillMeter, SkillMeter, Skill.StartSkillGain/StopSkillGain]

- `SkillManager` keeps one current meter, `mSkillMeter`. `Skill.StartSkillGain` calls `ShowSkillMeter` for every visible
  skill. `ShowSkillMeter` skips only when the current meter already shows the same skill; otherwise it stores
  `SkillMeter.StartSkillGain`'s result over the old meter. The IL reads the old value and pops it: no `HideMeter`.
- The old meter keeps:
  - its StateMachineClient on the Sim;
  - `mSim.PostureChanged += UpdateStateMachineParameters`;
  - its registration on the old skill's level-up event (which also feeds docs/4500);
  - its repeating `AlwaysPersisted` "Plus Plus Alarm".
- Its only self-cleanup is `ShowPlusPlus` when the Sim has no current meter at all. While it lives, a level-up of its
  skill to max runs `FireSkillUpEffectAndHideIfMaxed` -> `HideSkillMeter`, which hides the NEW meter instead.
- The same overwrite with null (`StartSkillGain` returns null for an NPC, a maxed skill or hidden headline effects)
  orphans a live meter.
- Who does it: tunings that flow two or more visible skills (OccultWerewolf PracticeFight, CollegeOfArts
  AttendCritiquing, ServoBotArena EnterServoBotCompetition / OfferBotTraining, VaultOfAntiquity EnterTriviaCompetition)
  and script skill gains stacked on a running action.

## Fix

Around EA's `ShowSkillMeter` (swap, hook only when the switch is on at load):
- EA replaced a live meter with a new one: the old one gets EA's own `HideMeter` (alarm removed, Exit state, level-up
  handler unregistered, object destroyed).
- EA replaced a live meter with null: the live meter stays current. Its skill is still gaining; that skill's
  `StopSkillGain` hides it as before.
- Same-skill calls and every other path are unchanged. With the runtime switch off the hook counts would-fix and keeps
  EA's result. Applies to all Sims.
- No load sweep: a meter orphaned in an older save hides itself at its next plus-plus tick once its Sim has no current
  meter (EA's own `ShowPlusPlus` check).

## Counters

| slot | meaning |
|---|---|
| 40610 | old meter hidden |
| 40611 | live meter kept current (EA's null result) |
| 40612 | would (switch off: a live meter orphaned) |
| 40613 | errors |

Check: `Ts3Fixes.Fixes.SkillMeterLeakCheck("run"|"result")` (rows + live orphan count).

## Repro

`skillmeterleak-force`, queue `tools/harness/queues/force-skillmeterleak-1222.json`, agent step `skillmeterleak_force`:
EA's `Skill.StartSkillGain` on two visible skills of a selectable human Sim (skills added with EA's `AddElement` when
missing, removed after), count of that Sim's meters that are not its current one, then both gains stopped and any
leftover hidden. Off: 1 orphan (BROKEN, would 40612). On: 0 (FIXED, hidden 40610). Errors 0.

## Overlap

NRaas ErrorTrap skips SkillMeter in its object cleanup. simler90's core mod: no patch of `ShowSkillMeter`.

## Unbounded worlds

Per-Sim state only.

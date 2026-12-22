# 4500. Skill level-up callbacks: shared registration list and re-wiring on load (skillcbclone)

Status: built from code, NOT RUN in game. Switch `skillcbclone` (tuning `kSkillCbClone`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/SkillCbClone.cs`; counters 40600-40605 (block 40600-40609).

## Cause [verified, decompiled Skill, SkillManager, BookSkill, SkillMeter]

- `Skill.callbackObjects` is a field initializer, so the list lives on the skill prototype in SkillManager's static table.
  `Skill.Clone` (used by `SkillManager.AddElement` and `AddAutomaticSkill`) is `MemberwiseClone`: every Sim's copy of a
  skill shares the prototype's list and starts with a copy of its `SkillLevelUpEvent`.
- `RegisterForSkillLevelUpEvent` adds the callback to the copy's own event and the owner to the shared list. The owners
  are all transient: BookSkill (ReadBook), MusicalInstrument, Xylophone, air guitar, PottyChair, TeachToTalk, TeachToWalk
  and SkillMeter. Each unregisters when its interaction or meter ends.
- Interactions are not saved. A save made while one is registered keeps the owner in the list. On load,
  `Skill.OnLoadFixup` (called from `Sim.OnLoad` and `SimDescription.Fixup`) wires every listed owner's
  `GetSkillCallback()` into the event of the copy it runs on: with a shared list, into **every** copy of that skill. Only
  `Skill.DoReset` (a Sim reset) ever clears them; the next save writes them out again.
- Effect: `BookSkill.SkillLevelUpCallback` calls `mSimReading.AddExitReason(Finished)` once the level reaches the book's
  max. After such a load, any Sim who levels that skill past the book's cap cancels the current action of the Sim that was
  reading at save time, or throws when `mSimReading` is null. `Skill.UpdateProgress` raises the event before
  `SkillLeveledUp()`, so a throw loses the level-up event (wishes, opportunities, challenges), the notice, the certificate
  and the rest of that method, after `SkillLevel++` already happened.

## Fix

- (a) After EA's `Skill.Clone`: the copy gets its own empty list and no inherited event (subclasses call `base.Clone`).
- (b) Before EA's `Skill.OnLoadFixup`: the loaded skill gets its own empty list and no event, so EA's re-wiring loop has
  nothing stale to wire. Every loaded skill leaves with its own list, which also repairs saves that already hold a shared
  list. No registrant survives a load (each belongs to an interaction or a meter that ended), so nothing live is dropped.
- The hooks go in at app startup (ApplyTuned, before any save loads) when the switch is on. With the runtime switch off
  the hooks pass through to EA and count would-fix.
- Not done: a per-listener try/catch inside `UpdateProgress` (the lead's optional (c)): with (a)+(b) the stale listener
  is gone, and a body swap of `UpdateProgress` is not needed for that.
- Applies to all Sims (EA bug fix; no teleport, fake or save-format change).

## Counters

| slot | meaning |
|---|---|
| 40600 | clone fixed: a copy got its own list |
| 40601 | clone would: runtime switch off, the copy keeps the shared list |
| 40602 | load fixed: stale registrations dropped (sum of entries) |
| 40603 | load would: runtime switch off, stale registrations EA re-wires (sum of entries) |
| 40604 | errors |
| 40605 | loaded skills given their own list |

Check: `Ts3Fixes.Fixes.SkillCbCloneCheck("run"|"result")`.

## Repro

`skillcbclone-force` (tools/harness/repros.json), queue `tools/harness/queues/force-skillcbclone-1222.json`, agent step
`skillcbclone_force`: two copies from EA's `Clone` on a prototype whose class keeps the base `Clone` and `OnLoadFixup`, a
test owner registered on copy A, EA's `OnLoadFixup` on copy B and copy A, then the owner unregisters. Off: shared list,
owner wired into copy B (BROKEN, would counters). On: own lists, nothing wired (FIXED, fixed counters). Errors 0.

## Overlap

NRaas ErrorTrap prunes dead `callbackObjects` entries; it does not stop live ones from being re-wired. simler90's core mod:
no patch of `Skill.Clone` or `Skill.OnLoadFixup` known.

## Unbounded worlds

Per-skill state only; nothing tied to world size.

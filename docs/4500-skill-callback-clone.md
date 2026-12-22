# 4500. Skill level-up callbacks: shared registration list and re-wiring on load (skillcbclone)

Status: built from code, NOT RUN in game. Switch `skillcbclone` (tuning `kSkillCbClone`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/SkillCbClone.cs`; counters 40600-40605 (block 40600-40609).

## Cause [verified, decompiled Skill, SkillManager, BookSkill, SkillMeter]

- `Skill.callbackObjects` is a field initializer, so the list lives on the skill prototype in SkillManager's static table.
  `Skill.Clone` (used by `SkillManager.AddElement` and `AddAutomaticSkill`) is `MemberwiseClone`: every Sim's copy of a
  skill shares the prototype's list and starts with a copy of its `SkillLevelUpEvent`.
- `RegisterForSkillLevelUpEvent` adds the callback to the copy's own event and the owner to the shared list. The owners:
  BookSkill (ReadBook), the instruments, xylophone, air guitar, PottyChair, TeachToTalk, TeachToWalk and SkillMeter. Each
  unregisters when its action or meter ends.
- **These registrations are live after a load.** Running actions are saved with their stacks and go on after the load
  (docs/242, seen in game). No owner registers again; `ISkillCallbackUser.GetSkillCallback` and the loop at the end of
  `Skill.OnLoadFixup` exist to wire them again (an earlier version of this doc said that no registrant survives a load; that
  was wrong). `ReadBook.OnLoadFixup` and `PlayInstrument.PersistPostLoad` are written for the same case.

  | Action that goes on | What its listener does |
  |---|---|
  | reading a skill book | stops at the book's highest level |
  | instrument, air guitar, xylophone | the music follows the new level |
  | potty, talking, walking lesson | ends the lesson when the skill is learned |
  | skill meter | fills and hides |

- The fault is where the loop wires them: `Skill.OnLoadFixup` (called from `Sim.OnLoad` and `SimDescription.Fixup`) puts every
  listed owner into the event of the copy it runs on: with a shared list, into **every** copy of that skill.
- Effect: `BookSkill.SkillLevelUpCallback` calls `mSimReading.AddExitReason(Finished)` once the level reaches the book's
  max. After such a load, any Sim who levels that skill past the book's cap cancels the action of the Sim that is
  reading, or throws when `mSimReading` is null (the read is over; the unregister took the listener off the reader's copy only).
  `Skill.UpdateProgress` raises the event before `SkillLeveledUp()`, so a throw loses the level-up event (wishes,
  opportunities, challenges), the notice, the certificate and the rest of that method, after `SkillLevel++` already happened.

## Fix

- (a) After EA's `Skill.Clone`: the copy gets its own empty list and no inherited event (subclasses call `base.Clone`). The
  copy is made for a new owner (`SkillManager.AddElement`), so there is nothing live to lose.
- (b) Before EA's `Skill.OnLoadFixup`: the loaded skill gets a list of its own with only the owners that belong to **this
  copy**, and an empty event; EA's loop then wires exactly those. An owner belongs to the copy when:
  - book: the Sim in `mSimReading` holds this copy (nobody reads it: dropped, its callback would throw);
  - meter, instruments, air guitar, xylophone, talking and walking lesson: the skill they keep is this copy;
  - potty lesson: the pupil or the teacher holds this copy;
  - anything else, such as a class of another mod: kept, as in EA's code.
- This also splits the shared lists that saves already hold.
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
| 40602 | load fixed: registrations of another Sim's copy dropped (sum of entries) |
| 40603 | load would: runtime switch off, registrations EA wires into a copy they do not belong to (sum of entries) |
| 40604 | errors |
| 40605 | loaded skills given their own list |
| 40606 | live registrations kept over a load |

Check: `Ts3Fixes.Fixes.SkillCbCloneCheck("run"|"result")`.

## Repro

`skillcbclone-force` (tools/harness/repros.json), queue `tools/harness/queues/force-skillcbclone-1222.json`, agent step
`skillcbclone_force`: two copies from EA's `Clone` on a prototype whose class keeps the base `Clone` and `OnLoadFixup`; a
test owner that listens to copy A registers there, copy B is given the same list (as in every save made without the fix), then
EA's `OnLoadFixup` runs on both. Off: shared list, owner wired into copy B (BROKEN). On: own lists, not wired into copy B and
still wired on copy A (FIXED). Errors 0.

## Overlap

NRaas ErrorTrap prunes dead `callbackObjects` entries; it does not stop live ones from being re-wired. simler90's core mod:
no patch of `Skill.Clone` or `Skill.OnLoadFixup` known.

## Unbounded worlds

Per-skill state only; nothing tied to world size.

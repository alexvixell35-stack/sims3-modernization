# 518. Every NPC carries a camera it never asked for (`npccamera`)

EA gives an NPC a free camera when it gets the Photography skill. Since University Life, every human Sim gets a
smartphone, and the smartphone adds the Photography skill, so every townie gets a camera at skill level 0. This doc
describes the chain, the ts3fixes hook (switch `npccamera`, off by default; counters 2100-2102, registry `fixes-2100`)
and the live check.

Claim marks: **[verified]** = read in the decompiled game code, or seen live; **[inferred]** = our reading, not yet
checked in game.

## 1. The chain

- `Sim.GrantCellPhone` gives a human child or older with no phone a phone: the future phone (Into the Future, for
  future Sims and bots), else a smartphone (University Life installed), else a cell phone **[verified]**.
- `PhoneSmart`'s add-to-inventory event adds the Photography skill to a human Sim that does not have it **[verified]**.
  The smartphone does not count as a camera: `PhoneSmart` does not implement `ICamera` **[verified]**.
- `Photography.OnSkillAddition` gives the Sim a `CameraMedium` when World Adventures is installed and the Sim is an
  NPC (`CreatedSim.IsNPC`, that is not selectable) **[verified]**. The skill is at level 0 then:
  `SkillManager.AddElement` calls `OnSkillAddition` on a fresh skill **[verified]**.
- `Camera` implements `INonPurgeableFromNPCInventory` **[verified]**: the inventory purge of NPCs never removes it. Every
  townie keeps one camera object in the save, and keeps it when it joins a household **[inferred]**.
- A camera added to an inventory also adds the skill (`Camera`'s inventory event) **[verified]**. An NPC with no skill
  that is given or sold a camera gets a second one from `OnSkillAddition` **[inferred]**.

What EA meant **[inferred]**: NPCs who photograph (skilled townies; the paparazzi role of Late Night, which adds and
levels the skill **[verified]**) carry a camera, so the camera interactions they run have one. The smartphone came
with University Life (EP9), eight packs after World Adventures (EP1), and turned "has the skill" into "has a phone".

## 2. The fix

`mods/ts3fixes/src/NpcCamera.cs`, hook class `NpcCameraHook`, two body swaps:

- `Photography.OnSkillAddition(bool)` (`AddedHook`): with the switch on, the hook lists the NPC's cameras before EA's
  body runs. After it, if the skill is still at level 0, each camera that was not there before is taken out of the
  inventory and destroyed (counter [2100]). A camera the Sim already had (one it bought or was given) stays.
- `Photography.SkillLeveledUp()` (`LevelHook`): after EA's body, an NPC at level 1 or more with no camera gets EA's own
  `CameraMedium` (World Adventures installed; counter [2101]). This path is also taken by `Skill.ForceSkillLevelUp`
  (career and role skills, age-up skills) and by `AddElement` for a skill that starts above level 0 **[verified]**.

EA's bodies run unchanged in both hooks. Errors are counted in [2102]. Cameras already in saves are not touched.
Selectable Sims are not touched (EA gives them no camera).

Checked and left alone: `BandSkill.OnSkillAddition` (a free instrument) and `Writing.OnSkillAddition` (a free laptop)
give NPCs an object in the same way **[verified]**, but nothing adds those skills to all NPCs at level 0 the way the
smartphone adds Photography: they come with use, careers, age-up skills and imports **[verified]**.

## 3. Live check

Repro `npc-camera-check` (Baseline-BP): `reflect_call Ts3Fixes.Fixes.NpcCameraCheck`. It counts the instantiated
human NPCs, those with the Photography skill, those at level 0, and those at level 0 holding a camera. Then it takes one
teen-or-older NPC at level 0, removes its cameras and the skill, adds the skill again and forces level 1.

- Switch off (`expect broken`): a camera right after the skill came: BROKEN.
- Switch on (`expect fixed`): no camera after the skill, one after level 1: FIXED; [2100] and [2101] each go up by 1.

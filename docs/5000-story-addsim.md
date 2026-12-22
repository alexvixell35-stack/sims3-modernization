# 5000: storyaddsim, EA's story progression "Add Sim" / "Have Baby" never runs (2026-12-22)

Status: built from code, not yet run in game. Switch `storyaddsim` (tuning `kStoryAddSim`), **default ON** (restores EA's
gameplay intent). Counters 43600-43609. Files: `mods/ts3fixes/src/StoryAddSim.cs`, `StoryAddSimChecks.cs`, agent step
`storyaddsim_force`, repro `storyaddsim-force`, queue `tools/harness/queues/force-storyaddsim-1222.json`.

## Cause [verified, decompiled 1.67 + IL]

`Sims3.Gameplay.StoryProgression.AddSim` is EA's story action behind the "Add Sim" and "Have Baby" keys.

- The constructor collects NPC households (not special, not active, not the travel household) for which
  `Household.CanAddSpeciesToHousehold(Human)` is true, picks one at random, and keeps the members for whom
  `CanParticipateInPregnancy(sim, checkPartner, forcePartner)` is true.
- `CanParticipateInPregnancy` returns false when the Sim's household is active, the travel household, **or can take a
  human**. The IL is `callvirt CanAddSpeciesToHousehold(256); brfalse.s` to the rest of the test, else `ret false`.
- So no member of the picked household ever qualifies. `ChooseParents` gets an empty list, `FindPartner` needs one parent
  first, both ids stay 0 and `IsValid()` always fails. `StoryProgressionService` runs `Execute()` only after `IsValid()`.
- Effect: with EA's own story progression, NPC households never get a pregnancy or a new child from this action.
  Both `Execute` branches (`Pregnancy.Start` for a baby, `SimCreationSpec.Instantiate` for an older child) are dead.
- Siblings: `AddServoBot`, `AddPet`, `AddHorse` and `CreateHousehold` all test room with the right polarity; only
  this participant test is inverted.

## Fix

A swap of `AddSim.CanParticipateInPregnancy` (private static) with EA's test, the room check the right way round: a Sim
takes part only when the household is not active, not the travel household, and **can** take a human. The rest is EA's
test unchanged (no mummy, no EP11 bot, the partner checked the same way, EA's ages per world, a woman not pregnant and
not ageing). EA's weights, `kMultiplierForTwoParents`, the demographics and the household caps are untouched. Only NPC
households are ever picked, so household Sims are not touched.

**Core mods.** The hook goes in only when the body of `CanParticipateInPregnancy` is EA's, in the Steam or the EA app build
(`BodyOwner.cs`, docs/11900; until 2026-12-22 it asked for the Steam build's module id and so was off on the EA app). simler90's Gameplay Core Mod (UPDATE242) rewrites both `AddSim..ctor` and
`CanParticipateInPregnancy`: there the fix stands down at load (counter 43603 = 1, an applied-log line) and has no
effect. NRaas StoryProgression replaces EA's story service entirely when installed, so the action is not used then.

The related performance lead (the dead action scanned every household on each story pass) needs no separate change:
with the fix the scan produces usable actions.

## Counters

| slot | meaning |
|---|---|
| 43600 | a Sim took part that EA's inverted test refused (switch on) |
| 43601 | would: the same seen with the runtime switch off (EA's answer kept) |
| 43602 | errors (EA's answer kept) |
| 43603 | stood down at load: not EA's body |

## Proof status

Not run in game yet. Forced repro `storyaddsim-force` (queue `force-storyaddsim-1222`): the agent builds EA's
`AddSim(false, null)` 50 times by reflection (the tuning is only stored) and counts `IsValid()`. Off: 0 valid, would
up, verdict BROKEN. On: some valid, fixed up, verdict FIXED, and one `Execute` makes a pregnancy or a new child in an
NPC household. The job needs EA's own core: the harness profile must not have simler90's core mod installed, or the
arms read NOCASE.

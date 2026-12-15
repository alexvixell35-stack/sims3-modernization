# 2058: two EA servobot (plumbot) bugs (move chip ghosts, Broke Emotion mode traits)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). In game: forced probes PASS (ball-1214l19, 2026-12-15).

Switches (all default on, each with a `...hh` twin on, EA bugs so household bots too): `botmovechip`, `brokeemotionmode`. Code:
`mods/ts3fixes/src/PlumbotFix1215.cs`, rules in `PlumbotFix1215Core.cs`, self-check `tools/selftest/botfix1215`, status op `PlumbotFix1215Check`.
No counters, nothing saved.

1. **botmovechip** [verified]. `Household.AddServobotToHouseholdFixup` (called by the moving models on every bot move) calls `ResetAllInstalledChips` and then adds a NEW `AbilityToLearn` chip with `TraitChipManager.AddTraitChip(chip, GetOpenTraitChipSlot())`. `AddTraitChip` calls `RemoveElement(name)`, which drops the old same-name chip from the name table but not from `mTraitChipSlots[oldSlot]` (only `RemoveTraitChip(slot)` nulls it), so each move leaves a ghost chip that holds a slot. Hooks: while the fix-up runs, ghost slots (slot chip not the one installed under its name) are emptied, and `AddTraitChip` of `AbilityToLearn` is skipped (its fresh chip destroyed) when one is installed already; otherwise EA's add runs as is.
2. **brokeemotionmode** [verified]. `BuffServobotBrokeEmotion.OnAddition` removes the three `Servobot{Happy,Angry,Sad}Mode` buffs but not the paired hidden traits `Bot{Happy,Angry,Sad}ModeHiddenTrait`; `OnRemoval` adds `ServobotHappyMode` without `BotHappyModeHiddenTrait`. Everywhere else (Sim.cs mode interactions, TraitChip) buff and trait move together; the traits drive `OccultRobot.UpdateFacialVFXFromMood` and social availability. Post-hooks: `OnAddition` removes the three mode traits; `OnRemoval`, when EA added Happy mode just now, sets `BotHappyModeHiddenTrait` and removes the other two.

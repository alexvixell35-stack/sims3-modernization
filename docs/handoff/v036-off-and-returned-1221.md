# v0.3.6: switches OFF in the final set that were ON in an rc, and returned to Dalexlol (2026-12-21)

Final set = merge/v036-candidate-1220 @b0033df2ee, defaults read from tools/setup/build-fixes.ts and native/ts3native/ts3native.ini [verified by script]. "ON in rc" = ON at c3b4b3e957 or f976232868. No switch is OFF now that was ON in v0.3.5 (0 found). PR = public PR of the contributor fix. Reasons from docs/data/v036-keep-return-1220.json (recheck 2026-12-20). The 12 switches Rodney put back ON on 12-20 (and 5 twins) are ON and not listed.

Update 2026-12-22 (Rodney): on after v0.3.6, no longer returned: `kLazyRacing` (#1113), `kZombieFlagSwap`, `kWerewolfVoice` (#1110), `kResurrectMarryable`, `kLifeFruitExtend` (#1111), household twins with them. Proof: forced repro off and on in the PR descriptions (contributor-reported). v0.3.6 itself ships them OFF.

| Switch | PR | In v0.3.5 | Why OFF |
|---|---|---|---|
| kBasementGreetHh | #1017 | OFF | no evidence: no in-game off/on result |
| kSimbotWaterGate | #1089 | new | no evidence: decision-step probe only (not the hook) |
| kSimbotWaterGateHh | #1089 | new | no evidence: decision-step probe only (not the hook) |
| kHydrophobicWaterPlay | #1089 | new | no evidence: decision-step probe only (not the hook) |
| kHydrophobicWaterPlayHh | #1089 | new | twin of kHydrophobicWaterPlay; no evidence: decision-step probe only (not the hook) |
| kMermaidHydrophobic | #1089 | new | no evidence: decision-step probe only (not the hook) |
| kLtrGainLoss | #1101 | new | no evidence: natural-play counter only |
| kLtrGainLossHh | #1101 | new | twin of kLtrGainLoss; no evidence: natural-play counter only |
| kKissMakeupLiking | #1101 | new | no evidence: decision-step probe only (not the hook) |
| kKissMakeupLikingHh | #1101 | new | twin of kKissMakeupLiking; no evidence: decision-step probe only (not the hook) |
| kPetBffActor | #1101 | new | no evidence: decision-step probe only (not the hook) |
| kPetBffActorHh | #1101 | new | twin of kPetBffActor; no evidence: decision-step probe only (not the hook) |
| kStcDecayOffender | #1101 | new | no evidence: natural-play counter only |
| kStcDecayOffenderHh | #1101 | new | twin of kStcDecayOffender; no evidence: natural-play counter only |
| kContextSwitchFun | #1101 | new | no evidence: natural-play counter only |
| kContextSwitchFunHh | #1101 | new | twin of kContextSwitchFun; no evidence: natural-play counter only |
| kPetBonusHuman | #1101 | new | no evidence: decision-step probe only (not the hook) |
| kPetBonusHumanHh | #1101 | new | twin of kPetBonusHuman; no evidence: decision-step probe only (not the hook) |
| kConsignFeedbackScale | #1103 | new | no evidence: decision-step probe only (not the hook) |
| kConsignFeedbackScaleHh | #1103 | new | twin of kConsignFeedbackScale; no evidence: decision-step probe only (not the hook) |
| kHeckleFailScale | #1103 | new | cut list (Rodney) |
| kHeckleFailScaleHh | #1103 | new | cut list (Rodney) |
| kUfoGemWeights | #1103 | new | no evidence: decision-step probe only (not the hook) |
| kUfoGemWeightsHh | #1103 | new | twin of kUfoGemWeights; no evidence: decision-step probe only (not the hook) |
| kHorseThoughtBalloon | #1103 | new | no evidence: no in-game off/on result |
| kHorseThoughtBalloonHh | #1103 | new | no evidence: no in-game off/on result |
| kEvilFireLaugh | #1104 | new | no evidence: no in-game off/on result |
| kEvilFireLaughHh | #1104 | new | twin of kEvilFireLaugh; no evidence: no in-game off/on result |
| kDanceTargetExit | #1104 | new | no evidence: no in-game off/on result |
| kDanceTargetExitHh | #1104 | new | no evidence: no in-game off/on result |
| kInterviewAnims | #1104 | new | no evidence: natural-play counter only |
| kInterviewAnimsHh | #1104 | new | twin of kInterviewAnims; no evidence: natural-play counter only |
| kMournGuard | #1104 | new | no evidence: no in-game off/on result |
| kMournGuardHh | #1104 | new | no evidence: no in-game off/on result |
| kHeartBrokenTravel | #1104 | new | no evidence: decision-step probe only (not the hook) |
| kHeartBrokenTravelHh | #1104 | new | twin of kHeartBrokenTravel; no evidence: decision-step probe only (not the hook) |
| kSaaAllGroups | #1105 | new | no evidence: natural-play counter only |
| kSaaAllGroupsHh | #1105 | new | twin of kSaaAllGroups; no evidence: natural-play counter only |
| kAkttFix | #1105 | new | no evidence: natural-play counter only |
| kAkttFixHh | #1105 | new | twin of kAkttFix; no evidence: natural-play counter only |
| kJuicedRomance | #1105 | new | no evidence: decision-step probe only (not the hook) |
| kJuicedRomanceHh | #1105 | new | twin of kJuicedRomance; no evidence: decision-step probe only (not the hook) |
| kFrankenTopicBot | #1105 | new | no evidence: no in-game off/on result |
| kFrankenTopicBotHh | #1105 | new | no evidence: no in-game off/on result |
| kLtwCashCount | #1106 | new | no evidence: natural-play counter only |
| kBsLtwGuard | #1106 | new | no evidence: no in-game off/on result |
| kBsLtwGuardHh | #1106 | new | twin of kBsLtwGuard; no evidence: no in-game off/on result |
| kLtwRetest | #1106 | new | no evidence: no in-game off/on result |
| kLtwRetestHh | #1106 | new | twin of kLtwRetest; no evidence: no in-game off/on result |
| kLtwRecurse | #1106 | new | no evidence: natural-play counter only |
| kLtwCountNull | #1106 | new | no evidence: natural-play counter only |
| kLtwCareerHighest | #1106 | new | no evidence: natural-play counter only |
| kLtwCareerHighestHh | #1106 | new | no evidence: natural-play counter only |
| kResurrectMarryable | #1111 | new | no evidence: decision-step probe only (not the hook) |
| kResurrectMarryableHh | #1111 | new | twin of kResurrectMarryable; no evidence: decision-step probe only (not the hook) |
| kTwinGenderDraw | #1111 | new | no evidence: decision-step probe only (not the hook) |
| kTwinGenderDrawHh | #1111 | new | twin of kTwinGenderDraw; no evidence: decision-step probe only (not the hook) |
| kLifeFruitExtend | #1111 | new | no evidence: decision-step probe only (not the hook) |
| kLifeFruitExtendHh | #1111 | new | twin of kLifeFruitExtend; no evidence: decision-step probe only (not the hook) |
| kSuperVampElder | #1111 | new | no evidence: decision-step probe only (not the hook) |
| kSuperVampElderHh | #1111 | new | twin of kSuperVampElder; no evidence: decision-step probe only (not the hook) |
| kPetAgingRound | #1111 | new | no evidence: no in-game off/on result |
| kPetAgingRoundHh | #1111 | new | no evidence: no in-game off/on result |
| kLifeSpanText | #1111 | new | no evidence: decision-step probe only (not the hook) |
| kReportsAlarmKeep | #1112 | new | no evidence: natural-play counter only |
| kReportsAlarmKeepHh | #1112 | new | twin of kReportsAlarmKeep; no evidence: natural-play counter only |
| kXpLossBuffs | #1112 | new | no evidence: decision-step probe only (not the hook) |
| kXpLossBuffsHh | #1112 | new | twin of kXpLossBuffs; no evidence: decision-step probe only (not the hook) |
| kOvermaxGoal | #1112 | new | no evidence: arm check only |
| kOvermaxGoalHh | #1112 | new | no evidence: arm check only |
| kEmbezzleClamp | #1112 | new | no evidence: decision-step probe only (not the hook) |
| kEmbezzleClampHh | #1112 | new | twin of kEmbezzleClamp; no evidence: decision-step probe only (not the hook) |
| kHorseThrowRider | #1113 | new | no evidence: no in-game off/on result |
| kHorseMountLtr | #1113 | new | no evidence: no in-game off/on result |
| kHorseMountLtrHh | #1113 | new | no evidence: no in-game off/on result |
| kHorseSleepSpot | #1113 | new | no evidence: no in-game off/on result |
| kHorseSleepSpotHh | #1113 | new | no evidence: no in-game off/on result |
| kShooStrayRoute | #1113 | new | no evidence: no in-game off/on result |
| kShooStrayRouteHh | #1113 | new | no evidence: no in-game off/on result |
| kLittleDogGreet | #1113 | new | no evidence: decision-step probe only (not the hook) |
| kLittleDogGreetHh | #1113 | new | twin of kLittleDogGreet; no evidence: decision-step probe only (not the hook) |
| kLittleDogGrowl | #1113 | new | no evidence: decision-step probe only (not the hook) |
| kLittleDogGrowlHh | #1113 | new | twin of kLittleDogGrowl; no evidence: decision-step probe only (not the hook) |
| kLitterBoxNausea | #1113 | new | no evidence: no in-game off/on result |
| kLitterBoxNauseaHh | #1113 | new | no evidence: no in-game off/on result |
| kFeedTreatSkittish | #1113 | new | no evidence: decision-step probe only (not the hook) |
| kFeedTreatSkittishHh | #1113 | new | twin of kFeedTreatSkittish; no evidence: decision-step probe only (not the hook) |
| kLazyRacing | #1113 | new | no evidence: no in-game off/on result |
| kLazyRacingHh | #1113 | new | no evidence: no in-game off/on result |
| kInsideOutsideSpam | #1119 | new | no evidence: forced check, no real effect shown |
| kInsideOutsideSpamHh | #1119 | new | twin of kInsideOutsideSpam; no evidence: forced check, no real effect shown |
| kTraitInheritWeight | #1102 | new | no evidence: natural-play counter only |
| kTraitInheritWeightHh | #1102 | new | twin of kTraitInheritWeight; no evidence: natural-play counter only |
| kTraitRandomWeight | #1102 | new | no evidence: natural-play counter only |
| kTraitRollConflicts | #1102 | new | no evidence: natural-play counter only |
| kTraitRollConflictsHh | #1102 | new | twin of kTraitRollConflicts; no evidence: natural-play counter only |
| kHydrophobicPetPuddle | #1102 | new | no evidence: decision-step probe only (not the hook) |
| kHydrophobicPetPuddleHh | #1102 | new | twin of kHydrophobicPetPuddle; no evidence: decision-step probe only (not the hook) |
| kVegRetchTest | #1120 | new | no evidence: forced check, no real effect shown |
| kVegRetchTestHh | #1120 | new | twin of kVegRetchTest; no evidence: forced check, no real effect shown |
| kPutAwayDestroy | #1124 | new | no evidence: decision-step probe only (not the hook) |
| kPutAwayDestroyHh | #1124 | new | no evidence: decision-step probe only (not the hook) |
| kZombieFlagSwap | #1110 | new | no evidence: decision-step probe only (not the hook) |
| kZombieFlagSwapHh | #1110 | new | twin of kZombieFlagSwap; no evidence: decision-step probe only (not the hook) |
| kWerewolfVoice | #1110 | new | no evidence: natural-play counter only |
| kWerewolfVoiceHh | #1110 | new | twin of kWerewolfVoice; no evidence: natural-play counter only |
| kMermaidTimer | #1110 | new | no evidence: natural-play counter only |
| kMermaidTimerHh | #1110 | new | twin of kMermaidTimer; no evidence: natural-play counter only |
| kZombieGoHomeHh | #1110 | new | no evidence: no in-game off/on result |
| kInLawMarriedOnly | #1109 | new | no evidence: decision-step probe only (not the hook) |
| kInLawMarriedOnlyHh | #1109 | new | twin of kInLawMarriedOnly; no evidence: decision-step probe only (not the hook) |
| kNewbornParentLtr | #1109 | new | no evidence: natural-play counter only |
| kNewbornParentLtrHh | #1109 | new | twin of kNewbornParentLtr; no evidence: natural-play counter only |
| kPaparazziZeroWeight | #1109 | new | no evidence: decision-step probe only (not the hook) |
| kPaparazziZeroWeightHh | #1109 | new | twin of kPaparazziZeroWeight; no evidence: decision-step probe only (not the hook) |
| kBoardingMoveIn | #1117 | new | no evidence: no in-game off/on result |
| kBoardingMoveInHh | #1117 | new | twin of kBoardingMoveIn; no evidence: no in-game off/on result |
| kAutoMoveLotPick | #1117 | new | no evidence: no in-game off/on result |
| kMoveFinish | #1123 | new | save-data return: teleport result not shown |
| kSocialRuleTies | #1087 | new | no evidence: decision-step probe only (not the hook) |
| kSocialRuleTiesHh | #1087 | new | twin of kSocialRuleTies; no evidence: decision-step probe only (not the hook) |
| kSocialDesireTarget | #1087 | new | no evidence: natural-play counter only |
| kSocialDesireTargetHh | #1087 | new | twin of kSocialDesireTarget; no evidence: natural-play counter only |
| kTraitLearnEmpty | #1108 | new | no evidence: natural-play counter only |
| kTraitLearnEmptyHh | #1108 | new | twin of kTraitLearnEmpty; no evidence: natural-play counter only |
| kMausoleumGhostGuard | #1118 | new | no evidence: no in-game off/on result |
| kConsignSkillCurve | #1088 | new | no evidence: decision-step probe only (not the hook) |
| kConsignSkillCurveHh | #1088 | new | twin of kConsignSkillCurve; no evidence: decision-step probe only (not the hook) |
| kStudyBuffBonus | #1088 | new | no evidence: no in-game off/on result |
| kStudyBuffBonusHh | #1088 | new | twin of kStudyBuffBonus; no evidence: no in-game off/on result |
| kGeniusIqBoost | #1088 | new | no evidence: decision-step probe only (not the hook) |
| kGeniusIqBoostHh | #1088 | new | twin of kGeniusIqBoost; no evidence: decision-step probe only (not the hook) |
| kDyingTripEnd | #1127 | new | no evidence: forced check, no real effect shown |
| kPortalBoarding | #1127 | new | no evidence: forced check, no real effect shown |
| kFireClipHh | - | new | fire-pen job HOLLOW, no on/off result (docs/release-notes/v0.3.6.md) |
| kBlockedUseHousehold | - | new | snap-out switch, ships OFF |
| kReachUseHousehold | - | new | snap-out switch, ships OFF |
| kReachUse2Household | - | new | snap-out switch, ships OFF |

Rows: 138 (134 returned to Dalexlol, 4 ours).

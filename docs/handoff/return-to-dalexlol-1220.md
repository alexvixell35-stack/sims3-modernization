# Return to Dalexlol, v0.3.6 (draft, not posted)

Update 2026-12-22 (Rodney): on after v0.3.6, no longer returned: `kLazyRacing` (#1113), `kZombieFlagSwap`, `kWerewolfVoice` (#1110), `kResurrectMarryable`, `kLifeFruitExtend` (#1111), household twins with them. Proof: forced repro off and on in the PR descriptions (contributor-reported). v0.3.6 itself ships them OFF.

Update 2026-12-20: twelve switches were taken off this list (kLunacyChance, kLovesToSwimScuba, kCareerCloneFresh, kIngrPickFirst, kRegisterAdultOnly, kIceCreamVeg, kBarCrepes, kTofuPrep, kVenueCostFix, kBananaNectar, kNeverSpoil, kAdultOnlyTypo, household twins with them). Their PRs (#1088, #1102, #1112, #1124) record an in-game PASS with the switch off and on (contributor-reported), so they stay ON. The reason given for returning them was wrong.

Thank you for all of these. In v0.3.6 a new fix stays on only when there is a recorded result that is bad with the switch off and good with it on. The switches below ship OFF; the code stays in, and they can go on in a later release once proven. We no longer run these tests ourselves: please send the evidence with the fix. What we need is a repro that runs EA's own method through the hook, in the game, with the switch off and then on, and shows the changed result. Household twins follow their base switch.

## PR #1017
- `kBasementGreetHh`: missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).

## PR #1085

## PR #1087
- `kSocialRuleTies` (and `kSocialRuleTiesHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kSocialDesireTarget` (and `kSocialDesireTargetHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).

## PR #1088
- `kConsignSkillCurve` (and `kConsignSkillCurveHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kStudyBuffBonus` (and `kStudyBuffBonusHh`): missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).
- `kGeniusIqBoost` (and `kGeniusIqBoostHh`): missing an off and on result. What we have: forced off/on probe PASS but report does not say whether it ran the hook or only the helper.

## PR #1089
- `kSimbotWaterGate` (and `kSimbotWaterGateHh`): missing an off and on result. What we have: his probe could not build the case: forced probe ran but could not build the case: Bridgeport has no non-player SimBot, and the mermaid line could not be set up.
- `kHydrophobicWaterPlay` (and `kHydrophobicWaterPlayHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kMermaidHydrophobic`: missing an off and on result. What we have: his probe could not build the case: forced probe ran but could not build the case: Bridgeport has no non-player SimBot, and the mermaid line could not be set up.

## PR #1101
- `kLtrGainLoss` (and `kLtrGainLossHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kKissMakeupLiking` (and `kKissMakeupLikingHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kPetBffActor` (and `kPetBffActorHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kStcDecayOffender` (and `kStcDecayOffenderHh`): missing an off and on result. What we have: natural-play counter only (24 of 27 soaks); no run compares the result with the switch off and on.
- `kContextSwitchFun` (and `kContextSwitchFunHh`): missing an off and on result. What we have: natural-play counter only (24 of 27 soaks); no run compares the result with the switch off and on.
- `kPetBonusHuman` (and `kPetBonusHumanHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.

## PR #1102
- `kTraitInheritWeight` (and `kTraitInheritWeightHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kTraitRandomWeight`: missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kTraitRollConflicts` (and `kTraitRollConflictsHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kHydrophobicPetPuddle` (and `kHydrophobicPetPuddleHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.

## PR #1103
- `kConsignFeedbackScale` (and `kConsignFeedbackScaleHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kHeckleFailScale` (and `kHeckleFailScaleHh`): missing an off and on result. What we have: leaves v0.3.6 regardless of evidence (Rodney); no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kUfoGemWeights` (and `kUfoGemWeightsHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kHorseThoughtBalloon` (and `kHorseThoughtBalloonHh`): missing an off and on result. What we have: no in-game result: PR text names the switch; its one forced-probe comment has no line for it.

## PR #1104
- `kEvilFireLaugh` (and `kEvilFireLaughHh`): missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).
- `kDanceTargetExit` (and `kDanceTargetExitHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kInterviewAnims` (and `kInterviewAnimsHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kMournGuard` (and `kMournGuardHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kHeartBrokenTravel` (and `kHeartBrokenTravelHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.

## PR #1105
- `kSaaAllGroups` (and `kSaaAllGroupsHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kAkttFix` (and `kAkttFixHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kJuicedRomance` (and `kJuicedRomanceHh`): missing an off and on result. What we have: forced off/on probe PASS but report does not say whether it ran the hook or only the helper.
- `kFrankenTopicBot` (and `kFrankenTopicBotHh`): missing an off and on result. What we have: no in-game result: PR text names the switch; no check line for it in the PR comments.

## PR #1106
- `kLtwCashCount`: missing an off and on result. What we have: arm check only: hooks load and switches flip, no effect test: arm check and soak only: hooks load; no lifetime wish event happened in the soak, counters stayed 0.
- `kBsLtwGuard` (and `kBsLtwGuardHh`): missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).
- `kLtwRetest` (and `kLtwRetestHh`): missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).
- `kLtwRecurse`: missing an off and on result. What we have: arm check only: hooks load and switches flip, no effect test: arm check and soak only: hooks load; no lifetime wish event happened in the soak, counters stayed 0.
- `kLtwCountNull`: missing an off and on result. What we have: arm check only: hooks load and switches flip, no effect test: arm check and soak only: hooks load; no lifetime wish event happened in the soak, counters stayed 0.
- `kLtwCareerHighest` (and `kLtwCareerHighestHh`): missing an off and on result. What we have: arm check only: hooks load and switches flip, no effect test: arm check and soak only: hooks load; no lifetime wish event happened in the soak, counters stayed 0.

## PR #1108
- `kTraitLearnEmpty` (and `kTraitLearnEmptyHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).

## PR #1109
- `kInLawMarriedOnly` (and `kInLawMarriedOnlyHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kNewbornParentLtr` (and `kNewbornParentLtrHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kPaparazziZeroWeight` (and `kPaparazziZeroWeightHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.

## PR #1110
- `kMermaidTimer` (and `kMermaidTimerHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kZombieGoHomeHh`: missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.

## PR #1111
- `kTwinGenderDraw` (and `kTwinGenderDrawHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kSuperVampElder` (and `kSuperVampElderHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kPetAgingRound` (and `kPetAgingRoundHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kLifeSpanText`: missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.

## PR #1112
- `kReportsAlarmKeep` (and `kReportsAlarmKeepHh`): missing an off and on result. What we have: counter rose in natural play soaks (27 soaks, errors=0): shows the fix acted, outcome not judged (weak).
- `kXpLossBuffs` (and `kXpLossBuffsHh`): missing an off and on result. What we have: forced off/on probe PASS but report does not say whether it ran the hook or only the helper.
- `kOvermaxGoal` (and `kOvermaxGoalHh`): missing an off and on result. What we have: arm check only: hooks load and switches flip, no effect test: PR text names the switch; only an arm check and soaks with 0 errors, no check line for it.
- `kEmbezzleClamp` (and `kEmbezzleClampHh`): missing an off and on result. What we have: forced off/on probe PASS but report does not say whether it ran the hook or only the helper.

## PR #1113
- `kHorseThrowRider`: missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kHorseMountLtr` (and `kHorseMountLtrHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kHorseSleepSpot` (and `kHorseSleepSpotHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kShooStrayRoute` (and `kShooStrayRouteHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kLittleDogGreet` (and `kLittleDogGreetHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kLittleDogGrowl` (and `kLittleDogGrowlHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.
- `kLitterBoxNausea` (and `kLitterBoxNauseaHh`): missing an off and on result. What we have: no in-game result: listed ON in v0.3.5..c3b4b3e957; PR proof not read in this pass.
- `kFeedTreatSkittish` (and `kFeedTreatSkittishHh`): missing an off and on result. What we have: forced probe calls only the decision step (path=helper); hook path not run.

## PR #1117
- `kBoardingMoveIn` (and `kBoardingMoveInHh`): missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).
- `kAutoMoveLotPick`: missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).

## PR #1118
- `kMausoleumGhostGuard`: missing an off and on result. What we have: no off and on result: the case was not built in a game run, or only an offline check exists (our own test is cancelled, Rodney 2026-12-20).

## PR #1119
- `kInsideOutsideSpam` (and `kInsideOutsideSpamHh`): missing an off and on result. What we have: forced check is PASS [path]: it counts skipped updates, it does not show a bad result off and a good one on.

## PR #1120
- `kVegRetchTest` (and `kVegRetchTestHh`): missing an off and on result. What we have: forced check is PASS [path]: it counts the skipped retch call; the retch itself was not compared off and on.

## PR #1123
- `kMoveFinish`: missing an off and on result. What we have: the teleport was queued and then cancelled, so no run shows the movers on the new lot with the switch on.

## PR #1124
- `kPutAwayDestroy` (and `kPutAwayDestroyHh`): missing an off and on result. What we have: decision-step record: forced off/on probes PASS at the decision step: barcrepes on loaded bar menus (data fix, no off arm), ingrpickfirst (potato bought off, not bought on), register.

## PR #1127
- `kDyingTripEnd`: missing an off and on result. What we have: forced check is PASS [path]: the off arm stops on an exception made by the probe, so the trip-over dialog was not seen.
- `kPortalBoarding`: missing an off and on result. What we have: the off arm stops on an exception made by the probe, so the wrong departure was not seen.

# Household twins on: R6 results (2026-12-15)

Branch `redemptor/household-on-1215` from `feature/stack-map-next-1215` (ccd4ae5ec). Rodney's 12-15 decision (PR #3, Dalexlol on
public #1134): bugfixes and contributor fixes apply to household Sims too. Rule per switch: ON for EA bug fixes, share instead of queue and
fixes that remove a stop, wait or failed route; keep the exemption for teleports, fakes, cuts, cached / memo answers, choice changes and save
state; a household run first for clip / snap recoveries and twins whose base is off or never ran; the full save matrix for the two wish twins.
Every row read in the code ([verified]: the Tunable, its comment and the file that asks the hh switch); "base ran" means the base is ON in a
shipped RC [inferred: the release soaks ran it], not a dedicated in-game proof (open question 1).

Defaults change in `mods/ts3fixes/src/Instantiator.cs` and in the shipped tuning XML of `tools/setup/build-fixes.ts`
(`release-defaults-check.ts --self-check` fails when the two differ). `native/ts3native/ts3native.ini` is unchanged: its household keys
(`DoorShareHousehold`, base `DoorShare=0`, a shared cached answer; `[Experimental] HouseholdToo`) keep 0.

Counts: 63 turned ON (incl. 7 clip / snap recoveries turned ON 2026-12-16: clip accepted to reduce gameplay issues, Rodney 12-16; household repro still wanted as proof), 17 household repro first (incl. the new stairwaitendhh), 2 save matrix, 29 kept, 31 already ON (141 twins + 1 new).
A twin acts only with its base switch (vanilla when the base is off); twin off = vanilla for household Sims, as before.

| Twin | Base (default) | Old | New | Action | Class | Reason | Proof needed | Repro / queue job |
|---|---|---|---|---|---|---|---|---|
| `kStairObjPassHh` | `kStairObjPass` (true) | false | true | ON, clip accepted (Rodney 12-16) | EA intent, clip | EA's fallback lane on an obstructed landing (small clip) | household repro still wanted as proof | NEW hh-stairobjpasshh-check-ea (queue household-on-1215-ea; a forced household repro is still to write) |
| `kStairAdjHh` | `kStairAdj` (true) | false | true | ON | removes a failed route | keep-clear of a landing ignored after a failure | none (laptops / Dalexlol soak) | - |
| `kStairFlowHousehold` | `kStairFlow` (true) | false | true | ON | removes a stop | no stop/start animation on straight stairs | none (laptops / Dalexlol soak) | - |
| `kStairChainHousehold` | `kStairChain` (true) | false | true | ON | removes a stop | chained flights, no stop/start animation | none (laptops / Dalexlol soak) | - |
| `kStairStopHh` | `kStairStop` (true) | false | true | ON | removes a stop | no stop-and-restart before a lane | none (laptops / Dalexlol soak) | - |
| `kDoorStopHh` | `kDoorStop` (true) | false | true | ON | removes a stop | no stop at a door lane | none (laptops / Dalexlol soak) | - |
| `kLadderKeepHousehold` | `kLadderKeep` (true) | false | true | ON | removes a stop | late replan does not stop the walk | none (laptops / Dalexlol soak) | - |
| `kSpiralKeepHousehold` | `kSpiralKeep` (true) | false | true | ON | removes a stop | as ladderkeep for spirals | none (laptops / Dalexlol soak) | - |
| `kLadderFootShooHousehold` | `kLadderFootShoo` (true) | false | true | ON | removes a failed route | the game's own push, one replan (no clip) | none (laptops / Dalexlol soak) | - |
| `kStandWaitFixHousehold` | `kStandWaitFix` (true) | false | true | ON | removes a wait | push / cancel obeyed, walk on with the game's ignore-obstacles timer (people only) | none (laptops / Dalexlol soak) | - |
| `kStandWaitSocialHh` | `kStandWaitSocial` (true) | false | true | ON | removes a wait | ends a social wait as EA's timeout does | none (laptops / Dalexlol soak) | - |
| `kStandWaitNoDestHh` | `kStandWaitNoDest` (true) | false | true | ON | removes a wait | ends a no-destination wait as EA's timeout does | none (laptops / Dalexlol soak) | - |
| `kShareLanesHousehold` | `kShareLanes` (true) | false | true | ON | share, not queue | lane held from the other end shared (overlap) | none (laptops / Dalexlol soak) | - |
| `kLadderShareHousehold` | `kLadderShare` (true) | false | true | ON | share, not queue | climb at once | none (laptops / Dalexlol soak) | - |
| `kSpiralShareHousehold` | `kSpiralShare` (true) | false | true | ON | share, not queue | spiral lane shared | none (laptops / Dalexlol soak) | - |
| `kLaneWaitSpotHousehold` | `kLaneWaitSpot` (true) | false | true | ON | removes a failed route | wait where the Sim stands when no waiting spot | none (laptops / Dalexlol soak) | - |
| `kRhShareHousehold` | `kRhShare` (true) | false | true | ON | share, not queue | rabbit hole door shared | none (laptops / Dalexlol soak) | - |
| `kRhExitShareHh` | `kRhExitShare` (true) | false | true | ON, clip accepted (Rodney 12-16) | share, not queue, clip | exit by a held slot (clip at the door) | household repro still wanted as proof | NEW hh-rhexitsharehh-force-ea (rhexitshare-force, queue household-on-1215-ea) |
| `kServingShareHousehold` | `kServingShare` (true) | false | true | ON | share, not queue | platter shared | none (laptops / Dalexlol soak) | - |
| `kSinkFreeHh` | `kSinkFree` (true) | false | true | ON | share, not queue | free sink instead of the line | none (laptops / Dalexlol soak) | - |
| `kLineSwitchHh` | `kLineSwitch` (true) | false | true | ON | share, not queue | free twin object after the wait (own picks only) | none (laptops / Dalexlol soak) | - |
| `kBathTwinHousehold` | `kBathTwin` (true) | false | true | ON | removes a failed route | free twin after a locked room (never a player's order) | none (laptops / Dalexlol soak) | - |
| `kMopClaimHh` | `kMopClaim` (true) | false | true | ON | removes a failed route | held puddle (household forced repro s702c, docs/686 §43) | none (laptops / Dalexlol soak) | - |
| `kElevHoldHousehold` | `kElevHold` (true) | false | true | ON | removes a wait | EA's own launch when nobody can board | none (laptops / Dalexlol soak) | - |
| `kElevParkedHousehold` | `kElevParked` (true) | false | true | ON | removes a wait | EA's OpenElevatorDoors at once | none (laptops / Dalexlol soak) | - |
| `kLineStaleHh` | `kLineStale` (true) | false | true | ON | EA bug | stale line head leaves the line | none (laptops / Dalexlol soak) | - |
| `kFridgeLineHousehold` | `kFridgeLine` (true) | false | true | ON | removes a failed route | clicked fridge action waits and asks again | none (laptops / Dalexlol soak) | - |
| `kReachPropHousehold` | `kReachProp` (true) | false | true | ON | removes a failed route | doorway / ring places, no clip, no snap | none (laptops / Dalexlol soak) | - |
| `kViewLenientHousehold` | `kViewLenient` (true) | false | true | ON | removes a failed route | view from a near place, no clip, no snap | none (laptops / Dalexlol soak) | - |
| `kSocialReachHousehold` | `kSocialReach` (true) | false | true | ON | removes a failed route | talk from within 3 m, no clip, no snap | none (laptops / Dalexlol soak) | - |
| `kFglnSaneAnyHh` | `kFglnSaneAny` (true) | false | true | ON | removes a failed route | a routable spot before EA's anywhere stage | none (laptops / Dalexlol soak) | - |
| `kFglSocialMidHh` | `kFglSocialMid` (true) | false | true | ON | EA bug | outdoor social from the midpoint, not the mailbox | none (laptops / Dalexlol soak) | - |
| `kFglRopFloorHh` | `kFglRopFloor` (true) | false | true | ON | EA bug | outdoor placement on floor 0 | none (laptops / Dalexlol soak) | - |
| `kFglnAdjRoomHh` | `kFglnAdjRoom` (true) | false | true | ON | EA bug | adjoining rooms of the start room | none (laptops / Dalexlol soak) | - |
| `kSendHomeNullHousehold` | `kSendHomeNull` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kBasementGreetHh` | `kBasementGreet` (true) | false | true | ON | EA bug | EA's greet on a basement level (Dalexlol left it to us) | none (laptops / Dalexlol soak) | - |
| `kSibStaleHh` | - | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kHorseJumpLoopHh` | `kHorseJumpLoop` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kTvDiscListenHh` | `kTvDiscListen` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kFryerTargetHh` | `kFryerTarget` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kWeatherStoneStuckHh` | `kWeatherStoneStuck` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kFertilityBuffHh` | `kFertilityBuff` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kCelebWaitReactHousehold` | `kCelebWaitReact` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kCelebImpressHousehold` | `kCelebImpress` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kAutographFanHousehold` | `kAutographFan` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kShowStageReleaseHh` | `kShowStageRelease` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kNpcShowAutonomyHh` | `kNpcShowAutonomy` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kBeeperEndHousehold` | `kBeeperEnd` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kInUseSweepHousehold` | `kInUseSweep` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kSitEatChairHousehold` | `kSitEatChair` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kNapSeatHousehold` | `kNapSeat` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kTileGuardHousehold` | `kTileGuard` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kPenWaitHh` | `kPenWait` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kFlagWaitHh` | `kFlagWait` (true) | false | true | ON | EA bug | restores EA's intended result (its file's [verified] note) | none (laptops / Dalexlol soak) | - |
| `kPortalAskHousehold` | `kPortalAsk` (true) | false | true | ON | EA bug | planner answers locked where the portal refuses anyway | none (laptops / Dalexlol soak) | - |
| `kBoxStallWaitHousehold` | `kBoxStallWait` (true) | false | true | ON | EA bug | EA's loop has no timeout; wait capped, horse's action stays queued | none (laptops / Dalexlol soak) | - |
| `kBlockedUseHousehold` | `kBlockedUse` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip/snap recovery | walk through objects or put on the slot | household repro still wanted as proof | blockeduse-check, blockeduse-force |
| `kSocialJigClipHousehold` | `kSocialJigClip` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip recovery | walk through a pair jig | household repro still wanted as proof | socialjigclip-force |
| `kTendClipHh` | `kTendClip` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip recovery | walk through what boxes a plant | household repro still wanted as proof | tendclip-check |
| `kFireClipHh` | `kFireClip` (true) | false | false | household repro | clip/snap recovery | walk through furniture and fire, snap 1.5 m last | household repro | fire-clip |
| `kUnstuckHousehold` | `kUnstuck` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip recovery | walk out through objects (12 m) | household repro still wanted as proof | unstuck-force |
| `kReachUseHousehold` | `kReachUse` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip/snap recovery | near place; slot chores take blockeduse's clip/snap | household repro still wanted as proof | reachuse-check, reachuse-force |
| `kReachUse2Household` | `kReachUse2` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip/snap recovery | clip walk, faded snap 1.5-2 m | household repro still wanted as proof | reachuse2-force |
| `kReachMoreHousehold` | `kReachMore` (true) | false | true | ON, clip accepted (Rodney 12-16) | clip recovery | clip walk to a ring (no snap) | household repro still wanted as proof | reachmore-scare-force |
| `kReachPlayHousehold` | `kReachPlay` (true) | false | false | household repro | placement change | household parent's put-down on the nearest free floor (household-only path) | household repro | reachplay-merged, reachplay-siblings, reachplay-perform |
| `kPetRelaxHousehold` | `kPetRelax` (true) | false | false | household repro | clip + choice | walk through at once, lying pet moved off a lane end | household repro | petrelax-check, petrelax-force |
| `kFridgeSkipHh` | `kFridgeSkip` (true) | false | false | household repro | skip (memo in one run) | a failed fridge not tried again in the same put-away | household repro | fridgeskip-check |
| `kTendSkipHh` | `kTendSkip` (true) | false | false | household repro | skip (memo in one run) | a failed plant not planned again in the run | household repro | tendskip-check |
| `kClipWaitHousehold` | `kClipWait` (false) | false | false | household repro | base off (never run) | Dalexlol: needs a run first | household repro | clipwait-check |
| `kSimPassHousehold` | `kSimPass` (false) | false | false | household repro | base off (never run) | Dalexlol: needs a run first | household repro | sharelanes-check |
| `kAngleEntryHousehold` | `kAngleEntry` (false) | false | false | household repro | base off (never run) | Dalexlol: needs a run first | household repro | sharelanes-check |
| `kPoolShareHousehold` | `kPoolShare` (false) | false | false | household repro | base off | Dalexlol: needs a run first | household repro | poolshare-check |
| `kPrivacyShooHousehold` | `kPrivacyShoo` (false) | false | false | household repro | base off | Dalexlol: needs a run first | household repro | NEW privacyshoo-household-force (queue household-on-1215-ea job hh-privacyshoo-household-ea) |
| `kReachCacheHh` | `kReachCache` (false) | false | false | household repro | base off; cached refusal | Dalexlol: needs a run first; a cache: ask Rodney before ON | household repro | reachcache-locked-bath |
| `kReachDoorHousehold` | `kReachDoor` (false) | false | false | household repro | base off | fire doorway path unproven (s2426 partial) | household repro | reachplay-merged (doorway rows), reachmemo-fire (fire doorway) |
| `kEmptyPick2Hh` | `kEmptyPick2` (false) | false | false | household repro | base off | EA bug; base never ran | household repro | emptypick2-check |
| `kSlideHangHh` | `kSlideHang` (false) | false | false | household repro | base off | EA bug; base never ran | household repro | unseenskip-check |
| `kPostureCastGuardHousehold` | `kPostureCastGuard` (false) | false | false | household repro | base off | EA bug; base never ran | household repro | posturecastguard-force |
| `kFrontRoomOnceHh` | `kFrontRoomOnce` (false) | false | false | household repro | base off | EA bug; base never ran (swap at load) | household repro | frontroomonce-world |
| `kStairWaitEndHh` (new) | `kStairWaitEnd` (true) | (new) | false | household repro | removes a wait (new twin) | 5 sim-min, then the ignore-obstacles timer, never a reset (Dalexlol) | household repro | NEW stairwaitendhh-check, stairwaitendhh-landing (queue household-on-1215-ea) |
| `kWishDateRootHh` | - | false | false | save matrix | save state | rewrites persisted wish state at load | save matrix | save matrix (laptops) |
| `kWishPetGateHh` | - | false | false | save matrix | save state | rewrites persisted wish state at load | save matrix | save matrix (laptops) |
| `kFglnMemoHh` | `kFglnMemo` (true) | false | false | keep | memo | spot cache + failure memo | - | - |
| `kReachMemoFireHh` | `kReachMemoFire` (false) | false | false | keep | memo | cached "unreachable" (s2606 proof is NPC-only) | - | - |
| `kReachMemoDishHh` | `kReachMemoDish` (true) | false | false | keep | memo | cached refusal of a clean-up | - | - |
| `kWindowReachMemoHh` | `kWindowReachMemo` (true) | false | false | keep | memo | cached refusal, 30 sim-min | - | - |
| `kCarpetFailMemoHh` | `kCarpetFailMemo` (false) | false | false | keep | memo | base off; cached false | - | - |
| `kAutonomyFailCooldownHh` | `kAutonomyFailCooldown` (true) | false | false | keep | memo/cooldown | autonomy refuses a pair 120 sim-min (repros afc-hh-* exist) | - | - |
| `kObjFailMemoHh` | `kObjFailMemo` (true) | false | false | keep | memo | autonomy refuses an object | - | - |
| `kFrontDoorNullHh` | `kFrontDoorNull` (true) | false | false | keep | cache | cached "no door" in EA's lot flag can outlive a live-mode change; lot flag may be saved [inferred] | - | - |
| `kFglInBoundHousehold` | `kFglInBound` (false) | false | false | keep | cache (native answer) | base off; shadow counts pending; HouseholdToo path | - | - |
| `kMakeBedBothHousehold` | `kMakeBedBoth` (true) | false | false | keep | fake | the far half plays its animation from the other side | - | - |
| `kCrowdPortHousehold` | `kCrowdPort` (true) | false | false | keep | teleport | elevator teleport skip | - | - |
| `kElevSkipHousehold` | `kElevSkip` (true) | false | false | keep | teleport | set at the doors of the end floor | - | - |
| `kStairResetHh` | `kStairReset` (true) | false | false | keep | reset | ends with EA's SetObjectToReset (ask Rodney: Dalexlol asked it ON) | - | - |
| `kStaleLevelHh` | `kStaleLevel` (false) | false | false | keep | move | 1 mm position move; base off; no forced repro (fix-repro-check EXEMPT) | - | - |
| `kShowerTogetherHousehold` | `kShowerTogether` (true) | false | false | keep | choice | partner joins the shower | - | - |
| `kShowerPeeHousehold` | `kShowerPee` (true) | false | false | keep | choice | shower instead of a toilet, refills bladder | - | - |
| `kShowerPeePlanHh` | `kShowerPeePlan` (false) | false | false | keep | choice | shower for bladder | - | - |
| `kFacilityQuickHh` | `kFacilityQuick` (false) | false | false | keep | cut | ends use at 85 % | - | - |
| `kFacilityChainHh` | `kFacilityChain` (false) | false | false | keep | choice | second fixture in one visit | - | - |
| `kSingedReactHh` | `kSingedReact` (true) | false | false | keep | choice | routed reactions of witnesses (design) | - | - |
| `kAutQueueHh` | - | false | false | keep | order | autonomy order, not a fix | - | - |
| `kPartnerPullHh` | `kPartnerPull` (true) | false | false | keep | cut | ends the partner's own autonomous action (ask Rodney) | - | - |
| `kReactOverlayHh` | `kReactOverlay` (true) | false | false | keep | cut | drops a queued reaction, overlay instead (ask Rodney) | - | - |
| `kLevelPinHousehold` | `kLevelPin` (false) | false | false | keep | base off | no forced repro possible (fix-repro-check EXEMPT); revisit with the base | - | - |
| `kAlarmTeardown2Hh` | `kAlarmTeardown2` (false) | false | false | keep | base off | base has no forced repro yet (EXEMPT); revisit with the base | - | - |
| `kOldSibHh` | - | false | false | keep | base off | gnomegrabwalk / snoopleak off, no live repro; revisit with the bases | - | - |
| `kMotivesNoHousehold` | - | false | false | keep | n/a | not a twin (CreateMotives guard) | - | - |
| `kCloudedRabbitHoleHousehold` | - | false | false | keep | save state | clouding lot lifecycle | - | - |
| `kMaidActiveOnlyHh` | `kMaidActiveOnly` (false) | false | false | keep | n/a | no effect since 12-14 | - | - |
| `kFulfilledAxisHh` | `kFulfilledAxis` (true) | true | true | already ON | - | unchanged | - | - |
| `kZeroMoodBuffsHh` | `kZeroMoodBuffs` (true) | true | true | already ON | - | unchanged | - | - |
| `kMeditateMentalCatHh` | `kMeditateMentalCat` (true) | true | true | already ON | - | unchanged | - | - |
| `kTravelBuffSideEffectsHh` | `kTravelBuffSideEffects` (true) | true | true | already ON | - | unchanged | - | - |
| `kStandWaitLockedHousehold` | `kStandWaitLocked` (true) | true | true | already ON | - | unchanged | - | - |
| `kBunkMakeBedHousehold` | `kBunkMakeBed` (true) | true | true | already ON | - | unchanged | - | - |
| `kWooHooSnapHousehold` | `kWooHooSnap` (true) | true | true | already ON | - | unchanged | - | - |
| `kPairSnapHousehold` | `kPairSnap` (true) | true | true | already ON | - | unchanged | - | - |
| `kDoorSeatHh` | `kDoorSeat` (true) | true | true | already ON | - | unchanged | - | - |
| `kSeatReachHh` | `kSeatReach` (true) | true | true | already ON | - | unchanged | - | - |
| `kSeatSnapHh` | `kSeatSnap` (true) | true | true | already ON | - | unchanged | - | - |
| `kNextPlanHh` | `kNextPlan` (true) | true | true | already ON | - | unchanged | - | - |
| `kFacilityPlanHh` | `kFacilityPlan` (true) | true | true | already ON | - | unchanged | - | - |
| `kFridgeShareHh` | `kFridgeShare` (true) | true | true | already ON | - | unchanged | - | - |
| `kFollowVehHh` | `kFollowVeh` (true) | true | true | already ON | - | unchanged | - | - |
| `kCleanDeferHh` | `kCleanDefer` (true) | true | true | already ON | - | unchanged | - | - |
| `kSeatClashHh` | `kSeatClash` (true) | true | true | already ON | - | unchanged | - | - |
| `kFamilyBathHh` | `kFamilyBath` (true) | true | true | already ON | - | unchanged | - | - |
| `kPolicePrankHh` | `kPolicePrank` (true) | true | true | already ON | - | unchanged | - | - |
| `kBurglarCriminalHh` | `kBurglarCriminal` (true) | true | true | already ON | - | unchanged | - | - |
| `kRepoArriveSettleHh` | `kRepoArriveSettle` (true) | true | true | already ON | - | unchanged | - | - |
| `kWishPromiseDecayHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishGeyserRiftHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishLearnSkillHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishNoListHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishSchoolGateHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishFullMoonHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishPhotoSaleHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishNurturingHh` | - | true | true | already ON | - | unchanged | - | - |
| `kWishTraitRootHh` | - | true | true | already ON | - | unchanged | - | - |
| `kInventoryBuffSweepHh` | `kInventoryBuffSweep` (true) | true | true | already ON | - | unchanged | - | - |

## New twin: `stairwaitendhh` (`kStairWaitEndHh`, default off)

`stairwaitend` (ON for NPCs) ends a Sim's wait at a jammed stair landing; household Sims were exempt. The twin follows the existing
pattern (`Fixes.cs` case `"stairwaitendhh"`, `ShortcutOn`, `HouseholdExempt`): `StairWaitEndCore.HhPass` decides; after
`kStairWaitEndHhMinutes` (5) of waiting it starts the game's own ignore-obstacles timer for `kStairWaitEndHhPassMinutes` (5), so the
household Sim walks on through the jam. Never a reset, never a teleport, never ends the wait or the walk; nothing saved (alarm
`NeverPersisted`). Off = no alarm, vanilla. Counters (PROPOSED, NOT reserved; the laptops reserve with
`node tools/registry.ts reserve fixes 3 --at 9530` or renumber): 9530 household walk-throughs, 9531 would-pass (twin off, base on),
9532 errors. `kCounterSlots` 9530 -> 9540 and a `docs/registry.md` row (marked PROPOSED). Checks: `tools/selftest/stairwaitend`
(10 cases, PASS); repros `stairwaitendhh-check`, `stairwaitendhh-landing`; queue `tools/harness/queues/household-on-1215-ea.json`
(not run, pins not built). Mod code [not compiled] against the game.

## Clip accepted (Rodney 2026-12-16)

Rodney 12-16: "allow clipping if it's to reduce gameplay issues". `kStairObjPassHh` and `kRhExitShareHh` stay ON; the clip / snap
recovery twins whose base is ON and ran in game go ON too: `kBlockedUseHousehold`, `kSocialJigClipHousehold`, `kTendClipHh`,
`kUnstuckHousehold`, `kReachUseHousehold`, `kReachUse2Household`, `kReachMoreHousehold`. Each row: "ON, clip accepted (Rodney 12-16),
household repro still wanted as proof" (repros as listed). Kept as they were: `kFireClipHh` (base `fireclip` ON since the v0.3.4 RC
but offline-proven only, no in-game run in `tools/harness/sets/proven-fixes.txt`), `kPetRelaxHousehold` (also changes a pet's choice),
`kReachPlayHousehold` (placement change), the skip / memo twins and every twin whose base is off or never ran. Teleport, fake, skip,
cut, cache and save-touching twins stay OFF.

## Mismatches settled

- `kMopClaimHh` was false since the 11-28 import (PLAN.md 11-28 line), but docs/686 §43 has a household forced repro (s702c, four
  household Sims, walk-and-shrug 9/16 -> 2/14): ON.
- `kStairWaitEnd` comments (Fixes.cs case, StairDup82.cs header "Both default off") said off while the Tunable is true: comments fixed.
- `kOldSibHh` listed for ON in the input, but its bases (`gnomegrabwalk`, `snoopleak`) are off: kept.
- `kBasementGreetHh`: Dalexlol left it out; it restores EA's own greet on a basement level, so ON.

## Open questions (ask Rodney)

1. Bases "not yet run in game" in `docs/data/proven-fixes.txt` (`stairchain`, `stairadj`, `stairobjpass`, `stairreset`) but ON in the
   shipped v0.3.4 RC: their twins were treated as "base ran" and turned ON. Keep, or move to household repro first?
2. `kStairResetHh`: Dalexlol asked ON; it ends with EA's `SetObjectToReset` (a reset) so kept.
3. `kPartnerPullHh`, `kReactOverlayHh`: cut a partner's action / a queued reaction; kept.
4. `kReachCacheHh`: base off and a cached refusal; household repro listed, but even after it the cache rule says keep.
5. `kFrontDoorNullHh`, `kAutonomyFailCooldownHh`, `kObjFailMemoHh` (Dalexlol's list C): memo / cache, kept.
6. Counter slots 9530-9532 for `stairwaitendhh`. Done at the merge (2026-12-16): renumbered to 9549-9551 (`fixes-9549`), `kCounterSlots` 9552.

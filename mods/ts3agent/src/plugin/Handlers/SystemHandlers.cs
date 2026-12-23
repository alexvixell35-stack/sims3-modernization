using System;
using System.Collections.Generic;

namespace Ts3Agent
{
    public static partial class Handlers
    {
        public static void RegisterAll()
        {
            Dispatcher.Register("ping", Ping);
            Dispatcher.Register("commands", ListCommands);
            Dispatcher.Register("notify", Notify); // kit benchmark start / end notice (docs/315)
            RegisterForceLostSocials(); // ForceLostSocialsHandlers.cs, repros mindcontrolfx-force, theoryballoon-force (docs/12266)
            RegisterReflect();
            RegisterSims();
            RegisterControl();
            RegisterBuild();
            RegisterSaver();
            RegisterHarness();
            RegisterForceHideouts(); // ForceHideoutsHandlers.cs, repros plumbobkeep-force and gemcutown-force (docs/12319)
            RegisterForceMeteorZap(); // ForceMeteorZapHandlers.cs, repros surgeryexact-force, zapself-force, zapwalkfirst-force, cloudraystay-force, meteorindoors-force, meteorwalkaway-force (docs/12322)
            RegisterPets(); // PetHandlers.cs
            RegisterSocialRound(); // SocialRoundHandlers.cs
            RegisterCareerLadder(); // CareerLadderHandlers.cs
            RegisterAutCensus(); // AutCensusHandlers.cs, docs/546 row 2
            RegisterHitchWatch(); RegisterRoutine(); // HitchWatchHandlers.cs, docs/546 §6
            RegisterSaveCensus(); // SaveCensusHandlers.cs, docs/1016
            RegisterForceDepartGuard(); // ForceDepartGuardHandlers.cs, docs/12309
            RegisterPreSaveDump(); // PreSaveDump.cs, srm3 save-fail series
            RegisterAlarmAudit(); // AlarmAuditHandlers.cs, docs/546 row 5
            RegisterForcePetAdoptTeen(); // ForcePetAdoptTeenHandlers.cs, repro petadoptteen-force (docs/12313)
            RegisterDoors(); // DoorHandlers.cs, docs/546 §8
            RegisterForceRoomiePets(); // ForceRoomiePetsHandlers.cs, repros petadoptcaller-force, roommatemarkgone-force, roommatemark-save, woohooresetend-force (docs/12288)
            RegisterForceStageChatCooldown(); // ForceStageChatCooldownHandlers.cs, repro stagechatcooldown-force (docs/2136)
            RegisterHoldSims(); // HoldSimsHandlers.cs
            RegisterForceMailStuck(); // ForceMailStuckHandlers.cs, repros mailgonesender-force, mailleftover-force, thankyoulist-force (docs/12201)
            RegisterForceSchoolTrips(); // ForceSchoolTripsHandlers.cs, repros fieldtripend-force, failwarnparent-force (docs/12202)
            RegisterForceBroadcastReset(); // ForceBroadcastResetHandlers.cs, repros simbroadcastreset-force, simbroadcastold-force (docs/12400)
            RegisterForceMoneyTree(); // ForceMoneyTreeHandlers.cs, repros moneytreeseed-force, moneytreestuck-force (docs/12200)
            RegisterForceGarden(); // ForceGardenHandlers.cs, repros roommatetend-force, dormantchain-force, neighborwater-force, harvestquality-force, waterkeepmost-force, waterfloor-force, seedpickeven-force, seedhelperall-force, plantseedkeep-force, roommatemeal-force (docs/8001)
            RegisterForceAlarmSurvive(); // ForceAlarmSurviveHandlers.cs, repros alarmsurvive-force, agingsteps-force (docs/12300)
            RegisterForceVampSun(); // ForceVampSunHandlers.cs, repros vampgoinside-force, vampumbrella-force, eclipsefog-force, altarexitwait-force (docs/6603)
            RegisterForceWorkPushRetry(); // ForceWorkPushRetryHandlers.cs, repro workpushretry-force (docs/2816)
            RegisterForceWorkTripMeasure(); // ForceWorkTripMeasureHandlers.cs, repro worktripmeasure-force (docs/2817)
            RegisterForceAntiTvOrder(); // ForceAntiTvOrderHandlers.cs, repro antitvorder-force (docs/3112)
            RegisterForceJobBits(); // ForceJobBitsHandlers.cs, repros meetingunlockall-force, fakesickfired-force, jobpayevent-force, casesolvedtext-force, investwhy-force, drugstextsim-force, careeruiskip-force (docs/9703)
            RegisterForceWaitTurn(); // ForceWaitTurnHandlers.cs, repros evictwait-force, cookwait-force, cookotherstove-force (docs/12170)
            RegisterForceGradStuck(); // ForceGradStuckHandlers.cs, repros gradstuckbatch-force (docs/12301)
            RegisterForceEmptyRows(); // ForceEmptyRowsHandlers.cs, repros futuretub-force, holoforum-force, teddyauto-force (docs/12180)
            RegisterForceSkillCounters(); // ForceSkillCountersHandlers.cs, repros skelkeycount-force, gigvenues-force, masterplanternotice-force, horsefriendcount-force (docs/12161)
            RegisterForceReported(); // ForceReportedHandlers.cs, repros huntedsource-force, gemcutempty-force, consoleonline-force (docs/12210)
            RegisterForceFamilyFire(); // ForceFamilyFireHandlers.cs, repros fireinsurecar-force, fireownedlot-force, firebravepanic-force, firesafe-force, orphanroommate-force (docs/12150)
            RegisterForceMournGhost(); // ForceMournGhostHandlers.cs, repros mournghosthome-force, ghosthomeback-force (docs/12220)
            RegisterForcePetSaveOrphan(); // ForcePetSaveOrphanHandlers.cs, repros petsaveorphan-force (docs/12220)
            RegisterForceSerenadeBar(); // ForceSerenadeBarHandlers.cs, repros serenadenoise-force, barcounters-force (docs/12211)
            RegisterForceTripDeath(); // ForceTripDeathHandlers.cs, repros tripgravehome-force, tripwidow-force, tripdeadjob-force, peturnplace-force, peturnhome-force (docs/12222)
            RegisterForceFullHouse(); // ForceFullHouseHandlers.cs, repros curfewwarnall-force, dogpaperreader-force, curfewmovebreak-force, petpotionowner-force, gardencredit-force, callpetshome-force (docs/12171)
            RegisterForceSmallTowns(); // ForceSmallTownsHandlers.cs, repros nocityhallreward-force, noschoolgraduate-force (docs/12140)
            RegisterForceOthersOrder(); // ForceOthersOrderHandlers.cs, repros telescopequeued-force, photoboothstay-force, dominoqueued-force, portaluselist-force, pethouseline-force, queuedwork-force (docs/12401)
            RegisterForceFamilyGroup(); // ForceFamilyGroupHandlers.cs, repros groupkidsalong-force, lonerfamily-force, rockwithone-force, homeworkall-force (docs/12172)
            RegisterForceGhostNights(); // ForceGhostNightsHandlers.cs, repros ghosthomeagain-force, protectedcoward-force, gnomehauntload-force (docs/12223)
            RegisterForceWishSwitch(); // ForceWishSwitchHandlers.cs, repros wishswitchkeep-force, wishswitchpromises-force (docs/12214)
            RegisterForceAnyTown(); // ForceAnyTownHandlers.cs, repros simfestwishtown-force, wishplaceexists-force, petgnomedowntown-force (docs/12141)
            RegisterForceReported3(); // ForceReported3Handlers.cs, repros digslope-force, tubbrokenfx-force, consignlistnull-force, treeorphan-force, oppskillmax-force (docs/12213)
            RegisterForceReported2(); // ForceReported2Handlers.cs, repros towniepoolid-force, ambrosiabowl-force (docs/12212)
            RegisterForceComingHome(); // ForceComingHomeHandlers.cs, repros broadcastcatchup-force, sitterhalfhour-force, sitternochild-force, fridgekeepplayed-force (docs/12194)
            RegisterForceHomeRepairs(); // ForceHomeRepairsHandlers.cs, repros electricianshock-force, bonerepair-force, troughleak-force, botrepaironce-force, handyself-force (docs/12191)
            RegisterForceLastSimUrns(); // ForceLastSimUrnsHandlers.cs, repros lasturnkeep-force, swurnkeep-force, lastsimhomelot-force, swabsentkids-force, swkin-force (docs/12221)
            RegisterForceHomeEmergency(); // ForceHomeEmergencyHandlers.cs, repros partybreak-force, malepregsafe-force, stuffback-force, stolenputback-force, puddlestep-force (docs/12190)
            RegisterForceSmallSchool(); // ForceSmallSchoolHandlers.cs, repros finalsdaysunday-force, fieldtripempty-force, phonewitness-force (docs/12192)
            RegisterForceChallengeRewards(); // ForceChallengeRewardsHandlers.cs, repros sprayerfast-force, muralmaster-force, freerangewait-force, homingrarest-force (docs/12160)
            RegisterForceTripLoss(); // ForceTripLossHandlers.cs, repros genderprefkeep-force, selfregnohall-force, dischold-force (docs/12216)
            RegisterForceTraitPromises(); // ForceTraitPromisesHandlers.cs, repros avantgardevalue-force, sailorboatfish-force, equestriantrain-force, supernaturalfanalchemy-force (docs/12219)
            RegisterForceCareerOutfit(); // ForceCareerOutfitHandlers.cs, repros careeroutfitindex-force, chipsbodygone-force, auditioncrowd-force (docs/12215)
            RegisterForceTreeAbroad(); // ForceTreeAbroadHandlers.cs, repros treeabroad-force (docs/12217)
            RegisterForceEmptyHouse(); // ForceEmptyHouseHandlers.cs, repros stayoveralone-force, mailwaitletter-force (docs/12193)
            RegisterForceDateParty(); // ForceDatePartyHandlers.cs, repros partybuffstay-force, dateownleave-force, datehalfresult-force, dateageup-force, partyswitchlot-force (docs/12230)
            RegisterForceMenuTest(); // ForceMenuTestHandlers.cs, repros menutestends-force, holodiscuser-force (docs/12225)
            RegisterForceClickCosts(); // ForceClickCostsHandlers.cs, repros nearstation-force, phonerefusenote-force, freegamenote-force, swipetell-force (docs/12228)
            RegisterForceEditTownMoves(); // ForceEditTownMovesHandlers.cs, repros binsplitpockets-force, mergeproperties-force, mergeguard-force (docs/11600)
            RegisterForceChallengeRewards2(); // ForceChallengeRewards2Handlers.cs, repros progreeter-force, fireflyall-force, felinefisher-force, fireflycatch-force, neverrefuse-force (docs/12226)
            RegisterForceLostOnLoad(); // ForceLostOnLoadHandlers.cs, repros storebuffload-force, resortweddingload-force, spawnerwaitload-force (docs/12229)
            RegisterForceEventRest(); // ForceEventRestHandlers.cs, repros promdateage-force, boothflirty-force, bachelorleft-force, bachelorretry-force, celebinvitelost-force (docs/12232)
            RegisterForcePartyStage(); // ForcePartyStageHandlers.cs, repros costumeguest-force, simfestnostars-force (docs/12218)
            RegisterForceSavedSimKeep(); // ForceSavedSimKeepHandlers.cs, repros savedsimkeep-force (docs/12224)
            RegisterForceSecondGrief(); // ForceSecondGriefHandlers.cs, repros secondgrief-force (docs/12224)
            RegisterForceKinMourn(); // ForceKinMournHandlers.cs, repros kinmourn-force (docs/12224)
            RegisterForceHeirRoyalties(); // ForceHeirRoyaltiesHandlers.cs, repros heirroyalties-force (docs/12224)
            RegisterForceCrossPack(); // ForceCrossPackHandlers.cs, repros occultbabypool-force, prefbikegroup-force, swimwearplaces-force (docs/12227)
            RegisterForcePlantBirth(); // ForcePlantBirthHandlers.cs, repros plantbareripe-force, birthbabyshow-force, piefacefresh-force, mushroomrevive-force (docs/12231)
            RegisterForceComplaints3(); // ForceComplaints3Handlers.cs, repros adoptpetarrive-force, newsimvoice-force (docs/12235)
            RegisterForceUpgradeWait(); // ForceUpgradeWaitHandlers.cs, repros upgradewait-force (docs/12234)
            RegisterForceLongSaves(); // ForceLongSavesHandlers.cs, repros teddylimit-force, unicornfoalkeep-force, elderoffworld-force, elderservice-force, nomausoleumdead-force, minisimhome-force (docs/12302)
            RegisterForceSnowman2(); // ForceSnowman2Handlers.cs, repros snowtogether-force, snowhelper-force, partychairs-force (docs/12237)
            RegisterForceMoodlets3(); // ForceMoodlets3Handlers.cs, repros mosquitocount-force, kelpplague-force, plaguehoneychili-force, plagueonecure-force (docs/12247)
            RegisterForceMoodlets2(); // ForceMoodlets2Handlers.cs, repros massagebackache-force, vibrateamused-force, prankamused-force (docs/12245)
            RegisterForceStayFamily(); // ForceStayFamilyHandlers.cs, repros stayfamily-force, rudeasleep-force (docs/12240)
            RegisterForceSmallParty(); // ForceSmallPartyHandlers.cs, repros igloohelper-force, partyfriendodds-force, giftturnkeep-force (docs/12242)
            RegisterForceComplaints4(); // ForceComplaints4Handlers.cs, repros roachunreachable-force, snackpaid-force, famekeep-force (docs/12244)
            RegisterForceTraitCancel(); // ForceTraitCancelHandlers.cs, repros traitcancel-force, fundraiserhost-force (docs/12246)
            RegisterForceTripGrow(); // ForceTripGrowHandlers.cs, repros tripgrowwish-force, tripgrowpreg-force, tripgrowbed-force (docs/12248)
            RegisterForceSharedCredit(); // ForceSharedCreditHandlers.cs, repros woohoobathboth-force, photoboothboth-force, fireworkcancel-force, routinegnome-force, boothrefund-force (docs/12250)
            RegisterForceMoodlets4(); // ForceMoodlets4Handlers.cs, repros fleawash-force, singedtwin-force, magnetroof-force (docs/12251)
            RegisterForceSpaceRidePay(); // ForceSpaceRidePayHandlers.cs, repros spacesimpay-force (docs/12253)
            RegisterForceTutorBroom(); // ForceTutorBroomHandlers.cs, repros tutorwait-force, broomtipgone-force (docs/12254)
            RegisterForceTripEdges(); // ForceTripEdgesHandlers.cs, repros partytripend-force, foreignvisittrip-force, svctravelreorder-force (docs/12252)
            RegisterForceFeedingCare(); // ForceFeedingCareHandlers.cs, repros socialwarnwho-force, teenschoolstarve-force, socialsecondlook-force (docs/12256)
            RegisterForceMoodlets6(); // ForceMoodlets6Handlers.cs, repros betrayaltrip-force, heartbrokentrip-force, royalthumb-force, caravanpartner-force (docs/12255)
            RegisterForcePetFoodBowls(); // ForcePetFoodBowlsHandlers.cs, repros <switch>-force (docs/12257)
            RegisterForceMealsLeft(); // ForceMealsLeftHandlers.cs, repros platecancelspoil-force, platecancelspoil-save, putawaynohome-force, stovepotclear-force (docs/12258)
            RegisterForceEatoutMeals(); // ForceEatoutMealsHandlers.cs, repros bistrochefloop-force, eatoutsidenotable-force, reviewgroupmeal-force, dinerfreefunds-force (docs/12259)
            RegisterForceSchoolDays(); // ForceSchoolDaysHandlers.cs, repros schoolmovekeep-force, homeworkbed-force, homeworkwithcount-force, schoolstaylate-force, schoolclubdone-force, schoolresetday-force (docs/9702)
            RegisterForceMagicHomework(); // ForceMagicHomeworkHandlers.cs, repros magichomework-force, magichomeworkreset-force (docs/10402)
            RegisterForceYardPlay();     // ForceYardPlayHandlers.cs, repros <switch>-force (docs/12261)
            RegisterForceFirePitFish(); // ForceFirePitFishHandlers.cs, repros firepitfish-force, petbathhere-force (docs/12262)
            RegisterForceGroupExit(); // ForceGroupExitHandlers.cs, repros groupexit-*-check: a measurement without a fix
            RegisterForceTubSplash(); // ForceTubSplashHandlers.cs, repros splashreact-force, splashreactauto-force, tubteenlot-force, tubaskfull-force (docs/12263)
            RegisterForceUpgradeCancel(); // ForceUpgradeCancelHandlers.cs, repros upgradecancel-force, rilecrowd-force, urinalprefer-force (docs/12265)
            RegisterDialogGuard(); // DialogGuardHandlers.cs, repro.ts after every repro
            RegisterForceJukebox(); // ForceJukeboxHandlers.cs, repros jukestay-force, playlistcancel-force, playlistfirst-force, jukecouples-force, jukesilent-force, djsilent-force (docs/12264)
            RegisterForceMealLine(); // ForceMealLineHandlers.cs, repros mealeighth-force, buyorder-force (docs/12268)
            RegisterForcePromRecital();  // ForcePromRecitalHandlers.cs, repros <switch>-force, promlimoaddress-save (docs/12269)
            RegisterForceCoffeeStand(); // ForceCoffeeStandHandlers.cs, repros baristapays-force, standemptytype-force, baristacancel-force, coffeenorecipe-force (docs/12267)
            RegisterForceEvenings(); // ForceEveningsHandlers.cs, repros selfemployedwash-force, bathwaiting-force (docs/12272)
            RegisterForceTeenNight(); // ForceTeenNightHandlers.cs, repros sneakcaughtlate-force, sneakwalkstuck-force, curfewparentwork-force, policeparentwait-force (docs/12270)
            RegisterForceBillsPaper(); // ForceBillsPaperHandlers.cs, repros billgone-force, billputaway-force, paperback-force, mailempty-force (docs/12273)
            RegisterForceSpeaker(); // ForceSpeakerHandlers.cs, repros speakerghost-force, speakersparks-force, speakersilent-force, kegvenuehome-force, speakernostereo-force (docs/12271)
            RegisterForceBarHours(); // ForceBarHoursHandlers.cs, repros werewolfhours-force, bribekickedout-force, jamstereohours-force (docs/12274)
            RegisterForceTextSend(); // ForceTextSendHandlers.cs, repros admirertext-force, woohootysent-force, woohootyout-force, drawerfootprint-force, hopscotchfootprint-force (docs/12275)
            RegisterForceHomeLife(); // ForceHomeLifeHandlers.cs, repros putdownherefirst-force, petputdownfirst-force, coldfireplace-force, hackcancel-force, forumreplyfirst-force (docs/12277)
            RegisterForceReportsPlaypen(); // ForceReportsPlaypenHandlers.cs, repros overclockcancel-force, reportonce-force, reportcount-force, talkcastghost-force, penplayown-force, laptopmouse-force (docs/12278)
            RegisterForceLabStars(); // ForceLabStarsHandlers.cs, repros labcoatkeep-force, starlist-force, ghostlook-force, potionagain-force, yardhost-force (docs/12280)
            RegisterForceBirths(); // ForceBirthsHandlers.cs, repros birthleftfollower-force, pregdadback-force, trasheatcancel-force, pregdadback-save (docs/12282)
            RegisterForceSmallLeads(); // ForceSmallLeadsHandlers.cs, repros petbathaway-force, npcmoveinbusy-force, couponorphan-force, harplasers-force (docs/12283)
            RegisterForceSerenadeEnd(); // ForceSerenadeEndHandlers.cs, repros serenadeinuse-force, serenadeputback-force, tipjarqueued-force, serenadeinuse-saveload (docs/12281)
            RegisterForceHomeGames(); // ForceHomeGamesHandlers.cs, repros consoletogether-force, dartsaccuse-force, dartswalk-force, dartstie-force, horseshoewalk-force (docs/12276)
            RegisterForceWeddingRules(); // ForceWeddingRulesHandlers.cs, repros ringsretry-force, weddinggather-force, marryrefused-force, weddingguestpartner-force, weddingcakepick-force (docs/9500)
            RegisterForceCareerCarryOn(); // ForceCareerCarryOnHandlers.cs, repros carrychild-force, carrygnome-force, carrybanish-force, carryspirit-force, carrysnoop-force, carrydust-force, carryreport-force (docs/9103)
            RegisterForceJobClients(); // ForceJobClientsHandlers.cs, repros stylistoffer-force, stylistnoparent-force, stylistsolicit-force, makeoveragain-force, renotraits-force (docs/9202)
            RegisterForcePhoneDates(); // ForcePhoneDatesHandlers.cs, repros datenoword-force, datetripcancel-force, datemovingon-force, hostoutsidestuck-force, jamcancelstay-force (docs/12279)
            RegisterForceGroupTrip(); // ForceGroupTripHandlers.cs, repros grouptrip-*-force (docs/9300)
            RegisterForceCarSeats(); // ForceCarSeatsHandlers.cs, repros groupcarseats-force, vehrespecttrip-force (docs/9300)
            RegisterForceSkillReturn(); // ForceSkillReturnHandlers.cs, repros skillreturn-force (docs/10102)
            RegisterForceCalledOff(); // ForceCalledOffHandlers.cs, repros babymachineleft-force, mealguestleft-force (docs/12285)
            RegisterForceRummageAgain(); // ForceRummageAgainHandlers.cs, repros recyclerummagereset-force, futurerummagecancel-force, homeworkhelpwait-force, playlistkeep-force, nanitejarleak-force (docs/12286)
            RegisterForceHobbyMusic(); // ForceHobbyMusicHandlers.cs, repros lasttip-force, harpcolorkeep-force, jamstereofree-force, violinsoundstop-force, readsleepgain-force, sheetrelearn-force (docs/8204)
            RegisterForceHobbyRest(); // ForceHobbyRestHandlers.cs, repros dancegainstop-force, drillgnome-force (docs/8206)
            RegisterForceFairyGifts(); // ForceFairyGiftsHandlers.cs, repros innerbeautyabort-force, skivviestest-force, pollenpunch-force (docs/6503)
            RegisterForcePetSmallFixes(); // ForcePetSmallFixesHandlers.cs, repros petbedghost-force, lookatsback-force, arkbuilder-force, minorpetwait-force, stallgateportal-force, raceplaceshown-force, junglegymfull-force, jumpfootprint-force, exhibitionlate-force (docs/8900)
            RegisterForcePetStall(); // ForcePetStallHandlers.cs, repros stallsleeper-force, stallcleanfirst-force, foalstallhungry-force (docs/11001)
            RegisterForceSnFollowups(); // ForceSnFollowupsHandlers.cs, repros motivefillswap-force, unbreakablemore-force, graffitiqueue-force (docs/6903)
            RegisterForceSnAlchemy(); // ForceSnAlchemyHandlers.cs, repros potionreset-force, elixirwhy-force, spikecredit-force, alchsharexp-force, cloneopposite-force, masteralchbook-force, alchspawnerfail-force, alchcandlekeep-force (docs/6900)
            RegisterForceBoatFixes(); // ForceBoatFixesHandlers.cs, repros rowboatseat-force, boatgetinflag-force, boatstowfree-force, waterskiqueued-force, waterskistandin-force, hbentryplace-force, hbautopilotload-force (docs/8300)
            RegisterForceUniWeek(); // ForceUniWeekHandlers.cs, repros groupstudyseats-force, studytonekeep-force, traitkeepneeds-force, gradefreezekeep-force, bookgnome-force, gradestudy-force (docs/10601)
            RegisterForceGradBeds(); // ForceGradBedsHandlers.cs, repros <switch>-force of docs/12287: murphyhalffree, gradguestgone, gradsoundonce, movekeeproommates, harpcolouralarm, selfregcancel
            RegisterForceOldLeads(); // ForceOldLeadsHandlers.cs, repros skipwishsplit-force, repairsmoke-force, nectarshock-force, chewcancel-force, digsitelast-force, raccoonwish-force (docs/12292)
            RegisterForceDoneOnly(); // ForceDoneOnlyHandlers.cs, repros cleanwishdone-force, rabbitwoohoofx-force, scratchwear-force (docs/12293)
            RegisterForceOppItems(); // ForceOppItemsHandlers.cs, repros oppphotocount-force, oppstaylateagain-force, oppdoubleall-force, oppcheapest-force (docs/12297)
            RegisterForceBonehilda(); // ForceBonehildaHandlers.cs, repros bonehildastayin-force, bonehildadismiss-force, bonehildaorphan-force, bonehildasituation-force (docs/6801)
            RegisterForceMoonSmall(); // ForceMoonSmallHandlers.cs, repros lunacywitness-force, moondiallight-force, harvestmoonwish-force (docs/6705)
            RegisterForceMoonPets(); // ForceMoonPetsHandlers.cs, repros skittishdoganim-force, skittishmoononly-force (docs/6703)
            RegisterForceQueuedCleanup(); // ForceQueuedCleanupHandlers.cs, repros cprqueued-force, competitionqueued-force, hottubqueued-force, turnqueued-force (docs/8303)
            RegisterForceChoreFixes(); // ForceChoreFixesHandlers.cs, repros freshforall-force, binwait-force, secondtrip-force, laundryskip-force, toyskip-force, billaway-force (docs/9603)
            RegisterForcePetWeek(); // ForcePetWeekHandlers.cs, repros petwayout-force, petpeeoutside-force, sniffclock-force, tricktraits-force, ledhorsestays-force, puppybowlsound-force, grazefull-force, dogfindpickup-force, feedpetaway-force (docs/11000)
            RegisterForceTalkOrders(); // ForceTalkOrdersHandlers.cs, repros socialorders-force, petjoinstalk-force, hugkeepsgroup-force (docs/10000)
            RegisterForceFamilyBoats(); // ForceFamilyBoatsHandlers.cs, repros gohomeboat-force, boathomereturn-force, boathomepark-force, boatreboard-force, diveboatwait-force, boatkidshome-force, shorehouseboat-force, npcboatowner-force (docs/11100)
            RegisterForceBabyNights(); // ForceBabyNightsHandlers.cs, repros babyneedfirst-force, babyoneclaim-force, babywalkone-force, backtobed-force (docs/9600)
            RegisterForceOwnBed(); // ForceOwnBedHandlers.cs, repros ownbedside-force, otherownerbed-force, borrowbed-force, lastnightbed-force (docs/9901)
            RegisterForceBookHabits(); // ForceBookHabitsHandlers.cs, repros booksputaway-force, bookreturn-force, readstarted-force, readwritten-force (docs/10103)
            RegisterForceChildCare(); // ForceChildCareHandlers.cs, repros infantexitfair-force, letthemsleep-force, servefoodhungry-force, cribchoice-force, toddlerbookgone-force, nokidsfast-force (docs/10400)
            RegisterForceToddlerBed(); // ForceToddlerBedHandlers.cs, repros floortocrib-force (docs/10400)
            RegisterForceSculpture(); // ForceSculptureHandlers.cs, repros sculptopppay-force, sculptfinishedkeep-force, icemeltkeep-force, sculptstuckdone-force, sculptclockreset-force, npcsculptsell-force (docs/8200)
            RegisterForcePhoto(); // ForcePhotoHandlers.cs, repros photocollections-force, phototripcount-force, photoworldname-force, photosubjectgone-force, photoscorestuck-force, photorawscore-force, phototellnow-force, photoand-force, photofastscore-force (docs/7501)
            RegisterForceShowFest(); // ForceShowFestHandlers.cs, repros grouptickets-force, simfestcrowd-force, performerjobs-force (docs/8605)
            RegisterForceStageState(); // ForceStageStateHandlers.cs, repros stageabort-force, djshowmusic-force, stagelightrandom-force, stagelayoutedit-force, stagepropsback-force, houselights-force (docs/8604)
            RegisterForceShowCrowd(); // ForceShowCrowdHandlers.cs, repros crowdsong-force, crowdmime-force, levitatemeter-force, heckleonce-force, singerguitar-force, singagramkids-force, tipsjig-force, showidle-force (docs/8603)
            RegisterForcePerformerDay(); // ForcePerformerDayHandlers.cs, repros gigendclean-force, giglatestart-force, engagingmeter-force, crowdwishown-force, singercarryon-force (docs/10600)
            RegisterForceShowGigs(); // ForceShowGigsHandlers.cs, repros steadygigowner-force, steadygigvenue-force, steadygigday-force, steadygigskip-force, steadygigtime-force, gigoldalarm-force, stagelayoutown-force (docs/8601)
            RegisterForceGenieLamp(); // ForceGenieLampHandlers.cs, repros lampkeep-force, itemstatekeep-force, showlampgift-force, lampquestagain-force, raisedeadlist-force, ltrorder-force, geniefreehome-force (docs/7200)
            RegisterForceTermFixes(); // ForceTermFixesHandlers.cs, repros gradestuck-force, techgown-force, latestgown-force, gradfinale-force, gradcleanup-force, degreeage-force, examskipped-force (docs/8500)
            RegisterForceSingingSkill(); // ForceSingingSkillHandlers.cs, repros karaokeskill-force, duetskill-force, singcheat-check (docs/12325)
            RegisterStairHold(); // StairHoldHandlers.cs, repro stairwaitendhh-hold
            RegisterForceFestLines(); // ForceFestLinesHandlers.cs, forced repros of docs/12312
            RegisterBuffGridForced(); // BuffGridForcedHandlers.cs, docs/1040 forced test
            RegisterForcePlayerOrders(); // ForcePlayerOrdersHandlers.cs, repros shuffleorder-force ... visitfamily-force (docs/12238)
            RegisterForceArcadeEffects(); // ForceArcadeEffectsHandlers.cs, docs/12321 forced repros
            RegisterTombMummy(); // TombMummyHandlers.cs, docs/607 §3 in-game repro
            RegisterOutfitStress(); // OutfitStressHandlers.cs
            RegisterForceWorkLeadClamp(); // ForceWorkLeadClampHandlers.cs, repro workleadclamp-force (docs/2815)
            RegisterThumbCensus(); // ThumbCensusHandlers.cs
            RegisterForceOvertimeTone(); // ForceOvertimeToneHandlers.cs, repro overtimetone-force (docs/2814)
            RegisterForcePtoPayEvent(); // ForcePtoPayEventHandlers.cs, repro ptopayevent-force (docs/2812)
            RegisterForceLtrUpdates(); // ForceLtrUpdatesHandlers.cs, repros lostfriendorigin-force / hauntedbothsides-force (docs/3010)
            RegisterBoatGone(); // BoatGoneHandlers.cs
            RegisterForceGuestFoodLeak(); // ForceGuestFoodLeakHandlers.cs, repro guestfoodleak-force (docs/2543)
            RegisterBoatGetOutStress(); // BoatGetOutStressHandlers.cs
            RegisterBoatNoPathRepro(); // BoatNoPathReproHandlers.cs, docs/851
            RegisterRouteStorm(); // RouteStormHandlers.cs, docs/668
            RegisterWindowReach(); // WindowReachHandlers.cs, docs/714 §6
            RegisterSchoolCensus(); // SchoolCensusHandlers.cs, docs/574 §9
            RegisterSimHealth(); // SimHealthHandlers.cs: soak health census
            RegisterInteractionSweep(); // InteractionSweepHandlers.cs, docs/268
            RegisterFightOrphan(); // FightOrphanHandlers.cs, repro ip-fight-orphan
            RegisterSimResetAlarms(); // SimResetAlarmsHandlers.cs, repro sim-reset-alarms (docs/357)
            RegisterServiceLeaveLive(); // ServiceLeaveLiveHandlers.cs, repro service-leave-reset live arms (docs/357 §4)
            RegisterHouseboatLegRepro(); // HouseboatLegReproHandlers.cs, docs/853 §2-§3
            RegisterForceSmallFinds(); // ForceSmallFindsHandlers.cs, repros of docs/12320
            RegisterBoatRoamRepro(); // BoatRoamReproHandlers.cs, docs/853 §4
            RegisterDishCensus(); // DishCensusHandlers.cs, docs/652
            RegisterPetRepro(); // PetReproHandlers.cs, docs/656 §6
            RegisterTriggerBattery(); // TriggerBatteryHandlers.cs, docs/653
            RegisterForceElev(); // ForceElevHandlers.cs (repros elevgone-force, elevcancelkeep-force)
            RegisterHangStack(); // HangStackHandlers.cs, TEST-ONLY [HangStack] freeze triggers (docs/885)
            RegisterForceHolidaySeasonLen(); // ForceHolidaySeasonLenHandlers.cs, holidayseasonlen-force (docs/2586)
            RegisterMoveHousehold(); // MoveHouseholdHandlers.cs, repro move-apartment-bp
            RegisterForceLeadfix(); // ForceLeadfixHandlers.cs, forced repros of docs/929 (missingkeyremove, emptylistguard, emptypickend)
            RegisterForceOppOwn(); // ForceOppOwnHandlers.cs, docs/12294
            RegisterForceWaitClean(); // ForceWaitCleanHandlers.cs, forced repros of docs/12295
            RegisterForceWoohooEnd(); // ForceWoohooEndHandlers.cs, docs/12299
            RegisterForceNightSpeed(); // ForceNightSpeedHandlers.cs, repros autospeedswitch-force, autospeedswitch-load, alarmpartner-force (docs/12305)
            RegisterForceBedTakeover(); // ForceBedTakeoverHandlers.cs, repros bedtakenover-force, woohoosleepowner-force, partnerbed-force, bedtakenover-saveload (docs/12303)
            RegisterForceEvRemove(); // ForceEvRemoveHandlers.cs, repros evremoveskip-force / evthrowkeep-force (docs/3100)
            RegisterReproLocKeyRemap(); // ReproLocKeyRemapHandlers.cs, repro lockeyremap-forced (docs/2202)
            RegisterForceNapSleep(); // ForceNapSleepHandlers.cs, docs/12314
            RegisterForcePetShower(); // ForcePetShowerHandlers.cs, forced repros docs/12304
            RegisterForceEggHunt(); // ForceEggHuntHandlers.cs, repros eggcancelkeep-force, egghuntlate-force, egghuntlate-saveload (docs/12311)
            RegisterForceTubWooHoo(); // ForceTubWooHooHandlers.cs, forced repros docs/12306
            RegisterForceProclaim(); // ForceProclaimHandlers.cs, repros proclaimaway-force, proclaimwait-force, lecturelisten-force (docs/12315)
            RegisterForcePetOrders(); // ForcePetOrdersHandlers.cs, repros for docs/12316
            RegisterForceVenueOrders(); // ForceVenueOrdersHandlers.cs, repros bakesalecancel-force, bakesalepoor-force, contestplaces-force (docs/12317)
            RegisterForceEmptyPickAdopt(); // ForceEmptyPickAdoptHandlers.cs, forced repro of docs/929 par. 4 site 3 (emptypickendhh)
            RegisterForceUniEnd(); // ForceUniEndHandlers.cs, docs/12307
            RegisterForcePaidNothing(); // ForcePaidNothingHandlers.cs, repros of docs/12326
        }

        static object Ping(Args a)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["pong"] = true;
            r["mod_version"] = Instantiator.ModVersion;
            r["plugin"] = typeof(PluginEntry).Assembly.GetName().Name; // changes with every hot reload
            r["echo"] = a.Raw("echo");
            return r;
        }

        // notify {text}: one system notification in the top-right corner (what the kit benchmark tells the player). Text capped at 300.
        static object Notify(Args a)
        {
            string t = a.Str("text");
            if (t.Length > 300) t = t.Substring(0, 300);
            Sims3.UI.StyledNotification.Show(new Sims3.UI.StyledNotification.Format(t, Sims3.UI.StyledNotification.NotificationStyle.kSystemMessage));
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["shown"] = t;
            return r;
        }

        static object ListCommands(Args a)
        {
            List<string> names = new List<string>(Dispatcher.Commands);
            names.Sort(StringComparer.Ordinal);
            return names;
        }
    }
}

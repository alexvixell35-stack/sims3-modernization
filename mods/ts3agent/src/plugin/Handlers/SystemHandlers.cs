using System;
using System.Collections.Generic;

namespace Ts3Agent
{
    public static partial class Handlers
    {
        public static void RegisterAll()
        {
            RegisterStackGuardRepro(); // StackGuardReproHandlers.cs, TEST-ONLY [Interp] StackGuardKB repro (docs/873 §9)
            Dispatcher.Register("ping", Ping);
            Dispatcher.Register("commands", ListCommands);
            Dispatcher.Register("notify", Notify); // kit benchmark start / end notice (docs/315)
            RegisterForceAutoSkillDesire(); // ForceAutoSkillDesireHandlers.cs, repro autoskilldesire-force (docs/4503)
            RegisterReflect();
            RegisterForceCareerBack(); // ForceCareerBackHandlers.cs, repros raidback-force, newsstoryagent-force, newsstorykeep-force, careerback-saveload (docs/12330)
            RegisterSims();
            RegisterControl();
            RegisterBuild();
            RegisterSaver();
            RegisterForceResortWorkerMotive();
            RegisterResortGuest();
            RegisterHarness();
            RegisterPets(); // PetHandlers.cs
            RegisterSocialRound(); // SocialRoundHandlers.cs
            RegisterForceGhostHunterScan(); // ForceGhostHunterScanHandlers.cs, repro ghosthunterscan-force (docs/2069)
            RegisterForcePerformerNoShow(); // ForcePerformerNoShowHandlers.cs, repro performernoshow-force (docs/2073)
            RegisterCareerLadder(); // CareerLadderHandlers.cs
            RegisterForceSeashellFade(); // ForceSeashellFadeHandlers.cs, repro seashellfade-force (docs/2154)
            RegisterForceSnorkelShellCount(); // ForceSnorkelShellCountHandlers.cs, repro snorkelshellcount-force (docs/2151)
            RegisterAutCensus(); // AutCensusHandlers.cs, docs/546 row 2
            RegisterHitchWatch(); RegisterRoutine(); // HitchWatchHandlers.cs, docs/546 §6
            RegisterSaveCensus(); // SaveCensusHandlers.cs, docs/1016
            RegisterPreSaveDump(); // PreSaveDump.cs, srm3 save-fail series
            RegisterAlarmAudit(); // AlarmAuditHandlers.cs, docs/546 row 5
            RegisterAgingAlarm(); // AgingAlarmHandlers.cs, docs/512 §6
            RegisterDoors(); // DoorHandlers.cs, docs/546 §8
            RegisterForceDesignerCook(); // ForceDesignerCookHandlers.cs, repro designercookmetric-force (docs/2226)
            RegisterForceNullSim(); // ForceNullSimHandlers.cs, repro nullsimguard-force (docs/2235)
            RegisterForceContemplateRoom(); // ForceContemplateRoomHandlers.cs, repro contemplateroom-force (docs/2430)
            RegisterForceProblemChild(); // ForceProblemChildHandlers.cs, repro problemchildclear-force (docs/2065)
            RegisterForceGigOrphan(); // ForceGigOrphanHandlers.cs, repro giganorphan-force (docs/2063)
            RegisterForceBartenderCount(); // ForceBartenderCountHandlers.cs, repro bartendercount-force (docs/2581)
            RegisterForceBoatSkiReboard(); // ForceBoatSkiReboardHandlers.cs, repro boatskireboard-force (docs/2643)
            RegisterForceStageChatCooldown(); // ForceStageChatCooldownHandlers.cs, repro stagechatcooldown-force (docs/2136)
            RegisterHoldSims(); // HoldSimsHandlers.cs
            RegisterNpcRecords(); // NpcRecordsHandlers.cs
            RegisterOsRole(); // OsRoleHandlers.cs
            RegisterBelongings(); // BelongingsHandlers.cs
            RegisterDesimSave(); // DesimSaveHandlers.cs
            RegisterRecSkipGate(); // RecSkipGateHandlers.cs, repro clouded-recskip-gates
            RegisterForcePunisherBot(); // ForcePunisherBotHandlers.cs, repro punisherbot-force (docs/2145)
            RegisterForceLeftoverSoonest(); // ForceLeftoverSoonestHandlers.cs, repro leftoversoonest-force (docs/2186)
            RegisterForceAntiTvOrder(); // ForceAntiTvOrderHandlers.cs, repro antitvorder-force (docs/3112)
            RegisterForceWishTreeGuard(); // ForceWishTreeGuardHandlers.cs, repro wishtreeguard-force (docs/2905)
            RegisterForceHydrophobicRoll(); // ForceHydrophobicRollHandlers.cs, repro hydrophobicroll-force (docs/2909)
            RegisterForceCaregiverMonitor(); // ForceCaregiverMonitorHandlers.cs, repro caregivermonitor-force (docs/4104)
            RegisterForceHhBirthCap(); // ForceHhBirthCapHandlers.cs, repro hhbirthcap-force (docs/3803)
            RegisterForceHomeCountMemo(); // ForceHomeCountMemoHandlers.cs, repro homecountmemo-force (docs/4304)
            RegisterForceSocialTipReset(); // ForceSocialTipResetHandlers.cs, repro socialtipreset-force (docs/4400)
            RegisterForceShortNameGuard(); // ForceShortNameGuardHandlers.cs, repro shortnameguard-force (docs/4401)
            RegisterForcePieCacheFacts(); // ForcePieCacheFactsHandlers.cs, repro piecachefacts-force (docs/4405)
            RegisterForceRandomCallRecheck(); // ForceRandomCallRecheckHandlers.cs, repro randomcallrecheck-force (docs/3604)
            RegisterForcePhoneListFast(); // ForcePhoneListFastHandlers.cs, repros phonelistfast-force, partyinviteeset-force (docs/3608)
            RegisterForceArtSoldNull(); // ForceArtSoldNullHandlers.cs, repros artsoldnull-force (docs/6001)
            RegisterForceMagicIdeal(); // ForceMagicIdealHandlers.cs, repros magicideal-force (docs/6201)
            RegisterForceWitchPerf(); // ForceWitchPerfHandlers.cs, repros witchspellgate-force, haswandfast-force (docs/6203)
            RegisterForceUfo(); // ForceUfoHandlers.cs, repros ufoabductlot-force, ufocrowdonce-force (docs/7300)
            RegisterForceCelebPickFilter(); // ForceCelebPickFilterHandlers.cs, repro celebpickfilter-force (docs/4408)
            RegisterForceWitchLogic(); // ForceWitchLogicHandlers.cs, docs/6301
            RegisterForceTruck(); // ForceTruckHandlers.cs, repros foodtruckdrive-force, foodtruckbusy-force, foodtruckplate-force (docs/7700)
            RegisterForceEmptyRows(); // ForceEmptyRowsHandlers.cs, repros futuretub-force, holoforum-force, teddyauto-force (docs/12180)
            RegisterForceLifeguardRelist(); // ForceLifeguardRelistHandlers.cs, repro lifeguardrelist-force (docs/2257)
            RegisterForceSeedIdRestack(); // ForceSeedIdRestackHandlers.cs, repro seedidrestack-force (docs/2174)
            RegisterForceWishTravelList(); // ForceWishTravelListHandlers.cs, repro wishtravellist-force (docs/2900)
            RegisterForceTraitCommodityRows(); // ForceTraitCommodityRowsHandlers.cs, repros petloverdraw-force, culturedraw-force (docs/2907)
            RegisterForceSkillGainMult(); // ForceSkillGainMultHandlers.cs, repro skillgainmult-force (docs/2950)
            RegisterForceTakeAllRefused(); // ForceTakeAllRefusedHandlers.cs, repro takeallrefused-force (docs/3701)
            RegisterForceCarryBoost(); // ForceCarryBoostHandlers.cs, repro carryboost-force (docs/4100)
            RegisterForceFundsNoChange(); // ForceFundsNoChangeHandlers.cs, repro fundsnochange-force (docs/3804)
            RegisterForceHhBabyMotive(); // ForceHhBabyMotiveHandlers.cs, repro hhbabymotive-force (docs/3808)
            RegisterForceInsertTraitOrder(); // ForceInsertTraitOrderHandlers.cs, repro inserttraitorder-force (docs/4403)
            RegisterForceComputerTeardown(); // ForceComputerTeardownHandlers.cs, repros computerteardown-force, bubblebarstop-force, digsitecleanup-force (docs/5501)
            RegisterForceGhostLife(); // ForceGhostLifeHandlers.cs, repro ghostlife-force (docs/5801)
            RegisterForceVehOwnership(); // ForceVehOwnershipHandlers.cs, repros joinboatlot-force, resvehdead-force (docs/6000)
            RegisterForceWitchWands(); // ForceWitchWandsHandlers.cs, repros wandattemptkeep-force, dueltopic-force, fireplacewand-force, favwandkeep-force, beanluck-force (docs/6202)
            RegisterForceFairyTag(); // ForceFairyTagHandlers.cs, repros fairytaglink-force, tagjigleak-force, tutorjigleak-force, tutorjigspot-force (docs/6400)
            RegisterForceFairyBuffs(); // ForceFairyBuffsHandlers.cs, repros innerbeautyonceapply-force, innerbeautyrepair-force, felicityloadalarm-force, buffloadalarm-force, moonbuffsunrise-force, giftreceiver-force (docs/6401)
            RegisterForceFairyWings(); // ForceFairyWingsHandlers.cs, repros wingshapeinherit-force, hoveralarmonce-force, wingswhilehidden-force, traplaughlot-force (docs/6402)
            RegisterForceFairyGifts(); // ForceFairyGiftsHandlers.cs, repros innerbeautyabort-force, skivviestest-force, pollenpunch-force (docs/6503)
            RegisterForceMoonOptions(); // ForceMoonOptionsHandlers.cs, repros optionsweatherkeep-force, moonlockapply-force, moontooltip-force (docs/6701)
            RegisterForceFullMoonNight(); // ForceFullMoonNightHandlers.cs, repros fullmoonresume-force, moonendclean-force, zombiepickfit-force, zombiebiteagain-force, zombiedeathsocials-force (docs/6702)
            RegisterForceZombieGarden(); // ForceZombieGardenHandlers.cs, repros graaiinsdummy-force, graaiinssweep-force (docs/6700)
            RegisterForceOccultMotiveLock(); // ForceOccultMotiveLockHandlers.cs, repros occultmotivelock-force (docs/7100)
            RegisterForceHobbyRest(); // ForceHobbyRestHandlers.cs, repros dancegainstop-force, drillgnome-force (docs/8206)
            RegisterForceMotorcycle(); // ForceMotorcycleHandlers.cs, repros motodeathpark-force, motoresetstay-force, motospacekeep-force, motosnow-force (docs/8700)
            RegisterForceCarpoolRides(); // ForceCarpoolRidesHandlers.cs, repros ridehomeveh-force, teenjobcarpool-force, schoolbusskip-force (docs/9301)
            RegisterForceTalkMemory(); // ForceTalkMemoryHandlers.cs, repros traitlearned-force, orderedmoodends-force, wornjokes-force, friendicon-force, daylecture-force, badtalkreact-force, childleavestalk-force (docs/10002)
            RegisterForceMournGhost(); // ForceMournGhostHandlers.cs, repros mournghosthome-force, ghosthomeback-force (docs/12220)
            RegisterForcePetSaveOrphan(); // ForcePetSaveOrphanHandlers.cs, repros petsaveorphan-force (docs/12220)
            RegisterForceHomeRepairs(); // ForceHomeRepairsHandlers.cs, repros electricianshock-force, bonerepair-force, troughleak-force, botrepaironce-force, handyself-force (docs/12191)
            RegisterForceDateParty(); // ForceDatePartyHandlers.cs, repros partybuffstay-force, dateownleave-force, datehalfresult-force, dateageup-force, partyswitchlot-force (docs/12230)
            RegisterForceSnowman2(); // ForceSnowman2Handlers.cs, repros snowtogether-force, snowhelper-force, partychairs-force (docs/12237)
            RegisterForceMoodlets2(); // ForceMoodlets2Handlers.cs, repros massagebackache-force, vibrateamused-force, prankamused-force (docs/12245)
            RegisterForceTraitCancel(); // ForceTraitCancelHandlers.cs, repros traitcancel-force, fundraiserhost-force (docs/12246)
            RegisterForceTripGrow(); // ForceTripGrowHandlers.cs, repros tripgrowwish-force, tripgrowpreg-force, tripgrowbed-force (docs/12248)
            RegisterForceMoodlets4(); // ForceMoodlets4Handlers.cs, repros fleawash-force, singedtwin-force, magnetroof-force (docs/12251)
            RegisterForceCalledOff(); // ForceCalledOffHandlers.cs, repros babymachineleft-force, mealguestleft-force (docs/12285)
            RegisterForceOppItems(); // ForceOppItemsHandlers.cs, repros oppphotocount-force, oppstaylateagain-force, oppdoubleall-force, oppcheapest-force (docs/12297)
            RegisterForceHeirFamilyInv(); // ForceHeirFamilyInvHandlers.cs, repro heirfamilyinv-force (docs/2183)
            RegisterForceFamilyFire(); // ForceFamilyFireHandlers.cs, repros fireinsurecar-force, fireownedlot-force, firebravepanic-force, firesafe-force, orphanroommate-force (docs/12150)
            RegisterForceContainerGiveBack(); // ForceContainerGiveBackHandlers.cs, repro containergiveback-force (docs/2185)
            RegisterStairHold(); // StairHoldHandlers.cs, repro stairwaitendhh-hold
            RegisterBuffGridForced(); // BuffGridForcedHandlers.cs, docs/1040 forced test
            RegisterForceRakePick(); // ForceRakePickHandlers.cs, repro rakepick-force (docs/2503)
            RegisterForceDesignerFunds(); // ForceDesignerFundsHandlers.cs, repro designerfunds-force (docs/2047)
            RegisterForceStatueArrowQuit(); // ForceStatueArrowQuitHandlers.cs, repro statuearrowquit-force (docs/2103)
            RegisterForceDiscourageTrait(); // ForceDiscourageTraitHandlers.cs, repro discouragetrait-force (docs/2480)
            RegisterForceCuddleDoll(); // ForceCuddleDollHandlers.cs, repro cuddledollload-force (docs/2057)
            RegisterForceSimulonVLoad(); // ForceSimulonVLoadHandlers.cs, repro simulonvload-force (docs/2181)
            RegisterForceImpressDecay(); // ForceImpressDecayHandlers.cs, repro impressdecayonce-force (docs/2054)
            RegisterForceFairy(); // ForceFairyHandlers.cs, repros fairygiftweights-force / fairypartymood-force (docs/2059)
            RegisterForceOppSharedItems(); // ForceOppSharedItemsHandlers.cs, repro oppshareditems-force (docs/2060)
            RegisterForceSpringDanceMail(); // ForceSpringDanceMailHandlers.cs, repro springdancemail-force (docs/2064)
            RegisterForceSaveStaleFlag(); // ForceSaveStaleFlagHandlers.cs, repro savestaleflag-force (docs/2074)
            RegisterForceBoobyTrapSnitch(); // ForceBoobyTrapSnitchHandlers.cs, repro boobytrapsnitch-force (docs/2149)
            RegisterForceBuffLoadListen(); // ForceBuffLoadListenHandlers.cs, repro buffloadlisten-force (docs/2171)
            RegisterForceHiddenRoomAmbience(); // ForceHiddenRoomAmbienceHandlers.cs, repro hiddenroomambience-force (docs/4603)
            RegisterTombMummy(); // TombMummyHandlers.cs, docs/607 §3 in-game repro
            RegisterForceUnicornAlarm(); // ForceUnicornAlarmHandlers.cs, docs/2624 forced repro
            RegisterForceSvcAdultPet(); // ForceSvcAdultPetHandlers.cs, repro svcadultpet-force (docs/2139)
            RegisterForceStrayEmptyPick(); // ForceStrayEmptyPickHandlers.cs, docs/5600 forced repro
            RegisterForceChaseVoxName(); // ForceChaseVoxNameHandlers.cs, docs/5603 forced repro
            RegisterForcePregLeaveRefill(); // ForcePregLeaveRefillHandlers.cs, docs/2621 forced repro
            RegisterOutfitStress(); // OutfitStressHandlers.cs
            RegisterForceSnackBowlFunds(); // ForceSnackBowlFundsHandlers.cs, repro snackbowlfunds-force (docs/2141)
            RegisterThumbCensus(); // ThumbCensusHandlers.cs
            RegisterForceGossipPets(); // ForceGossipPetsHandlers.cs, repro gossippets-force (docs/2133)
            RegisterForceSpProtectFlags(); // ForceSpProtectFlagsHandlers.cs, repro spprotectflags-force (docs/4000)
            RegisterForceSpJobYa(); // ForceSpJobYaHandlers.cs, repro spjobya-force (docs/4001)
            RegisterForceSpRoommateCap(); // ForceSpRoommateCapHandlers.cs, repro sproommatecap-force (docs/4002)
            RegisterForceSpBedFit(); // ForceSpBedFitHandlers.cs, repro spbedfit-force (docs/4003)
            RegisterForcePtoPayEvent(); // ForcePtoPayEventHandlers.cs, repro ptopayevent-force (docs/2812)
            RegisterForceOvertimeTone(); // ForceOvertimeToneHandlers.cs, repro overtimetone-force (docs/2814)
            RegisterForceLtrUpdates(); // ForceLtrUpdatesHandlers.cs, repros lostfriendorigin-force / hauntedbothsides-force (docs/3010)
            RegisterForceEaCaches(); // ForceEaCachesHandlers.cs, repros agingscan-force / startdup-force / activeactornull-force (docs/746)
            RegisterBoatGone(); // BoatGoneHandlers.cs
            RegisterForceLetterMailNull(); // ForceLetterMailNullHandlers.cs, repro lettermailnull-force (docs/2529)
            RegisterForceCEventStale(); // ForceCEventStaleHandlers.cs (repro ceventstale-force)
            RegisterForceSchoolOppKeep(); // ForceSchoolOppKeepHandlers.cs (repro schooloppkeep-force)
            RegisterBoatGetOutStress(); // BoatGetOutStressHandlers.cs
            RegisterBoatNoPathRepro(); // BoatNoPathReproHandlers.cs, docs/851
            RegisterForceBarBrawlExit(); // ForceBarBrawlExitHandlers.cs, repro barbrawlexit-force (docs/2566)
            RegisterForceCelebGatePet(); // ForceCelebGatePetHandlers.cs, repro celebgatepet-force (docs/2562)
            RegisterForceFriendVisitDecline(); // ForceFriendVisitDeclineHandlers.cs, repro friendvisitdecline-force (docs/2620)
            RegisterRouteStorm(); // RouteStormHandlers.cs, docs/668
            RegisterWindowReach(); // WindowReachHandlers.cs, docs/714 §6
            RegisterSchoolCensus(); // SchoolCensusHandlers.cs, docs/574 §9
            RegisterSimHealth(); // SimHealthHandlers.cs: soak health census
            RegisterInteractionSweep(); // InteractionSweepHandlers.cs, docs/268
            RegisterFightOrphan(); // FightOrphanHandlers.cs, repro ip-fight-orphan
            RegisterForceWeddingStateCleanup(); // ForceWeddingStateCleanupHandlers.cs, docs/2544
            RegisterSimResetAlarms(); // SimResetAlarmsHandlers.cs, repro sim-reset-alarms (docs/357)
            RegisterServiceLeaveLive(); // ServiceLeaveLiveHandlers.cs, repro service-leave-reset live arms (docs/357 §4)
            RegisterHouseboatLegRepro(); // HouseboatLegReproHandlers.cs, docs/853 §2-§3
            RegisterBoatRoamRepro(); // BoatRoamReproHandlers.cs, docs/853 §4
            RegisterSlotTake(); // SlotTakeHandlers.cs (test-only)
            RegisterDishCensus(); // DishCensusHandlers.cs, docs/652
            RegisterBuskEgg(); // BuskEggHandlers.cs, docs/375 section 6 (TEST-ONLY busker + egg diag)
            RegisterPetRepro(); // PetReproHandlers.cs, docs/656 §6
            RegisterTriggerBattery(); // TriggerBatteryHandlers.cs, docs/653
            RegisterForceBroomPickUsable(); // ForceBroomPickUsableHandlers.cs, repro broompickusable-force (docs/2526)
            RegisterForceForeignDead(); // ForceForeignDeadHandlers.cs, repro foreigndead-force (docs/3602)
            RegisterHangStack(); // HangStackHandlers.cs, TEST-ONLY [HangStack] freeze triggers (docs/885)
            RegisterForceDiscSkillThrow(); // ForceDiscSkillThrowHandlers.cs, repro discskillthrow-force (docs/2746)
            RegisterForceFirewalkSkill(); // ForceFirewalkSkillHandlers.cs, repro firewalkskill-force (docs/2118)
            RegisterForcePanicDrownTimer(); // ForcePanicDrownTimerHandlers.cs, repro panicdrowntimer-force (docs/2747)
            RegisterForcePregMoodUnsub(); // ForcePregMoodUnsubHandlers.cs, repro pregmoodunsub-force (docs/5007)
            RegisterForceRhTryBaby(); // ForceRhTryBabyHandlers.cs, repro rhtrybaby-force (docs/5001)
            RegisterForcePregReveal(); // ForcePregRevealHandlers.cs, repro pregreveal-force (docs/5003)
            RegisterForceTreehouseTrait(); // ForceTreehouseTraitHandlers.cs, repro treehousetrait-force (docs/5004)
            RegisterForceGroupieClear(); // ForceGroupieClearHandlers.cs, repro groupieclear-force (docs/5006)
            RegisterMoveHousehold(); // MoveHouseholdHandlers.cs, repro move-apartment-bp
            RegisterForceOwProbeSpawn(); // ForceOwProbeSpawnHandlers.cs, repro owprobespawn-force (docs/2075)
            RegisterReproJazzParamRemap(); // ReproJazzParamRemapHandlers.cs, repro jazzparamremap-forced (docs/2211)
            RegisterReproSpellChance(); // ReproSpellChanceHandlers.cs, repro spellchance-forced (docs/2229)
            RegisterForceTechnophobeGame(); // ForceTechnophobeGameHandlers.cs, technophobegame forced repro (docs/2600)
            RegisterForceBotCopyRules(); // ForceBotCopyRulesHandlers.cs, repro botcopyrules-force (docs/2203)
            RegisterForceTowelOutdoors(); // ForceTowelOutdoorsHandlers.cs, repro toweloutdoors-force (docs/2160)
            RegisterForceHarpComp(); // ForceHarpCompHandlers.cs, repro harpcomp-force (docs/3403)
            RegisterForceEvIndex(); // ForceEvIndexHandlers.cs, repro evindex-force (docs/3404)
            RegisterForceLotScanOrder(); // ForceLotScanOrderHandlers.cs, repro lotscanorder-force (docs/3405)
            RegisterForceCareerTransferGate(); // ForceCareerTransferGateHandlers.cs, repro careertransfergate-force (docs/3501)
            RegisterForceOppSuppressCards(); // ForceOppSuppressCardsHandlers.cs, repro oppsuppresscards-force (docs/3503)
            RegisterForceOppUpdateFast(); // ForceOppUpdateFastHandlers.cs, repro oppupdatefast-force (docs/3506)
            RegisterForceDishNoiseActor(); // ForceDishNoiseActorHandlers.cs, repro dishnoiseactor-force (docs/5701)
            RegisterForceCookPerf(); // ForceCookPerfHandlers.cs, repros canmakefacts-force / cleanupwasher-force (docs/5702)
            RegisterForceWorldGate(); // ForceWorldGateHandlers.cs, repro worldgate-force (docs/3201)
            RegisterForceReactImmediate(); // ForceReactImmediateHandlers.cs, repro reactimmediate-force (docs/3200)
            RegisterForcePhysEd(); // ForcePhysEdHandlers.cs, repro physedsports-force (docs/3401)
            RegisterForceOppCallTime(); // ForceOppCallTimeHandlers.cs, repro oppcalltime-force (docs/3505)
            RegisterForceGhostJobLoad(); // ForceGhostJobLoadHandlers.cs, repro ghostjobload-force (docs/4801)
            RegisterForceRenoPurchaseFlush(); // ForceRenoPurchaseFlushHandlers.cs, repro renopurchaseflush-force (docs/4902)
            RegisterForceCatPresentLot(); // ForceCatPresentLotHandlers.cs, repro catpresentlot-force (docs/5400)
            RegisterForceTubWooHoo(); // ForceTubWooHooHandlers.cs, forced repros docs/12306
            RegisterForceBonfireSmall(); // ForceBonfireSmallHandlers.cs, docs/12377
            RegisterForceFamilyKeep(); // ForceFamilyKeepHandlers.cs, docs/12379
            RegisterForceTownMatch(); // ForceTownMatchHandlers.cs, repros townmatch-force, townjobs-force (docs/12385)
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

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The fixes (docs/04 F8-F12). Each replaces a game method by copying a hook's MonoMethod header over it before the
    // interpreter compiles it, so they are applied once, at tuning time (Instantiator), before any world loads. A hook
    // calls the original only through an instance stub on its own class that received the original's header.
    // State shared with test tools through AppDomain data (the ts3agent test mod reads and switches it):
    //   ts3fixes.applied (log), ts3fixes.counters (int[]), ts3fixes.switches (name -> bool, overrides the tuning),
    //   ts3fixes.recent (last shortcuts), ts3fixes.moved (every Sim a shortcut moved).
    public static partial class Fixes
    {
        const int kMethodHeader = 40, kNameOffset = 0x18, kSlotOffset = 0x1C;

        static byte[] SwapMethod(MethodBase original, MethodBase replacement, bool keepVirtual = true)  // false: VirtualSwapCheck's old-way pair only
        {
            IntPtr o = original.MethodHandle.Value, r = replacement.MethodHandle.Value;
            byte[] saved = new byte[kMethodHeader], repl = new byte[kMethodHeader];
            Marshal.Copy(o, saved, 0, kMethodHeader);
            Marshal.Copy(r, repl, 0, kMethodHeader);
            if (keepVirtual) KeepVirtual(saved, repl);
            KeepAccess(saved, repl);
            Marshal.Copy(repl, 0, o, kNameOffset);
            Marshal.Copy(repl, kNameOffset + 4, new IntPtr(o.ToInt32() + kNameOffset + 4), kMethodHeader - kNameOffset - 4);
            return saved;
        }

        // docs/536: a virtual original keeps its flags word (+0) and vtable slot (+0x1C bits 12-31). The callvirt resolver
        // (0xE51FC0) reads both from the method a call site names; with the hook's (no VIRTUAL flag) every receiver ran this
        // body and no override did, e.g. every x.Destroy() ran only ScriptObject.Destroy.
        static void KeepVirtual(byte[] saved, byte[] repl)
        {
            if ((BitConverter.ToUInt16(saved, 0) & (ushort)MethodAttributes.Virtual) == 0) return;
            repl[0] = saved[0]; repl[1] = saved[1];
            int slot = (BitConverter.ToInt32(repl, kSlotOffset) & 0xFFF) | (BitConverter.ToInt32(saved, kSlotOffset) & ~0xFFF);
            Array.Copy(BitConverter.GetBytes(slot), 0, repl, kSlotOffset, 4);
        }

        // The original keeps its own access bits (MethodAttributes.MemberAccessMask, flags word bits 0-2); the rest of the
        // flags word stays the hook's (or the original's whole word, KeepVirtual). Before, a hooked private or protected
        // EA method read as public afterwards, so a lookup with NonPublic and without Public (ours, another mod's, EA's)
        // returned null, and a hook's stub read as the target's access. The bits do not change how a call runs: TS3W's
        // Mono 1.2.3 makes no access checks (docs/200 [verified]), and vtable setup reads them only for virtual methods
        // [inferred, Mono 1.2 class.c], whose whole flags word KeepVirtual already keeps. Check: VirtualSwapCheck.
        static void KeepAccess(byte[] saved, byte[] repl)
        {
            const int access = (int)MethodAttributes.MemberAccessMask;  // 7, low byte of the flags word
            repl[0] = (byte)((repl[0] & ~access) | (saved[0] & access));
        }

        public static void Apply()
        {
            if (AppDomain.CurrentDomain.GetData("ts3fixes.applied") != null) return;
            AppDomain.CurrentDomain.SetData("ts3fixes.applied", new List<object>());
            PatchCounters();
            ApplyTaskCountHook();  // first: the setter must not have run yet
            ApplyAutShadowLocHooks();  // next: any localized string before ApplyAutShadow compiles them (inert while autshadow is off)
            Patch(typeof(GoHome), "Run", typeof(GoHomeHook), "RunHook", "RunOrig");
            // RabbitHole.RouteNearEntranceAndEnterRabbitHole: one hook, RheEnterHook (ApplyRhEntryRelax), runs RabbitHoleHook.EnterPre first
            // rhoutside (RabbitHoleDirect.cs, docs/806): the 7-argument overload every RouteOutside call ends in
            Patch(typeof(RabbitHole), "RouteOutside", new Type[] { typeof(Sims3.Gameplay.Actors.Sim), typeof(List<Sims3.Gameplay.Actors.Sim>), typeof(Slot), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(RabbitHoleHook), "OutsideHook", "OutsideOrig");
            Patch(typeof(VisitCommunityLot), "Run", typeof(VisitCommunityLotHook), "RunHook", "RunOrig");
            // spawnfix / spawnoffworld (SpawnFix.cs, docs/857), spawnfix default ON, spawnoffworld default off: a spawn or removal refreshes one spawner, not every spawner in the world
            Patch(typeof(Sims3.Gameplay.Objects.Rewards.CollectionHelperSingleton), "FireEvent", typeof(SpawnFixHook), "FireHook", "FireOrig");
            Patch(typeof(ObjectSpawner), "AddObjectToSpawner", typeof(SpawnFixHook), "AddHook", "AddOrig");
            Patch(typeof(ObjectSpawner), "RemoveObjectFromSpawner", typeof(SpawnFixHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(ObjectSpawner), "ImportContent", new Type[] { typeof(Sims3.SimIFace.CustomContent.ResKeyTable), typeof(Sims3.SimIFace.CustomContent.ObjectIdTable), typeof(Sims3.SimIFace.IPropertyStreamReader) }, typeof(SpawnFixHook), "ImportHook", "ImportOrig");
            Patch(typeof(ObjectSpawner), "TrySpawnObject", typeof(SpawnFixHook), "TrySpawnHook", "TrySpawnOrig");
            Patch(typeof(SpawnerBase), "OnStartup", typeof(SpawnFixHook), "StartHook", "StartOrig");
            Patch(typeof(SpawnerBase), "Dispose", typeof(SpawnFixHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(Sims3.Gameplay.Objects.Fishing.FishingSpotData), "ActivateSpot", typeof(SpawnFixHook), "ActivateHook", "ActivateOrig");
            Patch(typeof(Sims3.Gameplay.Objects.Fishing.FishingSpotData), "DeactivateSpot", typeof(SpawnFixHook), "DeactivateHook", "DeactivateOrig");
            Patch(typeof(VisitLot), "Run", typeof(VisitLotHook), "RunHook", "RunOrig");
            Patch(typeof(GoToLot), "Run", typeof(GoToLotHook), "RunHook", "RunOrig");
            Patch(typeof(GoToCommunityLot), "Run", typeof(GoToCommunityLotHook), "RunHook", "RunOrig");
            ApplyTripSubclasses();
            ApplyMotiveBuf();  // motivebuf (MotiveBuf.cs): pass-through while off
            ApplySocialStc();  // stcsocials (SocialStc.cs): pass-through while off
            ApplyCallCensus();  // callcensus (CallCensus.cs): pass-through, counts only while on
            ApplyUnseenVisitTrip();  // visitcar (UnseenVisitTrip.cs): the visit's driving chance, pass-through unless a Run asked
            // No tuning gate here: Apply runs in Instantiator's static constructor, before the tuning loader sets the [Tunable]
            // fields, so every tuning reads its C# default (docs/124 §17.8). Hooks read their tuning per call; patches that must
            // stay out unless a tuning is on go in ApplyTuned.
            Patch(typeof(Sims3.Gameplay.Actors.SimRoutingComponent).GetNestedType("WalkStyleComparer", BindingFlags.NonPublic), "Compare", typeof(WalkStyleCompareHook), "CompareHook", "CompareOrig");
            Patch(typeof(Sims3.Gameplay.Autonomy.ReactionBroadcaster), "PulseSims", typeof(BroadcasterPulseHook), "PulseHook", "PulseOrig");
            ApplyRouteFixes();
            ApplyRouteBackoff();
            ApplyRouteFailLog();  // docs/226: logging only (routefaillog)
            ApplyDoorGen();       // DoorGen.cs: door-answer generation for ts3native DoorMemoX=3 (switch doorgen, on)
            ApplyDoorShare();     // DoorShare.cs (docs/674): Sim class and shareable door answers for ts3native DoorShare (switch doorshare, off)
            ApplyNearestLot();    // NearestLot.cs (docs/677): nearestlotlazy (on)
            ApplyFglInBound();    // FglInBound.cs (docs/682 §9): FindGoodLocationNearby swap, the indoors stage announced to ts3native [FglInside] (switch fglinbound, off)
            ApplyRouteRelax();    // RouteRelax.cs (docs/675): fglnonescan, fglnnearspot (inside FglInBound.cs's FindGoodLocationNearby swap), followerlasttry (all off)
            ApplyOverwatchStuck(false);
            ApplyOverwatchSpread(false);
            ApplyOwRelRetry(false);   // ApplyOverwatchNotice's own patch picks its hook by kHitchCauseHooks: ApplyTuned
            ApplyOverwatchProbe(false);
            ApplyOwElevIdle(false);   // docs/655 (OwElevIdle.cs)
            ApplyErrorTrapSpread(false);
            ApplyPortalAdaptorLeak();
            ApplyCasGrid();
            ApplyCastFill();        // CastFill.cs, docs/875 (castfill: Create-a-Style pattern bin fill)
            ApplySwapInvokeDiag();  // SwapInvokeDiag.cs, docs/312: the diag kit's ask only; tuning kSwapInvokeDiag in ApplyTuned
            ApplyBlankTns();        // BlankTns.cs, docs/869 (blanktns: names the sender of a blank notice; counts only while off)
            ApplyNoTraitTips();     // NoTraitTips.cs, docs/2013 (notraittips: TraitTipsManager.ShowTraitTip returns at once while on)
            ApplySpatialCache();
            ApplyFewerPlans();
            ApplyCandidateLoops();
            ApplyUnseenTraffic();  // docs/855: npccarexit's hook; unseentraffic lives in ParkingSpotHook / TrafficReleaseHook
            // festivalhidden (FestivalHidden.cs, docs/856), default ON: out-of-season festival objects stay out of autonomy's map
            Patch(typeof(GameObject), "UpdateCommodityInteractionMap", Type.EmptyTypes, typeof(FestivalHiddenHook), "CimHook", "CimOrig");
            // commodmapfast / commodmapshadow (CommodMapFast.cs, docs/313), default off: exact one-pass RemoveObject
            Patch(typeof(Sims3.Gameplay.Autonomy.CommodityInteractionMap), "RemoveObject", new Type[] { typeof(Sims3.Gameplay.Interfaces.IGameObject) }, typeof(CmfHook), "RemoveHook", "RemoveOrig");
            ApplyRefTable();
            ApplySaveNames();  // before ApplyCachedReflection: its probe compiles the serializer
            ApplySaveStacks();  // savestackmap, savestackdump (SaveStackHooks.cs, docs/1016): the task writer and its readers
            ApplyCachedReflection();
            ApplyUiCaches();
            ApplyBuffGridTick();
            ApplyHudUnsub();
            ApplyMapViewKeep();
            ApplyBuyIconLeak();
            ApplyCasRowLeak();  // back 2026-11-11: the two CAS crashes (TS3W 0x00EBAB5B) were its [ThreadStatic] depth field (EA's Mono has no thread statics), now a plain static
            ApplyCompositorLeak();
            ApplyGenealogyGuard();
            ApplyRelRemoveSafe();
            ApplyFamilyInvGhost();
            ApplySellCursorLeak();
            ApplyRelAlarmGuard();
            ApplyMoodDrift();
            ApplyListenerFixes();
            ApplyEventCost();  // docs/545 §5 diagnostics, switch eventcost off
            ApplyWishListenerFixes();
            ApplyBuyCellRecycle();
            ApplyMoodPending();
            ApplyJoyrideCostume();  // docs/546 §4, on
            ApplyAlarmKillLog();  // docs/546 row 5, log only
            ApplySocialFinish();  // docs/546 §9, on
            ApplySocialReceiveFail();  // docs/546 §9, on
            ApplyPetFirePlan();  // docs/546 §10, off by default
            ApplySplashRoof();  // docs/546 §16, off by default (NPCs only)
            // burnttilefloor (docs/277 8.5) rides ApplyMopUnreachable's MopFloor.IsLocationMoppableBySim hook (BtWithhold)
            ApplyShuffleboardBcast();  // docs/546 §17, off by default (leak; exact for every Sim)
            ApplyCookClickListener();  // docs/546 §17, off by default (leak; exact for every Sim)
            ApplyVipRoomRefresh();  // docs/555 §3, off by default (EA throw; exact for every Sim)
            ApplyCourseListener();    // docs/555 §4 (CourseListener.cs)
            ApplyObservatoryMsg();    // docs/555 §6 (ObservatoryMsg.cs)
            ApplyBubblePipeGuard();   // docs/555 §7 (BubblePipeGuard.cs)
            ApplyBuffState();  // docs/557, off by default (per-Sim state on shared Buff objects; exact for one Sim, every Sim)
            ApplyBirthRoute();  // docs/558 §1, off by default (NPC moms only)
            ApplyPutDownPlace();  // docs/558 §2, off by default (NPC parent and child only)
            ApplyStoreWorldEvents();  // docs/557 §4.2, off by default (leak: dead store-object handlers on static World events)
            ApplyBowlingLane();       // docs/559 §3, off by default (BowlingLane.cs)
            ApplyGenieBanish();       // docs/559 §4 (GenieBanish.cs)
            ApplySpaceSimPartner();   // docs/559 §5, §10 (SpaceSimPartner.cs)
            ApplyBandJam();           // docs/559 §6 (BandJam.cs)
            ApplyStatueLine();        // docs/559 §7 (StatueLine.cs)
            ApplyCleanFlag();         // docs/559 §8 (CleanFlag.cs)
            ApplyBirdTvNull();        // docs/559 §9 (BirdTvNull.cs)
            ApplyPhotoBoothFunds();   // docs/561 §2 (PhotoBoothFunds.cs)
            ApplyShellLighting();     // docs/561 §5 (ShellLighting.cs)
            ApplyBonfireSpice();      // docs/561 §6 (BonfireSpice.cs)
            ApplyBoatRoamCap();       // docs/853 §4, ON by default (BoatRoamCap.cs)
            ApplyDjBoothCleanup();    // docs/561 §7 (DjBoothCleanup.cs)
            ApplyVampireHuntGlow();   // docs/561 §7 (VampireHuntGlow.cs)
            ApplyHotTubWoohooFx();    // docs/561 §7 (HotTubWoohooFx.cs)
            ApplyBouncerBribeGuard(); // docs/561 §7 (BouncerBribeGuard.cs)
            ApplyOppDeadListeners();  // docs/562 §1 (OppDeadListeners.cs)
            ApplyDaycareQuit();       // docs/562 §2 (DaycareQuit.cs)
            ApplyPrivateEyeCase();    // docs/562 §5 (PrivateEyeCase.cs)
            ApplyWeddingCancel();    // docs/563 §1 (WeddingCancel.cs)
            ApplyDating();           // docs/2050 (DatingFix.cs): datenpcask, jiltbreakup, dateresult, groupmotiveraise, ceremonylisten (+ hh), attractioncallgate, nemesispartner, phonedatecooldown; after ApplyWeddingCancel: jiltbreakup rides on its WcHook
            ApplyGhostSpawnArgs();    // docs/563 §2 (GhostSpawnArgs.cs)
            ApplyMoveInPartner();    // docs/563 §3 (MoveInPartner.cs)
            ApplyReaperFlow();    // docs/563 §4 (ReaperFlow.cs)
            ApplyPetSaveChess();    // docs/2172 (PetSaveChess.cs): petsavechess, off by default
            ApplyServiceLeave();    // docs/564 §1 (ServiceLeave.cs)
            ApplySimResetAlarms();  // docs/352, docs/357 (SimResetAlarms.cs)
            ApplyVisitGreetAlarm();    // docs/565 §1 (VisitGreetAlarm.cs)
            ApplyFieldTripAdult();    // docs/565 §2 (FieldTripAdult.cs)
            ApplyPenWait();    // docs/939 §2 (PenWait.cs)
            ApplyFlagWait();    // docs/939 §5 (FlagWait.cs)
            ApplyAutonomyFailBlock();    // docs/565 §3 (AutonomyFailBlock.cs)
            ApplyVisitTooLate();    // docs/565 §5 (VisitTooLate.cs)
            ApplySpoonReset();    // docs/565 §6 (SpoonReset.cs)
            ApplyHomeworkHelp();    // docs/565 §7 (HomeworkHelp.cs)
            ApplyGroupTalkStale();    // docs/566 §1 (GroupTalkStale.cs)
            ApplyConvMerge();    // docs/566 §2 (ConvMerge.cs)
            ApplyPortraitPose();    // docs/566 §4 (PortraitPose.cs)
            ApplyPicnicCamera();    // docs/566 §5 (PicnicCamera.cs)
            ApplyUpgradeFailAlarm();    // docs/567 §1 (UpgradeFailAlarm.cs)
            ApplyRepairTimeCache();    // docs/567 §2 (RepairTimeCache.cs)
            ApplyStatueArrowQuit();    // docs/2103 (StatueArrowQuit.cs)
            ApplyBurglarIdle();    // docs/568 §1 (BurglarIdle.cs)
            ApplySituWatch();      // docs/964 (SituWatch.cs): wwagonexit, burglarreact, copbreakleave, off by default
            ApplyBurglarApt();     // docs/866 (BurglarApt.cs)
            ApplyGigWaitLeave();    // docs/568 §2 (GigWaitLeave.cs)
            ApplySculptPose();    // docs/568 §3 (SculptPose.cs)
            ApplyTrainBoost();    // docs/569 §1 (TrainBoost.cs)
            ApplyEatOutsideCount();    // docs/569 §2 (EatOutsideCount.cs)
            ApplyFireActiveJob();    // docs/570 §1 (FireActiveJob.cs)
            ApplyFireTrapCount();    // docs/570 §5 (FireTrapCount.cs)
            ApplyAptPossess();       // docs/863 (AptJobTargets.cs)
            ApplyFireDoorKeep();     // docs/864 (FireDoorKeep.cs)
            ApplyFireNre();          // docs/867 (FireNre.cs)
            ApplyFireCount();        // docs/868 (FireCount.cs)
            ApplyGenerationsLogic(); // docs/571 §1-4 (GenerationsLogic.cs)
            ApplySeasonsLogic();     // docs/571 §5-7 (SeasonsLogic.cs)
            ApplySupernaturalLogic(); // docs/571 §8 (SupernaturalLogic.cs)
            ApplyShowtimeLogic();    // docs/571 §9-11 (ShowtimeLogic.cs)
            ApplyPerfJobMissedListener();  // docs/654 §1 (PerfJobMissedListener.cs)
            ApplyUniversityLogic();  // docs/572 §4-5 (UniversityLogic.cs)
            ApplyIslandParadiseLogic(); // docs/572 §6-7 (IslandParadiseLogic.cs)
            ApplyFutureLogic();      // docs/572 §9-12 (FutureLogic.cs)
            ApplyPetsLogic();        // docs/572 §13-15 (PetsLogic.cs)
            ApplyPhoneLogic();       // docs/573 §1-6 (PhoneLogic.cs)
            ApplyUniTravelLogic();   // docs/573 §7-9 (UniTravelLogic.cs)
            ApplyTravelFix1214();    // docs/2052 (TravelFix1214.cs): earlydepcap, vachomerezone, tripbillsmerge, midlifetripmerge, lasttriptime, tripcostreset, dyingtripend, portalboarding
            ApplySmartPhoneGive();   // docs/573 §10-11 (SmartPhoneGive.cs)
            ApplyHouseholdLogic();   // docs/574 §1-3 (HouseholdLogic.cs)
            ApplyWaSkillsLogic();    // docs/574 §4-7 (WaSkillsLogic.cs)
            ApplyCareerLogic();      // docs/574 §8-9 (CareerLogic.cs)
            ApplyObjectUseLogic();   // docs/575 §2-5 (ObjectUseLogic.cs)
            ApplyInUseLogic();       // docs/576 §2-3 (InUseLogic.cs)
            ApplyInUseDirect();      // docs/961 �7 (InUseDirect.cs): siteatchair / napseat / tileguard (+hh), resetcleanuplog probe, all off; swaps SitHereForEating.Run, Nap.Run, GlobalFunctions.CreateAtGoodLocation, MedicalEmergencyPanic / VomitRainbow / ThrowUpOutside.Run, GuestLeftAlone.AddInteractionToTeleportOutside
            ApplyAutonomyInUseBlock(); // docs/577 §1 (AutonomyInUseBlock.cs)
            ApplyNpcBusyPartner();   // docs/577 §4 (NpcBusyPartner.cs)
            ApplySocialReplanLog();  // docs/577 §2 (SocialReplanLog.cs), logging only
            ApplyBarOrderLog();      // docs/578 §1 (BarOrderLog.cs), logging only
            ApplyPetPutDownWait();   // docs/578 §2 (PetPutDownWait.cs)
            ApplyPuddleReach();   // docs/578 §3 (PuddleReach.cs)
            ApplyMopUnreachable();   // s58 lead (MopUnreachable.cs)
            ApplyPetPuddleTile();   // MopUnreachable.cs
            ApplyInitStackTrace();   // docs/594 §1 (SeasonsHunt594.cs)
            ApplyWeatherStoneListener();   // docs/594 §2 (SeasonsHunt594.cs)
            ApplyRainFires();   // docs/594 §3-4 weathermanagerthrow + rainsheltercheap (SeasonsHunt594b.cs)
            ApplyPondClearScan();   // docs/594 §5 (SeasonsHunt594b.cs)
            ApplySoakedStat();   // docs/594 §6 (SeasonsHunt594b.cs)
            ApplyHoverTrainTest();   // docs/598 §5 (HoverTrain598.cs)
            ApplyNewCarTest();   // docs/598 §6 (NewCar598.cs)
            ApplyOuterwearAutoLoop();   // docs/596 §1 (SeasonsWeather596.cs)
            ApplyOuterwearRestore();   // docs/596 §2 (SeasonsWeather596.cs)
            ApplyQueueProximity();   // docs/597 §2 (SleepQueue597.cs); spoonslavechecks rides spoonreset's SrHook
            ApplySubRouteFail();   // docs/597 §3 (SleepQueue597b.cs)
            ApplyPetWakeBed();   // docs/597 §4 (SleepQueue597b.cs)
            ApplySlaveWakeReason();   // docs/597 §5 (SleepQueue597b.cs)
            ApplyRouteCauseLog();   // docs/580 (RouteCauseLog.cs), logging only
            ApplyScarePriority();   // docs/580 §14 (ScarePriority.cs)
            ApplyGroupChatPriority();   // docs/638 §3 (GroupChatPriority.cs)
            ApplyTrashOutsideFallback();   // docs/646 §2 (TrashOutsideFallback.cs)
            ApplyShuffleboardNpcCap();   // docs/647 (ShuffleboardNpcCap.cs)
            ApplyPaparazziCooldown();   // docs/648 (PaparazziCooldown.cs)
            ApplySandwichAlarm();   // docs/580 §16 (SandwichAlarm.cs)
            ApplyDreamCleanup();   // docs/580 §18 (DreamCleanup.cs), memory only
            ApplyVehicleFxHelper();   // docs/582 §1 (Batch582Logic.cs)
            ApplyPrankDitchEmpty();   // docs/582 §2
            ApplyServiceAssignExit();   // docs/582 §3
            ApplyServiceShowAlarm();   // docs/582 §4
            ApplyMailDogChaser();   // docs/582 §6
            ApplyLifeguardSurvey();   // docs/582 §7
            ApplyMoonRiseListener();   // docs/582 §8
            ApplyHolidayLights();   // docs/582 §9
            ApplyDoorLockOwner();   // docs/582 B4 §1
            ApplyElevatorKitten();   // docs/582 B4 §2
            ApplyElevatorResetRiders();   // docs/582 B4 §3
            ApplyStarLightReset();   // docs/582 B4 §5
            ApplyMoonDialListener();   // docs/582 B4 §6
            ApplySnubListener();   // docs/582 B4 §7
            ApplyElevatorRiderTimeout();   // docs/582 B4 §3b
            ApplyElevatorLightRig();   // docs/658 §7.1 (ElevatorLightRig.cs), off by default; after elevatorresetriders (chains on OnReset)
            ApplyRoleNullGuard();   // docs/582 B5 §1
            ApplyHomeworkSkillBonus();   // docs/582 B5 §2
            ApplyHorseRanchChallenge();   // docs/582 B5 §3
            ApplyDigSiteEmptyPick();   // docs/582 B5 §4
            ApplyOppChainWorld();   // docs/582 B5 §5
            ApplyTeleportCommunityLot();   // docs/582 B5 §6
            ApplyPhotoSubjectStars();   // docs/582 B5 §7
            ApplyResidentSpawnSlot();   // docs/582 B5 §8
            ApplyTalkOccupationChance();   // docs/582 B5 §9
            ApplyShellDoorSummon();   // docs/582 B5 §10
            ApplyDisposeBase();   // docs/582 B6 §1
            ApplyFreshClothingResume();   // docs/582 B6 §3
            ApplyTwinBellyShape();   // docs/582 B6 §4
            ApplyBoatStaleSwimmer();   // docs/582 B7 §1
            ApplyOppCategoryProtect();   // docs/582 B7 §2
            ApplyNoCommercialCar();   // docs/582 B7 §3
            ApplyScavengerNoLot();   // docs/582 B7 §4
            ApplyPartyLotListener();   // docs/582 B7 §5
            ApplyTrashPileImport();   // docs/582 B8 §1
            ApplyCatGymWatch();   // docs/582 B8 §2
            ApplyBadSecretKey();   // docs/582 B8 §3
            ApplyTraitListenerRemove();   // docs/582 B8 §4
            ApplyWeddingListener();   // docs/582 B8 §5
            ApplyPortAskNoHome();   // docs/582 B8 §6
            ApplyLectureBroadcaster();   // docs/582 B8 §7
            ApplyMidlifeWishSave();   // docs/582 B8b §1
            ApplyInnerBeautyOnce();   // docs/582 B8b §2
            ApplyBetrayedNullSim();   // docs/582 B8b §3
            ApplyOppTrackerRelisten();   // docs/582 B8b §5
            ApplyTraitRemoveNull();   // docs/582 B9 §1
            ApplyHomeworkCopyOld();   // docs/582 B9 §2
            ApplyLaundryMoodEach();   // docs/582 B9 §3
            ApplyPartyCleanupNull();   // docs/582 B9 §4
            ApplySafeLocUnhide();   // docs/582 B9 §5
            ApplyMidlifeUiEnding();   // docs/582 B9 §6
            ApplyNemesisNoRomance();   // docs/582 B9 §7
            ApplySpRelCount();   // docs/588 B10 §1-2
            ApplySpCloneDict();   // docs/588 B10 §3
            ApplySpLotLookup();   // docs/588 B10 §4
            ApplySpBucketIndex();   // docs/588 B10 §5
            ApplySpCreateMoveIn();   // docs/588 B10 §6
            ApplySpLotDensity();   // docs/588 B10 §7
            ApplySpRoommateJob();   // docs/588 B10 §8
            ApplySpOccultPick();   // docs/588 B10 §9
            ApplyTownMatch();   // TownMatch.cs (docs/12385): townmatch, townjobs, ON; always swapped, switches read per call
            ApplySpJobAtWork();   // docs/588 B10 §10
            ApplySpRecheck();   // docs/588 B10 §11
            ApplySpPensionPrompt();   // docs/588 B10 §12
            ApplyHhCleanupDup();   // docs/588 B10 §13
            ApplyVirtualHomeShare();   // docs/588 B10 §14
            ApplyCelebAlarmNull();   // docs/588 B10 §15
            ApplyDisposeVirtualSlot();   // docs/588 B10 §16
            ApplyAgingAlarmCancel();   // docs/588 B10 §17
            ApplyVirtualMoveInDup();   // docs/588 B10 §18
            ApplyPetPoolGhost();   // docs/588 B10 §19
            ApplyEatPostOnce();   // docs/589 B11 §1
            ApplyMotiveMultOnce();   // docs/589 B11 §2
            ApplyRhImportCache();    // docs/692 §7 (RhImportCache.cs): rhimportcache, off; rides callcensus's GetRabbitHolesOfType hook
            ApplyTaxiWarm();         // docs/910 part 2 (TaxiWarm.cs): taxiwarm, off; in-play driver cost counters ride NpcDriverPoolHook
            ApplyShoreMemo();        // docs/910 part 3 (ShoreMemo.cs): shorememo, off; swaps World.FindPlacesOnShoreline
            ApplyServiceWarm();      // docs/910 part 7 (ServiceWarm.cs): servicewarm, off; swaps Service.CheckIfSimShouldBeAddedToPool (in-play cost counters)
            ApplyTermLenGuard();     // docs/692 §2 (TermLenGuard.cs): termlenguard, ON by default since the 2026-11-27 import; its decay step is in ApplyMotiveMultOnce's hook
            ApplyFightBroadcastEnd();   // docs/589 B11 §3
            ApplyReactionCopy();   // docs/589 B11 §4
            ApplyCarpoolSchoolSkip();   // docs/589 B11 §5
            ApplyTvSyncAlarm();   // docs/589 B11 §6
            ApplyPhotoFunds();   // docs/589 B11 §7
            ApplyLtrHistoryBits();   // docs/589 B11 §8
            ApplyGoodbyePure();   // docs/589 B11 §9
            ApplyBathCleanup();   // docs/589 B11 §10
            ApplyTvWatchSkill();   // docs/589 B11 §11
            ApplyComputerGameType();   // docs/589 B11 §12
            ApplyMoodTankReset();   // docs/589 B11 §13
            ApplyReactionGrumpy();   // docs/589 B11 §14
            ApplyTrainSimGone();   // docs/589 B11 §15
            ApplyStereoUpgrade();   // docs/589 B11 §16
            ApplyBuffRemoveDelayed();   // docs/589 B11 §17
            ApplyTvDiscListener();   // docs/589 B11 §18
            ApplyFridgeTestNull();   // docs/589 B11 §19
            ApplyCancelPostureDef();   // docs/589 B11 §20
            ApplyFacialIdleWeight();   // docs/589 B11 §21
            ApplyBathSituationFx();   // docs/589 B11 §22
            ApplySocialNoEffect();   // docs/589 B11 §23
            ApplyGuitarGnomeBoost();   // docs/589 B11 §24
            ApplyDistressGate();   // docs/589 B11 §25
            ApplyMoodIdleFlavor();   // docs/589 B11 §26
            ApplyProtestExit();   // docs/590 B2 B12 §1
            ApplyBonfireSmall();  // BonfireSmall.cs (docs/12377): bonfirecold, firepitjoin, ghoststoryend, calljarsfree (ON), read per call
            ApplyFamilyKeep();  // FamilyKeep.cs (docs/12379): revivedmemories, marrysurname, purgeurnhome (ON), read per call
            ApplyJogTerrain();   // docs/590 B3 B12 §2
            ApplyLifeguardQuit();   // docs/590 B4 B12 §3
            ApplyFrolicExit();   // docs/590 B5 B12 §4
            ApplyShooDef();   // docs/590 B6 B12 §5
            ApplyIglooLookats();   // docs/590 B8 B12 §6
            ApplyGoHereBoatList();   // docs/590 B10 B12 §7
            ApplyBouncerRole();   // docs/590 B12 B12 §8
            ApplyTrickSocials();   // docs/590 B13 B12 §9
            ApplyFearFaintUndo();   // docs/590 B13 B12 §10
            ApplyLotPrune();   // docs/590 B14 B12 §11
            ApplyWerewolfFind();   // docs/590 B15 B12 §12
            ApplyCopyHomeworkFx();   // docs/590 A2 B12 §13
            ApplySpellTargetEnd();   // docs/590 A3 B12 §14
            ApplyFoodTrayGrill();   // docs/590 A6 B12 §15
            ApplyCompositionNull();   // docs/590 A7, 591 C8 B12 §16
            ApplyPetDreamTimer();   // docs/590 A10 B12 §17
            ApplyAwkwardScience();   // docs/591 C1 B12 §18
            ApplyChessDefeated();   // docs/591 C2 B12 §19
            ApplyPrivacyOthers();   // docs/591 C4 B12 §20
            ApplyGigMaster();   // docs/591 C5 B12 §21
            ApplyIntMultiple();   // docs/591 C6, 592 S4 B12 §22
            ApplyDoorPrivacyNull();   // docs/591 C7 B12 §23
            ApplyLeafBurnFail();   // docs/591 R1 B12 §24
            ApplyCatchPreyOdds();   // docs/591 R2 B12 §25
            ApplyPicnicAnts();   // docs/591 R3 B12 §26
            ApplyLoyalDogLay();   // docs/591 R5 B12 §27
            ApplyVisitListeners();   // docs/591 R6 B12 §28
            ApplyScienceFxStop();   // docs/591 R7 B12 §29
            ApplyDaycareLiking();   // docs/591 R9 B12 §30
            ApplyKegBreakage();   // docs/591 R10 B12 §31
            ApplyRomanceCooldown();   // docs/591 R11 B12 §32
            ApplyLightCustom();   // docs/591 R12 B12 §33
            ApplyEatPreyCancel();   // docs/591 R13 B12 §34
            ApplyMeltAlarm();   // docs/591 R16 B12 §35
            ApplyNewspaperDef();   // docs/591 R21 B12 §36
            ApplyLeaveConvNull();   // docs/592 S2 B12 §37
            ApplyVacationAlarms();   // docs/592 S3 B12 §38
            ApplyCleanupVfx();   // docs/592 S5 B12 §39
            ApplyLookAtCopy();   // docs/592 S6 B12 §40
            ApplyLottoTooltip();   // docs/592 S8 B12 §41
            ApplyTraitIconDislike();   // docs/592 S9 B12 §42
            ApplyRoleUnprotect();   // docs/592 S11 B12 §43
            ApplyPutDownPlaced();   // docs/592 S13 B12 §44
            ApplyDisplayCaseReset();   // docs/587 EP1 §1
            ApplyNullSituation();   // docs/593 V2 B13 §1
            ApplyLightningWeights();   // docs/593 L1 B13 §2
            ApplyPlantDormantFlip();   // docs/593 G1 B13 §3
            ApplyPlantDormantTime();   // docs/593 G2 B13 §4
            ApplySkateLoop();   // SkateLoop.cs: skateloop (2026-11-26)
            ApplyRinkExit();   // RinkExit.cs: rinkexit (2026-11-27)
            ApplySurfLine();   // SurfLine.cs: surfline (2026-11-27)
            ApplySkateOccult();   // SkateOccult.cs: skateoccult (2026-11-27)
            ApplyPlantShelter();   // plantroofshelter (2026-11-25)
            ApplyHarvestExtras();   // docs/593 H2, H5 B13 §5
            ApplyShroomSlots();   // docs/593 H3 B13 §6
            ApplyHarvestRegion();   // docs/593 H4 B13 §7
            ApplyWellStealCooldown();   // docs/593 B2b B13 §8
            ApplyOppFailCharge();   // docs/593 O1 B13 §9
            ApplyTempForecast();   // docs/593 T1 B13 §10
            ApplyMountFishCost();   // docs/593 F1 B13 §11
            ApplyFirefighterCount();   // docs/593 V8 B13 §13
            ApplyRepairmanSkill();   // docs/593 V9 B13 §14
            ApplyRoundUpReturn();   // docs/593 V3 B13 §15
            ApplyServiceFix();   // docs/2040: policeprank, burglarcriminal, maidactiveonly, repoarrivesettle (+ hh), carpoolreset, maidbonehildaquit, EA service NPC bugs
            ApplyButlerPayAlarm();   // docs/593 V1 B13 §16
            ApplyPetHarvestVfx();   // docs/593 H1 B13 §17
            ApplySuatGradeBonus();   // docs/587 EP1 §2 (was inside the line above's comment, never called; docs/604 §5)
            ApplyPushWaitSkip();   // docs/604 §2 (PushWait604.cs)
            ApplyTreasureSpawnInvDup();   // docs/607 §2 (TreasureSpawn74.cs)
            ApplySarcMummyNpc();   // docs/607 §3 (TreasureSpawn74.cs)
            ApplyMuCreateGuard();   // tomb mummy rows: no second mummy while a row waits (CloudedOtherSimsMummy.cs)
            ApplySpeedSkipLevel();   // docs/609 §2-3 (GameSpeed78.cs): speedskiplevel, speedskipnoactor
            ApplySpeedRecalcLock();   // docs/609 §4 (GameSpeed78.cs)
            ApplySpeedLockOwner();   // docs/609 §5 (GameSpeed78.cs)
            ApplyAlarmZeroPeriod();   // docs/609 §6 (GameSpeed78.cs); also carries the alarmtime stamp (HitchCause.cs)
            ApplyHeartBrokenBcast();   // docs/609 §7 (GameSpeed78.cs)
            ApplySpawnerSkip();   // docs/610 §2 (SpawnerMapTag79.cs); also carries the alarmtime spawn timing (HitchCause.cs)
            ApplyFglPool();   // docs/931 (FglFamily.cs): fglropfloor and the PlaceObjectOnLot census rows
            ApplyMapTagTaskAlive();   // docs/610 §3 (SpawnerMapTag79.cs)
            ApplyLotMgrCallbacks();   // docs/611 §2 (LotCallbacks80.cs)
            ApplyFireplaceHerb();   // docs/611 §3 (LotCallbacks80.cs)
            ApplyRummageBcast();   // docs/611 §4 (LotCallbacks80.cs)
            ApplyStairWaitEnd();   // docs/612 §2 (StairDup82.cs)
            ApplyPrivacyRoom();   // PrivacyRoom.cs
            ApplyPrivacyShoo();   // PrivacyShoo.cs (docs/686 §49)
            ApplyCompatPrecedence();   // docs/328 §7 (CompatResolve.cs): our cleanupvfx / lifeguardquit / stairwaitend on mod overrides that skip the game's method
            ApplySimDisposeLink();   // docs/612 §3 (StairDup82.cs)
            ApplyRhExitUnseen();   // docs/613 §2 (StuckJobs83.cs)
            ApplyRhEntryRelax();   // docs/627 §4 (RhEntry627.cs), after RabbitHoleHook (chains)
            ApplyTipsNpcEnd();   // docs/613 §3 (StuckJobs83.cs)
            ApplyBarPutDownWait();   // docs/614 §1 (Scan84.cs)
            ApplyPutDownSurfaceUse();   // docs/614 §2 (Scan84.cs)
            ApplySwipeRestore();   // docs/614 §3 (Scan84.cs)
            ApplyUnicornSpawnFail();   // docs/614 §4 (Scan84.cs)
            ApplyDataDiscPutBack();   // docs/614 §5 (Scan84.cs)
            ApplySpoilBroadcast();   // docs/615 §1 (Scan85.cs)
            ApplyWeatherStoneRelisten();   // docs/615 §2 (Scan85.cs)
            ApplyBirthdayAgeRecord();   // docs/615 §3 (Scan85.cs)
            ApplyUnseenService();   // docs/628 (UnseenService88.cs)
            ApplyUnseenLoopSkip();   // docs/632 (LoopSkip632.cs)
            ApplyLifeEventIdFirst();   // docs/622 §5 (Hitch622.cs)
            ApplyBuffPausedTimeout();   // docs/622 §7 (Hitch622.cs)
            ApplyTimerAlarmLeak();   // docs/623 §1 (Wishes86.cs)
            ApplyWishFeedbackKeep();   // docs/623 §2 (Wishes86.cs)
            ApplyWishSubjectGone();   // docs/623 §3 (Wishes86.cs)
            ApplyWishUpdateLost();   // docs/623 §4 (Wishes86.cs)
            ApplySocialWorkerPromise();   // docs/623 §5 (Wishes86.cs)
            ApplyWishLikingEmpty();   // docs/923 §1 (WishContent.cs)
            ApplyWishFortuneBranch();   // docs/923 §2 (WishContent.cs)
            ApplyWishFightWinner();   // docs/923 §3 (WishContent.cs)
            ApplyWishCanineLittle();   // docs/923 §4 (WishContent.cs)
            ApplyWishFashionAdvice();   // docs/923 §5 (WishContent.cs)
            ApplyWishGolfRange();       // docs/923 §6 (WishContent.cs)
            ApplyWishLifetimeLoad();    // docs/923 §7 (WishContent.cs)
            ApplyWishMealSubject();     // docs/923 §8 (WishContent.cs)
            ApplyWishTraitRoot();       // docs/923 §9 (WishContent.cs)
            ApplyWishPhotoSale();       // docs/923 §11 (WishContent.cs)
            ApplyWishFullMoon();        // docs/923 §12 (WishContent.cs)
            ApplyWishPetGate();         // docs/923 §13 (WishContent.cs)
            ApplyWishDateRoot();        // docs/923 §14 (WishContent.cs)
            ApplyWishSchoolGate();      // docs/923 §15 (WishContent.cs)
            ApplyWishPromiseDecay();    // docs/923 §16 (WishContent.cs)
            ApplyWishGeyserRift();      // docs/923 §17 (WishContent.cs)
            ApplyAlloc87();   // docs/625 (Alloc87Comparers.cs): enumcmpnobox, alarmcmpnobox
            ApplyMegaphoneRun();   // docs/608 §2 (WalkStyleLeak77.cs)
            ApplyDragonCurseRun();   // docs/608 §3 (WalkStyleLeak77.cs)
            ApplyMermaidSharkNull();   // docs/587 EP1 §3
            ApplyJetpackFlyHereCleanup();   // docs/587 EP1 §4
            ApplyNaniteRouteFail();   // docs/587 EP1 §5
            ApplySpringDanceClear();   // docs/587 EP1 §6
            ApplyNectarCopyLevel10();   // docs/587 EP1 §7
            ApplyHarvestEatVfx();   // docs/587 EP1 §8
            ApplyBuffetEmptyPick();   // docs/587 EP1 §9
            ApplyKrakenFriendSailor();   // docs/587 EP1 §10
            ApplyMummyCurseTrait();   // docs/587 EP1 §12
            ApplyBullRiderCleanup();   // docs/587 EP1 §13
            ApplyBroomTipPerformer();   // docs/587 EP1 §14
            ApplyBalancingBallCareer();   // docs/587 EP1 §15
            ApplyElvisGnome();   // docs/587 EP1 §16
            ApplyCatToyPickerRel();   // docs/587 EP1 §17
            ApplyGourmetPetRecipe();   // docs/587 EP1 §18
            ApplyChipComponents();   // docs/587 EP1 §19
            ApplyNaniteMerge();   // docs/587 EP1 §20
            ApplyConsignmentLastDay();   // docs/587 EP2 §7.1
            ApplyBartendingHourlyPay();   // docs/587 EP2 §7.2
            ApplyInfluenceFollowerBonus();   // docs/587 EP2 §7.3
            ApplyBroomArenaChoice();   // docs/587 EP2 §7.4
            ApplyFortuneTellerScamOdds();   // docs/587 EP3 §8.1
            ApplyConsignmentSkillCurve();   // docs/587 EP3 §8.2
            ApplyConsignmentStockLeak();   // docs/587 EP3 §8.3
            ApplyHerbQualityFloor();   // docs/587 EP3 §8.4
            ApplySnackBowlSlobVfx();   // docs/587 EP3 §8.5
            ApplyWorldPondSkateTest();   // docs/587 EP3 §8.6
            ApplyPingPongOpponent();   // docs/587 EP3 §8.7
            ApplyMermaidDehydrateLook();   // docs/587 EP3 §8.8
            ApplyMeteorMagnetOrphan();   // docs/587 EP3 §8.9
            ApplyDaycareLateAlarm();   // docs/587 EP3 §8.10
            ApplyBoxOfMysteryWooHoo();   // docs/587 EP3 §8.11
            ApplyBodySculptorWeight();   // docs/587 EP3 §8.12
            ApplyNectarConsignValue();   // docs/587 EP3 §8.13
            ApplyStrayGnomeTns();   // docs/587 EP3 §8.14
            ApplyDogSwimSlots();   // docs/587 EP4 §9.1
            ApplyFragmentReconstruct();   // docs/587 EP4 §9.2
            ApplyLabObjectPush();   // docs/587 EP4 §9.3
            ApplyBusinessPlannerRun();   // docs/587 EP4 §9.4
            ApplyFutureDescendantSize0();   // docs/587 EP4 §9.5
            ApplyJungleGymExitQueue();   // docs/587 EP4 §10.1
            ApplyWildHorseLot();   // docs/587 EP4 §10.2
            ApplySpawnPop();  // docs/2043: npcanimalbigpark, occultpopdenom, mausoleumghostguard (default ON), EA spawn and population bugs, NPC only
            ApplyStrayCap();  // docs/2051: straycap (default ON), EA's stray and wild animal pool caps authoritative; trims ride strayleave's and wildlotskip's hooks
            ApplyHarvesterUnripe();   // docs/587 EP4 §10.3
            ApplyHotTubSeatPosture();   // docs/587 EP4 §10.4
            ApplyTeenPartyBreakUp();   // docs/587 EP4 §10.5
            ApplyDogSwimAroundList();   // docs/587 EP4 §10.6
            ApplyTutorBalloonAlarm();   // docs/587 EP4 §10.7
            ApplyOneShotVfx();   // docs/587 EP5 §11.1
            ApplyEpBatch5b();   // docs/587 EP5 §11.2
            ApplyBuffFix();  // docs/2041: fulfilledaxis, zeromoodbuffs, meditatementalcat, singedreact, travelbuffsideeffects (+ hh), EA buff and moodlet bugs
            ApplySocialRel();  // docs/2026: ltrgainloss, kissmakeupliking, petbffactor, stcdecayoffender, contextswitchfun, petbonushuman, dislikeschildrenvisit (+ hh), EA social and relationship bugs
            ApplyTubWooHoo();  // TubWooHoo.cs (docs/12306): tubboombox, woohoopartnernext, both ON, read per call
            ApplyMathScan();  // docs/2028: consignfeedbackscale, hecklefailscale, ufogemweights, horsethoughtballoon (+ hh), EA chance-scale and weight-list bugs
            ApplyReactions();  // docs/2029: vampiredangeronenter (off), shycountfilter (off), evilfirelaugh, dancetargetexit, interviewanims, mournguard, heartbrokentravel (+ hh), EA reaction and behaviour bugs
            ApplySocialAvail();  // docs/2032: saaallgroups, akttfix, juicedromance, frankentopicbot (+ hh), EA social availability bugs
            ApplyLtwFix();  // docs/2031: ltwcashcount, bsltwguard, ltwretest, ltwrecurse, ltwcountnull, ltwcareerhighest (+ hh), EA lifetime wish bugs
            ApplyLifeStageFix();  // docs/2037: resurrectmarryable, npcageoccult, twingenderdraw, lifefruitextend, tripregnancymerge, supervampelder, petaginground (+ hh), lifespantext, EA life-stage bugs
            ApplyCareerFix();  // docs/2035: careerclonefresh, reportsalarmkeep, skillstipendload, xplossbuffs, overmaxgoal, embezzleclamp (+ hh), EA career bugs
            ApplySeasonFix1214();  // docs/2045: kissboothpay, lovetesteroccult, giftodds (off), giftpileempty, snowdayoff, snowballhitchance, insideoutsidespam (+ hh), vaccinationfill, EA Seasons bugs
            ApplyTraitScan();  // docs/2027: traitinheritweight, traitrandomweight, lovestoswimscuba, traitrollconflicts, couchpotatojog, hydrophobicpetpuddle (+ hh), EA trait bugs
            ApplyEpBatch6();   // docs/587 EP6 §12.1
            ApplyOccultFix();  // docs/2036: vampcuretrait, curebite, zombieflagswap, werewolfvoice, mermaidtimer (+ hh), zombiegohomehh, brainfreezechance, EA occult bugs
            ApplyAutonomyFix();  // docs/2034: funexittest, bedtimeenergydesire, resortpoolhygiene, decayfreezerestore (+ hh), EA autonomy and motive bugs
            ApplyStoreBatch1();   // docs/587 store §13
            ApplyEaBugs500();   // docs/500, default ON since the 2026-12-10 import (playpenflags, voodoobindwait, saunawoohoopreg, lotentrypet, horselotentry)
            ApplySocialRules();  // docs/2023: socialruleties (reply rule ties in a defined order), socialdesiretarget (desired social commodity per target) (+ hh)
            ApplyLeftovers();  // docs/2033: traitlearnempty (+ hh), EA bug: an empty target-trait list blocks trait learning
            ApplyPetFix();  // docs/2038: horsethrowrider, horsemountltr, horsesleepspot, shoostrayroute, littledoggreet, littledoggrowl, litterboxnausea, feedtreatskittish, lazyracing (+ hh), EA pet bugs
            ApplyFamilyFix();  // docs/2030: marrymovefunds, movesharegiver, inlawmarriedonly, newbornparentltr, paparazzizeroweight (+ hh), EA family-tie, moving-money and paparazzi bugs
            ApplyMoveFix();  // docs/2042: marrymovehomevalue, marrymoveinventory, boardingmovein, automovelotpick, privatelotcarpool, automoveinventory, kickoutofflot, movebiokeep (+ hh), EA household-move bugs
            ApplyMoveHang();  // docs/2048: movefinish, movereachguard (+ hh), moveflagkeep, household moves that end in place or never end
            ApplySeasonsFix1215();  // docs/2064 (SeasonsFix1215.cs): springdancemail, ON (EA bugs, hh twins ON)
            ApplyDaycareFix1215();  // docs/2065 (DaycareFix1215.cs): problemchildclear, ON (EA bug, hh twin ON)
            ApplyGhostHunterFix1215();  // docs/2069 (GhostHunterFix1215.cs): ghosthunterscan, ON (EA bug, hh twin ON)
            ApplyPerformerFix1216();  // docs/2073 (PerformerFix1216.cs): performernoshow, ON (EA bug, hh twin ON)
            OsBuPatch();          // docs/handoff/clouded-butler-1228.md
            ApplyOsFv();          // docs/12392: homeless visitors (CloudedOtherSimsVisitor.cs)
            ApplyFakeMetaSeen();  // docs/854: fakemetaseen / fakemetabackoff (ON since the 2026-12-10 import): fake meta-autonomy NPCs only onto seen / not failing lots
            ApplyPlaceholderUnseen();  // docs/854: placeholderunseen (opt-in, NPC households): children stay placeholders on unseen home lots
            ApplyDeadTuning();  // docs/2024: consignskillcurve, studybuffbonus, geniusiqboost, lunacychance (+ hh)
            ApplyAwardKeep();  // docs/546 §11, off by default
            ApplyEventRouteRetry();  // docs/546 §11, docs/548, off by default (ceremonyspot, eventcrowdring, eventrouteretry)
            ApplySimFestKeep();  // docs/546 §11, off by default
            ApplyWeddingArchKeep();  // docs/546 §12, off by default
            ApplyWeddingCleanup();  // WeddingCleanup.cs, default on (EA CleanUp NRE guard)
            ApplyGraduationKeep();  // docs/546 §12, off by default (hsgradkeep, unigradkeep)
            ApplyBoardingRefund();  // docs/546 §12, off by default
            ApplyBoobyTrapSnitch();  // docs/2149 (BoobyTrapSnitch.cs): boobytrapsnitch / boobytrapsnitchhh, off
            ApplyHiddenRoomNpc();  // docs/552, off by default (no hook: a sweep alarm started at world load)
            ApplyHiddenRoomSpawn();  // docs/552, off by default (hiddenroomspawn)
            ApplyAptLeave();  // docs/553, off by default (household guests: exact, deferred to the real lot exit)
            ApplyPartyFixes();  // docs/554, off by default (partyoutcome, partymotive)
            ApplyComboRabbitHole();  // docs/551, off by default (comboprotest, combovenue, combosituation, combojob, comboprotestlot, comboopp)
            ApplyFilterGridLeak();
            ApplyCasPuckLeak();
            ApplyCasExitSweep();
            ApplySeasonListener();
            ApplyNameCache();
            ApplyScriptHotSpots();
            ApplyVenueMemo();
            ApplyExactMemos();  // lane L4 1115: permamemo, buffremovenoop, catnamecache (ExactMemos.cs), off by default
            ApplySimDescIndex();  // docs/359: simdescindex (SimDescIndex.cs), off by default
            ApplyLwish();  // docs/695: lwishlog (LifetimeWishCost.cs), diagnostics only, off by default
            ApplyWriterMemos();  // docs/275 Z1 zdemptyout + M1 decaymemo (WriterMemos.cs), off by default
            ApplyDoorMirror();
            ApplyLaneSnap();  // docs/807: unseenlanesnap (ON 2026-11-20, unseen townies): portal other-lane replans
            ApplyNearVenue();  // docs/805: nearvenue (ON 2026-11-20, townies only); before ApplyAutShadow, which reads Lot's callees
            ApplyIceCreamDirect();  // docs/805: icecreamdirect (ON 2026-11-20): an unseen ice cream truck skips its plan and drive
            ApplyAutShadow();
            ApplyAutRoomMemo();  // docs/97 AM-1 H1-H3/H5 (AutRoomMemo.cs), off by default; after AutShadow (rides on its IsAllowedInRoom swap)
            ApplyBcastOrder();       // BcastOrder.cs (docs/3208): bcastorder, on; must stay BEFORE ApplyAutOffload so AutBcastHook wraps it (its RadiusOrig gets our same set)
            ApplyAutOffload();
            ApplyReplanDefer();
            ApplyUnseenThrottle();
            ApplyStreetParkingListen();   // docs/651 §4 (StreetParkingListen.cs; its spot part rides on UnseenThrottle's hook)
            ApplyEaSpread();
            ApplySeasonMarkerCache();
            ApplyRouteSources();
            ApplySpawnCap();  // docs/147 §5 D1, off by default (spawncapcount, spawncapprobe)
            ApplyRouteLen();  // docs/246 §6 counters 1/3/4, diagnostic, off (routelen)
            ApplyDisposeSpread();
            ApplyMemAlive();
            ApplyUfFinish();  // docs/1016 §13.1: the landing place for old saves only; the hook goes in from ApplyTuned (ApplyUfFinishHook)
            ApplySavedStacks();  // docs/242
            ApplyPosturePop();
            ApplySeasonImposter();
            ApplyEaFixes();
            ApplyDeadRefs();
            ApplyEaVacation();
            ApplyCompaction();  // docs/204: hooks only with ts3native [Compaction] Enabled=1 or 2
            ApplyCasTrimKeep();  // docs/539: hooks only with [CasTrim] save hooks in native
            ApplyUnseenOutfitDefer();  // issue #451, ON by default (UnseenOutfitDefer.cs)
            ApplyTagUnseen();          // docs/60 §3 (TagUnseen.cs), off by default
            ApplyPicnicExit();         // docs/645 §1 (PicnicExit.cs), off by default
            ApplyPoolFailMemo();       // docs/645 §2 (PoolFailMemo.cs), off by default
            ApplyUnseenOutfitNoSpin();  // docs/809, ON 2026-11-20, needs unseenoutfitdefer (UnseenOutfitNoSpin.cs)
            ApplyFarInst();  // FS-5 one-instance guard (FarInst.cs, docs/340 sec 6.3), farsimoneinst off; inside InstProbe's Instantiate hook
            ApplyInstProbe();  // docs/325, measurement only, off (InstProbe.cs); last: its Instantiate hooks wrap the others
            ApplyFarSim();  // docs/345 far-Sim shadow (FarSimShadow.cs), off; no hooks, a world-load handler only
            ApplyCleanDefer();    // docs/686 §45 (CleanDefer.cs): cleandefer / cleandeferhh / cleandeferlog, off by default; swaps Toilet.Clean.Run
            ApplyBalloonDepth();  // docs/970 �6 (BalloonDepth.cs): balloondepth, off by default; swaps IdleManager.ChooseBalloon
            ApplyFollowVeh();     // docs/886 (FollowVeh.cs): followveh / followvehhh, off by default; swaps SimRoutingComponent.DoRouteWithFollowers
            ApplyStab1205();      // docs/993 (Stab1205.cs): whackwatchnull (swaps WhackASupernatural.Watch.Run), horsejumploop / horsejumploophh (swaps HorseJump.Jump.Cleanup), all off by default. errfirstlog lives in ErrorTrapLoopHook
            ApplySeatClash();          // docs/686 §42 (SeatClash.cs): seatclash / seatclashhh / seatclashlog, seatclash and seatclashhh ON, seatclashlog and seatclasharrive off (the probe counts either way); swaps ChairDining / ChairBarStool.RouteToForSitting, ChairDining.CanScootBack (after doorseat's: theirs answers first), GameObject.PushSimsFromFootprint, EatingSurfaceImpl.GetClosestFreeSlotPair
            ApplyMopClaim();           // docs/686 §43 (MopClaim.cs): mopclaim / mopclaimhh / mopclaimlog, mopclaim ON, mopclaimhh and mopclaimlog off (the probe counts either way); swaps Terrain.PuddleInteraction.GetClosestPuddle, Terrain.Mopping.Run
            ApplySibFix();             // docs/950 (SibFix.cs): turnrealwalk, the reproduced docs/905 sibling lead
            ApplyFamilyBath();    // docs/686 §44 (FamilyBath.cs): familybath / familybathhh / familybathlog, familybath and familybathhh ON, familybathlog off (changes an EA rule for household members, never past a player lock); swaps GenericPrivacySituation.OtherSimCanIgnorePrivacy
            ApplyMoneyFix1214();  // docs/2047 (MoneyFix1214.cs): designerfunds, ON; Interior Designer renovation funds (AvailableFunds, the World funds query, CouldChangeBalance)
            ApplyCelFix1214();  // docs/2054 (CelFix1214.cs): impressdecayonce, ON (EA bugs, hh twins ON)
            ApplyCloudedBorn();    // docs/370 P2 (CloudedBorn.cs): cloudedborn, off; world-load handler + pre-hooks Lot.MoveIn, LotManager.SelectRandomLotForNPCMoveIn, RealEstateManager.ChooseLot, MovingDialog.Show (inert without native born lots)
            ApplyOppFix1215();  // docs/2060 (OppFix1215.cs): oppshareditems, ON (EA bug, hh twin ON)
            ApplyCloudedVenues();  // docs/370 sec. 43 (CloudedVenues.cs): kCloudedVenues, off; destination page-in hooks
            ApplyFrozenEditTown();  // docs/399 S6 (CloudedFrozenPageOut.cs): Edit Town place / move / lot type / bulldoze mark the changed lot dirty; the hooks do nothing unless kCloudedFrozenPageOut
            ApplyImaginaryFriendFix1215();  // docs/2057 (ImaginaryFriendFix1215.cs): cuddledollload, ON (EA bug, hh twin ON)
            ApplyFairyFix1215();  // docs/2059 (FairyFix1215.cs): fairygiftweights, fairypartymood, ON (EA bugs, hh twins ON)
            ApplyCloudedProxy();   // docs/370 sec. 52 (CloudedProxy.cs): pre-hook CareerManager.OnLoadFixup (rabbit-hole job hold; inert without a born proxy row)
            // ApplyCloudedRabbitHoleHousehold (docs/370 sec. 74) runs in ApplyTuned: it is gated on kCloudedRabbitHoleHousehold, which Apply cannot read
            ApplyFoodData();  // docs/2049 (FoodData.cs): registeradultonly, putawaydestroy (+ hh); ingrpickfirst rides ApplyFood's UseUpIngredientsForOneServing swap; data items at world load
            ApplyFood();  // docs/2044 (FoodFix.cs): foodenhancekeep, menumavenbuff, naturalcooklearn, vegretchtest, foodstandveg, culinarydiscount, nectarmealstack, restaurantcompanionmeal, butlerfridge (+ hh), favfoodrange; Restaurant.GetCostForSim is swapped once (RhHhCostHook): ApplyCloudedRabbitHoleHousehold (ApplyTuned, later) skips its own swap when sFodCostOwn
            ApplyCloudedRabbitHoleLive();   // docs/370 sec. 68 (CloudedRabbitHoleLive.cs): rabbit-hole query / job-list page-in, GetJob held-Sim guard (inert while no rabbit-hole row is out)
            ApplyShowFix1215();  // docs/2063 (ShowFix1215.cs): giganorphan, ON (EA bug, hh twin ON)
            ApplyVisitWant();  // cloudedvisit (VisitWant.cs), ON: a refused visit menu pages the home in
            ApplyUnloadDesim();    // docs/370 sec. 42 (UnloadDesim.cs): unloaddesim, off; pre-hooks SimDescription.Instantiate(Lot|Vector3)/InstantiateOffScreen(Lot), Sim.MakeSimGoHome (inert without born lots)
            ApplyCloudedSaveLoad();  // docs/370 10.1 (CloudedSaveLoad.cs): cloudedsaveload, off; pre-hooks ScriptCore.LoadSaveManager.EndLoadObjects, LoadSaveManager.SaveGame/SaveTravel (pass-through without deferred lots)
            ApplyLiveCensus();  // docs/1002 §4 (LiveCensus.cs): livecensus, off, test-only; world-liveness census, read-only alarms
            ApplyCloudedCensus();  // docs/370 P1 (CloudedCensus.cs): cloudedcensus, off; measurement only, a world-load handler
        }

        // issue #92 (docs/130 §11): each extra hook on one method is one more interpreter frame on every call through it.
        // Read-back for queues (repro hookflat-readback, reflect_call, in world: ApplyTuned patches after Apply): the methods
        // that carry more than one of our hooks.
        public static string StackedHooks()
        {
            List<string> stacked = new List<string>();
            foreach (List<Type> hs in sHooksOn.Values)
                if (hs.Count > 1) stacked.Add(string.Join("+", hs.ConvertAll<string>(delegate(Type h) { return h.Name; }).ToArray()));
            return "stacked hooks: " + stacked.Count + " methods" + (stacked.Count > 0 ? ": " + string.Join(", ", stacked.ToArray()) : "");
        }

        // Patches that go in only when a tuning is on (docs/124 §17.8): Apply cannot read tunings (C# defaults there), so these
        // run once the tuning is set: at app startup when the tuning was already parsed (kInstantiator True: every
        // ts3fixes tuning sets it), else at the first world load. Each logs "tuned: <tuning> on: <what> patched|MISSING";
        // queue.ts fails a job on a MISSING line. A target the interpreter already compiled is refused (Patch), never swapped.
        static bool sTunedDone;
        internal static void ApplyTuned(string when)
        {
            if (sTunedDone) return;
            sTunedDone = true;
            AppliedLog().Add("tuned: tuning-gated patches at " + when + (Instantiator.TuningSet ? "" : " (tuning not set: kInstantiator False)"));
            ShortcutLog("save-barrier: kCloudedSaveQueue=" + (Instantiator.kCloudedSaveQueue ? 1 : 0) + (sQuitHooksHeld ? " quit hooks applied" : " ERROR quit hooks NOT applied: a quit can drop a queued save"));   // DisposeSpread.cs: here, the tuning is loaded
            ApplyWeddingStateCleanup();     // WeddingStateCleanup.cs (docs/2544): weddingstatecleanup, ON; swaps WeddingCeremony.RouteToWeddingArch/GatherRound.CleanUp only when on at load
            ApplyVenueScore();
            ApplySeashellFade();  // SeashellFade.cs (docs/2154): seashellfade, ON (EA intent); swaps Seashell.CollectSeaShellCommon only when on at load
            ApplySnorkelShellCount();  // SnorkelShellCount.cs (docs/2151): snorkelshellcount, ON (EA intent); swaps Snorkeling.GiveObject and MakeSeaShell only when on at load
            ApplyWakePark();
            ApplyUnseenLoopSkipStep();   // docs/632 option (a), after WakePark: its WaitForExitReason hook chains under ours
            ApplyAutLiveB14();
            ApplyHitchCause();
            if (Instantiator.kRecloudWriteProbe) ApplyWriteProbe();   // docs/12394, log only
            if (ShortcutOn("cloudedborn")) ApplyReadSlice();   // docs/370 §155 (CloudedReadSlice.cs): pass-through unless a sliced preload lot's begin is armed
            ApplyOverwatchNotice(false);   // was in Apply, where kHitchCauseHooks read false: OwResetHook always (2026-12-08 apply-tuning-gate); sole hook of ResetTask.OnPerform, so no order to keep
            ApplySwapInvokeDiagTuned();    // kSwapInvokeDiag: Apply saw false, so only the diag kit's ask patched (sole hook of MonoMethod.Invoke)
            ApplyDesignerCookMetric(); // DesignerCookMetric.cs (docs/2226): designercookmetric, off; swaps InteriorDesigner+Renovation.Metric_Trait_NaturalCook only when on
            ApplyRegRoleNull();        // docs/2280 (RegRoleNull.cs): regrolenull, ON (EA intent); swaps ShoppingRegister.BuyWithRegister.TryGetRegister only when on at load
            ApplyPaparazziRadius();    // PaparazziRadius.cs (docs/960 �4.6): paparazziradius, off; swaps FollowCelebrity.RouteCloseToSim
            ApplyCarpetFailMemo();     // CarpetFailMemo.cs (docs/960 �4.4): carpetfailmemo / carpetfailmemohh, off; swaps Sim+PetPlayOnCarpet.GetCarpetLocation
            ApplyNullSimGuard();       // docs/2235 (NullSimGuard.cs): boatsamenull / daycaresitnull, ON (EA intent); swaps Boat.AreSimsUsingTheSameBoat / DaycareSituation.GetDaycareSituationForSim only when on at load
            ApplyDishBcastEnd();       // DishBcastEnd.cs (docs/2450): dishbcastend, ON (EA intent); swaps ServingContainer.Dispose
            ApplyContemplateRoom();     // ContemplateRoom.cs (docs/2430): contemplateroom / contemplateroomhh, on; swaps ContemplateSomethingAutonomous+Definition.Test
            ApplyBeeAttackStale();     // docs/2345 (BeeAttackStale.cs): beeattackstale (+hh), ON (EA intent); swaps BeekeepingBox Feed / Clean / Harvest / SmokeOut Definition.Test and DoReset
            ApplyHotCallCensus();      // HotCallCensus.cs (docs/960): FindGoodLocation / Queries.GetObjects caller census, swaps only with tuning kHotCallCensus (off)
            ApplyMusicBoxReset();      // docs/2411 (MusicBoxReset.cs): musicboxreset, ON (EA intent); swaps MusicBox.DoReset
            ApplyStandWait();          // docs/686 (StandWait.cs): standwaitfix / standwaitfixhh, and §7 standwaitlocked / standwaitlockedhh (StandWaitLocked.cs), off by default (counts either way)
            ApplyUfFinishHook();       // docs/202 §3.4.2 (UnseenFallbackFinish.cs): unseenfbfinish, off; swaps FollowSubPathRouteAction.PerformAction only when it is on at load (docs/1016 §13.1)
            ApplyStairFlow();          // docs/686 §32 (StairFlow.cs): stairflow / stairflowhh, stairtimelog, off by default (counts either way); swaps FollowRouteAction.PerformRoute and PortalAnimateThroughAction.UseStartAnimWhenExitingPortal
            ApplyLadderKeep();         // docs/992 (LadderKeep.cs): ladderkeep / spiralkeep, off by default (counts either way); swaps PortalAnimateThroughAction.ForceReplan
            ApplyReactOverlay();       // docs/686 §26 (ReactOverlay.cs): reactoverlay / reactoverlayhh, off by default (counts either way); swaps Sim.PlayReaction
            ApplyPetIdleTrace();       // docs/891 §7 (PetIdleTrace.cs): petidletrace, off; swaps Sim.ChooseStandingIdle only when kPetIdleTrace is True at load
            ApplyShareLanes();         // docs/686 §8 (ShareLanes.cs): sharelanes / laddershare / spiralshare ON, simpass / angleentry and the household switches off by default (counts either way)
            ApplyBlockedUse();         // docs/686 §10 (BlockedUse.cs): blockeduse ON, blockedusehh off by default (counts either way)
            ApplyLifeguardRelist();    // LifeguardRelist.cs (docs/2257): lifeguardrelist ON; swaps Lifeguard.PanicAttack.Cleanup, FakeInjury.Cleanup and BeachSurvey.GetLifeguardEventCandidates only when on at load
            ApplyHiddenRoomAmbience();  // HiddenRoomAmbience.cs (docs/4603): hiddenroomambience, ON (EA intent); hooks go in only when on at load
            ApplyMakeBedBoth();        // docs/686 §13 (MakeBedBoth.cs): makebedboth ON, makebedbothhh off by default (counts either way)
            ApplyRakePick();            // RakePick.cs (docs/2503): rakepick and rakepickhh ON (restore EA intent); swaps LeafPile.AutonomousRake.Definition.Test only when one is on at load
            ApplyBroomPickUsable();     // BroomPickUsable.cs (docs/2526): broompickusable, off; swaps Sim.GetBroomOrMostExpensiveUsableVehicle only when on at load
            ApplyTechnophobeGame();  // TechnophobeGame.cs (docs/2600): technophobegame, ON; swaps the computer/poker/tablet game LoopDel only when on at load
            ApplyBarBrawlExit();   // BarBrawlExit.cs (docs/2566): barbrawlexit, ON; swaps BarBrawlSituation+StartBrawl.Cleanup only when on at load
            ApplyUnicornAlarm();  // UnicornAlarm.cs (docs/2624): unicornalarm, ON (restores EA intent); hook only when on at load
            ApplyCooldownQuit();  // CooldownQuit.cs (docs/2132): cooldownquit, ON (restores EA intent); handlers / hooks only when on at load
            ApplyFishFeeder();  // FishFeeder.cs (docs/2129): fishfeeder, ON (restores EA intent); handlers / hooks only when on at load
            ApplyLeftoverSoonest();    // LeftoverSoonest.cs (docs/2186): leftoversoonest, on; swaps Fridge_EatLeftovers.Init only when on at load
            ApplyNpcPartyStatic();  // NpcPartyStatic.cs (docs/2126): npcpartystatic, ON (restores EA intent); handlers / hooks only when on at load
            ApplySteadyGigNull();  // SteadyGigNull.cs (docs/2757): steadygignull, ON; swaps PerformanceCareer.GetSteadyGigProprietors only when on at load
            ApplyShellBottle();  // ShellBottle.cs (docs/2951): shellbottle, ON; swaps ChallengeDelegateFunctions.ForcedMatchSeashellTypeIfNotBottle only when on at load
            ApplyFairyAuraOverlap(); // FairyAuraOverlap.cs (docs/3300): fairyauraoverlap, ON; swaps BuffAuraInstanceBase.OnExitBroadcastCallback only when on at load
            ApplyPetFoodTest(); // PetFoodTest.cs (docs/3301): petfoodtest, ON; swaps PetFood+FeedPetGourmetFood+Definition.Test only when on at load
            ApplyCaregiverMonitorLazy();  // CaregiverMonitorLazy.cs (docs/4104): caregivermonitorlazy, ON; swaps CaregiverRoutingMonitor.StartMonitoring(Household, Lot) only when on at load
            ApplyHhBirthCap();  // HhBirthCap.cs (docs/3803): hhbirthcap ON; swaps Household.GetAllowableNumChildren only when on at load
            ApplyHomeCountMemo();      // HomeCountMemo.cs (docs/4304): homecountmemo, ON (performance); swaps Sim.CalculateNumSimsAtHomeOrGoingHome only when on at load
            ApplySocialTipReset();  // SocialTipReset.cs (docs/4400): socialtipreset, ON; swaps SocialComponent.AddSocials and SocialInteractionA.Definition.Test only when on at load
            ApplyShortNameGuard();  // ShortNameGuard.cs (docs/4401): shortnameguard, ON; swaps InteractionDefinitionUtilities.GuessShortInteractionNameFromType only when on at load
            ApplyPieCacheFacts();  // PieCacheFacts.cs (docs/4405): piecachefacts, ON; swaps GameObject.OnPick and Autonomy.CacheValuesToOptimizeTestFunctions only when on at load
            ApplyRandomCallRecheck();  // RandomCallRecheck.cs (docs/3604): randomcallrecheck, ON; swaps PhoneCall.Pickup only when on at load
            ApplyPhoneListFast();  // PhoneListFast.cs (docs/3608): phonelistfast, partyinviteeset, ON; swaps the phone contact-list builders only when on at load
            ApplyChaseVoxName();  // ChaseVoxName.cs (docs/5603): chasevoxname, ON (restores EA intent); hooks only when on at load
            ApplyArtSoldNull();  // ArtSoldNull.cs (docs/6001): artsoldnull, ON; hook only when on at load
            ApplyDiscourageTrait();     // DiscourageTrait.cs (docs/2480): discouragetrait, off; swaps InteractionScorer.ScoreList only when on at load
            ApplyLetterMailNull();     // LetterMailNull.cs (docs/2529): lettermailnull, ON; swaps LoveLetter/KrakenInsuranceLetter.CreateLetterAndPlaceInMailbox only when on at load
            ApplyCelebGatePet();   // CelebGatePet.cs (docs/2562): celebgatepet, ON; swaps Lot.CanVisitCelebrityLot only when on at load
            ApplyCelebPickFilter();  // CelebPickFilter.cs (docs/4408): celebpickfilter, ON; swaps PieMenu.HideNonSocializableCelebritySimsAndPickerIfNecessary only when on at load
            ApplySimulonVLoad();       // SimulonVLoad.cs (docs/2181): simulonvload, ON; swaps AbstractArtObject.OnStartup only when on at load
            ApplyFriendVisitDecline();  // FriendVisitDecline.cs (docs/2620): friendvisitdecline, ON (restores EA intent); hook only when on at load
            ApplyPregLeaveRefill();  // PregLeaveRefill.cs (docs/2621): pregleaverefill, ON (restores EA intent); hook only when on at load
            ApplyBartenderCount(); // BartenderCount.cs (docs/2581): bartendercount, ON; swaps BartenderService.NeedsAssignment only when on at load
            ApplyResortWorkerMotive(); // ResortWorkerMotive.cs (docs/2584): resortworkermotive, ON; swaps ResortWorkerSituation.Working.CleanUp only when on at load
            ApplyBoatSkiReboard();  // BoatSkiReboard.cs (docs/2643): boatskireboard ON; swaps Boat.BecomeDriver only when on at load
            ApplyBuffLoadListen();     // BuffLoadListen.cs (docs/2171): buffloadlisten, ON; swaps BuffInstance.OnLoadFixup only when on at load
            ApplyMeteorTimer();  // MeteorTimer.cs (docs/2124): meteortimer, ON (restores EA intent); handlers / hooks only when on at load
            ApplyRoleKillRelisten();  // RoleKillRelisten.cs (docs/2750): rolekillrelisten, ON; no swap, a world-load handler added only when on at load
            ApplySeedIdRestack();      // SeedIdRestack.cs (docs/2174): seedidrestack, ON; swaps GardenStation.IdentifySeeds.DoIdentifySeeds only when on at load
            ApplyTakeAllRefused();  // TakeAllRefused.cs (docs/3701): takeallrefused, ON; swaps UI InventoryPanel.OnTakeAllButtonClick only when on at load
            ApplyCarryBoost();  // CarryBoost.cs (docs/4100): carryboostexit / carryboostonce, ON; swaps the carry postures' OnExitPosture / AddSocialBoost only when on at load
            ApplyFundsNoChange();  // FundsNoChange.cs (docs/3804): fundsnochange ON; swaps Household.SetFamilyFunds(int, bool) only when on at load
            ApplyHhBabyMotive();  // HhBabyMotive.cs (docs/3808): hhbabymotive ON; swaps the private Household.Remove(SimDescription, bool) only when on at load
            ApplyInsertTraitOrder();  // InsertTraitOrder.cs (docs/4403): inserttraitorder, ON; swaps Autonomy.AssignTraitDeterminingLastDecision and InteractionQueue.InsertInteraction only when on at load
            ApplyComputerTeardown();  // ComputerTeardown.cs (docs/5501): computerteardown, ON; hook only when on at load
            ApplyGhostLife();  // GhostLife.cs (docs/5801): ghostspawnresurrect / ghostageupgrave / resurrectevent, ON; hooks only when on at load
            ApplyVehOwnership();  // VehOwnership.cs (docs/6000): joinboatlot, ON; hook only when on at load
            ApplyBunkMakeBed();        // docs/723 (BunkMakeBed.cs): bunkmakebed / bunkmakebedhh, off by default; swaps BedMakeBed.Route only when one of them is on at load
            ApplyPunisherBot();  // PunisherBot.cs (docs/2145): punisherbot, ON; swaps Punishment.GetValidPunisher only when on at load
            ApplyDecorRoomSize();  // DecorRoomSize.cs (docs/2111): decorroomsize, ON; swaps SimUpdate.CalculateContributingObjectScore only when on at load
            ApplyRakeDeadPos();        // RakeDeadPos.cs (docs/4706): rakedeadpos ON; swaps LeafPile.Rake.GetClosestLeafPuddle only when on at load
            ApplyGiftExistFast();      // GiftExistFast.cs (docs/5105): giftexistfast ON; swaps Sim.GiveGift.Definition.DoesGiftForTargetSimExist only when on at load
            ApplySpoilWarnCache();     // SpoilWarnCache.cs (docs/5106): spoilwarncache ON; swaps Sim.InventoryEventCallback only when on at load
            ApplyStageChatCooldown();  // StageChatCooldown.cs (docs/2136): stagechatcooldown, ON; swaps ShowStage+ChatWithAudience.Run only when on at load
            ApplySkillGainMult();  // SkillGainMult.cs (docs/2950): skillgainmult, ON; a second hook on Skill.ComputeSkillGainMod (on top of awkwardscience) only when on at load
            ApplyForecastJump();       // ForecastJump.cs (docs/4702): forecastjump ON; swaps TemperatureManager.GetRandomNextVariationWeight only when on at load
            ApplyFridgeMultNoHome();   // FridgeNoHome.cs (docs/5101): fridgemultnohome ON; swaps 3 SharedFridgeInventory methods only when on at load
            ApplySpoilNever();         // SpoilNever.cs (docs/5107): spoilnever ON; swaps PreparedFood.ForceSpoil (chains with spoilbroadcast) only when on at load
            ApplyCatPresentLot();  // CatPresentLot.cs (docs/5400): catpresentlot, ON; swaps CatHuntingComponent.PresentTo.RunFromInventory only when on at load
            ApplyHeirFamilyInv();  // HeirFamilyInv.cs (docs/2183): heirfamilyinv, on; swaps Sim.MoveInventoryItemsToAFamilyMember only when on at load
            ApplyFamAppreciate();      // FamAppreciate.cs (docs/5104): famappreciate OFF; swaps GameObject.AppreciationDepreciationCallback only when on at load
            ApplyContainerGiveBack();  // ContainerGiveBack.cs (docs/2185): containergiveback, on; swaps InventoryComponent.Dispose only when on at load
            ApplyBarCloseOrphan();     // docs/661 §3.1 (BarCloseOrphan.cs), off by default
            ApplySvcAdultPet();  // SvcAdultPet.cs (docs/2139): svcadultpet, ON; swaps PoliceSituation.IsHouseholdAdultSim and FirefighterSituation+StartBusinessOrChargeFine.IsAdultSimFromServiceRequestingLot only when on at load
            ApplyAntiTvOrder();        // AntiTvOrder.cs (docs/3112): antitvorder, on; swaps TraitListener.OnObjectDeletedForAntiTV only when on at load
            ApplyWishTreeGuard();      // WishTreeGuard.cs (docs/2905): wishtreeguard, ON (crash guard); swaps DreamTree.ActivateTreeForSim only when on at load
            ApplyHydrophobicRoll();    // HydrophobicRoll.cs (docs/2909): hydrophobicroll, ON; swaps Trait.TraitValidForSimOccultType only when on at load
            ApplyWishTravelList();  // WishTravelList.cs (docs/2900): wishtravellist, ON; swaps ActiveDreamNode.SetupFromExport only when on at load
            ApplyTraitCommodityRows(); // TraitCommodityRows.cs (docs/2907): petloverdraw, culturedraw, ON; EA's commodity on 5 trait rows (dictionary masters) only when one is on at load
            ApplySprinklerBasement();  // docs/745 (SprinklerBasement.cs): sprinklerbasement, off by default (counts either way); swaps Sprinkler.PlacePuddleIfSprayable
            ApplyVenueIntensity();     // docs/661 §3.2 (VenueIntensity.cs), off by default
            ApplyFrontDoorNull();      // docs/698 (FrontDoorNull.cs): frontdoornull / frontdoornullhh, off by default (counts either way); swaps Lot.GetFrontDoor
            ApplyCasPropagate();       // docs/658 §6.1-6.2 (CasPropagate.cs), off by default
            ApplyOutfitIdxSync();      // docs/2110 (OutfitIdxSync.cs): outfitidxsync / outfitidxsynchh, off by default; swaps HudModel.NotifySimChanged only when one of them is on at load
            ApplyCasDefaultSkin();     // docs/658 §6.3 (CasDefaultSkin.cs), off by default (logs the pick)
            ApplyCasOccultLog();       // docs/658 §6.4 (CasOccultLog.cs), off by default
            ApplyCasTintReset();       // docs/658 §6.6 (CasTintReset.cs), off by default, unconfirmed
            ApplyOptionsNoopApply();   // docs/658 §7.3 (OptionsNoopApply.cs), off by default (logs no-op sets)
            ApplyClipWait();           // docs/686 §9 (ClipWait.cs): clipwait / clipwaithh, off by default (counts either way); after ApplyStandWait and ApplyShareLanes
            ApplyHouseboatWait();      // docs/711 (HouseboatWait.cs): houseboatwait / houseboatwaitlog, off by default; hook only when one is on at load
            ApplyPetRelax();           // docs/686 §11 (PetRelax.cs): petrelax / petrelaxhh, off by default (counts either way); after ApplyShareLanes and ApplyClipWait
            ApplySocialReach();        // docs/686 §17 (SocialReach.cs): socialreach / socialreachhh, off by default (counts either way); its DoRoute step is in ApplyBlockedUse's hook, as unstuck's (§18, Unstuck.cs)
            ApplyGossipPets();  // GossipPets.cs (docs/2133): gossippets, ON; swaps Gossip.FindRandomSimToTalkAbout only when on at load
            ApplySpProtectFlags();  // SpProtectFlags.cs (docs/4000): spprotectflags, ON; swaps MiniSimDescription.get_ProtectionFlags only when on at load
            ApplySpJobYa();  // SpJobYa.cs (docs/4001): spjobya, ON; swaps GetJob+Factory / LeaveJob+Factory .CreateAction only when on at load
            ApplySpRoommateCap();  // SpRoommateCap.cs (docs/4002): sproommatecap, ON; swaps AddRoommate.IsValid only when on at load
            ApplySpBedFit();  // SpBedFit.cs (docs/4003): spbedfit, ON; swaps MoveToLargerHouse.IsInLittleHouse only when on at load
            ApplyPtoPayEvent();  // PtoPayEvent.cs (docs/2812): ptopayevent, ON; swaps Occupation.PayOwnerSim / PayPto / RetirementAlarmCallback only when on at load
            ApplyOvertimeTone();  // OvertimeTone.cs (docs/2814): overtimetone, ON; swaps Career.RegularWorkDayEndAlarmHandler only when on at load
            ApplyLtrUpdates();  // LtrUpdates.cs (docs/3010): lostfriendorigin / hauntedbothsides, ON; each swaps its LongTermRelationship method only when on at load
            ApplyWooHooSnap();         // docs/686 §20 (WooHooSnap.cs): woohoosnap / woohoosnaphh, pairsnap / pairsnaphh, off by default; their steps are in ApplyBlockedUse's, ApplySocialReach's and ApplyShowerShare's hooks
            ApplySlotRetry();          // docs/686 §24 (SlotRetry.cs): slotretry, off by default (counts either way); swaps RoutingComponent.RouteToSlot (Slot[] core) and SimRoutingComponent.RouteToUnusedPart
            ApplyFacilityPlan();       // docs/686 §36 (FacilityPlan.cs): facilityplan / facilityquick / facilitychain and their household switches, off by default (counts either way); swaps GameObject.GetInUseAutonomyMultiplier, InteractionInstance.Begin/EndCommodityUpdates; its wait step is in ApplyLineSwitch's hook
            ApplyDoorSeat();           // docs/686 §39 (DoorSeat.cs): doorseat / doorseathh / seatreach / seatreachhh / seatsnap, ON by default (counts either way); swaps ChairDining.CanScootBack / CanEnableFeetFootprint, ChairBarStool.CanScootBack
            ApplyNextPlan();           // docs/686 §38 (NextPlan.cs): nextplan / nextplanhh / nextplanlog, off by default (counts either way); LoopIdle step in LoopIdleHook.cs; swaps GameObject.GetInUseAutonomyMultiplier, InteractionInstance.OnAddedToQueue / OnRemovedFromQueue, Autonomy.RunAutonomy(bool) (stacked)
            ApplySinkFree();           // docs/686 §40 (SinkFree.cs): sinkfree / sinkfreehh / sinkfreelog, sinkfree ON (NPCs), hh and log off (counts either way); swaps ServingContainer.ServingContainer_CleanUp.GetBestObjectToWashDishes
            ApplySnackBowlFunds();  // SnackBowlFunds.cs (docs/2141): snackbowlfunds, ON; swaps BarAdvanced+PlaceSnackBowl+Definition.Test only when on at load
            ApplyDishNoiseActor();  // DishNoiseActor.cs (docs/5701): dishnoiseactor, ON; swaps Dishwasher.CreateDiswasherNoiseBroadcaster only when on at load
            ApplyCookPerf();  // CookPerf.cs (docs/5702): canmakefacts + cleanupwasher, both ON (performance); swap Food.CanMake (10 args) / ServingContainer_CleanUp.Definition.Test only when on at load
            ApplyFridgeFf();           // docs/686 §36.11 (FridgeFf.cs): fridgeff / fridgeffunseen, off; swaps Fridge_Have.Run, Fridge_EatLeftovers.Run
            ApplyFridgeShare();        // docs/686 §41 (FridgeShare.cs): fridgeshare / fridgesharehh / fridgesharelog, fridgeshare and fridgesharehh ON (2026-11-28 import), fridgesharelog off (counts either way); swaps Fridge_CleanOutBadFood.Run, rides FridgeFf's Fridge_Have / Fridge_EatLeftovers swaps and LineSwitch's waiter check
            ApplyQueueWake();          // docs/686 §23 (QueueWake.cs): queuewake, off by default (counts either way); LoopIdle step in LoopIdleHook.cs, swaps InteractionInstance.OnAddedToQueue (stacked)
            ApplyWishNodeLife();       // WishNodeLife.cs (docs/2903): wishpromisedretest / wishkillremove / wishcompletefirst, ON; swaps DreamsAndPromisesManager.RetestNode and ActiveDreamNode.Update only when on at load
            ApplyAutQueue();           // docs/983 (AutQueue.cs): autqueuehh / autqueuelog; swaps AutonomyManager.GetNextAutonomyQueue only when the package has kAutQueueHh or kAutQueueLog True
            ApplyPartnerPull();        // docs/686 §21 (PartnerPull.cs): partnerpull, off by default (counts either way); a 0.5 sim-minute alarm started at world load, no swap
            ApplyLineSwitch();         // docs/686 §25 (LineSwitch.cs): lineswitch / lineswitchhh, off by default (counts either way); swaps SimQueue.WaitForExitReasonOnSim, the line hook is ApplyShareLanes's
            ApplySibHits();            // docs/967 (SibHits.cs): tvdisclisten(hh), fryertarget(hh), weatherstonestuck(hh), fertilitybuff(hh), off by default; swaps TV.SetDataDiscDisposedListener, DeepFryerVegas.OnFritterGotIceCream, WeatherStone.OnMidnightReset, MassageTable.HighFertilityStore.OnAddition
            ApplyUnseenSkip();         // docs/686 §37 (UnseenSkip.cs): rhskipunseen, bookskipunseen, gymtwin, lineswitchpc, slidehang and their household opt-ins; rhskipunseen, bookskipunseen, gymtwin ON by default since the 2026-11-27 import, the rest off (counts either way); swaps Bookshelf_ReadSomething.Run; the rest rides ObjShare's, ShareLanes' and LineSwitch's hooks
            ApplyReadWalk();           // docs/686 §22 (ReadWalk.cs): readwalk, ON by default (counts either way); LoopIdle step in LoopIdleHook.cs, swaps Sim.RouteToObjectRadialRange
            ApplyReachUse();           // docs/686 §12 (ReachUse.cs): reachuse / reachusehh, off by default (counts either way); the DoRoute hook is ApplyBlockedUse's
            ApplyReachUse2();          // docs/626 (ReachUse2.cs): reachuse2 / reachuse2hh / reachuse2log, off by default (counts either way in ApplyBlockedUse's DoRoute hook); swaps Fridge.RouteToOpen and FutureFoodSynthesizer.RouteToOpen only with reachuse2 on at load
            ApplyReachPlay();          // docs/733 (ReachPlay.cs): reachplay / reachplayhh, off by default (counts either way in ApplyBlockedUse's DoRoute hook); swaps PlayCatchInteraction.CreateJig and arms the tag plan step only with reachplay on at load
            ApplyFrontRoom();          // docs/737 §4 (FrontRoom.cs): frontroomonce / frontroomoncehh, off by default; swaps Lot.ValidateRoomForFrontDoor only with frontroomonce on at load
            ApplyFireClip();           // docs/629 (FireClip.cs): fireclip / firecliphh, off by default (counts either way); after ApplyReachUse: its fire plan hook hands fireclip's plan over
            ApplyObjShare();           // docs/686 §14 (ObjShare.cs): rhshare / servingshare and their household switches, linewaitlog, off by default (counts either way); the line hook is ApplyShareLanes's
            ApplyShowerShare();        // docs/686 §15 (ShowerShare.cs): showertogether / showerpee and their household switches, off by default (counts either way); the line hook is ApplyShareLanes's
            ApplyMagicIdeal();         // MagicIdeal.cs (docs/6201): magicideal; hooks only when on at load
            ApplyWitchPerf();          // WitchPerf.cs (docs/6203): witchspellgate, haswandfast; hooks only when on at load
            ApplyUfoFixes();           // UfoFixes.cs (docs/7300): ufoabductlot, ufocrowdonce; hooks only when on at load
            ApplyForeignDead();  // ForeignDead.cs (docs/3602): foreigndead, ON; hooks go in only when on at load
            ApplyWitchLogic();         // WitchLogic.cs (docs/6301): spellwaitcap, spelltips, fireblastbake; hooks only when on at load
            ApplyTruckFixes();         // TruckFixes.cs (docs/7700): foodtruckdrive, foodtruckbusy, foodtruckplate; hooks only when on at load
            ApplyEmptyRows();          // EmptyRows.cs (docs/12180): futuretub, holoforum, teddyauto; hooks only when on at load
            ApplyWitchWands();         // WitchWands.cs (docs/6202): wandattemptkeep, dueltopic, fireplacewand, favwandkeep, beanluck; hooks only when on at load
            ApplyFairyTag();           // FairyTag.cs (docs/6400): fairytaglink, tagjigleak, tutorjigleak, tutorjigspot; hooks only when on at load
            ApplyFairyBuffs();         // FairyBuffs.cs (docs/6401): innerbeautyonceapply, innerbeautyrepair, felicityloadalarm, buffloadalarm, moonbuffsunrise, giftreceiver; hooks only when on at load
            ApplyFairyWings();         // FairyWings.cs (docs/6402): wingshapeinherit, hoveralarmonce, wingswhilehidden, traplaughlot; hooks only when on at load
            ApplyFairyGifts();         // FairyGifts.cs (docs/6503): innerbeautyabort, skivviestest, pollenpunch; hooks only when on at load
            ApplyMoonOptions();        // MoonOptions.cs (docs/6701): optionsweatherkeep, moonlockapply, moontooltip; hooks only when on at load
            ApplyFullMoonNight();      // FullMoonNight.cs (docs/6702): fullmoonresume, moonendclean, zombiepickfit, zombiebiteagain, zombiedeathsocials; hooks only when on at load
            ApplyZombieGarden();       // ZombieGarden.cs (docs/6700): graaiinsdummy, graaiinssweep; hooks only when on at load
            ApplyOccultMotiveLock();   // OccultMotiveLock.cs (docs/7100): occultmotivelock; hooks only when on at load
            ApplyHobbyRest();          // HobbyRest.cs (docs/8206): dancegainstop, drillgnome; hooks only when on at load
            ApplyMotorcyclePark();     // MotorcyclePark.cs (docs/8700): motodeathpark, motoresetstay, motospacekeep, motosnow; hooks only when on at load
            ApplyCarpoolRides();       // CarpoolRides.cs (docs/9301): ridehomeveh, teenjobcarpool, schoolbusskip; hooks only when on at load
            ApplyTalkMemory();         // TalkMemory.cs (docs/10002): traitlearned, orderedmoodends, wornjokes, friendicon, daylecture, badtalkreact, childleavestalk; hooks only when on at load
            ApplyMournGhost();         // MournGhost.cs (docs/12220): mournghosthome, ghosthomeback; hooks only when on at load
            ApplyPetSaveOrphan();      // PetSaveOrphan.cs (docs/12220): petsaveorphan; hooks only when on at load
            ApplyHomeRepairs();        // HomeRepairs.cs (docs/12191): electricianshock, bonerepair, troughleak, botrepaironce, handyself; hooks only when on at load
            ApplyDateParty();          // DateParty.cs (docs/12230): partybuffstay, dateownleave, datehalfresult, dateageup, partyswitchlot; hooks only when on at load
            ApplySnowman2();           // Snowman2.cs (docs/12237): snowtogether, snowhelper, partychairs; hooks only when on at load
            ApplyMoodlets2();          // Moodlets2.cs (docs/12245): massagebackache, vibrateamused, prankamused; hooks only when on at load
            ApplyTraitCancel();        // TraitCancel.cs (docs/12246): traitcancel, fundraiserhost; hooks only when on at load
            ApplyTripGrow();           // TripGrow.cs (docs/12248): tripgrowwish, tripgrowpreg, tripgrowbed; hooks only when on at load
            ApplyMoodlets4();          // Moodlets4.cs (docs/12251): fleawash, singedtwin, magnetroof; hooks only when on at load
            ApplyCalledOff();    // CalledOff.cs (docs/12285): babymachineleft, mealguestleft; hooks only when on at load
            ApplyOppItems();           // OppItems.cs (docs/12297): oppphotocount, oppstaylateagain, oppdoubleall, oppcheapest; hooks only when on at load
            ApplyFamilyFire();         // FamilyFire.cs (docs/12150): fireinsurecar, fireownedlot, firebravepanic, firesafe, orphanroommate; hooks only when on at load
            ApplySmcSetActor();        // SmcSetActor.cs: StateMachineClient.SetActor for servingshare (docs/686 §14), a one-int test while nothing is armed
            ApplyElevSkip();           // docs/686 §33 (ElevSkip.cs): elevskip / elevskiphh / elevskiphhunseen, elevtriplog; elevskip ON by default since the 2026-11-27 import, the rest off (counts either way); swaps ElevatorDoorsPortalComponent.TryTeleportSkip and ElevatorPortalComponent.OnPortalStart, the line step is in CrowdPort.cs CpLineHook
            ApplyElevParked();         // docs/686 §34 (ElevParked.cs): elevparked / elevparkedhh; elevparked ON by default since the 2026-11-27 import, elevparkedhh off (counts either way); swaps ElevatorDoorsPortalComponent.OnApproachingPortalObject
            ApplyCrowdPort();          // docs/686 §19 (CrowdPort.cs): crowdport / crowdporthh, off by default; its line and enter-slot steps are in ApplyShareLanes's and ApplyObjShare's hooks
            ApplyRhExitShare();        // docs/686 §50 (RhExitShare.cs): rhexitshare / rhexitsharehh, off by default (counts either way): Sims leaving a rabbit hole share a held exit slot
            ApplyHudSelectKeep();      // HudSelectKeep.cs: hudselectkeep, off by default; swaps HudModel.OnSelectedSimChanged only when the switch is on at load
            ApplyNpcLoopExit();        // docs/719 (NpcLoopExit.cs): npcloopexit, off by default; swaps InteractionInstance.UpdateLoop only when on
            ApplyPostureCastGuard();   // docs/719 (PostureCastGuard.cs): posturecastguard / posturecastguardhh, off by default; swaps EatHeldFood.Run, Newspaper.StartUsingNewspaper, RestoreBrainPower.Run, HotTubBase.ChangeSeat.Run / Relax.DoFunExit only when on
            ApplyCelebrityFans();   // docs/701 (CelebrityFans.cs): celebwaitreact(hh), autographfan(hh), off by default (swapped only when on; moved from Apply)
            ApplyCelebrityImpress();   // docs/701 §2.3 (CelebrityImpress.cs): celebimpress(hh), off by default (swapped only when on; moved from Apply)
            ApplyAgingScan();          // docs/746 (EaCaches.cs): agingscan, off by default; swaps Household.IsSomeActiveSimAging only when on
            ApplyStartDup();           // docs/746 (EaCaches.cs): startdup, off by default; swaps Stadium.OnStartupRabbitHole and seven OnStartup bodies only when on
            ApplyActiveActorNull();    // docs/746 (EaCaches.cs): activeactornull, off by default; swaps PossiblySpawnZombie, ShouldDoDeathEvent, FishTank feed alarm, PlaceNotificationCall only when on
            ApplyPetStartleSkip();     // docs/656 §8.1 (PetStartleSkip.cs), off by default
            ApplyPetArrivePoint();     // docs/656 §4.1 (PetArrivePoint.cs), off by default
            ApplyStrayLeave();         // docs/656 §4.2 (StrayLeave.cs), off by default
            ApplyFridgeSkip();         // docs/895 §6 (FridgeSkip.cs): fridgeskip / fridgeskiphh, off by default; installed only when fridgeskip is on at load; swaps Fridge.RouteToOpen
            ApplyTendSkip();           // docs/895 (TendSkip.cs): tendskip / tendskiphh, tendclip / tendcliphh, off by default; installed only when tendskip or tendclip is on at load; swaps Plant.DoPlantRouteAndCheckInUse
            ApplyReachMemoDish();      // docs/721 �6 (ReachMemoDish.cs): reachmemodish / reachmemodishhh, off by default; installed only when reachmemodish is on at load; swaps Sink / SinkCounter.CanRouteToSink, Dishwasher.CanRouteToDishwasher
            ApplyReachMemo();          // docs/721 (ReachMemo.cs): reachmemofire / reachmemofirehh, off by default; installed only when one is on at load; swaps Fire.PlanRouteToExtinguish after reachuse
            ApplyWindowReachMemo();    // docs/714 (WindowReachMemo.cs): windowreachmemo / windowreachmemohh, off by default; installed only when one is on at load; swaps Windows.PlanRouteToExtinguish, Windows.TestCanBeSetOnFire
            ApplyInvBuffSweep();       // docs/793 (InvBuffSweep.cs): inventorybuffsweep / inventorybuffsweephh, off by default; no swap, its sweep alarm starts at world load only when inventorybuffsweep is on at load
            ApplyArrivalGuard();       // CloudedVenues.cs: Sim.InternalOnSetLotCurrent with venues or NPC homes (arrival guard of every clouded lot)
            ApplyVnInst();             // docs/1016 (CloudedVenues.cs): venue page-in at interaction start, swaps PushRunningInteraction and get_StandardEntryCalled only with kCloudedVenues on
            ApplyVenueGateTuned();     // R12 (CloudedVenueGate.cs): with kCloudedVenues, the test-stage refusal on InteractionQueue.RunTest; with kCloudedVenueRunGate (off) the fallback VnRunGate instead
            ApplyModGuard();  // docs/402 G1 (ModGuard.cs): placement / slot / inventory hooks, patched only with kCloudedModGuardG1 (tuned)
            ApplyCloudedCreate();      // docs/370 §49 (CloudedCreate.cs): cloudedcreatedetect, off; swaps Simulator.CreateObject (3-arg) and Objects.Clone
            ApplyBasementSweep();      // docs/728 (BasementSweep.cs): randposbasement / sprinklersnowshelter, off by default (counts either way); swaps Lot.GetRandomPosition and Sprinkler.TurnOnUpgradedSprinkler
            ApplyWildLotSkip();        // docs/656 §8.3 (WildLotSkip.cs; FindGoodLot rides wildhorselot's BEp4WhHook), off by default
            ApplyOtherSimsRole();      // docs/12392 section 3 (CloudedOtherSimsRole.cs): with kCloudedOtherSims, off by default
            ApplyFarCareerCreation();            // docs/406 §9.7 (FarCareer.cs): far career hand-back at every Sim.OnCreation, with farcareer (ON); shares RhGateSimHook
            ApplyLiveness();    // docs/1002 G3 (Liveness.cs): npcpartyhost, off; post-hook NpcParty.ChooseHostAndGuests (G1/G2/G5 run from the far frame, no hooks)
            ApplyCloudedRabbitHoleHousehold();   // docs/370 sec. 74 (CloudedRabbitHoleHousehold.cs): job-building reader guards + on-demand page-in, kCloudedRabbitHoleHousehold, off (inert while nothing is parked); here, not in Apply: Apply saw the C# default false, so no guard went in and readers stayed FAIL (2026-12-08 sv-clouded-rhhh)
            // The same bug (tools/apply-tuning-gate.ts): these sat in Apply-phase functions behind a tuning that read false there, so
            // they never went in. Each was the last swap of its methods in Apply (after ApplyCandidateLoops, ApplySimDescIndex,
            // ApplyCasTrimKeep), so here they stay outermost over the Apply hooks; no other ApplyTuned swap shares their methods.
            ApplyCloudedIdentity();          // kCloudedStableIds (CloudedIdentityUrn.cs): SimDescription.Find over SdiFindHook, urn lookups, genealogy purge
            ApplyGraveLookup();             // kCloudedGraveLookup (GraveLookup.cs): a dead Sim has one grave also while its lot is out
            ApplyCloudedNativeEventTuned();  // kCloudedNativeEventDefer (CloudedVenues.cs, docs/405): LotManager.OnWorldEvent depth counter
            ApplyCloudedVenueRouteTuned();   // kCloudedVenueRouteHook (CloudedVenues.cs): Lot.PlanToLot(Ex), GetFarthestLot over FarthestLotHook
            ApplyCloudedMapTagsTuned();      // kCloudedMapTags (CloudedMapTag.cs): SaveGameSynchronous over CtKeepSaveHook, map tag getters
            ApplySeparateSave();             // kCloudedSeparateSave (CloudedSeparateSave.cs): SaveGameSynchronous, outermost
            ApplyCloudedRhAwayTuned();       // kCloudedRhAway (CloudedRhAway.cs): its 4 query sites (no key shared with ApplyCloudedRhQuery's), FindClosestCareerLocation
            ApplyCloudedRhqLengthTuned();    // kCloudedRhqLength (CloudedRhQuery.cs): 3 Length-only sites (no key shared with the other sites)
            ApplyCloudedSaveLoadTuned();     // kCloudedSaveLoad (CloudedSaveLoad.cs): arms the native save-load deferral with the tuned switches (was armed in Apply with the C# defaults)
            ApplyHbSail();                   // docs/394 §15 (CloudedHbSail.cs): kHbDockDoubleBookFix (EA fix, ON) swaps Houseboat.SetPortGangway; kCloudedHbSail (ON, needs kCloudedHouseboats) swaps Houseboat.NpcMovePortCallback, Houseboat.Dispose; its world-load handler is added after ApplyCloudedBorn's (Apply)
            ApplyBeeperEnd();        // docs/978 (Career2.cs): beeperend / beeperendhh, off by default; here (not in Apply) so the package tuning is read; swaps Medical / LawEnforcement.EndOfBeeperEventHandler
            ApplySkipWorkStale();    // docs/978 section 4 (Career2.cs): skipworkstale, off by default; here (not in Apply) so the package tuning is read; swaps Career.SkippingWorkCallback
            ApplyMedAlarmNull();     // docs/979 (Career2.cs): medalarmnull, off by default; here (not in Apply) so the package tuning is read; swaps Medical.RemoveLotAlarm
            ApplyShowStageRelease();    // docs/973 2 (ShowStageRelease.cs): showstagerelease / showstagereleasehh, off by default; swaps ShowStage.PerformTheShow.Cleanup and PerformTheShowAsDJ.Cleanup only when a switch is True in the package; here, not in Apply: its install reads the package tuning
            ApplyPortalAsk();          // docs/987 §2 (PortalAsk.cs): portalask / portalaskhh / portalasklog, off by default; swaps Sim.OnPortalPathPlan only when the package has kPortalAsk, kPortalAskHousehold or kPortalAskLog True
            ApplyBoxStallWait();       // docs/987 §5 (BoxStallWait.cs): boxstallwait / boxstallwaithh, off; swaps BoxStall+PutHorseIn.Run / +LetHorseOut.Run only when the package has one True
            ApplyNpcPop();        // NpcPop.cs (docs/997): sendhomenull, npcpopcensus (doorbumpdedup lives in the DoorGen hooks); here, not in Apply: its install reads the package tuning
            ApplyStairNear();          // docs/876 (StairNear.cs): stairadj / stairobjpass / stairreset off, hh variants imported off (act only with the base switch); swaps PortalComponent.IsFullyBlocked (stairreset rides StairDup82's OnPortalStart hook, stairadj RouteBackoff's plan hooks)
            ApplySib1205();       // docs/982 (Sib1205.cs): portalbeamgone (swaps AncientPortal.CatchABeam.Cleanup), waterjumpgone (WaterJump.Drink / MountedDrink.Cleanup), watchfirefail (FireSource.WatchFire.Run), household gate sibstalehh, all off by default
            ApplyVhomeFadeWalk();      // docs/783 (VhomeFadeWalk.cs): vhomefadewalk, off by default; swaps RoutingComponent.RouteToLot, ShellWithDoor.RouteInsideShell and GameObject.FadeOut(bool, bool) only when on at load
            ApplyServiceFadeWalk();    // docs/783 §3 (VhomeFadeWalk.cs): servicefadewalk, off by default; swaps ServiceSituation.CleanUp (over serviceshowalarm's swap) only when on at load
            ApplySpellChance();        // docs/2229 (SpellChance.cs): spellchance / spellchancehh, off by default; swaps both MagicWand.SuccessChance overloads only when on at load
            ApplyBotCopyRules();       // BotCopyRules.cs (docs/2203): botcopyrules, on; swaps SaunaClassic.StartSaunaSeatedCuddleA.Definition.CanCuddle and Computer.LeaveUniversity.Definition.PopulatePieMenuPicker only when on at load
            ApplyDiscSkillThrow();  // docs/2746 (DiscSkillThrow.cs): discskillthrow, ON, EA intent; swaps InteractionInstance.SetParameter(string, bool) only when on at load
            ApplyFirewalkSkill();  // docs/2118 (FirewalkSkill.cs): firewalkskill, ON, EA intent; swaps FirewalkPit+Firewalk.GetSkillWeights only when on at load
            ApplyPanicDrownTimer();  // docs/2747 (PanicDrownTimer.cs): panicdrowntimer, ON, EA intent; swaps Lifeguard+PanicAttack.DrownDelegate only when on at load
            ApplyTowelOutdoors();      // TowelOutdoors.cs (docs/2160): toweloutdoors, ON; swaps BeachTowelPosture+AutonomousEnterBeachTowel+Definition.Test only when on at load
            ApplyHarpComp();  // HarpComp.cs (docs/3403): harpcomp, on; swaps BandSkill.SkillLeveledUp only when on at load
            ApplyEvIndex();  // EvIndex.cs (docs/3404): evindex, on; swaps EventTracker.ProcessEvent only when on at load
            ApplyLotScanOrder();  // LotScanOrder.cs (docs/3405): lotscanorder, on; swaps ServingContainer.PutAwayLeftovers.Definition.Test only when on at load
            ApplyCareerTransferGate();       // CareerTransferGate.cs (docs/3501): careertransfergate, on; swaps RunEvent and GetNewCareerLevel of the five career transfer events only when on at load
            ApplyOppSuppressCards();       // OppSuppressCards.cs (docs/3503): oppsuppresscards, on; swaps Career.EventOpportunity.IsEligible only when on at load
            ApplyOppUpdateFast();       // OppUpdateFast.cs (docs/3506): oppupdatefast, on; swaps OpportunityManager.UpdateOpportunities only when on at load
            ApplyScoreThrowKeep();   // ScoreThrowKeep.cs (docs/3204): scorethrowkeep, on; Autonomy.ScoreInteractionsForCommodity swap installed only when on at load
            ApplyDesireSlope();      // DesireSlope.cs (docs/3206): desireslope, on; chains with AutonomyFix's AfxDesireHook on InteractionScorer.HowMuchCommodityChangeIsDesired; installed only when on at load
            ApplyLonerRoom();        // LonerRoom.cs (docs/3207): lonerroom, on; post-swap of Autonomy.CalculateScoreForObjectInteraction(iop, out), installed only when on at load
            ApplyMotiveTrigFlip();  // MotiveTrigFlip.cs (docs/5200): motivetrigflip, ON; swaps Motive.UpdateMotiveBuffs and BuffManager.AddElement(BuffNames, Origin) only when on at load
            ApplyMoodLerpGate();  // MoodLerpGate.cs (docs/5201): moodferalgate / moodlerpgate / plumbbobfade, ON; swaps MoodManager.UpdateMoodLerp only when one is on at load
            ApplyWorldGate();        // WorldGate.cs + WorldContentFlags.cs (docs/3201): tombfogskip (four TombRoomManager tomb/fog statics) / scubalotskip (InteractionDefinitionUtilities.ScubaLotTests), both on; world-level content flags; each hook goes in only when its switch is on at load
            ApplyRhTypeIndex();      // RhTypeIndex.cs (docs/3903): rhtypeindex, ON; no swap of its own: rides callcensus's RabbitHole.GetRabbitHolesOfType hook (RhImportCache.cs RhHolesOfType)
            ApplyReactImmediate();   // ReactImmediate.cs (docs/3200): reactimmediate (ReactionBroadcaster.InitInteraction) / neatimmediate (InteractionDefinitionUtilities.SpecialCaseTooltipTests), both on; each hook goes in only when its switch is on at load
            ApplyPhysEdSports();  // PhysEdSports.cs (docs/3401): physedsports, on; swaps Stadium.PlayCollegiateSport.InRabbitHole only when on at load
            ApplyOppCallTime();       // OppCallTime.cs (docs/3505): oppcalltime, on; swaps the private Sim.ScheduleOpportunityCall(int, int, float) only when on at load
            ApplyAutoSkillDesire();  // AutoSkillDesire.cs (docs/4503): autoskilldesire, ON (restores EA intent)
            ApplyCareerBack();         // CareerBack.cs (docs/12330): raidback, newsstoryagent, newsstorykeep, ON; always patched, switches read per call
            // Last, so its hooks are the outermost of every stacked swap: a hook patched later that answers without calling its
            // original (initstacktrace's OnAddedToQueue) would cut the probe off (docs/684 §7; tools/probe-swap-order.ts checks)
            ApplyEmptyPick2();    // docs/957 (EmptyPick2.cs): emptypick2 / emptypick2hh, empty picks EA null-checks end on its null path (swaps Violin.Serenade.PerformSetup, PingPongTable.PlayPingPong.Run, UnderwaterCave.WoohooInCave.Run, PetBed.SnugglePetPicker.Run, DrillHole.TriggerConvictEscape), off by default
            ApplyTransformBakeOnce();  // TransformBakeOnce.cs (docs/4203): transformbakeonce, ON; swaps BuffTransformationInstance.GenerateTransformOutfit, Sim.GetCategoryAndIndexToUse, two Sim.SwitchToOutfitWithSpin overloads and SwitchOutfitHelper.Init(Sim, OutfitCategories, int) (stacked on OutfitMissing) only when on at load
            ApplyOldSib1205();    // docs/986 (OldSib1205.cs): gnomegrabwalk (swaps MagicGnomeBase.GrabAngryGnome.Run/Cleanup), snoopleak (PrivateEyeInteractions.SnoopForClues.Run/Cleanup), household gate oldsibhh, disposebase2 (MosquitoRepellent / FVShoppingRegister / ClothingPedestal / PetBowlBottomless.Dispose), all off by default
            ApplySib3Fix1205();   // docs/926 (Sib3Fix1205.cs): gypsyfishpick (swaps GypsyCaravan.GetRandomItem(Sim)), relicregalarm (RelicStoreRegister.Dispose), crowdendalarm (CrowdMonster.ProcessEvent), bowlcosmicalarm (BowlingLane.StopTimers), all off by default
            ApplyAlarmSib1205();  // docs/907 (AlarmSib1205.cs): alarmteardown2 (swaps InteractionInstance.Cleanup, Sprinkler.PlayWithSprinkler.Cleanup), household gate alarmteardown2hh, disposebase3 (PinballMachine / PinballMachineDecades / BBallArcade.Dispose), beehivealarm (BeekeepingBox.ProduceHoney), all off by default
            ApplyMoveApplyGuard();  // docs/2022 (MoveApplyGuard.cs): moveapplyguard (swaps GameplayMovingModel.Apply), OFF in v0.3.6
            ApplyJazzParamRemap();    // docs/2211 (JazzParamRemap.cs): jazzparamremap, off by default; here (not in Apply) so the package tuning is read; swaps StateMachineClient.SetParameter (YesOrNo, object)
            ApplyAcLotHome();  // AcLotHome.cs (docs/4815): aclothome, ON (logic improvement and crash guard); hooks go in only when on at load
            ApplyGhostJobLoad();  // GhostJobLoad.cs (docs/4801): ghostjobload, ON (restores EA intent); hooks go in only when on at load
            ApplyRenoPurchaseFlush();  // RenoPurchaseFlush.cs (docs/4902): renopurchaseflush, ON; LotManager.ExitingBuildBuyMode subscriber, added only when on at load
            ApplyActDelay();      // ActDelay.cs (docs/684): actdelay probe, pass-through (off)
            ApplySimbotWater();   // docs/2025 (SimbotWater.cs): forcedtraitroom, simbotwatergate, hydrophobicwaterplay, mermaidhydrophobic (+ hh)
            ApplyPregMoodUnsub();  // PregMoodUnsub.cs (docs/5007): pregmoodunsub, ON; swaps Pregnancy.ClearPregnancyData only when on at load
            ApplyCEventStale();   // docs/969 (CEventStale.cs): ceventstale, off by default; installed only when the package has it True; swaps CareerEventManager.RunEventDelegate and SureShotEventDelegate
            ApplySchoolOppKeep(); // docs/972 (SchoolOppKeep.cs): schooloppkeep, off by default; installed only when the package has it True; swaps OpportunityManager.CancelOpportunityByCategory
            ApplyTraitWeights();   // docs/2092 (TraitWeights.cs): traitweights, off by default
            ApplyRhTryBaby();  // RhTryBaby.cs (docs/5001): rhtrybaby, ON; swaps InteractionInstance.EndCommodityUpdates (chains with facilityplan's swap) only when on at load
            ApplyPregReveal();  // PregReveal.cs (docs/5003): pregreveal, ON; swaps Pregnancy.HourlyCallback and ShowPregnancy.Definition.Test only when on at load
            ApplyTreehouseTrait();  // TreehouseTrait.cs (docs/5004): treehousetrait, ON; swaps Treehouse.TryForBaby.OnWooHooFinished only when on at load
            ApplyGroupieClear();  // GroupieClear.cs (docs/5006): groupieclear, ON; swaps GroupingSituation.OnParticipantRemoved only when on at load
            AppliedLog().Add("tuned: save-barrier: kCloudedSaveQueue=" + (Instantiator.kCloudedSaveQueue ? 1 : 0));  // read here: Apply only sees the C# default
            try { Alloc87Sync(); } catch (Exception) { }  // docs/625: before any save loads, when the tuning turns them on
        }

        static void TunedLog(string tuning, bool ok, string what)
        {
            AppliedLog().Add("tuned: " + tuning + " on: " + what + (ok ? " patched" : " MISSING"));
        }

        // Null when target.method exists and is not compiled yet (a Patch would go in), else "Type.method".
        static string NotPatchable(Type target, string method, Type[] args)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            MethodInfo t = target.GetMethod(method, all, null, args, null);
            return t != null && !Compiled(t) ? null : target.Name + "." + method;
        }

        static bool Compiled(MethodInfo t) { return Marshal.ReadInt32(new IntPtr(t.MethodHandle.Value.ToInt32() + 0x14)) != 0; }

        internal static List<object> AppliedLog() { return (List<object>)AppDomain.CurrentDomain.GetData("ts3fixes.applied"); }

        // A patch target from GetNestedType/GetType is null when that type is missing (e.g. a core mod without it)
        static string TypeName(Type t) { return t != null ? t.Name : "<null>"; }

        // Counters, read by test tools: [0-3] go-home runs/shortcuts/no spot/loop guard, [4-6] buildings, [7-18] lot
        // trips (visit, visitlot, gotolot, gotocommunity: runs/shortcuts/no spot each), [21] houseboat placements,
        // [22-23] broadcaster pulses/skipped, [24-26] route backoff, [27-36] route fixes (RouteFixes.cs), [37-39] SafeSpot
        // verdict cache hits/misses/full checks, [40-43] save cleanup (SaveCleanup.cs), [44-45] Overwatch stuck-check
        // plans/yields (OverwatchStuck.cs), [46-51] watchdog idle cases (RouteFixes.cs: idle on an unroutable spot, hidden
        // room, stationary a sim-day, route plans failing, routability checks asked, route-fail Sims tracked), [52] empty life-event lists trimmed, [53] memory snapshots capped (SaveCleanup.cs), [54-55] route
        // adaptor callbacks unsubscribed after DoPortal / stale ones removed by the save cleanup (PortalAdaptorLeak.cs), [56-58] async
        // route plans started/yields/poll cap reached (RouteBackoff.cs, with ts3native [RouteAsync]), [59-61] CAS incremental
        // fills started / hair preset cache hits / preset lookups run (CasGrid.cs), [62-64] lot object query cache hits /
        // misses / clears on object destroy (SpatialCache.cs), [65-67] routability cache hits / plans
        // recorded, stuck checks skipped for busy Sims (FewerPlans.cs), [68-70] save identity tables converted / most entries
        // in one table / table grows (RefTable.cs), [71-73] serializer type caches started / answers from the cache /
        // answers stored (CachedReflection.cs), [74-75] motive bar updates without / with image loads, [76-77] moodlet grid
        // in-place updates / rebuilds (UiCaches.cs), [78-79] Sim name cache hits / misses (NameCache.cs),
        // [80-82] lot detail priority answers from the tick set / tick sets built / verify mismatches,
        // [83-84] cane-walk checks answered early / passed to the game, [85-87] hours-of-operation memo hits / misses / verify mismatches,
        // [90-92] SafeSpot placements answered by a stored FindGoodLocation result / searches run / verify differences (switch safespotreuse),
        // [88-89] tooltip window walks skipped / run (ScriptHotSpots.cs),
        // [93-98] spring wildflower fires / tries / placed / failed / longest ms / save aborts (wildflowerprobe, wildflowertask; ScriptHotSpots.cs, docs/110),
        // [99-101] invcache (ScriptHotSpots.cs, docs/115): dispatches from the kept handler list / lists built / verify mismatches, [102-105] door mirror: door imports seen / lot invalidations / lot tables built /
        // builds refused (doormirror; DoorMirror.cs, docs/105 §10.5), [106-121] [AutShadow] pilot (AutShadow.cs, docs/122): A0..A5,
        // L pairs / equal / Test agree / top-1 agree, skips, warm-in reference runs, requests posted, Begin busy, mod-guard
        // skips, managed exceptions in the driver, [122-126] [AutShadow] mod guards (docs/128 §5): sf skips, G-M4 methods /
        // us / foreign swaps, G-M5 overriding mod types, [127-131] 3 AM stuck checks in our task (stuckcheckasync; FewerPlans.cs,
        // docs/134 §8): queued / run / dropped / most waiting / longest wait in sim-seconds,
        // [132-136] replan defer / spread (ReplanDefer.cs, docs/141 §6): interrupts inserted, eligible calls kept sync, calls
        // held back, calls replayed, replay exceptions,
        // [137-145] candidate-loop caps (CandidateLoops.cs, docs/141 §7): safe-spot calls capped / limit reached, farthest-lot
        // calls / plans / cache answers / unplanned after the cap, indoor-position calls / plans / rooms given up, [146-155] unseen script throttle
        // (UnseenThrottle.cs, docs/144): environment calls classified / unseen / skipped, motive updates classified / unseen /
        // skipped, broadcaster per-object rule unseen pulses run / skipped, unseen motive updates leaving a need <= -95, gate restarts,
        // [156-166] NRaas Overwatch nightly cleanups spread (OverwatchSpread.cs, docs/145),
        // [167-176] NRaas ErrorTrap load-up inventory check spread (ErrorTrapSpread.cs, docs/146).
        // [177-196] EA maintenance alarms spread (EaSpread.cs, docs/147): venue cleanup passes / lots / Sims stepped / ticks /
        // longest tick us / verify objects left to clean / passes stopped, pet pool alarms moved to our task / pets added / ticks /
        // most ticks for one alarm / alarms left to the game (busy), decay passes / Sims queued / pairs stepped / pairs dropped /
        // ticks / longest tick us / passes finished early / decay steps that threw, [197-200] unseen traffic cars: LiteDriver spot asks / unseen car + spot / turned down (stays parked) / seen (UnseenThrottle.cs, docs/143 §8.5), [201-206] reserved, [207] extra pet pool alarm fires dropped (second chain), [208] most decay pairs stepped in one tick, [209] most venue-cleanup units (objects tested, cleaned or repaired, per-lot steps) in one tick, [210] most Overwatch inventory items checked in one tick (OverwatchSpread.cs), [211-212] ErrorTrap inventory check: largest inventory checked whole (items), most items checked in one tick (ErrorTrapSpread.cs), [213-222] other branches (registry), [223] longest Overwatch cleanup type run whole at its slot (us), [224] Overwatch types that took >= 50 ms at their slot (OverwatchSpread.cs), [225-227] unseen motive catch-ups: most in one sim tick, held a tick by the per-tick cap, longest catch-up call (us) (UnseenThrottle.cs, docs/144 §8), [228-237] route sources and redundant-plan cuts (RouteSources.cs, docs/151 §6): plans classified / classifier us / V3 leg-end replans D1 could skip / V4 houseboat leg plans / V5 bouncer at its slot / V7 watchdog checks a successful plan answered / D1 replans skipped / D3 bouncer routes skipped / D5 checks skipped by the memo / D5 Sims left by the cap; per-bucket data in AppDomain ts3fixes.routesrc (int[64]),
        // [238-243] docs/163 sync-plan callers: stuckchecknear checks run / plans / checks where every point failed (FewerPlans.cs), failrepeat failures recorded / repeats answered / ms of the recorded plans those repeats skipped (RouteBackoff.cs).
        // [251-254] docs/163 §7 owner-task own STARTs: drivertaskasync traffic car / ridden vehicle STARTs sent, stuckcheckown STARTs sent, of those started by ts3native (RouteBackoff.cs).
        // [244-245] overwatchchain: Overwatch alarms run as a chain / ticks yielded between types (OverwatchSpread.cs, docs/145 §10).
        // [255-259] overwatchstuckslice: ticks taken in the Stuck Check's Sim walk / Sims walked / longest stretch without a tick (us) /
        // Stuck Check runs / stretch time summed (ms) (OverwatchStuck.cs, docs/145 §12; measured with the switch off too).
        // [270-275] seasonmarkercache (SeasonMarkerCache.cs, docs/74 §11 (a)): answers from the list / marker queries passed (not eligible) / verify checks / verify mismatches / seeds / markers in the list;
        // [276-278] safespotyield (SafeSpot, docs/74 §11 (b)): yields after a FindGoodLocation / placements given up after a yield (Sim seen or gone) / searches not yielded (no yield context or not the Sim's own task); [279] spare.
        // [280-289] disposespread (DisposeSpread.cs, docs/74 §12): destroys queued / destroyed by our task / destroyed at once by a flush
        // (save, travel, build/buy) / game path taken (unsafe or not live) / most waiting / longest slice us / already destroyed at
        // their turn / queue full (game path) / dropped (world unload, Destroy threw) / longest wait in ticks.
        // [290-292] overwatchstucknotice (OverwatchNotice.cs, docs/145 §13): Overwatch stuck notices held / summaries shown / Sims named.
        // [9810-9811] owprobespawn (OverwatchProbe.cs, docs/2075; reservation fixes-9810): spawn-spot probes marked (hidden from
        //   Overwatch) / spawn-spot probes left counted (owprobespawn or owprobeplans off). 9812 spare.
        // [24640] owprobespawn errors (OverwatchProbe.cs, docs/2075; block 24640-24679, fixes-24640).
        // [293-294] owprobeplans (OverwatchProbe.cs, docs/163 §9): EA stuck-check plans hidden from Overwatch's Stuck Check V2 / stuck-check runs flagged.
        // [295-296] preplancb (RouteBackoff.cs, docs/185 §5): AboutToPlanCallback pre-calls before a START / door lists restored after the original plan.
        // [297-301] stuck-check outcomes (FewerPlans.cs StuckCheckRun, docs/163 §10, counted with any switch): [297] stuckcheckcap PROBE marks
        // ts3native accepted, then per check: [298] no plan (moved / early return), [299] a probe succeeded (not stuck), [300] every probe
        // failed before the last round (re-armed), [301] every probe failed in the last round (reset).
        // [302] overwatchstuckslice: longest stretch seen at the IsSelectable hook (us) (OverwatchStuck.cs, docs/145 §12).
        // [303-312] unseen-Sim fallback (UnseenFallback.cs, docs/202): stuck checks deferred / run (seen), plans marked / cut,
        // teleports / refused, no-retry answers, plans seen, marks refused, longest marked plan (ms).
        // [313-318] unseenfbpre (UnseenFallback.cs UfPre, docs/202 §3.5): teleports after a walk-time hold / eligible but no reachability
        // proof (planned normally) / proven unreachable (failed at once) / holds given up (seen, moved, interrupted: planned normally) /
        // holds started / longest hold (sim-minutes); [319-322] unseenfbarrive / unseenfbleave (§3.6): arrive hand-offs / arrive no hand-off
        // or proof, leave teleports / leave no hand-off or proof; [323-325] other branches; [326-327] D paths skipped for a missing
        // verdict (normal plan instead, no sim-thread check) / D cells filled from those normal plans (UfFillNote).
        // [328-340] D / D-arrive / D-leave reject gates (UfPre / UfArrive / UfLeave, docs/202 §3.5.1, shared by the three switches,
        // counted for unseen Sims (D, D-arrive) and seen-but-movable ones (D-leave)): no goal or not the Sim's own task / too short /
        // Sim rules / not a standing unseen townie / car or boat / goal on the Sim's lot / goal lot refused / goal indoors or off the
        // ground / caller not a follow helper (frames in AppDomain ts3fixes.unseenfb.callers) / no yielding context / colour gives no
        // same-component proof / goal not routable or no route profile / D-leave goal in view.
        // [341-347] lot trips with D's hold (docs/202 §3.6.4, unseenfbtrip / unseenfbtriphold): mod subclass trip runs / shortcuts /
        // no safe spot (ShortcutToLot idx 341), trips placed after a walk-time hold (any kind) / holds given up or refused (seen at the
        // start, Sim or spot seen, moved or interrupted: the game's trip runs) / refused: start and lot proven in different flood
        // colours / refused: not the Sim's own task or no yielding context.
        // [348-353] loop detector / breaker (UnseenFallbackLoop.cs, docs/202 §5.7); [354-362] other branches (registry).
        // [363-370] unseenfbfinish (UnseenFallbackFinish.cs, docs/202 §3.4.2): holds claimed / walks finished at the route end /
        // not placed at the end (seen or gone at placement: replanned from where it stood) / holds given up (seen, route changed or
        // ended, not routable: the Sim walks on) / ids flagged finishable / not flagged: route end seen or a household Sim on its lot /
        // not flagged: route shape (not one open walking subpath, slaves, follow-up actions, Sim rules) / longest hold (sim-minutes).
        // [371] UfHeld posture chains that did not end within 16 postures (a loop: held, issue #89, UnseenFallback.cs), [372] posturepopcycle:
        // pops sent down the setter's unwind instead of Compatible (PosturePop.cs, issue #89).
        // [373-379] seasonimposter (SeasonImposter.cs, issue #82): lots queued / warm rebuilds in play / cold rebuilds in play
        // (seasonimpostercold) / rebuilt at a save or travel flush / dropped (lot gone, world unload, threw) / longest rebuild ms /
        // most waiting. [380-390] EA fixes (EaFixes.cs, issues #86-#90): preferredservice extra entries removed / stale entries
        // re-picked / swept at save, socialworkeronlot visits that waited / (not used), eanullguards bribe / topic / motives / carry,
        // showstagethrowables items destroyed, firepitchair chairs destroyed. [391-392] ageupkeepoutfits (EaFixes.cs, issue #100):
        // outfit swaps skipped after a failed build / descriptions with no Naked and no Everyday outfit at the last count.
        // [393-410] dead references (DeadRefs.cs, issue #91): deadrefguards Get refusals / aging states refused; deadrefsweep
        // relationship keys / relationship entries / aging states / alarm owners / react times / coworker-boss-chess / topics /
        // fishers / Sim fields / passenger-horseshoe entries removed, passes finished, slices, longest slice us, total ms,
        // longest save pass us, refused or stopped.
        // [411-422] save cleanup spread pass + savecleanupaggressive (SaveCleanupSpread.cs, docs/14 §8): passes finished, slices,
        // longest slice us, total ms, refused or stopped, outside-household pictures, quiet friend pairs, history entries,
        // dead outfits, dead Sims disposed, cleanse skipped for Overwatch, dead passport lists seen. [423-426] played households
        // (PlayedHouseholds.cs, docs/14 §8.6): set size, ids added, lighter-tier pictures removed, aggressive actions skipped.
        // [427-438] Compaction (Compaction.cs, docs/204): saves seen, compactions started, offers, accepted, declined, refused by state,
        // skipped / failed, queue entries recorded, re-pushed, not pushed, not restorable, pushes that threw; [439] restores finished.
        // [440-447] venue memo (VenueMemo.cs, docs/122 §14.24): GetTuning memo hits, misses, verify mismatches, clears; venue
        // scores by the hook's steps, passed to the game's method, verify mismatches, verify checks.
        // [466-480] free vacation (EaVacation.cs, issue #97, docs/210): vacexport adults exported / dream managers from the export,
        // vacstoreguard slots re-added / stores that threw / bring-backs scheduled at load / dead-pickup trips ended at load,
        // vacreturnskip adults skipped / returns ended, vacteendelete deletions deferred / teens rejoined / returns from the check,
        // vacexitreturn adults brought back at exit, vaclistenernull null states skipped, vacimportfix ids refreshed / expiry skipped.
        // [448-465] offload Mode R (AutOffload.cs, docs/208): env / bcast items, A0-A5, exceptions, dry checks. [481-490] offload
        // apply (docs/208 §8): env ready / applied / no answer / stale / applied = live, bcast ready / applied / no answer / stale / same order.
        // [534-537] autofftick (AutOffload.cs, docs/206 §15): items, A0, A2, unfinished.
        // [538-541] go-live cost guard (AutLive.cs, docs/124 §17.10): windows closed, skip windows, searches skipped, last ratio
        // (cost per mille of the scoring saved; -1 = no reference yet).
        // [550-565] autlivelate (AutLive.cs, docs/217 L1): later slices checked, refused by age/epoch/state/lot/head/actor/other,
        // late objects consumed / stale, consumed by age 1/2/3+ ticks, B14 us consumed / game late / game invalid.
        // [566-574] G8 (AutLive.cs AutPushHook, docs/124 §8): pushes, no-pick searches, MakeSimGoHome fallbacks, Sim-hours x100,
        // request-to-push latency 0/1/2/3/4+ ticks (Mode 3 searches).
        // [575-601] go-live per-search feature mask (AutLive.cs, AutLiveCore.Feat bits late, prelearn, tierreqlots, rain,
        // desirefn, satb, guard, cold, partial): 575-583 searches per bit, 584-592 mismatches (dry unequal or replay mismatch),
        // 593-601 give-ups (live-drop fallbacks, dry-nocmp).
        // [491-533] unseen wake-ups (WakePark.cs, docs/211: wakeprobe / wakepark / wakepoll): see the header of WakePark.cs.
        // [602-604] [AutShadow] G-M6 (AutShadow.cs ClosureSweep, PR #112): closure methods IL-hashed, hashes not from a checked
        // build (owners whose closure reaches it skipped), hashing us. [605] G-M6 guard faults (> 3 mismatches on checked-build MVIDs: IL check ignored). [606] G-M6 owners (definitions + implementors) skipped this load.
        // [641-646] unseenroute (UnseenFallback.cs UfPre relaxed / UfSnap, docs/202 §3.9): relaxed acts (placed at the goal after
        // the hold), acts without a verdict, acts with the colour unknown, holds shortened by the fast-leg estimate, snap-backs placed
        // mid-trip (exact plan from there), snap-backs that planned from where the Sim stood.
        // [647-658] unseenroute2 (UnseenFallback.cs, docs/202 §3.9.5-§3.9.7): acts of plans made in another task, plans refused
        // inside another plan's callback, group acts (members placed with the leader), groups refused (a member seen, held or
        // not human; or a member's own plan), child acts, B passes (street / public lot, same colour), C learn plans (real plan,
        // result cached), C cached hits, D checks (a placed Sim seen again), D repairs (moved to the lot entry), ghost starts
        // (ts3native [UnseenGhost] took the id, footprint removed), ghost exits (off the native set, footprint back).
        // [659-660] unseen-direct pacing (AutLive.cs PaceCharge, docs/222 §8): us charged to B13's yield timer, yields brought forward.
        // [661-669] G8 by actor class (AutLive.cs G8Note, docs/222 §8): unseen searches / pushes / no-pick / GoHome (661-664), seen
        // (665-668), unseen Sim-hours x100 (669).
        // [670-679] autunseencmp Dry per-definition compare (AutLive.cs DefCmpNote, docs/222 §9): searches, pairs, worker-fail /
        // game-pass, worker-pass / game-fail, both pass, both fail, late-slice pairs, late-slice mismatches, objects skipped, snapped slices.
        // [680-682] outfitwaitpoll (OutfitWait.cs, issue #115): outfit waits gone stale, minute polls, stale waits that ended.
        // [933] outfitwaitpoll (OutfitWait.cs, issue #40): stale waits ended because the helper's Sim is destroyed.
        // [2006-2007] ageupswap (AgeUpSwap.cs, docs/503): age-up swaps EA refused and moved to Everyday, age-up tasks released with no swap.
        // [2003-2005] outfitwaitpoll stale-wait causes (OutfitWait.cs, issue #115, docs/224 §5): own swap pending, replaced, nothing pending.
        // [2008-2009] outfitwaitpoll (OutfitWait.cs, docs/224 §5): pending-outfit resets while a helper waits: instant switches, delayed swaps by another path.
        // [2124-2127] outfitwaitend (OutfitWait.cs, docs/583 §1): off-screen NPC outfit waits ended with EA's instant switch / would end (switch off) / kept past the mark / errors.
        // [3544] outfitwaitpoll household rule (OutfitWait.cs, docs/580 §15): stale waits of a live player Sim kept on EA's per-tick loop.
        // [2124-2127] outfitwaitend (OutfitWait.cs, docs/601 §1): off-screen NPC outfit waits ended with EA's instant switch / would end (switch off) / kept past the mark / errors.
        // [683-684] bakesaleseller (BakeSale.cs, issue #102): dead-seller reads, orphaned NPC tables given a new clean-up alarm.
        // [685-686] docs/222 §10: unseen-direct pairs with a RabbitHole target sent to the game's C1 (autunseenrh; in Dry the same pairs
        // skipped by autunseencmp), worker-pass / game-fail compare pairs whose worker score is 0 (BestScores drops both).
        // [2002] uniformbackup (UniformBackup.cs, issue #101, docs/502): stale career uniform backups cleared.
        // [2014] nullservice (NullService.cs, docs/504): null elements dropped from Services.AllServices.
        // [2015] rabbitholedoor (RabbitHoleDoor.cs, docs/505): rabbit hole door requests that threw SacsErrorException, skipped.
        // [2026-2028] photosession (PhotoSession.cs, docs/508): expected Sims dropped, sessions ended by the hook, sessions ended at world load.
        // [2029] eggspot (EggSpot.cs, docs/508): egg positions refused because they are off the hunt lot.
        // [2030] graduationtable (GraduationTable.cs, docs/508): graduation waiting-loop ticks that found no table.
        // [2035-2036] jazzparam (JazzParam.cs, issue #166 build 21, docs/511): UpdateJazzParameter NullReferenceExceptions with no posture, caught.
        // [778-784] unseenprobe/unseenpark (UnseenThrottle.cs, docs/245): low-LOD refreshes run, us in those runs, gap histogram.
        // [818-823] unseenpark (UnseenThrottle.cs, docs/243 §9): held, snap-back, exempt, searches unseen / seen, arrivals; [824] most snap releases in one tick (the stagger working), [825] polls of a seen held Sim deferred to its slot.
        // [836-849] unseenboat (UnseenBoat.cs, docs/248): get-in replans seen by UbCountReplan (switch on or off), of those seen, unseen; shortcuts, no spot, refused route, refused Sim, houseboat teleports, owned boat, candidates (transport or houseboat trips), seen or ended during the gate or wait, refused goal, longest wait (sim-minutes), colours unknown.
        // [948-949] unseenboat no-refusal split (UnseenBoat.cs UbBookReplan, docs/247 §12.11): boat replans booked with no sUbLastWhy entry (the Sim never reached UbTrip, or the 512 clear) / their ms.
        // [854-861] scopegap (UnseenFallback.cs UfDriverless, UfSlowPlanLog; counters only): driverless routes (who == null) by Vehicle+IOwnableVehicle / Vehicle not ownable / household or selectable Sim in Occupants / not a Vehicle; plans of Sims in 80 m viewer range only (viewer bit, no on-screen, no reach), of those >= 250 ms, their total ms; driverless total.
        // [850-853] unseenboatstart (docs/248 §10): Sims leaving a houseboat: candidates, shortcuts, no spot, left dirty (must stay 0). Subsets of [845], [839], [840].
        // [2033-2034] buffupdate (BuffUpdate.cs, issue #166 build 20, docs/510): out-of-sync exceptions from UpdateBuffs, caught.
        // [2020-2021] roundupgone (RoundUpGone.cs, #814 §1): prankster round-ups with a disposed requester sent away / seen with the switch off (EA throws).
        // [2039-2040] carnoroute (CarNoRoute.cs, issue #166 build 33, docs/513): car drives with no car routing component, returned false.
        // [2031-2032] convturn (ConvTurn.cs, issue #166 build 19, docs/509): stuck conversation turns seen by a scoring call, turns taken.
        // [2041-2042] npcdriverpool (NpcDriverPool.cs, issue #166 build 37, docs/514): bad pooled driver descriptions EA would hand out, dropped.
        // [687-689] routefaillog (RouteFailLog.cs, docs/226): routefail lines, showoff lines, lines dropped by the cap.
        // [760-762] savedstacks (SavedStacks.cs, docs/242): saved methods remapped to stubs, left dropped, stubs with no checksum.
        // [690-743] unseencost (UnseenCost.cs, docs/227): unseen-check calls / top-level / timed / us per site, interop calls,
        // Sim asks vs distinct Sims per tick, the probe's own calibrated cost. [750-757] unseencost sites utfetch + utlookup (docs/227 §9).
        // [2043-2044] bookcarry (BookCarry.cs, docs/515): carry state machines Book.StopUsingBook dropped without an exit, ended.
        // [6000-6002] cloudedrecloudunits (CloudedRecloudUnit.cs, docs/370 §78.2): units out, units refused, hull re-parents.
        // [5230-5235] cloudedrecloud (CloudedRecloud.cs, docs/370 21): re-clouds, page-ins ok, page-ins differ, refused, page files written, page rows paged in.
        // [6003-6012] cloudedborn (CloudedBorn.cs, docs/370 P2 + 13; moved off 1980-1987 / 1992 (unseenoutfitdefer kOd = 1981), then off 1952-1961 (unpause-watchdog reservation 1952-1965) at the 1205c merge): marks, page-ins ok, page-ins failed, refills, forced-first loads, manifests read, unknown-scope page-ins, census differs.
        // [6074-6077] cloudedsaveload (CloudedSaveLoad.cs, docs/370 10.1): loads that held deferred lots, held post-loads run at page-in, list-mismatch loads (every deferred lot in at once, vanilla), deferred lots that failed to page in before a save.
        // [1974-1979] cloudedcensus (CloudedCensus.cs, docs/370): lots, cloudable, objects, cloudable objects, unknown-fact lots, check errors.
        // [9845-9850] ageupabort / ageupkeepoutfits path ran, acted household, acted NPC (AgeUpAbortCore.cs, docs/205 1.5).
        // [9875-9876] ageupabort leftover aging alarm after a deferred age-up: cancelled, cancel failed (docs/512 6).
        // [2037-2038] ageupabort (AgeUpAbort.cs, issue #166 build 32, docs/512): deferred age-up builds aborted during instantiation, caught.
        // [2045] deadrefsweep phase 9 (DeadRefs.cs, issue #166 build 42, docs/516): dartboard entries that were gone (players quit, current player / cheating Sim cleared).
        // [2046] deadrefsweep phase 10 (DeadRefs.cs, issue #166 build 40, docs/517): object use, reference and routing-reference list entries that were gone.
        // [2047] deadrefsweep phase 11 (DeadRefs.cs, issue #166 build 43, docs/519): object owner components whose owner or thief Sim was gone (relinked or dropped).
        // [2048] deadrefsweep phase 12 (DeadRefs.cs, issue #166 build 41, docs/522): ObjectDisposed handlers of relationships nobody holds, removed.
        // [2049] deadrefsweep phase 13 (DeadRefs.cs, issue #166, docs/523): celebrity waiting-to-react entries that were gone, removed.
        // [994] deadrefcooking (DeadRefs.cs phase 14, docs/205 §4): CookingProcess ObjectDisposed handlers removed. [995-996] deadrefconvo (phase 15, docs/517 §4): gone conversation members removed / conversation visits skipped for a household member.
        // [997] takeariskguard (TakeARiskGuard.cs, docs/529 §4): Take a Risk liking updates skipped (null relationship, EA would throw).
        // [12250-12254] spellchance(hh) (SpellChance.cs, docs/2229; reservation fixes-12250, block 12250-12299, 2026-12-19,
        //   fix/spellchance; 12255-12299 spare): moon terms scaled / Upgrade rolls on Upgrade's level / of them a household caster / would (off or scope) / errors.
        // [1014-1017] permamemo (ExactMemos.cs, docs/245 §5 H): hits / misses / verify mismatches / table clears. [1018-1019] buffremovenoop (docs/95 §5.5): early returns / calls passed on.
        // [1060-1063] decaymemo (WriterMemos.cs, docs/275 M1): hits / misses / verify mismatches / buff adds seen. [1064-1068] zdemptyout (docs/275 Z1): HasStereo calls / of them empty table / UpdateTimeOut calls / of them empty table / verify mismatches.
        // [1020-1023] catnamecache (ExactMemos.cs, docs/96 B2): hits / misses / verify mismatches / clears. [1024-1037] AM-1 (AutRoomMemo.cs, docs/97 §7): pairs, segments, room memo hits / misses / verify mismatches, calls outside a pair, floods inside a pair, memo drops inside a pair, segment time buckets <1/1-2/2-5/5-10/>=10 ms, max segment us.
        // [2050] rewardgiver (RewardGiver.cs, docs/525): owner components SetRewardGiver added in place of EA's NullReferenceException.
        // [2054] leavejobdispose (LeaveJobDispose.cs, docs/529 §2): deferred job leaves done at once for a description being disposed at work.
        // [2053] unused (a bedpartner fix was dropped: simler90's core already guards the partner in BedMultiPart.ClaimOwnership, docs/529 §1).
        // [2051-2052] datingprofile (DatingProfile.cs, AutShadow.cs MetPeek, docs/528): SimHasProfile answers turned false (a record with no profile) / DidSimsMeetOnline calls answered without making a record.
        // [2055-2057] deadrefsweep object walks (DeadRefs.cs, docs/205 §2.3a): GameObject walks shared by phases 10-12, ms in finished
        // walks, walks asked by kSimDestroyed / kSimDescriptionDisposed (the rest are the daily walk).
        // [2058] invnotyet (InvNotYet.cs, issue #166 build 13, docs/531): objects TryAddObjectToInventory destroyed and refused for a Sim with no inventory yet.
        // [2059-2060] metricskillmissing (MetricSkillMissing.cs, issue #166 build 94, docs/532): skill metric titles / descriptions given an empty skill name, values answered Map0 (neutral), for a skill with no static skill.
        // [2061] fireworksfizzle (FireworksFizzle.cs, issue #166 build 23, docs/533): fireworks watchers finished on a fizzle without EA's LaunchFailure state request.
        // [1345-1347] fightorphanwait (FightOrphan.cs): snow/water fight Waits the fight no longer holds (or whose fight / controller alarm is gone) ended after two hourly passes / left per pass (switch off) / errors.
        // [1348-1350] poolnolane (PoolNoLane.cs): autonomous GetInPool / DoggyGetInPool offers refused for a pool with no enabled Inside lane / would have been refused (switch off) / errors.
        // [1351-1352] spare (his 3998-3999 under the PR's numbering).
        // [1353-1356] venuepicktime (VenuePickTime.cs, logging only): venue arrival picks timed / picks whose searches took >= 200 ms / ms in those searches / errors.
        // [1357-1359] venuepickfast (VenuePickTime.cs, timing only, NPCs only): yields before a venue arrival motive search / searches not yielded (not the Sim's own task, no yield context, a player Sim) / errors.
        // [1360-1369] autonomyfailcooldown (AutonomyFailCooldown.cs): autonomous offers refused in a cooldown / would have been refused (switch off) / route failures recorded / cooldowns started / route failures of household, selected or unknown-scope Sims not recorded / errors / continuation route failures recorded on their pusher / all-targets cooldowns started / route failures not counted after a locked door / route failures of a Hidden (script-pushed) head not recorded.
        // [5470-5473] autonomyfailcooldownhh (AutonomyFailCooldown.cs; block 5470-5479, 5475-5479 spare): household offers refused / would have been refused (a switch off) / household cooldowns started / household all-targets cooldowns started.
        // [5474] routefailflagfix (RouteFailFlagCore.cs RunLeavesLearnedOut, MopUnreachable.cs MuClosest): learned burnt tiles left out of an autonomous MopBurnt run's next-tile pick (per pick).
        // [1374-1375] autonomyfailcooldown (AutonomyFailCooldown.cs, follow-up): route failures of a head with search type None not recorded / NPC pianist breaks after a failed PianistPerform route.
        // [2778-2779] errortraploop (ErrorTrapLoop.cs): ErrorTrap re-run loops ended (same error 3 times on one non-Sim task) / errors.
        // [2784] errortraploop (ErrorTrapLoop.cs, diagnostic): OnScriptError hook calls with a re-run answer and the switch on.
        // [2783] tagunseen (TagUnseen.cs): Tag players sent out at the no-route cap (120 sim min of laps with no route).
        // [2788] watchdog (RouteFixes.cs NotePlanResult): failed plans of a bouncer in VelvetRopes+WatchDoor, not counted for "route plans failing".
        // [2785-2787] socialnoeffect guard (SocialNoEffectGuard.cs): socials with no rule ended at GetStateMachine / no rule with the switch off (EA throws) / errors.
        // [6800-6839, 6880-6919] doorbumpdedup / sendhomenull / npcpopcensus / servicesloopguard / servicerobotnull / instnullguard (NpcPop.cs, NpcPop2.cs, docs/997): see the counter lists there.
        // [2775-2777] rolenullpurge (RoleNullPurge.cs): null role lists removed / null Roles removed / errors, before EA's VerifyRoleGivingObjectRoles.
        // [2797-2799] loopidlebridge (LoopIdleBridge.cs): stale bridges (host reset, no C++ driver) dropped in Sim.LoopIdle / seen with the switch off (EA throws) / guard errors.
        // [2016-2019] bridgeguard (BridgeGuard.cs): bridges RequestState is certain to throw on (SittingInVehicle.Idle, SocialComponent.GoToStance, Sim.LoopIdle): on a disposed machine dropped / seen with the switch off (EA throws) / on a busy machine dropped / guard errors.
        // [2719-2721] fightstaycap (FightStayCap.cs): Sims released from a snow/water fight after 120 sim min / hook errors / fight members not found.
        // [2780-2782] fireworkswatchlate (FireworksWatchLate.cs): late watchers sent through LoopWatch before Exit / members not found (EA's Run used) / EA's Run threw SacsErrorException (switch off).
        // [12200-12203] designercookmetric (DesignerCookMetric.cs, docs/2226): Natural Cook metrics with the cooking-appliance points / left to EA (switch off) / errors / metrics changed. 12200-12249 reserved (fixes-12200).
        // [4078-4079] unseenrelax (RouteBackoff.cs UrxBegin, contributor range): unseen townie plans run without ReplanToFindObstacleWhenPathPlanFails / BlockedByPeople / BlockedByDynamicFootprints / of them still failed.
        // [6840-6849] penwait / penwaithh (PenWait.cs, docs/939 §2): waits ended with the owner gone / per site playpen pick-up, outside play, social, walker pick-up / walker take-out loops capped / stale walker flags cleared at the Test / waits ended as in EA / out of scope / errors
        // [6850-6859] flagwait / flagwaithh (FlagWait.cs, docs/939 §5): ended with the owner gone / by the cap / per site toy oven, baby basket, ping pong, shower, tattoo, dj / out of scope / errors; [6865] interactions watched, [6866] watcher passes
        // [9520-9527] bunkmakebed (BunkMakeBed.cs, docs/723; 9528-9529 spare): Make Bed runs whose parts route through another object / walked to its slots and in the part /
        // walk failed / part taken / would (off, or household without bunkmakebedhh) / EA's walk (mixed targets or gone) / errors / lifted reads.
        // [9400-9407] inventorybuffsweep / inventorybuffsweephh (InvBuffSweep.cs, docs/793; 9408-9419 spare): unpaused / dropped / kept (item still there) / out of scope / errors / passes / lines / running buff removed (Seeing Aces)
        // [6860-6864] objfailmemohh (ObjFailMemo.cs, docs/939 §3): household fails counted / not counted (transient result or a blocker) / motive objects skipped / household autonomous candidates refused / household pairs blocked
        // [4080-4082] iafailmemo (RouteBackoff.cs IaAnswer, contributor range): townie failures remembered (Sim + interaction + start lot + goal lot + options) / repeat plans answered from the memo / ms of the remembered plans the answers stood for.
        // [3982-3984] boatroutenull (BoatRouteNull.cs): Boat.RouteBoatToLandOnWayToPosition false for a boat with no RoutingComponent / seen with the switch off (EA throws) / errors.
        // [4070-4074] boattrip (BoatTrip.cs): boats placed or moved to an open-water cell / trip starts that took a boat start, a walk or another shore / boat plans a step 1-4 answered / trips where every step failed / leftover boats released, parked or footprint off.
        // [4075] boatplace (BoatPlace.cs): boats placed on an open-water cell outside the lot. [4076] retryscope (RetryScope.cs): scope answers sent again before boattrip's sync plans. [4077] boatlandstuck (BoatLandStuck.cs): Sims put ashore by Boat.GetOut after a failed GetOutOfBoat.Run.
        // [3985-3987] outfitmissing (OutfitMissing.cs): SwitchOutfitHelper.Init for a missing outfit (pregnant Sims' special outfits) made no-change / seen with the switch off (EA throws) / guard errors.
        // [3988-3990] ageupdupinst (AgeUpDupInst.cs, #553): second instantiations during a deferred age-up answered with the first call's Sim / seen with the switch off (EA throws) / no Sim made (rethrown).
        // [3991-3993] overwatchrelretry (OwRelRetry.cs): Overwatch CleanupRelationships re-runs after "out of sync" / seen with the switch off / still failing after 50 runs.
        // [3994-3997] OneOffGuards.cs: overwatchresetgone destroyed Sims skipped in a reset / seen off; motivesnohousehold CreateMotives with the NpcHousehold stand-in / seen off.
        // [4052] frontstageowner (EaNullGuards.cs): unowned FrontStageKits answered null in GetOwner. [4053-4054] careerskillnull (EaNullGuards.cs): skills EA could not add skipped in GiveCareerLevelSkills / household or unknown owners left to EA.
        // [4055] stuckhbskip (FewerPlans.cs): townie stuck checks on a non-household houseboat ended as after a success. [4056-4057] turnjigskip (JobYieldRoad.cs FpYieldHook): top-level turn-in-place checks by unseen townie boats or animals / of them skipped.
        // [2062-2064] petpoolorphan (PetPoolOrphan.cs, issue #166 build 52, docs/534): pets dropped from a pool with no household and no family links disposed / left (a Sim in the world) / Dispose threw.
        // [2065] reltablesapart (RelTablesApart.cs, issue #166 build 14, docs/535): relationship pairs whose two tables had come apart, rejoined with the other side's relationship.
        // [2067-2068] errortrapsims (ErrorTrapSims.cs): dead Sim objects dropped from NRaas ErrorTrap's CheckSim.mInited, keys left after the last pass. [2069-2071] unused.
        // [2072] celebritydeadsim (DeadSimHolders.cs): CelebrityManagers whose event listeners held a destroyed Sim, unregistered.
        // [2073-2074] seasonsdeadsim (DeadSimHolders.cs): EA Motives kSeasonTransition listeners removed, whose Sim was gone / whose Motives was replaced (RecreateAllMotives).
        // [2075] ghostreactdeadsim (DeadSimHolders.cs): destroyed Sim objects removed from live Sims' SimsReactedToGhost (EA ghost reaction list).
        // [2076-2077] casuihandlers (CasUiHandlers.cs): closed CAS windows' handlers removed from DownloadDashboard, OptionsModel and CASLogic events / CASController duplicate handlers removed.
        // [2078] errortraplookup (ErrorTrapSims.cs): NRaas ErrorTrap ObjectLookup.sLookup cache entries dropped (its Clear() forgets that table).
        // [2079] dreamnodedeadsim (DeadSimHolders.cs): EA dream nodes' owner-less trigger listeners removed whose node's Sim object is gone.
        // [2080] overwatchdeadsim (DeadSimHolders.cs): NRaas Overwatch stuck-check entries removed whose last interaction's Sim object is gone.
        // [934-935] dreamnodedeadsim / overwatchdeadsim (DeadSimHolders.cs): listeners / entries kept by the household rule (owner household, selected or unknown scope).
        // [1496-1499] swapinvokediag (SwapInvokeDiag.cs, docs/312): TargetException out of MethodInfo.Invoke on a method we swapped / other exception from one / TargetException from a method we did not swap / lines not written.
        // [2362-2365] blanktns (BlankTns.cs, docs/869): blank notices renamed with their sender / blank notices seen with the switch off / blank notices not logged (session cap or log channel) / errors.
        // [945-947] boatgetoutdiag (BoatGetOutDiag.cs, docs/257 §7): Boat.GetOut calls watched / SittingInBoat replaced by another task during the fade / NullReferenceException out of a watched GetOut (rethrown).
        // [953-954] boatgetoutguard (BoatGetOutDiag.cs, docs/257 §9): stale-posture NullReferenceExceptions out of Boat.GetOut swallowed for NPCs (Sim reset) / kept by the household rule (household, selected or unknown scope; EA's error stays).
        // [937] boatparkgone (BoatParkGone.cs, docs/257): BoatOwnable.Park calls skipped because the boat was already destroyed (no RoutingComponent; EA would throw).
        // [936] outfitwaitsaved (OutfitWaitSaved.cs): saved makeover tasks kept by the household rule.
        // [2081] errortrapctl (ErrorTrapSims.cs): NRaas ErrorTrap dereference controllers' item lists dropped after the world-load scan (they kept the whole graph until the next load).
        // [2083] outfitwaitsaved (OutfitWaitSaved.cs): MagicMirror MagicalMakeover alarm tasks resumed from the save inside EA's Wait (WaitOrig, never seen by the outfit-wait hook), actor gone, destroyed.
        // [2084-2087] simrefsdeadsim (SimRefsDeadSim.cs): live Sims' references to gone Sim objects dropped: SocialComponent.mLastTalkingTo cleared / SimRoutingComponent.mPusherSim cleared / Celebrity.mWaitingToReact entries removed / Occult*.mOwningSim reset to the current Sim or null.
        // [2088-2091] deadsimcount (DeadSimCount.cs, read-only): destroyed Sim objects still in memory now / of them destroyed 6+ sim hours ago / collected since the session began / Sim objects tracked.
        // [2200-2216] vehicle leaks (VehicleLeaks.cs, docs/544): 2200-2204 vehparkreserve dead reservations seen at a pick / cleared at a pick / seen hourly / cleared hourly / kept by the household rule;
        // 2205-2208 vehgetinleak get-ins that left their vehicle loose / throwaway released / NPC vehicle to inventory / kept; 2209-2211 vehseatdestroy seated Sims destroyed with the vehicle still there a tick later / dead refs cleared / released;
        // 2212-2213 vehfrankentaxi unused intro taxis seen / released; 2214-2216 vehprotestcar cop cars tracked / left with no driver or drive-away after a sim-hour / destroyed. "Seen" counters count with the switch off too.
        // [2235-2238] relremovesafe (RelRemoveSafe.cs): Sim removals where EA's relationship removal would throw / one-sided entries for the removed Sim / removals seen / errors.
        // [2290-2292] seasonlistener (SeasonListenerLeak.cs): stale / duplicate Motives season listeners (also off) / removed / errors or skipped.
        // [2287-2289] casfiltergrid (CasExitSweep.cs): CAS filter grids at CASPuck.Unload (also off) / restored / errors.
        // [2384-2386] splashroof (SplashRoof.cs, docs/546 §16): rain puddles on roofs dropped from NPC splash runs / NPC runs that dropped one / errors.
        // [2409-2411] shuffleboardbcast (ShuffleboardBroadcast.cs, docs/546 §17): broadcasters replaced by Shuffleboard+Play.TriggerReactions (also off) / disposed after Cleanup / errors.
        // [2417-2419] viproomrefresh (VipRoomRefresh.cs, docs/555 §3): RefreshVIPRooms calls where EA's foreach would throw (also off) / empty VIP rooms removed over a copy / errors.
        // [2420-2423] courselistener (SmallEaFixes555.cs, docs/555 §4): course listeners removed at leave / schedule rebuild / moved with the course / stale moves seen (also off) / errors.
        // [2424-2425] observatorymsg (SmallEaFixes555.cs, docs/555 §6): Simulon V stardust-only notices corrected (also off) / errors. [2426-2427] bubblepipeguard: failed-pipe exits / errors.
        // [2428-2434] buffstate (BuffSharedState.cs, docs/557): Downtrodden removals that would leave the Sim's alarm (also off) / Downtrodden alarms removed / curse removals hitting another Sim's listener (also off) / curse listeners fixed / Fertility Treatment traits removed / hypnosis+queasy handlers replaced / errors.
        // [2435-2437] storeworldevents (StoreWorldEvents.cs, docs/557 §4.2): dead object handlers on World quit / placed-in-lot and ObjectGroupSaving (also off) / removed / errors.
        // [2448-2452] bowlinglane (BowlingLane.cs, docs/559 §3): cancelled start waits released / ghost bowlers dropped / route-fail exits / join restarts applied to other bowlers / errors.
        // [2458-2460] bandjam (BandJam.cs, docs/559 §6): sweet-move requests refused for a non-playing jammer (also off) / empty-jam sounds stopped / errors. [2461-2462] statueline (§7): statue-line entries fixed (wrong dequeues also off) / errors.
        // [2926-2928] butlerpayalarm (Batch593Logic.cs, B13 §16, docs/593 V1): alarms removed / left (switch off) / errors.
        // [2463-2464] cleanflag (§8): BeingCleaned left set by an already-cleaned exit (also off; cleared when on) / errors. [2465-2466] birdtvnull (§9): TVs on with no channel skipped / errors. [2467-2468] spacesimpartner ride ends (§10, always): partner already gone / still riding.
        // [2477-2478] gohomewalk (docs/560 §2): walk-style requests GoHome.Run left set, released / errors (hook in GoHomeHook).
        // [2479-2480] photoboothfunds (PhotoBoothFunds.cs, docs/561 §2): Sims left faded out inside a photo booth taken out / errors.
        // [2481-2482] shelllighting (ShellLighting.cs, docs/561 §5): shells set to the current lighting at startup / errors.
        // [2483-2485] bonfirespice (BonfireSpice.cs, docs/561 §6): herbs returned or destroyed / overlapping spice events fixed / errors.
        // [2486-2488] djcleanup (DjBoothCleanup.cs, docs/561 §7): other Sims' DJ sets kept / other patrons' requests kept / errors.
        // [2489-2490] vampirehuntglow (VampireHuntGlow.cs, docs/561 §7): heat-vision glows cleared on hunt candidates that left the lot / errors.
        // [2491-2492] hottubwoohoofx (HotTubWoohooFx.cs, docs/561 §7): woohoo effects stopped after a cut-off woohoo / errors.
        // [2493-2494] bribeguard (BouncerBribeGuard.cs, docs/561 §7): bouncer bribe charges guarded after the nightly rope cleanup / errors.
        // [8280-8288] celebwaitreact / autographfan (CelebrityFans.cs, docs/701): stale waits cleared / exempt / would / errors; asks queued by the fixed test / exempt / would / individual asks ended / errors.
        // [8289-8293] celebimpress (CelebrityImpress.cs, docs/701 §2.3): impress meter skipped in the before callback / after EA's points / exempt / would / errors.
        // [2495-2496] oppdeadlisteners (OppDeadListeners.cs, docs/562 §1): ended opportunities' Sim died / disposed / instantiated listeners removed / errors.
        // [2497-2498] daycarequit (DaycareQuit.cs, docs/562 §2): daycare child managers cleaned after a quit outside work hours / errors.
        // [2499-2504] privateeyecase (PrivateEyeCase.cs, docs/562 §5): mail no-case / door fallback / garbage dead-case exits / stale snoop alarms ignored / break-in locks restored / errors / stakeouts fixed.
        // [2505-2507] weddingcancel (WeddingCancel.cs, docs/563 §1): end alarms armed after the impatience cancel / guest insults set on the jilter relationship / errors.
        // [2508-2509] ghostspawnargs (GhostSpawnArgs.cs, docs/563 §2): angry ghost spawns forwarded / spawns forwarded with another lot.
        // [2510-2512] moveinpartner (MoveInPartner.cs, docs/563 §3): story move-ins swapped to the partner / skipped (no room either way) / errors; [2516] teen move skipped (docs/563 §5).
        // [11300-11301] petsavechess (PetSaveChess.cs, docs/2172): pet saves dropped after a chess match nulled the grave / errors. 11300-11349 reserved (fixes-11300).
        // [16230] petsavechess (PetSaveChess.cs): would-fix (off): PetSaveFromDeath.Init started with no grave (or no dead Sim in it), EA's Init runs (repro-1221 block 16000-16499).
        // [2513-2515] reaperflow (ReaperFlow.cs, docs/563 §4): reaper soda pushes given a failure path / Challenge Death to Chess hidden with no grave / errors.
        // [1828-1833] simresetalarms / simresetalarmprobe (SimResetAlarms.cs, docs/352, docs/357): Sim resets that asked the global manager (world lot) / a lot's manager / timers kept (mode 1) / alarms removed by the drop list (mode 2) / serviceleave re-arms skipped for a live timer (under serviceleave) / errors.
        // [2517-2521] serviceleave (ServiceLeave.cs, docs/564 §1): service timeouts re-armed after a worker reset (wait/leave, work limit) / repo man left with no mailbox / no delay found / errors.
        // [2522-2523] serviceleave (docs/564 §2): babysitter/butler periodic checks re-armed / repo-man no-op states left.
        // [2524-2526] visitgreetalarm (VisitGreetAlarm.cs, docs/565 §1): re-armed greeting wait alarms dropped / stale wait timeouts ignored / errors.
        // [2527-2529, 2533] fieldtripadult (FieldTripAdult.cs, docs/565 §2): trips ended with no possible chaperone (hang) / unfit chaperones skipped / deleted-chaperone or exited-trip calls / errors.
        // [2530-2532] autonomyfailblock (AutonomyFailBlock.cs, docs/565 §3): autonomous posture failures blocked / left alone / errors.
        // [2534-2535] visittoolate (VisitTooLate.cs, docs/565 §5): NPC guests sent home when outside and too late / errors.
        // [2536-2537] spoonreset (SpoonReset.cs, docs/565 §6): spoon pairs released after the partner was gone / errors.
        // [2538-2539] homeworkhelp (HomeworkHelp.cs, docs/565 §7): helpers stopped with no jig or no child / errors.
        // [2540] fieldtripadult (docs/565 §2d): carpool home with no selected Sim / no home handled.
        // [2541-2543] grouptalkstale (GroupTalkStale.cs, docs/566 §1): departed group-talk members dropped / Sims moved out of an old group on re-register / errors.
        // [2544-2545] convmerge (ConvMerge.cs, docs/566 §2): merged-away conversation discourage regions cleaned / errors.
        // [2546-2547] portraitpose (PortraitPose.cs, docs/566 §4): portrait subjects' poses cancelled after the painter failed / errors.
        // [2548-2549] picniccamera (PicnicCamera.cs, docs/566 §5): picnic Serve map-view callbacks removed / errors.
        // [2550-2552] upgradefailalarm (UpgradeFailAlarm.cs, docs/567 §1): pending failed-upgrade cancel alarms removed at booking / at restart / errors.
        // [10104-10106] statuearrowquit (StatueArrowQuit.cs, docs/2103): stale pushable-statue arrow handles reset at world quit / nothing to reset / errors.
        // [2553-2555] repairtimecache (RepairTimeCache.cs, docs/567 §2): stale repair times dropped / own time while another Sim repairs / errors.
        // [6380-6391] situwatch (SituWatch.cs, docs/964; 6392 key Sim household/selected/unknown (acting dropped), 6393-6419 spare): wagons exited / burglar alarm left / burglar pet back to
        // stealing / cop left (teen) / cop left (kegger) / watches armed / armed at world load / idle ticks / errors / time traveler teleported away;
        // [6390-6391] of the wagons exited: no wagoner left (EA empty-Wagon rule) / holding a destroyed mFrontDoor.
        // [2556-2558] burglaridle (BurglarIdle.cs, docs/568 §1): burglar leaves with no household / after a fire reaction that did not leave / errors.
        // [2195-2198] burglarapt (BurglarApt.cs, docs/866): burglar loot answers turned to no in hidden / public apartment rooms / would be with the switch off / spare / errors.
        // [2559-2561] gigwaitleave (GigWaitLeave.cs, docs/568 §2): Stylist / Singer gig wait pulses stopped after their own timeout leave / errors.
        // [2562-2563] sculptpose (SculptPose.cs, docs/568 §3): Sculpt Sim subject poses cancelled after the sculptor failed / errors.
        // [2564-2565] free (released).
        // [2704-2707] tagunseen (TagUnseen.cs, docs/60 §3): Tag laps checked / laps run without a route / errors or members not found / a player seen (EA's lap).
        // [2566-2567] trainboost (TrainBoost.cs, docs/569 §1): Train Sim boosts undone after an unwound session / errors.
        // [4040-4051] fakemetaseen (4040-4043), fakemetabackoff (4044-4047), placeholderunseen (4048-4051) (FakeMetaSeen.cs, PlaceholderUnseen.cs, docs/854): see the lists there.
        // [2568-2569] eatoutsidecount (EatOutsideCount.cs, docs/569 §2): Bistro eat-outside double decrements undone / errors.
        // [2570-2588] unseenoutfitdefer (UnseenOutfitDefer.cs, issue #451, docs/586): 2570 instant sets deferred, 2571 of those replacing a waiting one, 2572 applied: Sim seen, 2573 applied: selected / not a townie now, 2574 applied before a delayed set or model, 2575 applied: flush (switch off, not live, travel, save), 2576 dropped: Sim gone, 2577 dropped: EA's own set ran, 2578 dropped: model set, 2579 waiting now, 2580 most waiting, 2581 not deferred: first set after instantiate, 2582 not deferred: delayed swap open, 2583 not deferred: category or not a Sim outfit path, 2584 apply threw, 2585 not deferred: within the 40 m margin, 2586 applied: entered the margin, 2587 worst seen-to-apply ms (an upper bound), 2588 seen applies later than 250 ms.
        // [2702-2703] spotcheck (docs/560 §7): GoHome spot in view -> walk / lot-trip spot in view -> game's own trip.
        // [2700-2701] safespotpool (SafeSpot, docs/74 §13): placement answers in a pool or under the ground skipped / cached start spots skipped.
        // [2128-2131] initstacktrace (SeasonsHunt594.cs, docs/594 §1): Init walks skipped / OnAddedToQueue walks skipped / walks run (switch off) / errors. [2132-2134] weatherstonelistener (docs/594 §2): listeners removed at Dispose / left (switch off) / errors.
        // [2135-2137] weathermanagerthrow (SeasonsHunt594b.cs, docs/594 §3): null-dictionary lookups skipped / hit with the switch off (EA throws) / errors. [2138-2141] rainsheltercheap (§4): shelter tests skipped / run / passes / errors. [2142-2145] pondclearscan (§5): scans skipped (world pond in use) / skipped (remembered pond in use) / run / errors. [2146-2148] soakedstat (§6): rain re-adds not counted / counted (switch off) / errors.
        // [2149-2153] outerwearautoloop (SeasonsWeather596.cs, docs/596 §1): into / out / toddler autonomous tests answered no / would loop with the switch off / errors. [2154-2156] outerwearrestore (§2): outfit to return to stored / not stored (switch off) / errors.
        // [2157-2162] hovertraintest (HoverTrain598.cs, docs/598 §5): NPCUseHoverTrain tests answered from the station memo / tests that ran EA's query (switch off: every gated test) / memo forgets / check mismatches (must be 0) / Run throws avoided / errors.
        // [2747-2752] newcartest (NewCar598.cs, docs/598 §6): TestHasNewCar / TestHasExpensiveNewCar answered from the new-car memo / tests that ran EA's (switch off: every call) / memo forgets / check mismatches (must be 0) / errors / ImportContent forgets.
        // [2163-2166] spoonslavechecks (SpoonSlaveChecks.cs via SpoonReset.cs SrHook, docs/543 §1): slave ticks given EA's per-sleeper checks / light-sleeper wakes / slave ticks skipped (switch off) / errors.
        // [2167-2169] petwakebed (PetWakeBed.cs, docs/543 §4): bed parts cleared / left holding the pet (switch off) / errors. [2170-2173] slavewakereason (§5): slave waits handled / waits of more than one pass (EA loses the reason) / slave waits seen (switch off) / errors or ceiling.
        // [2679-2680] handsetreset (ObjectUseLogic.cs, docs/575 §2): handsets put back / errors.
        // [2681-2682] flowersinuse (ObjectUseLogic.cs, docs/575 §3): bouquets freed / errors.
        // [2683-2684] uselistprune (ObjectUseLogic.cs, docs/575 §4): use/reference entries dropped / errors.
        // [2685-2686] chestuselist (ObjectUseLogic.cs, docs/575 §5): Sims taken off / errors.
        // [2689-2690] resetinusefree (InUseLogic.cs, docs/576 §2): items freed / errors.
        // [2691-2692] putdowninuse (InUseLogic.cs, docs/576 §3): put-downs repaired / errors.
        // [2693-2695] autonomyinuseblock (AutonomyInUseBlock.cs, docs/577 §1): taken objects blocked / seen with switch off / errors.
        // [2696-2698] npcbusypartner (NpcBusyPartner.cs, docs/577 §4): NPC waits ended / seen with switch off / errors.
        // [2800-2802] sandwichalarm (SandwichAlarm.cs, docs/580 §16): stale handles removed / seen with switch off / errors.
        // [2803] sandwichalarm (SandwichAlarm.cs, docs/580 §16): saved duplicate ResetSandwichBoards alarms removed at world load.
        // [2804-2807] dreamcleanup (DreamCleanup.cs, docs/580 §18): pet nodes unfiled / woken nodes filed / seen with switch off / errors.
        // [2808-2810] vehiclefxhelper (Batch582Logic.cs, docs/582 §1): destroyed before re-create / seen with switch off / errors.
        // [2811-2813] prankditchempty (Batch582Logic.cs, docs/582 §2): empty-list ends handled / thrown with switch off / errors.
        // [2814-2817] serviceassignexit (Batch582Logic.cs, docs/582 §3): entries removed at exit / seen with switch off / saved stale removed at load / errors.
        // [2818-2820] serviceshowalarm (Batch582Logic.cs, docs/582 §4): re-arms skipped / seen with switch off / errors.
        // [2821-2823] maildogchaser (Batch582Logic.cs, docs/582 §6): chasers cleared / seen with switch off / errors.
        // [2824-2826] lifeguardsurvey (Batch582Logic.cs, docs/582 §7): alarms removed / seen with switch off / errors.
        // [2827-2829] moonriselistener (Batch582Logic.cs, docs/582 §8): listeners removed before re-add / seen with switch off / errors.
        // [2830-2833] holidaylights (Batch582Logic.cs, docs/582 §9): pulses raised from 0 / held alarms removed / saved orphans removed at load / errors.
        // [2834-2838] doorlockowner (Batch582bLogic.cs, docs/582 B4 §1): locks fixed at removal or move-in / seen with switch off / saved stale fixed at load / owner-list callbacks re-registered at load / errors.
        // [2839-2841] elevatorkitten (Batch582bLogic.cs, docs/582 B4 §2): refused at planning / seen with switch off / errors.
        // [2842-2844] elevatorresetriders (Batch582bLogic.cs, docs/582 B4 §3): waiting riders released / seen with switch off / errors.
        // [2845-2848] elevatorsavedlog (Batch582bLogic.cs, docs/582 B4 §4): elevators with saved entries / entries not sleeping / rider missing or no live task / errors.
        // [2849-2851] starlightreset (Batch582bLogic.cs, docs/582 B4 §5): selected-Sim resets skipped / seen with switch off / errors.
        // [2852-2854] moondiallistener (Batch582bLogic.cs, docs/582 B4 §6): listeners removed at Dispose / seen with switch off / errors.
        // [2855-2857] snublistener (Batch582bLogic.cs, docs/582 B4 §7): listeners removed at Sim.Destroy / seen with switch off / errors.
        // [2858-2860] elevatorridertimeout (Batch582bLogic.cs, docs/582 B4 §3b): rides run by the replacement / own-30-minute failsafe resets / errors (EA ran).
        // [2861-2863] rolenullguard (Batch582cLogic.cs, docs/582 B5 §1): answered no role / seen with switch off / errors.
        // [2864-2866] homeworkskillbonus (Batch582cLogic.cs, docs/582 B5 §2): rates raised / seen with switch off / errors.
        // [2867-2869] horseranchchallenge (Batch582cLogic.cs, docs/582 B5 §3): answers hidden / seen with switch off / errors.
        // [2870-2872] digsiteemptypick (Batch582cLogic.cs, docs/582 B5 §4): empty digs kept the treasure / seen with switch off / errors.
        // [2873-2875] oppchainworld (Batch582cLogic.cs, docs/582 B5 §5): world-change branch taken / seen with switch off / errors.
        // [2876-2878] teleportcommunitylot (Batch582cLogic.cs, docs/582 B5 §6): options hidden / seen with switch off / errors.
        // [2879-2881] photosubjectstars (Batch582cLogic.cs, docs/582 B5 §7): values corrected / seen with switch off / errors.
        // [2882-2885] residentspawnslot (ResidentSpawnSlot.cs, docs/582 B5 §8): slots accepted / would accept with switch off / failures kept / errors.
        // [2886-2888] talkoccupationchance (Batch582dLogic.cs, docs/582 B5 §9): menus built / Unemployment through the fixed chance / errors.
        // [2889-2891] shelldoorsummon (Batch582dLogic.cs, docs/582 B5 §10): summons run / teleport refused, exit not queued / errors.
        // [2892-2894] disposebase (Batch582eLogic.cs, docs/582 B6 §1): base disposes run / seen with switch off / errors.
        // [2895-2897] boardingschoolmoney (Batch582eLogic.cs, docs/582 B6 §2): schools corrected / would change with switch off / errors.
        // [2898-2901] freshclothingresume (Batch582eLogic.cs, docs/582 B6 §3): resumed / skipped worn off / seen with switch off / errors.
        // [2902-2904] twinbellyshape (Batch582eLogic.cs, docs/582 B6 §4): shapes corrected / seen with switch off / errors.
        // [2905-2907] boatstaleswimmer (Batch582fLogic.cs, docs/582 B7 §1): stale keys removed / would throw with switch off / errors.
        // [2908-2910] oppcategoryprotect (Batch582fLogic.cs, docs/582 B7 §2): early returns kept unprotected / seen with switch off / errors.
        // [2911-2913] nocommercialcar (Batch582fLogic.cs, docs/582 B7 §3): cars idled / seen with switch off / errors.
        // [2914-2916] scavengernolot (Batch582fLogic.cs, docs/582 B7 §4): accepts handled / seen with switch off / errors.
        // [2917-2919] partylotlistener (Batch582fLogic.cs, docs/582 B7 §5): stale listeners removed / would throw with switch off / errors.
        // [2920-2922] weddinglistener (Batch582gLogic.cs, docs/582 B8 §5): listeners removed / left with switch off / errors.
        // [2923-2925] innerbeautyonce (Batch582hLogic.cs, docs/582 B8b §2): duplicate calls skipped / duplicates seen with switch off / errors.
        // [2929-2931] sprelcount (Batch588Logic.cs, docs/588 B10 §1): Collects with own counts / incremental Collects (switch off) / errors.
        // [2932-2934] spcollectnull (Batch588Logic.cs, docs/588 B10 §2): null households skipped / seen with switch off / errors.
        // [2935-2937] spclonedict (Batch588Logic.cs, docs/588 B10 §3): clones given their own dictionary / clones sharing (switch off) / errors.
        // [2938-2940] splotlookup (Batch588Logic.cs, docs/588 B10 §4): specs counted on their lot / dropped by EA (switch off) / errors.
        // [2941-2943] spbucketindex (Batch588Logic.cs, docs/588 B10 §5): targeted actions with the bucket / targeted draws (switch off) / errors.
        // [2944-2946] spcreatemovein (Batch588Logic.cs, docs/588 B10 §6): predictions made once / double predictions (switch off) / errors.
        // [2947-2949] splotdensity (Batch588Logic.cs, docs/588 B10 §7): left out by the lot test / off-lot households EA counted (switch off) / errors.
        // [2950-2952] sproommatejob (Batch588Logic.cs, docs/588 B10 §8): roommates given the job / left jobless (switch off) / errors.
        // [2953-2955] spoccultpick (Batch588Logic.cs, docs/588 B10 §9): random occult picks / first-in-list picks (switch off) / errors.
        // [2956-2958] spjobatwork (Batch588Logic.cs, docs/588 B10 §10): new jobs kept / new jobs EA dropped (switch off) / errors.
        // [2959-2961] sprecheck (Batch588Logic.cs, docs/588 B10 §11): actions not run on a played household / rounds with switch off / errors.
        // [2962-2964] sppensionprompt (Batch588Logic.cs, docs/588 B10 §12): pension prompts asked first / asked after the leave (switch off) / errors.
        // [2965-2967] hhcleanupdup (Batch588Logic.cs, docs/588 B10 §13): cleanups run fixed / shared-member loads (switch off) / errors.
        // [2968-2970] virtualhomeshare (Batch588Logic.cs, docs/588 B10 §14): homes from the tuned share / draws over every lot (switch off) / errors.
        // [2971-2973] celebalarmnull (Batch588Logic.cs, docs/588 B10 §15): alarms removed with no Sim / would have thrown (switch off) / errors.
        // [2974-2976] disposevirtualslot (Batch588bLogic.cs, docs/588 B10 §16): virtual move-outs at Dispose / left in their slot (switch off) / stale entries swept at load.
        // [2977-2979] agingalarmcancel (Batch588bLogic.cs, docs/588 B10 §17): graduation alarms cancelled / left armed (switch off) / errors.
        // [2980-2982] virtualmoveindup (Batch588bLogic.cs, docs/588 B10 §18): repeat move-ins not added twice / added twice (switch off) / errors.
        // [2983-2985] petpoolghost (Batch588bLogic.cs, docs/588 B10 §19): ghost ids dropped / ghost ids seen (switch off) / errors.
        // [2986-2988] eatpostonce (Batch589Logic.cs, docs/589 B11 §1): Cleanup posts skipped / doubled posts (switch off) / cut-off eats posted by Cleanup.
        // [2989-2991] motivemultonce (Batch589Logic.cs, docs/589 B11 §2): updates with the multiplier once / stacked updates (switch off) / errors.
        // [2992-2994] fightbroadcastend (Batch589Logic.cs, docs/589 B11 §3): broadcasters ended at Cleanup / left running (switch off) / errors.
        // [2995-2997] reactioncopy (Batch589Logic.cs, docs/589 B11 §4): Sims given the caller's reaction / Sims given an earlier Sim's trait reaction (switch off) / errors.
        // [2998-3000] carpoolschoolskip (Batch589Logic.cs, docs/589 B11 §5): skipping riders sent on their own / Runs that threw (switch off) / errors.
        // [3001-3003] tvsyncalarm (Batch589bLogic.cs, docs/589 B11 §6): handles reset / stale handles kept (switch off) / errors.
        // [3004-3006] photofunds (Batch589bLogic.cs, docs/589 B11 §7): photo payments taken / funds doubled (switch off) / errors.
        // [3007-3009] ltrhistorybits (Batch589bLogic.cs, docs/589 B11 §8): forced changes with history kept / history wiped (switch off) / errors.
        // [3010-3012] goodbyepure (Batch589bLogic.cs, docs/589 B11 §9): menu builds kept pure / side effects run (switch off) / errors.
        // [3013-3015] bathcleanup (Batch589bLogic.cs, docs/589 B11 §10): bathers' alarm and footprint kept / cleared by another Sim's Cleanup (switch off) / errors.
        // [3016-3018] tvwatchskill (Batch589bLogic.cs, docs/589 B11 §11): stray stops skipped / stray stops (switch off) / errors.
        // [3019-3021] computergametype (Batch589bLogic.cs, docs/589 B11 §12): shared picks reset / picks left in the Singleton (switch off) / errors.
        // [3022-3024] moodtankreset (Batch589bLogic.cs, docs/589 B11 §13): tank memories cleared / kept with a recovered mood (switch off) / errors.
        // [3025-3027] reactiongrumpy (Batch589bLogic.cs, docs/589 B11 §14): reactions set / left at Angry (switch off) / errors.
        // [3028-3030] trainsimgone (Batch589bLogic.cs, docs/589 B11 §15): trainee-less runs ended / runs that threw (switch off) / errors.
        // [3031-3033] stereoupgrade (Batch589bLogic.cs, docs/589 B11 §16): rebuilds skipped on a silent stereo / dismissals of other dancers skipped / off-switch hits.
        // [3034-3036] buffremovedelayed (Batch589cLogic.cs, docs/589 B11 §17): live buffs removed after a pending timer / left on the Sim (switch off) / errors.
        // [3037-3039] tvdisclistener (Batch589cLogic.cs, docs/589 B11 §18): old listeners removed / old listeners kept (switch off) / errors.
        // [3040-3042] fridgetestnull (Batch589cLogic.cs, docs/589 B11 §19): tests answered without the throw / tests that threw (switch off) / errors.
        // [3043-3045] cancelposturedef (Batch589cLogic.cs, docs/589 B11 §20): duplicate stand-ups not queued / queued again (switch off) / errors.
        // [3046-3048] facialidleweight (Batch589cLogic.cs, docs/589 B11 §21): lists built with float shares / lists with a truncated share (switch off) / errors.
        // [3049-3051] bathsituationfx (Batch589dLogic.cs, docs/589 B11 §22): second exits skipped / old effects disposed / seen with the switch off.
        // [3052-3054] socialnoeffect (Batch589dLogic.cs, docs/589 B11 §23): null rules seen / null rules with ilp_socialnoeffect expected on / errors.
        // [3055-3057] guitargnomeboost (Batch589dLogic.cs, docs/589 B11 §24): extra boosts removed / boosts left on (switch off) / errors.
        // [3058-3060] distressgate (Batch589dLogic.cs, docs/589 B11 §25): tests answered by a buff / missed (switch off) / errors.
        // [3061-3063] moodidleflavor (Batch589dLogic.cs, docs/589 B11 §26): rows appended / rows dropped (switch off) / errors.
        // [3064-3066] protestexit (Batch590Logic.cs, B12 §1, docs/590 B2): exits / root-only cancels (switch off) / errors.
        // [3067-3069] jogterrain (Batch590Logic.cs, B12 §2, docs/590 B3): walk-backs queued / fatigue checks with the switch off / errors.
        // [3070-3072] lifeguardquit (Batch590Logic.cs, B12 §3, docs/590 B4): loops ended / quit loops run on (switch off) / errors.
        // [3073-3075] frolicexit (Batch590Logic.cs, B12 §4, docs/590 B5): frolics ended / missed with the switch off / errors.
        // [3076-3078] shoodef (Batch590Logic.cs, B12 §5, docs/590 B6): shoos with an own definition / shared writes (switch off) / errors.
        // [3079-3081] igloolookats (Batch590Logic.cs, B12 §6, docs/590 B8): look-ats restored / left off (switch off) / errors.
        // [3082-3084] gohereboatlist (Batch590Logic.cs, B12 §7, docs/590 B10): Sims dropped / left in a list (switch off) / errors.
        // [3085-3087] bouncerrole (Batch590Logic.cs, B12 §8, docs/590 B12): notice tests answered our way / tests with the switch off / null-role runs ended.
        // [3088-3090] tricksocials (Batch590Logic.cs, B12 §9, docs/590 B13): restored / left off (switch off) / errors.
        // [3091-3093] fearfaintundo (Batch590Logic.cs, B12 §10, docs/590 B13): undone / left (switch off) / errors.
        // [3094-3096] lotprune (Batch590Logic.cs, B12 §11, docs/590 B14): lots pruned / lots kept (switch off) / errors.
        // [3097-3099] werewolffind (Batch590Logic.cs, B12 §12, docs/590 B15): null finds and insect sums fixed / seen with the switch off / errors.
        // [3100-3102] copyhomeworkfx (Batch590Logic.cs, B12 §13, docs/590 A2): cleared / left (switch off) / errors.
        // [3103-3105] spelltargetend (Batch590Logic.cs, B12 §14, docs/590 A3): targets released / left waiting (switch off) / errors.
        // [3106-3108] foodtraygrill (Batch590Logic.cs, B12 §15, docs/590 A6): fixed returns / seen with the switch off / errors.
        // [3109-3111] compositionnull (Batch590Logic.cs, B12 §16, docs/590 A7, 591 C8): imports cleaned / nulls kept (switch off) / errors.
        // [3112-3114] petdreamtimer (Batch590Logic.cs, B12 §17, docs/590 A10): timers reset / left due (switch off) / errors.
        // [3115-3117] awkwardscience (Batch591Logic.cs, B12 §18, docs/591 C1): gains corrected / bonus on another skill (switch off) / errors.
        // [3118-3120] chessdefeated (Batch591Logic.cs, B12 §19, docs/591 C2): wins recorded our way / EA's record (switch off) / errors.
        // [3121-3123] privacyothers (Batch591Logic.cs, B12 §20, docs/591 C4): Sims dropped / kept (switch off) / errors.
        // [3124-3126] gigmaster (Batch591Logic.cs, B12 §21, docs/591 C5): answers our way / off by one (switch off) / errors.
        // [3127-3129] intmultiple (Batch591Logic.cs, B12 §22, docs/591 C6, 592 S4): draws our way / EA's draws (switch off) / errors.
        // [3130-3132] doorprivacynull (Batch591Logic.cs, B12 §23, docs/591 C7): updates with a null target skipped / updates that threw (switch off) / errors.
        // [3133-3135] leafburnfail (Batch591Logic.cs, B12 §24, docs/591 R1): piles freed / left blocked (switch off) / errors.
        // [3136-3138] catchpreyodds (Batch591Logic.cs, B12 §25, docs/591 R2): rolls taken / sure catches (switch off) / errors.
        // [3139-3141] picnicants (Batch591Logic.cs, B12 §26, docs/591 R3): cleanups done / left (switch off) / errors.
        // [3142-3144] loyaldoglay (Batch591Logic.cs, B12 §27, docs/591 R5): lay-downs queued / refused targets (switch off) / errors.
        // [3145-3147] visitlisteners (Batch591Logic.cs, B12 §28, docs/591 R6): entries dropped / kept (switch off) / errors.
        // [3148-3150] sciencefxstop (Batch591Logic.cs, B12 §29, docs/591 R7): old sets stopped / leaked (switch off) / errors.
        // [3151-3153] daycareliking (Batch591Logic.cs, B12 §30, docs/591 R9): payouts corrected / payouts at liking 0 (switch off) / errors.
        // [3154-3156] kegbreakage (Batch591Logic.cs, B12 §31, docs/591 R10): chances computed our way / kegger rate on a non-kegger party (switch off) / errors.
        // [3157-3159] romancecooldown (Batch591Logic.cs, B12 §32, docs/591 R11): blocked our way / let through (switch off) / errors.
        // [3160-3162] lightcustom (Batch591Logic.cs, B12 §33, docs/591 R12): lights set our way / EA's copies (switch off) / errors.
        // [3163-3165] eatpreycancel (Batch591Logic.cs, B12 §34, docs/591 R13): prey kept or re-enabled / seen with the switch off / errors.
        // [3166-3168] meltalarm (Batch591Logic.cs, B12 §35, docs/591 R16): starts our way / starts that threw or doubled (switch off) / errors.
        // [3169-3171] newspaperdef (Batch591Logic.cs, B12 §36, docs/591 R21): reads with an own definition / shared writes (switch off) / errors.
        // [3172-3174] leaveconvnull (Batch592Logic.cs, B12 §37, docs/592 S2): empty leaves skipped / counted (switch off) / errors.
        // [3175-3177] vacationalarms (Batch592Logic.cs, B12 §38, docs/592 S3): arrivals fixed / arrivals with the double shift (switch off) / errors.
        // [3178-3180] cleanupvfx (Batch592Logic.cs, B12 §39, docs/592 S5): effect lists disposed / left to the finalizer (switch off) / errors.
        // [3181-3183] lookatcopy (Batch592Logic.cs, B12 §40, docs/592 S6): copies filtered / live lists cut (switch off) / errors.
        // [3184-3186] lottotooltip (Batch592Logic.cs, B12 §41, docs/592 S8): tooltips fixed / shifted tooltips (switch off) / errors.
        // [3187-3189] traiticondislike (Batch592Logic.cs, B12 §42, docs/592 S9): dislike icons shown / hidden (switch off) / errors.
        // [3190-3192] roleunprotect (Batch592Logic.cs, B12 §43, docs/592 S11): protections removed / left (switch off) / errors.
        // [3193-3195] putdownplaced (Batch592Logic.cs, B12 §44, docs/592 S13): placements fired as placed / fired as removed (switch off) / errors.
        // [3196-3198] nullsituation (Batch593Logic.cs, B13 §1, docs/593 V2): null assignments dropped or errors contained / seen with the switch off / errors.
        // [3199-3201] lightningweights (Batch593Logic.cs, B13 §2, docs/593 L1): weights restored / left zeroed (switch off) / errors.
        // [3202-3204] plantdormantflip (Batch593Logic.cs, B13 §3, docs/593 G1): flips undone / flips seen (switch off) / errors.
        // [3205-3207] plantdormanttime (Batch593Logic.cs, B13 §4, docs/593 G2): times refreshed / spans left to drain (switch off) / errors.
        // [4003-4005] skateloop (SkateLoop.cs, 2026-11-26): skating path spins ended / spins seen (switch off) / errors.
        // [4006-4008] rinkexit (RinkExit.cs, 2026-11-27): leaving skater removed where EA removed the exit queue head / ghost heads dropped / errors.
        // [4009-4011] surfline (SurfLine.cs, 2026-11-27): leaving surfer's own id removed from the surf line / ids of Sims not surfing dropped / errors.
        // [4012-4014] skateoccult (SkateOccult.cs, 2026-11-27): autonomous occult skates ended at EA's skate time-out / seen past it with the switch off / errors.
        // [4000-4002] plantroofshelter (Batch593Logic.cs, 2026-11-25): roofed outside evaluations sheltered / seen (switch off) / errors.
        // [3208-3210] harvestextras (Batch593Logic.cs, B13 §5, docs/593 H2, H5): extras kept and journals to the harvester / extras lost (switch off) / errors.
        // [3211-3213] shroomslots (Batch593Logic.cs, B13 §6, docs/593 H3): mushroom loops our way / EA's loops (switch off) / errors.
        // [3214-3216] harvestregion (Batch593Logic.cs, B13 §7, docs/593 H4): regions our way / Average answered as Good (switch off) / errors.
        // [3217-3219] wellstealcooldown (Batch593Logic.cs, B13 §8, docs/593 B2b): tests refused in the cooldown / passed in it (switch off) / errors.
        // [3220-3222] oppfailcharge (Batch593Logic.cs, B13 §9, docs/593 O1): second charges skipped / charged twice (switch off) / errors.
        // [3223-3225] tempforecast (Batch593Logic.cs, B13 §10, docs/593 T1): forecasts our way / mirrored (switch off) / errors.
        // [3226-3228] mountfishcost (Batch593Logic.cs, B13 §11, docs/593 F1): costs set to the run's fish / another fish's cost charged (switch off) / errors.
        // [3229-3231] firefightercount (Batch593Logic.cs, B13 §13, docs/593 V8): extra firefighters not sent / sent (switch off) / errors.
        // [3232-3234] repairmanskill (Batch593Logic.cs, B13 §14, docs/593 V9): levels set to the roll / stacked (switch off) / errors.
        // [3235-3237] roundupreturn (Batch593Logic.cs, B13 §15, docs/593 V3): inits ended / run on (switch off) / errors.
        // [3238-3240] petharvestvfx (Batch593Logic.cs, B13 §17, docs/593 H1): effects kept and stopped / leaked (switch off) / errors.
        // [3241-3243] suatgradebonus (EpBatch1aLogic.cs, docs/587 EP1 §2): scores corrected / differ with switch off / errors.
        // [3244-3246] cattoypickerrel (EpBatch1bLogic.cs, docs/587 EP1 §17): strangers added / left out with switch off / errors.
        // [3247-3249] dogswimslots (EpBatch4Logic.cs, docs/587 EP4 §9.1): loops skipped, no free slot / would throw with switch off / errors.
        // [3250-3252] fragmentreconstruct (EpBatch4Logic.cs, docs/587 EP4 §9.2): Target picked first / extra fragment used with switch off / errors.
        // [3253-3255] labobjectpush (EpBatch4Logic.cs, docs/587 EP4 §9.3): lot objects pushed / idle students with switch off / errors.
        // [3256-3258] businessplannerrun (EpBatch4Logic.cs, docs/587 EP4 §9.4): runs fixed / shared roll or pocketing with switch off / errors.
        // [3259-3261] futuredescendantsize0 (EpBatch4Logic.cs, docs/587 EP4 §9.5): unpacks, renames or stuck loops skipped / seen with switch off / errors.
        // [3262-3264] junglegymexitqueue (EpBatch4bLogic.cs, docs/587 EP4 §10.1): stale entries dropped / stale heads with switch off / errors.
        // [3265-3267] wildhorselot (EpBatch4bLogic.cs, docs/587 EP4 §10.2): picks with corrected weights / big parks under-weighted with switch off / errors.
        // [3268-3270] harvesterunripe (EpBatch4bLogic.cs, docs/587 EP4 §10.3): unripe suctions skipped / harvested unripe with switch off / errors.
        // [3271-3273] hottubseatposture (EpBatch4bLogic.cs, docs/587 EP4 §10.4): duplicate inits skipped / duplicate alarms with switch off / errors.
        // [3274-3276] teenpartybreakup (EpBatch4bLogic.cs, docs/587 EP4 §10.5): runs past a missing party / not counted with switch off / errors.
        // [3277-3279] dogswimaroundlist (EpBatch4bLogic.cs, docs/587 EP4 §10.6): dogs put back / left off with switch off / errors.
        // [3280-3282] tutorballoonalarm (EpBatch4bLogic.cs, docs/587 EP4 §10.7): alarms moved to tutoring start / started at creation with switch off / errors.
        // [3283-3285] chemistryvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3286-3288] dartboardvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3289-3291] wardrobewandvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3292-3294] petdroolvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3295-3297] timeportalvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3298-3300] haystackvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3301-3303] hayscattertime (EpBatch5bLogic.cs, docs/587 EP5 §11.2.1): scatter times reset / kept with switch off / errors.
        // [3304-3306] hauntedgnomeinv (EpBatch5bLogic.cs, docs/587 EP5 §11.2.2): inventory gnomes cleaned / kept with switch off / errors.
        // [3307-3309] houdinignomeleak (EpBatch5bLogic.cs, docs/587 EP5 §11.2.3): orphan gnomes destroyed / fallback skipped, no home lot / errors.
        // [3310-3312] showstagefxend (EpBatch5bLogic.cs, docs/587 EP5 §11.2.4): one-shots ended, stale turn-ons skipped, failures fired, effects disposed / show ends dropped with switch off / errors.
        // [3313-3315] soakedpetselfreact (EpBatch5bLogic.cs, docs/587 EP5 §11.2.5): self reactions skipped / shakes with switch off / errors.
        // [3316-3318] tagbagsurfaceleak (EpBatch5bLogic.cs, docs/587 EP5 §11.2.6): surfaces destroyed / leaked with switch off / errors.
        // [3319-3321] equestriantrophyname (EpBatch5bLogic.cs, docs/587 EP5 §11.2.7): horse names restored / rider name kept with switch off / errors.
        // [3322-3324] rubbleuselist (EpBatch5bLogic.cs, docs/587 EP5 §11.2.8): Sims taken off / left on with switch off / errors.
        // [3325-3327] backpacklotleak (EpBatch5bLogic.cs, docs/587 EP5 §11.2.9): lot handlers dropped / left subscribed with switch off / errors.
        // [3328-3330] streetartmasterboost (EpBatch5bLogic.cs, docs/587 EP5 §11.2.10): Master rows boosted / boost missed with switch off / errors.
        // [3331-3333] bubblingspringsreset (EpBatch5bLogic.cs, docs/587 EP5 §11.2.11): broadcasters recreated / left missing with switch off / errors.
        // [3334-3336] floorswitchuselist (EpBatch6Logic.cs, docs/587 EP6 §12.1): Sims taken off / left on with switch off / errors.
        // [3337-3339] donationbuffchance (EpBatch6Logic.cs, docs/587 EP6 §12.2): rolls that changed outcome / rolls with switch off / errors.
        // [3340-3342] vampirefruitsnack (EpBatch6Logic.cs, docs/587 EP6 §12.3): Snacks at the threshold / Sated with switch off / errors.
        // [3343-3345] fallenrockcollected (EpBatch6Logic.cs, docs/587 EP6 §12.4): collected rocks kept / destroyed with switch off / errors.
        // [3346-3348] spellbooksummonload (StoreBatch1Logic.cs, docs/587 store §13.1): Summon spell progress restored on import.
        // [3349-3351] chocfountaingeyser (StoreBatch1Logic.cs, docs/587 store §13.2): old geyser alarms removed on refill.
        // [3352-3354] hypnotrickrelease (StoreBatch1Logic.cs, docs/587 store §13.3): volunteers released when the trick ends.
        // [3355-3357] voodoofairyfadein (StoreBatch1Logic.cs, docs/587 store §13.4): hidden fairies faded in on cleanup.
        // [3358-3360] saunatubclear (StoreBatch1Logic.cs, docs/587 store §13.5): sauna holds cleared when bathing ends.
        // [3361-3363] slotmachinedefs (StoreBatch1Logic.cs, docs/587 store §13.6): shared stakes entries kept.
        // [3364-3366] treewishingwell (StoreBatch1Logic.cs, docs/587 store §13.7): store wishing wells counted.
        // [3367-3369] playpentalkcast (StoreBatch1Logic.cs, docs/587 store §13.8): old talk broadcasters disposed.
        // [3370-3372] ovenmenunull (StoreBatch1Logic.cs, docs/587 store §13.9): null menu lists skipped.
        // [3373-3375] fvstandskillcurve (StoreBatch1Logic.cs, docs/587 store §13.10): stand skill curve rebuilt.
        // [3376-3378] pokerdeadplayer (StoreBatch1Logic.cs, docs/587 store §13.11): gone players unseated.
        // [3379-3381] roulettehackreset (StoreBatch1Logic.cs, docs/587 store §13.12): hacks cleared on reset.
        // [3382-3384] coopeggquality (StoreBatch1Logic.cs, docs/587 store §13.13): egg quality index shifted to the Quality enum.
        // [3953-3955] fireactivejob (FireActiveJob.cs, docs/570 §1): stale ActiveFireFighter.sActiveJob cleared at world quit / dropped at load / errors.
        // [3956-3959] firetrapcount (FireTrapCount.cs, docs/570 §5): trapped-Sim tasks dropped for Sims gone from the lot / hidden apartment trap spots removed / jobs completed by a drop / errors.
        // [2178-2180] fireleftover (FireLeftover.cs, docs/862): emergency rescue tasks dropped with nobody trapped left / window-fire tasks completed with no window fire left / errors.
        // [2181-2183] aptgasleak (AptJobTargets.cs, docs/863): earthquake gas leaks in hidden apartment units dropped / seen with the switch off / errors.
        // [2184-2186] aptpossess (AptJobTargets.cs, docs/863): ghost-hunter spirit hops into hidden apartment units re-picked / seen with the switch off / errors.
        // [2187-2190] firedoorkeep (FireDoorKeep.cs, docs/864): door locks given back after a large-fire cleanup / job door locks undone after another job type / doors seen with the switch off / errors.
        // [6340-6355] inusesweep (InUseSweep.cs, docs/961; 6356-6379 spare): passes / stopped / holds checked / marked orphaned / use-list holds released /
        // part holds released / would (off) / exempt (household without inusesweephh, toddlers) / errors / lines / marks high-water / mark overflows /
        // objects in the last pass / longest slice us / check errors / released holds of household Sims.
        // [6356-6374] siteatchair / napseat / tileguard / resetcleanuplog (InUseDirect.cs, docs/961 �7; 6375-6379 spare): chairs released / would / exempt /
        // errors; seats cleared / would / exempt / errors; tiles destroyed / would / exempt / kept (held) / captured / errors; resets with an empty queue
        // and stranded interactions / stranded interactions / lines / errors; InUseDirectCheck errors.
        // [2191-2194] horseshoesolo (HorseshoeSolo.cs, docs/865): solo horseshoe turns ended / gone or idle players removed from court queues / seen with the switch off / errors.
        // [2354-2357] firenre (FireNre.cs, docs/867): RestartTimer skipped for a firefighter with no current job / thank-you rolls set to 0 for a pick with no fire career / either seen with the switch off / errors.
        // [2358-2361] firecount (FireCount.cs, docs/868): rescues not counted (passer-by, re-trapped, second rubble pile) / deaths handled / cases seen with the switch off / errors.
        // [3960-3962] birthdayagers (GenerationsLogic.cs, docs/571 §1): later agers recorded / listeners removed at cleanup / errors.
        // [3963-3966] sneakoutlistener (GenerationsLogic.cs, docs/571 §2): stale sneak-outs skipped / duplicate return-home listeners removed / left-over sneak listeners removed / errors.
        // [3618-3619] promcarpool (GenerationsLogic.cs, docs/571 §3): prom carpools removed / errors.
        // [3967-3968] curfewalarm (GenerationsLogic.cs, docs/571 §4): handles reset at quit / errors.
        // [3969-3971] trickortreatalarm (SeasonsLogic.cs, docs/571 §5): handles reset at quit / off-holiday runs skipped / errors.
        // [2591-2592] snowfightjoinwait (SeasonsLogic.cs, docs/571 §6): arenas reset at game end / errors.
        // [2593-2594] hauntedumbrella (SeasonsLogic.cs, docs/571 §7): answers changed / errors.
        // [2595-2596] permazombiemoon (SupernaturalLogic.cs, docs/571 §8): listeners re-registered at load / errors.
        // [2597-2599] steadygigmiss (ShowtimeLogic.cs, docs/571 §9): other Sims' misses ignored / listeners registered at load / errors.
        // [2600-2601] npcshowstuck (ShowtimeLogic.cs, docs/571 §10): stale flags cleared / errors.
        // [2602-2603] gigpullaudience (ShowtimeLogic.cs, docs/571 §11): stale pulls skipped / errors.
        // [2604-2606] lunacysocials (SupernaturalLogic.cs, docs/572 §1): per-Sim alarms scheduled / re-armed at load / errors.
        // [2607-2608] fairyauratimer (SupernaturalLogic.cs, docs/572 §2): timers restored / errors.
        // [2609-2611] npcseasonalparty (SeasonsLogic.cs, docs/572 §3): listeners registered at load / NPC parties skipped / errors.
        // [2612-2613] professorterm (UniversityLogic.cs, docs/572 §4): professors kept / errors.
        // [2614-2615] protestlastday (UniversityLogic.cs, docs/572 §5): resets at quit / errors.
        // [2616-2617] seasickpaused (IslandParadiseLogic.cs, docs/572 §6): buffs unpaused or alarms dropped / errors.
        // [2618-2619] resortweddingalarm (IslandParadiseLogic.cs, docs/572 §7): handles released / errors.
        // [2622-2623] plumbotfacelistener (FutureLogic.cs, docs/572 §9): other Sims' events ignored / errors.
        // [2624-2625] efficientchip (FutureLogic.cs, docs/572 §10): modifiers corrected / errors.
        // [2626-2627] sentiencename (FutureLogic.cs, docs/572 §11): names repaired / errors.
        // [2628-2629] jetpackflyingbuff (FutureLogic.cs, docs/572 §12): buffs unpaused / errors.
        // [2630-2631] horsetraitscore (PetsLogic.cs, docs/572 §13): scores computed on the horse / errors.
        // [2632-2633] wildhorsegender (PetsLogic.cs, docs/572 §14): genders swapped / errors.
        // [2634-2635] littercap (PetsLogic.cs, docs/572 §15): caps lowered / errors.
        // [2636-2637] phoneloadreset (PhoneLogic.cs, docs/573 §1): phones cleared / errors.
        // [2638-2639] phonecallschedule (PhoneLogic.cs, docs/573 §2): windows corrected / errors.
        // [2640-2641] phonecallrearm (PhoneLogic.cs, docs/573 §3): alarms re-armed / errors.
        // [2642-2643] woohootywait (PhoneLogic.cs, docs/573 §4): waits ended early / errors.
        // [2644-2645] invitecallreply (PhoneLogic.cs, docs/573 §5): replies corrected / errors.
        // [2646-2647] gradvisitors (PhoneLogic.cs, docs/573 §6): entries dropped / errors.
        // [2648-2649] resumetns (UniTravelLogic.cs, docs/573 §7): notices shown / errors.
        // [2650-2651] unitravelflag (UniTravelLogic.cs, docs/573 §8): flags cleared / errors.
        // [2652-2653] returnhomealarms (UniTravelLogic.cs, docs/573 §9): handles reset / errors.
        // [2668-2669] phonefixup (SmartPhoneGive.cs, docs/573 §10): phones checked after a grant / errors.
        // [2670-2671] phonegive (SmartPhoneGive.cs, docs/573 §11): phones given with a correction / errors.
        // [2654-2655] wildherdmother (HouseholdLogic.cs, docs/574 §1): mothers replaced / errors.
        // [2656-2657] splitpartner (HouseholdLogic.cs, docs/574 §2): partners cleared or splits refused / errors.
        // [2658-2659] movingflag (HouseholdLogic.cs, docs/574 §3): flags cleared / errors.
        // [2660-2661] sandscoins (WaSkillsLogic.cs, docs/574 §4): piles given / errors.
        // [2674-2675] tombmusic (WaSkillsLogic.cs, docs/574 §5): resets / errors.
        // [2662-2663] artsellnoartist (WaSkillsLogic.cs, docs/574 §6): sales completed without an artist / errors.
        // [2664-2665] royaltyorphan (WaSkillsLogic.cs, docs/574 §7): alarms removed / errors.
        // [2666-2667] promoteshift (CareerLogic.cs, docs/574 §8): answers corrected / errors.
        // [2672-2673] gotoworkstale (CareerLogic.cs, docs/574 §9): stale pushes skipped / errors.
        // [2679-2680] handsetreset (ObjectUseLogic.cs, docs/575 §2): handsets put back / errors.
        // [2681-2682] flowersinuse (ObjectUseLogic.cs, docs/575 §3): bouquets freed / errors.
        // [2683-2684] uselistprune (ObjectUseLogic.cs, docs/575 §4): use/reference entries dropped / errors.
        // [2685-2686] chestuselist (ObjectUseLogic.cs, docs/575 §5): Sims taken off / errors.
        // [2687-2688] swapdelegates (SwapDelegates.cs, docs/576 §1, ON): hook classes mapped / left alone (gauges, not counts).
        // [2689-2690] resetinusefree (InUseLogic.cs, docs/576 §2): items freed / errors.
        // [2691-2692] putdowninuse (InUseLogic.cs, docs/576 §3): put-downs repaired / errors.
        // [2693-2695] autonomyinuseblock (AutonomyInUseBlock.cs, docs/577 §1): taken objects blocked / seen with switch off / errors.
        // [2742-2746] stcsocials / stcsocialscheck (SocialStc.cs, docs/584 §9): calls served / lists or lookups saved / checks / check mismatches / fallbacks.
        // [2753-2755] tpaptgoal (UnseenTeleportGoal.cs, docs/584 §8): home apartment / shell goals allowed / refused as tomb or hidden room / refused otherwise (no way out, raised, unknown).
        // [2739-2741] tpdoorrights (UnseenTeleportGoal.cs, docs/584 §7): lots open by the Sim's own door rights that upstream closes / of those only by household access / closed by a door the Sim cannot pass.
        // [2736-2738] routableasync (RouteBackoff.cs, docs/584 §3): kind-2 STARTs let through (unseen routable checks) / refused here / let through but not started.
        // [2733-2735] buffbufcheck (MotiveBuf.cs, docs/584 §5): UpdateBuffs calls checked / empty delayed list (ilp_buffbuf skips the copy) / Count vs enumeration mismatches (must be 0).
        // [2729-2732] motivebuf (MotiveBuf.cs, docs/584 §5): updates from a pooled list / snapshots checked / check mismatches (must be 0) / fallbacks or errors.
        // [2722-2724] visitcar (UnseenVisitTrip.cs, docs/584 §1): long autonomous NPC visits judged / flips that kept driving / left to EA's flip (household, selected, seen).
        // [2725-2728] visitwalkfinish (UnseenVisitTrip.cs, docs/584 §1): interrupts asked / walks finished at the goal / refused at the callback / errors.
        // [2696-2698] npcbusypartner (NpcBusyPartner.cs, docs/577 §4): NPC waits ended / seen with switch off / errors.
        // [3972-3973] socialreplanlog (SocialReplanLog.cs, docs/577 §2): partner-blocked receiver replans / lines dropped by the 300 cap.
        // [3974-3975] barorderlog (BarOrderLog.cs, docs/578 §1): conversations timed / lines dropped by the 300 cap.
        // [3976-3978] petputdownwait (PetPutDownWait.cs, docs/578 §2): pet waits ended / seen with switch off / errors.
        // [1378-1381] houseboatlegmemo (HouseboatLegMemo.cs, docs/853 §2): NPC houseboat boat-leg no-path plans recorded / repeats answered / ms of the recorded plans those answers stand for / exempt (household, selected, unknown scope, no Sim or boat router) or errors.
        // [1382-1391] houseboatgangwayrescue (HouseboatGangwayRescue.cs, docs/853 §3): NPC Sims marked by a no-path gangway leg to their Docked houseboat / placed by EA's PlaceSimAtEntrance after GoHome failed / refused / errors; refusals: exempt / no, another or undocked houseboat / once-per-hour rule / busy / on the lot, far or stale / no spot.
        // [1392-1399] boatroamcap (BoatRoamCap.cs, docs/853 §4): NPC BoatAround runs capped (no roam) / ReturnToShore pushed / returns failed (precheck, push, run or never ran; EA roams) / exempt runs / errors / returns that reached the shore / service, role or AlarmOneShot-task boating logged / caps by night or low motive.
        // [3979-3981] puddlereach (PuddleReach.cs, docs/578 §3): splash tests withheld after a failed run / seen with switch off / errors.
        // [2709-2710] routecauselog (RouteCauseLog.cs, docs/580): lines / dropped by the caps.
        // [3541-3543] scarepriority (ScarePriority.cs, docs/580 §14): receivers raised / seen with switch off / errors.
        // [3841-3844] groupchatpriority (GroupChatPriority.cs, docs/638 §3): GroupChatB receivers raised / seen with switch off / errors / spare.
        // [2800-2802] sandwichalarm (SandwichAlarm.cs, docs/580 §16): stale handles removed / seen with switch off / errors.
        // [2803] sandwichalarm (SandwichAlarm.cs, docs/580 §16): saved duplicate ResetSandwichBoards alarms removed at world load.
        // [2804-2807] dreamcleanup (DreamCleanup.cs, docs/580 §18): pet nodes unfiled / woken nodes filed / seen with switch off / errors.
        // [2808-2810] vehiclefxhelper (Batch582Logic.cs, docs/582 §1): destroyed before re-create / seen with switch off / errors.
        // [2811-2813] prankditchempty (Batch582Logic.cs, docs/582 §2): empty-list ends handled / thrown with switch off / errors.
        // [2814-2817] serviceassignexit (Batch582Logic.cs, docs/582 §3): entries removed at exit / seen with switch off / saved stale removed at load / errors.
        // [2818-2820] serviceshowalarm (Batch582Logic.cs, docs/582 §4): re-arms skipped / seen with switch off / errors.
        // [2821-2823] maildogchaser (Batch582Logic.cs, docs/582 §6): chasers cleared / seen with switch off / errors.
        // [2824-2826] lifeguardsurvey (Batch582Logic.cs, docs/582 §7): alarms removed / seen with switch off / errors.
        // [2827-2829] moonriselistener (Batch582Logic.cs, docs/582 §8): listeners removed before re-add / seen with switch off / errors.
        // [2830-2833] holidaylights (Batch582Logic.cs, docs/582 §9): pulses raised from 0 / held alarms removed / saved orphans removed at load / errors.
        // [2834-2838] doorlockowner (Batch582bLogic.cs, docs/582 B4 §1): locks fixed at removal or move-in / seen with switch off / saved stale fixed at load / owner-list callbacks re-registered at load / errors.
        // [2839-2841] elevatorkitten (Batch582bLogic.cs, docs/582 B4 §2): refused at planning / seen with switch off / errors.
        // [2842-2844] elevatorresetriders (Batch582bLogic.cs, docs/582 B4 §3): waiting riders released / seen with switch off / errors.
        // [2845-2848] elevatorsavedlog (Batch582bLogic.cs, docs/582 B4 §4): elevators with saved entries / entries not sleeping / rider missing or no live task / errors.
        // [2849-2851] starlightreset (Batch582bLogic.cs, docs/582 B4 §5): selected-Sim resets skipped / seen with switch off / errors.
        // [2852-2854] moondiallistener (Batch582bLogic.cs, docs/582 B4 §6): listeners removed at Dispose / seen with switch off / errors.
        // [2855-2857] snublistener (Batch582bLogic.cs, docs/582 B4 §7): listeners removed at Sim.Destroy / seen with switch off / errors.
        // [2858-2860] elevatorridertimeout (Batch582bLogic.cs, docs/582 B4 §3b): rides run by the replacement / own-30-minute failsafe resets / errors (EA ran).
        // [2861-2863] rolenullguard (Batch582cLogic.cs, docs/582 B5 §1): answered no role / seen with switch off / errors.
        // [2864-2866] homeworkskillbonus (Batch582cLogic.cs, docs/582 B5 §2): rates raised / seen with switch off / errors.
        // [2867-2869] horseranchchallenge (Batch582cLogic.cs, docs/582 B5 §3): answers hidden / seen with switch off / errors.
        // [2870-2872] digsiteemptypick (Batch582cLogic.cs, docs/582 B5 §4): empty digs kept the treasure / seen with switch off / errors.
        // [2873-2875] oppchainworld (Batch582cLogic.cs, docs/582 B5 §5): world-change branch taken / seen with switch off / errors.
        // [2876-2878] teleportcommunitylot (Batch582cLogic.cs, docs/582 B5 §6): options hidden / seen with switch off / errors.
        // [2879-2881] photosubjectstars (Batch582cLogic.cs, docs/582 B5 §7): values corrected / seen with switch off / errors.
        // [2882-2885] residentspawnslot (ResidentSpawnSlot.cs, docs/582 B5 §8): slots accepted / would accept with switch off / failures kept / errors.
        // [2886-2888] talkoccupationchance (Batch582dLogic.cs, docs/582 B5 §9): menus built / Unemployment through the fixed chance / errors.
        // [2889-2891] shelldoorsummon (Batch582dLogic.cs, docs/582 B5 §10): summons run / teleport refused, exit not queued / errors.
        // [2892-2894] disposebase (Batch582eLogic.cs, docs/582 B6 §1): base disposes run / seen with switch off / errors.
        // [2895-2897] boardingschoolmoney (Batch582eLogic.cs, docs/582 B6 §2): schools corrected / would change with switch off / errors.
        // [2898-2901] freshclothingresume (Batch582eLogic.cs, docs/582 B6 §3): resumed / skipped worn off / seen with switch off / errors.
        // [2902-2904] twinbellyshape (Batch582eLogic.cs, docs/582 B6 §4): shapes corrected / seen with switch off / errors.
        // [2905-2907] boatstaleswimmer (Batch582fLogic.cs, docs/582 B7 §1): stale keys removed / would throw with switch off / errors.
        // [2908-2910] oppcategoryprotect (Batch582fLogic.cs, docs/582 B7 §2): early returns kept unprotected / seen with switch off / errors.
        // [2911-2913] nocommercialcar (Batch582fLogic.cs, docs/582 B7 §3): cars idled / seen with switch off / errors.
        // [2914-2916] scavengernolot (Batch582fLogic.cs, docs/582 B7 §4): accepts handled / seen with switch off / errors.
        // [2917-2919] partylotlistener (Batch582fLogic.cs, docs/582 B7 §5): stale listeners removed / would throw with switch off / errors.
        // [3545-3548] trashpileimport (Batch582gLogic.cs, docs/582 B8 §1): stale age setups released / Ancient piles built through Old / seen with switch off / errors.
        // [3612-3614] catgymwatch (Batch582gLogic.cs, docs/582 B8 §2): gym references filled / seen with switch off / errors.
        // [3615-3617] badsecretkey (Batch582gLogic.cs, docs/582 B8 §3): texts corrected / seen with switch off / errors.
        // [3639-3641] traitlistenerremove (Batch582gLogic.cs, docs/582 B8 §4): listeners removed / left with switch off / errors.
        // [2920-2922] weddinglistener (Batch582gLogic.cs, docs/582 B8 §5): listeners removed / left with switch off / errors.
        // [3642-3644] portasknohome (Batch582gLogic.cs, docs/582 B8 §6): throws avoided / seen with switch off / errors.
        // [3645-3647] lecturebroadcaster (Batch582gLogic.cs, docs/582 B8 §7): earlier broadcasters disposed / repeat lectures with switch off / errors.
        // [3648-3650] residentspawnwalk (ResidentSpawnSlot.cs, docs/582 B8 §8): points accepted by the walk / would accept with switch off / errors.
        // [3651-3653] midlifewishsave (Batch582hLogic.cs, docs/582 B8b §1): values saved or restored / exports with wishes dropped (switch off) / errors.
        // [2923-2925] innerbeautyonce (Batch582hLogic.cs, docs/582 B8b §2): duplicate calls skipped / duplicates seen with switch off / errors.
        // [3654-3656] betrayednullsim (Batch582hLogic.cs, docs/582 B8b §3): notices shown and break-ups done / seen with switch off / errors.
        // [3657-3659] topictestnull (Batch582hLogic.cs, docs/582 B8b §4): throws avoided / seen with switch off / errors.
        // [3690-3692] opptrackerrelisten (Batch582hLogic.cs, docs/582 B8b §5): duplicate registrations avoided / seen with switch off / errors.
        // [3693-3695] traitremovenull (Batch582iLogic.cs, docs/582 B9 §1): removals finished / would have thrown (switch off) / errors.
        // [3696-3698] homeworkcopyold (Batch582iLogic.cs, docs/582 B9 §2): loop ticks at the old rate / seen with switch off / errors.
        // [3820-3822] laundrymoodeach (Batch582iLogic.cs, docs/582 B9 §3): buffs given the multiplier / Sims EA left without it (switch off) / errors.
        // [3823-3825] partycleanupnull (Batch582iLogic.cs, docs/582 B9 §4): cleanups finished null-safe / would have thrown (switch off) / errors.
        // [3826-3828] safelocunhide (Batch582iLogic.cs, docs/582 B9 §5): fallback placements unhidden / seen with switch off / errors.
        // [3829-3831] midlifeuiending (Batch582iLogic.cs, docs/582 B9 §6): reads that would have ended the crisis / seen with switch off / errors.
        // [3832-3834] nemesisnoromance (Batch582iLogic.cs, docs/582 B9 §7): nemeses made where EA's romance test refused / seen with switch off / errors.
        // [2929-2931] sprelcount (Batch588Logic.cs, docs/588 B10 §1): Collects with own counts / incremental Collects (switch off) / errors.
        // [2932-2934] spcollectnull (Batch588Logic.cs, docs/588 B10 §2): null households skipped / seen with switch off / errors.
        // [2935-2937] spclonedict (Batch588Logic.cs, docs/588 B10 §3): clones given their own dictionary / clones sharing (switch off) / errors.
        // [2938-2940] splotlookup (Batch588Logic.cs, docs/588 B10 §4): specs counted on their lot / dropped by EA (switch off) / errors.
        // [2941-2943] spbucketindex (Batch588Logic.cs, docs/588 B10 §5): targeted actions with the bucket / targeted draws (switch off) / errors.
        // [2944-2946] spcreatemovein (Batch588Logic.cs, docs/588 B10 §6): predictions made once / double predictions (switch off) / errors.
        // [2947-2949] splotdensity (Batch588Logic.cs, docs/588 B10 §7): left out by the lot test / off-lot households EA counted (switch off) / errors.
        // [2950-2952] sproommatejob (Batch588Logic.cs, docs/588 B10 §8): roommates given the job / left jobless (switch off) / errors.
        // [2953-2955] spoccultpick (Batch588Logic.cs, docs/588 B10 §9): random occult picks / first-in-list picks (switch off) / errors.
        // [2956-2958] spjobatwork (Batch588Logic.cs, docs/588 B10 §10): new jobs kept / new jobs EA dropped (switch off) / errors.
        // [2959-2961] sprecheck (Batch588Logic.cs, docs/588 B10 §11): actions not run on a played household / rounds with switch off / errors.
        // [2962-2964] sppensionprompt (Batch588Logic.cs, docs/588 B10 §12): pension prompts asked first / asked after the leave (switch off) / errors.
        // [2965-2967] hhcleanupdup (Batch588Logic.cs, docs/588 B10 §13): cleanups run fixed / shared-member loads (switch off) / errors.
        // [2968-2970] virtualhomeshare (Batch588Logic.cs, docs/588 B10 §14): homes from the tuned share / draws over every lot (switch off) / errors.
        // [2971-2973] celebalarmnull (Batch588Logic.cs, docs/588 B10 §15): alarms removed with no Sim / would have thrown (switch off) / errors.
        // [2974-2976] disposevirtualslot (Batch588bLogic.cs, docs/588 B10 §16): virtual move-outs at Dispose / left in their slot (switch off) / stale entries swept at load.
        // [2977-2979] agingalarmcancel (Batch588bLogic.cs, docs/588 B10 §17): graduation alarms cancelled / left armed (switch off) / errors.
        // [2980-2982] virtualmoveindup (Batch588bLogic.cs, docs/588 B10 §18): repeat move-ins not added twice / added twice (switch off) / errors.
        // [2983-2985] petpoolghost (Batch588bLogic.cs, docs/588 B10 §19): ghost ids dropped / ghost ids seen (switch off) / errors.
        // [2986-2988] eatpostonce (Batch589Logic.cs, docs/589 B11 §1): Cleanup posts skipped / doubled posts (switch off) / cut-off eats posted by Cleanup.
        // [2989-2991] motivemultonce (Batch589Logic.cs, docs/589 B11 §2): updates with the multiplier once / stacked updates (switch off) / errors.
        // [2992-2994] fightbroadcastend (Batch589Logic.cs, docs/589 B11 §3): broadcasters ended at Cleanup / left running (switch off) / errors.
        // [2995-2997] reactioncopy (Batch589Logic.cs, docs/589 B11 §4): Sims given the caller's reaction / Sims given an earlier Sim's trait reaction (switch off) / errors.
        // [2998-3000] carpoolschoolskip (Batch589Logic.cs, docs/589 B11 §5): skipping riders sent on their own / Runs that threw (switch off) / errors.
        // [3001-3003] tvsyncalarm (Batch589bLogic.cs, docs/589 B11 §6): handles reset / stale handles kept (switch off) / errors.
        // [3004-3006] photofunds (Batch589bLogic.cs, docs/589 B11 §7): photo payments taken / funds doubled (switch off) / errors.
        // [3007-3009] ltrhistorybits (Batch589bLogic.cs, docs/589 B11 §8): forced changes with history kept / history wiped (switch off) / errors.
        // [3010-3012] goodbyepure (Batch589bLogic.cs, docs/589 B11 §9): menu builds kept pure / side effects run (switch off) / errors.
        // [3013-3015] bathcleanup (Batch589bLogic.cs, docs/589 B11 §10): bathers' alarm and footprint kept / cleared by another Sim's Cleanup (switch off) / errors.
        // [3016-3018] tvwatchskill (Batch589bLogic.cs, docs/589 B11 §11): stray stops skipped / stray stops (switch off) / errors.
        // [3019-3021] computergametype (Batch589bLogic.cs, docs/589 B11 §12): shared picks reset / picks left in the Singleton (switch off) / errors.
        // [3022-3024] moodtankreset (Batch589bLogic.cs, docs/589 B11 §13): tank memories cleared / kept with a recovered mood (switch off) / errors.
        // [3025-3027] reactiongrumpy (Batch589bLogic.cs, docs/589 B11 §14): reactions set / left at Angry (switch off) / errors.
        // [3028-3030] trainsimgone (Batch589bLogic.cs, docs/589 B11 §15): trainee-less runs ended / runs that threw (switch off) / errors.
        // [3031-3033] stereoupgrade (Batch589bLogic.cs, docs/589 B11 §16): rebuilds skipped on a silent stereo / dismissals of other dancers skipped / off-switch hits.
        // [3034-3036] buffremovedelayed (Batch589cLogic.cs, docs/589 B11 §17): live buffs removed after a pending timer / left on the Sim (switch off) / errors.
        // [3037-3039] tvdisclistener (Batch589cLogic.cs, docs/589 B11 §18): old listeners removed / old listeners kept (switch off) / errors.
        // [3040-3042] fridgetestnull (Batch589cLogic.cs, docs/589 B11 §19): tests answered without the throw / tests that threw (switch off) / errors.
        // [3043-3045] cancelposturedef (Batch589cLogic.cs, docs/589 B11 §20): duplicate stand-ups not queued / queued again (switch off) / errors.
        // [3046-3048] facialidleweight (Batch589cLogic.cs, docs/589 B11 §21): lists built with float shares / lists with a truncated share (switch off) / errors.
        // [3049-3051] bathsituationfx (Batch589dLogic.cs, docs/589 B11 §22): second exits skipped / old effects disposed / seen with the switch off.
        // [3052-3054] socialnoeffect (Batch589dLogic.cs, docs/589 B11 §23): null rules seen / null rules with ilp_socialnoeffect expected on / errors.
        // [3055-3057] guitargnomeboost (Batch589dLogic.cs, docs/589 B11 §24): extra boosts removed / boosts left on (switch off) / errors.
        // [3058-3060] distressgate (Batch589dLogic.cs, docs/589 B11 §25): tests answered by a buff / missed (switch off) / errors.
        // [3064-3066] protestexit (Batch590Logic.cs, B12 §1, docs/590 B2): exits / root-only cancels (switch off) / errors.
        // [3067-3069] jogterrain (Batch590Logic.cs, B12 §2, docs/590 B3): walk-backs queued / fatigue checks with the switch off / errors.
        // [3070-3072] lifeguardquit (Batch590Logic.cs, B12 §3, docs/590 B4): loops ended / quit loops run on (switch off) / errors.
        // [3073-3075] frolicexit (Batch590Logic.cs, B12 §4, docs/590 B5): frolics ended / missed with the switch off / errors.
        // [3076-3078] shoodef (Batch590Logic.cs, B12 §5, docs/590 B6): shoos with an own definition / shared writes (switch off) / errors.
        // [3079-3081] igloolookats (Batch590Logic.cs, B12 §6, docs/590 B8): look-ats restored / left off (switch off) / errors.
        // [3082-3084] gohereboatlist (Batch590Logic.cs, B12 §7, docs/590 B10): Sims dropped / left in a list (switch off) / errors.
        // [3085-3087] bouncerrole (Batch590Logic.cs, B12 §8, docs/590 B12): notice tests answered our way / tests with the switch off / null-role runs ended.
        // [3088-3090] tricksocials (Batch590Logic.cs, B12 §9, docs/590 B13): restored / left off (switch off) / errors.
        // [3091-3093] fearfaintundo (Batch590Logic.cs, B12 §10, docs/590 B13): undone / left (switch off) / errors.
        // [3094-3096] lotprune (Batch590Logic.cs, B12 §11, docs/590 B14): lots pruned / lots kept (switch off) / errors.
        // [3097-3099] werewolffind (Batch590Logic.cs, B12 §12, docs/590 B15): null finds and insect sums fixed / seen with the switch off / errors.
        // [3100-3102] copyhomeworkfx (Batch590Logic.cs, B12 §13, docs/590 A2): cleared / left (switch off) / errors.
        // [3103-3105] spelltargetend (Batch590Logic.cs, B12 §14, docs/590 A3): targets released / left waiting (switch off) / errors.
        // [3106-3108] foodtraygrill (Batch590Logic.cs, B12 §15, docs/590 A6): fixed returns / seen with the switch off / errors.
        // [3109-3111] compositionnull (Batch590Logic.cs, B12 §16, docs/590 A7, 591 C8): imports cleaned / nulls kept (switch off) / errors.
        // [3112-3114] petdreamtimer (Batch590Logic.cs, B12 §17, docs/590 A10): timers reset / left due (switch off) / errors.
        // [3115-3117] awkwardscience (Batch591Logic.cs, B12 §18, docs/591 C1): gains corrected / bonus on another skill (switch off) / errors.
        // [3118-3120] chessdefeated (Batch591Logic.cs, B12 §19, docs/591 C2): wins recorded our way / EA's record (switch off) / errors.
        // [3121-3123] privacyothers (Batch591Logic.cs, B12 §20, docs/591 C4): Sims dropped / kept (switch off) / errors.
        // [3124-3126] gigmaster (Batch591Logic.cs, B12 §21, docs/591 C5): answers our way / off by one (switch off) / errors.
        // [3127-3129] intmultiple (Batch591Logic.cs, B12 §22, docs/591 C6, 592 S4): draws our way / EA's draws (switch off) / errors.
        // [3130-3132] doorprivacynull (Batch591Logic.cs, B12 §23, docs/591 C7): updates with a null target skipped / updates that threw (switch off) / errors.
        // [3133-3135] leafburnfail (Batch591Logic.cs, B12 §24, docs/591 R1): piles freed / left blocked (switch off) / errors.
        // [3136-3138] catchpreyodds (Batch591Logic.cs, B12 §25, docs/591 R2): rolls taken / sure catches (switch off) / errors.
        // [3139-3141] picnicants (Batch591Logic.cs, B12 §26, docs/591 R3): cleanups done / left (switch off) / errors.
        // [3142-3144] loyaldoglay (Batch591Logic.cs, B12 §27, docs/591 R5): lay-downs queued / refused targets (switch off) / errors.
        // [3145-3147] visitlisteners (Batch591Logic.cs, B12 §28, docs/591 R6): entries dropped / kept (switch off) / errors.
        // [3148-3150] sciencefxstop (Batch591Logic.cs, B12 §29, docs/591 R7): old sets stopped / leaked (switch off) / errors.
        // [3151-3153] daycareliking (Batch591Logic.cs, B12 §30, docs/591 R9): payouts corrected / payouts at liking 0 (switch off) / errors.
        // [3154-3156] kegbreakage (Batch591Logic.cs, B12 §31, docs/591 R10): chances computed our way / kegger rate on a non-kegger party (switch off) / errors.
        // [3157-3159] romancecooldown (Batch591Logic.cs, B12 §32, docs/591 R11): blocked our way / let through (switch off) / errors.
        // [3160-3162] lightcustom (Batch591Logic.cs, B12 §33, docs/591 R12): lights set our way / EA's copies (switch off) / errors.
        // [3163-3165] eatpreycancel (Batch591Logic.cs, B12 §34, docs/591 R13): prey kept or re-enabled / seen with the switch off / errors.
        // [3166-3168] meltalarm (Batch591Logic.cs, B12 §35, docs/591 R16): starts our way / starts that threw or doubled (switch off) / errors.
        // [3169-3171] newspaperdef (Batch591Logic.cs, B12 §36, docs/591 R21): reads with an own definition / shared writes (switch off) / errors.
        // [3172-3174] leaveconvnull (Batch592Logic.cs, B12 §37, docs/592 S2): empty leaves skipped / counted (switch off) / errors.
        // [3175-3177] vacationalarms (Batch592Logic.cs, B12 §38, docs/592 S3): arrivals fixed / arrivals with the double shift (switch off) / errors.
        // [3178-3180] cleanupvfx (Batch592Logic.cs, B12 §39, docs/592 S5): effect lists disposed / left to the finalizer (switch off) / errors.
        // [3181-3183] lookatcopy (Batch592Logic.cs, B12 §40, docs/592 S6): copies filtered / live lists cut (switch off) / errors.
        // [3184-3186] lottotooltip (Batch592Logic.cs, B12 §41, docs/592 S8): tooltips fixed / shifted tooltips (switch off) / errors.
        // [3187-3189] traiticondislike (Batch592Logic.cs, B12 §42, docs/592 S9): dislike icons shown / hidden (switch off) / errors.
        // [3190-3192] roleunprotect (Batch592Logic.cs, B12 §43, docs/592 S11): protections removed / left (switch off) / errors.
        // [3193-3195] putdownplaced (Batch592Logic.cs, B12 §44, docs/592 S13): placements fired as placed / fired as removed (switch off) / errors.
        // [3196-3198] nullsituation (Batch593Logic.cs, B13 §1, docs/593 V2): null assignments dropped or errors contained / seen with the switch off / errors.
        // [3199-3201] lightningweights (Batch593Logic.cs, B13 §2, docs/593 L1): weights restored / left zeroed (switch off) / errors.
        // [3202-3204] plantdormantflip (Batch593Logic.cs, B13 §3, docs/593 G1): flips undone / flips seen (switch off) / errors.
        // [3205-3207] plantdormanttime (Batch593Logic.cs, B13 §4, docs/593 G2): times refreshed / spans left to drain (switch off) / errors.
        // [4003-4005] skateloop (SkateLoop.cs, 2026-11-26): skating path spins ended / spins seen (switch off) / errors.
        // [4006-4008] rinkexit (RinkExit.cs, 2026-11-27): leaving skater removed where EA removed the exit queue head / ghost heads dropped / errors.
        // [4009-4011] surfline (SurfLine.cs, 2026-11-27): leaving surfer's own id removed from the surf line / ids of Sims not surfing dropped / errors.
        // [4012-4014] skateoccult (SkateOccult.cs, 2026-11-27): autonomous occult skates ended at EA's skate time-out / seen past it with the switch off / errors.
        // [4000-4002] plantroofshelter (Batch593Logic.cs, 2026-11-25): roofed outside evaluations sheltered / seen (switch off) / errors.
        // [3208-3210] harvestextras (Batch593Logic.cs, B13 §5, docs/593 H2, H5): extras kept and journals to the harvester / extras lost (switch off) / errors.
        // [3211-3213] shroomslots (Batch593Logic.cs, B13 §6, docs/593 H3): mushroom loops our way / EA's loops (switch off) / errors.
        // [3214-3216] harvestregion (Batch593Logic.cs, B13 §7, docs/593 H4): regions our way / Average answered as Good (switch off) / errors.
        // [3217-3219] wellstealcooldown (Batch593Logic.cs, B13 §8, docs/593 B2b): tests refused in the cooldown / passed in it (switch off) / errors.
        // [3220-3222] oppfailcharge (Batch593Logic.cs, B13 §9, docs/593 O1): second charges skipped / charged twice (switch off) / errors.
        // [3223-3225] tempforecast (Batch593Logic.cs, B13 §10, docs/593 T1): forecasts our way / mirrored (switch off) / errors.
        // [3226-3228] mountfishcost (Batch593Logic.cs, B13 §11, docs/593 F1): costs set to the run's fish / another fish's cost charged (switch off) / errors.
        // [1895-1897] unused (fishscoremounted withdrawn after s58: docs/593 F2 was a false positive).
        // [2766-2771] mopunreachable (MopUnreachable.cs, s58 lead): puddles skipped in a run / runs that mopped after a skip / runs ended on an unreachable puddle with others left (switch off) / memo withholds / memo seen with switch off / errors. [2772-2774] petpuddletile: hits moved to the puddle used / seen with switch off / errors.
        // [2128-2131] initstacktrace (SeasonsHunt594.cs, docs/594 §1): Init walks skipped / OnAddedToQueue walks skipped / walks run (switch off) / errors. [2132-2134] weatherstonelistener (docs/594 §2): listeners removed at Dispose / left (switch off) / errors.
        // [2135-2137] weathermanagerthrow (SeasonsHunt594b.cs, docs/594 §3): null-dictionary lookups skipped / hit with the switch off (EA throws) / errors. [2138-2141] rainsheltercheap (§4): shelter tests skipped / run / passes / errors. [2142-2145] pondclearscan (§5): scans skipped (world pond in use) / skipped (remembered pond in use) / run / errors. [2146-2148] soakedstat (§6): rain re-adds not counted / counted (switch off) / errors.
        // [2149-2153] outerwearautoloop (SeasonsWeather596.cs, docs/596 §1): into / out / toddler autonomous tests answered no / would loop with the switch off / errors. [2154-2156] outerwearrestore (§2): outfit to return to stored / not stored (switch off) / errors.
        // [2163-2166] spoonslavechecks (SleepQueue597.cs via SpoonReset.cs SrHook, docs/597 §1): slave ticks given EA's per-sleeper checks / light-sleeper wakes / slave ticks skipped (switch off) / errors. [2760-2762] queueproximity (§2): places by squared distance / places that differ (switch off) / errors.
        // [2763-2765] subroutefail (SleepQueue597b.cs, docs/597 §3): route fails skipped (replacement pushed) / would be skipped (switch off) / errors. [2167-2169] petwakebed (§4): bed parts cleared / left holding the pet (switch off) / errors. [2170-2173] slavewakereason (§5): slave waits handled / multi-pass waits / slave waits seen (switch off) / errors or ceiling.
        // [2157-2162] hovertraintest (HoverTrain598.cs, docs/598 §5): NPCUseHoverTrain tests answered from the station memo / tests that ran EA's query (switch off: every gated test) / memo forgets / check mismatches (must be 0) / Run throws avoided / errors.
        // [2747-2752] newcartest (NewCar598.cs, docs/598 §6): TestHasNewCar / TestHasExpensiveNewCar answered from the new-car memo / tests that ran EA's (switch off: every call) / memo forgets / check mismatches (must be 0) / errors / ImportContent forgets.
        // [3229-3231] firefightercount (Batch593Logic.cs, B13 §13, docs/593 V8): extra firefighters not sent / sent (switch off) / errors.
        // [3232-3234] repairmanskill (Batch593Logic.cs, B13 §14, docs/593 V9): levels set to the roll / stacked (switch off) / errors.
        // [3235-3237] roundupreturn (Batch593Logic.cs, B13 §15, docs/593 V3): inits ended / run on (switch off) / errors.
        // [2926-2928] butlerpayalarm (Batch593Logic.cs, B13 §16, docs/593 V1): alarms removed / left (switch off) / errors.
        // [3238-3240] petharvestvfx (Batch593Logic.cs, B13 §17, docs/593 H1): effects kept and stopped / leaked (switch off) / errors.
        // [3061-3063] moodidleflavor (Batch589dLogic.cs, docs/589 B11 §26): rows appended / rows dropped (switch off) / errors.
        // [3835-3837] displaycasereset (EpBatch1aLogic.cs, docs/587 EP1 §1): resets kept contents / destroyed with switch off / errors.
        // [3241-3243] suatgradebonus (EpBatch1aLogic.cs, docs/587 EP1 §2): scores corrected / differ with switch off / errors.
        // [3838-3840] mermaidsharknull (EpBatch1aLogic.cs, docs/587 EP1 §3): fallbacks taken / NRE with switch off / errors.
        // [3845-3847] jetpackflyherecleanup (EpBatch1aLogic.cs, docs/587 EP1 §4): cleanups without jetpack / seen with switch off / errors.
        // [3848-3850] naniteroutefail (EpBatch1aLogic.cs, docs/587 EP1 §5): terrariums kept / destroyed with switch off / errors.
        // [3851-3853] springdanceclear (EpBatch1aLogic.cs, docs/587 EP1 §6): tallies cleared / kept with switch off / errors.
        // [3854-3856] nectarcopylevel10 (EpBatch1aLogic.cs, docs/587 EP1 §7): copies completed / incomplete with switch off / errors.
        // [3857-3859] harvesteatvfx (EpBatch1aLogic.cs, docs/587 EP1 §8): effects kept / leaking starts with switch off / errors.
        // [3860-3862] buffetemptypick (EpBatch1aLogic.cs, docs/587 EP1 §9): picks limited / could throw with switch off / errors.
        // [3863-3865] krakenfriendsailor (EpBatch1aLogic.cs, docs/587 EP1 §10): attacks dropped / scheduled with switch off / errors.
        // [3866-3868] mummycursetrait (EpBatch1bLogic.cs, docs/587 EP1 §12): visible picks / any-trait picks with switch off / errors.
        // [3869-3871] bullridercleanup (EpBatch1bLogic.cs, docs/587 EP1 §13): riders kept / cleared with switch off / errors.
        // [3872-3874] broomtipperformer (EpBatch1bLogic.cs, docs/587 EP1 §14): tips skipped / no performer with switch off / errors.
        // [3875-3877] balancingballcareer (EpBatch1bLogic.cs, docs/587 EP1 §15): non-acrobats refused / allowed with switch off / errors.
        // [3878-3880] elvisgnomeguard (EpBatch1bLogic.cs, docs/587 EP1 §16): guarded / seen with switch off / errors.
        // [3881-3883] elvisgnomecap (EpBatch1bLogic.cs, docs/587 EP1 §16): spawns skipped / rolled with a gnome, switch off / errors.
        // [3244-3246] cattoypickerrel (EpBatch1bLogic.cs, docs/587 EP1 §17): strangers added / left out with switch off / errors.
        // [3884-3886] gourmetpetrecipe (EpBatch1bLogic.cs, docs/587 EP1 §18): choices corrected / seen with switch off / errors.
        // [3887-3889] chipfamilycrystal (EpBatch1bLogic.cs, docs/587 EP1 §19): family crystals consumed / left with switch off / errors.
        // [3890-3892] chipcomponentorphan (EpBatch1bLogic.cs, docs/587 EP1 §19): orphans destroyed / left with switch off / errors.
        // [3893-3895] chipanycount (EpBatch1bLogic.cs, docs/587 EP1 §19): over-asks trimmed / over-asks with switch off / errors.
        // [3896-3898] nanitemerge (EpBatch1bLogic.cs, docs/587 EP1 §20): lists merged / left with switch off / errors.
        // [3899-3901] consignmentlastday (EpBatch2Logic.cs, docs/587 EP2 §7.1): last-day prices or returns / would throw with switch off / errors.
        // [3902-3904] bartendinghourlypay (EpBatch2Logic.cs, docs/587 EP2 §7.2): wages paid / unpaid with switch off / errors.
        // [3905-3907] influencefollowerbonus (EpBatch2Logic.cs, docs/587 EP2 §7.3): modifiers scaled / stepped with switch off / errors.
        // [3908-3910] broomarenachoice (EpBatch2Logic.cs, docs/587 EP2 §7.4): chosen brooms used / dropped with switch off / errors.
        // [3911-3913] fortunetellerscamodds (EpBatch3Logic.cs, docs/587 EP3 §8.1): scam rows rebuilt / shared rows with switch off / errors.
        // [3914-3916] consignmentskillcurve (EpBatch3Logic.cs, docs/587 EP3 §8.2): curves rebuilt / frequency curve with switch off / errors.
        // [2366-2369] simbotworld (SimbotWorld.cs, docs/870): MakeFrankensim tunings widened to Downtown + Future / tuning not in EA's shape, left alone / widening undone (switch off) / errors.
        // [3917-3919] consignmentstockleak (EpBatch3Logic.cs, docs/587 EP3 §8.3): objects destroyed / leaked with switch off / errors.
        // [3920-3922] herbqualityfloor (EpBatch3Logic.cs, docs/587 EP3 §8.4): decreases floored / below floor with switch off / errors.
        // [3923-3925] snackbowlslobvfx (EpBatch3Logic.cs, docs/587 EP3 §8.5): one-shots fired / leaked with switch off / errors.
        // [3926-3928] worldpondskatetest (EpBatch3Logic.cs, docs/587 EP3 §8.6): skate entries refused / offered against test with switch off / errors.
        // [3929-3931] pingpongopponent (EpBatch3Logic.cs, docs/587 EP3 §8.7): Sims removed / non-players with switch off / errors.
        // [3932-3934] mermaiddehydratelook (EpBatch3Logic.cs, docs/587 EP3 §8.8): look-ats re-enabled / left disabled with switch off / errors.
        // [3935-3937] meteormagnetorphan (EpBatch3Logic.cs, docs/587 EP3 §8.9): fragments destroyed / leaked with switch off / errors.
        // [3938-3940] daycarelatealarm (EpBatch3Logic.cs, docs/587 EP3 §8.10): stale alarms skipped / would throw with switch off / errors.
        // [3941-3943] boxofmysterywoohoo (EpBatch3Logic.cs, docs/587 EP3 §8.11): failed woohoos without roll / rolled after failure with switch off / errors.
        // [3944-3946] bodysculptorweight (EpBatch3Logic.cs, docs/587 EP3 §8.12): weights corrected / mirrored with switch off / errors.
        // [3947-3949] nectarconsignvalue (EpBatch3Logic.cs, docs/587 EP3 §8.13): values re-rolled / minimum with switch off / errors.
        // [3950-3952] straygnometns (EpBatch3Logic.cs, docs/587 EP3 §8.14): runs with right notice / stale notices with switch off / errors.
        // [4036-4039] RouteFixes.cs watchdog: watchdogocean Sims in EA's ocean play loop not route-checked / seen with the switch off; watchdogfailcap rule-49 resets refused after 2 with no successful plan since / seen with the switch off.
        // [4058-4061, 4084-4089] UnseenFallback.cs docs/202 §3.10 (townies only; unseenfbghost and unseenfbnosync default ON since the 2026-11-20 import, the rest per kUnseenFallback*): unseenfbghost holds with a ghost line (4058) / last legs planned after a ghost or
        //   G3 hold (4059) / of those, failed or cut (4060) / G3 recoveries refused, no async start or colour not proven (4061); unseenhouseboatview sightings asked at the shown
        //   spot (4084) / answered otherwise than the hidden-spot rule (4085); unseenfbnosync asked / recovered (4086-4087, refused = asked - recovered);
        //   safespotplanyield (Fixes.cs SafeSpot) yields after a verdict plan / given up after the yield, Sim gone or seen (4088-4089).
        // [1264-1269] boattaximemo (BoatTaxiMemo.cs, docs/851): boat (any Boat subclass) no-path failures recorded / rider routes planned with the boat off / of those, succeeded / stranded boat plans answered / ms of the recorded plans those answers stand for / refused (household, selected, unknown) or errors.
        // [3247-3249] dogswimslots (EpBatch4Logic.cs, docs/587 EP4 §9.1): loops skipped, no free slot / would throw with switch off / errors.
        // [3250-3252] fragmentreconstruct (EpBatch4Logic.cs, docs/587 EP4 §9.2): Target picked first / extra fragment used with switch off / errors.
        // [3253-3255] labobjectpush (EpBatch4Logic.cs, docs/587 EP4 §9.3): lot objects pushed / idle students with switch off / errors.
        // [3256-3258] businessplannerrun (EpBatch4Logic.cs, docs/587 EP4 §9.4): runs fixed / shared roll or pocketing with switch off / errors.
        // [3259-3261] futuredescendantsize0 (EpBatch4Logic.cs, docs/587 EP4 §9.5): unpacks, renames or stuck loops skipped / seen with switch off / errors.
        // [3262-3264] junglegymexitqueue (EpBatch4bLogic.cs, docs/587 EP4 §10.1): stale entries dropped / stale heads with switch off / errors.
        // [3265-3267] wildhorselot (EpBatch4bLogic.cs, docs/587 EP4 §10.2): picks with corrected weights / big parks under-weighted with switch off / errors.
        // [3268-3270] harvesterunripe (EpBatch4bLogic.cs, docs/587 EP4 §10.3): unripe suctions skipped / harvested unripe with switch off / errors.
        // [3271-3273] hottubseatposture (EpBatch4bLogic.cs, docs/587 EP4 §10.4): duplicate inits skipped / duplicate alarms with switch off / errors.
        // [3274-3276] teenpartybreakup (EpBatch4bLogic.cs, docs/587 EP4 §10.5): runs past a missing party / not counted with switch off / errors.
        // [3277-3279] dogswimaroundlist (EpBatch4bLogic.cs, docs/587 EP4 §10.6): dogs put back / left off with switch off / errors.
        // [3280-3282] tutorballoonalarm (EpBatch4bLogic.cs, docs/587 EP4 §10.7): alarms moved to tutoring start / started at creation with switch off / errors.
        // [3283-3285] chemistryvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3286-3288] dartboardvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3289-3291] wardrobewandvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3292-3294] petdroolvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3295-3297] timeportalvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3298-3300] haystackvfx (EpBatch5Logic.cs, docs/587 EP5 §11.1): dropped effects auto-destroyed / dropped with switch off / errors.
        // [3301-3303] hayscattertime (EpBatch5bLogic.cs, docs/587 EP5 §11.2.1): scatter times reset / kept with switch off / errors.
        // [3304-3306] hauntedgnomeinv (EpBatch5bLogic.cs, docs/587 EP5 §11.2.2): inventory gnomes cleaned / kept with switch off / errors.
        // [3307-3309] houdinignomeleak (EpBatch5bLogic.cs, docs/587 EP5 §11.2.3): orphan gnomes destroyed / fallback skipped, no home lot / errors.
        // [3310-3312] showstagefxend (EpBatch5bLogic.cs, docs/587 EP5 §11.2.4): one-shots ended, stale turn-ons skipped, failures fired, effects disposed / show ends dropped with switch off / errors.
        // [3313-3315] soakedpetselfreact (EpBatch5bLogic.cs, docs/587 EP5 §11.2.5): self reactions skipped / shakes with switch off / errors.
        // [3316-3318] tagbagsurfaceleak (EpBatch5bLogic.cs, docs/587 EP5 §11.2.6): surfaces destroyed / leaked with switch off / errors.
        // [3319-3321] equestriantrophyname (EpBatch5bLogic.cs, docs/587 EP5 §11.2.7): horse names restored / rider name kept with switch off / errors.
        // [3322-3324] rubbleuselist (EpBatch5bLogic.cs, docs/587 EP5 §11.2.8): Sims taken off / left on with switch off / errors.
        // [3325-3327] backpacklotleak (EpBatch5bLogic.cs, docs/587 EP5 §11.2.9): lot handlers dropped / left subscribed with switch off / errors.
        // [3328-3330] streetartmasterboost (EpBatch5bLogic.cs, docs/587 EP5 §11.2.10): Master rows boosted / boost missed with switch off / errors.
        // [3331-3333] bubblingspringsreset (EpBatch5bLogic.cs, docs/587 EP5 §11.2.11): broadcasters recreated / left missing with switch off / errors.
        // [3334-3336] floorswitchuselist (EpBatch6Logic.cs, docs/587 EP6 §12.1): Sims taken off / left on with switch off / errors.
        // [3337-3339] donationbuffchance (EpBatch6Logic.cs, docs/587 EP6 §12.2): rolls that changed outcome / rolls with switch off / errors.
        // [3340-3342] vampirefruitsnack (EpBatch6Logic.cs, docs/587 EP6 §12.3): Snacks at the threshold / Sated with switch off / errors.
        // [3343-3345] fallenrockcollected (EpBatch6Logic.cs, docs/587 EP6 §12.4): collected rocks kept / destroyed with switch off / errors.
        // [3346-3348] spellbooksummonload (StoreBatch1Logic.cs, docs/587 store §13.1): Summon spell progress restored on import.
        // [3349-3351] chocfountaingeyser (StoreBatch1Logic.cs, docs/587 store §13.2): old geyser alarms removed on refill.
        // [3352-3354] hypnotrickrelease (StoreBatch1Logic.cs, docs/587 store §13.3): volunteers released when the trick ends.
        // [3355-3357] voodoofairyfadein (StoreBatch1Logic.cs, docs/587 store §13.4): hidden fairies faded in on cleanup.
        // [3358-3360] saunatubclear (StoreBatch1Logic.cs, docs/587 store §13.5): sauna holds cleared when bathing ends.
        // [3361-3363] slotmachinedefs (StoreBatch1Logic.cs, docs/587 store §13.6): shared stakes entries kept.
        // [3364-3366] treewishingwell (StoreBatch1Logic.cs, docs/587 store §13.7): store wishing wells counted.
        // [3367-3369] playpentalkcast (StoreBatch1Logic.cs, docs/587 store §13.8): old talk broadcasters disposed.
        // [3370-3372] ovenmenunull (StoreBatch1Logic.cs, docs/587 store §13.9): null menu lists skipped.
        // [3373-3375] fvstandskillcurve (StoreBatch1Logic.cs, docs/587 store §13.10): stand skill curve rebuilt.
        // [3376-3378] pokerdeadplayer (StoreBatch1Logic.cs, docs/587 store §13.11): gone players unseated.
        // [3379-3381] roulettehackreset (StoreBatch1Logic.cs, docs/587 store §13.12): hacks cleared on reset.
        // [3382-3384] coopeggquality (StoreBatch1Logic.cs, docs/587 store §13.13): egg quality index shifted to the Quality enum.
        // [2570-2588] unseenoutfitdefer (UnseenOutfitDefer.cs, issue #451, docs/586): 1981 instant sets deferred, 1982 of those replacing a waiting one, 1983 applied: Sim seen, 1984 applied: selected / not a townie now, 1985 applied before a delayed set or model, 1986 applied: flush (switch off, not live, travel, save), 1987 dropped: Sim gone, 1988 dropped: EA's own set ran, 1989 dropped: model set, 1990 waiting now, 1991 most waiting, 1992 not deferred: first set after instantiate, 1993 not deferred: delayed swap open, 1994 not deferred: category or not a Sim outfit path, 1995 apply threw, 1996 not deferred: within the 40 m margin, 1997 applied: entered the margin, 1998 worst seen-to-apply ms (an upper bound), 1999 seen applies later than 250 ms.
        // [2700-2701] safespotpool (SafeSpot, docs/74 §13): placement answers in a pool or under the ground skipped / cached start spots skipped.
        // [2702-2703] spotcheck (docs/560 §7): GoHome spot in view -> walk / lot-trip spot in view -> game's own trip.
        // [2453-2454] geniebanish (docs/559 §4): banishes run through the fixed copy / errors. [2455-2457] spacesimpartner (docs/559 §5): partners released / partners left waiting (also off) / errors.
        // [2438-2442] birthroute (BirthRoute.cs, docs/558 §1): birth plans kept uncut / failed hospital births (also off) / home births queued instead / homeless moms sent to a hospital / errors.
        // [2469-2476] birthroute (BirthRoute.cs, docs/558 §1): re-haves deferred / lost births re-armed / stale or duplicate calls dropped / BabyIsComing restored / unseen moms placed at the hospital / watchdogs / homeless after-birth / born after a failure.
        // [2443-2447] putdownplace (PutDownPlace.cs, docs/558 §2): put-down searches failed on routes (also off) / put down in place / children moved to a safe spot / declined / errors.
        // [2415-2416] etderefdiag (ErrorTrapDerefDiag.cs, docs/552 §11, log only, on): etderef: lines written / errors.
        // [2412-2414] cookclicklistener (CookClickListener.cs, docs/546 §17): clicked-object listeners of destroyed servings removed / ObjectDisposed handlers unhooked from the original object / errors.
        // [5124-5127] owresethidden (OverwatchNotice.cs, docs/552 sec 13): Overwatch resets re-placed out of a hidden/closed room after the reset (backstop) / still bad after EA's placement / errors / landing predicted bad with the switch off.
        // [5140-5141] owresethidden: Overwatch reset destinations replaced before the reset (prevented) / hiddenroomnpc daily tries restarted for an Overwatch re-trap (HiddenRoom.cs).
        // [4909-4919] farsimnraas (FarSimNraas.cs, FS-14 of docs/340): NRaas StoryProgression loaded / its manager types found / wakes before a household add / remove / job join / job leave / age-up / touches with the switch off / must be 0: ownerConflict, errors / compat stand-downs.
        // [5300-5309] farsimring (FarSimRing.cs, FS-11 of docs/340): near scans / ring go-lives / jumps / late on screen (0) / budget over (0) / parks deferred by the go-far budget / grid entries / farsimplace moves / moves refused / flap since start (0).
        // [5540-5559] farsimt4 (FarSimT4.cs, FS-16 of docs/340, pending RX-9 sign-off): held now / demotes / rebuilds / wakes before a career level change, a due alarm, a story entry, approach, flush, scope or age / P4 built by another path / must be 0: conflict, left at save, errors, off home lot / demotes refused / of them player scope / fallback rebuilds / save flushes.
        // [5450-5461] farsimprebuild / farsimloadbatch / farsimvisitlive (FarSimVisit.cs, FS-12 of docs/340): prebuilds / outfits built ahead / budgeted restores found prebuilt / not prebuilt / load windows / Sims armed at a load / parks inside a load window / visit go-lives requested / held back (cap or owned lot) / visit pushes EA queued / pushes refused / player Sims reached at a push (must be 0).
        // [5320-5329] far-Sim correctness checks (FarSimCorrect.cs, FS-10 of docs/340, harness only): forced go-fars / forced refused / line checks passed / failed / test alarms fired / of those with the owner still parked (must be 0) / spare.
        // [5211-5219] far-Sim observation hooks and drift live (FarSimLive.cs, FS-9 of docs/340): observation requests queued / observed go-lives requested / travel flushes / motive phases written at a park / drift pairs written / drift pairs skipped, a side in scope (EP7) / drift cut to keep the state / must be 0: driftHousehold, errors and dropped requests.
        // [5200-5210] farhold Sim hold (FarHoldSims.cs, FS-8 of docs/340): holds / refused player / refused off / wakes before a Sim alarm / a description alarm / a level change / on a push / must be 0: late fires, errors / walk nodes / held now.
        // [5170-5179] farsimt3 park point (FarSimPark.cs, FS-7 of docs/340): parked now / parks / would park, hold refused (T4 gate) / park-point waits / goFarAborted / go-lives at the resume / goLiveFallback / must be 0: goLiveReset, GF6, wake timeouts / restore check failures / foreign wakes.
        // [5160-5169] farsimt3 (FarSimOwn.cs, FS-6 of docs/340): owned now / claims / releases / second claims (0) / household owned (0) / foreign releases refused (0) / half built (0) / dwell restarts / clamp events / T2 hand-off tier Sims at the last pass.
        // [5150-5157] farsimoneinst (FarInst.cs, FS-5 of docs/340): answered with the first build's Sim / beside a build (off) / queue answered / queue refused household / household left to EA / failed builds / EA path beside a build / builds in progress.
        // [6247-6248] far-first gate (FarTake.cs UhGate, docs/410 S1): index of the first input off (0 = open) / clouding takes kept held through save and travel flushes (unloaddesimfarsave, docs/410 S2).
        // [2387-2390] hiddenroomspawn (HiddenRoomSpawn.cs, docs/552): reset fallbacks re-picked / corner spots re-picked / created service NPCs moved / errors.
        // [2400-2404] party fixes (PartyFixes.cs, docs/554; 2398-2399 unused): partyoutcome lame restored / guest tier changed / errors; partymotive motives removed / errors.
        // [2391-2397] aptleave (AptLeave.cs, docs/553): apartment room-change calls skipped (not leaving) / run with the switch on / seen (any state) / errors / deferred party removals applied at the real lot exit / deferrals dropped (back in the apartment) / household skips (of 2391).
        // [2379-2383] hiddenroomnpc (HiddenRoom.cs, docs/552): trapped NPCs moved out (first try) / second tries (sent home) / household Sims seen trapped (log only) / NPCs left after two tries / errors.
        // [2300-2303] casexitsweep (CasExitSweep.cs): detached live entries at CAS exit (also off) / cleaned / skipped parented / errors.
        // [2284-2286] caspuckevents (CasPuckLeak.cs): CASPuck disposed with its dashboard handler attached (also off) / handlers removed / errors.
        // [2293-2295] famcursorleak (CasPuckLeak.cs): family-screen drag cursor windows at Unload (also off) / disposed / errors.
        // [2296-2298] compositorghost (CompositorLeak.cs): ghost controller entries after Unload (also off) / removed / left or errors; [2299] live orphan windows disposed.
        // [2281-2283] filtergridleak (FilterGridLeak.cs): filter grids at Buy/Build Unload (also off) / DisposeOnDetach restored / errors.
        // [2278-2280] moodpending (MoodPending.cs): ChangeMoodValue on a pending buff (also off) / mood moves skipped / errors.
        // [2272-2277] buyclearrecycle / buygridsweep (BuyCellRecycle.cs): cells at ShowCatalogGrid(false) (also off) / cached / errors / icons in other grids at Dispose (also off) / disposed / errors.
        // [3394-3397] megaphonerun (WalkStyleLeak77.cs, docs/608 §2): WakeWithMegaphone Run requests moved to the RouteAway / released (no route-away) / left with the switch off / errors.
        // [3398-3401] dragoncurserun (WalkStyleLeak77.cs, docs/608 §3): Phantasmal Curse Run requests moved to the RouteAway / released / left with the switch off / errors.
        // [3402-3404] vhomewalk (WalkStyleLeak77.cs + RouteFixes.cs VirtualHomeHook, docs/608 §4): GoToVirtualHomeInternal walk-style requests released / left with the switch off / errors.
        // [3405-3410] speedskiplevel / speedskipnoactor (GameSpeed78.cs, docs/609 §2-3): Skip fallbacks given level 1 / level 3 for Normal (off) / errors; no-actor Skips run as Normal / time frozen (off) / errors.
        // [3411-3413] speedrecalclock (GameSpeed78.cs, docs/609 §4): recalculations kept the lock / lock cleared (off) / errors.
        // [3414-3416] speedlockowner (GameSpeed78.cs, docs/609 §5): build/buy exit unlocks skipped (lock not ours) / another holder released (off) / errors.
        // [3417-3420] alarmzeroperiod (GameSpeed78.cs, docs/609 §6): periods <= 0 as 1 tick / catch-ups by one division / repeating timers checked / errors.
        // [3476-3478] spoilbroadcast (Scan85.cs, docs/615 §1): broadcasters disposed / leaked (off) / errors.
        // [3479-3481] weatherstonerelisten (Scan85.cs, docs/615 §2): stale listeners removed / stacked (off) / errors.
        // [3482-3484] birthdayagerecord (Scan85.cs, docs/615 §3): age-ups with listener kept / dropped (off) / errors.
        // [3421-3423] heartbrokenbcast (GameSpeed78.cs, docs/609 §7): replaced heartbroken broadcasters disposed / left registered (off) / errors.
        // [3453-3456] rhexitunseen (StuckJobs83.cs, docs/613 §2): exit waits skipped / unseen NPC waits (off) / household or seen kept / errors.
        // [3457-3460] tipsnpcend (StuckJobs83.cs, docs/613 §3): tips loops ended at low-LOD cap / past cap (off) / past cap household or seen kept / errors.
        // [3461-3463] barputdownwait (Scan84.cs, docs/614 §1): finished inline / hangs entered (off) / errors.
        // [3464-3466] putdownsurfaceuse (Scan84.cs, docs/614 §2): releases / leaks (off) / errors.
        // [3467-3469] swiperestore (Scan84.cs, docs/614 §3): restores / lost (off) / errors.
        // [3470-3472] unicornspawnfail (Scan84.cs, docs/614 §4): failed spawns ended / left invisible (off) / errors.
        // [3473-3475] datadiscputback (Scan84.cs, docs/614 §5): discs put back / lost (put-back refused) / errors.
        // [3424-3429] spawnerskip (SpawnerMapTag79.cs, docs/610 §2): spawns ended without search / armed full searches / streaks armed / errors / spawner searches / spawns placed by search.
        // [3430-3434] maptagtaskalive (SpawnerMapTag79.cs, docs/610 §3): visibility restarts / visibility ends (off) / controller restarts / controller ends (off) / errors.
        // [3435-3438] lotmgrcallbacks (LotCallbacks80.cs, docs/611 §2): stacked copies removed at PreWorldLoad / stacked copies seen (off) / copies removed at Shutdown / errors.
        // [3439-3441] fireplaceherb (LotCallbacks80.cs, docs/611 §3): burning herbs removed before a new one / left (off) / errors.
        // [3442-3445] rummagebcast (LotCallbacks80.cs, docs/611 §4): disposed at Cleanup / stale disposed at create / left (off) / errors.
        // [3446-3449] stairwaitend (StairDup82.cs, docs/612 §2): stair waits ended at 30 sim-min / past deadline (off) / past deadline household kept / errors.
        // [3450-3452] simdisposelink (StairDup82.cs, docs/612 §3): links kept / unbound disposes (off) / errors.
        // [2269-2271] buycellrecycle (BuyCellRecycle.cs): Buy catalog cells dropped by AddGridItem (also off) / returned to a cache / errors.
        // [2793-2796] detailprioexact (DetailPrioExact.cs, docs/605 §3): exact answers / EA's body (null list or description, error) / check mismatches / errors.
        // [3388-3390] tspawninvdup (TreasureSpawn74.cs, docs/607 §2): extra treasure add-to-inventory subscriptions removed / seen with the switch off / errors.
        // [3394-3397] megaphonerun (WalkStyleLeak77.cs, docs/608 §2): WakeWithMegaphone Run requests moved to the RouteAway / released (no route-away) / left with the switch off / errors.
        // [3398-3401] dragoncurserun (WalkStyleLeak77.cs, docs/608 §3): Phantasmal Curse Run requests moved to the RouteAway / released / left with the switch off / errors.
        // [3402-3404] vhomewalk (WalkStyleLeak77.cs + RouteFixes.cs VirtualHomeHook, docs/608 §4): GoToVirtualHomeInternal walk-style requests released / left with the switch off / errors.
        // [3405-3410] speedskiplevel / speedskipnoactor (GameSpeed78.cs, docs/609 §2-3): Skip fallbacks given level 1 / level 3 for Normal (off) / errors; no-actor Skips run as Normal / time frozen (off) / errors.
        // [3411-3413] speedrecalclock (GameSpeed78.cs, docs/609 §4): recalculations kept the lock / lock cleared (off) / errors.
        // [3414-3416] speedlockowner (GameSpeed78.cs, docs/609 §5): build/buy exit unlocks skipped (lock not ours) / another holder released (off) / errors.
        // [3417-3420] alarmzeroperiod (GameSpeed78.cs, docs/609 §6): periods <= 0 as 1 tick / catch-ups by one division / repeating timers checked / errors.
        // [3421-3423] heartbrokenbcast (GameSpeed78.cs, docs/609 §7): replaced heartbroken broadcasters disposed / left registered (off) / errors.
        // [3424-3429] spawnerskip (SpawnerMapTag79.cs, docs/610 §2): spawns ended without search / armed full searches / streaks armed / errors / spawner searches / spawns placed by search.
        // [3430-3434] maptagtaskalive (SpawnerMapTag79.cs, docs/610 §3): visibility restarts / visibility ends (off) / controller restarts / controller ends (off) / errors.
        // [3435-3438] lotmgrcallbacks (LotCallbacks80.cs, docs/611 §2): stacked copies removed at PreWorldLoad / stacked copies seen (off) / copies removed at Shutdown / errors.
        // [3439-3441] fireplaceherb (LotCallbacks80.cs, docs/611 §3): burning herbs removed before a new one / left (off) / errors.
        // [3442-3445] rummagebcast (LotCallbacks80.cs, docs/611 §4): disposed at Cleanup / stale disposed at create / left (off) / errors.
        // [3446-3449] stairwaitend (StairDup82.cs, docs/612 §2): stair waits ended at 30 sim-min / past deadline (off) / past deadline household kept / errors.
        // [3450-3452] simdisposelink (StairDup82.cs, docs/612 §3): links kept / unbound disposes (off) / errors.
        // [3453-3456] rhexitunseen (StuckJobs83.cs, docs/613 §2): exit waits skipped / unseen NPC waits (off) / household or seen kept / errors.
        // [3580-3583] routefailprobe (RhEntry627.cs, docs/627 §2): probe plans tagged / counted as the Sim's (off) / errors / spare.
        // [3584-3587] rhentryrelax (RhEntry627.cs, docs/627 §4): unseen arrivals / kept EA / beforeEntering refused / errors.
        // [3588-3592] rhentryrelaxnear (RhEntry627.cs, docs/627 §4): alternate-slot entries / no slot or plan failed / on screen at action / entry refused / errors. [3593-3599] spare.
        // [3660-3664] playerfirst (Responsive631.cs, docs/631 §2): marks honoured / not honoured / replays first / player routes, switch off / errors. [3665-3669] spare.
        // [3670-3672] zoomtier (Responsive631.cs, docs/631 §3): tier-2 lifted by zoom / would lift, switch off / errors. [3673-3689] spare.
        // [3457-3460] tipsnpcend (StuckJobs83.cs, docs/613 §3): tips loops ended at low-LOD cap / past cap (off) / past cap household or seen kept / errors.
        // [3461-3463] barputdownwait (Scan84.cs, docs/614 §1): finished inline / hangs entered (off) / errors.
        // [3464-3466] putdownsurfaceuse (Scan84.cs, docs/614 §2): releases / leaks (off) / errors.
        // [3467-3469] swiperestore (Scan84.cs, docs/614 §3): restores / lost (off) / errors.
        // [3470-3472] unicornspawnfail (Scan84.cs, docs/614 §4): failed spawns ended / left invisible (off) / errors.
        // [3473-3475] datadiscputback (Scan84.cs, docs/614 §5): discs put back / lost (put-back refused) / errors.
        // [3476-3478] spoilbroadcast (Scan85.cs, docs/615 §1): broadcasters disposed / leaked (off) / errors.
        // [3479-3481] weatherstonerelisten (Scan85.cs, docs/615 §2): stale listeners removed / stacked (off) / errors.
        // [3482-3484] birthdayagerecord (Scan85.cs, docs/615 §3): age-ups with listener kept / dropped (off) / errors.
        // [3750-3773] docs/634 families (LoopSkip632.cs), 6 slots each: unseenpianist 3750, unseenmusicwatch 3756, unseenjam 3762, unseenshow 3768: unseen / off-screen tier / out of scope / check mismatches (+4,+5 spare); 3774-3779 spare.
        // [3780-3802] docs/635: unseenservicewait + unseenservice per-reason split (UnseenService88.cs, 3780-3795), spotbusydefer (3800-3802), spotcut (3803-3805); 3796-3799 spare.
        // [3806-3813] spotedgememo (SpotEdgeMemo.cs, docs/636): memo hits / misses / fallbacks / ms saved est / goals learned / check mismatches / seed hits / seed misses / first single try hits; 3815-3819 spare.
        // [3740-3745] bouncerplace (RouteSources.cs, docs/633): loop routes replaced / Run arrivals placed / out of scope / slot seen / errors / check mismatches; 3746-3749 spare.
        // [3700-3708] unseenloopskip (LoopSkip632.cs, docs/632): (b) capped unseen / offscreen, (a) stepped unseen / offscreen, listed out of scope, class not listed, off own task, errors, check mismatches; 3709-3739 spare.
        // [3600-3611] unseenservice (UnseenService88.cs, docs/628): unseen conv/drink/food served / off-screen tier the same / out of scope / precondition kept EA / off-screen re-check refused / RunBehavior false / errors / check mismatches; 3612-3619 spare.
        // [3490-3492] autmetarows (Hitch622.cs, AutShadow.cs AddObj, docs/622 §1): pair rows from the cache / rows computed / check mismatches.
        // [3493-3495] buffremovemerge (Hitch622.cs, Batch589cLogic.cs BBrdHook, docs/622 §2): no-op removes after one lookup / removes to EA's body / errors.
        // [3496-3498] swslots (Hitch622.cs SwOn, docs/622 §3): slot refills / check mismatches / check runs.
        // [3499-3501] stuckwatchscan (RouteFixes.cs StuckWatchdog, docs/622 §4): idle passes on the shared scan / on their own scan (off) / check mismatches.
        // [3502-3504] lifeeventidfirst (Hitch622.cs, docs/622 §5): events returned before AllActors / events to EA's body / errors.
        // [3505-3507] buffsrcempty (Hitch622.cs, MoodDrift.cs MdHook, docs/622 §6): emptied entries dropped / empty entries seen by the check / errors.
        // [3508-3510] buffpausedtimeout (Hitch622.cs, docs/622 §7): re-adds given the tuned timeout / MinValue re-adds (off) / errors.
        // [3511-3513] mooddriftnoalloc (Hitch622.cs, MoodDrift.cs MdHook, docs/622 §8): updates summed without allocation / check mismatches / reserved.
        // [3514-3519] free (docs/622 block).
        // [3520-3524] timeralarmleak (Wishes86.cs, docs/623 §1): alarms removed at leave / left (off) / orphans ended at fire / orphan fires (off) / errors.
        // [3525-3528] wishfeedbackkeep (Wishes86.cs, docs/623 §2): kept after a feedback throw / dropped (off) / broken node throws (EA kept) / errors.
        // [3529-3533] wishsubjectgone (Wishes86.cs, docs/623 §3): notices given / kept nodes filed again / notices lost (off) / kept unfiled (off) / errors.
        // [3620-3638] dormantprobe (DormantProbe.cs, docs/630 §2): plans / starts / pulses of unseen and dormant-candidate Sims and lots, hourly census; 3639-3659 reserved for dormantlots.
        // [3534-3537] wishupdatelost (Wishes86.cs, docs/623 §4): updates kept / lost (off) / loop guard / errors.
        // [3538-3540] socialworkerpromise (Wishes86.cs, docs/623 §5): promised wishes removed / left in slot (off) / errors.
        // [3550-3553] enumcmpnobox (Alloc87Comparers.cs, docs/625 §2): comparers installed / restored / errors / Check answer mismatches.
        // [3554-3558] alarmcmpnobox (Alloc87Comparers.cs, docs/625 §3): installed / restored / mTimers swapped in place / errors / Check answer mismatches.
        // [3485-3489] spotasync (Fixes.cs SpotVerdict, docs/616): checks answered by a job (sync plans avoided) / their wall ms / eligible but planned sync / placements dropped after the wait / shadow mismatches.
        // [3391-3393] sarcmummynpc (TreasureSpawn74.cs, docs/607 §3): tomb mummy descriptions removed from NpcHousehold at sarcophagus cleanup / left with the switch off / errors.
        // [2790-2792] pushwaitskip (PushWait604.cs, docs/604 §2): done Sims EA's double-step wait pass would have skipped / waiting calls on EA's body (switch off) / errors.
        // [2793-2796] detailprioexact (DetailPrio603.cs, docs/605 §3): exact answers / EA's body (null list or description, error) / check mismatches / errors.
        // [2260-2268] dreamrootorphan / blogorphan / dnpupdateguard (WishListenerFixes.cs): root listeners left by a thrown-away test (also off) / removed / errors / blog one-off listeners left (also off) / removed / errors / Update exceptions seen / swallowed / errors.
        // [2254-2259] dnpdisposelistener / seasondup (ListenerFixes.cs): wish managers created (also off) / object listeners moved / errors / duplicate season adds (also off) / skipped / errors.
        // [2251-2253] mooddrift (MoodDrift.cs): Sims whose mood target had drifted off their buffs (also counted off) / mood points corrected / errors.
        // [2245-2250] attractionalarm / uncleguard (RelAlarmGuard.cs): attraction handlers seen / controllers stopped for a removed Sim / errors / uncle checks with a parent with no description (also off) / uncle checks / errors.
        // [2242-2244] sellcursorleak (SellCursorLeak.cs): sell panels closed with drag-cursor windows noted (also with the switch off) / windows disposed / errors.
        // [2239-2241] familyinvghost (FamilyInvGhost.cs): destroyed objects still listed in a family inventory (also with the switch off) / removed / errors.
        // [2235-2238] relremovesafe (RelRemoveSafe.cs): see the file.
        // [2229-2234] genealogycycle / spouseunlink (GenealogyGuard.cs): ancestor repeats skipped / parent loops stopped / Divorce with no spouse / old spouses unlinked / ApplySpouseUpdate calls / errors.
        // [2226-2228] unused: petwishleak (PR #368) dropped at import, duplicate of dnppetkeys (Rodney 2026-11-12).
        // [2223-2225] compositorleak (CompositorLeak.cs): CAS design-tool Unloads with a tool (also with the switch off) / dict entries of its tree unregistered / errors.
        // [2220-2222] casrowleak (CasRowLeak.cs): empty CAS clothing rows CASClothingCategory.AddGridItem left unattached (also with the switch off) / disposed the OnCustomDetach way / errors.
        // [2217-2219] buyiconleak (BuyIconLeak.cs): Buy/Build exits seen / stale custom-control entries removed after BuyController.Dispose / errors.
        // [2092-2093] deadsimhollow (DeadSimCount.cs): destroyed Sims held 6+ sim hours whose own reference fields were cleared / fields cleared.
        // [2106-2107] dnpsubjectcache (DnpSubjectCache.cs): cached descriptions of removed Sims cleared / wish-subject table entries.
        // [2108-2109] hudunsub (HudUnsub.cs): HUD panels whose leftover model handlers were removed at Dispose / handlers not found or errors.
        // [2103-2105] mapviewkeep (MapViewKeep.cs): map filter panels shown again / built by the game / kept panels dropped.
        // [2094-2096] tinyuieventreg (TinyUiEventReg.cs): Tiny UI Fix registry entries of detached windows removed / their handlers removed / entries left.
        // [2097-2099] customctlsweep (CustomCtlSweep.cs): UIManager custom-control wrappers of gone windows removed / not-attached kept / entries left.
        // [2120-2121] exitcbsweep (ExitCbSweep.cs): stale Sim.OnExitReasonsAdded route delegates removed / longest delegate list seen on one Sim before the pass.
        // [2122-2123] dnppetkeys, dnpobjkeys (DnpRemovalKeys.cs): ended Pet/SimOrPet wish nodes dropped from mPotentialRemovalNodes / ended nodes under a destroyed object key dropped.
        // [2739-2741] tpdoorrights (UnseenTeleportGoal.cs, docs/584 §7): lots open by the Sim's own door rights that upstream closes / of those only by household access / closed by a door the Sim cannot pass.
        // [2753-2755] tpaptgoal (UnseenTeleportGoal.cs, docs/584 §8): home apartment / shell goals allowed / refused as tomb or hidden room / refused otherwise (no way out, raised, unknown).
        // [2760-2762] queueproximity (SleepQueue597.cs, docs/597 §2): places by squared distance / places that differ (switch off) / errors.
        // [2763-2765] subroutefail (SleepQueue597b.cs, docs/597 §3): route fails skipped (replacement pushed) / would be skipped (switch off) / errors.
        // [2766-2771] mopunreachable (MopUnreachable.cs, docs/578 §3b): puddles skipped in a run / runs that mopped after a skip / runs ended on an unreachable puddle with others left (switch off) / memo withholds / memo seen with switch off / errors.
        // [2772-2774] petpuddletile (MopUnreachable.cs, docs/578 §3b): hits moved to the puddle used / hits that dried another puddle (switch off) / errors.
        // [876-877] bookhand (BookHand.cs, docs/251): books Book.StopUsingBook left in the hand with no carry machine, seen at an EA put-down that would throw (also with the switch off), moved out of the hand by EA's handler.
        // [758-759] asyncjigsync (AsyncJigSync.cs, RouteBackoff.cs AsyncEligible, docs/240): own plans kept sync while the Sim's interaction holds an unplaced SocialJig / of those with the jig only in the linked interaction.
        // [763-768] autofft2 (AutOffload.cs, docs/208 §9.1): items, A0, A2, A4, A5, exceptions
        // [878-883] autofft2ic (AutOffload.cs, docs/126 §8): items, equal, mismatch, aborts, not compared, exceptions
        // [769-776] autofflot (AutOffload.cs, docs/208 §9.2): items, A0, A2, A4, A5, exceptions, dry checks, dry equal
        // [785-817] G8 search queue wait, manager depth, seen path, household, worker wait, search length (AutLive.cs QueueNote, docs/222 §11.8)
        // [867-870] G8 household part of the seen waits: queue n, ticks, worker n, ticks (AutLive.cs QueueNote, WorkerWait)
        // [898-902] tier-2 H7-H10 (AutShadow.cs, docs/126 §3; autt2drag/autt2cache/autt2tuning/autt2lod): H8 `cache` aborts, H9 `tuning` aborts, H7 drag answers, H10 LOD answers, H10 answers past the game's 60-tick recompute.
        // [938-943] tier-2 P2 (AutShadow.cs, docs/data/tier2-rows35-handoff.md; autt2cewarm/autt2frontdoor/autt2suite): CauseEffect data pre-warm fills (sim thread), CauseEffect worker aborts, front-door answers, front-door aborts, BuyModeSuite answers, BuyModeSuite aborts.
        // [944] tier-2 P3 (AutShadow.cs, autt2callpet): CallPet self Tests run on the worker with the shared mSimPickerList put back.
        // [950]-[952] boatreplanlog gangway fixups (HitchCause.cs, docs/247 §13.3 R1): lines, ms with the Sim unseen, ms not unseen.
        // [903-927] autt2l0 (AutLocalProbe.cs, docs/data/tier2-local-phase-handoff.md L0): local-phase searches, us and pairs by actor class (household, seen, unseen), side entries, no-local floor, unseen B8 reasons, span ms, nested, exceptions
        // [892-897] dancefloorlistdiag (DanceFloorDiag.cs, docs/253 §7): FindAndRouteOntoADanceFloorWithFollower calls, returns, "Collection was modified" throws (all three also with the switch off), route steps checked, steps with a mismatch, of those with the list freed.
        // [928-929] dancefloorlistguard (DanceFloorDiag.cs, docs/253 §11): guarded FindAndRouteOntoADanceFloorWithFollower calls, list changes the snapshot loop got past (EA's next MoveNext would have thrown).
        // [871] watchdoglockskip (RouteFixes.cs CheckIdle, docs/250 §7.4): idle checks skipped while a route job held +0x918 (wdLockSkip)
        // [872-875] watchdogasync A1 (RouteFixes.cs CheckIdle, RouteBackoff.cs OwnerTaskSlot, docs/250 §7.1): own STARTs sent, started by
        // ts3native, refused before sending (A1 on, Sim eligible, ts3native would not start it), sim ticks the A1 checks took
        // [930-932] watchdogasync: A1 verdicts dropped as stale (H4Core.WdFresh), shadow sync re-checks run, shadow verdicts that differ
        // [969-984] replanlog (ReplanLog.cs, docs/261 §6 L1, ts3native [RouteAsync] ReplanLog=1): own Replans and ms, calls and ms
        // per scope (household, selected, seenNpc, unseen, unknown), bursts, call lines, lines dropped, would start but Kinds
        // [1923-1925] gohomespot2 (GhSecondSpot, docs/802): second SafeSpot searches from the mailbox / front door / spots found / ms spent
        // [1069-1072] hoursmemo exactness (ScriptHotSpots.cs, docs/276 §1.3): hits verified (hoursmemoverify), bar hits with the live
        // bachelor-party check, misses because the lot's venue key changed within the tick, answers not kept (not the bar formula)
        // [1073-1084] hhsearchprobe (HhSearchProbe.cs, HhSearchRec in AutLocalProbeCore.cs, docs/276 §2.3 A): household searches,
        // local, pushed, no pick, not pushed under a user / autonomous head, same pick again, short gap, no-push runs, Sims, max per Sim, exceptions
        // [1135-1138] burnttilefloor (BurntTileFloor.cs, docs/277 §4.1): burnt tiles left out (no floor), lists that lost one, lists left empty, errors
        // [1115-1134] hhsearchprobe docs/277 §5: scope, why enqueued (immediate ok/fail, empty <5/5-10/10-60/>60 sim-min, none), gap ms bins, no pick after >60, L0 pairs, active lot, pets
        // [1158-1181] autt2local (AutShadowLocal.cs, docs/276 rank 5 piece 3): post gate codes, posts refused by the session, reference /
        // worker runs done, worker results dropped, pairs walked / dup / lpcap / skip / pass / fail / abort / exc, H8 local no-op / abort, sim-thread exc, reference pairs
        // [1182-1184] autt2local piece 4 (AutShadowLocal.cs LocalRows): local target object rows added, requests capped at 256, most rows in one request
        // [1185-1199] autt2local piece 5 (AutShadowLocal.cs LocalCompare): A0..A5 by walk index, walk-order misses, game report (pairs, bit-equal,
        // Test agree, top 1 valid / agree), game C2 order misses, game-only pairs, game records capped
        // [6036-6038] readyowndone (RouteBackoff.cs AsyncWait, docs/664): JOBBUSY op 3 asks / not busy (READY polled) / busy (poll skipped). [6039] spare.
        // [1270-1291] jobyieldroad / jobyieldroadow / jobyieldspawn / jobyieldready / jobyieldfp (JobYieldRoad.cs, RouteBackoff.cs AsyncWait, docs/800): step-aside asks, sleeps, ms slept and cars / objects gone per site
        // [1057] householdtoo (PlayerSims.cs HouseholdExempt, docs/271, ts3native [Experimental] HouseholdToo=1): household, selected or
        // unknown-scope asks the flag let through to a realistic-only path (worker answers, exact go-live); 0 with the flag off
        // [1230-1240] envlistmemoapply / envlistmemoverify (EnvBcProbes.cs EnvListApply, docs/274 §9): scans tried, memo reuse, live listed,
        // game's call (actor / other Sim out of scope, not indoor, seq overflow), errors, verify checks, differences, reorder-only differences
        // [4017-4029] EaBugs500.cs (docs/500): playpenflags marks cleared after an aborted run / left set (off) / errors; voodoobindwait sleeping-target waits ended on cancel or gone / waits on EA's body (off) / errors; saunawoohoopreg pregnant targets refused / offered (off) / unused; lotentrypet caches left unvalidated after a non-human's failed plan / validated (off) / errors / lots unvalidated at world load.
        // [4030-4035] EaBugs500b.cs (docs/500 §6): horselotentry doomed horse door plans skipped / seen (off) / mispredicted (off arm) / errors / ms in PlanRouteIntoLot off arm / on arm.
        // [1376-1377] bouncermemo (RouteSources.cs, docs/801): townie bouncer WatchDoor loops skipped / routed
        // [1370-1373] festivalhidden (FestivalHidden.cs, docs/856): see the list there.
        // [1500-1507] commodmapfast / commodmapshadow (CommodMapFast.cs, docs/313): see the list there.
        // [1328-1344] spawnfix / spawnoffworld (SpawnFix.cs, docs/857): see the list there.
        // [1301-1327] unseentraffic (1301-1315) + npccarexit (1316-1327) (UnseenTraffic.cs, docs/855): see the list there.
        // [1292-1300] trip arrivals (Fixes.cs, docs/804): visitarrive [1292] visits that arrived after the shortcut without a route;
        // visitonlot [1293] townie visits that started on the lot and arrived without the door route; gohomeshell [1294] apartment
        // homes asked, [1295] placed inside, [1296] walked (EA's trip), split [1297] near or no room point, [1298] no safe spot,
        // [1299] spot on another floor or lot, [1300] spot in view
        // [1482-1491] unseenoutfitnospin (UnseenOutfitNoSpin.cs, docs/809): 1482 spin changes taken, 1483-1489 refused by reason (helper started or
        // active, no change, posture / age / animation, form / ghost / age test / no stored outfit, category not safe, pending / open / fresh,
        // seen or near), 1490 taken whose set then ran at once, 1491 checks that threw
        // [1400-1420] stagedarrival (TripStage.cs, docs/805): see the list there; [1421-1430] icecreamdirect (IceCreamDirect.cs);
        // [1431-1440] nearvenue (NearVenue.cs): see the lists there
        // [1456-1470] unseenlanesnap (LaneSnap.cs, docs/807): see the list there; [1471-1475] unseenlegsnap (RouteSources.cs LegSnap)
        // [1441-1455] rabbitholedirect [1441-1452] and rhoutside [1453-1455] (RabbitHoleDirect.cs, docs/806): see the lists there
        // [1476-1481] SafeSpot repeat-search counters and safespotdedupe (Fixes.cs SafeSpot, docs/808)
        // [1585-1586] modquitguard (CompatResolve.cs CrQg0, docs/328 §7.5): mod world-quit handler exceptions caught / seen with the switch off.
        // [1587-1588] unseenfbgohere (UnseenFallbackFinish.cs UfTripOk, docs/328 §7.5): GoHere trip eligible for the unseen fallback, pre / finish.
        // [1589] compat precedence store targets not loaded at world load (CompatResolve.cs CompatPrecedenceLog, docs/328 §7.5).
        // [1508-1517] fglinbound (FglInBound.cs, docs/682 §9): indoors stages by our path / ts3native [FglInside] not answering / found / no indoor spot /
        // household or unknown Sim / shadow compares / shadow different (must stay 0) / errors / our ms / EA's stage ms in shadow.
        // [1543-1584] our loop cost (docs/330): deadrefsweep / deadrefcadence (DeadRefs.cs) and viewerpushdelta (UnseenViewers.cs): see the lists there
        // [1671-1698] deadrefdelta / deadrefslimuse / deadrefdeltaverify (DeadRefsDelta.cs, docs/336): see the list there
        // [1707-1714] deadrefslimuse pins (DeadRefsPin.cs), [1715-1726] deadrefperlot (DeadRefsPerLot.cs), docs/336 §9
        // [1744-1757] deadrefdescrev (DeadRefsDescRev.cs, docs/333 LC-7): see the list there
        // [1899-1922] simdescindex (SimDescIndex.cs, docs/359): see the list there
        // [1518-1529] docs/321 lane 0 / H1 / H3 table fill (Caps.cs, always on): AutShadow requests capped / by objects / by pairs /
        // most objects / most pairs; NearVenue groups over 32 / most open lots; spawnerskip hw / clears; backoff hw / clears; cookclick hw.
        // [1658-1661] deadrefexact (DeadRefs.cs, docs/334): partitions, objects in the last one, shared event lists, re-reads; [1669-1670] deadrefexactverify lists compared / differed
        // [1662-1668] viewerridehooks (docs/335, UnseenViewers.cs): see the list there
        // [4870-4879] farobjapply, FO-7 apply at promote (FarApply.cs, docs/358 section 12); list in that file
        // [5192-5199] far-object save flush, sidecar block, history ring, farobjlotshadow (FarSidecar.cs, docs/358 section 10, FO-5); list in that file
        // [5180-5191] farobjlot, FarParked (FarObj.cs, docs/358 §9, FO-4); list in that file
        // [1834-1897] far features (docs/358): [1834-1847] farhold (FarHold.cs), [1848-1855] farhub (FarHub.cs), [1856-1897] farobj FarLight (FarObj.cs); lists in those files
        // One size for every slot a fix may take (maintainer slots below 2000, contributor ranges up to 3999 since 2026-11-17, then
        // the contributor block 4000-4199, docs/registry.md), so a new fix never needs the array resized by hand.
        // [4352-4363] ladderfootshoo (LadderFoot.cs, docs/183 §9): scans of a lot's level links for a cross-level no-path plan / plans whose needed link is closed by
        // standing Sims / would ask them, off / exempt (household planner without ladderfootshoohh) / Sims asked to step away / Sims not asked (the game's push rules,
        // or household without its switch) / waits of the planner / second plan succeeded / gave up (timeout, cancel, nobody askable, second plan failed) / asked but
        // not waited for (not the Sim's own task) / a later plan of such a Sim succeeded within 60 sim-minutes / errors. Same slots as the contributor's combo branch
        // (4200-4239 and 4340-4351 used by the sweep5 import, 4240-4339 left free; the contributor ranges up to 4089 are full).
        // [4300-4319] standwaitfix (StandWait.cs, docs/686; 4290-4299 left for a parallel branch): obstacle stand-and-waits / blocked cycles (replan failed, the game's
        // early return) / waits with blocked cycles / of them ran to the game's timeout / yields (on) / would yield (off) / push cycles / Sims pushed / would push (off) /
        // mutual cycles / pushes withheld (outranked) / plans without people / passes / would pass (off) / exempt cycles (household without standwaitfixhh) /
        // waits resolved by the fix / their timeout cycles left (upper bound of cycles saved) / errors / longest blocked run (gauge) / lines written.
        // [4364-4389] sharelanes / laddershare / simpass / angleentry (ShareLanes.cs, docs/686 §8): lane locks the game refused on stairs, doors, gates and ladders / of them
        // by the direction test only / shared / errors (all four) / would share, off / exempt (household without its switch) / lane waits begun / of them household /
        // tenths of sim-minutes waited / of them household / waits given up / stand-and-wait at a portal closed by standing Sims: passed / would / locked without
        // people too / ladder line skipped / would / exempt / simpass at the obstacle event / at the wait / would / exempt / kept (an object, or a Sim at the route's
        // end) / angleentry stairs / ladder / would / kept (exempt, or the approach plan failed).
        // [4390-4397] spiralshare (ShareLanes.cs, docs/686 §8): lane locks the game refused on spiral stairs / of them by the direction test only / shared / would
        // share, off / exempt (household without its switch) / the staircase's line skipped / would (somebody in the line), off / exempt.
        // [4414-4429] blockeduse (BlockedUse.cs, docs/686 §10): failed plans to an object's slots in DoRoute / would handle, off / exempt (household without
        // blockedusehh) / walked up to the object first / last stretch walked through objects (clip) / Sim put on the slot (snap in) / put back where it came from
        // (snap out) / walked out by itself / not this kind (a Sim blocks, portal locked, pet, object kind) / kept: object out of reach / kept: no slot in range /
        // walk up stopped / errors / clip walk stopped / snap out to a found spot / kept: cooling down.
        // [4620-4639] docs/656 (pets; moved from the combo branch's 4074-4089, which upstream uses): [4620-4621] petstartleskip (PetStartleSkip.cs, §8.1): NPC pets recorded after a PortalLocked startle flee route / startles skipped; [4622-4623] petlonghome (PetLongHome.cs, §8.2): unseen NPC pets / horses placed on the lot of a long GoHome / GoToLot walk / refused (seen, lot seen, no spot, lot kind); [4624] exempt (household, selected, unknown scope) and [4625] errors, shared by petstartleskip and petlonghome; [4626-4630] wildlotskip (WildLotSkip.cs, §8.3): wild horse / NPC animal (animal, lot) pairs remembered after a PortalLocked or NoPath GoToLot / picks drawn again without them / every weighted lot remembered (EA's pick kept) / long GoToLot walks cancelled / exempt or errors.
        // [4170-4180, 4196-4198] docs/656 (pets): [4170-4173] petarrivepoint (PetArrivePoint.cs, §4.1): inside front-door points skipped for NPC animals the door refuses / of those on a lot not validated yet / exempt / errors; [4174-4177] strayleave (StrayLeave.cs, §4.2): strays sent home / seen without the StrayPet buff / exempt / errors; [4178] petlonghome no-spot memo searches saved, [4179-4180] petlongvisit placed / refused (PetLongHome.cs, §4.3); [4196-4198] petlonghome herd spot share: shared / waited / no-spot not noted (§4.5). 4181-4195 are left to unseenboatwide (another PR).
        // [4662-4665] spotwaitattr (SpotWaitAttr.cs, docs/641): kind-2 lot-edge check waits >= 250 ms / frame-bound (one poll >= 80 % of the wait) / job-bound / frame-bound ms.
        // [4270-4279] actdelay (ActDelay.cs, docs/684): instances that acted / of them over kActDelayLogMs / ended without acting /
        // left the queue before Run / dropped (table full or stale) / errors / lines written / plans inside records / summed queued -> act ms / longest queued -> act ms.
        // [4280-4289] actdelay overlays (ActDelay.cs, docs/684 §8): outfit waits that slept / their summed ms / longest ms / of them household or selected /
        // instances with a sync wait / their summed sync ms / instances whose Run began in a vehicle / inside a rabbit hole / long outfit waits with the Sim on screen / long outfit waits.
        // [1943-1945] minirelset (AlgoSweep665.cs, docs/665 §3.1): GetMiniRelationships calls answered by the O(n) path / calls to EA's body while on / errors.
        // [1946-1949] docs/662 stutter sweep (StutterSweep.cs): [1946] stucktaskflag: other tasks' plans inside a stuck check's window (the old flag marked them);
        //   watchdogbusydefer: [1947] refused A1 STARTs seen, [1948] checks deferred, [1949] deferral cap reached (planned sync as before).
        // [8130-8135] imageshaasync (AutShadow.cs ModuleCheck, docs/712; 8136-8139 spare): module hashes queued on the ts3native worker / sweeps that waited for them / finished async / gave up after 30 s (MVID gate) / ms the hashes took / switch on but ts3native has no ImageShaAsync (hashed on the sim thread)
        // [1950-1951] safespotnospot (Fixes.cs SafeSpotBody, the s152-s189 runs): fresh searches skipped by the no-spot memo / failed fresh searches remembered.
        // [4462-4469] makebedboth (MakeBedBoth.cs, docs/686 §13): Make Bed runs on a bed with exactly one unmade free half / second half made from the first
        // [8110-8116] frontdoornull (FrontDoorNull.cs, docs/698; 8117-8129 spare): nulls cached / answered by EA's flag on a cached lot / would cache (off) / gate lots left to EA / household lots without frontdoornullhh / errors / lines
        // [4220-4239] docs/661 (lot gameplay): [4220-4229] visitwalkfinish VwfPass reasons (UnseenVisitTrip.cs / LotGameplayCore.cs, §4): walkers past the mark / not routing / resort or dive lot / pets / group / other lot refusal / not unseen / near viewers / asked, still walking / dropped; [4230-4232] barcloseorphan (BarCloseOrphan.cs, §3.1): NPC pushes skipped in open hours / exempt let through / errors; [4236-4239] venueintensity (VenueIntensity.cs, §3.2): venue types logged / NPC calls swapped / exempt calls that would swap / errors (4233-4235 left for another branch)
        // [4200-4219] docs/658 (CAS audit fixes): [4200-4203] caspropagateoutfits (CasPropagate.cs, §6.1): outfits EA dropped for age / gender / current index realigned / CareerOutfitIndex realigned / errors; [4204-4206] caspropagateextra (§6.2): outfits rebuilt / left (age / gender) / errors; [4207-4209] casdefaultskin (CasDefaultSkin.cs, §6.3): LoadDB runs / default changed / errors; [4210-4212] casoccultlog (CasOccultLog.cs, §6.4): occult change exceptions / werewolf age rebuilds that threw / errors; [4213-4214] castintreset (CasTintReset.cs, §6.6): stale HighlightIndex cleared / errors; [4215-4217] elevatorlightrig (ElevatorLightRig.cs, §7.1): rigs cleared / seen with the switch off / errors; [4218-4219] optionsnoopapply (OptionsNoopApply.cs, §7.3): no-op graphics sets found (skipped with the switch on) / errors.
        // side / closed half made from the other side (first make) / kept: the half can be reached / kept: no side to make it from / errors / would (off,
        // or household without makebedbothhh) / run ended early, flags put back.
        // [4340-4351] standwaitlocked (StandWaitLocked.cs, docs/686 §7; 4330-4339 left free): blocked stand-and-wait cycles whose plan failed on a
        // locked destination portal / waits with one / of the cycles privacy-locked for the Sim / waits with one / waits ended by the fix (on) / would end (off) /
        // exempt waits (household without standwaitlockedhh) / waits at another lock (kept) / timeout cycles left of the ended waits / privacy waits that ran to
        // the timeout / privacy waits whose lock ended while the Sim waited / errors.
        // [4398-4413] clipwait (ClipWait.cs, docs/686 §9): waits that reached the grace with a Sim or pet in the way / walked through / destination accepted (a floor
        // spot, or an object's spot taken by a Sim not using it) / errors / would, off / exempt (household without its switch) / kept: object in the way / Sim at the
        // object in use / social / player Go Here / plan fails without people too / destination-obstructed waits begun / tenths of sim-minutes stood in them / of
        // them ended as route failed / destination events let through after a walk / walks by household or selected Sims.
        // [4430-4445] petrelax (PetRelax.cs, docs/686 §11): walked through at the obstacle event / at the obstacle wait / stand-and-waits ended before the clipwait
        // grace / destination accepted / routes given the pass through lying pets' floor jigs / pets walked off a lane end before lying down / errors / would,
        // off / exempt (household without its switch) / kept: horse, foal or deer / object in the way / route's end (in use, social, player Go Here) / no free
        // spot for the lie-down / autonomous floor lie-downs seen / of them at a portal lane end / acts with a household Sim or pet.
        // [4446-4461] reachuse (ReachUse.cs, docs/686 §12): failed point plans of a reach-kind interaction in DoRoute / would handle, off / exempt (household
        // without reachusehh) / done from range: fire / floor (puddle, burnt tile) / small thing picked up or cleaned away / plant / of them without a walk /
        // slot chores given to blockeduse's rules / kept: nothing in reach / kept: other level or lot / kept: wall between / walk stopped / errors / kept:
        // cooling down / other failed point plans (not a reach kind, not to the target, a Sim blocks, portal locked, pet).
        // [4470-4493] objshare (ObjShare.cs, docs/686 §14): linewait: line waits from half a sim-minute / tenths of sim-minutes / timed out / cancelled;
        // rabbit hole enter-slot waits / tenths / timed out (15 sim-min) / cancelled; errors; rhshare: walked to a held slot / would (off) / exempt / kept
        // (holder out of scope, horse, rider, carrier) / left the wait on a cancel / dead reservations removed; servingshare: runs at a busy platter / lines
        // skipped / took with another Sim / would / exempt / kept (a Sim out of scope there) / last serving refused; linewait: line full / shorter waits.
        // [4494-4509] showershare (ShowerShare.cs, docs/686 §15): showertogether: joined a partner in a shower / would (off) / exempt / kept: not romantic
        // or disliked / kept: a teen or child / kept: other (several Sims, not showering, a third Sim) / exits held for the partner's; errors;
        // showerpee: bladders refilled in a shower / showers queued at the last warning / failures replaced by a shower / kept: no usable shower /
        // would / exempt / given back to the game (the shower never began); showertogether: joined in an all-in-one bathroom.
        // [4510-4525] viewlenient (ViewLenient.cs, docs/686 §16): failed plans of a view-kind interaction in DoRoute / would handle, off / exempt (household
        // without viewlenienthh) / handled, by kind: contemplate / art (ViewObjects) / performer / tv / stars / by outcome: stayed in place / walked to the
        // nearest place with a view / quiet ends (no balloon) / kept as the game has it (aborted plan, slot route, a route with no balloon, pet, another
        // walk) / walk stopped or ended with no view / errors / quiet ends while cooling down / tries after a walk (failed replan).
        // [4526-4537] socialreach (SocialReach.cs, docs/686 §17): failed plans and placements of talk socials (plain SocialInteractionA/B, one-person jig,
        // two humans) / would handle, off / exempt (a household Sim in the pair without socialreachhh, none without socialreach) / paired or jig socials left
        // alone / handled, by kind: the starter's route / the partner's route / the pair's placement / by outcome: from where they stand / walked to the
        // nearest place / kept as the game has it (too far, other level, wall, sitting, still walking, placement jig walk, cooling down) / walk stopped or
        // ended out of reach / errors.
        // [4538-4549] unstuck (Unstuck.cs, docs/686 §18): failed plans left to the game (no path, no destination, obstructed) / stuck signals (3 from one
        // spot over 2.5 sim-minutes, or the game's stuck check) / Sims the game's stuck check found no way for / would look, off / exempt (household
        // without unstuckhh) / kept: sitting, lying, swimming, riding, carried, cancelled / kept: can walk 3 m away / kept: walled in (no way through
        // objects either) / walked out through objects / walk out stopped / the failed route planned again after the walk out: ok / errors.
        // [4550-4565] crowdport (CrowdPort.cs, docs/686 §19): elevator skips (the game's teleport skip, early) / rabbit hole in (set on the enter slot) /
        // rabbit hole out (NPC exits released with the crowd) / station (subway, hover train: in or out) / other lines with a crowd (tube elevator,
        // firefighter pole; kept) / kept (switched off or holder changed during our wait) / errors / would, off / exempt (household without crowdporthh) /
        // horse, rider, carrier, toddler / elevator: line timeouts cut / elevator: no skip now (doors closed, car in use, other direction) / rabbit
        // hole in: holder out of scope or Sim far away / in: short wait ended by a free slot or a cancel / out: NPC exit waits (switch on) / out: ended
        // by the game's pacing.
        // [4566-4581] woohoosnap, pairsnap (WooHooSnap.cs, docs/686 §20): failed plans of WooHoo partners / would, off / exempt (household without
        // woohoosnaphh) / snaps at a bed / at a shower, tub, all-in-one bathroom or sauna / at another object / kept (other lot, not a route failure, no
        // spot, pet or rider, a social's own route, walk up cancelled) / snaps after a walk up / snap outs (both rules) / errors; paired socials:
        // failed placements, plans and walks / would, off / exempt (household without pairsnaphh) / placed (snap, turn, jig slot, plan through
        // objects) / kept (too far, other level, sitting, still walking, no spot) / errors.
        // [4602-4609] slotretry (SlotRetry.cs, docs/686 §24): retried cases / worked on retry 1 / on retry 2 / retries failed / would, off / kept /
        // errors / retried cases at parts (seats, beds).
        // [4640-4641] unseenboatgenboat (UnseenBoat.cs UbOwnsBoat, docs/851 §7): generated NPC boats in the NPC's own inventory not counted as its own boat / errors. Moved from the combo branch's 4060-4061, which main uses.
        // [4642-4650] unseenboatland (UnseenBoatLand.cs, docs/687): land plans tried / land kept / boat may be much shorter (EA plan) / land plan failed or swims (EA plan) / refused: not one land component / refused: household, selected, unknown scope, seen, water posture or interaction, owned boat / land plan ms / of it ms followed by EA's plan / errors. Moved from the combo branch's 3845-3853, which main uses (PR #540 items).
        // [4181-4195] unseenboatwide (UnseenBoatWide.cs, docs/248 §12): gate passes per relaxed rule: household lot visitor / indoor or raised goal / goal with no verdict / group / followers / child with a parent / unknown colours resolved to a crossing; unknown colours resolved to one land area (exact); owned boat left parked; party members placed; parties refused; no street side or mailbox spot; errors; shortcuts with a wide rule (subset of 839); members left (no spot). 4196-4199 spare.
        // [4320-4327] failreplanboat (FailReplanBoat.cs, docs/851 §8; block 4320-4329): failed plans with a Boat follower / kept (no driver, or the driver or an
        // occupant is household, selected, unknown scope or seen) / would switch the route-fail behaviour off (switch off) / switched off (DoRouteFail = false) /
        // DoRouteFail off already (EA's fail-path plan, or the caller's choice) / errors / lines written / flag set back (the cleared route planned again, succeeded).
        // [4462-4469] makebedboth (MakeBedBoth.cs, docs/686 §13): Make Bed runs on a bed with exactly one unmade free half / second half made from the first
        // side / closed half made from the other side (first make) / kept: the half can be reached / kept: no side to make it from / errors / would (off,
        // or household without makebedbothhh) / run ended early, flags put back.
        // [4596-4601] queuewake (QueueWake.cs, docs/686 §23): idle loops woken / would, off / loop ticks saved (on and off) / left: past the deadline /
        // left: not the first entry / errors.
        // [4582-4589] partnerpull (PartnerPull.cs, docs/686 §21): waits past the grace / pulled: read to sleep / socials / would, off / kept: player's
        // action or queue, or a household or selected partner or linked Sim (without partnerpullhh) / kept: busy or outranking head / errors / refused by the game (timed interaction about to finish).
        // [1727] deadrefsweep (DeadRefs.cs DrWaitWhileFrozen, docs/205 §2.3b): frames a pass waited while paused or with the clock stopped.
        // [1728-1733] spread-pass pause gate (SpreadGate.cs WaitWhileFrozen, docs/205 §2.3d): frames waited while paused, clock stopped or (own
        // tasks) out of live mode, by easpreadlots / easpreadpets / easpreaddecay / Overwatch (task starts, chain, StuckCheck, inventory) /
        // errortrapspread / savecleanup spread.
        // [1734-1742] pause gate group 2 (SimFrozen.cs SfWait, docs/205 §2.3c): frames held while paused, clock stopped or out of live mode by
        // the stuck-check drain / stuck watchdog / replanspread replay; [1737] replanspread calls of household, selected, unknown-scope or
        // non-Sim objects run at once; [1738] go-live searches dropped to the game's search (frozen while waiting); frames held by
        // wildflowertask / disposespread / aptleave RemoveGuest / boattrip sweep; [1743] go-live searches whose later slice started frozen or
        // not live and ran the game's B14 for the rest (autlivelate refusal / direct snap).
        // [4615-4619] lineswitch (LineSwitch.cs, docs/686 §25): switched to a free twin object / would, off / kept (waited past the switch time, not
        // switched) / plans to candidates / errors. 4610-4614 are left to the pending npcloops PR (post/npcloops-1123).        // [4660-4669] left to pending PRs (hotpaths 4660-4661, spotwaitattr up to 4665).
        // [4670-4679] reactoverlay (ReactOverlay.cs, docs/686 §26): overlaid now / from the queue / would, off / queued by EA / dropped stale /
        // would drop, off / queued that ran / their summed ms / max ms / errors.
        // [4680-4686] linestale (LineStale.cs, docs/686 §29; the same slots as the combo branch): heads dropped / would, off / kept (household
        // head without linestalehh) / stale kind: queued behind another action / ended without leaving the line / errors / ended, still in the
        // use list, away from it.
        // [4700-4710] elevskip / elevtriplog (ElevSkip.cs, docs/686 §33): set through, unseen NPCs / with fade / would, off / NPC in view kept /
        // household exempt / repeat kept / no exit spot / errors / car launches / riders at launch / one-rider launches.
        // [4721] elevskiphhunseen (ElevSkip.cs, docs/686 §33): set through, household, unseen.
        // [4711-4715] elevparked (ElevParked.cs, docs/686 §34): doors opened at once / would, off / household exempt / car stops seen / errors.
        // [4716-4720] poolshare (PoolShare.cs + ShareLanes.cs, docs/686 §35): pool ladder refusals / held from the other end / shared /
        // would, off / household exempt.
        // [4880-4899] camsafe / camsafelog (CamSafe.cs, docs/690): TownieUnseen asks / old unseen / camsafe unseen / old unseen
        // but camsafe seen, of which jump / hold / margin; spot vetoes; object holds; jumps; snaps; CsDecide calls / unseen;
        // watched verdicts / on screen soon after unseen / after a camsafe veto; speed max m/s; reach max m; samples; errors.
        // 4722-4739 left to other branches; 4804-4879 see below.
        // [4920-4939] alibiwalk / alibiwalklog (AlibiWalk.cs, docs/691): NPC routes followed / long / refused by path kind, scope,
        // seen, portal end, little to cut, active lot; would cut / cut / undone / undo failed; metres skipped / tails / long; errors.
        // [4780-4803] unseenskip (UnseenSkip.cs, docs/686 §37): rhskipunseen NPC / household / seen kept / would; lineswitchpc switched /
        // would; bookskip NPC / household / seen kept / would / no spot; gymtwin switched / would / unseen at once; servingsharehhunseen runs;
        // slidehang ended NPC / household / would / kept; errors; line waits begun unseen / their sim-min x10; rhdoor waits begun unseen /
        // their sim-min x10; 4804-4819 spare.
        // [5880-5889] taxiwarm (TaxiWarm.cs, docs/910): loads topped up / descriptions built at load / load us / errors / in-play
        // CreateNpcDriver calls / of them with no free description on top / their us / largest (us) / us of reusing calls.
        // [5890-5899] shorememo (ShoreMemo.cs, docs/910): calls / EA calls / hits / EA-call us / largest EA call us / EA calls >= 100 ms /
        // verify mismatches / rows expired / errors.
        // [5900-5909] servicewarm (ServiceWarm.cs, docs/910): loads acted / NPCs added at load / load us / errors / pools topped up /
        // largest add at load (us) / in-play adds / their us / largest (us) / pools short at load.
        // [5910-5916] servicechurnlog (ServiceWarm.cs, docs/910): pool NPCs gone / disposed / not service household / dead / age rule /
        // none of EA's reasons / errors. 5917-5919 spare (post/smooth2-1204).
        // [5310-5319] dnpsubjzero (LifetimeWishCost.cs, docs/695): id-0 reads answered / shadow lookups / shadow hits (must be 0); 5313-5319 spare
        // [5220-5227] rhimportcache (RhImportCache.cs, docs/692 §7): served from cache / queries taken / verify mismatches /
        // import calls with the switch off / errors / import calls / import-call microseconds / largest import call (us).
        // [5740-5743] balloondepth (BalloonDepth.cs, docs/970 �6): depth errors caught / seen off / other exceptions passed on / errors.
        // [4904-4908] termlenguard (TermLenGuard.cs, docs/692 §2): decay updates / test adjustments / skipped-class grants
        // guarded / would guard (off) / errors; 4900-4903 dnpcostlog on the combo branch; 4909-4919 spare.
        // [4740-4779] facility planner (FacilityPlan.cs, docs/686 §36): switched / would switch / something else first / would / kept EA
        // (urgent, nothing better) / exempt / picks lowered / picks all late / picks would / uses timed / errors / came back after a defer /
        // facilityquick ended / would / exempt / facilitychain chained / would / exempt / wait checks / quick ends for privacy waiters /
        // showerpeeplan fills (ShowerShare.cs) / showerpeeplan would / showerdirty after shower-pee / partner shower offers / bladder
        // failures seen / line wait sim-min x10 / facility waits / toilet line to a shower (showerpeeplan) / showerdirty shared /
        // showerdirty would; [4770-4776] fridgeff (FridgeFf.cs, §36.11): food taken at once / leftovers taken at once / would, off /
        // seen, EA's line / selected Sim exempt / errors / busy starts; 4777-4779 spare.
        // [4687-4691] standwaitsocial (StandWaitSocial.cs, docs/686 §30): social waits with a failed people-free pass / gave up / would, off /
        // exempt (household without standwaitsocialhh) / errors.
        // [6220-6224] standwaitnodest (StandWaitNoDest.cs, docs/955 �2): waits with a people-free pass that found no destination / gave up /
        // would, off / exempt (household without standwaitnodesthh) / errors.
        // [4940-4959] nextplan (NextPlan.cs, docs/686 §38; reserved by hand 2026-11-26): passes / would / queued / nothing / delay
        // skipped / kept delay / NPC budget / claims / claimed scored down / would / same target claimed / in use / expired / errors /
        // picks measured / dropped by a higher-priority add / lines / searches timed / other skips / household autonomous acts done.
        // [4980-4999] doorseat (DoorSeat.cs, docs/686 §39; reserved by hand 2026-11-27): seat tests refused with a door near / would /
        // allowed scoot / feet / kept: no door near / door allowed still refused / exempt / errors / scoot refused / feet refused /
        // snaps faded / lines / check sit orders / seated / not seated / seatreach: seat cases / walked after the grace / clip /
        // snap / seat test allowed.
        // [4960-4979] cartrip / cartriplog (CarTrip.cs, docs/693): NPC car legs / refused not a car, class, riders, no walk after;
        // tracked / checks / short, active lot, seen; would cut / cut / placed / kill lost / late-seen; metres skipped; uncut drives'
        // real s, sim-min x10, count; errors.
        // [5000-5019, 5080-5087] sinkfree (SinkFree.cs, docs/686 §40; 5000-5019 reserved by hand 2026-11-27): dish trips / EA's sink busy / switched /
        // would / no better sink / exempt / errors / EA's sink free / not a sink / lines / to kitchen / handed in / hand-in would / capped / washed / left down / moved while hidden / washer stopped first / shown again / merged dishes; 5080-5087 merge would / stack full / spare / carrier stopped or full / locked-room sink skipped / no surface by the sink (seen) / floor put-down (unseen) / put-down on screen; 5088-5089 spare.
        // [4692-4699] stairflow / stairtimelog (StairFlow.cs, docs/686 §32): stair, ladder and spiral uses timed / approaches without the stop anim / would, off / kept (angle over kStairFlowDeg) / exits without the start anim / exit would, off / exempt / errors.
        // [4820-4839] reachcache (ReachCache.cs, docs/688): verdicts / refuse / acted / right / WRONG / missed locked / unknown dest / start unplaced / order exempt / out of scope / autonomy pairs left out / memo records / memo stale / floods / flood hits / errors / household acted / right with locked / dest overflow; 4839 spare.
        // [5250-5255] followveh (FollowVeh.cs, docs/886): deleted followers dropped / trips fixed / trips left with no follower /
        // trips with a deleted follower seen while off / household trips left alone (followvehhh off) / errors.
        // [5120-5123] castfill (CastFill.cs, docs/875; reserved 2026-11-29 after lanewaitspot 5110-5119): fills run by the hook / tiles added / yields / debug-only name builds skipped
        // [5110-5116] lanewaitspot (LaneWaitSpot.cs, docs/686 §49; 5117-5119 spare): lane waits whose waiting-spot walk had a failed plan / waited where they
        // stood (on) / would (off) / exempt (household without lanewaitspothh) / of the waits in place: got the lane / gave up / errors.
        // [8640-8645] fridgeskip(hh) (FridgeSkip.cs, docs/895 §6): other fridge taken / failed at once (no other) / would / exempt /
        //   failed fridges remembered / errors.
        // [8420-8424] tendskip(hh) (TendSkip.cs, docs/895; 8425-8429 spare): plant routes of a Tend Garden run skipped after a failed
        //   route to the same plant in the run / would skip (off) / exempt (household without tendskiphh) / failures remembered / errors.
        // [8630-8637] tendclip(hh) (TendSkip.cs, docs/895 §2; 8638-8639 spare): failed plant routes taken / walked after the grace /
        //   clip walks / kept (EA's failed route) / would (off) / exempt (household without tendcliphh) / clip walk stopped / errors.
        // [8230-8237] reachmemofire(hh) (ReachMemo.cs, docs/721; 8238-8239, 8248-8249 spare): fire extinguish plans skipped NPC /
        //   household, would skip (off), answers remembered, errors, EA calls, EA ms, stale entries dropped (all sites).
        // [8240-8247] reachmemodish(hh) (ReachMemoDish.cs, docs/721 �6): sink / dishwasher route probes skipped NPC / household,
        //   would skip (off), answers remembered, errors, EA probes, EA ms, failed probes not kept.
        // [8220-8225] windowreachmemo(hh) (WindowReachMemo.cs, docs/714; 8228-8229 spare): window extinguish plans skipped for the spread
        //   probe / an NPC / a household Sim, would skip (off), answers remembered, errors, EA calls, EA ms.
        // [8600-8611] npcloopexit (NpcLoopExit.cs, docs/719): EA's 3 h exit let through / re-read still local / exempt / errors; npcstallend cut diagnostic: no tuning / priority above Autonomous / no FunExit or StressExit / under 3 h / on screen now / stale flag / flag off / errors.
        // [8612-8618] posturecastguard (PostureCastGuard.cs, docs/719): eat / newspaper / brain power / hot tub seat change refused / hot tub fun exit by EA's base / exempt / errors; 8619 wedding guests not seated at WatchAndReactFromSeat.Run (watched standing).
        // [8200-8204] basementgreet(hh) (BasementSweep.cs, docs/748; 8205-8209 spare): basement visitors greeted (on) / would (off) /
        //   swimmers left to EA / errors / household Sims greeted (of 8200).
        // [5142-5149] farsurface (FarSurface.cs, docs/900 FX-1; reserved by hand 2026-12-04, free in source, registry, reservations and open PRs):
        // calls answered / "not available" / park refusals by scope / callbacks registered / callbacks dropped / wrong-thread calls /
        // version mismatches reported by a caller / errors (must be 0).
        // [119204-119211] houseboatnodest (HouseboatNoDest.cs, docs/2006; reservation fixes-119204), logging only: no-destination plans looked at /
        //   dumps / of them on a houseboat lot / lot at the spot not LotCurrent / plan start not routable / goal not routable / capped / errors.
        // [11950-11952] jazzparamremap (JazzParamRemap.cs, docs/2211): jazz parameter names swapped for the name the state machine defines / listed name seen with the switch off / errors.
        // [12350-12353] boatsamenull / daycaresitnull (NullSimGuard.cs, docs/2235; reservation fixes-12350, block 12350-12359, 2026-12-20,
        //   fix/nullsim-1220; 12356-12359 spare): boat lists with a null cleaned / boat errors / daycare lookups answered null / daycare errors;
        //   [12354] boatsamenull would / [12355] daycaresitnull would (switch off, EA's body meets the null).
        // [12906-12908] musicboxreset (MusicBoxReset.cs, docs/2411): use-list entries taken off the lot count / seen off / errors.
        // [13020-13022] dishbcastend (DishBcastEnd.cs, docs/2450): broadcasters ended / left (off) / errors.
        // [13210-13212] rakepick(hh) (RakePick.cs, docs/2503): refused npc / refused hh / errors.
        // [14040-14049] rakepick (RakePick.cs): would (runtime switch off, EA's answer kept): NPC / household or selected (rakepickhh); 14042-14049 spare
        // [13330-13339] broompickusable (BroomPickUsable.cs, docs/2526): 13330 second pass found a vehicle, 13331 second pass found none, 13332 errors, 13333-13339 spare.
        // [14100] broompickusable (BroomPickUsable.cs, docs/2526): would (switch off, EA answered null for a broom + other vehicle list, the second pass would run).
        // [13700-13702] technophobegame (TechnophobeGame.cs, docs/2600): ended npc / ended hh / errors.
        // [14320] technophobegame (TechnophobeGame.cs, docs/2600): would (switch off at run time, EA's chat limit kept).
        // [13560-13562] barbrawlexit (BarBrawlExit.cs, docs/2566): leaked brawl ended no cop / ended with a cop sent off / errors.
        // [14420] barbrawlexit (BarBrawlExit.cs): would (the master's cleanup left a live brawl outside PoliceLecture, switch off).
        // [13840-13841] unicornalarm (UnicornAlarm.cs, docs/2624): handles kept / errors.
        // [14480] unicornalarm (UnicornAlarm.cs, docs/2624): would (switch off, a unicorn alarm callback cleared a live repeating alarm handle).
        // [28410-28419] punisherbot (PunisherBot.cs, docs/2145): 28410 bots refused as punisher, 28411 of those with no other punisher on the lot (EA's retry kept), 28412 would (runtime switch off), 28413 errors; 28414-28419 spare
        // [28420-28429] decorroomsize (DecorRoomSize.cs, docs/2111): 28420 room scores computed with EA's intended weights, 28421 would (between-size room seen, runtime switch off), 28422 errors; 28423-28429 spare
        // [29664-29671] botcopyrules (BotCopyRules.cs, docs/2203; block fixes-29600): sauna would / sauna refused / EA copy said yes /
        //   picker would / pickers rebuilt / Plumbots added / errors / spare.
        // [28850-28852] cooldownquit (CooldownQuit.cs, docs/2132): would (switch off, a static was set at quit) / statics reset at quit / errors.
        // [28504-28506] discskillthrow (DiscSkillThrow.cs, docs/2746; reservation fixes-28504, 28507 spare): would (switch off) / fixed / errors.
        // [28500-28502] firewalkskill (FirewalkSkill.cs, docs/2118; reservation fixes-28500, 28503 spare): would (switch off) / fixed / errors.
        // [28830-28833] fishfeeder (FishFeeder.cs, docs/2129): would (switch off: stale feeder at Test, or statics set at quit) / stale feeder cleared at Test / statics cleared at quit / errors.
        // [28616-28619] gossippets (GossipPets.cs, docs/2133): would (animal drawn, runtime switch off) / fixed / errors / spare.
        // [47010-47014] leftoversoonest (LeftoverSoonest.cs, docs/2186; block 47010-47017): would (runtime switch off) / soonest taken npc / soonest taken hh / errors / EA's pick already soonest.
        // [28810-28814] npcpartystatic (NpcPartyStatic.cs, docs/2126): would (switch off: orphan party at load, another party's CleanUp, lot kept at quit) / party linked again at load / link kept through another party's CleanUp / sLastPartyLot cleared at quit / errors.
        // [28516-28518] panicdrowntimer (PanicDrownTimer.cs, docs/2747; reservation fixes-28516, 28519 spare): would (switch off) / fixed / errors.
        // [28664-28666] seashellfade (SeashellFade.cs, docs/2154; water-1222 block 28664-28671, fix/seashellfade-1222; 28667-28671 spare):
        //   refused pick-ups un-faded / seen with the switch off / errors.
        // [28612-28615] snackbowlfunds (SnackBowlFunds.cs, docs/2141): would (offered without the funds, runtime switch off) / fixed / errors / spare.
        // [28872-28879] steadygignull (SteadyGigNull.cs, docs/2757): 28872 would (switch off: a steady-gig proprietor lookup with an unresolvable gig, left to EA), 28873 fixed (answered without the unresolvable gigs), 28874 errors; 28875-28879 spare
        // [28608-28611] svcadultpet (SvcAdultPet.cs, docs/2139): would (animal accepted, runtime switch off) / fixed / errors / spare.
        // [28696-28699] toweloutdoors (TowelOutdoors.cs, docs/2160): refused (on) / would refuse (off) / errors / EA's true kept (spot passes); 28700-28703 spare.
        // [32296-32298] antitvorder (AntiTvOrder.cs, docs/3112; block fixes-32296, 32299-32303 spare): would (a non-TV disposal, runtime switch off:
        //   EA's body runs) / non-TV disposals answered without EA's two LotCurrent reads / errors.
        // [30460-30467] wishpromisedretest / wishkillremove / wishcompletefirst (WishNodeLife.cs, docs/2903): kept / would / errors, removed / would, completed first / would, Update errors.
        // [30520-30522] wishtreeguard (WishTreeGuard.cs, docs/2905; 30523-30529 spare): rootless wish trees skipped (on) / would (off, EA threw) / errors.
        // [30650-30652] hydrophobicroll (HydrophobicRoll.cs, docs/2909; block 30650-30659, 30653-30659 spare): accepted (no-occult Sim, multi-occult list) / would (runtime switch off) / errors.
        // [31010-31019] shellbottle (ShellBottle.cs, docs/2951): 31010 bottles kept out of the seashell challenge count, 31011 would (runtime switch off), 31012 errors; 31013-31019 spare
        // [33400-33402] fairyauraoverlap (FairyAuraOverlap.cs, docs/3300; block 33400-33409, 33403-33409 spare): kept (another aura covers the Sim) / would (switch off) / errors.
        // [33410-33412] petfoodtest (PetFoodTest.cs, docs/3301; block 33410-33419, 33413-33419 spare): answered early (no empty bowl) / would (switch off) / errors.
        // [34030-34032] harpcomp (HarpComp.cs, docs/3403): would (laser harp compositions learned by level-up, switch off) / laser harp events sent / errors.
        // [34040-34044] evindex (EvIndex.cs, docs/3404): would (big-list dispatches, switch off) / indexed dispatches / errors before the walk (EA's body ran) / listener tests skipped / index rebuilds.
        // [34050-34052] lotscanorder (LotScanOrder.cs, docs/3405): would (fridge queries a cheap check would skip, switch off) / fridge queries skipped / errors (EA's body ran).
        // [34608-34611] careertransfergate (CareerTransferGate.cs, docs/3501; block fixes-34608, 34612-34615 spare): would (a refused
        //   roll offered, runtime switch off) / card skipped / of those by the branch test / errors.
        // [34624-34626] oppsuppresscards (OppSuppressCards.cs, docs/3503; block fixes-34624, 34627-34631 spare): would (an opportunity
        //   event left in the roll with the option on, runtime switch off) / left out / errors.
        // [34648-34650] oppupdatefast (OppUpdateFast.cs, docs/3506; block fixes-34648, 34651-34655 spare): would (the fast
        //   case, runtime switch off) / fast path taken / errors.
        // [37600-37602] spprotectflags (SpProtectFlags.cs, docs/4000): would (role/job-only 3 read, runtime switch off) / fixed (2 returned) / errors.
        // [37610-37613] spjobya (SpJobYa.cs, docs/4001): would (Adult key built Adult-only, runtime switch off) / fixed (built YoungAdult|Adult) / errors / young adults picked (of fixed).
        // [37620-37624] sproommatecap (SpRoommateCap.cs, docs/4002): would (runtime switch off) / refused active or travel / refused at EA's cap / refused lot changed / errors.
        // [37630-37633] spbedfit (SpBedFit.cs, docs/4003): would (runtime switch off) / little-house answers changed / unused / errors.
        // [32848-32852] scorethrowkeep (ScoreThrowKeep.cs, docs/3204; block fixes-32848, 32853-32855 spare): scoring throws / pairs kept /
        //   removed by the rule / would (off: EA removed at once) / records cleared at the cap.
        // [32864-32868] desireslope (DesireSlope.cs, docs/3206; block fixes-32864, 32869-32871 spare): memo answers / slopes computed /
        //   chained (Energy at slope 0) / would (off) / errors.
        // [32872-32875] lonerroom (LonerRoom.cs, docs/3207; block fixes-32872, 32876-32879 spare): scores corrected / would (off) /
        //   Loner pairs seen / errors.
        // [32880-32884] bcastorder (BcastOrder.cs, docs/3208; block fixes-32880, 32885-32887 spare): bodies ours / raycast pairs skipped /
        //   would (off) / chained (subclass) / errors.
        // [38240-38242] caregivermonitorlazy (CaregiverMonitorLazy.cs, docs/4104; block 38240-38249): monitor not created / would / errors.
        // [36430-36432] hhbirthcap (HhBirthCap.cs, docs/3803; block 36430-36439): would (switch off) / fixed / errors; 36433-36439 spare.
        // [39440-39442] homecountmemo (HomeCountMemo.cs, docs/4304; block 39440-39449): counts reused / would (off) / errors.
        // [40000-40003] socialtipreset (SocialTipReset.cs, docs/4400; block 40000-40009): stale tooltip dropped npc / hh / errors / would (switch off).
        // [40010-40013] shortnameguard (ShortNameGuard.cs, docs/4401; block 40010-40019): top-level definition named / spare / errors / would (switch off: EA throws).
        // [40050-40053] piecachefacts (PieCacheFacts.cs, docs/4405; block 40050-40059): recompute skipped (NPC actor) / recompute skipped (household or selected actor) / errors (also probe mismatches) / would (switch off: a repeat recompute within one pie build).
        // [35240-35242] randomcallrecheck (RandomCallRecheck.cs, docs/3604; block 35240-35249): would (off) / random calls hung up at pick-up / errors.
        // [35280-35283, 35290-35293] phonelistfast / partyinviteeset (PhoneListFast.cs, docs/3608; blocks 35280-35299): lists would / built relationship first / CanCallSim runs skipped / errors; invitees would / built with one guest set / guest copies saved / errors.
        // [41860-41863] rakedeadpos (RakeDeadPos.cs, docs/4706): native calls saved / made for nothing (off) / errors / check answers differing from the reference (must stay 0).
        // [42550-42559] aclothome (AcLotHome.cs, docs/4815): 42550 would (switch off: a read for an owner whose home is not the active home, or with no active home), 42551 fixed (reads answered from the owner's home or past a missing home), 42552 errors, 42553-42559 spare.
        // [44800-44809] motivetrigflip (MotiveTrigFlip.cs, docs/5200; block fixes-44800): 44800 would (switch off), 44801 fixed (flip add skipped), 44802 errors, 44803 conflicting calls seen, 44804-44809 spare.
        // [44810-44829] moodferalgate / moodlerpgate / plumbbobfade (MoodLerpGate.cs, docs/5201; block fixes-44810): 44810-44812 feral would / fixed / transformed, 44813 errors, 44814-44817 gate would / fixed / sent / mood state skipped, 44818-44820 fade would / fixed / started, 44821-44829 spare.
        // [43670-43679] pregmoodunsub (PregMoodUnsub.cs, docs/5007): 43670 removed / 43671 would / 43672 errors; 43673-43679 spare.
        // [44250-44252] giftexistfast (GiftExistFast.cs, docs/5105): tests by early-exit scan / would (off: EA copying scan) / errors.
        // [44260-44262] spoilwarncache (SpoilWarnCache.cs, docs/5106): lookups skipped / would (off: repeat lookup) / errors.
        // [47200-47202] strayemptypick (StrayEmptyPick.cs, docs/5600): 47200 fixed (empty stray pick, no visit this hour), 47201 would (switch off, EA threw and the Stray Pet Alarm dies), 47202 errors.
        // [47230-47232] chasevoxname (ChaseVoxName.cs, docs/5603): 47230 fixed (adult mean-chase line played under its real name), 47231 would (switch off, the TAB name was played), 47232 errors.
        // [47810-47812] dishnoiseactor (DishNoiseActor.cs, docs/5701): would (no broadcaster for the loader's sleep trait, runtime switch off) / made / errors.
        // [47830-47834] canmakefacts (CookPerf.cs, docs/5702): would (EA's scans, runtime switch off) / answered with no scans / from the tick memo / memo fills / errors.
        // [47840-47843] cleanupwasher (CookPerf.cs, docs/5702): would (runtime switch off) / answered from the tick memo / memo fills / errors.
        // [49620-49622] artsoldnull (ArtSoldNull.cs, docs/6001; block 49620-49639): would / fixed / errors each: 49620-49622 artsoldnull.
        // [51020-51022] magicideal (MagicIdeal.cs, docs/6201; block 51020-51039): would / fixed / errors each, in that order.
        // [51060-51065] witchspellgate / haswandfast (WitchPerf.cs, docs/6203; block 51060-51079): would / fixed / errors each, in that order.
        // [62000-62005] ufoabductlot / ufocrowdonce (UfoFixes.cs, docs/7300; block 62000-62019): would / fixed / errors each, in that order.
        // [12520-12522] regrolenull (RegRoleNull.cs, docs/2280; reservation fixes-12520, block 12520-12559, 2026-12-21,
        //   fix/regrolenull-1221; 12523-12559 spare): tenders with no role answered false / seen with switch off / errors.
        // [35220-35222] foreigndead (ForeignDead.cs, docs/3602; block 35220-35229): would (off) / dead foreign Sims refused / errors.
        // [23400-23403] designerfunds (MoneyFix1214.cs, docs/2047; block 23400-23439): would / fixed readouts / fixed lock tests / errors.
        // [97940] statuearrowquit would 97940 (StatueArrowQuit.cs, block fixes-97940).
        // [12960-12963] contemplateroom (ContemplateRoom.cs, docs/2430): refused npc / refused hh / seen off / errors.
        // [13110-13112] discouragetrait (DiscourageTrait.cs, docs/2480): penalty added npc / penalty added hh / errors.
        // [14000] discouragetrait (DiscourageTrait.cs, docs/2480; block 14000-14009): would (conflict seen, runtime switch off).
        // [13360-13369] lettermailnull (LetterMailNull.cs, docs/2529): 13360 love letters skipped, 13361 kraken letters skipped, 13362 errors, 13363-13369 spare.
        // [14130-14139] lettermailnull (LetterMailNull.cs, docs/2529): 14130 love letters / 14131 kraken letters with no home or mailbox seen with the switch off (would), 14132-14139 spare.
        // [13520-13521] celebgatepet (CelebGatePet.cs, docs/2562): pass refused (pet only) / errors.
        // [14380] celebgatepet (CelebGatePet.cs): would (only a pet vouched, switch off; EA's pass kept).
        // [32808-32816] tombfogskip / scubalotskip (WorldGate.cs, WorldContentFlags.cs, docs/3201; block fixes-32808, 32817-32823 spare): world content scans /
        //   last content bits (1 tomb or hidden rooms, 2 diving lots) / tomb+fog calls answered at once / would (off) / errors / scuba tests answered at once / would (off) / errors / flag errors.
        // [40080-40083] celebpickfilter (CelebPickFilter.cs, docs/4408; block 40080-40089): rescans avoided (rows removed in one pass), NPC actor / the same, household or selected actor / errors / would (switch off: rows EA removed, each restarting its scan).
        // [52040-52048] spellwaitcap / spelltips / fireblastbake (WitchLogic.cs, docs/6301; block 52040-52059): would / fixed / errors each, in that order.
        // [23840-23844] cuddledollload(hh) (ImaginaryFriendFix1215.cs, docs/2057; block 23840-23879): would / would hh / fixed found / fixed empty / errors.
        // [66000-66008] foodtruckdrive / foodtruckbusy / foodtruckplate (TruckFixes.cs, docs/7700; block 66000-66019): would / fixed / errors each, in that order.
        // [112100-112108] futuretub / holoforum / teddyauto (EmptyRows.cs, docs/12180; block 112100-112119): would / fixed / errors each, in that order.
        // [13440-13441] weddingstatecleanup (WeddingStateCleanup.cs, docs/2544): state cleanups completed / errors.
        // [14210] weddingstatecleanup would (WeddingStateCleanup.cs, docs/2544): a state ended with forced interactions still listed, switch off (14211-14219 spare).
        // [29390-29392] simulonvload (SimulonVLoad.cs, docs/2181; block 29390-29399): SimulonV collectable interactions added again after a load / would (off) / errors.
        // [37024-37031] rhtypeindex (RhTypeIndex.cs, docs/3903; block fixes-37024): 37024 would (switch off), 37025 fixed (answers from the index), 37026 errors, 37027 index rebuilds, 37028 check mismatches, 37029 calls left to EA because cloudedborn is on, 37030-37031 spare.
        // [7040-7043] ceventstale (CEventStale.cs, docs/969): stale career event alarms dropped / would / errors / event alarm handles cleared;
        // 7044-7049 spare. [7050-7052] schooloppkeep (SchoolOppKeep.cs, docs/972): school opportunities kept / would / errors; 7053-7079 spare
        // (block 7040-7079 given to branch post/cevent-1204).
        // [23680-23684] impressdecayonce(hh) (CelFix1214.cs, docs/2054; block 23680-23719): would / would hh / fixed (re-charge avoided) / charged / errors.
        // [23880-23887] fairygiftweights / fairypartymood (FairyFix1215.cs, docs/2059; block 23880-23919): gift would / fixed (clone) / fixed (restored at load) / errors; party would / fixed (guest mood stored) / fixed (non-guest undone) / errors.
        // [23920-23923] oppshareditems(hh) (OppFix1215.cs, docs/2060; block 23920-23959): would (switch off) / own data npc / own data hh / errors.
        // [24000-24003] springdancemail(hh) (SeasonsFix1215.cs, docs/2064; block 24000-24039): would (switch off) / grant kept npc / grant kept hh / errors.
        // [24200-24239] problemchildclear(hh) (DaycareFix1215.cs, docs/2065; PR 1145 block, 24205-24239 spare): would (off) / id kept npc / id kept hh / errors / cleanups seen.
        // [24480-24519] giganorphan(hh) (ShowFix1215.cs, docs/2063): would / fixed npc / fixed hh / errors; 24484-24519 spare.
        // [24520-24524] ghosthunterscan(hh) (GhostHunterFix1215.cs, docs/2069; block 24520-24559): would (failed setup, count left raised, switch off) /
        //   undone npc / undone hh / errors / Scan for Ghosts removed from the terrain.
        // [24560-24563] performernoshow(hh) (PerformerFix1216.cs, docs/2073; block 24560-24599): would (failed show start billed, switch off) /
        //   bill and notice skipped, household not played / the same, active household (hh twin) / errors.
        // [24600-24602] savestaleflag (SaveStaleFlag1216.cs, docs/2074; block 24600-24639): would / fixed (stale flag cleared) / errors.
        // [12700-12704] beeattackstale / beeattackstalehh (BeeAttackStale.cs, docs/2345): stale bee-attack targets released (NPC / household) / household left to EA / seen off / errors.
        // [13800-13802] friendvisitdecline (FriendVisitDecline.cs, docs/2620): greeting taken back / kept (member on lot) / errors.
        // [14440] friendvisitdecline (FriendVisitDecline.cs): would (a refused visit left the classmate's lot greeted, switch off).
        // [13810-13812] pregleaverefill (PregLeaveRefill.cs, docs/2621): refill skipped / grant let through (0 days) / errors.
        // [14450] pregleaverefill (PregLeaveRefill.cs, docs/2621): would (switch off, EA refilled running leave inside Pregnancy.Continue).
        // [13610-13612] bartendercount (BartenderCount.cs, docs/2581): extra bartenders refused on stale counts / stale counts zeroed / errors.
        // [14500] bartendercount (BartenderCount.cs, docs/2581): would (switch off, EA NeedsAssignment yes rests only on the stale extra-bartender counts).
        // [13640-13641] resortworkermotive (ResortWorkerMotive.cs, docs/2584): work motives cleared / errors.
        // [29140-29143] boatskireboard (BoatSkiReboard.cs, docs/2643; 29144-29149 spare): skipped, new driver not seated (driver kept) / skipped, already driver / would (off) / errors.
        // [29360-29362] buffloadlisten (BuffLoadListen.cs, docs/2171; block 29360-29369): listeners registered again after a load / would (off) / errors.
        // [29160-29164] lifeguardrelist (LifeguardRelist.cs, docs/2257; block 29160-29169): dropped at event end / spent list pruned / would drop / would prune / errors.
        // [28800-28804] meteortimer (MeteorTimer.cs, docs/2124): would (switch off: statics out of step at load, or set at quit) / statics put in step at load / extra alarms removed / statics reset at quit / errors.
        // [28744-28751] rolekillrelisten (RoleKillRelisten.cs, docs/2750): 28744 would (switch off: an active tourist / explorer / future hobo / time traveller role found off GameStates.PreReturnHome), 28745 fixed (KillSim subscribed again), 28746 errors; 28747-28751 spare
        // [28784-28788] seedidrestack (SeedIdRestack.cs, docs/2174; block 28784-28791): would (mixed seed stacks, switch off) / stacks restacked /
        //   items added again / errors / stacks left alone (an item in use).
        // [28656-28659] snorkelshellcount (SnorkelShellCount.cs, docs/2151; water-1222 block 28656-28663, fix/snorkelshellcount-1222; 28660-28663 spare):
        //   non-shell finds not counted / seen with the switch off / errors / shell finds counted.
        // [28620-28623] stagechatcooldown (StageChatCooldown.cs, docs/2136): stale handle repaired / zero count repaired / would (runtime switch off) / errors.
        // [30220-30223] ptopayevent (PtoPayEvent.cs, docs/2812): would (doubled pay event, runtime switch off) / fixed (inner event dropped) / errors / spare.
        // [30240-30243] overtimetone (OvertimeTone.cs, docs/2814): would (live tone sum zeroed while at work, runtime switch off) / fixed (sum kept) / errors / spare.
        // [31680-31687] lostfriendorigin (LtrUpdates.cs, docs/3010): would / fixed / errors / spare; hauntedbothsides: 31684 would / 31685 fixed / 31686 errors / 31687 spare.
        // [32800-32805] reactimmediate / neatimmediate (ReactImmediate.cs, docs/3200; block fixes-32800, 32806-32807 spare): reactimmediate would
        //   (off: an all-immediate broadcaster EA scores) / set to no scoring / errors; neatimmediate would (off) / dirty refusal of an immediate definition passed / errors.
        // [30400-30403] wishtravellist (WishTravelList.cs, docs/2900): lists restored / entries restored / would (runtime switch off) / errors; 30404-30409 spare.
        // [30610-30617] petloverdraw / culturedraw (TraitCommodityRows.cs, docs/2907; block 30610-30629, 30618-30629 spare): per switch rows set / Sims given the motive / would / errors.
        // [31000-31009] skillgainmult (SkillGainMult.cs, docs/2950): 31000 gains corrected, 31001 would (runtime switch off), 31002 errors, 31003 guard (buff held, its multiplier not in the stored sum: left alone); 31004-31009 spare
        // [35808-35815] takeallrefused (TakeAllRefused.cs, docs/3701; block 35808-35815): would / fixed / put back / errors / clicks.
        // [34010-34012] physedsports (PhysEdSports.cs, docs/3401): would (a completed collegiate game, switch off) / kPlayCollegiateSports sent / errors.
        // [34640-34642] oppcalltime (OppCallTime.cs, docs/3505; block fixes-34640, 34643-34647 spare): would (a call scheduled
        //   late, runtime switch off) / scheduled on time / errors.
        // [38200-38205] carryboostexit / carryboostonce (CarryBoost.cs, docs/4100; block 38200-38209): exit leaks removed child / pet / second add skipped /
        //   would exit / would once / errors.
        // [36440-36443] fundsnochange (FundsNoChange.cs, docs/3804; block 36440-36449): would (switch off) / no-op set skipped / errors /
        //   out-of-range set passed on clamped; 36444-36449 spare.
        // [36480-36482] hhbabymotive (HhBabyMotive.cs, docs/3808; block 36480-36489): would (switch off) / fixed / errors; 36483-36489 spare.
        // [40630-40639] autoskilldesire (AutoSkillDesire.cs, docs/4503): 40630 fixed (desire + UI + venues added), 40631 would (switch off), 40632 missing skill skipped (EA would throw), 40633 errors; 40634-40639 spare
        // [38820-38823] transformbakeonce (TransformBakeOnce.cs, docs/4203): 38820 bake skipped (NPC), 38821 bake skipped (household or selected Sim), 38822 errors, 38823 would (extra bake ran, runtime switch off).
        // [40030-40033] inserttraitorder (InsertTraitOrder.cs, docs/4403; block 40030-40039): assignment dropped for a failed insert (NPC) / assignment dropped for a failed insert (household or selected Sim) / errors / would (switch off: EA assigned it for an entry that failed its Test).
        // [42410-42419] ghostjobload (GhostJobLoad.cs, docs/4801): 42410 would (switch off: a set-up job other than the current one left without its load fixup), 42411 fixed (jobs given EA's load fixup), 42412 errors, 42413 world quits that reset ScanForGhosts.NumberOfInstances, 42414-42419 spare.
                // [41260-41269] hiddenroomambience (HiddenRoomAmbience.cs, docs/4603): 41260 alarm moved / 41261 would / 41262 errors / 41263 already right; 41264-41269 spare
        // [41820-41823] forecastjump (ForecastJump.cs, docs/4702): walks continued from the last forecast day / would (off) / errors / forecast lists noted.
        // [43020-43029] renopurchaseflush (RenoPurchaseFlush.cs, docs/4902): 43020 would (switch off: an exit left the purchase state for the next session), 43021 fixed (dropped), 43022 errors, 43023 objects dropped from the stale list, 43024-43029 spare.
        // [43610-43619] rhtrybaby (RhTryBaby.cs, docs/5001): 43610 visit instance handled / 43611 would / 43612 errors / 43613 conceived / 43614 refused by ShouldImpregnate; 43615-43619 spare.
        // [43630-43639] pregreveal (PregReveal.cs, docs/5003): 43630 pushed / 43631 would / 43632 errors / 43633 Test null guards; 43634-43639 spare.
        // [43640-43649] treehousetrait (TreehouseTrait.cs, docs/5004): 43640 trait set / 43641 would / 43642 errors; 43643-43649 spare.
        // [43660-43669] groupieclear (GroupieClear.cs, docs/5006): 43660 cleared / 43661 would / 43662 errors; 43663-43669 spare.
        // [44210-44213] fridgemultnohome (FridgeNoHome.cs, docs/5101): guarded calls / would (off) / errors / multipliers derived from a fallback lot.
        // [44270-44272] spoilnever (SpoilNever.cs, docs/5107): alarms parked / would (off: negative re-arm left running) / errors.
        // [46000-46004] catpresentlot (CatPresentLot.cs, docs/5400): 46000 would (switch off: EA's pick ran from the home lot, with no home lot or with the cat listed), 46001 fixed, 46002 errors, 46003 nobody on the cat's lot (false, as EA), 46004 no home lot (EA would throw); 46005-46009 spare.
        // [46610-46619] computerteardown / bubblebarstop / digsitecleanup (ComputerTeardown.cs, docs/5501; block 46610-46629): computer would / teardown run / own loop sound only / errors; bubble bar would / stopped / errors; dig site would / destroyed / errors.
                // [48420-48429] ghostlife (GhostLife.cs, docs/5801): cap lifted / would / caller ended cleanly / errors; ageup guarded / would / errors;
        //   resurrect event held / would / errors.
        // [49600-49605] joinboatlot / resvehdead (VehOwnership.cs, docs/6000; block 49600-49619): would / fixed / errors each: 49600-49602 joinboatlot, 49603-49605 resvehdead.
        // [51040-51054] wandattemptkeep / dueltopic / fireplacewand / favwandkeep / beanluck (WitchWands.cs, docs/6202; block 51040-51059): would / fixed / errors each, in that order.
        // [53000-53011] fairytaglink / tagjigleak / tutorjigleak / tutorjigspot (FairyTag.cs, docs/6400; block 53000-53019): would / fixed / errors each, in that order.
        // [53020-53037] innerbeautyonceapply / innerbeautyrepair / felicityloadalarm / buffloadalarm / moonbuffsunrise / giftreceiver (FairyBuffs.cs, docs/6401; block 53020-53049): would / fixed / errors each, in that order.
        // [53050-53061] wingshapeinherit / hoveralarmonce / wingswhilehidden / traplaughlot (FairyWings.cs, docs/6402; block 53050-53079): would / fixed / errors each, in that order.
        // [54050-54058] innerbeautyabort / skivviestest / pollenpunch (FairyGifts.cs, docs/6503; block 54050-54069): would / fixed / errors each, in that order.
        // [56020-56028] optionsweatherkeep / moonlockapply / moontooltip (MoonOptions.cs, docs/6701; block 56020-56039): would / fixed / errors each, in that order.
        // [56040-56054] fullmoonresume / moonendclean / zombiepickfit / zombiebiteagain / zombiedeathsocials (FullMoonNight.cs, docs/6702; block 56040-56059): would / fixed / errors each, in that order.
        // [56000-56005] graaiinsdummy / graaiinssweep (ZombieGarden.cs, docs/6700; block 56000-56019): would / fixed / errors each, in that order.
        // [60000-60002] occultmotivelock (OccultMotiveLock.cs, docs/7100; block 60000-60019): would / fixed / errors each, in that order.
        // [69160-69165] dancegainstop / drillgnome (HobbyRest.cs, docs/8206; block 69160-69179): would / fixed / errors each, in that order.
        // [74000-74011] motodeathpark / motoresetstay / motospacekeep / motosnow (MotorcyclePark.cs, docs/8700; block 74000-74029): would / fixed / errors each, in that order.
        // [80030-80038] ridehomeveh / teenjobcarpool / schoolbusskip (CarpoolRides.cs, docs/9301; block 80030-80059): would / fixed / errors each, in that order.
        // [87120-87140] traitlearned / orderedmoodends / wornjokes / friendicon / daylecture / badtalkreact / childleavestalk (TalkMemory.cs, docs/10002; block 87120-87179): would / fixed / errors each, in that order.
        // [112400-112405] mournghosthome / ghosthomeback (MournGhost.cs, docs/12220; block 112400-112405): would / fixed / errors each, in that order.
        // [112406-112408] petsaveorphan (PetSaveOrphan.cs, docs/12220; block 112406-112408): would / fixed / errors each, in that order.
        // [112900-112914] electricianshock / bonerepair / troughleak / botrepaironce / handyself (HomeRepairs.cs, docs/12191; block 112900-112929): would / fixed / errors each, in that order.
        // [114550-114564] partybuffstay / dateownleave / datehalfresult / dateageup / partyswitchlot (DateParty.cs, docs/12230; block 114550-114599): would / fixed / errors each, in that order.
        // [114830-114838] snowtogether / snowhelper / partychairs (Snowman2.cs, docs/12237; block 114830-114859): would / fixed / errors each, in that order.
        // [115050-115058] massagebackache / vibrateamused / prankamused (Moodlets2.cs, docs/12245; block 115050-115079): would / fixed / errors each, in that order.
        // [115080-115085] traitcancel / fundraiserhost (TraitCancel.cs, docs/12246; block 115080-115109): would / fixed / errors each, in that order.
        // [115140-115148] tripgrowwish / tripgrowpreg / tripgrowbed (TripGrow.cs, docs/12248; block 115140-115169): would / fixed / errors each, in that order.
        // [115220-115228] fleawash / singedtwin / magnetroof (Moodlets4.cs, docs/12251; block 115220-115249): would / fixed / errors each, in that order.
        // [116163-116168] babymachineleft / mealguestleft (CalledOff.cs, docs/12285; block 116163-116192): would / fixed / errors each, in that order.
        // [116423-116434] oppphotocount, oppstaylateagain, oppdoubleall, oppcheapest: would / fixed / errors each (OppItems.cs, docs/12297; block 116423-116452).
        // [116573-116602] docs/12306: used: 116587-116591 tubboombox, 116597-116601 woohoopartnernext (TubWooHoo.cs); reserved for the sauna switches: 116573-116586, 116592-116596 and 116602
        // [117221-117229] raidback / newsstoryagent / newsstorykeep (CareerBack.cs, docs/12330; block 117221-117260): would / fixed / errors each, in that order.
        // [118831-118860] docs/12377 (BonfireSmall.cs), would / fixed / errors: 118831-118833 bonfirecold, 118834-118836 firepitjoin, 118837-118839 ghoststoryend, 118840-118842 calljarsfree; the rest spare
        // [118891-118920] docs/12379 (FamilyKeep.cs), would / fixed / errors: 118891-118893 revivedmemories, 118894-118896 marrysurname, 118897-118899 purgeurnhome; the rest spare
        // [8720-8724] agingscan (EaCaches.cs, docs/746): answered false without the cake scan / EA's scan (save lock held) / verify scans / stale flag found / errors.
        // [8725-8728] startdup (EaCaches.cs, docs/746): older duplicate alarms removed / new duplicate broadcasters disposed / object field re-pointed / errors; 8729 spare.
        // [8730-8734] activeactornull (EaCaches.cs, docs/746): zombie spawns skipped / death-event tests answered / fish tanks fed / notification calls skipped / errors; 8735-8739 spare.
        // [27290-27292] would counters of agingscan / startdup / activeactornull (EaCaches.cs, docs/746, repro-1221); 27293-27299 spare.
        // [28816-28819] heirfamilyinv (HeirFamilyInv.cs, docs/2183; 28820-28823 spare): would (off) / inventories moved / items arrived / errors.
        // [44240-44243] famappreciate (FamAppreciate.cs, docs/5104): passes that updated the family inventory / would (off) / errors / items updated.
        // [109800-109814] fireinsurecar / fireownedlot / firebravepanic / firesafe / orphanroommate (FamilyFire.cs, docs/12150; block 109800-109829): would / fixed / errors each, in that order.
        // [119091-119096] townmatch, [119101-119105] townjobs (TownMatch.cs, docs/12385): would / fixed / details / errors / left to NRaas.
        const int kCounterSlots = 119212;  // 119131-119211 farscene, farwalk, farschoolbus, houseboatnodest (moved, v0.3.7 merge); 119091-119130 townmatch, townjobs (TownMatch.cs, docs/12385); 109800-109829 fireinsurecar, fireownedlot, firebravepanic, firesafe, orphanroommate (FamilyFire.cs, fixes-109800); 44240-44249 famappreciate (docs/5104, fixes-44240, assigned range 2026-12-22); 28816-28823 heirfamilyinv (HeirFamilyInv.cs, fixes-28816, by hand: no free contributor block); 117221-117260 raidback, newsstoryagent, newsstorykeep (CareerBack.cs, fixes-117221); 116423-116452 oppphotocount, oppstaylateagain, oppdoubleall, oppcheapest (OppItems.cs, fixes-116423); 116163-116192 babymachineleft, mealguestleft (CalledOff.cs, fixes-116163); 115220-115249 fleawash, singedtwin, magnetroof (Moodlets4.cs, fixes-115220); 115140-115169 tripgrowwish, tripgrowpreg, tripgrowbed (TripGrow.cs, fixes-115140); 115080-115109 traitcancel, fundraiserhost (TraitCancel.cs, fixes-115080); 115050-115079 massagebackache, vibrateamused, prankamused (Moodlets2.cs, fixes-115050); 114830-114859 snowtogether, snowhelper, partychairs (Snowman2.cs, fixes-114830); 114550-114599 partybuffstay, dateownleave, datehalfresult, dateageup, partyswitchlot (DateParty.cs, fixes-114550); 112900-112929 electricianshock, bonerepair, troughleak, botrepaironce, handyself (HomeRepairs.cs, fixes-112900); 112406-112408 petsaveorphan (PetSaveOrphan.cs, fixes-112406); 112400-112405 mournghosthome, ghosthomeback (MournGhost.cs, fixes-112400); 87120-87179 traitlearned, orderedmoodends, wornjokes, friendicon, daylecture, badtalkreact, childleavestalk (TalkMemory.cs, fixes-87120); 80030-80059 ridehomeveh, teenjobcarpool, schoolbusskip (CarpoolRides.cs, fixes-80030); 74000-74029 motodeathpark, motoresetstay, motospacekeep, motosnow (MotorcyclePark.cs, fixes-74000); 69160-69179 dancegainstop, drillgnome (HobbyRest.cs, fixes-69160); 60000-60019 occultmotivelock (OccultMotiveLock.cs, fixes-60000); 56000-56019 graaiinsdummy, graaiinssweep (ZombieGarden.cs, fixes-56000); 56040-56059 fullmoonresume, moonendclean, zombiepickfit, zombiebiteagain, zombiedeathsocials (FullMoonNight.cs, fixes-56040); 56020-56039 optionsweatherkeep, moonlockapply, moontooltip (MoonOptions.cs, fixes-56020); 54050-54069 innerbeautyabort, skivviestest, pollenpunch (FairyGifts.cs, fixes-54050); 53050-53079 wingshapeinherit, hoveralarmonce, wingswhilehidden, traplaughlot (FairyWings.cs, fixes-53050); 53020-53049 innerbeautyonceapply, innerbeautyrepair, felicityloadalarm, buffloadalarm, moonbuffsunrise, giftreceiver (FairyBuffs.cs, fixes-53020); 53000-53019 fairytaglink, tagjigleak, tutorjigleak, tutorjigspot (FairyTag.cs, fixes-53000); 51040-51059 wandattemptkeep, dueltopic, fireplacewand, favwandkeep, beanluck (WitchWands.cs, fixes-51040); 49600-49619 joinboatlot, resvehdead (VehOwnership.cs, fixes-49600); 48420-48429 ghostspawnresurrect / ghostageupgrave / resurrectevent (GhostLife.cs, fixes-48420); 46610-46629 computerteardown, bubblebarstop, digsitecleanup (ComputerTeardown.cs, fixes-46610); 46000-46009 catpresentlot (CatPresentLot.cs, docs/5400, block assigned 2026-12-22); 44270-44279 spoilnever (docs/5107, fixes-44270, assigned range 2026-12-22); 44210-44219 fridgemultnohome (docs/5101, fixes-44210, assigned range 2026-12-22); 43660-43669 groupieclear (GroupieClear.cs, fixes-43660); 43640-43649 treehousetrait (TreehouseTrait.cs, fixes-43640); 43630-43639 pregreveal (PregReveal.cs, fixes-43630); 43610-43619 rhtrybaby (RhTryBaby.cs, fixes-43610); 43020-43029 renopurchaseflush (RenoPurchaseFlush.cs, docs/4902, block given 2026-12-22); 41820-41829 forecastjump (docs/4702, fixes-41820, by hand 2026-12-22: contributor range full); 41260-41269 HiddenRoomAmbience.cs (fixes-41260); 42410-42419 ghostjobload (GhostJobLoad.cs, docs/4801, block given 2026-12-22);  // 40030-40039 inserttraitorder (InsertTraitOrder.cs, fixes-40030); 38820-38823 transformbakeonce (TransformBakeOnce.cs, fixes-38820); 36480-36489 hhbabymotive (HhBabyMotive.cs, docs/3808); 36440-36449 fundsnochange (FundsNoChange.cs, docs/3804); 34640-34647 oppcalltime (OppCallTime.cs, fixes-34640); was 9552: 34010-34019 physedsports (PhysEdSports.cs); was 9552: 35808-35815 takeallrefused (TakeAllRefused.cs); 31000-31009 skillgainmult (SkillGainMult.cs, fixes-31000); 30610-30629 petloverdraw / culturedraw (TraitCommodityRows.cs, fixes-30610, written by hand; wishes/traits 12-22 wave 30400-30799); 30400-30403 wishtravellist (WishTravelList.cs, fixes-30400, written by hand); 32800-32807 reactimmediate / neatimmediate (ReactImmediate.cs, fixes-32800); was 9552: 31680-31687 lostfriendorigin / hauntedbothsides (LtrUpdates.cs, fixes-31680); 30240-30243 overtimetone (OvertimeTone.cs, docs/2814); 30220-30223 ptopayevent (PtoPayEvent.cs, docs/2812); 28620-28623 stagechatcooldown (StageChatCooldown.cs, fixes-28620, written by hand under the registry lock); 28784-28791 seedidrestack (SeedIdRestack.cs, fixes-28784, by hand: no free contributor block); 28744-28751 rolekillrelisten (RoleKillRelisten.cs, fixes-28744, by hand); 28800-28804 meteortimer (MeteorTimer.cs, docs/2124); 29160-29169 lifeguardrelist (LifeguardRelist.cs, fixes-29160); 29360-29369 buffloadlisten (BuffLoadListen.cs, fixes-29360, by hand); 29140-29149 boatskireboard (fixes-29140); 12700-12759 angles-E 1221 block (12700-12704 beeattackstale, BeeAttackStale.cs, fixes-12700, reserved by hand); 16000-16499 repro-1221 block; 11300-11349 death and Grim Reaper fixes block (fixes-11300, 2026-12-19: petsavechess 11300-11301, mournreact 11302-11303); 10850-10899 Generations fixes (boobytrapsnitch 10850-10853, docs/2149; past the contributor range, reserved by hand 2026-12-19); 16000-16499 repro-1221 block; 10200-10249 modes-1219 block, 10200-10204 outfitidxsync (OutfitIdxSync.cs, fixes-10200, raised from the base value to fit); 9977-9980 traitweights (TraitWeights.cs, fixes-9970); 24600-24639 savestaleflag (SaveStaleFlag1216.cs, fixes-24600); 24560-24599 performernoshow (PerformerFix1216.cs, fixes-24560); 24520-24559 ghosthunterscan (GhostHunterFix1215.cs, fixes-24520); 24480-24519 giganorphan(hh) (ShowFix1215.cs, fixes-24480); 24200-24239 problemchildclear (DaycareFix1215.cs, fixes-24200); 24000-24039 springdancemail (SeasonsFix1215.cs, fixes-24000); 23920-23959 oppshareditems (OppFix1215.cs, fixes-23920); 23880-23919 fairygiftweights / fairypartymood (FairyFix1215.cs, fixes-23880); 37024-37031 rhtypeindex (RhTypeIndex.cs, fixes-37024); was 9552: 29390-29399 simulonvload (SimulonVLoad.cs, fixes-29390, by hand); 112100-112119 futuretub, holoforum, teddyauto (EmptyRows.cs, fixes-112100); 66000-66019 foodtruckdrive, foodtruckbusy, foodtruckplate (TruckFixes.cs, fixes-66000); 23840-23879 cuddledollload, cuddledollloadhh (ImaginaryFriendFix1215.cs, fixes-23840); 52040-52059 spellwaitcap, spelltips, fireblastbake (WitchLogic.cs, fixes-52040); 40080-40089 celebpickfilter (CelebPickFilter.cs, fixes-40080); 32808-32823 tombfogskip / scubalotskip (WorldGate.cs, fixes-32808); was 9552: 12960-13019 logs-1221 block (12960-12963 contemplateroom, fixes-12960, reserved by hand); 97940 statuearrowquit (StatueArrowQuit.cs, fixes-97940; was 23840); 97940 statuearrowquit would (fixes-97940); 10104-10106 statuearrowquit (StatueArrowQuit.cs, fixes-10104, raised from the base value to fit); 35220-35229 foreigndead (ForeignDead.cs, fixes-35220); 12520-12559 ang1221 block (fixes-12520, 2026-12-21); was 9552; 97945 burnttilefloor (BurntTileFloor.cs, fixes-97945; was 4046); 62000-62019 ufoabductlot, ufocrowdonce (UfoFixes.cs, fixes-62000); 51060-51079 witchspellgate, haswandfast (WitchPerf.cs, fixes-51060); 51020-51039 magicideal (MagicIdeal.cs, fixes-51020); 49620-49639 artsoldnull (ArtSoldNull.cs, fixes-49620); 47840-47843 cleanupwasher (CookPerf.cs, docs/5702); 47830-47834 canmakefacts (CookPerf.cs, docs/5702); 47810-47812 dishnoiseactor (DishNoiseActor.cs, docs/5701); 47230-47232 chasevoxname (ChaseVoxName.cs, docs/5603, fixes-47230); 47200-47202 strayemptypick (StrayEmptyPick.cs, docs/5600, fixes-47200); 44260-44269 spoilwarncache (docs/5106, fixes-44260, assigned range 2026-12-22); 44250-44259 giftexistfast (docs/5105, fixes-44250, assigned range 2026-12-22); 43670-43679 pregmoodunsub (PregMoodUnsub.cs, fixes-43670); 44810-44829 moodlerpgate (MoodLerpGate.cs, fixes-44810); was 9552: 44800-44809 motivetrigflip (MotiveTrigFlip.cs, fixes-44800); was 9552: 42550-42559 aclothome (AcLotHome.cs, docs/4815, block given 2026-12-22);  // 41860-41869 rakedeadpos (docs/4706, fixes-41860, by hand 2026-12-22: contributor range full); 35280-35299 phonelistfast, partyinviteeset (PhoneListFast.cs, fixes-35280); was 9552;   // 35240-35249 randomcallrecheck (RandomCallRecheck.cs, fixes-35240); was 9552;   // 40050-40059 piecachefacts (PieCacheFacts.cs, fixes-40050); 40010-40019 shortnameguard (ShortNameGuard.cs, fixes-40010); 40000-40009 socialtipreset (SocialTipReset.cs, fixes-40000); 39440-39449 homecountmemo (HomeCountMemo.cs, fixes-39440); was 9552;   // 36430-36439 hhbirthcap (HhBirthCap.cs, docs/3803); 38200-38259 baby/toddler fixes 1222 (carryboost 38200-38209, babycry 38210-38219, playpenpickup 38220-38229, highchairbowl 38230-38239, caregivermonitor 38240-38249, toddlercarer 38250-38259); 32880-32887 bcastorder (BcastOrder.cs, fixes-32880); was 9552: 32872-32879 lonerroom (LonerRoom.cs, fixes-32872); was 9552: 32864-32871 desireslope (DesireSlope.cs, fixes-32864); was 9552: 32848-32855 scorethrowkeep (ScoreThrowKeep.cs, fixes-32848); was 9552: 37630-37633 spbedfit (SpBedFit.cs, docs/4003); 37620-37624 sproommatecap (SpRoommateCap.cs, docs/4002); 37610-37613 spjobya (SpJobYa.cs, docs/4001); 37600-37602 spprotectflags (SpProtectFlags.cs, docs/4000); 34648-34655 oppupdatefast (OppUpdateFast.cs, fixes-34648); was 9552: 34624-34631 oppsuppresscards (OppSuppressCards.cs, fixes-34624); was 9552: 34608-34615 careertransfergate (CareerTransferGate.cs, fixes-34608); was 9552: 34050-34059 lotscanorder (LotScanOrder.cs); was 9552: 34040-34049 evindex (EvIndex.cs); was 9552: 34030-34039 harpcomp (HarpComp.cs); was 9552: 33410-33419 petfoodtest (PetFoodTest.cs, fixes-33410, written by hand; life/occult 12-22 wave from 33400); 33400-33409 fairyauraoverlap (FairyAuraOverlap.cs, fixes-33400, written by hand; life/occult 12-22 wave from 33400); 31010-31019 shellbottle (ShellBottle.cs, fixes-31010); 30650-30659 hydrophobicroll (HydrophobicRoll.cs, fixes-30650, written by hand; wishes/traits 12-22 wave 30400-30799); 30520-30529 wishtreeguard (WishTreeGuard.cs, fixes-30520, written by hand, wishes/traits 12-22 wave block 30400-30799); 30460-30467 wishnodelife (WishNodeLife.cs, fixes-30460, written by hand); 9549-9551 stairwaitendhh (StairDup82.cs, fixes-9549); 32296-32303 antitvorder (AntiTvOrder.cs, fixes-32296); was 9552; 28696-28703 toweloutdoors (TowelOutdoors.cs, docs/2160, block water-1222); 28608-28611 svcadultpet (SvcAdultPet.cs, fixes-28600); 28872-28879 steadygignull (SteadyGigNull.cs, fixes-28872, by hand); 28612-28615 snackbowlfunds (SnackBowlFunds.cs, fixes-28600); 28656-28679 water-1222 block (fixes, reserved by water-1222); was 9552; 28516-28519 panicdrowntimer (PanicDrownTimer.cs, fixes-28516, 2026-12-22); was 9552; 28810-28814 npcpartystatic (NpcPartyStatic.cs, docs/2126); 47010-47017 leftoversoonest (LeftoverSoonest.cs, fixes-47010, written by hand under the registry lock: no free contributor block); 28616-28619 gossippets (GossipPets.cs, fixes-28600); 28830-28833 fishfeeder (FishFeeder.cs, docs/2129); 28500-28503 firewalkskill (FirewalkSkill.cs, fixes-28500, 2026-12-22); was 9552; 28504-28507 discskillthrow (DiscSkillThrow.cs, fixes-28504, 2026-12-22); was 9552; 28850-28852 cooldownquit (CooldownQuit.cs, docs/2132); 29664-29671 botcopyrules (BotCopyRules.cs, fixes-29600); 28420-28429 decorroomsize (DecorRoomSize.cs, fixes-28420); 28410-28419 punisherbot (PunisherBot.cs, fixes-28410); 13020-13079 logs-1221 set J block (13020-13022 dishbcastend, fixes-13020, reserved by hand); 12900-12959 angles-G 1221 block (12900-12904 simalarmstale, 12906-12908 musicboxreset, fixes-12900, reserved by hand); 12350-12359 null Sim guards (fixes-12350, 2026-12-20); was 9552; 12200-12249 Ambitions / World Adventures fixes block (fixes-12200, 2026-12-19: designercookmetric 12200-12203); 12250-12299 spellchance block (fixes-12250, 2026-12-19: spellchance 12250-12254); was 9552; 11950-11952 jazzparamremap (JazzParamRemap.cs, fixes-11950, raised from 9552 to fit); 24640-24679 owprobespawn (OverwatchProbe.cs, fixes-24640); 9810-9819 reserved (fixes-9810): 9810-9811 owprobespawn (OverwatchProbe.cs, docs/2075), 9813 nextplan hold (docs/2076, its own PR); was 9552; 9549-9551 stairwaitendhh (StairDup82.cs, fixes-9549); 9286-9289 buffgridreuse (BuffGridReuse.cs); 9283-9285 buffgridtick (BuffGridTick.cs, contributor block 9200-9999); 9520-9529 bunkmakebed (BunkMakeBed.cs, docs/723, 2026-12-11; 9528-9529 spare); 8500-8509, 8710-8719 vhomefadewalk / servicefadewalk (#1026); 8130-8135 imageshaasync (#1006); covers the maintainer block 6000-6999 (docs/registry.md, 2026-12-05) and 8110-8116 frontdoornull (#1005), was 5320; 5740-5743 balloondepth (BalloonDepth.cs, #897); 5400-5405 owidlehome (OwIdleHome.cs, #860); 5230-5235 cloudedrecloud (docs/370 21); 5220-5227 rhimportcache (#819, docs/692); 5310-5319 dnpsubjzero (#832, docs/695); 5124-5127, 5140-5141 owresethidden (#806, below 5260), 5128-5139 rhexitshare (#805); 5260: followveh 5250-5259 (post/followveh-1202); 4960 from #752 (nextplan 4940-4959); 5110: doorseat 4980-4999, sinkfree 5000-5019 and 5080-5089, seatclash 5020-5039, fridgeshare 5040-5059, mopclaim 5060-5079, familybath 5090-5099, cleandefer 5100-5109 (other branches)
        // [28824-28827] containergiveback (ContainerGiveBack.cs, docs/2185; 28828-28829 spare): would (off) / containers given back / items arrived / errors.
        // [8500-8509] vhomefadewalk (VhomeFadeWalk.cs, docs/783; slots given 2026-12-09, branch post/npcspawnprobe-1209): walked off (on) / would (off) /
        //   unseen, EA's fade / no road spot or walk failed / errors / vhomenodest plans / lines / probe lines naming the placed NPC / resident spot outcome lines / spare.
        // [8710-8719] vhomefadewalk outer fade + servicefadewalk (VhomeFadeWalk.cs, docs/783 §3; slots picked 2026-12-09 above every origin post/* branch):
        //   outer GoToVirtualHome fade: walked off / would / unseen / no spot or walk failed; service CleanUp fade: walked off / would / unseen /
        //   no spot or Go Here not queued / deferred fades run; errors (both).
        // [7800-7807] stairchain (StairChain.cs, docs/877): exits / would, stop anims / would, exempt, carried exits / would, errors.
        // [7760-7779] stairnear (StairNear.cs, docs/876): stairadj cases / would / tried / planned / still failed / kept: locked / kept: Sim / out of scope;
        //   stairobjpass asks / passed / would / out of scope; stairreset waits ended / would / out of scope, camera off / would; errors / lines / checks.
        // [7320-7322] whackwatchnull (Stab1205.cs, docs/993): Watch ended as EA's loop end / the same thrown with the switch off / errors.
        // [7330-7332] horsejumploop (Stab1205.cs, docs/993): next-jump continuations skipped for a Jump that never ran / seen but left to EA / errors.
        // [7325-7328] errfirstlog (Stab1205.cs, docs/993): errors seen / lines sent / not stored / send failed. 7323-7324, 7329, 7333-7359 spare (post/stab-1205).
        // [7400-7402] portalbeamgone, [7403-7405] waterjumpgone, [7406-7408] watchfirefail (Sib1205.cs, docs/982): removed / seen and left / errors. 7409-7439 spare (post/sib-1205).
        // [7440-7442] gnomegrabwalk, [7443-7446] snoopleak, [7447-7449] disposebase2 (OldSib1205.cs, docs/986). 7450-7479 spare (post/oldsib-1205).
        // [7480-7488] emptypick2 (EmptyPick2.cs, docs/957): ended on EA's null path / left (off or gate) / errors / per site 0-5. 7489-7519 spare (post/emptypick-1205).
        // [7560-7561] gypsyfishpick, [7563-7565] relicregalarm, [7566-7568] crowdendalarm, [7569-7571] bowlcosmicalarm (Sib3Fix1205.cs, docs/926). 7562, 7572-7599 spare (post/sib3-1205).
        // [7520-7522] alarmteardown2 rabbit holes, [7523-7525] alarmteardown2 sprinkler, [7526-7528] disposebase3, [7529-7531] beehivealarm (AlarmSib1205.cs, docs/907). 7532-7559 spare (post/alarmsib-1205).
        // [8060-8065] sprinklerbasement (SprinklerBasement.cs, docs/745; 8066-8069 spare): basement tiles walked (on) / would (off) /
        //   sprinklables sprinkled below ground / of which soil / puddles set or cleared below ground / errors.
        // [8090-8097] basement sweep (BasementSweep.cs, docs/728; 8098-8099 spare): randposbasement calls given basement levels (on) /
        //   would (off) / basement points returned / basement "outside" points refused; sprinklersnowshelter sheltered sprinklers turned
        //   on under snow (on) / would (off) / outdoor ones left off (EA's skip) / errors.
        // [7880-7894] stairstop (StairStop.cs, docs/697; 7895-7899 spare): stair approach obstacle events / passed / would / exempt / kept: object /
        //   kept: not near / stair stops (DoPortal Continue) / by obstacle wait, change destination, replan, other, none / errors / household stops / stops after a pass.
        // [8020-8039] reachmore (ReachAssist.cs, docs/624; reserved 2026-12-06): cheer cases / scare cases / ring cases with a Sim
        // as blocker (the game's answer); 8023-8039 spare.
        // [8300-8309] socialjigclip (SocialJigClip.cs, docs/761; slots given 2026-12-09, branch post/socialjigclip-1209): see docs/registry.md.
        // [8140-8159] doorstop / doorseatopen / frontroomonce (StairStop.cs door part, DoorSeat.cs, FrontRoom.cs, docs/737; reserved by the contributor, branch post/portals-1207): see docs/registry.md.
        // [8070-8089] reachplay (ReachPlay.cs, docs/733; reserved 2026-12-06): cases dance / crib / meet; catch cases / moved /
        // kept / would; tag cases / near / would; child put down on free floor / kept / would; errors; arrived cheer / scare /
        // come-and-see / dance / slot / other.
        // [8040-8059] reachdoor / reachprop (ReachDoor.cs, docs/624 §5; reserved 2026-12-06): doors counted as openings / would /
        // exempt / near plans to doorway or ring places / of them doorway / would / per site reachuse, viewlenient, socialreach,
        // fireclip / fire from a doorway / fireclip through ReachAssist / come-and-see cases / errors; 8054-8059 spare.
        // [8000-8019] reachuse2 (ReachUse2.cs, docs/626; slots taken past every branch's kCounterSlots, 2026-12-06): cases (failed
        // plans of a kitchen, food or carry task) / would (off) / exempt (household without reachuse2hh) / walked after the grace / clip walks /
        // near spots / snaps faded / snaps unseen / kept: nothing / kept: wall, lock, level or lot / cooling / walk stopped / plans handed over
        // from RouteToOpen or FrsRouteSlot / of them kept (early answer back) / errors / slot cases / point cases / food / kitchen / carry.
        // [7960-7979] fireclip / firecliphh (FireClip.cs, docs/629; by hand above the fork's stair blocks 7720-7899): cases / would (off) / exempt /
        // near walks / normal place / clip walks in the tile's room / clip walks any room / clip walks seen / snaps / snaps faded / gave up /
        // put out after the fallback / errors / walks stopped short / put out from the doorway side / advances into the room /
        // rooms cleared / ReactToFire plans repaired / would (off) / kept.
        // [5730-5739] docs/960 fixes: safespotnonestop stopped / would (off); watchdogactors passes; horseshoeactors passes / courts found / errors; carpetfailmemo memo answers / failures stored / household exempt / errors.
        // [5720-5729] hotcallcensus (HotCallCensus.cs, docs/960): FGL calls / FGL ms / GetObjects calls / GetObjects ms / stack walks / walk ms / rows overflow / errors / slow lines; 5729 safespotradius (off: spots found past the radius; on: none within it); 5730-5739 docs/960 fixes.
        // [7080-7085] beeperend / beeperendhh (Career2.cs, docs/978): exit reasons withheld (other Sims) / household / would / EA's body run /
        // errors / of the withheld: job no longer held; 7086-7089 spare. [7090-7092] skipworkstale (docs/978 section 4): dropped / would / errors;
        // 7093-7099 spare. [7100-7102] medalarmnull (docs/979): cleared / would / errors; 7103-7119 spare (block 7080-7119 given to branch post/career2-1204).
        // [7000-7006] showstagerelease (ShowStageRelease.cs, docs/973 2): stages released npc / household / would (off) / household left / used kill refs cleared / owed deaths / errors.
        // [7010-7017] npcshowautonomy (ShowtimeLogic.cs, docs/973 3): remembered / released / would (off) / EA released / household left / gone / not identified / errors.
        // [6666-6671] boxstallwait (BoxStallWait.cs, docs/987 §5): waits seen / capped / horse gone / NRE caught / household left waiting / errors.
        // [6660-6665] portalask (PortalAsk.cs, docs/987 §2): spiral refused asks / locked / bookcase refused asks / locked / household left vanilla / errors.
        // [7240-7248] ladderkeep / spiralkeep (LadderKeep.cs, docs/992; block 7240-7279): ladder kept / would (off) / exempt / too far / spiral kept /
        // [5090-5099] familybath (FamilyBath.cs, docs/686 §44; reserved 2026-11-27): household members let in / would / joined Sim accepted /
        // modest / not family / door locked by the player / let in on screen / errors / lines / planner asks answered open.
        // [4590-4595] readwalk (ReadWalk.cs, docs/686 §22): walks to the sit slot instead of the 3-5 m walk / while the child gets in / would, off /
        // kept (no sit slot, slot on the child's way) / plan or walk failed / errors.
        // [5020-5039] seatclash (SeatClash.cs, docs/686 §42; reserved by hand 2026-11-27): seat approaches / seated / taken on arrival /
        // push failed / pull-out refused / walk failed or other / shrugs / push waits / push wait tenths of a sim-min / picks of a held
        // chair / picked again / would / no chair left / holds / push grace ended / would / pull-outs allowed past a Sim / grace ends
        // on screen / errors / lines. 5040-5059 fridgeshare, 5080-5089 sinkfree (other branches).
        // [5040-5058] fridgeshare (FridgeShare.cs, docs/686 §41; 5040-5059 reserved by hand 2026-11-27, 5020-5039 and 5060-5079 left to
        // other branches): uses / shared at once / beside / heads gave way / would give way / would share / exempt / no spot beside /
        // waited at the fridge / timed out / clean-outs released / errors / overlapping uses / stepped in / capped / kept for a
        // player's order / shared from the line / dish wait / gave way then waited; 5059 spare.
        // [5060-5072] mopclaim (MopClaim.cs, docs/686 §43; 5060-5079 reserved by hand 2026-11-27): mop runs / ended with a failed walk or
        // shrug / puddle picks / held by another mopping Sim / took another puddle / none left / would / ordered: kept / holds / errors /
        // lines / household runs / household failed.
        // [9374-9376] playwaitguard (PlayWait.cs, docs/1016): "play: wait" lines / longest Play wait in ms / lot waits the guard ended.
        // [9377-9382] lot-race-1214 (CloudedLimits, RecloudCore.cs).
        // [10200-10204] outfitidxsync / outfitidxsynchh (OutfitIdxSync.cs, docs/2110; 10200-10249 reserved by hand 2026-12-19): post-CAS
        // outfit info re-read changed it (NPC / household) / household left to EA / re-read unchanged / errors.
        // [16116] outfitidxsync / outfitidxsynchh (OutfitIdxSync.cs): would-fix (off): Sim left with an outfit index at or past its category count that the switches would re-read (repro-1221)
        static int[] sCountersCache;
        static int[] PatchCounters()
        {
            if (sCountersCache != null) return sCountersCache; // hooks call this hundreds of times a second
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length < kCounterSlots)
            {
                // a shorter array (left by an older build in this session) is copied into a full-size one
                int[] full = new int[kCounterSlots];
                if (c != null) Array.Copy(c, full, c.Length);
                c = full;
                AppDomain.CurrentDomain.SetData("ts3fixes.counters", c);
            }
            return sCountersCache = c;
        }

        // [AutShadow] Unseen=1 (UserDiag op 8, no icall: with [AutShadow] off ts3native registers none). Asked once.
        static int sIniUnseen = -1;
        static bool IniUnseen()
        {
            if (sIniUnseen < 0)
            {
                try { sIniUnseen = DiagSend(8, 0) ? 1 : 0; }
                catch (Exception) { sIniUnseen = 0; }
            }
            return sIniUnseen == 1;
        }

        // A fix is on when the test switch says so, else per the tuning (Instantiator).
        // docs/605 §2: ~360 call sites, ~2.7 ms/s of sim-thread self time measured in the lookup below. The answer for a
        // name changes only when (a) the switch table changes: every writer bumps "ts3fixes.switchgen" (SwitchesChanged:
        // agent patches / event_cost / reflect_set, NameCacheCheck), a new key also changes its Count, and names with an
        // entry are read from the table on each call (an older agent does not bump); (b) the tuning
        // is written: answers are cached only after ApplyTuned with the tuning set (the loader has run), and every world
        // load finished starts a new table; (c) IniUnseen's one ask, memoized by itself. So ShortcutOn answers from a
        // SwitchCache built for the current generation and count, else the slow path below and stores its answer.
        // is written: answers are cached only after ApplyTuned with the tuning set (the loader has run), and every world
        static Dictionary<string, bool> sSwitches;
        static SwitchCache sSwCache;     // null: not cacheable yet (tuning) or turned off
        static int[] sSwGen;             // "ts3fixes.switchgen" [0], shared with the agent
        static bool sSwCacheOff;         // A/B aid: reflect_set Ts3Fixes.Fixes.sSwCacheOff true (reflect_set bumps the generation)

        // A name with a table entry is stored as Live and read from the table on every call: an agent build without the
        // generation bump can overwrite an entry without changing Count, but cannot add or remove one unseen (only
        // NameCacheCheck removes, and it bumps). A name with no entry is stored with its tuning default.
        static bool ShortcutOn(string name)
        {
            SwitchCache t = SwCurrent();
            bool on;
            if (t != null)
            {
                int v = t.Get(name);
                if (v == SwitchCache.Live) { if (sSwitches.TryGetValue(name, out on)) return on; }
                else if (v >= 0) return v == SwitchCache.On;
            }
            else SwTable();
            if (sSwitches.TryGetValue(name, out on)) { if (t != null) t.Put(name, SwitchCache.Live); return on; }
            on = SwDefault(name);
            if (t != null) t.Put(name, on ? SwitchCache.On : SwitchCache.Off);
            return on;
        }

        // The table for the switch table as it is now. One read of sSwCache: its own Gen / Count say what it was built for.
        static SwitchCache SwCurrent()
        {
            SwitchCache t = sSwCache;
            if (t != null && t.Gen == sSwGen[0] && t.Count == sSwitches.Count) return t;  // t set implies both are
            return SwRenew();
        }

        static SwitchCache SwRenew()
        {
            SwTable();
            if (sSwCacheOff || !sTunedDone || !Instantiator.TuningSet) { sSwCache = null; return null; }
            SwitchCache t = new SwitchCache(sSwGen[0], sSwitches.Count);
            sSwCache = t;
            return t;
        }

        static void SwTable()
        {
            if (sSwitches == null)
            {
                sSwitches = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
                if (sSwitches == null) { sSwitches = new Dictionary<string, bool>(); AppDomain.CurrentDomain.SetData("ts3fixes.switches", sSwitches); }
            }
            if (sSwGen == null)
            {
                int[] g = AppDomain.CurrentDomain.GetData("ts3fixes.switchgen") as int[];
                if (g == null || g.Length < 1) { g = new int[1]; AppDomain.CurrentDomain.SetData("ts3fixes.switchgen", g); }
                sSwGen = g;
            }
        }

        // Every write to the switch table (or to a tuning field at run time) calls this: the next ShortcutOn starts a new table.
        internal static void SwitchesChanged()
        {
            SwTable();
            unchecked { sSwGen[0]++; }
            try { Alloc87Sync(); } catch (Exception) { }  // docs/625: the comparer swaps follow their switches
        }

        // SwitchCacheCheck: every name asked so far plus the table's keys, cached answer vs slow answer (twice: fill, hits),
        // an override flip on a name nobody uses (set with a bump, overwritten without one, bumped, removed), and the cost
        // per call of both paths.
        public static string SwitchCacheCheck()
        {
            SwTable();
            string[] names = SwNames();
            if (names.Length == 0) names = new string[] { "gohome", "broadcast", "detailprio", "hovertraintest" };
            int bad = 0, n = 0;
            string firstBad = null;
            for (int pass = 0; pass < 2; pass++)
                foreach (string s in names)
                {
                    n++;
                    bool a = ShortcutOn(s), b = ShortcutOnSlow(s);
                    if (a != b) { bad++; if (firstBad == null) firstBad = s; }
                }
            const string probe = "switchcacheprobe";
            bool p0 = ShortcutOn(probe);
            sSwitches[probe] = true; SwitchesChanged(); bool p1 = ShortcutOn(probe), p1b = ShortcutOn(probe);
            sSwitches[probe] = false; bool p2 = ShortcutOn(probe);  // overwritten with no bump (an older agent): read live
            SwitchesChanged(); bool p2b = ShortcutOn(probe);
            sSwitches.Remove(probe); SwitchesChanged(); bool p3 = ShortcutOn(probe);
            bool flip = !p0 && p1 && p1b && !p2 && !p2b && !p3;
            SwitchCache t = SwCurrent();
            string cached = t == null ? "cache off (sSwCacheOff=" + sSwCacheOff + ", tuned=" + sTunedDone + ", tuning set=" + Instantiator.TuningSet + ")" : "cache on";
            foreach (string s in names) ShortcutOn(s);  // fill again for the timing and the probe length
            t = SwCurrent();
            string probeLen = t == null ? "" : ", stored " + t.Used + ", longest probe " + t.MaxProbe();
            uint t0 = SrcNowUs();
            for (int r = 0; r < 20; r++) foreach (string s in names) ShortcutOnSlow(s);
            uint t1 = SrcNowUs();
            for (int r = 0; r < 20; r++) foreach (string s in names) ShortcutOn(s);
            uint t2 = SrcNowUs();
            int calls = 20 * Math.Max(1, names.Length);
            return "switchcache: " + cached + ", names " + names.Length + ", compared " + n + ", mismatches " + bad + (firstBad != null ? " (first " + firstBad + ")" : "")
                + ", override flip ok=" + flip + probeLen + "; timing: slow " + ((t1 - t0) * 1000u / (uint)calls) + " ns, cached " + ((t2 - t1) * 1000u / (uint)calls) + " ns per call"
                + "; verdict: " + (bad == 0 && flip ? "PASS" : "FAIL");
        }

        // The names asked so far (the current table's keys: every site that ran since the last change) plus the switch
        // table's own keys, each once.
        static string[] SwNames()
        {
            List<string> l = new List<string>();
            SwitchCache t = SwCurrent();
            if (t != null) l.AddRange(t.Keys());
            foreach (string k in sSwitches.Keys) if (!l.Contains(k)) l.Add(k);
            return l.ToArray();
        }

        // The uncached answer: the switch table's entry, else the tuning default.
        static bool ShortcutOnSlow(string name)
        {
            SwTable();
            bool on;
            if (sSwitches.TryGetValue(name, out on)) return on;
            return SwDefault(name);
        }

        // Household twins that [Experimental] HouseholdToo=1 turns on (docs/271 §5; the R6 review, classified per site on
        // 2026-12-16). Only realistic-only twins: same outcome reached another way (a chat from the midpoint or from 3 m, a look
        // from where the Sim stands, a reachable jig spot, a free object of the same kind for an autonomous action, EA's own
        // elevator calls earlier, a flag wait capped). The 19 EA bug fix twins (sendhomenull, sibstale, horsejumploop,
        // tvdisclisten, fryertarget, weatherstonestuck, fertilitybuff, celebwaitreact, celebimpress, npcshowautonomy, beeperend,
        // inusesweep, siteatchair, napseat, tileguard, penwait, portalask, fglnadjroom, fglropfloor) are default ON instead.
        // Never the twins that overlap or clip Sims, skip an animation, push, reset or end an action: autographfanhh (cancels
        // the ask), showstagereleasehh (pushes a death), boxstallwaithh (ends a possibly ordered action), sinkfreehh (dishes
        // handed in), fridgelinehh (no route-fail animation, clicked order retried), ladderkeephh / spiralkeephh (portal clip),
        // sharelanes*, *sharehh, lanewaitspothh, stair*hh, doorstophh, standwait*hh, linestalehh, mopclaimhh, ladderfootshoohh
        // stay household-exempt. An ini entry for the twin still wins.
        static readonly Dictionary<string, bool> sHhTooTwins = HhTooTwins("flagwaithh", "fglsocialmidhh", "fglnsaneanyhh",
            "viewlenienthh", "socialreachhh", "lineswitchhh", "bathtwinhh", "elevholdhh", "elevparkedhh");
        static Dictionary<string, bool> HhTooTwins(params string[] names)
        {
            Dictionary<string, bool> d = new Dictionary<string, bool>();  // HashSet is not in the game's mscorlib
            foreach (string n in names) d[n] = true;
            return d;
        }

        // The tuning default of a switch name (no table entry).
        static bool SwDefault(string name)
        {
            if (sHhTooTwins.ContainsKey(name) && HouseholdTooOn()) return true;
            switch (name)
            {
                case "savestackmap": return false;  // SaveStackHooks.cs (docs/1016 §9): off until its game tests have passed
                case "farsimchild": case "farsimbeeper": case "farwakenosim": return false;  // FarChildBeeper.cs (docs/1041 §3-§4): off until the game test far-cb-take-sv has passed
                case "traitweights": return Instantiator.kTraitWeights;  // EA bug fix, off (TraitWeights.cs, docs/2092)
                case "gohome": return Instantiator.kGoHomeShortcut;
                case "visitarrive": return Instantiator.kVisitArrive;
                case "visitonlot": return Instantiator.kVisitOnLot;
                case "gohomeshell": return Instantiator.kGoHomeShell;
                case "rabbithole": return Instantiator.kBuildingTripShortcut;
                case "visit": case "visitlot": case "gotolot": case "gotocommunity": return Instantiator.kLotTripShortcut;
                case "rabbitholedirect": return Instantiator.kRabbitHoleDirect;
                case "rhoutside": return Instantiator.kRhOutside;
                case "unseenlanesnap": return Instantiator.kUnseenLaneSnap;
                case "unseenlegsnap": return Instantiator.kUnseenLegSnap;
                case "broadcast": return Instantiator.kBroadcasterThrottle;
                case "stagedarrival": return Instantiator.kStagedArrival;
                case "icecreamdirect": return Instantiator.kIceCreamDirect;
                case "nearvenue": return Instantiator.kNearVenue;
                case "virtualhome": return Instantiator.kVirtualHomeShortcut;
                case "failreplan": return Instantiator.kNoRouteFailWalkOffscreen;
                case "watchdog": return Instantiator.kStuckWatchdog;
                case "watchdogidle": return Instantiator.kStuckWatchdogIdle;
                case "watchdogocean": return Instantiator.kStuckWatchdogOcean;
                case "watchdogfailcap": return Instantiator.kStuckWatchdogFailCap;
                case "backoff": return Instantiator.kRouteFailureBackoff;
                case "stations": return Instantiator.kNoStationDetourOffscreen;
                case "portaladaptorleak": return Instantiator.kPortalAdaptorLeak;
                case "casgrid": case "casmemo": return Instantiator.kCasGrid;
                case "castfill": return Instantiator.kCastFill;
                case "castquick": return Instantiator.kCastQuick;
                case "castcolornow": return Instantiator.kCastColorNow;
                case "cartrip": return Instantiator.kCarTrip;  // CarTrip.cs (docs/693): an unseen NPC's car drive ended mid-trip at the leg end, EA's get-out follows, off
                case "agingscan": return Instantiator.kAgingScan;  // EaCaches.cs (docs/746): IsSomeActiveSimAging answered false with no save lock held, off
                case "startdup": return Instantiator.kStartDup;  // EaCaches.cs (docs/746): duplicate saved alarms / broadcasters re-added at OnStartup dropped, ON (EA intent, 2026-12-21)
                case "activeactornull": return Instantiator.kActiveActorNull;  // EaCaches.cs (docs/746): four world-alarm sites with no active Sim, ON (EA intent, 2026-12-21)
                case "cartriplog": return Instantiator.kCarTripLog;  // CarTrip.cs: measure NPC drives, count what cartrip would cut, off
                case "npcstallendlog": return Instantiator.kNpcStallEndLog;  // NpcStallEndLog.cs (docs/719 �9): npcstallend's cancel step log, off
                case "npcloopexit": return Instantiator.kNpcLoopExit;  // NpcLoopExit.cs (docs/719): EA's 3 h NPC loop exit reads the current local-autonomy state, off
                case "posturecastguard": return Instantiator.kPostureCastGuard;  // PostureCastGuard.cs (docs/719): unchecked posture casts take EA's nearest branch, NPCs, off
                case "posturecastguardhh": return Instantiator.kPostureCastGuardHousehold;  // PostureCastGuard.cs: the same for household and selected Sims, off
                case "houseboatnodest": return Instantiator.kHouseboatNoDest;  // HouseboatNoDest.cs (docs/2006): logging only, dumps the routing state of a Sim whose plans from one spot all end with no destination, off
                case "lanewaitspot": return Instantiator.kLaneWaitSpot;  // LaneWaitSpot.cs (docs/686 §49): a lane wait whose waiting-spot walk has a failed plan waits where the Sim stands instead of failing the route
                case "celebwaitreact": return Instantiator.kCelebWaitReact;  // ON in the v0.3.4 RC CelebrityFans.cs (docs/701): stale celebrity waiting-to-react entries cleared, NPC pairs
                case "celebwaitreacthh": return Instantiator.kCelebWaitReactHousehold;  // CelebrityFans.cs: the same with a household or selected Sim, ON since 2026-12-16 (EA bug fix, R6)
                case "autographfan": return Instantiator.kAutographFan;  // ON in the v0.3.4 RC CelebrityFans.cs (docs/701): individual autograph ask tests the autographer, NPC pairs
                case "celebimpress": return Instantiator.kCelebImpress;  // ON in the v0.3.4 RC CelebrityImpress.cs (docs/701 §2.3): impress meter skipped on a celebrity out of SocializingPosture (seated social), NPC pairs
                case "celebimpresshh": return Instantiator.kCelebImpressHousehold;  // CelebrityImpress.cs: the same with a household or selected Sim (needs celebimpress), ON since 2026-12-16 (EA bug fix, R6)
                case "autographfanhh": return Instantiator.kAutographFanHousehold;  // CelebrityFans.cs: the same with a household or selected Sim, off
                case "lanewaitspothh": return Instantiator.kLaneWaitSpotHousehold;  // LaneWaitSpot.cs: lanewaitspot for household and selected Sims too
                case "spatialcache": return Instantiator.kSpatialCache;
                case "routablecache": return Instantiator.kRoutableCache;
                case "stuckcheckbusy": return Instantiator.kStuckCheckBusy;
                case "stuckcheckasync": return Instantiator.kStuckCheckAsync;
                case "safespotcap": return Instantiator.kSafeSpotCap;
                case "farthestsorted": return Instantiator.kFarthestLotSorted;
                case "indoorcap": return Instantiator.kIndoorPositionCap;
                case "fastreftable": return Instantiator.kFastRefTable;
                case "cachedreflection": return Instantiator.kCachedReflection;
                case "motivebar": return Instantiator.kMotiveBarImageCache;
                case "buffgrid": return Instantiator.kBuffGridInPlace;
                case "motivetrigflip": return Instantiator.kMotiveTrigFlip;  // MotiveTrigFlip.cs (docs/5200): an overlapping motive buff trigger no longer adds a moodlet a later trigger removes in the same update (vampire thirst -81, fairy aura -51/-50), ON
                case "moodferalgate": return Instantiator.kMoodFeralGate;  // MoodLerpGate.cs (docs/5201): the mood lerp's werewolf check sends kMoodTransformation only after a queued transformation, and only werewolves in human form are tried, ON
                case "moodlerpgate": return Instantiator.kMoodLerpGate;  // MoodLerpGate.cs (docs/5201): the active Sim's per-frame MoodChanged / World.UpdateMoodState only when mood, UI axes or a motive bar moved (or once a sim minute), ON
                case "plumbbobfade": return Instantiator.kPlumbbobFade;  // MoodLerpGate.cs (docs/5201): no 0 s plumbbob tint re-send on same-band frames, so EA's 0.5 s colour fade plays, ON
                case "buffgridtick": return Instantiator.kBuffGridTick;
                case "buffgridreuse": return Instantiator.kBuffGridReuse;
                case "namecache": return Instantiator.kSimNameCache;
                case "detailprio": return Instantiator.kDetailPriorityCache;
                case "hoursmemo": return Instantiator.kHoursMemo;
                case "venuememo": return Instantiator.kVenueMemo;
                case "venuememoverify": return false; // verify switch: test runs only
                case "permamemo": return Instantiator.kPermaMoodletMemo;  // exact memo, off (ExactMemos.cs, docs/245 §5 H)
                case "buffremovenoop": return Instantiator.kBuffRemoveNoOp;  // exact early-out, off (ExactMemos.cs, docs/95 §5.5)
                case "catnamecache": return Instantiator.kCatalogNameCache;  // exact memo, off (ExactMemos.cs, docs/96 B2)
                case "autroommemo": return Instantiator.kAutonomyRoomMemo;  // exact memo, off (AutRoomMemo.cs, docs/97 §7 H2)
                case "autslicetime": return Instantiator.kAutonomySliceTime;  // measure only, off (AutRoomMemo.cs, docs/97 §7 H5)
                case "invcache": return Instantiator.kPortalInvocationCache;  // exact, off (ScriptHotSpots.cs, docs/115)
                case "zdemptyout": return Instantiator.kZombieDanceEmptyOut;  // exact early-out, off (WriterMemos.cs, docs/275 Z1)
                case "decaymemo": return Instantiator.kDecayMultMemo;  // exact memo, off (WriterMemos.cs, docs/275 M1)
                case "zdemptyoutverify": case "decaymemoverify": return false; // verify switches: test runs only
                case "permamemoverify": case "catnamecacheverify": case "autroommemoverify": case "invcacheverify": return false; // verify switches: test runs only
                case "caneearly": return Instantiator.kCaneEarlyOut;
                case "tooltipthrottle": return Instantiator.kTooltipThrottle;
                case "detailprioverify": case "hoursmemoverify": return false; // verify switches: test runs only, no tuning
                case "safespotreuse": return Instantiator.kSafeSpotReuse;
                case "safespotreuseverify": return false; // verify switch: test runs only
                case "wildflowerprobe": return Instantiator.kWildflowerProbe;
                case "wildflowertask": return Instantiator.kWildflowerTask;
                case "doormirror": return Instantiator.kDoorMirror;
                case "autshadow": return Instantiator.kAutShadow || IniUnseen();
                case "imageshaasync": return Instantiator.kImageShaAsync;  // ON in the v0.3.4 RC (AutShadow.cs ModuleCheck, docs/712)
                case "autoffenv": case "autoffbcast": case "autoffdry": return false; // docs/208 offload Mode R (AutOffload.cs): test runs only
                // docs/208 §8 apply switches: unset read true here (default branch) while the agent showed them off
                case "autoffenvapply": case "autoffbcastapply": case "autoffnoref": return false;
                case "autoffunseen": return false; // docs/208 §10 unseen-only gate on the env / bcast apply (only acts with the apply switches)
                case "envlistmemo": case "bcposdry": return false; // docs/274 R1 / R2 dry probes (EnvBcProbes.cs): counts only, test runs
                case "envlistmemoapply": case "envlistmemoverify": return false; // docs/274 §9 R1 apply (unseen NPCs only) + sampled verify: test runs
                case "envlistmemoexact": case "envscancost": return false; // docs/274 §11 R1 exact (every Sim, the game's own scan) + env scan cost counters: test runs
                case "autofftick": return false; // docs/206 §15 Mode R tick item: test runs only
                case "autofft2": case "autofft2ic": case "autofflot": return false; // docs/208 §9 Mode R items (tier-2 rows, closest lot): test runs only
                case "autt2inuse": case "autt2fire": case "autt2dragwarm": return false; // docs/219 §3.1 tier-2 P1 worker guards + drag pre-warm (AutShadow.cs): test runs only
                case "autt2drag": case "autt2cache": case "autt2tuning": case "autt2lod": return false; // docs/126 §3 tier-2 H7-H10 worker hooks (AutShadow.cs): test runs only
                case "autt2cewarm": case "autt2frontdoor": case "autt2suite": return false; // tier-2 P2 pre-warm and guards (AutShadow.cs): test runs only
                case "autt2callpet": return false; // tier-2 P3 CallPet worker-owned picker list (AutShadow.cs): test runs only
                case "autt2l0": return false;  // tier-2 L0 local-phase probe (AutLocalProbe.cs): measurement only, test runs
                case "autt2lcov": return false;  // docs/276 rank 5 piece 1: local-phase C2 split by the local allow-list (AutLocalProbe.cs, needs autt2l0): measurement only, test runs
                case "autt2local": return false;  // docs/276 rank 5 piece 2+: HouseholdToo local exact path (AutShadowLocalCore.cs); nothing reads it before piece 3, and it also needs [Experimental] HouseholdToo=1
                case "hhsearchprobe": return false;  // docs/276 §2.3 A household search-rate probe (HhSearchProbe.cs): measurement only, test runs
                case "autlive": return IniUnseen(); // docs/124 §17 go-live consume ([AutShadow] Mode=3): test runs, or ini Unseen=1
                case "autlivetune": return false; // docs/124 §3.1 tuning rule: drop a go-live result when an allow-listed pair's tuning fingerprint (AutLiveCore.TunFp) changed since the request (only acts with autlive); test runs only
                case "autliveseen": case "autliveseendry": return false; // docs/124 §17.12: with autseengame, a proven seen NPC takes the exact go-live path (dry: compare only); household and unknown scope never; test runs only
                case "autlivelod": return false; // docs/124 §3.1 LOD rule: drop a go-live result when Autonomy.mbHighLOD flipped since the request (only acts with autlive); test runs only
                case "autlivelate": return Instantiator.kAutLiveLate; // docs/217 L1 late consume (only acts with autlive)
                case "autliveguard": return Instantiator.kAutLiveGuard; // docs/124 §17.10 go-live cost guard (only acts with autlive)
                case "autunseenpace": return Instantiator.kAutUnseenPace; // docs/222 §8 unseen-direct pacing (only acts with autunseen)
                case "autunseenrh": return Instantiator.kAutUnseenRabbitHoleGame; // docs/222 §10 rabbit-hole pairs to the game's C1 (only acts with autunseen)
                // docs/222 §11.8 V6 (only act with autunseen): on with ini Unseen=1, as in the gate 2 credit arm (Rodney 2026-11-08:
                // ON in release, gate 2 BP +6.4 / IP +12.2 ms/s); a seen actor (household, selected) runs the game's own search
                case "autseengame": case "autunseenpacecredit": return IniUnseen();
                case "autunseencmp": return Instantiator.kAutUnseenCmp; // docs/222 §9 Dry per-definition compare (only with Dry + autunseen)
                case "autunseen": return IniUnseen(); // docs/222 unseen-direct go-live (only acts with autlive, acting): test runs, or ini Unseen=1
                case "replandefer": return Instantiator.kReplanDefer;
                case "replanspread": return Instantiator.kReplanSpread;
                case "autshadowverify": return false; // verify switch: test runs only
                case "overwatchspread": return Instantiator.kOverwatchSpread;
                case "overwatchchain": return Instantiator.kOverwatchChain;
                case "overwatchspreadverify": case "overwatchspreadfakeupstream": return false; // test runs only
                case "errortrapspread": return Instantiator.kErrorTrapSpread;
                case "errortrapspreadverify": case "errortrapspreadfakeupstream": case "errortrapspreaddiag": return false; // test runs only
                case "autledger": return false; // ledger probe switch (docs/51 mono ledger): test runs only
                case "unseenenv": return Instantiator.kUnseenEnvThrottle;
                case "unseenmotives": return Instantiator.kUnseenMotiveThrottle;
                case "unseenpark": return Instantiator.kUnseenPark;
                case "unseenbroadcast": return Instantiator.kUnseenBroadcastThrottle;
                case "unseenprobe": return false; // probe switch: test runs only
                case "wakeprobe": return false; // probe switch: test runs only (WakePark.cs, docs/211)
                case "unseencost": return false; // probe switch: test runs only (UnseenCost.cs, docs/227)
                case "unseenposcache": return true; // perf cache (UnseenTable.cs, docs/227 §7): on since v0.2.5 with [UnseenTable]
                case "unseentablecopy": return false; // A/B baseline (UnseenTable.cs, docs/227 §9): on = the per-tick copy of every row
                case "wakepark": return Instantiator.kWakePark;
                case "wakepoll": return Instantiator.kWakePoll;
                case "easpreadlots": return Instantiator.kEaSpreadLots;
                case "easpreadpets": return Instantiator.kEaSpreadPets;
                case "easpreaddecay": return Instantiator.kEaSpreadDecay;
                case "easpreadlotsverify": case "easpreaddecayverify": return false; // verify switches: test runs only
                case "unseencars": return Instantiator.kUnseenCarThrottle;
                case "routesrc": return Instantiator.kRouteSources;
                case "watchdoglockskip": return false;  // docs/247 §12.4, docs/250 §7.4: runtime only, default off
                // docs/250 §7.1 A1: OFF since rc1110b (2026-11-09) until the wdasync-fix-1110 tests (Instantiator.kWatchdogAsync)
                case "watchdogasync": return Instantiator.kWatchdogAsync;
                case "watchdogasyncshadow": return false;  // correctness arm only: re-runs each A1 check sync and counts mismatches
                case "detailprioexact": return Instantiator.kDetailPriorityExact;  // docs/605 §3 (DetailPrioExact.cs), exact, off
                case "dormantprobe": return false;  // log only: route plans, interaction starts, pulses and alarms of dormant-candidate lots per sim-hour (DormantProbe.cs, docs/630)
                case "callcensus": return false;  // log only: calls per sim-hour of the docs/589-590 speedup candidates, pass-through (CallCensus.cs, docs/584 §10)
                case "stcsocials": return false;  // proven-exact speedup, off until measured: GetSocialsForSTC's autonomous branch without its two redundant copies (SocialStc.cs, docs/584 §9)
                case "stcsocialscheck": return false;  // pure check for stcsocials: EA's method runs too, results compared (SocialStc.cs)
                case "motivebuf": return false;  // proven-exact speedup, off until measured: motive updates snapshot into a pooled list (MotiveBuf.cs, docs/584 §5)
                case "motivebufcheck": return false;
                case "buffbufcheck": return false;
                case "spotedgememo": return true;  // docs/636: IsPointInLotSafelyRoutable plans to the edge goals a full plan reached first; failure = EA's full call (exact)
                case "spotcut": return true;  // docs/635: a spotasync check's job gets the unseen-fallback MARK (deadline), a cut = no verdict
                case "spotbusydefer": return true;  // docs/635: a spotasync check whose tagged START was refused answers no verdict (no sync plan behind the worker's lock)
                case "unseenservicewait": return true;  // docs/635 (UnseenService88.cs): an unseen bar order waits for a server between orders instead of the linked hand-off
                case "spotasync": return true;  // docs/616: SafeSpot's full routability check of an unseen NPC as a watchdog-tagged async job (needs [RouteAsync] WatchdogKind2=1 or Kinds bit 2; uncut)
                case "routableasync": return Instantiator.kRoutableAsync;  // ON 2026-11-19 (Rodney), with [RouteAsync] Kinds=2: async PlanFromPoint only for unseen NPCs' IsPointInLotSafelyRoutable (RouteBackoff.cs, docs/584 §3)  // check for ts3native ilp_buffbuf: UpdateBuffs' delayed-buff list empty and consistent (MotiveBuf.cs, docs/584 §5)  // pure check for motivebuf: each snapshot compared with the game's copy (MotiveBuf.cs)
                case "tpdoorrights": return true;  // F1's unseen-teleport lot test by the Sim's own door rights, EA's one-way sentinel (UnseenTeleportGoal.cs, docs/584 §7)
                case "tpaptgoal": return true;  // F1: an unseen NPC's own home apartment / shell lot judged by the goal room only (hidden rooms still refused; UnseenTeleportGoal.cs, docs/584 §8)
                case "visitcar": return false;  // unseen NPC visits keep driving at EA's coin flip (UnseenVisitTrip.cs, docs/584 §1)
                case "visitwalkfinish": return false;  // unseen NPC still walking to a visit after 60 sim-min finishes at the lot (UnseenVisitTrip.cs, docs/584 §1)
                case "autlastsearch": return false;  // log only: each Sim's last autonomy search and its result, for the census (AutLive.cs, docs/584 §4)
                case "spotwaitattr": return false;  // log only (docs/641): slow lot-edge check waits split frame-bound vs job-bound (SpotWaitAttr.cs)
                case "jazzparamremap": return Instantiator.kJazzParamRemap;  // JazzParamRemap.cs, ON (EA intent, 2026-12-21)
                case "actdelay": return Instantiator.kActDelay;  // ActDelay.cs (docs/684): read-only probe of the time from queued to acting, off
                case "ceventstale": return Instantiator.kCEventStale;  // CEventStale.cs (docs/969): a career event alarm of a career the Sim left is dropped instead of running, ON (EA intent, 2026-12-21)
                case "schooloppkeep": return Instantiator.kSchoolOppKeep;  // SchoolOppKeep.cs (docs/972): leaving the part-time job no longer cancels the school's opportunity, ON (EA intent, 2026-12-21)
                case "ufplansplit": return false;  // log only: where a slow unseen-fallback plan's wall time goes (UnseenFallback.cs)
                case "balloondepth": return Instantiator.kBalloonDepth;  // BalloonDepth.cs (docs/970 �6): a depth error in an idle's thought-balloon pick gives no balloon instead of a Sim reset, every Sim, off
                case "followveh": return Instantiator.kFollowVeh;  // FollowVeh.cs (docs/886): deleted Sims dropped from a trip's follower list (ea-follower-vehicle-nre)
                case "followvehhh": return Instantiator.kFollowVehHh;
                case "stairchain": return Instantiator.kStairChain;  // ON in the v0.3.4 RC StairFlow.cs / StairChain.cs (docs/877): chained flights walked one into the next (no start / stop anim at any angle), stairflow's exit decision kept across the next portal
                case "stairchainhh": return Instantiator.kStairChainHousehold;  // the same for household and selected Sims, off (imported off; acts only with stairchain)
                case "servicefadewalk": return Instantiator.kServiceFadeWalk;  // ON in the v0.3.4 RC VhomeFadeWalk.cs (docs/783 §3): a seen service worker walks off before CleanUp's fade
                case "vhomefadewalk": return Instantiator.kVhomeFadeWalk;  // ON in the v0.3.4 RC VhomeFadeWalk.cs (docs/783): a seen townie whose go-home route fails walks toward an off-screen road spot before EA's fade
                case "portalbeamgone": return Instantiator.kPortalBeamGone;  // ON in the v0.3.4 RC Sib1205.cs (docs/982): a Sim reset on its way to an ancient portal is taken off the portal's routing list in Cleanup (EA: refused there for good), NPCs
                case "waterjumpgone": return Instantiator.kWaterJumpGone;  // ON in the v0.3.4 RC Sib1205.cs (docs/982): a Sim reset while drinking at a water jump is taken off its startle list in Cleanup, NPCs
                case "watchfirefail": return Instantiator.kWatchFireFail;  // ON in the v0.3.4 RC Sib1205.cs (docs/982): a WatchFire whose walk failed or was cancelled takes the Sim off the fire's watcher list (EA: never told to react to that fire again), NPCs
                case "gnomegrabwalk": return Instantiator.kGnomeGrabWalk;  // OldSib1205.cs (docs/986): GrabAngryGnome releases the Run and Sneak requests its Run added (EA takes back only the current style), NPCs
                case "snoopleak": return Instantiator.kSnoopLeak;  // OldSib1205.cs (docs/986): SnoopForClues releases its snoop walk after a reset and removes its discarded "snoop finished" alarm, NPCs
                case "oldsibhh": return Instantiator.kOldSibHh;  // household gate of gnomegrabwalk and snoopleak
                case "disposebase2": return Instantiator.kDisposeBase2;  // OldSib1205.cs (docs/986): base Dispose after MosquitoRepellent / FVShoppingRegister / ClothingPedestal / PetBowlBottomless.Dispose
                case "emptypick2": return Instantiator.kEmptyPick2;  // EmptyPick2.cs (docs/957): an empty pick EA null-checks right after ends on EA's null path instead of resetting the Sim, NPCs
                case "emptypick2hh": return Instantiator.kEmptyPick2Hh;  // household gate of emptypick2
                case "gypsyfishpick": return Instantiator.kGypsyFishPick;  // Sib3Fix1205.cs (docs/926): the fortune teller's fish pick stays in range (EA: GetInt inclusive, 1 fish pick in 21 throws and ends the visit's items)
                case "relicregalarm": return Instantiator.kRelicRegAlarm;  // Sib3Fix1205.cs (docs/926): a deleted relic register's daily alarm is removed from the Global manager (EA removes it from the lot's: it runs on the disposed register every day)
                case "crowdendalarm": return Instantiator.kCrowdEndAlarm;  // Sib3Fix1205.cs (docs/926): a show end removes the previous crowd clean-up alarm from the Global manager (EA: lot manager, no-op; crowd vanishes mid-show / NRE)
                case "bowlcosmicalarm": return Instantiator.kBowlCosmicAlarm;  // Sib3Fix1205.cs (docs/926): BowlingLane.StopTimers removes the cosmic alarms from the lot's manager (EA: Global, no-op; every lane reset adds a pair)
                case "alarmteardown2": return Instantiator.kAlarmTeardown2;  // AlarmSib1205.cs (docs/907): a rabbit-hole visit's / sprinkler play's stored alarm is removed when the interaction ends (EA never removes it: it later ends another interaction / re-arms forever), NPCs
                case "alarmteardown2hh": return Instantiator.kAlarmTeardown2Hh;  // household gate of alarmteardown2 (rabbit-hole alarms)
                case "disposebase3": return Instantiator.kDisposeBase3;  // AlarmSib1205.cs (docs/907): GameObject.Dispose after PinballMachine / PinballMachineDecades / BBallArcade.Dispose (EA calls base.Destroy() instead)
                case "beehivealarm": return Instantiator.kBeehiveAlarm;  // AlarmSib1205.cs (docs/907): BeekeepingBox.ProduceHoney removes its honey alarm in the manager that holds it (EA removes it in the wrong one: one more repeating alarm per full harvest)
                case "sibstalehh": return Instantiator.kSibStaleHh;  // household gate of portalbeamgone, waterjumpgone and watchfirefail
                case "stairadj": return Instantiator.kStairAdj;  // ON in the v0.3.4 RC StairNear.cs (docs/876): a failed plan to an object by a stair landing is made again with the landing's keep-clear area ignored
                case "stairadjhh": return Instantiator.kStairAdjHh;  // the same for household and selected Sims, off (imported off; acts only with stairadj)
                case "stairobjpass": return Instantiator.kStairObjPass;  // ON in the v0.3.4 RC StairNear.cs: stairs with every lane end obstructed by an object are walked (EA's fallback lane) instead of failing the route
                case "stairobjpasshh": return Instantiator.kStairObjPassHh;  // the same for household and selected Sims, off (imported off; acts only with stairobjpass)
                case "stairreset": return Instantiator.kStairReset;  // ON in the v0.3.4 RC StairNear.cs: a stair walk on stairs that are gone or hidden ends (EA failsafe reset); camera stair mode off after a reset mid-walk
                case "stairresethh": return Instantiator.kStairResetHh;  // the same for household and selected Sims, off (imported off; acts only with stairreset)
                case "forcedtraitroom": return Instantiator.kForcedTraitRoom;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SimbotWater.cs, docs/2025)
                case "forcedtraitroomhh": return Instantiator.kForcedTraitRoomHh;  // the same for household and selected Sims, on (EA bug)
                case "simbotwatergate": return Instantiator.kSimbotWaterGate;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SimbotWater.cs, docs/2025)
                case "simbotwatergatehh": return Instantiator.kSimbotWaterGateHh;  // the same for household and selected Sims, on (EA bug)
                case "transformbakeonce": return Instantiator.kTransformBakeOnce;  // TransformBakeOnce.cs (docs/4203): a transformed Sim's clothing spin by reason bakes its transform outfit once (the spin helper's bake) instead of up to three times; a refused change no longer rebakes it, ON
                case "hydrophobicwaterplay": return Instantiator.kHydrophobicWaterPlay;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SimbotWater.cs, docs/2025)
                case "hydrophobicwaterplayhh": return Instantiator.kHydrophobicWaterPlayHh;  // the same for household and selected Sims, on (EA bug)
                case "mermaidhydrophobic": return Instantiator.kMermaidHydrophobic;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SimbotWater.cs, docs/2025)
                case "mermaidhydrophobichh": return Instantiator.kMermaidHydrophobicHh;  // the same for household and selected Sims, on (EA bug)
                case "moveapplyguard": return Instantiator.kMoveApplyGuard;  // OFF in v0.3.6, MoveApplyGuard.cs (docs/2022): an exception in GameplayMovingModel.Apply is logged and the Move dialog and "Processing" are closed (EA leaves both up for good); no rollback
                case "whackwatchnull": return Instantiator.kWhackWatchNull;  // ON in the v0.3.4 RC Stab1205.cs (docs/993): WhackASupernatural.Watch ends like EA's loop condition when the player left during the wait (EA NullReferenceException), every Sim
                case "horsejumploop": return Instantiator.kHorseJumpLoop;  // ON in the v0.3.4 RC Stab1205.cs (docs/993): a cavaletti Jump that never ran is cleaned up without EA's next-jump continuation (unbounded Cleanup re-entry, StackOverflowException), NPC riders
                case "horsejumploophh": return Instantiator.kHorseJumpLoopHh;  // the same for household and selected riders
                case "errfirstlog": return Instantiator.kErrFirstLog;  // Stab1205.cs (docs/993): each script error's type and message noted before the handler runs, diagnostics only, off
                case "cleandefer": return Instantiator.kCleanDefer;  // CleanDefer.cs (docs/686 §45): a Sim's own pick to clean a toilet waits while other Sims wait for that toilet, NPCs, ON (2026-11-28 import)
                case "cleandeferhh": return Instantiator.kCleanDeferHh;  // CleanDefer.cs: the same for household and selected Sims (stands alone), ON (2026-11-28 import)
                case "cleandeferlog": return Instantiator.kCleanDeferLog;  // CleanDefer.cs: one line per deferred, would-be, ordered or capped clean
                case "seatclash": return Instantiator.kSeatClash;  // SeatClash.cs (docs/686 §42): chairs held from pick to seat, push wait ends after the shared grace, NPCs, ON (2026-11-28 import)
                case "seatclashhh": return Instantiator.kSeatClashHh;  // SeatClash.cs: the same for household and selected Sims (stands alone), ON (2026-11-28 import)
                case "seatclashlog": return Instantiator.kSeatClashLog;  // SeatClash.cs: one line per failed seat approach, push wait and changed pick
                case "seatclasharrive": return Instantiator.kSeatClashArrive;  // SeatClash.cs: the "taken on arrival" part (holds, repick, early end of a doomed approach), not proven, off
                case "mopclaim": return Instantiator.kMopClaim;  // MopClaim.cs (docs/686 §43): a puddle being mopped is held, another Sim's own pick takes a free puddle or ends quietly, NPCs, ON (2026-11-28 import)
                case "mopclaimhh": return Instantiator.kMopClaimHh;  // MopClaim.cs: the same for household and selected Sims (stands alone), off
                case "mopclaimlog": return Instantiator.kMopClaimLog;  // MopClaim.cs: one line per pick of a held puddle and per failed mop run
                case "familybath": return Instantiator.kFamilyBath;  // FamilyBath.cs (docs/686 §44): household members may enter a room with shower / bath / toilet privacy for another fixture, NPC households, off (changes an EA rule)
                case "familybathhh": return Instantiator.kFamilyBathHh;  // FamilyBath.cs: the same for the active household (stands alone), ON (2026-11-28 import)
                case "familybathlog": return Instantiator.kFamilyBathLog;  // FamilyBath.cs: one line per new answer; counts the would-be passes with the switches off
                case "unloaddesim": return Instantiator.kCloudedDesimStub;  // UnloadDesim.cs: Sim-blocked unload stub (docs/370 sec. 42)
                case "cloudedvisit": return Instantiator.kCloudedVisit;  // VisitWant.cs: a refused visit brings the resident back
                case "clouddesimreturn": return Instantiator.kCloudedDesimReturn;  // DesimReturn.cs: NPCs the unload stub removed come back
                case "farrebuildunseen": return Instantiator.kFarRebuildUnseen;  // FarSimRebuild.cs
                case "clouddesimwake": return Instantiator.kCloudedDesimWake;  // FarSimRebuild.cs
                case "cloudedrecloudroutewait": return Instantiator.kCloudedRecloudRouteWait;  // CloudedRecloud.cs
                case "cloudedrecloudidsslice": return Instantiator.kCloudedRecloudIdsSlice;  // CloudedRecloud.cs
                case "cloudedrecloudstampshadow": return Instantiator.kCloudedRecloudStampShadow;  // CloudedIdentity.cs
                case "cloudedrecloudstampdecide": return Instantiator.kCloudedRecloudStampDecide;  // CloudedIdentity.cs
                case "cloudedresortstaff": return Instantiator.kCloudedResortStaff;  // CloudedResortStaff.cs
                case "cloudedresortguests": return Instantiator.kCloudedResortGuests;  // CloudedResortGuests.cs
                case "cloudedrecloudfarroute": return Instantiator.kCloudedRecloudFarRoute;  // CloudedRecloud.cs
                case "cloudedtakeoutenddefer": return Instantiator.kCloudedTakeoutEndDefer;  // CloudedRecloud.cs
                case "cloudedrecloudmarkerlast": return Instantiator.kCloudedRecloudMarkerLast;  // CloudedRecloud.cs
                case "clouddesimtied": return Instantiator.kCloudedDesimTied;  // FarSimRebuild.cs
                case "desimrefs": return Instantiator.kDesimRefs;  // DesimRefs.cs: removed NPC bodies leave EA's exited situations and ownerless wish timers
                case "cloudedossituations": return Instantiator.kCloudedOsSituations;  // CloudedOtherSimsSituationScope.cs, DhKeeps
                case "desimsitkeep": return Instantiator.kDesimSitKeep;  // DesimRefs.cs: an NPC in a running party or welcome wagon keeps its body
                case "clouddesimkeep": return Instantiator.kCloudedHomesKeepOccupied;  // DesimReturn.cs: our own re-clouds leave occupied homes loaded
                case "unloaddesimfar": return Instantiator.kUnloadDesimFar;  // UnloadDesim.cs UdHandOff + FarTake.cs: far-Sim takes non-household Sims before an unload (docs/385), off
                case "farsimsearch": return Instantiator.kFarSimSearch;  // FarSimSearch.cs: a household opportunity search may make one far Sim live
                case "farsimbuffs": return Instantiator.kFarSimBuffs;  // FarBuff.cs: Sims with plain timed moodlets may go far
                case "farsimoccult": return Instantiator.kFarSimOccult;  // FarSimWho.cs: ON lets occults and aliens go far
                case "recloudrefusalrelease": return Instantiator.kRecloudRefusalRelease;  // FarTake.cs UhRefused: a final re-cloud refusal gives the lot's far takes back
                case "unloaddesimhomewake": return Instantiator.kUnloadDesimHomeWake;  // FarSimT4.cs Ft4Frame: a held clouding take whose home is in wakes (gap2-rerun4, docs/405 §23), off
                case "unloaddesimfarwake": return Instantiator.kUnloadDesimFarWake;  // FarSimT4.cs Ft4Frame + FarTake.cs: clouding takes wake on the clouding radius (docs/410 S3)
                case "unloaddesimfarblock": return Instantiator.kUnloadDesimFarBlock;  // FarTake.cs UhTick: taken visitors held at home (docs/410 S4); OFF: S4 needs a liveness check (docs/1002 G4)
                case "householdtargets": return Instantiator.kHouseholdTargets;  // CloudedRecloud.cs HwIdLot, CloudedSaveLoad.cs CslStage, CareerLogic.cs
                case "cloudedsaveloadnpc": return Instantiator.kCloudedSaveLoadNpc;  // CloudedSaveLoad.cs + UnloadDesim.cs: NPC homes deferred on save load (docs/370 §10.2, docs/410 S6)
                case "unloaddesimfarsave": return Instantiator.kUnloadDesimFarSave;  // FarSimT4.cs Ft4Flush: save / travel flush keeps clouding far takes held (docs/410 S2)
                case "hhbodiless": return Instantiator.kHouseholdBodyRepair;  // DesimSave.cs HhbSave: repair or reset a household Sim left without a body before a save
                case "lostsimkeep": return Instantiator.kLostSimKeep;  // LostSim.cs: rebuild noted bodiless Sims on load
                case "repairlostsim": return Instantiator.kRepairLostSim;  // DesimSave.cs DsRepair: repair a Sim the save cannot rebuild
                case "recreatelostsim": return Instantiator.kRecreateLostSim;  // DesimSave.cs DsRecreate
                case "clearnpc": return Instantiator.kClearLostNpc;  // ClearNpc.cs: an NPC that stays unreadable is cleared from the save
                case "directsimitems": return Instantiator.kDirectSimItems;  // DirectSave.cs (docs/1004 §8)
                case "directsimsave": return Instantiator.kDirectSimSave;  // DirectSave.cs (docs/1004)
                case "farrhl1": return Instantiator.kFarRhL1;  // FarCareerL1.cs: far-rh L1 completion (docs/406 §9.6), default ON (clouding fold)
                case "farcareer": return Instantiator.kFarCareer;  // FarCareer.cs: far-Sim career step (docs/406 §8.8), ON with the clouding fold, inert without farsimt4
                case "cloudedcreatedetect": return Instantiator.kCloudedCreateDetect;  // CloudedCreate.cs: root creation detector for clouded lots (docs/370 §49), off
                case "cloudedleftovers": return Instantiator.kCloudedLeftovers;  // CloudedLeftovers.cs (docs/2016 part 3, Rodney 2026-12-24)
                case "cloudedownedhold": return Instantiator.kCloudedOwnedHold;  // CloudedOwnedHold.cs (docs/2016): household-owned objects keep their lot in
                case "cloudedborn": return Instantiator.kCloudedBorn;  // CloudedBorn.cs: born-paged mark and fill (docs/370 P2)
                case "cloudedcatchup": return Instantiator.kCloudedCatchUp;  // CloudedCatchUp.cs: page-in catch-up of per-object sim time (docs/370 sec. 54)
                case "cloudedrecloudauto": return Instantiator.kCloudedRecloudAuto;  // docs/416 in-play trigger
                case "cloudedvisitorcount": return Instantiator.kCloudedVisitorCensus;  // CloudedVisitorCount.cs (docs/12387): counts only, test only
                case "cloudedrecloudhomes": return Instantiator.kCloudedRecloudHomes;  // docs/416 sec. 6: the trigger may take NPC homes too
                case "cloudedrecloudroutecross": return Instantiator.kCloudedRecloudRouteCross;  // docs/416 sec. 8
                case "cloudedrecloudnpccancel": return Instantiator.kCloudedRecloudNpcCancel;
                case "cloudedrecloud": return Instantiator.kCloudedRecloud;  // CloudedRecloud.cs: re-cloud on demand (docs/370 21), harness ops only in RC1
                case "cloudedtokenprune": return Instantiator.kCloudedTokenPrune;  // TokenPrune.cs: epoch prune of dead re-cloud tokens, seen-set prune, world-quit clears (docs/370 §242)
                case "cloudedrecloudunits": return Instantiator.kCloudedRecloudUnits;  // CloudedRecloudUnit.cs: houseboat unit re-cloud (docs/370 §78.2), harness ops recloud-unit*  // CloudedRecloud.cs: re-cloud on demand (docs/370 21), harness ops only in RC1
                case "cloudedcarrysave": return Instantiator.kCloudedCarrySave;  // CloudedCarry.cs: save-load deferred lots carried into a game save unpaged (docs/1001)
                case "cloudedsaveload": return Instantiator.kCloudedSaveLoad;  // CloudedSaveLoad.cs: save loads defer listed community lots and bind them at page-in (docs/370 10.1)
                case "farscene": return Instantiator.kFarScene;  // FarScene.cs: scene proof of concept (F2 of the far-Sim liveness design), needs farview
                case "farsceneact": return Instantiator.kFarSceneAct;  // FarSceneAct.cs: activity table (F7 of the far-Sim liveness design), needs farscene
                case "farscenegroup": return Instantiator.kFarSceneGroup;  // FarGroup.cs: groups and all ages (F5), needs farscene
                case "farscenelease": return Instantiator.kFarSceneLease;  // FarLease.cs: return to far when the camera leaves (F4)
                case "farscenepacks": return Instantiator.kFarScenePacks;  // FarSceneAct.cs: pack rows of the activity table (F8), needs farsceneact
                case "farsceneyard": return Instantiator.kFarSceneYard;  // FarSceneYard.cs: home-lot scenes (F12 of the far-Sim liveness design), needs farscene
                case "farview": return Instantiator.kFarView;  // FarView.cs: view tracker (F1 of the far-Sim liveness design), reads only
                case "farsimfloor": return Instantiator.kFarSimFloor;  // Liveness.cs: live-NPC floor near the viewers (docs/1002 G1)
                case "farsimvisitt4": return Instantiator.kFarSimVisitT4;  // Liveness.cs: T4 visits to the household (docs/1002 G2)
                case "fartakete": return Instantiator.kFarTakeTeenElder;  // FarTakeAge.cs: far-take also takes teen and elder NPCs (docs/1056)
                case "farwalk": return Instantiator.kFarWalk;  // FarWalk.cs: far Sims walk across a close settled view (F3, docs/handoff/farsim-liveness-design-1218.md)
                case "farviewcars": return Instantiator.kFarViewCars;  // FarWalk.cs: cars on the viewed road, frame only (F6)
                case "farschoolbus": return Instantiator.kFarSchoolBus;  // FarSchoolBus.cs: ambient school bus across a settled road view (F9 option A), nothing saved
                case "farsimaway": return Instantiator.kFarSimAway;  // Liveness.cs: G1-G3 also take residents of a home that stays out (return-table F2, docs/handoff/far-liveness-f2-1213.md)
                case "npcpartyhost": return Instantiator.kNpcPartyHostWake;  // Liveness.cs: far NPC party host woken at home (docs/1002 G3)
                case "clubkeep": return Instantiator.kClubKeep;  // Liveness.cs: Social Clubs ids stay T3 at most (docs/1002 G5)
                case "eventcrowd": return Instantiator.kEventCrowd;  // EventCrowd.cs: festivals in view get EA's number of Sims from far, removed, parked and homeless Sims (docs/handoff/event-crowds-1212.md)
                case "livecensus": return Instantiator.kLiveCensus;  // LiveCensus.cs: world-liveness census (docs/1002 §4), test-only, logs only
                case "cloudedcensus": return Instantiator.kCloudedCensus;  // CloudedCensus.cs: must-load census at world load, logs only
                case "doorshare": return Instantiator.kDoorShare;  // DoorShare.cs (docs/674): mark Sim-independent door answers for ts3native [RouteSnap] DoorShare, off
                case "doorbumpdedup": return Instantiator.kDoorBumpDedup;  // ON in the v0.3.4 RC NpcPop.cs (docs/997): DoorGen sends no bump for a greeting / Household.Add / FillInWorldRole call that changed nothing
                case "sendhomenull": return Instantiator.kSendHomeNull;  // ON in the v0.3.4 RC NpcPop.cs (docs/997): SendSimHome's instantiate-at-home branch checks for a null Sim (NPCs)
                case "sendhomenullhh": return Instantiator.kSendHomeNullHousehold;  // NpcPop.cs (docs/997): household and selected Sims too, OFF (teleport, docs/1024)
                case "instnullguard": return Instantiator.kInstNullGuard;  // ON in the v0.3.4 RC NpcPop2.cs (docs/997 �5): AddRoommate.Execute / Urnstone.GhostSpawn end cleanly after a null instantiate instead of throwing
                case "servicesloopguard": return Instantiator.kServicesLoopGuard;  // ON in the v0.3.4 RC NpcPop2.cs (docs/997 �6, #905 family): one throwing service no longer ends the services task
                case "servicerobotnull": return Instantiator.kServiceRobotNull;  // ON in the v0.3.4 RC NpcPop2.cs (docs/997 �6): CreateOrUpdateServiceNpc answers null for a null robot / NPC description
                case "npcpopcensus": return Instantiator.kNpcPopCensus;  // NpcPop.cs (docs/997): role / instantiation churn census, one line per sim day, log only, off
                case "doorgen": return Instantiator.kDoorGen;  // DoorGen.cs: bump ts3native's door generation when a door answer input changes (DoorMemoX=3)
                case "alarmtime": case "boatreplanlog": case "owresettime": case "synctime": return false; // docs/247 §9: logging, hooks only with kHitchCauseHooks
                case "legreplanskip": return Instantiator.kLegReplanSkip;
                case "bouncermemo": return Instantiator.kBouncerMemo;
                case "bouncerskip": return Instantiator.kBouncerSlotSkip;
                case "bouncerplace": return Instantiator.kBouncerPlace;  // docs/633 (RouteSources.cs), unseen bouncer placed on its slot, off
                case "idlememo": return Instantiator.kIdlePlanMemo;
                case "stuckchecknear": return Instantiator.kStuckCheckNear;
                case "failrepeat": return Instantiator.kFailRepeat;
                case "jobyield": return Instantiator.kJobYield;
                case "ladderfootshoo": return Instantiator.kLadderFootShoo;  // LadderFoot.cs (docs/183 §9): Sims standing on the lane ends of a ladder or stair that a failed plan needs are asked to step away the game's way, then the plan is made once more, off
                case "ladderfootshoohh": return Instantiator.kLadderFootShooHousehold;  // LadderFoot.cs (docs/183 §9): ladderfootshoo for household and selected Sims too (as planner and as the Sim asked), off
                case "jobyieldroad": return Instantiator.kJobYieldRoad;
                case "jobyieldroadow": return Instantiator.kJobYieldRoadOw;
                case "jobyieldspawn": return Instantiator.kJobYieldSpawn;
                case "jobyieldready": return Instantiator.kJobYieldReady;
                case "readyowndone": return Instantiator.kReadyOwnDone;  // docs/664 (RouteBackoff.cs AsyncWait), needs jobyieldready, ON in v0.3.5
                case "jobyieldfp": return Instantiator.kJobYieldFp;
                case "drivertaskasync": return Instantiator.kDriverTaskAsync;
                case "stuckcheckown": return Instantiator.kStuckCheckOwn;
                case "overwatchstuckslice": return Instantiator.kOverwatchStuckSlice;
                case "seasonmarkercache": return Instantiator.kSeasonMarkerCache;
                case "safespotyield": return Instantiator.kSafeSpotYield;
                case "safespotplanyield": return Instantiator.kSafeSpotPlanYield;
                case "disposespread": return Instantiator.kDisposeSpread;
                case "overwatchstucknotice": return Instantiator.kOverwatchStuckNoticeSummary;
                case "owresethidden": return Instantiator.kOwResetHidden;  // OverwatchNotice.cs (docs/552 sec 13), off
                case "owresethiddenhhx": return Instantiator.kOwResetHiddenHhExempt;  // OverwatchNotice.cs (review 2026-12-03): household, selected and unknown-scope Sims exempt from owresethidden, off
                case "rhexitshareclear": return Instantiator.kRhExitShareClear;  // RhExitShare.cs (review 2026-12-03): grant times cleared at world load, ON
                case "preplancb": return Instantiator.kPrePlanCallback;
                case "preplancbgreet": return Instantiator.kPrePlanCallbackGreet;  // RouteBackoff.cs GreetDoorsHere (docs/185 sec 5.2), ON in the v0.3.5 RC
                case "stuckcheckcap": return Instantiator.kStuckCheckCap;
                case "owprobeplans": return Instantiator.kOverwatchIgnoreStuckProbes;
                case "owprobespawn": return Instantiator.kOverwatchIgnoreSpawnProbes;  // OverwatchProbe.cs (docs/2075): spawn-spot probes hidden from Overwatch too, off
                case "unseenfbstuck": return Instantiator.kUnseenFallbackStuck;
                case "levelpin": return Instantiator.kLevelPin;  // off (LevelPin.cs, docs/699; needs ts3native [LevelPin])
                case "levelpinhh": return Instantiator.kLevelPinHousehold;  // off (LevelPin.cs; needs levelpin)
                case "unseenfbplan": return Instantiator.kUnseenFallbackPlan;
                case "unseenfbteleport": return Instantiator.kUnseenFallbackTeleport;
                case "unseenfbghost": return Instantiator.kUnseenFallbackGhost;
                case "unseenfbnosync": return Instantiator.kUnseenFallbackNoSync;
                case "unseenhouseboatview": return Instantiator.kUnseenHouseboatView;
                case "unseenfbsites": return Instantiator.kUnseenFallbackSites;
                case "unseenfbpre": return Instantiator.kUnseenFallbackPre;
                case "unseenfbarrive": return Instantiator.kUnseenFallbackArrive;
                case "unseenfbleave": return Instantiator.kUnseenFallbackLeave;
                case "unseenfbtrip": return Instantiator.kUnseenFallbackTrip;
                case "unseenfbgohere": return Instantiator.kUnseenFbGoHere;
                case "modquitguard": return Instantiator.kModQuitGuard;
                case "unseenfbtriphold": return Instantiator.kUnseenFallbackTripHold;
                case "unseenfbloopdet": return Instantiator.kUnseenFallbackLoopDetect;
                case "goalhhexempt": return Instantiator.kGoalHouseholdExempt;
                case "unseenfbloopbreak": return Instantiator.kUnseenFallbackLoopBreak;
                case "unseenfbfinish": return Instantiator.kUnseenFallbackFinish;
                case "unseenroute": return Instantiator.kUnseenRouteRelaxed;
                case "unseenboat": return Instantiator.kUnseenBoat;
                case "unseenboatstart": return Instantiator.kUnseenBoatStart;
                case "failreplanboat": return Instantiator.kFailReplanBoat;  // FailReplanBoat.cs (docs/851 §8): an unseen NPC boat's failed plan skips EA's route-fail behaviour, off
                case "unseenboatland": return Instantiator.kUnseenBoatLand;
                case "unseenboatgenboat": return Instantiator.kUnseenBoatGenBoat;
                case "unseenboatwide": return Instantiator.kUnseenBoatWide;      // off (UnseenBoatWide.cs, docs/248 §12)
                case "boattaximemo": return Instantiator.kBoatTaxiMemo;
                case "posturepopcycle": return Instantiator.kPosturePopCycle;
                case "seasonimposter": return Instantiator.kSeasonImposter;
                case "seasonimpostercold": return Instantiator.kSeasonImposterCold;
                case "preferredservice": return Instantiator.kPreferredService;
                case "socialworkeronlot": return Instantiator.kSocialWorkerOnLot;
                case "plantalarmrepair": return Instantiator.kPlantAlarmRepair;
                case "eanullguards": return Instantiator.kEaNullGuards;
                case "showstagethrowables": return Instantiator.kShowStageThrowables;
                case "firepitchair": return Instantiator.kFirePitChair;
                case "ageupkeepoutfits": return Instantiator.kAgeUpKeepOutfits;
                case "outfitwaitpoll": return Instantiator.kOutfitWaitPoll;
                case "outfitwaitend": return Instantiator.kOutfitWaitEnd;
                case "uniformbackup": return Instantiator.kUniformBackup;
                case "deadrefguards": return Instantiator.kDeadRefGuards;
                case "bakesaleseller": return Instantiator.kBakeSaleSeller;
                case "nullservice": return Instantiator.kNullService;
                case "rabbitholedoor": return Instantiator.kRabbitHoleDoor;
                case "photosession": return Instantiator.kPhotoSession;
                case "eggspot": return Instantiator.kEggSpot;
                case "graduationtable": return Instantiator.kGraduationTable;
                case "jazzparam": return Instantiator.kJazzParam;
                case "buffupdate": return Instantiator.kBuffUpdate;
                case "carnoroute": return Instantiator.kCarNoRoute;
                case "vehparkreserve": return Instantiator.kVehParkReserve;
                case "vehgetinleak": return Instantiator.kVehGetInLeak;
                case "vehseatdestroy": return Instantiator.kVehSeatDestroy;
                case "butlerpayalarm": return Instantiator.kButlerPayAlarm;
                case "vehfrankentaxi": return Instantiator.kVehFrankenTaxi;
                case "vehprotestcar": return Instantiator.kVehProtestCar;
                case "buyiconleak": return Instantiator.kBuyIconLeak;
                case "unseentraffic": return Instantiator.kUnseenTraffic;
                case "trashoutsidefallback": return Instantiator.kTrashOutsideFallback;  // ON (TrashOutsideFallback.cs, docs/646 §2)
                case "shuffleboardnpccap": return Instantiator.kShuffleboardNpcCap;  // ON (ShuffleboardNpcCap.cs, docs/647)
                case "paparazzicooldown": return Instantiator.kPaparazziCooldown;  // ON (PaparazziCooldown.cs, docs/648)
                case "npcstallend": return Instantiator.kNpcStallEnd;  // ON (NpcStallEnd.cs, docs/649)
                case "streetparkinglisten": return Instantiator.kStreetParkingListen;  // ON (StreetParkingListen.cs, docs/651 §4)
                case "dishpilecap": return Instantiator.kDishPileCap;  // ON (DishPileCap.cs, docs/652)
                case "picnicexit": return Instantiator.kPicnicExit;  // ON (PicnicExit.cs, docs/645 §1)
                case "poolfailmemo": return Instantiator.kPoolFailMemo;  // ON (PoolFailMemo.cs, docs/645 §2)
                case "objfailmemo": return Instantiator.kObjFailMemo;  // ON (ObjFailMemo.cs, docs/650)
                case "owidlehome": return Instantiator.kOwIdleHome;  // on (OwIdleHome.cs, docs/903)
                case "objfailmemohh": return Instantiator.kObjFailMemoHh;  // docs/939 §3 (ObjFailMemo.cs), household variant, off
                case "penwait": return Instantiator.kPenWait;  // ON in the v0.3.4 RC docs/939 §2 (PenWait.cs), EA bug fix
                case "penwaithh": return Instantiator.kPenWaitHh;  // docs/939 §2 (PenWait.cs), household variant, ON since 2026-12-16 (EA bug fix, R6)
                case "flagwait": return Instantiator.kFlagWait;  // ON in the v0.3.4 RC docs/939 §5 (FlagWait.cs), EA bug fix
                case "flagwaithh": return Instantiator.kFlagWaitHh;  // docs/939 §5 (FlagWait.cs), household variant, off
                case "inventorybuffsweep": return Instantiator.kInventoryBuffSweep;  // docs/793 (InvBuffSweep.cs): buffs EA holds paused for an inventory item released when the item is gone, ON in the v0.3.5 RC
                case "inventorybuffsweephh": return Instantiator.kInventoryBuffSweepHh;  // docs/793: the same for household and selected Sims (acts only with inventorybuffsweep), ON
                case "owelevidle": return Instantiator.kOwElevIdle;  // ON (OwElevIdle.cs, docs/655)
                case "socialunlinkend": return Instantiator.kSocialUnlinkEnd;  // ON (SocialUnlinkEnd.cs, docs/650 §3)
                case "perfjobmissedlistener": return Instantiator.kPerfJobMissedListener;  // ON (PerfJobMissedListener.cs, docs/654 §1)
                case "npccarexit": return Instantiator.kNpcCarExit;
                case "casrowleak": return Instantiator.kCasRowLeak;
                case "compositorleak": return Instantiator.kCompositorLeak;
                case "genealogycycle": return Instantiator.kGenealogyCycle;
                case "spouseunlink": return Instantiator.kSpouseUnlink;
                case "relremovesafe": return Instantiator.kRelRemoveSafe;
                case "familyinvghost": return Instantiator.kFamilyInvGhost;
                case "sellcursorleak": return Instantiator.kSellCursorLeak;
                case "attractionalarm": return Instantiator.kAttractionAlarm;
                case "uncleguard": return Instantiator.kUncleGuard;
                case "mooddrift": return Instantiator.kMoodDrift;
                case "dnpdisposelistener": return Instantiator.kDnpDisposeListener;
                case "seasondup": return Instantiator.kSeasonDup;
                case "dreamrootorphan": return Instantiator.kDreamRootOrphan;
                case "blogorphan": return Instantiator.kBlogOrphan;
                case "dnpupdateguard": return Instantiator.kDnpUpdateGuard;
                case "buycellrecycle": return Instantiator.kBuyCellRecycle;
                case "buyclearrecycle": return Instantiator.kBuyClearRecycle;
                case "buygridsweep": return Instantiator.kBuyGridSweep;
                case "moodpending": return Instantiator.kMoodPending;
                case "joyridecostume": return Instantiator.kJoyrideCostume;
                case "alarmkilllog": return Instantiator.kAlarmKillLog;
                case "etderefdiag": return Instantiator.kEtDerefDiag;
                case "socialfinish": return Instantiator.kSocialFinish;
                case "socialreceivefail": return Instantiator.kSocialReceiveFail;
                case "petfireplan": return Instantiator.kPetFirePlan;
                case "splashroof": return Instantiator.kSplashRoof;
                case "burnttilefloor": return Instantiator.kBurntTileFloor;
                case "shuffleboardbcast": return Instantiator.kShuffleboardBcast;
                case "cookclicklistener": return Instantiator.kCookClickListener;
                case "viproomrefresh": return Instantiator.kVipRoomRefresh;
                case "courselistener": return Instantiator.kCourseListener;
                case "observatorymsg": return Instantiator.kObservatoryMsg;
                case "bubblepipeguard": return Instantiator.kBubblePipeGuard;
                case "buffstate": return Instantiator.kBuffState;
                case "storeworldevents": return Instantiator.kStoreWorldEvents;
                case "bowlinglane": return Instantiator.kBowlingLane;
                case "geniebanish": return Instantiator.kGenieBanish;
                case "spacesimpartner": return Instantiator.kSpaceSimPartner;
                case "bandjam": return Instantiator.kBandJam;
                case "statueline": return Instantiator.kStatueLine;
                case "cleanflag": return Instantiator.kCleanFlag;
                case "birdtvnull": return Instantiator.kBirdTvNull;
                case "gohomewalk": return Instantiator.kGoHomeWalk;
                case "gohomespot2": return Instantiator.kGoHomeSpot2;
                case "photoboothfunds": return Instantiator.kPhotoBoothFunds;
                case "shelllighting": return Instantiator.kShellLighting;
                case "bonfirespice": return Instantiator.kBonfireSpice;
                case "djcleanup": return Instantiator.kDjCleanup;
                case "vampirehuntglow": return Instantiator.kVampireHuntGlow;
                case "hottubwoohoofx": return Instantiator.kHotTubWoohooFx;
                case "bribeguard": return Instantiator.kBribeGuard;
                case "oppdeadlisteners": return Instantiator.kOppDeadListeners;
                case "daycarequit": return Instantiator.kDaycareQuit;
                case "privateeyecase": return Instantiator.kPrivateEyeCase;
                case "weddingcancel": return Instantiator.kWeddingCancel;
                case "datenpcask": return Instantiator.kDateNpcAsk;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DatingFix.cs, docs/2050)
                case "datenpcaskhh": return Instantiator.kDateNpcAskHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "jiltbreakup": return Instantiator.kJiltBreakUp;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DatingFix.cs, docs/2050)
                case "jiltbreakuphh": return Instantiator.kJiltBreakUpHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "dateresult": return Instantiator.kDateResult;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DatingFix.cs, docs/2050)
                case "dateresulthh": return Instantiator.kDateResultHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "groupmotiveraise": return Instantiator.kGroupMotiveRaise;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DatingFix.cs, docs/2050)
                case "groupmotiveraisehh": return Instantiator.kGroupMotiveRaiseHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "ceremonylisten": return Instantiator.kCeremonyListen;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DatingFix.cs, docs/2050)
                case "ceremonylistenhh": return Instantiator.kCeremonyListenHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "attractioncallgate": return Instantiator.kAttractionCallGate;  // EA bug fix, ON (DatingFix.cs, docs/2050)
                case "nemesispartner": return Instantiator.kNemesisPartner;  // EA bug fix, ON (DatingFix.cs, docs/2050)
                case "phonedatecooldown": return Instantiator.kPhoneDateCooldown;  // EA bug fix, ON (DatingFix.cs, docs/2050)
                case "ghostspawnargs": return Instantiator.kGhostSpawnArgs;
                case "moveinpartner": return Instantiator.kMoveInPartner;
                case "reaperflow": return Instantiator.kReaperFlow;
                case "petsavechess": return Instantiator.kPetSaveChess;  // docs/2172 (PetSaveChess.cs), EA bug fix, ON (EA intent, 2026-12-21)
                case "serviceleave": return Instantiator.kServiceLeave;
                case "simresetalarms": return Instantiator.kSimResetAlarms;  // EA bug fix, off (SimResetAlarms.cs, docs/357)
                case "simresetalarmprobe": return Instantiator.kSimResetAlarmProbe;  // diagnostics only, off (SimResetAlarms.cs, docs/357)
                case "visitgreetalarm": return Instantiator.kVisitGreetAlarm;
                case "fieldtripadult": return Instantiator.kFieldTripAdult;
                case "autonomyfailblock": return Instantiator.kAutonomyFailBlock;
                case "visittoolate": return Instantiator.kVisitTooLate;
                case "spoonreset": return Instantiator.kSpoonReset;
                case "homeworkhelp": return Instantiator.kHomeworkHelp;
                case "grouptalkstale": return Instantiator.kGroupTalkStale;
                case "convmerge": return Instantiator.kConvMerge;
                case "portraitpose": return Instantiator.kPortraitPose;
                case "picniccamera": return Instantiator.kPicnicCamera;
                case "upgradefailalarm": return Instantiator.kUpgradeFailAlarm;
                case "repairtimecache": return Instantiator.kRepairTimeCache;
                case "statuearrowquit": return Instantiator.kStatueArrowQuit;  // StatueArrowQuit.cs, ON (EA intent, 2026-12-21)
                case "burglaridle": return Instantiator.kBurglarIdle;
                case "wwagonexit": return Instantiator.kWwagonExit;  // off (SituWatch.cs, docs/964 s3.1)
                case "burglarreact": return Instantiator.kBurglarReact;  // off (SituWatch.cs, docs/964 s3.2)
                case "copbreakleave": return Instantiator.kCopBreakLeave;  // off (SituWatch.cs, docs/964 s3.3)
                case "timetravelleave": return Instantiator.kTimeTravelLeave;  // off (SituWatch.cs, docs/964 s3.4)
                case "burglarapt": return Instantiator.kBurglarApt;
                case "gigwaitleave": return Instantiator.kGigWaitLeave;
                case "sculptpose": return Instantiator.kSculptPose;
                case "festivalhidden": return Instantiator.kFestivalHidden;
                case "commodmapfast": return Instantiator.kCommodMapFast;
                case "commodmapshadow": return Instantiator.kCommodMapShadow;
                case "trainboost": return Instantiator.kTrainBoost;
                case "tagunseen": return Instantiator.kTagUnseen;
                case "eatoutsidecount": return Instantiator.kEatOutsideCount;
                case "spawnfix": return Instantiator.kSpawnFix;
                case "spawnoffworld": return Instantiator.kSpawnOffWorld;
                case "fireactivejob": return Instantiator.kFireActiveJob;
                case "firegreet": return Instantiator.kFireGreet;
                case "horseshoesolo": return Instantiator.kHorseshoeSolo;
                case "turnrealwalk": return Instantiator.kTurnRealWalk;  // SibFix.cs (docs/950 �2), off
                case "inusesweep": return Instantiator.kInUseSweep;  // ON in the v0.3.4 RC InUseSweep.cs (docs/961)
                case "inusesweephh": return Instantiator.kInUseSweepHousehold;  // InUseSweep.cs (docs/961), ON since 2026-12-16 (EA bug fix, R6)
                case "inusesweeplog": return Instantiator.kInUseSweepLog;  // InUseSweep.cs (docs/961), off
                case "siteatchair": return Instantiator.kSitEatChair;  // ON in the v0.3.4 RC InUseDirect.cs (docs/961 �7)
                case "siteatchairhh": return Instantiator.kSitEatChairHousehold;  // InUseDirect.cs (docs/961 �7), ON since 2026-12-16 (EA bug fix, R6)
                case "napseat": return Instantiator.kNapSeat;  // ON in the v0.3.4 RC InUseDirect.cs (docs/961 �7)
                case "napseathh": return Instantiator.kNapSeatHousehold;  // InUseDirect.cs (docs/961 �7), ON since 2026-12-16 (EA bug fix, R6)
                case "tileguard": return Instantiator.kTileGuard;  // ON in the v0.3.4 RC InUseDirect.cs (docs/961 �7)
                case "tileguardhh": return Instantiator.kTileGuardHousehold;  // InUseDirect.cs (docs/961 �7), ON since 2026-12-16 (EA bug fix, R6)
                case "resetcleanuplog": return Instantiator.kResetCleanupLog;  // InUseDirect.cs (docs/961 �7.4), probe, off
                case "fglinbound": return Instantiator.kFglInBound;  // FglInBound.cs (docs/682 §9): FindGoodLocationNearby's indoors stage announced to ts3native [FglInside] (no placement tests on tiles without a room; EA's answer), off
                case "minirelset": return Instantiator.kMiniRelSet;  // on (AlgoSweep665.cs, docs/665 §3.1), exact speedup
                case "randposbasement": return Instantiator.kRandPosBasement;  // ON in the v0.3.4 RC BasementSweep.cs (docs/728): Lot.GetRandomPosition's default floor list also holds the lot's basement levels (EA's 0..4 skips them)
                case "sprinklersnowshelter": return Instantiator.kSprinklerSnowShelter;  // BasementSweep.cs (docs/728): the auto-water alarm runs a sheltered (greenhouse, basement, indoor) sprinkler under snow too, off
                case "nearestlotlazy": return Instantiator.kNearestLotLazy;  // NearestLot.cs (docs/677): GetNearestLot tests the nearest lots first, on
                case "stucktaskflag": return Instantiator.kStuckTaskFlag;  // docs/662 §2: the stuck check's flag per task (FewerPlans.cs), on
                case "watchdogbusydefer": return Instantiator.kWatchdogBusyDefer;  // docs/662 §3: a refused A1 watchdog START answers no verdict now (StutterSweep.cs), off
                case "safespotnospot": return Instantiator.kSafeSpotNoSpot;  // Fixes.cs SafeSpotBody (the s152-s189 runs): one failed fresh search ends the call, remembered 30 sim-min, off
                case "fglnonescan": return Instantiator.kFglnOneScan;  // RouteRelax.cs (docs/675): one scan for FindGoodLocationNearby's lot-wide stages, ON (2026-11-28 import)
                case "fglnnearspot": return Instantiator.kFglnNearSpot;  // RouteRelax.cs (docs/675): nearest valid spot instead of any indoor spot first (NPC Sims), relaxed rule, off
                case "followerlasttry": return Instantiator.kFollowerLastTry;  // RouteRelax.cs (docs/675): full ring on an NPC follower's last meet-up try, relaxed rule, ON (2026-11-28 import)
                case "fglcensus": return Instantiator.kFglCensus;  // FglFamily.cs (docs/931): FindGoodLocationNearby / PlaceAtGoodLocation callers, measurement only, off
                case "fglnmemo": return Instantiator.kFglnMemo;  // ON in the v0.3.4 RC FglFamily.cs (docs/931): FindGoodLocationNearby spot cache + failure memo per object, lot, start tile (NPC tasks)
                case "fglnmemohh": return Instantiator.kFglnMemoHh;  // FglFamily.cs: fglnmemo for household, selected and unknown Sims too, off
                case "fglnadjroom": return Instantiator.kFglnAdjRoom;  // ON in the v0.3.4 RC FglFamily.cs (docs/931): EA bug, the adjoining-rooms stage searches from the start room, not the object room (NPC tasks)
                case "fglnsaneany": return Instantiator.kFglnSaneAny;  // ON in the v0.3.4 RC FglFamily.cs (docs/931): before EA's constraint-free "anywhere" stage, one lot search with Routable kept (PreferEmptyTiles / StayInRoom dropped), NPC tasks
                case "fglnsaneanyhh": return Instantiator.kFglnSaneAnyHh;  // FglFamily.cs: fglnsaneany for household, selected and unknown Sims too, off
                case "fglsocialmid": return Instantiator.kFglSocialMid;  // ON in the v0.3.4 RC FglFamily.cs (docs/931): outdoor two-person social jig from the Sims' midpoint before the mailbox / after step 1 fails, NPC pairs
                case "fglsocialmidhh": return Instantiator.kFglSocialMidHh;  // FglFamily.cs: fglsocialmid for household, selected and unknown Sims too, off
                case "fglropfloor": return Instantiator.kFglRopFloor;  // ON in the v0.3.4 RC FglFamily.cs (docs/931): outdoor-only PlaceObjectOnLot with no ValidFloors starts on floor 0, NPC tasks off the active lot
                case "fglropfloorhh": return Instantiator.kFglRopFloorHh;  // FglFamily.cs: fglropfloor for household Sims and the active lot too, ON since 2026-12-16 (EA bug fix, R6)
                case "fglnadjroomhh": return Instantiator.kFglnAdjRoomHh;  // FglFamily.cs: fglnadjroom for household, selected and unknown Sims too, ON since 2026-12-16 (EA bug fix, R6)
                case "fglinboundhh": return Instantiator.kFglInBoundHousehold;  // FglInBound.cs (docs/682): fglinbound for household and selected Sims too, off
                case "fireleftover": return Instantiator.kFireLeftover;
                case "aptgasleak": return Instantiator.kAptGasLeak;
                case "aptpossess": return Instantiator.kAptPossess;
                case "firedoorkeep": return Instantiator.kFireDoorKeep;
                case "magicideal": return Instantiator.kMagicIdeal;  // MagicIdeal.cs (docs/6201): filling all needs gives a witch full magic instead of none: the ideal value of MagicFatigue is its minimum, as EA does for Juiced and UniversityStudy, ON (EA bug fix)
                case "witchspellgate": return Instantiator.kWitchSpellGate;  // WitchPerf.cs (docs/6203): a Sim without any occult is refused by EA's own occult filter before the shared tests of the witch spells; same result, less work, ON (same result, less work)
                case "haswandfast": return Instantiator.kHasWandFast;  // WitchPerf.cs (docs/6203): MagicWand.HasWand counts her wands instead of building a list of them; same result, ON (same result, less work)
                case "ufoabductlot": return Instantiator.kUfoAbductLot;  // UfoFixes.cs (docs/7300): the UFO can abduct a Sim on a lot without a mailbox: it lands at the lot's entry point, ON (EA bug fix)
                case "ufocrowdonce": return Instantiator.kUfoCrowdOnce;  // UfoFixes.cs (docs/7300): a UFO invasion sends each Sim once, counts those on the way toward EA's 15 and leaves player orders alone, ON (EA bug fix)
                case "spellwaitcap": return Instantiator.kSpellWaitCap;  // WitchLogic.cs (docs/6301): an autonomous spell gives up when its target does not begin its half within EA's own limit for linked interactions (a player's cast waits as before), ON (logic improvement)
                case "spelltips": return Instantiator.kSpellTips;  // WitchLogic.cs (docs/6301): a witch's pie menu offers Cast Spells for Tips outdoors and on community lots (EA built it and never lists it), ON (EA intent)
                case "fireblastbake": return Instantiator.kFireBlastBake;  // WitchLogic.cs (docs/6301): a failed Fire Blast no longer builds a singed outfit and leaves an unfinished outfit change on the target, ON (EA bug fix)
                case "foodtruckdrive": return Instantiator.kFoodTruckDrive;  // TruckFixes.cs (docs/7700): a driving food truck is not sent elsewhere by the next traffic check; a dead drive is reset, ON (EA bug fix, EA has it for the ice cream truck)
                case "foodtruckbusy": return Instantiator.kFoodTruckBusy;  // TruckFixes.cs (docs/7700): a food or ice cream truck does not end its service while a Sim is ordering or on the way to it, ON (EA bug fix)
                case "foodtruckplate": return Instantiator.kFoodTruckPlate;  // TruckFixes.cs (docs/7700): the plate of a food truck order goes to the hand of the Sim during the serving animation, ON (EA bug fix)
                case "futuretub": return Instantiator.kFuturetub;  // EmptyRows.cs (docs/12180): Sims bathe in the Into the Future bathtub by themselves, and a bath there fills Hygiene while it runs, ON (EA bug fix)
                case "holoforum": return Instantiator.kHoloforum;  // EmptyRows.cs (docs/12180): the inappropriate forum post at the holo computer has the adverts it has at the normal computer, ON (EA bug fix)
                case "teddyauto": return Instantiator.kTeddyauto;  // EmptyRows.cs (docs/12180): children and toddlers may pick Play With at the teddy bear by themselves, on
                case "wandattemptkeep": return Instantiator.kWandAttemptKeep;  // WitchWands.cs (docs/6202): an Attempt to Cast that never took the wand leaves it where it is instead of moving it into the Sim's inventory, ON (EA bug fix)
                case "dueltopic": return Instantiator.kDuelTopic;  // WitchWands.cs (docs/6202): a witch whose Sim was rebuilt (trip, respawn) gets the topic for Challenge to Spellcasting Duel again, ON (EA bug fix)
                case "fireplacewand": return Instantiator.kFireplaceWand;  // WitchWands.cs (docs/6202): a witch reset while she lights or puts out a fireplace by magic gets her wand back, ON (EA bug fix)
                case "favwandkeep": return Instantiator.kFavWandKeep;  // WitchWands.cs (docs/6202): the favourite wand is still the favourite after a trip (same kind of wand in the inventory), ON (EA bug fix)
                case "beanluck": return Instantiator.kBeanLuck;  // WitchWands.cs (docs/6202): a jelly bean's Feeling Lucky and Feeling Unlucky results are no longer refused, ON (EA bug fix)
                case "fairytaglink": return Instantiator.kFairyTagLink;  // FairyTag.cs (docs/6400): the werewolf in fairy tag no longer waits forever when the fairy's half ends, and the player can cancel until both stand in place, ON (EA bug fix)
                case "tagjigleak": return Instantiator.kTagJigLeak;  // FairyTag.cs (docs/6400): the invisible social jig of a fairy tag game is destroyed when the game ends, ON (EA bug fix)
                case "tutorjigleak": return Instantiator.kTutorJigLeak;  // FairyTag.cs (docs/6400): the invisible social jig of a tutoring session is destroyed when the session ends, ON (EA bug fix)
                case "tutorjigspot": return Instantiator.kTutorJigSpot;  // FairyTag.cs (docs/6400): tutoring looks for a free spot with the shape of its jig, not of the student, ON (EA bug fix)
                case "innerbeautyonceapply": return Instantiator.kInnerBeautyOnceApply;  // FairyBuffs.cs (docs/6401): Inner Beauty given again while active no longer leaves a Charisma boost and a point-and-laugh broadcaster for good, ON (EA bug fix)
                case "innerbeautyrepair": return Instantiator.kInnerBeautyRepair;  // FairyBuffs.cs (docs/6401): a loaded save loses the Charisma boosts Inner Beauty leaked, only where the leaked broadcaster proves them, ON (EA bug fix)
                case "felicityloadalarm": return Instantiator.kFelicityLoadAlarm;  // FairyBuffs.cs (docs/6401): Flight of Felicity ends on a low mood after a load too, ON (EA bug fix)
                case "buffloadalarm": return Instantiator.kBuffLoadAlarm;  // FairyBuffs.cs (docs/6401): Soaked, Soaked pets and Terrified get their alarm back after a load, ON (EA bug fix)
                case "moonbuffsunrise": return Instantiator.kMoonBuffSunrise;  // FairyBuffs.cs (docs/6401): a fairy's moonlight moodlets end at the world's sunrise, not at 5:00, ON (EA bug fix)
                case "giftreceiver": return Instantiator.kGiftReceiver;  // FairyBuffs.cs (docs/6401): asking a fairy for a gift rolls only gifts the asking Sim can get, ON (EA bug fix)
                case "wingshapeinherit": return Instantiator.kWingShapeInherit;  // FairyWings.cs (docs/6402): a fairy baby's wing shape comes from its own roll, not from the relative that gave the colour, ON (EA bug fix)
                case "hoveralarmonce": return Instantiator.kHoverAlarmOnce;  // FairyWings.cs (docs/6402): a Fairy Queen or King keeps one swarm alarm, also after an interrupted Pester, ON (EA bug fix)
                case "wingswhilehidden": return Instantiator.kWingsWhileHidden;  // FairyWings.cs (docs/6402): picking wings or loading a save inside a fairy house no longer shows wings at the house, ON (EA bug fix)
                case "traplaughlot": return Instantiator.kTrapLaughLot;  // FairyWings.cs (docs/6402): a fairy laughs at the victim of her trap only on the same lot, ON (EA bug fix)
                case "innerbeautyabort": return Instantiator.kInnerBeautyAbort;  // FairyGifts.cs (docs/6503): the moodlet of an Inner Beauty gift that is cut off gets the end of a finished gift instead of staying for good, ON (EA bug fix)
                case "skivviestest": return Instantiator.kSkivviesTest;  // FairyGifts.cs (docs/6503): no Skivvies trick on a Sim whose clothes cannot change, as for the fairy gifts, ON (EA bug fix)
                case "pollenpunch": return Instantiator.kPollenPunch;  // FairyGifts.cs (docs/6503): a cancelled Pollen Punch gives no Fairy Nectar Buzz and counts for no wish, ON (logic improvement)
                case "optionsweatherkeep": return Instantiator.kOptionsWeatherKeep;  // MoonOptions.cs (docs/6701): OK in Options re-rolls the weather forecast only when a season or weather setting changed, ON (EA bug fix)
                case "moonlockapply": return Instantiator.kMoonLockApply;  // MoonOptions.cs (docs/6701): a fixed moon phase equal to tonight's phase is really fixed, ON (EA bug fix)
                case "moontooltip": return Instantiator.kMoonTooltip;  // MoonOptions.cs (docs/6701): the moon icon's tooltip counts the days to the full moon right on the second day of a phase, ON (EA bug fix)
                case "fullmoonresume": return Instantiator.kFullMoonResume;  // FullMoonNight.cs (docs/6702): a save loaded during a full-moon night keeps its zombie spawns and full-moon light, ON (EA bug fix)
                case "moonendclean": return Instantiator.kMoonEndClean;  // FullMoonNight.cs (docs/6702): the zombie spawn alarm and tonight's zombie list end with the world, ON (EA bug fix)
                case "zombiepickfit": return Instantiator.kZombiePickFit;  // FullMoonNight.cs (docs/6702): full-moon zombie picks go only to Sims who can turn, ON (EA bug fix)
                case "zombiebiteagain": return Instantiator.kZombieBiteAgain;  // FullMoonNight.cs (docs/6702): a second bite on a Sim who is already a zombie ends at once instead of waiting for an outfit, ON (EA bug fix)
                case "zombiedeathsocials": return Instantiator.kZombieDeathSocials;  // FullMoonNight.cs (docs/6702): a zombie who is dying offers no socials, ON (EA bug fix)
                case "graaiinsdummy": return Instantiator.kGraaiinsDummy;  // ZombieGarden.cs (docs/6700): a zombie's plant attack destroys its hidden soil object when it ends, ON (EA bug fix)
                case "graaiinssweep": return Instantiator.kGraaiinsSweep;  // ZombieGarden.cs (docs/6700): hidden soils left by earlier plant attacks are destroyed at world load when nothing can still use them, ON (EA bug fix)
                case "occultmotivelock": return Instantiator.kOccultMotiveLock;  // OccultMotiveLock.cs (docs/7100): needs that an occult has turned off stay off after Frozen Solid, Mesmerize, a feast party and the Motive Mobile, and saves that have the fault are repaired at world load, ON (EA bug fix)
                case "dancegainstop": return Instantiator.kDancegainstop;  // HobbyRest.cs (docs/8206): a dance partner stops learning when the dance is cut off, ON (EA bug fix)
                case "drillgnome": return Instantiator.kDrillgnome;  // HobbyRest.cs (docs/8206): a drill hole can really give the Egyptian magic gnome, ON (EA typing error in an object name, no value changes)
                case "motodeathpark": return Instantiator.kMotodeathpark;  // MotorcyclePark.cs (docs/8700): the motorcycle of a Sim who is gone goes to a parking space at home or to the family, ON (EA bug fix)
                case "motoresetstay": return Instantiator.kMotoresetstay;  // MotorcyclePark.cs (docs/8700): a parked motorcycle that is reset stays where it stands, ON (EA bug fix)
                case "motospacekeep": return Instantiator.kMotospacekeep;  // MotorcyclePark.cs (docs/8700): the home space of a motorcycle is held for it, and lent when another household vehicle finds nothing else, ON (EA bug fix)
                case "motosnow": return Instantiator.kMotosnow;  // MotorcyclePark.cs (docs/8700): a motorcycle ride wears the snow off the roads, ON (EA bug fix)
                case "ridehomeveh": return Instantiator.kRidehomeveh;  // CarpoolRides.cs (docs/9301): only a Sim who can really drive home himself is left off the bus or carpool home, ON (EA bug fix)
                case "teenjobcarpool": return Instantiator.kTeenjobcarpool;  // CarpoolRides.cs (docs/9301): the carpool to a part-time job dresses a teen for work and never calls in sick at school, ON (EA bug fix)
                case "schoolbusskip": return Instantiator.kSchoolbusskip;  // CarpoolRides.cs (docs/9301): a student who would skip the school bus does not end the ride for everybody, ON (EA bug fix, crash guard)
                case "traitlearned": return Instantiator.kTraitlearned;  // TalkMemory.cs (docs/10002): a trait that shows in an insult or a boast is noted for the Sim who has it, not for the other one, ON (EA bug fix)
                case "orderedmoodends": return Instantiator.kOrderedmoodends;  // TalkMemory.cs (docs/10002): what the player ordered in a talk is forgotten when the talk ends, whoever leaves first, ON (EA bug fix)
                case "wornjokes": return Instantiator.kWornjokes;  // TalkMemory.cs (docs/10002): a joke or compliment that has worn out is no longer picked like a new one, ON (EA bug fix)
                case "friendicon": return Instantiator.kFriendicon;  // TalkMemory.cs (docs/10002): the icon for a new relationship shows after the social that made it, ON (EA bug fix)
                case "daylecture": return Instantiator.kDaylecture;  // TalkMemory.cs (docs/10002): a lecture in the daytime gives no "Caught After Curfew" moodlet, ON (EA bug fix)
                case "badtalkreact": return Instantiator.kBadtalkreact;  // TalkMemory.cs (docs/10002): a bad talk ends with the reaction EA gave to hot-headed, unlucky, neurotic and vain Sims, ON (EA bug fix)
                case "childleavestalk": return Instantiator.kChildleavestalk;  // TalkMemory.cs (docs/10002): a Family-Oriented parent gets the good of a talk with a child, also when the child leaves first, ON (EA bug fix)
                case "mournghosthome": return Instantiator.kMournghosthome;  // MournGhost.cs (docs/12220): a ghost keeps its household when somebody mourns at its grave, so it can go back, ON (EA bug fix)
                case "ghosthomeback": return Instantiator.kGhosthomeback;  // MournGhost.cs (docs/12220): after a load, a ghost who lost its household this way gets it back and returns to its grave five hours later, off
                case "petsaveorphan": return Instantiator.kPetsaveorphan;  // PetSaveOrphan.cs (docs/12220): when Death's own step of a pet's rescue fails, the social worker comes for the children, ON (EA bug fix)
                case "electricianshock": return Instantiator.kElectricianshock;  // HomeRepairs.cs (docs/12191): a singed Sim with the Electrician reward, or a pregnant one, repairs without a second shock, ON (EA bug fix)
                case "bonerepair": return Instantiator.kBonerepair;  // HomeRepairs.cs (docs/12191): Bonehilda repairs the TV, stereo, wall speaker, jukebox, teleporter and research station too, ON (EA bug fix)
                case "troughleak": return Instantiator.kTroughleak;  // HomeRepairs.cs (docs/12191): the leak of a failed water trough upgrade ends with EA's own maximum of puddles, ON (EA bug fix)
                case "botrepaironce": return Instantiator.kBotrepaironce;  // HomeRepairs.cs (docs/12191): a HandiBot's repair counts once, ON (EA bug fix)
                case "handyself": return Instantiator.kHandyself;  // HomeRepairs.cs (docs/12191): Sims with the Handy trait repair broken objects at home by themselves, as EA's tuning says, ON (EA bug fix)
                case "partybuffstay": return Instantiator.kPartybuffstay;  // DateParty.cs (docs/12230): Awesome Party and Life of the Party run out after NPC parties and after parties that are cut off, ON (EA bug fix)
                case "dateownleave": return Instantiator.kDateownleave;  // DateParty.cs (docs/12230): a good date gives its result when the own Sim falls asleep or goes where the group can not come, ON (decided by the user)
                case "datehalfresult": return Instantiator.kDatehalfresult;  // DateParty.cs (docs/12230): the Bad Date moodlet goes with the lost liking, ON (EA bug fix)
                case "dateageup": return Instantiator.kDateageup;  // DateParty.cs (docs/12230): a date ends without result as soon as the two no longer fit by age, ON (EA bug fix)
                case "partyswitchlot": return Instantiator.kPartyswitchlot;  // DateParty.cs (docs/12230): a party of a family that is not played goes on without its notices, ON (decided by the user)
                case "snowtogether": return Instantiator.kSnowtogether;  // Snowman2.cs (docs/12237): an invited Sim who reaches the snowman first waits for the one who asked, ON (EA bug fix)
                case "snowhelper": return Instantiator.kSnowhelper;  // Snowman2.cs (docs/12237): both builders of a snowman are recorded and know its kind, ON (EA bug fix)
                case "partychairs": return Instantiator.kPartychairs;  // Snowman2.cs (docs/12237): chairs on the lot give the bonus at a tailgate, victory party or masquerade ball, ON (EA bug fix)
                case "massagebackache": return Instantiator.kMassagebackache;  // Moodlets2.cs (docs/12245): a Deep Tissue or Swedish massage on the massage table also cures Backache and Overworked when the Sim is not Sore, ON (EA bug fix, as EA's day spa does)
                case "vibrateamused": return Instantiator.kVibrateamused;  // Moodlets2.cs (docs/12245): a Childish or Insane Sim keeps the Amused moodlet of the vibrating bed for EA's time, ON (EA bug fix, moodlet and duration EA's)
                case "prankamused": return Instantiator.kPrankamused;  // Moodlets2.cs (docs/12245): a trap or a bartender's advice gives Amused for EA's time, ON (EA bug fix, moodlet and duration EA's)
                case "traitcancel": return Instantiator.kTraitcancel;  // TraitCancel.cs (docs/12246): Escape or Cancel in the trait dialog of a birthday or a birth asks EA's own question before the trait is lost, ON (EA bug fix)
                case "fundraiserhost": return Instantiator.kFundraiserhost;  // TraitCancel.cs (docs/12246): the trait Legendary Host counts at a campaign fundraiser as at EA's other parties, ON (EA bug fix)
                case "tripgrowwish": return Instantiator.kTripgrowwish;  // TripGrow.cs (docs/12248): promised wishes survive when a Sim changed age on a trip or joined the family there, ON (EA bug fix)
                case "tripgrowpreg": return Instantiator.kTripgrowpreg;  // TripGrow.cs (docs/12248): a pregnancy survives when the Sim changed age on the trip, ON (EA bug fix)
                case "tripgrowbed": return Instantiator.kTripgrowbed;  // TripGrow.cs (docs/12248): the bed of a Sim who changed age on a trip is still his, ON (EA bug fix)
                case "fleawash": return Instantiator.kFleawash;  // Moodlets4.cs (docs/12251): the sonic shower and the Routine Machine also wash fleas off a Sim, ON (EA bug fix, as in all other showers)
                case "singedtwin": return Instantiator.kSingedtwin;  // Moodlets4.cs (docs/12251): a makeover and the change to a werewolf also end the Singed that comes from electricity, ON (EA bug fix, as in EA's showers and pools)
                case "magnetroof": return Instantiator.kMagnetroof;  // Moodlets4.cs (docs/12251): the bolt of Lightning Magnet does not strike while the Sim is indoors or in a rabbit hole, ON (EA bug fix)
                case "babymachineleft": return Instantiator.kBabymachineleft;  // CalledOff.cs (docs/12285): a partner who no longer takes part in the baby machine is not taken home, ON (EA bug fix)
                case "mealguestleft": return Instantiator.kMealguestleft;  // CalledOff.cs (docs/12285): a guest whose order at the restaurant has ended is not fed from afar, ON (EA bug fix)
                case "fireinsurecar": return Instantiator.kFireinsurecar;  // FamilyFire.cs (docs/12150): the fire insurance pays for what burnt, not for what was sold or driven away meanwhile, ON (EA bug fix)
                case "fireownedlot": return Instantiator.kFireownedlot;  // FamilyFire.cs (docs/12150): a fire in the family's second house is announced and insured like one at home, ON (EA bug fix)
                case "firebravepanic": return Instantiator.kFirebravepanic;  // FamilyFire.cs (docs/12150): a brave Sim who goes to put out a burning Sim does not panic first, ON (EA bug fix)
                case "firesafe": return Instantiator.kFiresafe;  // FamilyFire.cs (docs/12150): children and pets leave a burning house, ON (EA bug fix)
                case "orphanroommate": return Instantiator.kOrphanroommate;  // FamilyFire.cs (docs/12150): a roommate does not count as the adult who looks after the children, off
                case "standwaitfix": return Instantiator.kStandWaitFix;  // StandWait.cs (docs/686): a blocked obstacle stand-and-wait yields to pushes, pushes its blockers, passes when only people block, ON (2026-11-29 decision)
                case "standwaitlocked": return Instantiator.kStandWaitLocked;  // StandWaitLocked.cs (docs/686 §7): a stand-and-wait at a privacy-locked room ends after kStandWaitLockedCycles cycles, ON (2026-11-28 import)
                case "standwaitlockedhh": return Instantiator.kStandWaitLockedHousehold;  // StandWaitLocked.cs (docs/686 §7): standwaitlocked for household and selected Sims too, ON (2026-11-28 import)
                case "houseboatwait": return Instantiator.kHouseboatWait;  // HouseboatWait.cs (docs/711): bound an NPC helm driver's wait for safe to route, default off
                case "houseboatwaitlog": return Instantiator.kHouseboatWaitLog;  // HouseboatWait.cs (docs/711): log long houseboat waits, default off
                case "houseboathelmend": return Instantiator.kHouseboatHelmEnd;  // HouseboatWait.cs (docs/711 �7): an unseen NPC's still Helm+ReturnToPort ends, the boat returns on EA's autopilot, default off
                case "standwaitfixhh": return Instantiator.kStandWaitFixHousehold;  // StandWait.cs (docs/686): standwaitfix for household and selected Sims too, off
                case "standwaitsocial": return Instantiator.kStandWaitSocial;  // StandWaitSocial.cs (docs/686 §30): a social half whose spot cannot be reached without people either ends its stand-and-wait after 2 failed passes, NPCs, ON (2026-11-29 decision)
                case "standwaitsocialhh": return Instantiator.kStandWaitSocialHh;  // StandWaitSocial.cs (docs/686 §30): household and selected Sims too, off
                case "standwaitnodest": return Instantiator.kStandWaitNoDest;  // ON in the v0.3.4 RC StandWaitNoDest.cs (docs/955 �2): a stand-and-wait whose people-free passes find no destination ends as the timeout ends it
                case "standwaitnodesthh": return Instantiator.kStandWaitNoDestHh;  // StandWaitNoDest.cs (docs/955 �2): household and selected Sims too, off
                case "sharelanes": return Instantiator.kShareLanes;  // ShareLanes.cs (docs/686 §8): a stair, door, gate or ladder lane held from the other end is shared; a portal closed by standing Sims is tried without people at once, off
                case "sharelaneshh": return Instantiator.kShareLanesHousehold;  // ShareLanes.cs: sharelanes for household and selected Sims too (as the arriving Sim and as a lane holder), off
                case "laddershare": return Instantiator.kLadderShare;  // ShareLanes.cs (docs/686 §8): a ladder climb does not wait for its turn in the ladder's line, off
                case "laddersharehh": return Instantiator.kLadderShareHousehold;  // ShareLanes.cs: laddershare for household and selected Sims too, off
                case "spiralshare": return Instantiator.kSpiralShare;  // ShareLanes.cs (docs/686 §8): a spiral staircase's one lane is shared in both directions and its walk does not wait for its turn in the staircase's line, off
                case "stairflow": return Instantiator.kStairFlow;  // StairFlow.cs (docs/686 §32): straight stairs walked into and out of without the stop / start animation when the walk already heads along the lane, NPCs, ON (2026-11-28 import)
                case "stairflowhh": return Instantiator.kStairFlowHousehold;  // StairFlow.cs (docs/686 §32): household and selected Sims too, off
                case "stairtimelog": return Instantiator.kStairTimeLog;  // StairFlow.cs (docs/686 §32): one line per stair, ladder or spiral use with approach, first-step and on-stairs times, off
                case "ladderkeep": return Instantiator.kLadderKeep;  // ON in the v0.3.4 RC LadderKeep.cs (docs/992): a replan request in the last steps to a ladder is kept for the game's replan after the climb
                case "ladderkeephh": return Instantiator.kLadderKeepHousehold;  // LadderKeep.cs: household and selected Sims too (default off in the import: household Sims stay vanilla until a household run)
                case "spiralkeep": return Instantiator.kSpiralKeep;  // ON in the v0.3.4 RC LadderKeep.cs (docs/992): the same for spiral stairs
                case "spiralkeephh": return Instantiator.kSpiralKeepHousehold;  // LadderKeep.cs: household and selected Sims too
                case "spiralsharehh": return Instantiator.kSpiralShareHousehold;  // ShareLanes.cs: spiralshare for household and selected Sims too, off
                case "simpass": return Instantiator.kSimPass;  // ShareLanes.cs (docs/686 §8): a walking Sim with only Sims in its way walks through them (the game's ignore-obstacles timer) instead of the stand-and-wait, off
                case "stairstop": return Instantiator.kStairStop;  // ON in the v0.3.4 RC StairStop.cs (docs/697): the walk to a stair / spiral / ladder lane start goes on past Sims at the lane (game's ignore-obstacles timer) instead of stop, free the lane, wait and start over
                case "stairstophh": return Instantiator.kStairStopHh;  // the same for household and selected Sims, off (imported off; acts only with stairstop)
                case "simpasshh": return Instantiator.kSimPassHousehold;  // ShareLanes.cs: simpass for household and selected Sims too (as walker and as the Sim walked through), off
                case "angleentry": return Instantiator.kAngleEntry;  // ShareLanes.cs (docs/686 §8): stairs and ladders climbed from below are approached by a point plan without facing, off
                case "angleentryhh": return Instantiator.kAngleEntryHousehold;  // ShareLanes.cs: angleentry for household and selected Sims too, off
                case "lanewaitlog": return Instantiator.kLaneWaitLog;  // ShareLanes.cs (docs/686 §8): one line per wait for a portal lane, off
                case "clipwait": return Instantiator.kClipWait;  // ClipWait.cs (docs/686 §9): a Sim that stood past the grace with only Sims or pets in its way walks through them, off
                case "clipwaithh": return Instantiator.kClipWaitHousehold;  // ClipWait.cs: clipwait for household and selected Sims too (as walker and as the Sim walked through), off
                case "petrelax": return Instantiator.kPetRelax;  // PetRelax.cs (docs/686 §11): small pets and the Sims around them walk through each other at once, lying pets are not obstacles, no lie-down on a lane end, off
                case "portalask": return Instantiator.kPortalAsk;  // ON in the v0.3.4 RC (PortalAsk.cs, docs/987)
                case "portalaskhh": return Instantiator.kPortalAskHousehold;  // ON since 2026-12-16 (EA bug fix, R6; PortalAsk.cs: portalask for household, selected and unknown-scope Sims too)
                case "portalasklog": return Instantiator.kPortalAskLog;  // off (PortalAsk.cs: census only, installs the hook, counts, never locks)
                case "boxstallwait": return Instantiator.kBoxStallWait;  // ON in the v0.3.4 RC (BoxStallWait.cs, docs/987)
                case "boxstallwaithh": return Instantiator.kBoxStallWaitHousehold;  // off (BoxStallWait.cs: the wait cap for household, selected and unknown-scope Sims too)
                case "petrelaxhh": return Instantiator.kPetRelaxHousehold;  // PetRelax.cs: petrelax for household and selected Sims and pets too, off
                case "petrelaxlog": return Instantiator.kPetRelaxLog;  // PetRelax.cs (docs/686 §11): one line per act, off
                case "dnpsubjzero": return Instantiator.kDnpSubjZero;  // LifetimeWishCost.cs (docs/695): a wish subject's SimDescription read for id 0 answers the miss without the household walk / Urnstone query, every Sim, off
                case "lwishlog": return Instantiator.kLwishLog;  // LifetimeWishCost.cs (docs/695): times each new wish manager and the SimDescription.Find calls in it, diagnostics only, off
                case "clipwaitlog": return Instantiator.kClipWaitLog;  // ClipWait.cs (docs/686 §9): one line per walk, off
                case "linewaitlog": return Instantiator.kLineWaitLog;  // ObjShare.cs (docs/686 §14): one line per wait in an object's line or for a rabbit hole's enter slot, and per share, off
                case "rhshare": return Instantiator.kRhShare;  // ObjShare.cs (docs/686 §14): an NPC walks to a rabbit hole enter slot another Sim holds; a cancelled Sim leaves the wait, off
                case "rhsharehh": return Instantiator.kRhShareHousehold;  // ObjShare.cs: the same for household and selected Sims, ON (off-screen grab exempt for them)
                case "servingshare": return Instantiator.kServingShare;  // ObjShare.cs (docs/686 §14): NPCs grab servings from one platter at once, no line, last serving taken once, off
                case "servingsharehh": return Instantiator.kServingShareHousehold;  // ObjShare.cs: the same for household and selected Sims, off
                case "showertogether": return Instantiator.kShowerTogether;  // ShowerShare.cs (docs/686 §15): an NPC joins its romantic partner (young adult or older) in a shower or all-in-one bathroom, no line, off
                case "showertogetherhh": return Instantiator.kShowerTogetherHousehold;  // ShowerShare.cs: the same for household and selected Sims, off
                case "showerpee": return Instantiator.kShowerPee;  // ShowerShare.cs (docs/686 §15): an NPC that has to pee with no usable toilet on the lot takes a shower that refills its bladder, off
                case "showerpeehh": return Instantiator.kShowerPeeHousehold;  // ShowerShare.cs: the same for household and selected Sims, ON (Rodney 2026-12-19)
                case "showersharelog": return Instantiator.kShowerShareLog;  // ShowerShare.cs: one line per showertogether / showerpee act, off
                case "elevskip": return Instantiator.kElevSkip;  // ElevSkip.cs (docs/686 §33): an unseen NPC the elevator doors refused is set at the doors its ride ends at, and the game replans, ON by default (import 2026-11-27)
                case "elevskiphh": return Instantiator.kElevSkipHousehold;  // ElevSkip.cs (docs/686 §33): household and selected Sims and NPCs in view too, after kElevSkipHhWait sim-minutes, with EA's fade, off
                case "camsafe": return Instantiator.kCamSafe;  // CamSafe.cs (docs/690): every off-screen shortcut asks the camera-safe rule (predictive margin, recently-seen hold, camera-jump pause), off
                case "camsafelog": return Instantiator.kCamSafeLog;  // CamSafe.cs: sample the camera and count what camsafe would say with camsafe off (the A/B off arm), off
                case "alibiwalk": return Instantiator.kAlibiWalk;  // AlibiWalk.cs (docs/691): an unseen NPC's long walk off the active lot cut to its tail, off
                case "alibiwalklog": return Instantiator.kAlibiWalkLog;  // AlibiWalk.cs: count what alibiwalk would cut, off
                case "elevskiphhunseen": return Instantiator.kElevSkipHhUnseen;  // ElevSkip.cs (docs/686 §33): with elevskip + elevskiphh, unseen household Sims (not the selected Sim) go at once with no fade; explicit opt-in lifting the household-never-unseen rule for elevator skips only, off
                case "elevtriplog": return Instantiator.kElevTripLog;  // ElevSkip.cs (docs/686 §33): one line per car launch (riders, wait in the car), per Sim set through and per parked-car boarding, off
                case "elevparked": return Instantiator.kElevParked;  // ElevParked.cs (docs/686 §34): an NPC boarding at closed doors where the column's car stands gets the doors opened at once instead of EA's 7 sim-minute call, ON by default (import 2026-11-27)
                case "elevparkedhh": return Instantiator.kElevParkedHousehold;  // ElevParked.cs (docs/686 §34): household and selected Sims too, off
                case "elevhold": return Instantiator.kElevHold;  // ON in the v0.3.4 RC ElevHold.cs (docs/952): a held car with NPC riders launches once nobody can still board, or waits a little for a joiner it would just miss
                case "elevholdhh": return Instantiator.kElevHoldHousehold;  // ElevHold.cs (docs/952): household and selected riders too, off
                case "bathtwin": return Instantiator.kBathTwin;  // ON in the v0.3.4 RC BathTwin.cs (docs/953): an NPC that standwaitlocked turns away from a private bathroom walks on to a free toilet / sink / shower / bath of the same kind
                case "bathtwinhh": return Instantiator.kBathTwinHousehold;  // BathTwin.cs (docs/953): household and selected Sims too (never a player's order), off
                case "poolshare": return Instantiator.kPoolShare;  // PoolShare.cs (docs/686 §35): a pool ladder lane held from the other end is shared (sharelanes' search), NPCs, off
                case "poolsharehh": return Instantiator.kPoolShareHousehold;  // PoolShare.cs (docs/686 §35): household and selected Sims too, off
                case "crowdport": return Instantiator.kCrowdPort;  // CrowdPort.cs (docs/686 §19): an NPC at a crowded elevator, rabbit hole door or station skips the queue by the game's own teleport paths; NPC exits leave together, off
                case "crowdporthh": return Instantiator.kCrowdPortHousehold;  // CrowdPort.cs: the same for household and selected Sims, off
                case "crowdportlog": return Instantiator.kCrowdPortLog;  // CrowdPort.cs (docs/686 §19): one line per act, off
                case "rhexitshare": return Instantiator.kRhExitShare;  // RhExitShare.cs (docs/686 §50): an NPC leaving a rabbit hole whose exit slots are all held comes out by one (kRhExitGap after the Sim before it), off
                case "rhexitsharehh": return Instantiator.kRhExitShareHh;  // RhExitShare.cs (docs/686 §50): household and selected Sims too, OFF (teleport, docs/1024)
                case "standwaitlog": return Instantiator.kStandWaitLog;  // StandWait.cs (docs/686): one line per wait with blocked cycles, off
                case "reactoverlay": return Instantiator.kReactOverlay;  // ReactOverlay.cs (docs/686 §26): a busy NPC standing or seated reacts at once as EA's overlay, a stale queued reaction is dropped, off
                case "reactoverlayhh": return Instantiator.kReactOverlayHh;  // ReactOverlay.cs (docs/686 §26): household and selected Sims too, off
                case "reactoverlaylog": return Instantiator.kReactOverlayLog;  // ReactOverlay.cs (docs/686 §26): one line per case, off
                case "hotcallcensus": return Instantiator.kHotCallCensus;  // HotCallCensus.cs (docs/960): read-only caller census of World_FindGoodLocation / Query_GetObjects, off
                case "petidlerearm": return Instantiator.kPetIdleRearm;  // PetIdle.cs (docs/891): a pet whose standing idle machine holds the graph defaults gets EA's SetDefaultIdleAnim, off (detector logs either way)
                case "petidletrace": return Instantiator.kPetIdleTrace;  // PetIdleTrace.cs (docs/891 §7): one line per pet idle pick, diagnostic, off (its swap only when on at load)
                case "petidleversion": return Instantiator.kPetIdleVersion;  // PetIdleVersion.cs (docs/891 §8): BaseGame-tagged pet idles tagged EP5 at world load, the Sim-shaped stretch, off
                case "petreactionclips": return Instantiator.kPetReactionClips;  // PetReactionClips.cs (docs/891 §9): four pet reaction rows naming missing clips get existing ones at world load, off
                case "reachcache": return Instantiator.kReachCache;  // ReachCache.cs (docs/688): an NPC's plan to rooms behind portals locked for it fails at once, autonomy skips the pair, off
                case "reachcachehh": return Instantiator.kReachCacheHh;  // ReachCache.cs: household and selected Sims, off
                case "reachcachelog": return Instantiator.kReachCacheLog;  // ReachCache.cs: verify every refusal verdict against the real plan (WRONG count), off
                case "blockeduse": return Instantiator.kBlockedUse;  // BlockedUse.cs (docs/686 §10): an NPC whose route to an object's slot fails on furniture or a wall walks the last stretch through objects or is put on the slot, and back afterwards, off
                case "blockedusehh": return Instantiator.kBlockedUseHousehold;  // BlockedUse.cs: the same for household and selected Sims (stands alone), off
                case "makebedboth": return Instantiator.kMakeBedBoth;  // MakeBedBoth.cs (docs/686 §13): an NPC makes a bed half it cannot reach from the other side, off
                case "sprinklerbasement": return Instantiator.kSprinklerBasement;  // ON in the v0.3.4 RC SprinklerBasement.cs (docs/745): a sprinkler on a basement level waters, puts out and wets its own room like on any other level
                case "barcloseorphan": return Instantiator.kBarCloseOrphan;  // ON (BarCloseOrphan.cs, docs/661 §3.1)
                case "svcadultpet": return Instantiator.kSvcAdultPet;  // SvcAdultPet.cs (docs/2139): the police officer and the firefighter no longer pick a grown pet as the household adult to talk to or scold, ON (restores EA intent)
                case "frontdoornull": return Instantiator.kFrontDoorNull;  // ON in the v0.3.4 RC (FrontDoorNull.cs, docs/698)
                case "frontdoornullhh": return Instantiator.kFrontDoorNullHh;  // off (FrontDoorNull.cs, docs/698)
                case "venueintensity": return Instantiator.kVenueIntensity;  // ON (VenueIntensity.cs, docs/661 §3.2)
                case "outfitidxsync": return Instantiator.kOutfitIdxSync;  // off (OutfitIdxSync.cs, docs/2110)
                case "outfitidxsynchh": return Instantiator.kOutfitIdxSyncHousehold;  // off (OutfitIdxSync.cs, docs/2110)
                case "caspropagateoutfits": return Instantiator.kCasPropagateOutfits;  // ON (CasPropagate.cs, docs/658 §6.1)
                case "caspropagateextra": return Instantiator.kCasPropagateExtra;  // ON (CasPropagate.cs, docs/658 §6.2)
                case "casdefaultskin": return Instantiator.kCasDefaultSkin;  // ON (CasDefaultSkin.cs, docs/658 §6.3)
                case "casoccultlog": return Instantiator.kCasOccultLog;  // off (CasOccultLog.cs, docs/658 §6.4)
                case "castintreset": return Instantiator.kCasTintReset;  // off (CasTintReset.cs, docs/658 §6.6, UNCONFIRMED)
                case "elevatorlightrig": return Instantiator.kElevatorLightRig;  // ON (ElevatorLightRig.cs, docs/658 §7.1)
                case "optionsnoopapply": return Instantiator.kOptionsNoopApply;  // ON (OptionsNoopApply.cs, docs/658 §7.3)
                case "makebedbothhh": return Instantiator.kMakeBedBothHousehold;  // MakeBedBoth.cs: the same for household and selected Sims (stands alone), off
                case "fairyauraoverlap": return Instantiator.kFairyAuraOverlap;  // FairyAuraOverlap.cs (docs/3300): a Sim leaving one fairy's aura keeps the effect buff while another fairy's same aura still holds it, ON (EA logic fix)
                case "petfoodtest": return Instantiator.kPetFoodTest;  // PetFoodTest.cs (docs/3301): gourmet pet food test checks for an empty bowl before building the pet list, ON (exact speedup)
                case "lifeguardrelist": return Instantiator.kLifeguardRelist;  // LifeguardRelist.cs (docs/2257): a beach-survey Sim whose PanicAttack / FakeInjury ended can be picked again, ON
                case "hiddenroomambience": return Instantiator.kHiddenRoomAmbience;  // HiddenRoomAmbience.cs (docs/4603): hidden-room day/night ambience alarms follow the Seasons sunrise and sunset instead of the hours of the day the lot became active, ON (EA intent)
                case "makebedbothlog": return Instantiator.kMakeBedBothLog;  // MakeBedBoth.cs (docs/686 §13): one line per act, off
                case "rakepick": return Instantiator.kRakePick;  // RakePick.cs (docs/2503): autonomous AutonomousRake test matches Run's tile, NPCs, ON (restores EA intent)
                case "rakepickhh": return Instantiator.kRakePickHh;  // RakePick.cs: the same for household and selected Sims (with rakepick), ON
                case "broompickusable": return Instantiator.kBroomPickUsable;  // BroomPickUsable.cs (docs/2526): when no broom in the list is usable, EA's vehicle pick runs again without the brooms instead of answering null (taxi), ON (restores EA intent)
                case "technophobegame": return Instantiator.kTechnophobeGame;  // TechnophobeGame.cs (docs/2600): a Technophobe's computer, video poker and tablet games end at EA's unread kTechnophobeTraitMaximumGameTime, not the chat limit, ON (restores EA intent)
                case "barbrawlexit": return Instantiator.kBarBrawlExit;  // BarBrawlExit.cs (docs/2566): a bar brawl whose master StartBrawl ends early goes to EA's PoliceLecture state (exit, cop sent off), ON (stuck-NPC cleanup through EA's own path)
                case "unicornalarm": return Instantiator.kUnicornAlarm;  // UnicornAlarm.cs (docs/2624): UnicornPool's spawn and despawn callbacks both clear sSpawnAlarm, the handle of a repeating alarm, so Shutdown misses the live spawn alarm; both handles are kept, ON (restores EA intent)
                case "punisherbot": return Instantiator.kPunisherBot;  // PunisherBot.cs (docs/2145): a household Plumbot without the RoboNanny chip is not picked to scold a child or teen (EA's scold social refuses it, so the scold and the punishment were silently dropped); the next Sim EA's filter accepts scolds instead, ON (restores EA intent)
                case "decorroomsize": return Instantiator.kDecorRoomSize;  // DecorRoomSize.cs (docs/2111): room decor: between the small and the large room size the best object's weight runs from EA's small-room value (1) to the large-room value (0.6), not backwards (EA's Min/Max interpolation gave 0.6 -> 1 with a jump at both ends), ON (restores EA intent)
                case "cooldownquit": return Instantiator.kCooldownQuit;  // CooldownQuit.cs (docs/2132): three rabbit hole cooldown statics (ScienceLab correlate data, CollegeOfArts makeshift furniture, CollegeOfBusiness budget class) hold a save's clock time and survive world quit; they are reset at quit, ON (restores EA intent)
                case "fishfeeder": return Instantiator.kFishFeeder;  // FishFeeder.cs (docs/2129): FishBowlBase.FeedAutonomously keeps one global feeder Sim whose 60 minute clear alarm dies with its bowl or the world; a stale feeder is cleared in the autonomous Test, and both statics at world quit, ON (restores EA intent)
                case "npcpartystatic": return Instantiator.kNpcPartyStatic;  // NpcPartyStatic.cs (docs/2126): NpcParty.sNpcParty is not saved, so a pending or running NPC party is orphaned by a load; the live party is linked again at world load, CleanUp of another party keeps the link, sLastPartyLot is cleared at quit, ON (restores EA intent)
                case "steadygignull": return Instantiator.kSteadyGigNull;  // SteadyGigNull.cs (docs/2757): a steady gig whose proprietor (or venue) no longer exists is skipped by the phone's steady-gig proprietor lookup instead of throwing in its Test
                case "shellbottle": return Instantiator.kShellBottle;  // ShellBottle.cs (docs/2951): a message in a bottle is not counted as a seashell by the Collect a Seashell challenge (EA's exclusion test was always true), ON (restores EA intent)
                case "caregivermonitorlazy": return Instantiator.kCaregiverMonitorLazy;  // CaregiverMonitorLazy.cs (docs/4104): no caregiver monitor and alarm are built when EA's own first check would remove them at once, ON (performance, same result)
                case "hhbirthcap": return Instantiator.kHhBirthCap;  // HhBirthCap.cs (docs/3803): multiple births cut one short of the 10-member cap, ON (EA intent)
                case "socialtipreset": return Instantiator.kSocialTipReset;  // SocialTipReset.cs (docs/4400): AddSocials' greyed-out tooltip starts fresh for each social, so hidden socials stop taking the 24-social cap, ON (EA bug fix)
                case "shortnameguard": return Instantiator.kShortNameGuard;  // ShortNameGuard.cs (docs/4401): a definition class that is not nested keeps its short type name instead of EA's Substring(0, -1) throw, ON (crash guard)
                case "piecachefacts": return Instantiator.kPieCacheFacts;  // PieCacheFacts.cs (docs/4405): inside one pie build a repeat recompute of the actor's nine autonomy facts for the same target lot is skipped, ON (performance)
                case "artsoldnull": return Instantiator.kArtSoldNull;  // ArtSoldNull.cs (docs/6001): EaselCanvas.SoldFor returns for a painting whose painter this world does not know instead of throwing, so consignment and buy-mode sales finish and pay once, ON (EA bug fix)
                case "discouragetrait": return Instantiator.kDiscourageTrait;  // DiscourageTrait.cs (docs/2480): EA's unread kDiscourageTraitScore on autonomous outputs of a conflicting trait, ON (restores EA intent)
                case "lettermailnull": return Instantiator.kLetterMailNull;  // LetterMailNull.cs (docs/2529): love letters and kraken insurance letters skip a receiver with no home or no mailbox (EA's gift guard) instead of throwing, ON (restores EA intent)
                case "celebgatepet": return Instantiator.kCelebGatePet;  // CelebGatePet.cs (docs/2562): only human residents vouch at a gated celebrity lot, ON (restores EA intent)
                case "celebpickfilter": return Instantiator.kCelebPickFilter;  // CelebPickFilter.cs (docs/4408): the pie menu's celebrity picker filter removes the same rows in one pass instead of restarting after each removal, ON (performance)
                case "simulonvload": return Instantiator.kSimulonVLoad;  // SimulonVLoad.cs (docs/2181): SimulonV collectable gets Put in Inventory and Place back after a load, ON (restores EA intent)
                case "friendvisitdecline": return Instantiator.kFriendVisitDecline;  // FriendVisitDecline.cs (docs/2620): a refused after-school visit no longer leaves the household greeted on the friend's lot (EA greets before the dialog), ON (restores EA intent)
                case "pregleaverefill": return Instantiator.kPregLeaveRefill;  // PregLeaveRefill.cs (docs/2621): pregnancy leave is no longer topped back up to kPregnantDaysOff each time Pregnancy.Continue runs (every re-instantiation) while leave is still running, ON (restores EA intent)
                case "bartendercount": return Instantiator.kBartenderCount;  // BartenderCount.cs (docs/2581): no extra hired bartender on EA's stale extra-bartender counts once the first bartender is gone, ON (restores EA intent)
                case "resortworkermotive": return Instantiator.kResortWorkerMotive;  // ResortWorkerMotive.cs (docs/2584): a resort worker's WorkMotive is None after its shift, as in the sibling services, ON (restores EA intent)
                case "buffloadlisten": return Instantiator.kBuffLoadListen;  // BuffLoadListen.cs (docs/2171): Imminent Romance / Imminent Nemesis / Inner Beauty listeners registered again after a load, ON (restores EA intent)
                case "meteortimer": return Instantiator.kMeteorTimer;  // MeteorTimer.cs (docs/2124): the dystopia meteor roll alarm is saved but its handle and the falling flag are plain statics; at world load they are put back in step with the live alarms (extras removed), at world quit reset, ON (restores EA intent)
                case "rolekillrelisten": return Instantiator.kRoleKillRelisten;  // RoleKillRelisten.cs (docs/2750): after a load, active tourist / explorer / future hobo / time traveller roles listen for the player's departure again (EA subscribes their KillSim only in StartRole; the event is not saved), so they are packed back to MiniSims when the trip ends
                case "seedidrestack": return Instantiator.kSeedIdRestack;  // SeedIdRestack.cs (docs/2174): Garden Station Identify Seeds restacks the seeds it exposed, ON (EA bug fix)
                case "takeallrefused": return Instantiator.kTakeAllRefused;  // TakeAllRefused.cs (docs/3701): inventory Take All leaves a stack the Sim cannot carry in the container instead of losing it, ON (EA bug fix)
                case "carryboostexit": return Instantiator.kCarryBoostExit;  // CarryBoost.cs (docs/4100): EA's RemoveSocialBoost when a child or pet carry ends without it (crib / pet put-down, reset), ON (restores EA intent)
                case "carryboostonce": return Instantiator.kCarryBoostOnce;  // CarryBoost.cs (docs/4100): StartCarry's second AddSocialBoost skipped, the tuned CarriedChildAutonomyBoost applies, ON
                case "fundsnochange": return Instantiator.kFundsNoChange;  // FundsNoChange.cs (docs/3804): SetFamilyFunds clamps before its no-change test, ON (EA intent)
                case "hhbabymotive": return Instantiator.kHhBabyMotive;  // HhBabyMotive.cs (docs/3808): look-after-baby motive removed when the last baby or toddler leaves, ON (EA intent)
                case "inserttraitorder": return Instantiator.kInsertTraitOrder;  // InsertTraitOrder.cs (docs/4403): the trait behind the last decision is assigned only after EA's insert succeeds, so a push that fails its Test no longer changes it, ON (EA logic fix)
                case "computerteardown": return Instantiator.kComputerTeardown;  // ComputerTeardown.cs (docs/5501): a computer interaction that ends without its StandardExit (dating profile/messages with a dialog blocked, a reset) still stops its loop sound, video and light and puts a laptop back, ON (EA bug fix)
                case "bubblebarstop": return Instantiator.kBubbleBarStop;  // ComputerTeardown.cs (docs/5501): BubbleBar BlowBubbles ended without its StandardExit still stops the bubble broadcaster when nobody else uses the bar, ON (EA bug fix)
                case "digsitecleanup": return Instantiator.kDigSiteCleanup;  // ComputerTeardown.cs (docs/5501): an emptied dig site is destroyed when its digger ends without StandardExit (a reset), ON (EA bug fix)
                case "ghostspawnresurrect": return Instantiator.kGhostSpawnResurrect;  // ON by default (EA bug fix); ghostspawnresurrect (GhostLife.cs, docs/5801): the three resurrect callers (genie wish, reaper pet save, post-chess) are not refused by the NPC-ghost cap and end cleanly when GhostSpawn fails
                case "ghostspawncaptest": return Instantiator.kGhostSpawnCapTest;  // test aid only (repro ghostlife-force, docs/5801): inside a resurrect caller EA's GhostsInWorld reads as full; never on in play
                case "ghostageupgrave": return Instantiator.kGhostAgeUpGrave;  // ON by default (EA bug fix); ghostageupgrave (GhostLife.cs, docs/5801): a ghost toddler without its urn ages up without EA's NullReferenceException, EA's StandardExit still runs
                case "resurrectevent": return Instantiator.kResurrectEvent;  // ON by default (EA bug fix); resurrectevent (GhostLife.cs, docs/5801): ResurrectSim sends kResurrectedSim only when the Sim stopped being a ghost
                case "joinboatlot": return Instantiator.kJoinBoatLot;  // VehOwnership.cs (docs/6000): a Sim who joins a household brings the boat it has reserved to the new home lot, as Sim.OnHomeLotChanged does and Household.Add does for the car only, ON (EA bug fix)
                case "resvehdead": return Instantiator.kResVehDead;  // VehOwnership.cs (docs/6000): every Sim that reserves a vehicle drops it when the vehicle is destroyed, and at world load for saved ones, as GetReservedBoat does for boats, ON (EA bug fix)
                case "bunkmakebed": return Instantiator.kBunkMakeBed;  // BunkMakeBed.cs (docs/723): upper bunk Make Bed walks to the part's RouteTarget slots, NPCs, ON in the v0.3.5 RC
                case "homecountmemo": return Instantiator.kHomeCountMemo;  // HomeCountMemo.cs (docs/4304): the town's at-home / going-home head count is taken once per sim-minute, not on every meta search, ON (performance, count up to 1 sim-minute old)
                case "randomcallrecheck": return Instantiator.kRandomCallRecheck;  // RandomCallRecheck.cs (docs/3604): a random chat / invitation call whose caller died or left town while it rang is hung up at pick-up (CanCallSim's caller rules), ON (EA bug fix)
                case "partyinviteeset": return Instantiator.kPartyInviteeSet;  // PhoneListFast.cs (docs/3608): the invite-more-guests list copies the guest list once instead of once per row, ON (performance)
                case "phonelistfast": return Instantiator.kPhoneListFast;  // PhoneListFast.cs (docs/3608): the phone callee, textee and random-caller lists test Relationship.Get before CanCallSim and de-duplicate with a dictionary; same rows, same order, ON (performance)
                case "rakedeadpos": return Instantiator.kRakeDeadPos;  // rakedeadpos (RakeDeadPos.cs, docs/4706): Rake.GetClosestLeafPuddle without the dead World.GetWorldPosition per leaf tile (exact); ON: performance
                case "giftexistfast": return Instantiator.kGiftExistFast;  // giftexistfast (GiftExistFast.cs, docs/5105): Give Gift availability test uses early-exit Inventory.Find instead of two FindAll copies; ON: performance
                case "spoilwarncache": return Instantiator.kSpoilWarnCache;  // spoilwarncache (SpoilWarnCache.cs, docs/5106): one-time spoil hint flag cached once seen set (no native options lookup per plate); ON: performance
                case "forecastjump": return Instantiator.kForecastJump;  // forecastjump (ForecastJump.cs, docs/4702): a temperature step longer than the cached forecast continues from the last forecast day (EA reads it and discards it); ON: EA intent
                case "fridgemultnohome": return Instantiator.kFridgeMultNoHome;  // fridgemultnohome (FridgeNoHome.cs, docs/5101): household fridge inventory with no home lot: spoil callbacks guarded, multiplier from the opened fridge lot (EA rule) instead of 0; ON: crash fix
                case "spoilnever": return Instantiator.kSpoilNever;  // spoilnever (SpoilNever.cs, docs/5107): ForceSpoil in a never-spoils fridge (multiplier -1) parks the alarm as EA does for -1 instead of re-arming it due at once; ON: logic fix
                case "catpresentlot": return Instantiator.kCatPresentLot;  // ON by default; catpresentlot (docs/5400): a cat's autonomous Present To picks from the lot it is on, never itself, and no longer throws with no home lot (EA looped over LotHome actors); the hook goes in only when on at load
                case "heirfamilyinv": return Instantiator.kHeirFamilyInv;  // HeirFamilyInv.cs (docs/2183): no heir in the world at death -> the family inventory takes the items, ON (a clear improvement)
                case "famappreciate": return Instantiator.kFamAppreciate;  // famappreciate (FamAppreciate.cs, docs/5104): daily value change also runs on the active family inventory; OFF: user decision 12-22 (performance; economy unchanged)
                case "containergiveback": return Instantiator.kContainerGiveBack;  // ContainerGiveBack.cs (docs/2185): buy-mode sell of a storage object gives its stored items back, ON (a clear improvement)
                case "bunkmakebedhh": return Instantiator.kBunkMakeBedHousehold;  // BunkMakeBed.cs: the same for household and selected Sims (stands alone), ON in the v0.3.5 RC
                case "leftoversoonest": return Instantiator.kLeftoverSoonest;  // LeftoverSoonest.cs (docs/2186): autonomous Eat Leftovers takes the plate that spoils soonest, ON (a clear improvement)
                case "wishtreeguard": return Instantiator.kWishTreeGuard;  // WishTreeGuard.cs (docs/2905): a wish tree whose root node did not parse activates nothing instead of throwing in DreamTree.ActivateTreeForSim, ON (crash guard)
                case "stagechatcooldown": return Instantiator.kStageChatCooldown;  // StageChatCooldown.cs (docs/2136): stale or never-started ShowStage chat cooldown repaired before Chat With Audience, ON (restores EA intent)
                case "skillgainmult": return Instantiator.kSkillGainMult;  // SkillGainMult.cs (docs/2950): fairy creative / mind aura, Hive Mind, Midnight Mud and Genius IQ give the skill gain EA tuned (1.5x, not 2.5x: EA added the multiplier to an additive sum), ON (restores EA intent)
                case "reachuse": return Instantiator.kReachUse;  // ReachUse.cs (docs/686 §12): an NPC's chore (fire, mop, pick up, plant) whose spot is closed is done from within reach; chores at a slot get blockeduse's rules, off
                case "antitvorder": return Instantiator.kAntiTvOrder;  // AntiTvOrder.cs (docs/3112): the Technophobe object-disposed callback tests `is ITelevision` first, ON (same answer, less work)
                case "hydrophobicroll": return Instantiator.kHydrophobicRoll;  // HydrophobicRoll.cs (docs/2909): a trait listing two or more occults (Hydrophobic) is valid for a Sim with no occult, ON (restores EA intent)
                case "wishtravellist": return Instantiator.kWishTravelList;  // WishTravelList.cs (docs/2900): a wish node rebuilt after a trip keeps the export's data list (which items already counted), ON (restores EA intent)
                case "petloverdraw": return Instantiator.kPetLoverDraw;  // TraitCommodityRows.cs (docs/2907): AnimalLover / CatPerson / DogPerson get EA's trait commodity (motive draw toward pets), ON (restores EA intent)
                case "culturedraw": return Instantiator.kCultureDraw;  // TraitCommodityRows.cs (docs/2907): CultureEgypt / CultureFrance hidden traits get EA's trait commodity, ON (restores EA intent)
                case "reachusehh": return Instantiator.kReachUseHousehold;  // ReachUse.cs: the same for household and selected Sims (stands alone), off
                case "reachuselog": return Instantiator.kReachUseLog;  // ReachUse.cs (docs/686 §12): one line per act, off
                case "reachuse2": return Instantiator.kReachUse2;  // ON in the v0.3.4 RC ReachUse2.cs (docs/626): an NPC's kitchen, food or carry task whose spot objects close is done through them (grace, clip walk, near spot, faded snap of 2 m at most)
                case "reachuse2hh": return Instantiator.kReachUse2Household;  // ReachUse2.cs: the same for household and selected Sims (needs reachuse2), off
                case "reachmore": return Instantiator.kReachMore;  // ReachAssist.cs (docs/624): an NPC's walk to a ring round a Sim (birthday cheer, scare) that objects close goes through ReachAssist (grace, clip walk, near spot; no snap), ON in the v0.3.5 RC
                case "reachmorehh": return Instantiator.kReachMoreHousehold;  // ReachAssist.cs: the same for household and selected Sims (needs reachmore), off
                case "reachdoor": return Instantiator.kReachDoor;  // ReachDoor.cs (docs/624 §5): door openings in the older reach fixes' wall tests and near plans, NPCs, off
                case "reachdoorhh": return Instantiator.kReachDoorHousehold;  // the same for household and selected Sims (needs reachdoor), off
                case "reachprop": return Instantiator.kReachProp;  // ReachDoor.cs / ReachAssistCore.cs (docs/624 §5): come-and-see through ReachAssist, NPCs, ON in the v0.3.5 RC
                case "reachprophh": return Instantiator.kReachPropHousehold;  // the same for household and selected Sims (needs reachprop), off
                case "reachplay": return Instantiator.kReachPlay;  // ReachPlay.cs (docs/733): dance, crib, jig slots, catch, tag through ReachAssist, NPCs, ON in the v0.3.5 RC
                case "reachplayhh": return Instantiator.kReachPlayHousehold;  // the same for household and selected Sims, and a household parent's put-down (needs reachplay), off
                case "doorstop": return Instantiator.kDoorStop;  // StairStop.cs (docs/737): the walk to a door / arch / gate lane start goes on past Sims at the door (game's ignore-obstacles timer) instead of an emergency stop, the door closing and a wait, NPCs, ON in the v0.3.5 RC
                case "doorstophh": return Instantiator.kDoorStopHh;  // the same for household and selected Sims, off (acts only with doorstop), off
                case "doorseatopen": return Instantiator.kDoorSeatOpen;  // DoorSeat.cs (docs/737): doorseat also finds a door by its opening (routing slots), not only by its Position, off
                case "frontroomonce": return Instantiator.kFrontRoomOnce;  // FrontRoom.cs (docs/737): the front-door room walk counts each linked room once (EA's visited table), NPC lots, off
                case "frontroomoncehh": return Instantiator.kFrontRoomOnceHh;  // the same on the player's household lot, off
                case "socialjigclip": return Instantiator.kSocialJigClip;  // SocialJigClip.cs (docs/761): an NPC's route that only another pair's social jig blocks walks through the jig after the grace, ON in the v0.3.5 RC
                case "socialjigcliphh": return Instantiator.kSocialJigClipHousehold;  // SocialJigClip.cs: the same for household and selected Sims (needs socialjigclip), off
                case "reachuse2log": return Instantiator.kReachUse2Log;  // ReachUse2.cs (docs/626): one line per act, off
                case "fireclip": return Instantiator.kFireClip;      // ON in the v0.3.4 RC FireClip.cs (docs/629): put-out with no plan to any tile walks / clips / snaps after the grace, NPCs
                case "firecliphh": return Instantiator.kFireClipHh;  // same for household and selected Sims, ON
                case "viewlenient": return Instantiator.kViewLenient;  // ViewLenient.cs (docs/686 §16): an NPC whose route to contemplate, view or watch fails looks from where it stands or the nearest place with a view, no balloon, off
                case "viewlenienthh": return Instantiator.kViewLenientHousehold;  // ViewLenient.cs: the same for household and selected Sims (stands alone), off
                case "viewlenientlog": return Instantiator.kViewLenientLog;  // ViewLenient.cs (docs/686 §16): one line per act, off
                case "socialreach": return Instantiator.kSocialReach;  // SocialReach.cs (docs/686 §17): a talk social between NPCs whose route or placement fails is done from where the two stand (3 m, same level, no wall) or after a walk to the nearest place, off
                case "gossippets": return Instantiator.kGossipPets;  // GossipPets.cs (docs/2133): made-up (untrue) gossip is no longer about animals, ON (restores EA intent)
                case "spprotectflags": return Instantiator.kSpProtectFlags;  // SpProtectFlags.cs (docs/4000): a role/job-only protection no longer reads as PartialFromPlayer (EA ORs plain enum values), ON (EA bug)
                case "spjobya": return Instantiator.kSpJobYa;  // SpJobYa.cs (docs/4001): story progression's Adult job keys (get job, quit, fired) also pick young adults, as EA's Adult_Employment demographic counts them, ON (EA bug)
                case "sproommatecap": return Instantiator.kSpRoommateCap;  // SpRoommateCap.cs (docs/4002): story roommates respect EA's household cap and never target the active or travel household, ON (EA bug)
                case "spbedfit": return Instantiator.kSpBedFit;  // SpBedFit.cs (docs/4003): story moves count bed spots plus cribs against members for a little house, ON (logic fix)
                case "ptopayevent": return Instantiator.kPtoPayEvent;  // PtoPayEvent.cs (docs/2812): paid days off and the pension send GotPaidEvent once, not twice, ON (restores EA intent)
                case "overtimetone": return Instantiator.kOvertimeTone;  // OvertimeTone.cs (docs/2814): the end-of-shift alarm no longer wipes the live work-tone bonus of a Sim still at work (overtime), ON (restores EA intent)
                case "lostfriendorigin": return Instantiator.kLostFriendOrigin;  // LtrUpdates.cs (docs/3010): Lost a Friend / Misunderstood for B come "from neglect" when A has no Sim object, ON (restores EA intent)
                case "hauntedbothsides": return Instantiator.kHauntedBothSides;  // LtrUpdates.cs (docs/3010): B's Haunted buff is also tested when A has a Haunted buff of its own, ON (restores EA intent)
                case "socialreachhh": return Instantiator.kSocialReachHousehold;  // SocialReach.cs: the same for pairs with a household or selected Sim (stands alone), off
                case "socialreachlog": return Instantiator.kSocialReachLog;  // SocialReach.cs (docs/686 §17): one line per act, off
                case "dishnoiseactor": return Instantiator.kDishNoiseActor;  // DishNoiseActor.cs (docs/5701): a dishwasher loaded by a Heavy Sleeper or Turbo Sleep Sim still makes EA's noise broadcaster (the reacting Sims' own sleep tests stay), ON (EA intent)
                case "cleanupwasher": return Instantiator.kCleanUpWasher;  // CookPerf.cs (docs/5702): the dish Clean Up test checks the lot for a usable washer once per lot per sim tick with no lists, ON (performance)
                case "canmakefacts": return Instantiator.kCanMakeFacts;  // CookPerf.cs (docs/5702): Food.CanMake computes its lot facts once per lot and Sim per sim tick and skips them when no tech check is asked, ON (performance)
                case "unstuck": return Instantiator.kUnstuck;  // Unstuck.cs (docs/686 §18): an NPC or pet that fails 3 plans from one spot over 2.5 sim-minutes and has no normal way out walks out through the objects (walls count), off
                case "unstuckhh": return Instantiator.kUnstuckHousehold;  // Unstuck.cs: the same for household and selected Sims and pets (stands alone), off
                case "unstucklog": return Instantiator.kUnstuckLog;  // Unstuck.cs (docs/686 §18): one line per act, off
                case "firetrapcount": return Instantiator.kFireTrapCount;
                case "firenre": return Instantiator.kFireNre;
                case "firecount": return Instantiator.kFireCount;
                case "birthdayagers": return Instantiator.kBirthdayAgers;
                case "sneakoutlistener": return Instantiator.kSneakOutListener;
                case "promcarpool": return Instantiator.kPromCarpool;
                case "curfewalarm": return Instantiator.kCurfewAlarm;
                case "trickortreatalarm": return Instantiator.kTrickOrTreatAlarm;
                case "snowfightjoinwait": return Instantiator.kSnowFightJoinWait;
                case "hauntedumbrella": return Instantiator.kHauntedUmbrella;
                case "permazombiemoon": return Instantiator.kPermaZombieMoon;
                case "steadygigmiss": return Instantiator.kSteadyGigMiss;
                case "showstagerelease": return Instantiator.kShowStageRelease;  // ON in the v0.3.4 RC ShowStageRelease.cs (docs/973 2)
                case "showstagereleasehh": return Instantiator.kShowStageReleaseHh;
                case "npcshowautonomy": return Instantiator.kNpcShowAutonomy;  // ON in the v0.3.4 RC ShowtimeLogic.cs (docs/973 3)
                case "npcshowautonomyhh": return Instantiator.kNpcShowAutonomyHh;
                case "npcshowstuck": return Instantiator.kNpcShowStuck;
                case "gigpullaudience": return Instantiator.kGigPullAudience;
                case "lunacysocials": return Instantiator.kLunacySocials;
                case "fairyauratimer": return Instantiator.kFairyAuraTimer;
                case "npcseasonalparty": return Instantiator.kNpcSeasonalParty;
                case "professorterm": return Instantiator.kProfessorTerm;
                case "protestlastday": return Instantiator.kProtestLastDay;
                case "seasickpaused": return Instantiator.kSeasickPaused;
                case "resortweddingalarm": return Instantiator.kResortWeddingAlarm;
                case "plumbotfacelistener": return Instantiator.kPlumbotFaceListener;
                case "efficientchip": return Instantiator.kEfficientChip;
                case "sentiencename": return Instantiator.kSentienceName;
                case "jetpackflyingbuff": return Instantiator.kJetpackFlyingBuff;
                case "horsetraitscore": return Instantiator.kHorseTraitScore;
                case "wildhorsegender": return Instantiator.kWildHorseGender;
                case "littercap": return Instantiator.kLitterCap;
                case "phoneloadreset": return Instantiator.kPhoneLoadReset;
                case "phonecallschedule": return Instantiator.kPhoneCallSchedule;
                case "phonecallrearm": return Instantiator.kPhoneCallRearm;
                case "foreigndead": return Instantiator.kForeignDead;  // ForeignDead.cs (docs/3602): Phone.Call.CanCallForeignSim applies CanCallSim's own dead rule, so dead foreign Sims are no longer offered for chat or invited as visitors, ON (EA bug fix / improvement)
                case "woohootywait": return Instantiator.kWooHootyWait;
                case "overwatchshim": return Instantiator.kCompatOverwatchShim;  // NraasCompat.cs: docs/386 L2 + L3 (NRaas Overwatch)
                case "storyprogressionshim": return Instantiator.kCompatStoryProgressionShim;  // NraasCompat.cs: docs/386 L4 (NRaas StoryProgression)
                case "invitecallreply": return Instantiator.kInviteCallReply;
                case "gradvisitors": return Instantiator.kGradVisitors;
                case "resumetns": return Instantiator.kResumeTns;
                case "unitravelflag": return Instantiator.kUniTravelFlag;
                case "returnhomealarms": return Instantiator.kReturnHomeAlarms;
                case "earlydepcap": return Instantiator.kEarlyDepCap;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "vachomerezone": return Instantiator.kVacHomeRezone;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "tripbillsmerge": return Instantiator.kTripBillsMerge;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "midlifetripmerge": return Instantiator.kMidlifeTripMerge;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "lasttriptime": return Instantiator.kLastTripTime;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "tripcostreset": return Instantiator.kTripCostReset;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "dyingtripend": return Instantiator.kDyingTripEnd;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "portalboarding": return Instantiator.kPortalBoarding;  // EA bug fix, ON, household-only by nature: one switch (TravelFix1214.cs, docs/2052)
                case "phonefixup": return Instantiator.kPhoneFixUp;
                case "phonegive": return Instantiator.kPhoneGive;
                case "wildherdmother": return Instantiator.kWildHerdMother;
                case "splitpartner": return Instantiator.kSplitPartner;
                case "movingflag": return Instantiator.kMovingFlag;
                case "sandscoins": return Instantiator.kSandsCoins;
                case "tombmusic": return Instantiator.kTombMusic;
                case "artsellnoartist": return Instantiator.kArtSellNoArtist;
                case "royaltyorphan": return Instantiator.kRoyaltyOrphan;
                case "promoteshift": return Instantiator.kPromoteShift;
                case "beeperend": return Instantiator.kBeeperEnd;  // ON in the v0.3.4 RC Career2.cs (docs/978): the end of a pager call-out no longer cancels what a Sim outside the work interaction is doing
                case "beeperendhh": return Instantiator.kBeeperEndHousehold;  // Career2.cs (docs/978): beeperend for household Sims, ON since 2026-12-16 (EA bug fix, R6)
                case "skipworkstale": return Instantiator.kSkipWorkStale;  // ON in the v0.3.4 RC Career2.cs (docs/978 section 4): the skipping-work alarm of a left school or part-time job is dropped
                case "medalarmnull": return Instantiator.kMedAlarmNull;  // ON in the v0.3.4 RC Career2.cs (docs/979): Medical.RemoveLotAlarm with no Sim object clears the handle instead of throwing
                case "gotoworkstale": return Instantiator.kGoToWorkStale;
                case "handsetreset": return Instantiator.kHandsetReset;
                case "flowersinuse": return Instantiator.kFlowersInUse;
                case "uselistprune": return Instantiator.kUseListPrune;
                case "chestuselist": return Instantiator.kChestUseList;
                case "resetinusefree": return Instantiator.kResetInUseFree;
                case "putdowninuse": return Instantiator.kPutDownInUse;
                case "autonomyinuseblock": return Instantiator.kAutonomyInUseBlock;
                case "npcbusypartner": return Instantiator.kNpcBusyPartner;
                case "socialreplanlog": return Instantiator.kSocialReplanLog;
                case "barorderlog": return Instantiator.kBarOrderLog;
                case "petputdownwait": return Instantiator.kPetPutDownWait;
                case "puddlereach": return Instantiator.kPuddleReach;
                case "mopunreachable": return Instantiator.kMopUnreachable;
                case "petpuddletile": return Instantiator.kPetPuddleTile;
                case "initstacktrace": return Instantiator.kInitStackTrace;
                case "weatherstonelistener": return Instantiator.kWeatherStoneListener;
                case "weathermanagerthrow": return Instantiator.kWeatherManagerThrow;
                case "rainsheltercheap": return Instantiator.kRainShelterCheap;
                case "pondclearscan": return Instantiator.kPondClearScan;
                case "soakedstat": return Instantiator.kSoakedStat;
                case "hovertraintest": return Instantiator.kHoverTrainTest;
                case "speedskiplevel": return Instantiator.kSpeedSkipLevel;  // docs/609 §2 (GameSpeed78.cs), EA bug fix, off
                case "speedskipnoactor": return Instantiator.kSpeedSkipNoActor;  // docs/609 §3 (GameSpeed78.cs), EA bug fix, off
                case "speedrecalclock": return Instantiator.kSpeedRecalcLock;  // docs/609 §4 (GameSpeed78.cs), EA bug fix, off
                case "speedlockowner": return Instantiator.kSpeedLockOwner;  // docs/609 §5 (GameSpeed78.cs), EA bug fix, off
                case "heartbrokenbcast": return Instantiator.kHeartBrokenBcast;  // docs/609 §7 (GameSpeed78.cs), EA bug fix, off
                case "spawnerskip": return Instantiator.kSpawnerSkip;  // docs/610 §2 (SpawnerMapTag79.cs), speedup with EA's failure ending, off
                case "maptagtaskalive": return Instantiator.kMapTagTaskAlive;  // docs/610 §3 (SpawnerMapTag79.cs), EA bug fix, off
                case "lotmgrcallbacks": return Instantiator.kLotMgrCallbacks;  // docs/611 §2 (LotCallbacks80.cs), EA bug fix, off
                case "fireplaceherb": return Instantiator.kFireplaceHerb;  // docs/611 §3 (LotCallbacks80.cs), EA bug fix, off
                case "rummagebcast": return Instantiator.kRummageBcast;  // docs/611 §4 (LotCallbacks80.cs), EA bug fix, off
                case "stairwaitend": return Instantiator.kStairWaitEnd;  // docs/612 §2 (StairDup82.cs), EA bug fix, ON (NPCs)
                case "stairwaitendhh": return Instantiator.kStairWaitEndHh;  // docs/612 §2 (StairDup82.cs): household stair wait walks through after 5 sim-min, never a reset, off
                case "privacyroom": return Instantiator.kPrivacyRoom;  // PrivacyRoom.cs, EA bug fix, ON (2026-11-29 decision)
                case "bathroomwait": return Instantiator.kBathroomWait;  // BathroomWait.cs, ON (2026-11-29 decision)
                case "privacyshoo": return Instantiator.kPrivacyShoo;  // PrivacyShoo.cs (docs/686 §49), EA bug fix, NPC shooers, off
                case "privacyshoohh": return Instantiator.kPrivacyShooHousehold;  // PrivacyShoo.cs, household and selected shooers too, off
                case "privacyshoolog": return Instantiator.kPrivacyShooLog;  // PrivacyShoo.cs, one line per room clearing, off
                case "fridgeline": return Instantiator.kFridgeLine;  // FridgeBusy.cs, NPCs, ON (#738)
                case "fridgelinehh": return Instantiator.kFridgeLineHousehold;  // FridgeBusy.cs, household and selected Sims, off
                case "fridgelinefill": return Instantiator.kFridgeLineFill;  // FridgeBusy.cs, wash hands while the line is full, off
                case "simdisposelink": return Instantiator.kSimDisposeLink;  // docs/612 §3 (StairDup82.cs), EA bug fix, off
                case "rhexitunseen": return Instantiator.kRhExitUnseen;  // docs/613 §2 (StuckJobs83.cs), EA bug fix, off
                case "routefailprobe": return Instantiator.kRouteFailProbe;  // docs/627 §2 (RhEntry627.cs), log attribution fix, off
                case "rhentryrelax": return Instantiator.kRhEntryRelax;  // docs/627 §4 (RhEntry627.cs), unseen NPC relaxed rabbit hole entry, off
                case "rhentryrelaxnear": return Instantiator.kRhEntryRelaxNear;  // docs/627 §4 (RhEntry627.cs), middle tier sub-key, off
                case "playerfirst": return Instantiator.kPlayerFirst;  // docs/631 §2 (Responsive631.cs), player-ordered routes and replays first, off
                case "zoomtier": return Instantiator.kZoomTier;  // docs/631 §3 (Responsive631.cs), on-screen but too small counts as off screen for tier 2, off
                case "tipsnpcend": return Instantiator.kTipsNpcEnd;  // docs/613 §3 (StuckJobs83.cs), EA bug fix, off
                case "barputdownwait": return Instantiator.kBarPutDownWait;  // docs/614 §1 (Scan84.cs), EA bug fix, off
                case "putdownsurfaceuse": return Instantiator.kPutDownSurfaceUse;  // docs/614 §2 (Scan84.cs), EA bug fix, off
                case "swiperestore": return Instantiator.kSwipeRestore;  // docs/614 §3 (Scan84.cs), EA bug fix, off
                case "unicornspawnfail": return Instantiator.kUnicornSpawnFail;  // docs/614 §4 (Scan84.cs), EA bug fix, off
                case "datadiscputback": return Instantiator.kDataDiscPutBack;  // docs/614 §5 (Scan84.cs), EA bug fix, off
                case "spoilbroadcast": return Instantiator.kSpoilBroadcast;  // docs/615 §1 (Scan85.cs), EA bug fix, off
                case "cloudedstonecleanup": return Instantiator.kCloudedStoneCleanup;  // docs/924 §4.4 (CloudedWeatherStone.cs), needs cloudedborn, on
                case "weatherstonerelisten": return Instantiator.kWeatherStoneRelisten;  // docs/615 §2 (Scan85.cs), EA bug fix, off
                case "unseenservice": return Instantiator.kUnseenService;  // docs/628 (UnseenService88.cs), unseen bar orders served at once, off
                case "unseenloopskip": return Instantiator.kUnseenLoopSkip;  // docs/632 (LoopSkip632.cs), unseen allow-listed loops end early / step, off
                case "unseenloopskip_offscreen": return Instantiator.kUnseenLoopSkipOffscreen;  // docs/632 tier 2 (off-screen near / zoomtier), off
                case "unseenpianist": return Instantiator.kUnseenPianist;  // docs/634 (LoopSkip632.cs), unseen pianist loop stepped, off
                case "unseenmusicwatch": return Instantiator.kUnseenMusicWatch;  // docs/634, unseen piano watcher ends at the cap, off
                case "unseenjam": return Instantiator.kUnseenJam;  // docs/634, unseen guitar jam stepped, off
                case "unseenshow": return Instantiator.kUnseenShow;  // docs/634, unseen show-venue visit stepped, off
                case "unseenservice_offscreen": return Instantiator.kUnseenServiceOffscreen;  // docs/628 tier 2 (off-screen, not far), off
                case "birthdayagerecord": return Instantiator.kBirthdayAgeRecord;  // docs/615 §3 (Scan85.cs), EA bug fix, off
                case "autmetarows": return Instantiator.kAutMetaRows;  // docs/622 §1 (Hitch622.cs), exact speedup, off
                case "buffremovemerge": return Instantiator.kBuffRemoveMerge;  // docs/622 §2 (Hitch622.cs), exact speedup, off
                case "swslots": return Instantiator.kSwSlots;  // docs/622 §3 (Hitch622.cs), exact speedup, off
                case "stuckwatchscan": return Instantiator.kStuckWatchScan;  // docs/622 §4 (RouteFixes.cs), exact speedup, off
                case "lifeeventidfirst": return Instantiator.kLifeEventIdFirst;  // docs/622 §5 (Hitch622.cs), exact speedup, off
                case "buffsrcempty": return Instantiator.kBuffSrcEmpty;  // docs/622 §6 (Hitch622.cs), EA bug fix, off
                case "buffpausedtimeout": return Instantiator.kBuffPausedTimeout;  // docs/622 §7 (Hitch622.cs), EA bug fix, off
                case "mooddriftnoalloc": return Instantiator.kMoodDriftNoAlloc;  // docs/622 §8 (Hitch622.cs), exact speedup, off
                case "timeralarmleak": return Instantiator.kTimerAlarmLeak;  // docs/623 §1 (Wishes86.cs), EA bug fix, off
                case "wishfeedbackkeep": return Instantiator.kWishFeedbackKeep;  // docs/623 §2 (Wishes86.cs), EA bug fix, off
                case "wishpromisedretest": return Instantiator.kWishPromisedRetest;  // WishNodeLife.cs (docs/2903): promised wish kept at the 2 h retest while its subject is only not contactable, ON (restores EA intent)
                case "wishkillremove": return Instantiator.kWishKillRemove;  // WishNodeLife.cs (docs/2903): killed wish node with SatisfyTime 0 removed, ON (restores EA intent)
                case "wishcompletefirst": return Instantiator.kWishCompleteFirst;  // WishNodeLife.cs (docs/2903): a complete wish is not timed out in the same Update, ON (restores EA intent)
                case "wishsubjectgone": return Instantiator.kWishSubjectGone;  // docs/623 §3 (Wishes86.cs), EA bug fix, off
                case "wishupdatelost": return Instantiator.kWishUpdateLost;  // docs/623 §4 (Wishes86.cs), EA bug fix, off
                case "socialworkerpromise": return Instantiator.kSocialWorkerPromise;  // docs/623 §5 (Wishes86.cs), EA bug fix, off
                case "wishlikingempty": return Instantiator.kWishLikingEmpty;  // docs/923 §1 (WishContent.cs), EA bug fix, ON in the v0.3.5 RC
                case "wishfortunebranch": return Instantiator.kWishFortuneBranch;  // docs/923 §2 (WishContent.cs), EA bug fix, ON
                case "wishfightwinner": return Instantiator.kWishFightWinner;  // docs/923 §3 (WishContent.cs), EA bug fix, ON
                case "wishcaninelittle": return Instantiator.kWishCanineLittle;  // docs/923 §4 (WishContent.cs), EA bug fix, ON
                case "wishfashionadvice": return Instantiator.kWishFashionAdvice;  // docs/923 §5 (WishContent.cs), EA bug fix, ON
                case "wishgolfrange": return Instantiator.kWishGolfRange;  // docs/923 §6 (WishContent.cs), EA bug fix, ON
                case "wishlifetimeload": return Instantiator.kWishLifetimeLoad;  // docs/923 §7 (WishContent.cs), EA bug fix, off
                case "wishmealsubject": return Instantiator.kWishMealSubject;  // docs/923 §8 (WishContent.cs), EA bug fix, ON
                case "wishtraitroothh": return Instantiator.kWishTraitRootHh;  // docs/923 §9 (WishContent.cs), EA bug fix, household-visible, ON in the v0.3.5 RC
                case "wishnurturinghh": return Instantiator.kWishNurturingHh;  // docs/923 §10 (WishContent.cs), EA bug fix, household-visible, ON in the v0.3.5 RC
                case "wishpromisedecayhh": return Instantiator.kWishPromiseDecayHh;  // docs/923 §16 (WishContent.cs), EA bug fix, household rule, ON in the v0.3.5 RC
                case "wishgeyserrifthh": return Instantiator.kWishGeyserRiftHh;  // docs/923 §17 (WishContent.cs), EA bug fix, household rule, ON in the v0.3.5 RC
                case "wishlearnskillhh": return Instantiator.kWishLearnSkillHh;  // docs/923 §18 (WishContent.cs), EA bug fix, household-visible, ON in the v0.3.5 RC
                case "wishnolisthh": return Instantiator.kWishNoListHh;  // docs/923 §19 (WishContent.cs), EA bug fix, household-visible, ON in the v0.3.5 RC
                case "wishschoolgatehh": return Instantiator.kWishSchoolGateHh;  // docs/923 §15 (WishContent.cs), EA bug fix, household rule, ON in the v0.3.5 RC
                case "wishdateroothh": return Instantiator.kWishDateRootHh;  // docs/923 §14 (WishContent.cs), EA bug fix, household rule, off
                case "wishpetgatehh": return Instantiator.kWishPetGateHh;  // docs/923 §13 (WishContent.cs), EA bug fix, household rule, off
                case "wishfullmoonhh": return Instantiator.kWishFullMoonHh;  // docs/923 §12 (WishContent.cs), EA bug fix, household rule, ON in the v0.3.5 RC
                case "wishphotosalehh": return Instantiator.kWishPhotoSaleHh;  // docs/923 §11 (WishContent.cs), EA bug fix, household-visible, ON in the v0.3.5 RC
                case "enumcmpnobox": return Instantiator.kEnumCmpNoBox;  // docs/625 §2 (Alloc87Comparers.cs), exact allocation cut, off
                case "alarmcmpnobox": return Instantiator.kAlarmCmpNoBox;  // docs/625 §3 (Alloc87Comparers.cs), exact allocation cut, off
                case "alarmzeroperiod": return Instantiator.kAlarmZeroPeriod;  // docs/609 §6 (GameSpeed78.cs), EA bug fix (hang guard), off
                case "tspawninvdup": return Instantiator.kTreasureSpawnInvDup;  // docs/607 §2 (TreasureSpawn74.cs), EA bug fix, off
                case "megaphonerun": return Instantiator.kMegaphoneRun;  // docs/608 §2 (WalkStyleLeak77.cs), EA bug fix, off
                case "dragoncurserun": return Instantiator.kDragonCurseRun;  // docs/608 §3 (WalkStyleLeak77.cs), EA bug fix, off
                case "vhomewalk": return Instantiator.kVirtualHomeWalk;  // docs/608 §4 (WalkStyleLeak77.cs), EA bug fix, off
                case "sarcmummynpc": return Instantiator.kSarcMummyNpc;  // docs/607 §3 (TreasureSpawn74.cs), EA bug fix, off
                case "pushwaitskip": return Instantiator.kPushWaitSkip;  // docs/604 §2 (PushWait604.cs), EA bug fix, off
                case "newcartest": return Instantiator.kNewCarTest;
                case "outerwearautoloop": return Instantiator.kOuterwearAutoLoop;
                case "outerwearrestore": return Instantiator.kOuterwearRestore;
                case "spoonslavechecks": return Instantiator.kSpoonSlaveChecks;
                case "queueproximity": return Instantiator.kQueueProximity;
                case "subroutefail": return Instantiator.kSubRouteFail;
                case "petwakebed": return Instantiator.kPetWakeBed;
                case "slavewakereason": return Instantiator.kSlaveWakeReason;
                case "routecauselog": return Instantiator.kRouteCauseLog;
                case "scarepriority": return Instantiator.kScarePriority;
                case "groupchatpriority": return Instantiator.kGroupChatPriority;
                case "sandwichalarm": return Instantiator.kSandwichAlarm;
                case "dreamcleanup": return Instantiator.kDreamCleanup;
                case "vehiclefxhelper": return Instantiator.kVehicleFxHelper;
                case "prankditchempty": return Instantiator.kPrankDitchEmpty;
                case "serviceassignexit": return Instantiator.kServiceAssignExit;
                case "serviceshowalarm": return Instantiator.kServiceShowAlarm;
                case "maildogchaser": return Instantiator.kMailDogChaser;
                case "lifeguardsurvey": return Instantiator.kLifeguardSurvey;
                case "moonriselistener": return Instantiator.kMoonRiseListener;
                case "holidaylights": return Instantiator.kHolidayLights;
                case "doorlockowner": return Instantiator.kDoorLockOwner;
                case "elevatorkitten": return Instantiator.kElevatorKitten;
                case "elevatorresetriders": return Instantiator.kElevatorResetRiders;
                case "elevatorsavedlog": return Instantiator.kElevatorSavedLog;
                case "starlightreset": return Instantiator.kStarLightReset;
                case "moondiallistener": return Instantiator.kMoonDialListener;
                case "snublistener": return Instantiator.kSnubListener;
                case "elevatorridertimeout": return Instantiator.kElevatorRiderTimeout;
                case "rolenullguard": return Instantiator.kRoleNullGuard;
                case "regrolenull": return Instantiator.kRegRoleNull;  // ON (EA intent, 2026-12-21) (RegRoleNull.cs, docs/2280): a register tender with no role answers EA's false instead of throwing
                case "homeworkskillbonus": return Instantiator.kHomeworkSkillBonus;
                case "horseranchchallenge": return Instantiator.kHorseRanchChallenge;
                case "digsiteemptypick": return Instantiator.kDigSiteEmptyPick;
                case "oppchainworld": return Instantiator.kOppChainWorld;
                case "teleportcommunitylot": return Instantiator.kTeleportCommunityLot;
                case "dishbcastend": return Instantiator.kDishBcastEnd;  // DishBcastEnd.cs, ON (EA intent, 2026-12-21)
                case "contemplateroom": return Instantiator.kContemplateRoom;      // ContemplateRoom.cs, on
                case "contemplateroomhh": return Instantiator.kContemplateRoomHh;  // ContemplateRoom.cs, on, only with contemplateroom on
                case "photosubjectstars": return Instantiator.kPhotoSubjectStars;
                case "residentspawnslot": return Instantiator.kResidentSpawnSlot;
                case "talkoccupationchance": return Instantiator.kTalkOccupationChance;
                case "discskillthrow": return Instantiator.kDiscSkillThrow;  // ON, EA intent (DiscSkillThrow.cs, docs/2746)
                case "firewalkskill": return Instantiator.kFirewalkSkill;  // ON, EA intent (FirewalkSkill.cs, docs/2118)
                case "panicdrowntimer": return Instantiator.kPanicDrownTimer;  // ON, EA intent (PanicDrownTimer.cs, docs/2747)
                case "shelldoorsummon": return Instantiator.kShellDoorSummon;
                case "disposebase": return Instantiator.kDisposeBase;
                case "saveown": return Instantiator.kSaveOwnSwap;
                case "boardingschoolmoney": return Instantiator.kBoardingSchoolMoney;
                case "freshclothingresume": return Instantiator.kFreshClothingResume;
                case "twinbellyshape": return Instantiator.kTwinBellyShape;
                case "boatstaleswimmer": return Instantiator.kBoatStaleSwimmer;
                case "oppcategoryprotect": return Instantiator.kOppCategoryProtect;
                case "nocommercialcar": return Instantiator.kNoCommercialCar;
                case "scavengernolot": return Instantiator.kScavengerNoLot;
                case "partylotlistener": return Instantiator.kPartyLotListener;
                case "trashpileimport": return Instantiator.kTrashPileImport;
                case "catgymwatch": return Instantiator.kCatGymWatch;
                case "badsecretkey": return Instantiator.kBadSecretKey;
                case "traitlistenerremove": return Instantiator.kTraitListenerRemove;
                case "weddinglistener": return Instantiator.kWeddingListener;
                case "portasknohome": return Instantiator.kPortAskNoHome;
                case "lecturebroadcaster": return Instantiator.kLectureBroadcaster;
                case "residentspawnwalk": return Instantiator.kResidentSpawnWalk;
                case "midlifewishsave": return Instantiator.kMidlifeWishSave;
                case "innerbeautyonce": return Instantiator.kInnerBeautyOnce;
                case "betrayednullsim": return Instantiator.kBetrayedNullSim;
                case "topictestnull": return Instantiator.kTopicTestNull;
                case "opptrackerrelisten": return Instantiator.kOppTrackerRelisten;
                case "traitremovenull": return Instantiator.kTraitRemoveNull;
                case "homeworkcopyold": return Instantiator.kHomeworkCopyOld;
                case "laundrymoodeach": return Instantiator.kLaundryMoodEach;
                case "partycleanupnull": return Instantiator.kPartyCleanupNull;
                case "safelocunhide": return Instantiator.kSafeLocUnhide;
                case "midlifeuiending": return Instantiator.kMidlifeUiEnding;
                case "nemesisnoromance": return Instantiator.kNemesisNoRomance;
                case "sprelcount": return Instantiator.kSpRelCount;
                case "spcollectnull": return Instantiator.kSpCollectNull;
                case "spclonedict": return Instantiator.kSpCloneDict;
                case "linestale": return Instantiator.kLineStale;  // ON in the v0.3.4 RC LineStale.cs (docs/686 §29): a line head whose action ended or sits queued behind another action leaves the line after 5 sim-min, NPC heads
                case "linestalehh": return Instantiator.kLineStaleHh;  // LineStale.cs (docs/686 §29): household and selected heads too, off
                case "linestalelog": return Instantiator.kLineStaleLog;  // LineStale.cs (docs/686 §29): one line per case, off
                case "splotlookup": return Instantiator.kSpLotLookup;
                case "spbucketindex": return Instantiator.kSpBucketIndex;
                case "spcreatemovein": return Instantiator.kSpCreateMoveIn;
                case "splotdensity": return Instantiator.kSpLotDensity;
                case "sproommatejob": return Instantiator.kSpRoommateJob;
                case "spoccultpick": return Instantiator.kSpOccultPick;
                case "townmatch": return Instantiator.kTownMatch;  // TownMatch.cs (docs/12385): story progression picks friends, lovers and enemies among a few candidates by EA's trait and star sign score, ON (better choice)
                case "townjobs": return Instantiator.kTownJobs;  // TownMatch.cs (docs/12385): story progression's job draw also weighs how the career suits the Sim, ON (better choice)
                case "spjobatwork": return Instantiator.kSpJobAtWork;
                case "sprecheck": return Instantiator.kSpRecheck;
                case "sppensionprompt": return Instantiator.kSpPensionPrompt;
                case "hhcleanupdup": return Instantiator.kHhCleanupDup;
                case "virtualhomeshare": return Instantiator.kVirtualHomeShare;
                case "celebalarmnull": return Instantiator.kCelebAlarmNull;
                case "disposevirtualslot": return Instantiator.kDisposeVirtualSlot;
                case "agingalarmcancel": return Instantiator.kAgingAlarmCancel;
                case "virtualmoveindup": return Instantiator.kVirtualMoveInDup;
                case "petpoolghost": return Instantiator.kPetPoolGhost;
                case "eatpostonce": return Instantiator.kEatPostOnce;
                case "motivemultonce": return Instantiator.kMotiveMultOnce;
                case "rhimportcache": return Instantiator.kRhImportCache;  // RhImportCache.cs (docs/692 §7)
                case "rhimportcacheverify": return Instantiator.kRhImportCacheVerify;
                case "taxiwarm": return Instantiator.kTaxiWarm;  // TaxiWarm.cs (docs/910 part 2)
                case "shorememo": return Instantiator.kShoreMemo;  // ON in the v0.3.4 RC ShoreMemo.cs (docs/910 part 3)
                case "shorememoverify": return Instantiator.kShoreMemoVerify;
                case "servicewarm": return Instantiator.kServiceWarm;  // ServiceWarm.cs (docs/910 part 7)
                case "servicechurnlog": return Instantiator.kServiceChurnLog;  // ServiceWarm.cs (docs/910 part 8), diagnostic
                case "termlenguard": return Instantiator.kTermLenGuard;  // TermLenGuard.cs (docs/692 §2): academic multipliers with an out-of-range term length / course load count as 1 instead of throwing (Sim reset), every Sim, off
                case "fightbroadcastend": return Instantiator.kFightBroadcastEnd;
                case "reactioncopy": return Instantiator.kReactionCopy;
                case "carpoolschoolskip": return Instantiator.kCarpoolSchoolSkip;
                case "tvsyncalarm": return Instantiator.kTvSyncAlarm;
                case "photofunds": return Instantiator.kPhotoFunds;
                case "ltrhistorybits": return Instantiator.kLtrHistoryBits;
                case "goodbyepure": return Instantiator.kGoodbyePure;
                case "bathcleanup": return Instantiator.kBathCleanup;
                case "tvwatchskill": return Instantiator.kTvWatchSkill;
                case "computergametype": return Instantiator.kComputerGameType;
                case "moodtankreset": return Instantiator.kMoodTankReset;
                case "reactiongrumpy": return Instantiator.kReactionGrumpy;
                case "trainsimgone": return Instantiator.kTrainSimGone;
                case "stereoupgrade": return Instantiator.kStereoUpgrade;
                case "buffremovedelayed": return Instantiator.kBuffRemoveDelayed;
                case "tvdisclistener": return Instantiator.kTvDiscListener;
                case "fridgetestnull": return Instantiator.kFridgeTestNull;
                case "cancelposturedef": return Instantiator.kCancelPostureDef;
                case "facialidleweight": return Instantiator.kFacialIdleWeight;
                case "bathsituationfx": return Instantiator.kBathSituationFx;
                case "socialnoeffect": return Instantiator.kSocialNoEffect;
                case "guitargnomeboost": return Instantiator.kGuitarGnomeBoost;
                case "distressgate": return Instantiator.kDistressGate;
                case "moodidleflavor": return Instantiator.kMoodIdleFlavor;
                case "protestexit": return Instantiator.kProtestExit;
                case "bonfirecold": return Instantiator.kBonfireCold;  // BonfireSmall.cs (docs/12377): a bonfire that was put out, reset or deleted stops warming, ON
                case "firepitjoin": return Instantiator.kFirePitJoin;  // BonfireSmall.cs (docs/12377): Ask to join at a lit fire pit gives marshmallows instead of a roast without food, ON
                case "ghoststoryend": return Instantiator.kGhostStoryEnd;  // BonfireSmall.cs (docs/12377): listeners of a ghost story whose teller is gone get free, ON
                case "calljarsfree": return Instantiator.kCallJarsFree;  // BonfireSmall.cs (docs/12377): calling a mummy works with six or more canopic jars and leaves none marked as in use, ON
                case "revivedmemories": return Instantiator.kRevivedMemories;  // FamilyKeep.cs (docs/12379): a Sim brought back to life keeps his memories, ON
                case "marrysurname": return Instantiator.kMarrySurname;  // FamilyKeep.cs (docs/12379): at a wedding children who live with neither of the two keep their surname, ON
                case "purgeurnhome": return Instantiator.kPurgeUrnHome;  // FamilyKeep.cs (docs/12379): graves brought along from another town protect their place in the family tree, ON
                case "jogterrain": return Instantiator.kJogTerrain;
                case "lifeguardquit": return Instantiator.kLifeguardQuit;
                case "frolicexit": return Instantiator.kFrolicExit;
                case "shoodef": return Instantiator.kShooDef;
                case "igloolookats": return Instantiator.kIglooLookats;
                case "gohereboatlist": return Instantiator.kGoHereBoatList;
                case "bouncerrole": return Instantiator.kBouncerRole;
                case "tricksocials": return Instantiator.kTrickSocials;
                case "fearfaintundo": return Instantiator.kFearFaintUndo;
                case "lotprune": return Instantiator.kLotPrune;
                case "werewolffind": return Instantiator.kWerewolfFind;
                case "copyhomeworkfx": return Instantiator.kCopyHomeworkFx;
                case "spelltargetend": return Instantiator.kSpellTargetEnd;
                case "foodtraygrill": return Instantiator.kFoodTrayGrill;
                case "compositionnull": return Instantiator.kCompositionNull;
                case "petdreamtimer": return Instantiator.kPetDreamTimer;
                case "awkwardscience": return Instantiator.kAwkwardScience;
                case "chessdefeated": return Instantiator.kChessDefeated;
                case "privacyothers": return Instantiator.kPrivacyOthers;
                case "gigmaster": return Instantiator.kGigMaster;
                case "intmultiple": return Instantiator.kIntMultiple;
                case "doorprivacynull": return Instantiator.kDoorPrivacyNull;
                case "leafburnfail": return Instantiator.kLeafBurnFail;
                case "catchpreyodds": return Instantiator.kCatchPreyOdds;
                case "picnicants": return Instantiator.kPicnicAnts;
                case "loyaldoglay": return Instantiator.kLoyalDogLay;
                case "visitlisteners": return Instantiator.kVisitListeners;
                case "sciencefxstop": return Instantiator.kScienceFxStop;
                case "daycareliking": return Instantiator.kDaycareLiking;
                case "kegbreakage": return Instantiator.kKegBreakage;
                case "romancecooldown": return Instantiator.kRomanceCooldown;
                case "lightcustom": return Instantiator.kLightCustom;
                case "eatpreycancel": return Instantiator.kEatPreyCancel;
                case "meltalarm": return Instantiator.kMeltAlarm;
                case "newspaperdef": return Instantiator.kNewspaperDef;
                case "leaveconvnull": return Instantiator.kLeaveConvNull;
                case "vacationalarms": return Instantiator.kVacationAlarms;
                case "cleanupvfx": return Instantiator.kCleanupVfx;
                case "lookatcopy": return Instantiator.kLookAtCopy;
                case "lottotooltip": return Instantiator.kLottoTooltip;
                case "traiticondislike": return Instantiator.kTraitIconDislike;
                case "roleunprotect": return Instantiator.kRoleUnprotect;
                case "putdownplaced": return Instantiator.kPutDownPlaced;
                case "nullsituation": return Instantiator.kNullSituation;
                case "lightningweights": return Instantiator.kLightningWeights;
                case "plantdormantflip": return Instantiator.kPlantDormantFlip;
                case "plantdormanttime": return Instantiator.kPlantDormantTime;
                case "skateloop": return Instantiator.kSkateLoop;  // SkateLoop.cs, EA bug fix, ON (2026-11-28 import)
                case "rinkexit": return Instantiator.kRinkExit;  // RinkExit.cs, EA bug fix, ON
                case "surfline": return Instantiator.kSurfLine;  // SurfLine.cs, EA bug fix, ON
                case "skateoccult": return Instantiator.kSkateOccult;  // SkateOccult.cs, EA bug fix, ON (2026-11-28 import, natural off/on runs two seeds)
                case "plantroofshelter": return Instantiator.kPlantRoofShelter;
                case "harvestextras": return Instantiator.kHarvestExtras;
                case "shroomslots": return Instantiator.kShroomSlots;
                case "harvestregion": return Instantiator.kHarvestRegion;
                case "wellstealcooldown": return Instantiator.kWellStealCooldown;
                case "oppfailcharge": return Instantiator.kOppFailCharge;
                case "tempforecast": return Instantiator.kTempForecast;
                case "mountfishcost": return Instantiator.kMountFishCost;
                case "firefightercount": return Instantiator.kFirefighterCount;
                case "repairmanskill": return Instantiator.kRepairmanSkill;
                case "roundupreturn": return Instantiator.kRoundUpReturn;
                case "roundupgone": return Instantiator.kRoundUpGone;
                case "policeprank": return Instantiator.kPolicePrank;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (ServiceFix.cs, docs/2040)
                case "policeprankhh": return Instantiator.kPolicePrankHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "burglarcriminal": return Instantiator.kBurglarCriminal;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (ServiceFix.cs, docs/2040)
                case "burglarcriminalhh": return Instantiator.kBurglarCriminalHh;  // the same for household and selected Sims, ON
                case "maidactiveonly": return Instantiator.kMaidActiveOnly;  // EA bug fix, OFF (design: rotation play), never household Sims (ServiceFix.cs, docs/2040)
                case "maidactiveonlyhh": return Instantiator.kMaidActiveOnlyHh;  // no effect on the maid wait: unknown scope never waits (docs/2040 section 4)
                case "repoarrivesettle": return Instantiator.kRepoArriveSettle;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (ServiceFix.cs, docs/2040)
                case "repoarrivesettlehh": return Instantiator.kRepoArriveSettleHh;  // the same for household and selected Sims, ON
                case "carpoolreset": return Instantiator.kCarpoolReset;  // EA bug fix, OFF (no in-game run yet), service NPCs only (ServiceFix.cs, docs/2040)
                case "maidbonehildaquit": return Instantiator.kMaidBonehildaQuit;  // EA bug fix, OFF (no in-game run yet), service NPCs only (ServiceFix.cs, docs/2040)
                case "petharvestvfx": return Instantiator.kPetHarvestVfx;
                case "displaycasereset": return Instantiator.kDisplayCaseReset;
                case "suatgradebonus": return Instantiator.kSuatGradeBonus;
                case "mermaidsharknull": return Instantiator.kMermaidSharkNull;
                case "toweloutdoors": return Instantiator.kTowelOutdoors;  // TowelOutdoors.cs, ON
                case "jetpackflyherecleanup": return Instantiator.kJetpackFlyHereCleanup;
                case "naniteroutefail": return Instantiator.kNaniteRouteFail;
                case "springdanceclear": return Instantiator.kSpringDanceClear;
                case "nectarcopylevel10": return Instantiator.kNectarCopyLevel10;
                case "harvesteatvfx": return Instantiator.kHarvestEatVfx;
                case "buffetemptypick": return Instantiator.kBuffetEmptyPick;
                case "krakenfriendsailor": return Instantiator.kKrakenFriendSailor;
                case "mummycursetrait": return Instantiator.kMummyCurseTrait;
                case "bullridercleanup": return Instantiator.kBullRiderCleanup;
                case "broomtipperformer": return Instantiator.kBroomTipPerformer;
                case "balancingballcareer": return Instantiator.kBalancingBallCareer;
                case "elvisgnomeguard": return Instantiator.kElvisGnomeGuard;
                case "elvisgnomecap": return Instantiator.kElvisGnomeCap;
                case "cattoypickerrel": return Instantiator.kCatToyPickerRel;
                case "gourmetpetrecipe": return Instantiator.kGourmetPetRecipe;
                case "chipfamilycrystal": return Instantiator.kChipFamilyCrystal;
                case "chipcomponentorphan": return Instantiator.kChipComponentOrphan;
                case "chipanycount": return Instantiator.kChipAnyCount;
                case "nanitemerge": return Instantiator.kNaniteMerge;
                case "consignmentlastday": return Instantiator.kConsignmentLastDay;
                case "bartendinghourlypay": return Instantiator.kBartendingHourlyPay;
                case "influencefollowerbonus": return Instantiator.kInfluenceFollowerBonus;
                case "broomarenachoice": return Instantiator.kBroomArenaChoice;
                case "fortunetellerscamodds": return Instantiator.kFortuneTellerScamOdds;
                case "consignmentskillcurve": return Instantiator.kConsignmentSkillCurve;
                case "simbotworld": return Instantiator.kSimbotWorld;
                case "consignmentstockleak": return Instantiator.kConsignmentStockLeak;
                case "herbqualityfloor": return Instantiator.kHerbQualityFloor;
                case "snackbowlslobvfx": return Instantiator.kSnackBowlSlobVfx;
                case "worldpondskatetest": return Instantiator.kWorldPondSkateTest;
                case "pingpongopponent": return Instantiator.kPingPongOpponent;
                case "mermaiddehydratelook": return Instantiator.kMermaidDehydrateLook;
                case "meteormagnetorphan": return Instantiator.kMeteorMagnetOrphan;
                case "daycarelatealarm": return Instantiator.kDaycareLateAlarm;
                case "boatsamenull": return Instantiator.kBoatSameNull;  // ON (EA intent, 2026-12-21) (NullSimGuard.cs, docs/2235): a null Sim in the list no longer throws in Boat.AreSimsUsingTheSameBoat
                case "daycaresitnull": return Instantiator.kDaycareSitNull;  // ON (EA intent, 2026-12-21) (NullSimGuard.cs, docs/2235): a Sim without autonomy is in no daycare situation
                case "boxofmysterywoohoo": return Instantiator.kBoxOfMysteryWooHoo;
                case "bodysculptorweight": return Instantiator.kBodySculptorWeight;
                case "nectarconsignvalue": return Instantiator.kNectarConsignValue;
                case "straygnometns": return Instantiator.kStrayGnomeTns;
                case "dogswimslots": return Instantiator.kDogSwimSlots;
                case "fragmentreconstruct": return Instantiator.kFragmentReconstruct;
                case "labobjectpush": return Instantiator.kLabObjectPush;
                case "businessplannerrun": return Instantiator.kBusinessPlannerRun;
                case "futuredescendantsize0": return Instantiator.kFutureDescendantSize0;
                case "junglegymexitqueue": return Instantiator.kJungleGymExitQueue;
                case "wildhorselot": return Instantiator.kWildHorseLot;
                case "fridgeskip": return Instantiator.kFridgeSkip;          // off (FridgeSkip.cs, docs/895 §6): Put Away Leftovers takes another fridge after a failed one
                case "fridgeskiphh": return Instantiator.kFridgeSkipHh;  // off (FridgeSkip.cs, docs/895 §6): the same for household and selected Sims, only with fridgeskip on
                case "tendskip": return Instantiator.kTendSkip;              // off (TendSkip.cs, docs/895): a Tend Garden run does not re-plan to a plant whose route failed in the run
                case "tendclip": return Instantiator.kTendClip;              // off (TendSkip.cs, docs/895 §2): a boxed-in plant is reached after the grace through only its blocking objects
                case "tendcliphh": return Instantiator.kTendClipHh;  // off (TendSkip.cs, docs/895 §2): the same for household and selected Sims, only with tendclip on
                case "tendskiphh": return Instantiator.kTendSkipHh;
                case "reachmemofire": return Instantiator.kReachMemoFire;        // off (ReachMemo.cs, docs/721): fires an NPC could not reach are not re-planned until the lot's portals or fires change
                case "reachmemodish": return Instantiator.kReachMemoDish;        // off (ReachMemoDish.cs, docs/721 �6): sinks / dishwashers an NPC's dish clean-up could not route to are not re-planned until the lot's portals change
                case "reachmemodishhh": return Instantiator.kReachMemoDishHh;    // off (ReachMemoDish.cs, docs/721 �6): the same for household and selected Sims, only with reachmemodish on
                case "reachmemofirehh": return Instantiator.kReachMemoFireHh;    // off (ReachMemo.cs, docs/721): the same for household and selected Sims
                case "windowreachmemo": return Instantiator.kWindowReachMemo;    // off (WindowReachMemo.cs, docs/714): window extinguish spots with no destination are not re-planned (spread probe, NPCs)
                case "windowreachmemohh": return Instantiator.kWindowReachMemoHh;  // off (WindowReachMemo.cs, docs/714): the same for household firefighters
                case "wildlotskip": return Instantiator.kWildLotSkip;        // off (WildLotSkip.cs, docs/656 §8.3)
                case "petstartleskip": return Instantiator.kPetStartleSkip;  // off (PetStartleSkip.cs, docs/656 §8.1)
                case "botcopyrules": return Instantiator.kBotCopyRules;  // BotCopyRules.cs (docs/2203): the sauna cuddle and the computer Leave University picker take EA's Plumbot rule, ON (restores EA intent)
                case "harpcomp": return Instantiator.kHarpComp;  // ON (HarpComp.cs, docs/3403)
                case "evindex": return Instantiator.kEvIndex;  // ON (EvIndex.cs, docs/3404)
                case "lotscanorder": return Instantiator.kLotScanOrder;  // ON (LotScanOrder.cs, docs/3405)
                case "careertransfergate": return Instantiator.kCareerTransferGate;  // CareerTransferGate.cs (docs/3501): a career transfer card is skipped when DoTransfer would refuse the rolled level, ON (restores EA intent: no offer that silently does nothing)
                case "oppsuppresscards": return Instantiator.kOppSuppressCards;  // OppSuppressCards.cs (docs/3503): with the suppress-opportunity-dialogs option on, career opportunity events leave the daily roll so chance cards keep EA's rate, ON
                case "oppupdatefast": return Instantiator.kOppUpdateFast;  // OppUpdateFast.cs (docs/3506): OpportunityManager.UpdateOpportunities skips its 7 list allocations and table walk for Sims with no opportunity (exact), ON
                case "scorethrowkeep": return Instantiator.kScoreThrowKeep;  // ScoreThrowKeep.cs (docs/3204): a pair whose scoring throws leaves the shared map only after 2 actors or 5 throws, ON (bug fix)
                case "desireslope": return Instantiator.kDesireSlope;  // DesireSlope.cs (docs/3206): desire slope kept per scorer and commodity for the sim tick, ON (perf)
                case "lonerroom": return Instantiator.kLonerRoom;  // LonerRoom.cs (docs/3207): the Loner crowd penalty counts the Sims in the object's room, ON (EA intent)
                case "bcastorder": return Instantiator.kBcastOrder;  // BcastOrder.cs (docs/3208): GetInRadiusSims cheap rejects before the raycasts, same set and order, ON (perf)
                case "tombfogskip": return Instantiator.kTombFogSkip;  // WorldGate.cs (docs/3201): tomb/fog room checks answer false at once in a world with no tomb or hidden room, ON (exact, perf)
                case "scubalotskip": return Instantiator.kScubaLotSkip;  // WorldGate.cs (docs/3201): ScubaLotTests answers Pass at once in a world with no diving lot, ON (exact, perf)
                case "rhtypeindex": return Instantiator.kRhTypeIndex;  // RhTypeIndex.cs (docs/3903): RabbitHole.GetRabbitHolesOfType answers from a per-world rabbit-hole array and per-type index (checked by a native count and a destroyed test before every answer) instead of a world query plus an O(n^2) filter per call, ON
                case "neatimmediate": return Instantiator.kNeatImmediate;  // ReactImmediate.cs (docs/3200): Neat Sims may use immediate items on a dirty object, ON (restores EA intent)
                case "reactimmediate": return Instantiator.kReactImmediate;  // ReactImmediate.cs (docs/3200): a broadcaster whose sides are all immediate definitions needs no scoring, ON (restores EA intent)
                case "physedsports": return Instantiator.kPhysEdSports;  // ON (PhysEdSports.cs, docs/3401)
                case "oppcalltime": return Instantiator.kOppCallTime;  // OppCallTime.cs (docs/3505): household opportunity calls ring at the drawn time of day instead of up to 59 minutes late (EA's GetMinutesFromNowToPlaceOpportunityCall rule), ON
                case "hudselectkeep": return Instantiator.kHudSelectKeep;  // off (HudSelectKeep.cs; hook installed only when on at load)
                case "stalelevellog": return Instantiator.kStaleLevelLog;  // off, log only (StaleLevel.cs)
                case "stalelevel": return Instantiator.kStaleLevel;  // off (StaleLevel.cs)
                case "stalelevelhh": return Instantiator.kStaleLevelHh;  // off (StaleLevel.cs)
                case "petlonghome": return Instantiator.kPetLongHome;        // off (PetLongHome.cs, docs/656 §8.2)
                case "petarrivepoint": return Instantiator.kPetArrivePoint;  // off (PetArrivePoint.cs, docs/656 §4.1)
                case "strayleave": return Instantiator.kStrayLeave;          // off (StrayLeave.cs, docs/656 §4.2)
                case "petlongvisit": return Instantiator.kPetLongVisit;      // off (PetLongHome.cs, docs/656 §4.3)
                case "harvesterunripe": return Instantiator.kHarvesterUnripe;
                case "hottubseatposture": return Instantiator.kHotTubSeatPosture;
                case "teenpartybreakup": return Instantiator.kTeenPartyBreakUp;
                case "dogswimaroundlist": return Instantiator.kDogSwimAroundList;
                case "tutorballoonalarm": return Instantiator.kTutorBalloonAlarm;
                case "chemistryvfx": return Instantiator.kChemistryVfx;
                case "dartboardvfx": return Instantiator.kDartboardVfx;
                case "wardrobewandvfx": return Instantiator.kWardrobeWandVfx;
                case "petdroolvfx": return Instantiator.kPetDroolVfx;
                case "timeportalvfx": return Instantiator.kTimePortalVfx;
                case "haystackvfx": return Instantiator.kHayStackVfx;
                case "hayscattertime": return Instantiator.kHayScatterTime;
                case "hauntedgnomeinv": return Instantiator.kHauntedGnomeInv;
                case "houdinignomeleak": return Instantiator.kHoudiniGnomeLeak;
                case "showstagefxend": return Instantiator.kShowStageFxEnd;
                case "soakedpetselfreact": return Instantiator.kSoakedPetSelfReact;
                case "tagbagsurfaceleak": return Instantiator.kTagBagSurfaceLeak;
                case "equestriantrophyname": return Instantiator.kEquestrianTrophyName;
                case "rubbleuselist": return Instantiator.kRubbleUseList;
                case "backpacklotleak": return Instantiator.kBackpackLotLeak;
                case "streetartmasterboost": return Instantiator.kStreetArtMasterBoost;
                case "bubblingspringsreset": return Instantiator.kBubblingSpringsReset;
                case "floorswitchuselist": return Instantiator.kFloorSwitchUseList;
                case "donationbuffchance": return Instantiator.kDonationBuffChance;
                case "vampirefruitsnack": return Instantiator.kVampireFruitSnack;
                case "fallenrockcollected": return Instantiator.kFallenRockCollected;
                case "spellbooksummonload": return Instantiator.kSpellBookSummonLoad;
                case "chocfountaingeyser": return Instantiator.kChocFountainGeyser;
                case "hypnotrickrelease": return Instantiator.kHypnoTrickRelease;
                case "voodoofairyfadein": return Instantiator.kVoodooFairyFadeIn;
                case "saunatubclear": return Instantiator.kSaunaTubClear;
                case "slotmachinedefs": return Instantiator.kSlotMachineDefs;
                case "treewishingwell": return Instantiator.kTreeWishingWell;
                case "playpentalkcast": return Instantiator.kPlaypenTalkCast;
                case "ovenmenunull": return Instantiator.kOvenMenuNull;
                case "fvstandskillcurve": return Instantiator.kFvStandSkillCurve;
                case "pokerdeadplayer": return Instantiator.kPokerDeadPlayer;
                case "roulettehackreset": return Instantiator.kRouletteHackReset;
                case "coopeggquality": return Instantiator.kCoopEggQuality;
                case "safespotpool": return Instantiator.kSafeSpotPool;
                case "spotcheck": return Instantiator.kSpotCheck;
                case "houseboatlegmemo": return Instantiator.kHouseboatLegMemo;              // off (HouseboatLegMemo.cs, docs/853 §2)
                case "houseboatgangwayrescue": return Instantiator.kHouseboatGangwayRescue;  // off (HouseboatGangwayRescue.cs, docs/853 §3)
                case "boatroamcap": return Instantiator.kBoatRoamCap;                        // off (BoatRoamCap.cs, docs/853 §4)
                case "safespotdedupe": return Instantiator.kSafeSpotDedupe;
                case "safespotradius": return Instantiator.kSafeSpotRadiusOn;  // ON in the v0.3.4 RC Fixes.cs SafeSpotParams (docs/960 �4.5): SafeSpot's searches bounded to kSafeSpotRadius m
                case "safespotnonestop": return Instantiator.kSafeSpotNoneStop;  // Fixes.cs SafeSpotBody (docs/960 �4.1): a failed fresh search ends the fresh tries (the retries repeat it exactly), off
                case "watchdogactors": return Instantiator.kWatchdogActors;  // RouteFixes.cs StuckWatchdog (docs/960 �4.2): the pass walks LotManager.Actors instead of a world query, off
                case "designercookmetric": return Instantiator.kDesignerCookMetric;  // docs/2226 (DesignerCookMetric.cs), EA bug fix, ON (EA intent, 2026-12-21)
                case "paparazziradius": return Instantiator.kPaparazziRadius;  // PaparazziRadius.cs (docs/960 �4.6): a paparazzo's spot search stops at the refollow range (10 m), NPC actors only, off
                case "musicboxreset": return Instantiator.kMusicBoxReset;  // MusicBoxReset.cs, ON (EA intent, 2026-12-21)
                case "beeattackstale": return Instantiator.kBeeAttackStale;  // BeeAttackStale.cs, ON (EA intent, 2026-12-21)
                case "beeattackstalehh": return Instantiator.kBeeAttackStaleHousehold;  // BeeAttackStale.cs, ON (EA intent, 2026-12-21)
                case "carpetfailmemo": return Instantiator.kCarpetFailMemo;  // CarpetFailMemo.cs (docs/960 �4.4): a pet's failed carpet search in a rugless room is not repeated for 10 sim-minutes, off
                case "carpetfailmemohh": return Instantiator.kCarpetFailMemoHh;  // CarpetFailMemo.cs: household and selected pets too, off
                case "horseshoeactors": return Instantiator.kHorseshoeActors;  // HorseshoeSolo.cs (docs/960 �4.3): courts from the Sims' interactions instead of a world query, off
                case "woohoosnap": return Instantiator.kWooHooSnap;  // WooHooSnap.cs (docs/686 §20): a WooHoo partner (NPC pairs) whose route to the bed, shower or other object fails is put on its spot, ON (2026-11-29 decision)
                case "woohoosnaphh": return Instantiator.kWooHooSnapHousehold;  // WooHooSnap.cs: the same for pairs with a household or selected Sim, ON (2026-11-29, Rodney: explicit household-rule exception, a backup after EA's route failed)
                case "modsubclass": return Instantiator.kModSubclass;  // ON in the v0.3.4 RC (ModSubclass.cs, docs/948 sec 2)
                case "woohoosnaplog": return Instantiator.kWooHooSnapLog;  // WooHooSnap.cs (docs/686 §20): one line per act, off
                case "pairsnap": return Instantiator.kPairSnap;  // WooHooSnap.cs (docs/686 §20): a paired social (kiss, hug) of two NPCs within 3 m whose placement or route fails is lined up by a snap, ON (2026-11-29 decision)
                case "pairsnaphh": return Instantiator.kPairSnapHousehold;  // WooHooSnap.cs: the same for pairs with a household or selected Sim, ON (2026-11-29, Rodney: explicit household-rule exception, a backup after EA's route failed)
                case "lineswitch": return Instantiator.kLineSwitch;  // LineSwitch.cs (docs/686 §25): a Sim waiting in a toilet, sink, shower or bath line takes a free twin object of the lot after 2 sim-min, NPCs, off
                case "lineswitchhh": return Instantiator.kLineSwitchHh;  // LineSwitch.cs (docs/686 §25): household and selected Sims too (their own autonomous actions only), off
                case "lineswitchaio": return Instantiator.kLineSwitchAio;  // ON in the v0.3.4 RC LineSwitch.cs (docs/967 �4): lineswitch's free-twin rule for all-in-one bathroom and sonic shower lines
                case "tvdisclisten": return Instantiator.kTvDiscListen;  // ON in the v0.3.4 RC EA bug fix (SibHits.cs, docs/967 �2)
                case "tvdisclistenhh": return Instantiator.kTvDiscListenHh;  // household gate of tvdisclisten
                case "fryertarget": return Instantiator.kFryerTarget;  // ON in the v0.3.4 RC EA bug fix (SibHits.cs, docs/967 �3)
                case "fryertargethh": return Instantiator.kFryerTargetHh;  // household gate of fryertarget
                case "weatherstonestuck": return Instantiator.kWeatherStoneStuck;  // ON in the v0.3.4 RC EA bug fix (SibHits.cs, docs/967 �5)
                case "weatherstonestuckhh": return Instantiator.kWeatherStoneStuckHh;  // household gate of weatherstonestuck
                case "fertilitybuff": return Instantiator.kFertilityBuff;  // ON in the v0.3.4 RC EA bug fix (SibHits.cs, docs/967 �6)
                case "fertilitybuffhh": return Instantiator.kFertilityBuffHh;  // was the household gate of fertilitybuff; not read since 2026-12-20 (docs/967 §6.1)
                case "lineswitchlog": return Instantiator.kLineSwitchLog;  // LineSwitch.cs (docs/686 §25): one line per case, off
                case "rhskipunseen": return Instantiator.kRhSkipUnseen;  // UnseenSkip.cs (docs/686 §37), off
                case "rhskiphhunseen": return Instantiator.kRhSkipHhUnseen;  // UnseenSkip.cs (docs/686 §37), off
                case "lineswitchpc": return Instantiator.kLineSwitchPc;  // UnseenSkip.cs (docs/686 §37), off
                case "bookskipunseen": return Instantiator.kBookSkipUnseen;  // UnseenSkip.cs (docs/686 §37), off
                case "bookskiphhunseen": return Instantiator.kBookSkipHhUnseen;  // UnseenSkip.cs (docs/686 §37), off
                case "gymtwin": return Instantiator.kGymTwin;  // UnseenSkip.cs (docs/686 §37), off
                case "servingsharehhunseen": return Instantiator.kServingShareHhUnseen;  // UnseenSkip.cs (docs/686 §37), off
                case "slidehang": return Instantiator.kSlideHang;  // UnseenSkip.cs (docs/686 §37), off
                case "slidehanghh": return Instantiator.kSlideHangHh;  // UnseenSkip.cs (docs/686 §37), off
                case "nextplan": return Instantiator.kNextPlan;  // NextPlan.cs (docs/686 §38): a Sim whose queue ran empty runs EA's autonomy pass at once (NPCs, high LOD, per-tick budget), ON (2026-11-29 decision)
                case "nextplanhh": return Instantiator.kNextPlanHh;  // NextPlan.cs: household and selected Sims too (the active Sim keeps EA's delay), ON (2026-11-29 decision)
                case "doorseat": return Instantiator.kDoorSeat;  // DoorSeat.cs (docs/686 §39): a chair's pull-out / feet test refused only by a door's keep-clear area is allowed for NPCs, ON
                case "doorseathh": return Instantiator.kDoorSeatHh;  // DoorSeat.cs: the same for household and selected Sims (stands alone), ON
                case "seatreach": return Instantiator.kSeatReach;  // DoorSeat.cs (docs/686 §39.3): a seat out of reach: pull-out allowed, grace, clip walk to its slot, NPCs, ON
                case "seatreachhh": return Instantiator.kSeatReachHh;  // DoorSeat.cs: the same for household and selected Sims, ON
                case "seatsnaphh": return Instantiator.kSeatSnapHh;  // DoorSeat.cs: household, selected and unknown-scope Sims snap onto a seat only when unseen at the Sim and at the seat, ON
                case "seatsnap": return Instantiator.kSeatSnap;  // DoorSeat.cs: seatreach's snap onto the slot when no clip walk exists (fade on screen), ON
                case "nextplanlog": return Instantiator.kNextPlanLog;  // NextPlan.cs: one line per pass (capped), off
                case "sinkfree": return Instantiator.kSinkFree;  // SinkFree.cs (docs/686 §40): dish cleanup washes at the nearest free sink when EA's pick is busy (NPCs), ON
                case "snackbowlfunds": return Instantiator.kSnackBowlFunds;  // SnackBowlFunds.cs (docs/2141): Put out snack bowl on a professional bar is greyed out with EA's NotEnoughMoney tooltip when the household cannot pay for it, ON (restores EA intent)
                case "sinkfreehh": return Instantiator.kSinkFreeHh;  // SinkFree.cs: the same for household and selected Sims, off
                case "sinkfreelog": return Instantiator.kSinkFreeLog;  // SinkFree.cs: one line per busy pick
                case "facilityplan": return Instantiator.kFacilityPlan;  // FacilityPlan.cs (docs/686 §36): NPCs pick and wait for the toilet, shower, bath or sink that frees soonest, or do something else first, ON (2026-11-29 decision)
                case "facilityplanhh": return Instantiator.kFacilityPlanHh;  // FacilityPlan.cs (docs/686 §36): household and selected Sims too, ON (2026-11-29 decision)
                case "facilityplanlog": return Instantiator.kFacilityPlanLog;  // FacilityPlan.cs (docs/686 §36): one line per case, off
                case "facilityquick": return Instantiator.kFacilityQuick;  // FacilityPlan.cs (docs/686 §36.5): an NPC's shower, bath or toilet use ends at 85 % for an urgent waiter, off
                case "facilityquickhh": return Instantiator.kFacilityQuickHh;  // FacilityPlan.cs: household and selected users too, off
                case "facilitychain": return Instantiator.kFacilityChain;  // FacilityPlan.cs (docs/686 §36.4): toilet and shower or bath in one visit, NPCs, off
                case "facilitychainhh": return Instantiator.kFacilityChainHh;  // FacilityPlan.cs: household and selected Sims too, off
                case "showerpeeplan": return Instantiator.kShowerPeePlan;  // ShowerShare.cs (docs/686 §36.6): a shower fills the bladder of an NPC that has to pee soon, toilets or not, ON (Rodney 2026-12-19)
                case "showerpeeplanhh": return Instantiator.kShowerPeePlanHh;  // ShowerShare.cs: household and selected Sims too, ON (Rodney 2026-12-19)
                case "showerdirty": return Instantiator.kShowerDirty;  // ShowerShare.cs (docs/686 §36.6): shower-pee and shared showers leave Hygiene at 88 % / 90 %, off  // LineSwitch.cs (docs/686 §25): one line per case, off
                case "fridgeff": return Instantiator.kFridgeFf;  // FridgeFf.cs (docs/686 §36.11): an unseen NPC at a busy fridge takes its food at once, ON (#743)
                case "fridgeshare": return Instantiator.kFridgeShare;  // FridgeShare.cs (docs/686 §41): two short fridge uses at once, a waiter at the fridge before a head still walking over (NPCs), off
                case "fridgesharehh": return Instantiator.kFridgeShareHh;  // FridgeShare.cs: the same for household and selected Sims, off
                case "fridgesharelog": return Instantiator.kFridgeShareLog;  // FridgeShare.cs: one line per share / give-way / release
                case "fridgeffunseen": return Instantiator.kFridgeFfUnseen;  // FridgeFf.cs: the same for unseen household Sims (not the selected Sim), the player's opt-in, off
                case "fridgefflog": return Instantiator.kFridgeFfLog;  // FridgeFf.cs: one line per fast grab
                case "pairsnaplog": return Instantiator.kPairSnapLog;  // WooHooSnap.cs (docs/686 §20): one line per act, off
                case "slotretry": return Instantiator.kSlotRetry;  // SlotRetry.cs (docs/686 §24): a failed walk to an object's slot list or seats is retried quietly, every human Sim, ON (2026-11-28 import)
                case "slotretrylog": return Instantiator.kSlotRetryLog;  // SlotRetry.cs (docs/686 §24): one line per case, off
                case "queuewake": return Instantiator.kQueueWake;  // QueueWake.cs (docs/686 §23): the first entry of an idle household or selected Sim wakes its loop at once, ON (2026-11-29 decision)
                case "autqueuehh": return Instantiator.kAutQueueHh;  // AutQueue.cs (docs/983): a waiting household or selected Sim is searched before the NPCs in the autonomy manager's queue (NPC turn after kAutQueueHhRun in a row), off
                case "autqueuelog": return Instantiator.kAutQueueLog;  // AutQueue.cs (docs/983): queue wait census only (household / NPC), off
                case "queuewakelog": return Instantiator.kQueueWakeLog;  // QueueWake.cs (docs/686 §23): one line per wake, off
                case "partnerpull": return Instantiator.kPartnerPull;  // PartnerPull.cs (docs/686 §21): a Sim waiting on a partner whose linked half is queued behind an autonomous action gets the half moved up and the action ended (EA's prioritize), NPC partners, ON (2026-11-29 decision; household and selected partners kept since #785)
                case "partnerpullhh": return Instantiator.kPartnerPullHh;  // PartnerPull.cs (docs/686 §21): household and selected Sims too, off
                case "partnerpulllog": return Instantiator.kPartnerPullLog;  // PartnerPull.cs (docs/686 §21): one line per pull or kept case, off
                case "readwalk": return Instantiator.kReadWalk;  // ReadWalk.cs (docs/686 §22): a bedtime story's parent walks straight to the sit slot of the child's bed part, every Sim, ON
                case "readwalklog": return Instantiator.kReadWalkLog;  // ReadWalk.cs (docs/686 §22): one line per act, off
                case "birthroute": return Instantiator.kBirthRoute;
                case "putdownplace": return Instantiator.kPutDownPlace;
                case "awardkeep": return Instantiator.kAwardKeep;
                case "ceremonyspot": return Instantiator.kCeremonySpot;
                case "eventcrowdring": return Instantiator.kEventCrowdRing;
                case "eventrouteretry": return Instantiator.kEventRouteRetry;
                case "simfestkeep": return Instantiator.kSimFestKeep;
                case "weddingarchkeep": return Instantiator.kWeddingArchKeep;
                case "weddingcleanup": return Instantiator.kWeddingCleanup;
                case "hsgradkeep": return Instantiator.kHsGradKeep;
                case "unigradkeep": return Instantiator.kUniGradKeep;
                case "bsrefund": return Instantiator.kBsRefund;
                case "boobytrapsnitch": return Instantiator.kBoobyTrapSnitch;  // EA bug fix, off (BoobyTrapSnitch.cs, docs/2149): one booby trap or stink bomb is punished once, not once per Sim walking in
                case "boobytrapsnitchhh": return Instantiator.kBoobyTrapSnitchHh;  // the same for household and selected pranksters, ON (EA intent, 2026-12-21)
                case "comboprotest": return Instantiator.kComboProtest;
                case "combovenue": return Instantiator.kComboVenue;
                case "combosituation": return Instantiator.kComboSituation;
                case "combojob": return Instantiator.kComboJob;
                case "comboprotestlot": return Instantiator.kComboProtestLot;
                case "comboopp": return Instantiator.kComboOpp;
                case "hiddenroomnpc": return Instantiator.kHiddenRoomNpc;
                case "quitsimreset": return Instantiator.kQuitSimReset;
                case "hiddenroomspawn": return Instantiator.kHiddenRoomSpawn;
                case "aptleave": return Instantiator.kAptLeave;
                case "partyoutcome": return Instantiator.kPartyOutcome;
                case "partymotive": return Instantiator.kPartyMotive;
                case "filtergridleak": return Instantiator.kFilterGridLeak;
                case "compositorghost": return Instantiator.kCompositorGhost;
                case "caspuckevents": return Instantiator.kCasPuckEvents;
                case "famcursorleak": return Instantiator.kFamCursorLeak;
                case "casexitsweep": return Instantiator.kCasExitSweep;
                case "seasonlistener": return Instantiator.kSeasonListener;
                case "casfiltergrid": return Instantiator.kCasFilterGrid;
                case "convturn": return Instantiator.kConvTurn;
                case "npcdriverpool": return Instantiator.kNpcDriverPool;
                case "bookcarry": return Instantiator.kBookCarry;
                case "ageupabort": return Instantiator.kAgeUpAbort;
                case "rewardgiver": return Instantiator.kRewardGiver;
                case "datingprofile": return Instantiator.kDatingProfile;
                case "leavejobdispose": return Instantiator.kLeaveJobDispose;
                case "invnotyet": return Instantiator.kInvNotYet;
                case "metricskillmissing": return Instantiator.kMetricSkillMissing;
                case "fireworksfizzle": return Instantiator.kFireworksFizzle;
                case "boatroutenull": return Instantiator.kBoatRouteNull;
                case "unseenrelax": return Instantiator.kUnseenRelax;
                case "iafailmemo": return Instantiator.kIaFailMemo;
                case "boattrip": return Instantiator.kBoatTrip;
                case "boatplace": return Instantiator.kBoatPlace;
                case "retryscope": return Instantiator.kRetryScope;
                case "boatlandstuck": return Instantiator.kBoatLandStuck;
                case "boatskireboard": return Instantiator.kBoatSkiReboard;  // BoatSkiReboard.cs (docs/2643): a failed re-board after waterskiing no longer strips the boat's driver, ON (EA bug fix)
                case "outfitmissing": return Instantiator.kOutfitMissing;
                case "ageupdupinst": return Instantiator.kAgeUpDupInst;
                case "overwatchresetgone": return Instantiator.kOverwatchResetGone;
                case "motivesnohousehold": return Instantiator.kMotivesNoHousehold;
                case "frontstageowner": return Instantiator.kFrontStageOwner;
                case "careerskillnull": return Instantiator.kCareerSkillNull;
                case "stuckhbskip": return Instantiator.kStuckHbSkip;
                case "turnjigskip": return Instantiator.kTurnJigSkip;
                case "overwatchrelretry": return Instantiator.kOverwatchRelRetry;
                case "fightorphanwait": return Instantiator.kFightOrphanWait;
                case "poolnolane": return Instantiator.kPoolNoLane;
                case "autonomyfailcooldownhh": return Instantiator.kAutonomyFailCooldownHh;  // AutonomyFailCooldown.cs: household, selected and unknown-scope Sims too, off
                case "autonomyfailcooldownimm": return Instantiator.kAutonomyFailCooldownImm;  // AutonomyFailCooldown.cs "Immediate offers": an NPC's mop and pet puddle follow-ups count on its offer, off
                case "routefailflagfix": return Instantiator.kRouteFailFlagFix;  // RouteFailFlagCore.cs: the watchdog's failed-plan count and mopunreachable's skip see through EA's route-fail turn and its RouteFailed, off
                case "autonomyfailcooldown": return Instantiator.kAutonomyFailCooldown;
                case "venuepicktime": return Instantiator.kVenuePickTime;
                case "venuepickfast": return Instantiator.kVenuePickFast;
                case "fireworkswatchlate": return Instantiator.kFireworksWatchLate;
                case "rolenullpurge": return Instantiator.kRoleNullPurge;
                case "errortraploop": return Instantiator.kErrorTrapLoop;
                case "fightstaycap": return Instantiator.kFightStayCap;
                case "loopidlebridge": return Instantiator.kLoopIdleBridge;
                case "bridgeguard": return Instantiator.kBridgeGuard;
                case "bookhand": return Instantiator.kBookHand;
                case "bookhanddiag": return Instantiator.kBookHandDiag;
                case "petpoolorphan": return Instantiator.kPetPoolOrphan;
                case "errortrapsims": return Instantiator.kErrorTrapSims;
                case "celebritydeadsim": return Instantiator.kCelebrityDeadSim;
                case "seasonsdeadsim": return Instantiator.kSeasonsDeadSim;
                case "ghostreactdeadsim": return Instantiator.kGhostReactDeadSim;
                case "casuihandlers": return Instantiator.kCasUiHandlers;
                case "errortraplookup": return Instantiator.kErrorTrapLookup;
                case "errortrapctl": return Instantiator.kErrorTrapCtl;
                case "dreamnodedeadsim": return Instantiator.kDreamNodeDeadSim;
                case "overwatchdeadsim": return Instantiator.kOverwatchDeadSim;
                case "simrefsdeadsim": return Instantiator.kSimRefsDeadSim;
                case "outfitwaitsaved": return Instantiator.kOutfitWaitSaved;
                case "deadsimcount": return Instantiator.kDeadSimCount;
                case "deadsimhollow": return Instantiator.kDeadSimHollow;
                case "dnpsubjectcache": return Instantiator.kDnpSubjectCache;
                case "hudunsub": return Instantiator.kHudUnsub;
                case "mapviewkeep": return Instantiator.kMapViewKeep;
                case "tinyuieventreg": return Instantiator.kTinyUiEventReg;
                case "customctlsweep": return Instantiator.kCustomCtlSweep;
                case "exitcbsweep": return Instantiator.kExitCbSweep;
                case "dnppetkeys": return Instantiator.kDnpPetKeys;
                case "dnpobjkeys": return Instantiator.kDnpObjKeys;
                case "reltablesapart": return Instantiator.kRelTablesApart;
                case "ageupswap": return Instantiator.kAgeUpSwap;
                case "asyncjigsync": return Instantiator.kAsyncJigSync;
                case "deadrefsweep": return Instantiator.kDeadRefSweep;
                case "deadrefcadence": return Instantiator.kDeadRefCadence;  // docs/330, ON (sub-switch of deadrefsweep: old cadence when off)
                case "deadrefexact": return Instantiator.kDeadRefExact;  // docs/334, OFF (LC-1 exact cuts of the cadence pass)
                case "deadrefexactverify": return false;  // docs/334, OFF, test only: partition lists compared with the filter passes
                case "deadrefdelta": return Instantiator.kDeadRefDelta;  // docs/336, OFF (LC-5: owner / handler / cooking holders stepped from a holder index on event passes)
                case "deadrefslimuse": return Instantiator.kDeadRefSlimUse;  // docs/336, OFF (needs deadrefdelta: phase 10 walks only objects with a use list)
                case "simdescindex": case "simdescindexverify": return false;  // docs/359, OFF: SimDescription.Find from the description index (SimDescIndex.cs); verify = every answered lookup compared
                case "deadrefperlot": return Instantiator.kDeadRefPerLot;  // docs/336 §9, OFF (LC-6a: typed phases gather from per-lot lists)
                case "deadrefdescrev": return Instantiator.kDeadRefDescRev;  // docs/333 LC-7, OFF (phase 4 from a reverse index of description references)
                case "deadrefdeltaverify": return false;  // docs/336, OFF, test only: objects outside the index checked for gone holders
                case "viewerpushdelta": return Instantiator.kViewerPushDelta;  // docs/330, ON (old every-wake push when off)
                case "viewerridehooks": return Instantiator.kViewerRideHooks;  // docs/335, off (needs viewerpushdelta)
                case "viewerridehookshadow": return Instantiator.kViewerRideHookShadow;  // docs/335 diagnostic, off
                case "farhold": return Instantiator.kFarHold || ShortcutOn("farfirst");  // docs/358, off; docs/410 S6: on with farfirst
                case "farsimring": return Instantiator.kFarSimRing || ShortcutOn("farfirst");  // FarSimRing.cs (FS-11), off; on with farfirst like farhold: had no case, so no package could turn it on
                case "farsimnraas": return Instantiator.kFarSimNraas && ShortcutOn("farfirst");  // FarSimNraas.cs (FS-14): on with farfirst (had no case: with NRaas StoryProgression loaded the far gate stayed closed in every package); kFarSimNraas=False in a package wins over farfirst, so the NRaas shims can ship off
                case "farfirst": return Instantiator.kFarFirst;  // docs/410 S6 far-first arm, ON in the clouding release (Rodney 2026-12-12)
                case "farsim": case "farsimt3": case "farsimt4": case "farsimoneinst": return ShortcutOn("farfirst");  // docs/410 S6: were off through the default; farsim too, else FsOn never starts the far driver (UhGate 11)
                case "farholdshadow": return Instantiator.kFarHoldShadow;  // docs/358 diagnostic, off
                case "farobj": return Instantiator.kFarObj;  // docs/358, off
                case "farobjlight": return Instantiator.kFarObjLight;  // docs/358, off
                case "farobjshadow": return Instantiator.kFarObjShadow;  // docs/358 diagnostic, off
                case "farobjlot": return Instantiator.kFarObjLot;  // docs/358 §9 (FO-4), off
                case "farobjapply": return Instantiator.kFarObjApply;  // docs/358 section 12 (FO-7), off
                case "fo6oracle": return Instantiator.kFarFo6Oracle;  // docs/385 §9 (far-stack step 3) diagnostic, off
                case "farobjfire": return Instantiator.kFarObjFire;  // docs/358 section 18 (FO-11), off
                case "farobjlotshadow": return Instantiator.kFarObjLotShadow;  // docs/358 section 10 (FO-5) diagnostic, off
                case "farobjpulseprobe": return Instantiator.kFarObjPulseProbe;  // docs/358 diagnostic, off
                case "alarmquitremove": return Instantiator.kAlarmQuitRemove;  // ON in the v0.3.4 RC AlarmQuit.cs (docs/909 section 7): our global alarms removed and their handles forgotten at world quit
                case "outfitwaitsavedcache": return Instantiator.kOutfitWaitSavedCache;  // OutfitWaitSaved.cs (docs/909): the hourly pass walks the script-object table once per load, then reads the alarm managers' one-shot lists, off
                case "outfitwaitsavedcacheverify": return Instantiator.kOutfitWaitSavedCacheVerify;  // the cached pass also walks and judges the tasks outside its set (5500, 5501 must stay 0; 5493 is information), off
                case "hourlyspread": return Instantiator.kHourlySpread;  // ErrorTrapSims.cs (docs/909): the hourly passes one a tick in a task, off
                case "partnerpullidle": return Instantiator.kPartnerPullIdle;  // PartnerPull.cs (docs/909): with no wait open only every second fire looks, off
                case "savecleanupaggressive": return Instantiator.kSaveCleanupAggressive;
                case "vacexport": return Instantiator.kVacExport;
                case "vacstoreguard": return Instantiator.kVacStoreGuard;
                case "vacreturnskip": return Instantiator.kVacReturnSkip;
                case "vacteendelete": return Instantiator.kVacTeenDelete;
                case "vacexitreturn": return Instantiator.kVacExitReturn;
                case "vaclistenernull": return Instantiator.kVacListenerNull;
                case "vacimportfix": return Instantiator.kVacImportFix;
                case "vaclistenerpad": return Instantiator.kVacListenerPad;  // EA bug fix, off (EaVacation.cs, docs/210 §6)
                case "spawncapcount": return Instantiator.kSpawnCapCount;  // exact, off until its probe run (SpawnCap.cs, docs/147 §5 D1)
                case "spawncapprobe": case "routelen": return false;  // diagnostics only (SpawnCap.cs, RouteLen.cs)
                case "menumaven": return Instantiator.kMenuMaven;
                case "dancefloorlistdiag": return false;  // diagnostics only (DanceFloorDiag.cs, docs/253 §7)
                case "swapinvokediag": return Instantiator.kSwapInvokeDiag;  // diagnostics only, off (SwapInvokeDiag.cs, docs/312)
                case "blanktns": return Instantiator.kBlankTns;  // diagnostics only, off (on in betas): a blank notice names its sender (BlankTns.cs, docs/869)
                case "playwaitguard": return Instantiator.kPlayWaitGuard;  // off until its forced repro passed (PlayWait.cs, docs/1016)
                case "notraittips": return Instantiator.kNoTraitTips;  // NoTraitTips.cs (docs/2013): EA trait tips not shown, ON proposed
                case "boatgetoutdiag": return Instantiator.kBoatGetOutDiag;  // diagnostics only, off (BoatGetOutDiag.cs, docs/257 §7)
                case "boatgetoutguard": return Instantiator.kBoatGetOutGuard;  // EA bug fix, off until the boat-getout-stress queue (BoatGetOutDiag.cs, docs/257 §9)
                case "unseenoutfitnospin": return Instantiator.kUnseenOutfitNoSpin;
                case "unseenoutfitdefer": return Instantiator.kUnseenOutfitDefer;  // issue #451, off (UnseenOutfitDefer.cs, docs/586)
                case "boatparkgone": return Instantiator.kBoatParkGone;  // EA bug fix, on by default (BoatParkGone.cs, docs/257)
                case "deadrefcooking": return Instantiator.kDeadRefCooking;  // EA bug fix, off (DeadRefs.cs phase 14, docs/205 §4)
                case "deadrefconvo": return Instantiator.kDeadRefConvo;  // EA bug fix, off (DeadRefs.cs phase 15, docs/517 §4)
                case "spellchance": return Instantiator.kSpellChance;  // off (SpellChance.cs, docs/2229): wand success chance takes the moon row in percent and Upgrade's own spell level, non-household casters
                case "spellchancehh": return Instantiator.kSpellChanceHh;  // off (SpellChance.cs, docs/2229): the same for a caster of the active household
                case "weddingstatecleanup": return Instantiator.kWeddingStateCleanup;  // WeddingStateCleanup.cs (docs/2544): EA bug fix, ON (restores EA intent)
                case "takeariskguard": return Instantiator.kTakeARiskGuard;  // EA bug fix, off (TakeARiskGuard.cs, docs/529 §4)
                case "playpenflags": return Instantiator.kPlaypenFlags;  // EA bug fix, ON (EaBugs500.cs, docs/500)
                case "cuddledollload": return Instantiator.kCuddleDollLoad;  // EA bug fix, ON (ImaginaryFriendFix1215.cs, docs/2057): the Cuddle Time with imaginary doll moodlet tooltip no longer throws after a load (doll name found again)
                case "cuddledollloadhh": return Instantiator.kCuddleDollLoadHh;  // household Sims too, ON (ImaginaryFriendFix1215.cs, docs/2057)
                case "fulfilledaxis": return Instantiator.kFulfilledAxis;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (BuffFix.cs, docs/2041)
                case "fulfilledaxishh": return Instantiator.kFulfilledAxisHh;  // the same for household and selected Sims, ON
                case "oppshareditems": return Instantiator.kOppSharedItems;  // EA bug fix, ON (OppFix1215.cs, docs/2060): two Sims with the same item-collecting opportunity no longer share the required count and progress
                case "oppshareditemshh": return Instantiator.kOppSharedItemsHh;  // household Sims too, ON (OppFix1215.cs, docs/2060)
                case "zeromoodbuffs": return Instantiator.kZeroMoodBuffs;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (BuffFix.cs, docs/2041)
                case "zeromoodbuffshh": return Instantiator.kZeroMoodBuffsHh;  // the same for household and selected Sims, ON
                case "meditatementalcat": return Instantiator.kMeditateMentalCat;  // EA bug fix, ON (the Mental list is our choice), never household Sims (BuffFix.cs, docs/2041)
                case "meditatementalcathh": return Instantiator.kMeditateMentalCatHh;  // the same for household and selected Sims, ON
                case "singedreact": return Instantiator.kSingedReact;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (BuffFix.cs, docs/2041)
                case "singedreacthh": return Instantiator.kSingedReactHh;  // the same for household and selected Sims, OFF (routed reactions, A/B first)
                case "travelbuffsideeffects": return Instantiator.kTravelBuffSideEffects;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (BuffFix.cs, docs/2041)
                case "travelbuffsideeffectshh": return Instantiator.kTravelBuffSideEffectsHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "ltrgainloss": return Instantiator.kLtrGainLoss;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRel.cs, docs/2026)
                case "ltrgainlosshh": return Instantiator.kLtrGainLossHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "kissmakeupliking": return Instantiator.kKissMakeupLiking;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRel.cs, docs/2026)
                case "kissmakeuplikinghh": return Instantiator.kKissMakeupLikingHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "petbffactor": return Instantiator.kPetBffActor;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRel.cs, docs/2026)
                case "petbffactorhh": return Instantiator.kPetBffActorHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "stcdecayoffender": return Instantiator.kStcDecayOffender;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRel.cs, docs/2026)
                case "stcdecayoffenderhh": return Instantiator.kStcDecayOffenderHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "contextswitchfun": return Instantiator.kContextSwitchFun;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRel.cs, docs/2026)
                case "contextswitchfunhh": return Instantiator.kContextSwitchFunHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "petbonushuman": return Instantiator.kPetBonusHuman;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRel.cs, docs/2026)
                case "petbonushumanhh": return Instantiator.kPetBonusHumanHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "dislikeschildrenvisit": return Instantiator.kDislikesChildrenVisit;  // EA bug fix, OFF (intent unclear), never household Sims (SocialRel.cs, docs/2026)
                case "dislikeschildrenvisithh": return Instantiator.kDislikesChildrenVisitHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "consignfeedbackscale": return Instantiator.kConsignFeedbackScale;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (MathScan.cs, docs/2028)
                case "consignfeedbackscalehh": return Instantiator.kConsignFeedbackScaleHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "hecklefailscale": return Instantiator.kHeckleFailScale;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (MathScan.cs, docs/2028)
                case "hecklefailscalehh": return Instantiator.kHeckleFailScaleHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "ufogemweights": return Instantiator.kUfoGemWeights;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (MathScan.cs, docs/2028)
                case "ufogemweightshh": return Instantiator.kUfoGemWeightsHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "horsethoughtballoon": return Instantiator.kHorseThoughtBalloon;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (MathScan.cs, docs/2028)
                case "horsethoughtballoonhh": return Instantiator.kHorseThoughtBalloonHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "vampiredangeronenter": return Instantiator.kVampireDangerOnEnter;  // EA bug fix, OFF (intent unclear), never household Sims (Reactions.cs, docs/2029)
                case "vampiredangeronenterhh": return Instantiator.kVampireDangerOnEnterHh;  // the same for household and selected Sims, off (with vampiredangeronenter)
                case "shycountfilter": return Instantiator.kShyCountFilter;  // EA bug fix, OFF (intent unclear), never household Sims (Reactions.cs, docs/2029)
                case "shycountfilterhh": return Instantiator.kShyCountFilterHh;  // the same for household and selected Sims, off (intent unclear)
                case "evilfirelaugh": return Instantiator.kEvilFireLaugh;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (Reactions.cs, docs/2029)
                case "evilfirelaughhh": return Instantiator.kEvilFireLaughHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "dancetargetexit": return Instantiator.kDanceTargetExit;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (Reactions.cs, docs/2029)
                case "dancetargetexithh": return Instantiator.kDanceTargetExitHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "interviewanims": return Instantiator.kInterviewAnims;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (Reactions.cs, docs/2029)
                case "interviewanimshh": return Instantiator.kInterviewAnimsHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "mournguard": return Instantiator.kMournGuard;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (Reactions.cs, docs/2029)
                case "mournguardhh": return Instantiator.kMournGuardHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "heartbrokentravel": return Instantiator.kHeartBrokenTravel;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (Reactions.cs, docs/2029)
                case "heartbrokentravelhh": return Instantiator.kHeartBrokenTravelHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "saaallgroups": return Instantiator.kSaaAllGroups;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialAvail.cs, docs/2032)
                case "saaallgroupshh": return Instantiator.kSaaAllGroupsHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "akttfix": return Instantiator.kAkttFix;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialAvail.cs, docs/2032)
                case "akttfixhh": return Instantiator.kAkttFixHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "juicedromance": return Instantiator.kJuicedRomance;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialAvail.cs, docs/2032)
                case "juicedromancehh": return Instantiator.kJuicedRomanceHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "frankentopicbot": return Instantiator.kFrankenTopicBot;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialAvail.cs, docs/2032)
                case "frankentopicbothh": return Instantiator.kFrankenTopicBotHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "ltwcashcount": return Instantiator.kLtwCashCount;  // EA bug fix, ON, display only (LtwFix.cs, docs/2031)
                case "bsltwguard": return Instantiator.kBsLtwGuard;  // EA bug fix, ON: the no-manager guard for any Sim, the LTW part never household Sims (LtwFix.cs, docs/2031)
                case "bsltwguardhh": return Instantiator.kBsLtwGuardHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "ltwretest": return Instantiator.kLtwRetest;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LtwFix.cs, docs/2031)
                case "ltwretesthh": return Instantiator.kLtwRetestHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "ltwrecurse": return Instantiator.kLtwRecurse;  // EA bug fix, ON, crash guard (LtwFix.cs, docs/2031)
                case "ltwcountnull": return Instantiator.kLtwCountNull;  // EA bug fix, ON, display only (LtwFix.cs, docs/2031)
                case "ltwcareerhighest": return Instantiator.kLtwCareerHighest;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LtwFix.cs, docs/2031)
                case "ltwcareerhighesthh": return Instantiator.kLtwCareerHighestHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "resurrectmarryable": return Instantiator.kResurrectMarryable;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LifeStageFix.cs, docs/2037)
                case "resurrectmarryablehh": return Instantiator.kResurrectMarryableHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "npcageoccult": return Instantiator.kNpcAgeOccult;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LifeStageFix.cs, docs/2037)
                case "npcageocculthh": return Instantiator.kNpcAgeOccultHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "twingenderdraw": return Instantiator.kTwinGenderDraw;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LifeStageFix.cs, docs/2037)
                case "twingenderdrawhh": return Instantiator.kTwinGenderDrawHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "lifefruitextend": return Instantiator.kLifeFruitExtend;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LifeStageFix.cs, docs/2037)
                case "lifefruitextendhh": return Instantiator.kLifeFruitExtendHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "tripregnancymerge": return Instantiator.kTripPregnancyMerge;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LifeStageFix.cs, docs/2037)
                case "tripregnancymergehh": return Instantiator.kTripPregnancyMergeHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "supervampelder": return Instantiator.kSuperVampElder;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (LifeStageFix.cs, docs/2037)
                case "supervampelderhh": return Instantiator.kSuperVampElderHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "petaginground": return Instantiator.kPetAgingRound;  // EA bug fix, ON, acts only with petagingroundhh (one setting for every pet) (LifeStageFix.cs, docs/2037)
                case "petagingroundhh": return Instantiator.kPetAgingRoundHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "lifespantext": return Instantiator.kLifeSpanText;  // EA bug fix, ON, options panel text only (LifeStageFix.cs, docs/2037)
                case "careerclonefresh": return Instantiator.kCareerCloneFresh;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (CareerFix.cs, docs/2035)
                case "careerclonefreshhh": return Instantiator.kCareerCloneFreshHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "reportsalarmkeep": return Instantiator.kReportsAlarmKeep;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (CareerFix.cs, docs/2035)
                case "reportsalarmkeephh": return Instantiator.kReportsAlarmKeepHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "skillstipendload": return Instantiator.kSkillStipendLoad;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (CareerFix.cs, docs/2035)
                case "skillstipendloadhh": return Instantiator.kSkillStipendLoadHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "xplossbuffs": return Instantiator.kXpLossBuffs;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (CareerFix.cs, docs/2035)
                case "xplossbuffshh": return Instantiator.kXpLossBuffsHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "overmaxgoal": return Instantiator.kOvermaxGoal;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (CareerFix.cs, docs/2035)
                case "overmaxgoalhh": return Instantiator.kOvermaxGoalHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "embezzleclamp": return Instantiator.kEmbezzleClamp;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (CareerFix.cs, docs/2035)
                case "embezzleclamphh": return Instantiator.kEmbezzleClampHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "horsethrowrider": return Instantiator.kHorseThrowRider;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "horsethrowriderhh": return Instantiator.kHorseThrowRiderHh;  // the same for household and selected Sims and pets, OFF (balance change for the player's horses: the user decides)
                case "horsemountltr": return Instantiator.kHorseMountLtr;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "horsemountltrhh": return Instantiator.kHorseMountLtrHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "horsesleepspot": return Instantiator.kHorseSleepSpot;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "horsesleepspothh": return Instantiator.kHorseSleepSpotHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "shoostrayroute": return Instantiator.kShooStrayRoute;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "shoostrayroutehh": return Instantiator.kShooStrayRouteHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "littledoggreet": return Instantiator.kLittleDogGreet;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "littledoggreethh": return Instantiator.kLittleDogGreetHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "littledoggrowl": return Instantiator.kLittleDogGrowl;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "littledoggrowlhh": return Instantiator.kLittleDogGrowlHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "litterboxnausea": return Instantiator.kLitterBoxNausea;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "litterboxnauseahh": return Instantiator.kLitterBoxNauseaHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "feedtreatskittish": return Instantiator.kFeedTreatSkittish;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "feedtreatskittishhh": return Instantiator.kFeedTreatSkittishHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "lazyracing": return Instantiator.kLazyRacing;  // EA bug fix, ON, never household Sims or pets (PetFix.cs, docs/2038)
                case "lazyracinghh": return Instantiator.kLazyRacingHh;  // the same for household and selected Sims and pets, on (EA bug, EA's own path)
                case "kissboothpay": return Instantiator.kKissBoothPay;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SeasonFix1214.cs, docs/2045)
                case "kissboothpayhh": return Instantiator.kKissBoothPayHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "lovetesteroccult": return Instantiator.kLoveTesterOccult;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SeasonFix1214.cs, docs/2045)
                case "lovetesterocculthh": return Instantiator.kLoveTesterOccultHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "giftodds": return Instantiator.kGiftOdds;  // EA tuning fix, OFF (design call), never household Sims (SeasonFix1214.cs, docs/2045)
                case "giftoddshh": return Instantiator.kGiftOddsHh;  // the same for household and selected Sims, off
                case "giftpileempty": return Instantiator.kGiftPileEmpty;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SeasonFix1214.cs, docs/2045)
                case "giftpileemptyhh": return Instantiator.kGiftPileEmptyHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "snowdayoff": return Instantiator.kSnowDayOff;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SeasonFix1214.cs, docs/2045)
                case "snowdayoffhh": return Instantiator.kSnowDayOffHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "snowballhitchance": return Instantiator.kSnowballHitChance;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SeasonFix1214.cs, docs/2045)
                case "snowballhitchancehh": return Instantiator.kSnowballHitChanceHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "insideoutsidespam": return Instantiator.kInsideOutsideSpam;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SeasonFix1214.cs, docs/2045)
                case "insideoutsidespamhh": return Instantiator.kInsideOutsideSpamHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "vaccinationfill": return Instantiator.kVaccinationFill;  // EA bug fix, ON, moves NPCs only (SeasonFix1214.cs, docs/2045)
                case "traitinheritweight": return Instantiator.kTraitInheritWeight;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (TraitScan.cs, docs/2027)
                case "traitinheritweighthh": return Instantiator.kTraitInheritWeightHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "traitrandomweight": return Instantiator.kTraitRandomWeight;  // EA data bug fix, ON, the game's own trait rolls only (TraitScan.cs, docs/2027)
                case "lovestoswimscuba": return Instantiator.kLovesToSwimScuba;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (TraitScan.cs, docs/2027)
                case "lovestoswimscubahh": return Instantiator.kLovesToSwimScubaHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "traitrollconflicts": return Instantiator.kTraitRollConflicts;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (TraitScan.cs, docs/2027)
                case "traitrollconflictshh": return Instantiator.kTraitRollConflictsHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "couchpotatojog": return Instantiator.kCouchPotatoJog;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (TraitScan.cs, docs/2027)
                case "couchpotatojoghh": return Instantiator.kCouchPotatoJogHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "hydrophobicpetpuddle": return Instantiator.kHydrophobicPetPuddle;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (TraitScan.cs, docs/2027)
                case "hydrophobicpetpuddlehh": return Instantiator.kHydrophobicPetPuddleHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "foodenhancekeep": return Instantiator.kFoodEnhanceKeep;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "foodenhancekeephh": return Instantiator.kFoodEnhanceKeepHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "menumavenbuff": return Instantiator.kMenuMavenBuff;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "menumavenbuffhh": return Instantiator.kMenuMavenBuffHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "naturalcooklearn": return Instantiator.kNaturalCookLearn;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "naturalcooklearnhh": return Instantiator.kNaturalCookLearnHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "vegretchtest": return Instantiator.kVegRetchTest;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "vegretchtesthh": return Instantiator.kVegRetchTestHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "foodstandveg": return Instantiator.kFoodStandVeg;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "foodstandveghh": return Instantiator.kFoodStandVegHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "culinarydiscount": return Instantiator.kCulinaryDiscount;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "culinarydiscounthh": return Instantiator.kCulinaryDiscountHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "nectarmealstack": return Instantiator.kNectarMealStack;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "nectarmealstackhh": return Instantiator.kNectarMealStackHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "restaurantcompanionmeal": return Instantiator.kRestaurantCompanionMeal;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "restaurantcompanionmealhh": return Instantiator.kRestaurantCompanionMealHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "butlerfridge": return Instantiator.kButlerFridge;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodFix.cs, docs/2044)
                case "butlerfridgehh": return Instantiator.kButlerFridgeHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "icecreamveg": return Instantiator.kIceCreamVeg;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "barcrepes": return Instantiator.kBarCrepes;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "tofuprep": return Instantiator.kTofuPrep;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "venuecostfix": return Instantiator.kVenueCostFix;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "banananectar": return Instantiator.kBananaNectar;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "neverspoil": return Instantiator.kNeverSpoil;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "barfoodflags": return Instantiator.kBarFoodFlags;  // EA data fix, OFF (EA put these foods on the menus on purpose), world load (FoodData.cs, docs/2049)
                case "adultonlytypo": return Instantiator.kAdultOnlyTypo;  // EA data fix, ON, world load (FoodData.cs, docs/2049)
                case "ingrpickfirst": return Instantiator.kIngrPickFirst;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodData.cs, docs/2049)
                case "ingrpickfirsthh": return Instantiator.kIngrPickFirstHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "registeradultonly": return Instantiator.kRegisterAdultOnly;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodData.cs, docs/2049)
                case "registeradultonlyhh": return Instantiator.kRegisterAdultOnlyHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "putawaydestroy": return Instantiator.kPutAwayDestroy;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FoodData.cs, docs/2049)
                case "putawaydestroyhh": return Instantiator.kPutAwayDestroyHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "favfoodrange": return Instantiator.kFavFoodRange;  // EA bug fix, ON, Sims generated outside a player household (FoodFix.cs, docs/2044)
                case "voodoobindwait": return Instantiator.kVoodooBindWait;  // EA bug fix, ON (EaBugs500.cs, docs/500)
                case "fairygiftweights": return Instantiator.kFairyGiftWeights;  // EA bug fix, ON (FairyFix1215.cs, docs/2059): asking a low-level fairy for a gift no longer zeroes the gift weights for the whole session
                case "fairygiftweightshh": return Instantiator.kFairyGiftWeightsHh;  // household Sims too, ON (FairyFix1215.cs, docs/2059)
                case "fairypartymood": return Instantiator.kFairyPartyMood;  // EA bug fix, ON (FairyFix1215.cs, docs/2059): the fairy house party mood average counts guests only, and the last guest too
                case "fairypartymoodhh": return Instantiator.kFairyPartyMoodHh;  // household Sims too, ON (FairyFix1215.cs, docs/2059)
                case "saunawoohoopreg": return Instantiator.kSaunaWooHooPreg;  // EA bug fix, ON (EaBugs500.cs, docs/500)
                case "tubboombox": return Instantiator.kTubBoomBox;  // TubWooHoo.cs (docs/12306): the last Sim out of a hot tub only takes a boom box of his own household, ON
                case "woohoopartnernext": return Instantiator.kWoohooPartnerNext;  // TubWooHoo.cs (docs/12306): the partner's half of a WooHoo in the all-in-one bathroom, leaf pile, hay stack and pet house comes next in the queue, ON
                case "vampcuretrait": return Instantiator.kVampCureTrait;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (OccultFix.cs, docs/2036)
                case "vampcuretraithh": return Instantiator.kVampCureTraitHh;  // the same for household and selected Sims, on (EA bug, EA's own call)
                case "curebite": return Instantiator.kCureBite;  // EA bug fix, OFF (design call), never household Sims (OccultFix.cs, docs/2036)
                case "curebitehh": return Instantiator.kCureBiteHh;  // the same for household and selected Sims, OFF
                case "zombieflagswap": return Instantiator.kZombieFlagSwap;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (OccultFix.cs, docs/2036)
                case "zombieflagswaphh": return Instantiator.kZombieFlagSwapHh;  // the same for household and selected Sims, on (EA bug, EA's own flag)
                case "werewolfvoice": return Instantiator.kWerewolfVoice;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (OccultFix.cs, docs/2036)
                case "werewolfvoicehh": return Instantiator.kWerewolfVoiceHh;  // the same for household and selected Sims, on (EA bug, EA's saved pitch only)
                case "mermaidtimer": return Instantiator.kMermaidTimer;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (OccultFix.cs, docs/2036)
                case "mermaidtimerhh": return Instantiator.kMermaidTimerHh;  // the same for household and selected Sims, on (EA bug, EA's own alarm)
                case "zombiegohomehh": return Instantiator.kZombieGoHomeHh;  // EA bug fix, ON, household and selected Sims only: NPCs keep EA's go-home (OccultFix.cs, docs/2036)
                case "brainfreezechance": return Instantiator.kBrainFreezeChance;  // EA tuning reading, OFF, every Sim (OccultFix.cs, docs/2036)
                case "marrymovefunds": return Instantiator.kMarryMoveFunds;  // EA bug fix, ON, never the player's household money (FamilyFix.cs, docs/2030)
                case "marrymovefundshh": return Instantiator.kMarryMoveFundsHh;  // EA bug fix, ON: the player's household gains what the family loses, and the source side when the family is or becomes the player's household
                case "movesharegiver": return Instantiator.kMoveShareGiver;  // EA bug fix, ON, never the player's household money (FamilyFix.cs, docs/2030)
                case "movesharegiverhh": return Instantiator.kMoveShareGiverHh;  // the same with the player's household in the move, on (EA bug, EA's own path)
                case "inlawmarriedonly": return Instantiator.kInLawMarriedOnly;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FamilyFix.cs, docs/2030)
                case "inlawmarriedonlyhh": return Instantiator.kInLawMarriedOnlyHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "newbornparentltr": return Instantiator.kNewbornParentLtr;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FamilyFix.cs, docs/2030)
                case "newbornparentltrhh": return Instantiator.kNewbornParentLtrHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "paparazzizeroweight": return Instantiator.kPaparazziZeroWeight;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (FamilyFix.cs, docs/2030)
                case "paparazzizeroweighthh": return Instantiator.kPaparazziZeroWeightHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "marrymovehomevalue": return Instantiator.kMarryMoveHomeValue;  // EA bug fix, ON, never household Sims or the active household's move (MoveFix.cs, docs/2042)
                case "marrymovehomevaluehh": return Instantiator.kMarryMoveHomeValueHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "marrymoveinventory": return Instantiator.kMarryMoveInventory;  // EA bug fix, ON, never household Sims or the active household's move (MoveFix.cs, docs/2042)
                case "marrymoveinventoryhh": return Instantiator.kMarryMoveInventoryHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "boardingmovein": return Instantiator.kBoardingMoveIn;  // EA bug fix, ON, never household Sims or the active household's move (MoveFix.cs, docs/2042)
                case "boardingmoveinhh": return Instantiator.kBoardingMoveInHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "automovelotpick": return Instantiator.kAutoMoveLotPick;  // EA bug fix, ON, never household, selected or unknown-scope Sims (MoveFix.cs, docs/2042)
                case "automovelotpickhh": return Instantiator.kAutoMoveLotPickHh;  // the same for household and selected Sims, on (EA's own exclusions; docs/2048)
                case "privatelotcarpool": return Instantiator.kPrivateLotCarpool;  // EA bug fix, ON, never household Sims or the active household's move (MoveFix.cs, docs/2042)
                case "privatelotcarpoolhh": return Instantiator.kPrivateLotCarpoolHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "automoveinventory": return Instantiator.kAutoMoveInventory;  // EA bug fix, ON, never household Sims or the active household's move (MoveFix.cs, docs/2042)
                case "automoveinventoryhh": return Instantiator.kAutoMoveInventoryHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "kickoutofflot": return Instantiator.kKickOutOffLot;  // EA bug fix, OFF (hang risk unproven), never household Sims (MoveFix.cs, docs/2042)
                case "kickoutofflothh": return Instantiator.kKickOutOffLotHh;  // the same for the active household's move, off
                case "movebiokeep": return Instantiator.kMoveBioKeep;  // EA bug fix, ON, never household Sims or the active household's move (MoveFix.cs, docs/2042)
                case "movebiokeephh": return Instantiator.kMoveBioKeepHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "movefinish": return Instantiator.kMoveFinish;  // EA bug fix, ON, never household, selected or unknown-scope Sims (MoveHang.cs, docs/2048)
                case "movefinishhh": return Instantiator.kMoveFinishHh;  // the same for household and selected Sims, OFF in v0.3.6 (teleports household movers; EA's own teleport and Exit)
                case "movereachguard": return Instantiator.kMoveReachGuard;  // EA bug fix, ON, never household, selected or unknown-scope Sims (MoveHang.cs, docs/2048)
                case "movereachguardhh": return Instantiator.kMoveReachGuardHh;  // the same for household and selected Sims, on (EA's own Exit)
                case "moveflagkeep": return Instantiator.kMoveFlagKeep;  // EA bug fix, OFF in v0.3.6 (undecided), no hh switch: the global moving flag (MoveHang.cs, docs/2048)
                case "funexittest": return Instantiator.kFunExitTest;  // EA bug fix, OFF (A/B: symptom never seen), never household Sims (AutonomyFix.cs, docs/2034)
                case "funexittesthh": return Instantiator.kFunExitTestHh;  // the same for household and selected Sims, off (with funexittest)
                case "bedtimeenergydesire": return Instantiator.kBedtimeEnergyDesire;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (AutonomyFix.cs, docs/2034)
                case "bedtimeenergydesirehh": return Instantiator.kBedtimeEnergyDesireHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "resortpoolhygiene": return Instantiator.kResortPoolHygiene;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (AutonomyFix.cs, docs/2034)
                case "resortpoolhygienehh": return Instantiator.kResortPoolHygieneHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "decayfreezerestore": return Instantiator.kDecayFreezeRestore;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (AutonomyFix.cs, docs/2034)
                case "decayfreezerestorehh": return Instantiator.kDecayFreezeRestoreHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "designerfunds": return Instantiator.kDesignerFunds;  // EA bug fix, ON, the player's renovating Sim only, no hh pair (MoneyFix1214.cs, docs/2047)
                case "impressdecayonce": return Instantiator.kImpressDecayOnce;  // EA bug fix, ON (CelFix1214.cs, docs/2054): Impress Celebrity points decay once per elapsed hour, not on every meter re-show
                case "impressdecayoncehh": return Instantiator.kImpressDecayOnceHh;  // household Sims too, ON (CelFix1214.cs, docs/2054)
                case "springdancemail": return Instantiator.kSpringDanceMail;  // EA bug fix, ON (SeasonsFix1215.cs, docs/2064): a failed ticket grant no longer destroys the mailed dance sculpture or drops the win event
                case "springdancemailhh": return Instantiator.kSpringDanceMailHh;  // household Sims too, ON (SeasonsFix1215.cs, docs/2064)
                case "problemchildclear": return Instantiator.kProblemChildClear;  // EA bug fix, ON (DaycareFix1215.cs, docs/2065): removing a daycare child no longer clears another child's problem-child id
                case "problemchildclearhh": return Instantiator.kProblemChildClearHh;  // household daycare too, ON (DaycareFix1215.cs, docs/2065)
                case "ghosthunterscan": return Instantiator.kGhostHunterScan;  // EA bug fix, ON (GhostHunterFix1215.cs, docs/2069): a failed Ghostly Presence setup lowers the Scan for Ghosts count again and removes the terrain interaction
                case "ghosthunterscanhh": return Instantiator.kGhostHunterScanHh;  // EA bug fix, ON (GhostHunterFix1215.cs, docs/2069): household's career too, ON
                case "performernoshow": return Instantiator.kPerformerNoShow;  // EA bug fix, ON (PerformerFix1216.cs, docs/2073): a performer whose StartShow failed neither bills nor says "all done"
                case "performernoshowhh": return Instantiator.kPerformerNoShowHh;  // EA bug fix, ON (PerformerFix1216.cs, docs/2073): active household's bill too, ON
                case "savestaleflag": return Instantiator.kSaveStaleFlag;  // session UI state, ON (SaveStaleFlag1216.cs, docs/2074): a save cut off by travel leaves OptionsModel.mSaveInProgress true; cleared once at world start
                case "lotentrypet": return Instantiator.kLotEntryPet;  // EA bug fix, off in the v0.3.4 RC (EaBugs500.cs, docs/500)
                case "horselotentry": return Instantiator.kHorseLotEntry;  // EA bug fix, off in the v0.3.4 RC (EaBugs500b.cs, docs/500)
                case "socialruleties": return Instantiator.kSocialRuleTies;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRules.cs, docs/2023)
                case "socialruletieshh": return Instantiator.kSocialRuleTiesHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "socialdesiretarget": return Instantiator.kSocialDesireTarget;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (SocialRules.cs, docs/2023)
                case "socialdesiretargethh": return Instantiator.kSocialDesireTargetHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "traitlearnempty": return Instantiator.kTraitLearnEmpty;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (Leftovers.cs, docs/2033)
                case "traitlearnemptyhh": return Instantiator.kTraitLearnEmptyHh;  // the same for household and selected Sims, on (EA bug, EA's own path)
                case "npcanimalbigpark": return Instantiator.kNpcAnimalBigPark;  // EA bug fix, ON, NPC only (SpawnPop.cs, docs/2043)
                case "occultpopdenom": return Instantiator.kOccultPopDenom;  // EA bug fix, ON, NPC only (SpawnPop.cs, docs/2043)
                case "oppphotocount": return Instantiator.kOppphotocount;  // OppItems.cs (docs/12297): photos in a camera or phone count at every check, ON (EA bug fix)
                case "oppstaylateagain": return Instantiator.kOppstaylateagain;  // OppItems.cs (docs/12297): a stay-late opportunity left open can be finished at a later shift, ON (EA bug fix)
                case "oppdoubleall": return Instantiator.kOppdoubleall;  // OppItems.cs (docs/12297): the Opportunistic reward doubles campus performance and gig pay too, ON (EA bug fix)
                case "oppcheapest": return Instantiator.kOppcheapest;  // OppItems.cs (docs/12297): a hand-in without a sort order takes the item of the lowest value, ON (EA bug fix)
                case "mausoleumghostguard": return Instantiator.kMausoleumGhostGuard;  // EA bug fix, ON, no household gate: also keeps a playable ghost out of the NPC household (SpawnPop.cs, docs/2043 §3)
                case "straycap": return Instantiator.kStrayCap;  // EA cap fix, ON; household and selected pets are never sent home (StrayCap.cs, docs/2051)
                case "strayemptypick": return Instantiator.kStrayEmptyPick;  // StrayEmptyPick.cs (docs/5600): StrayPets.GetStrayForLot's last random pick throws on an empty list when every free stray dislikes the household, which kills the repeating Stray Pet Alarm for the session; the empty pick is no visit this hour (rides straycap's swap), ON
                case "chasevoxname": return Instantiator.kChaseVoxName;  // ChaseVoxName.cs (docs/5603): the chase route callbacks (Sim.ChaseBaseClass and ChaseSocialInteractionB PlayVoxCallback) name the adult mean-chase voice line with a leading TAB, so half of the adult mean-chase voice rolls play nothing; the line plays under its real name; hooks only when on at load, ON
                case "giganorphan": return Instantiator.kGigOrphan;  // EA bug fix, ON (ShowFix1215.cs, docs/2063): a gig dropped when its booking failed no longer sends a missed-job event at its end
                case "giganorphanhh": return Instantiator.kGigOrphanHh;  // household performers too, ON (ShowFix1215.cs, docs/2063)
                case "fakemetaseen": return Instantiator.kFakeMetaSeen;
                case "fakemetabackoff": return Instantiator.kFakeMetaBackoff;
                case "placeholderunseen": return Instantiator.kPlaceholderUnseen;
                case "pregmoodunsub": return Instantiator.kPregMoodUnsub;  // PregMoodUnsub.cs (docs/5007): a pregnancy cleared without a birth removes its MoodManager_MoodChanged handler from the mom (EA removes it only at the birth), ON (leak cleanup, no gameplay change)
                case "rhtrybaby": return Instantiator.kRhTryBaby;  // RhTryBaby.cs (docs/5001): rabbit-hole Try for Baby rolls once, on the WooHooer, through EA's ShouldImpregnate (ResortTower pattern), ON (restores EA intent)
                case "pregreveal": return Instantiator.kPregReveal;  // PregReveal.cs (docs/5003): a pregnancy whose hour-24 ShowPregnancy was lost gets EA's reveal pushed again on a later hour, ON (restores EA intent)
                case "treehousetrait": return Instantiator.kTreehouseTrait;  // TreehouseTrait.cs (docs/5004): a treehouse conception sets the treehouse's baby trait whoever is selected (EA's selected-Sim test is for the sting sound), ON (restores EA intent)
                case "groupieclear": return Instantiator.kGroupieClear;  // GroupieClear.cs (docs/5006): GroupingSituation.mExcellentGroupieId is cleared when that Sim leaves the group (the group check then picks another groupie), ON (restores EA intent)
                case "minihomelot": return Instantiator.kMiniHomeLot;  // EA bug fix, on (MiniHomeLot.cs, docs/266)
                case "consignskillcurve": return Instantiator.kConsignSkillCurve;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DeadTuning.cs, docs/2024)
                case "consignskillcurvehh": return Instantiator.kConsignSkillCurveHh;  // the same for household and selected Sims, on (EA bug, EA's own tunables)
                case "studybuffbonus": return Instantiator.kStudyBuffBonus;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DeadTuning.cs, docs/2024)
                case "studybuffbonushh": return Instantiator.kStudyBuffBonusHh;  // the same for household and selected Sims, on (EA bug, EA's own tunables)
                case "geniusiqboost": return Instantiator.kGeniusIqBoost;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DeadTuning.cs, docs/2024)
                case "geniusiqboosthh": return Instantiator.kGeniusIqBoostHh;  // the same for household and selected Sims, on (EA bug, EA's own tunables)
                case "lunacychance": return Instantiator.kLunacyChance;  // EA bug fix, base switch: household and selected Sims are covered by the Hh twin (DeadTuning.cs, docs/2024)
                case "lunacychancehh": return Instantiator.kLunacyChanceHh;  // the same for household and selected Sims, on (EA bug, EA's own tunables)
                case "dancefloorlistguard": return Instantiator.kDanceFloorListGuard;  // EA bug fix, ON in release (Rodney 2026-11-09; DanceFloorDiag.cs, docs/253 §12)
                case "basementgreet": return Instantiator.kBasementGreet;  // BasementSweep.cs (docs/748): EA's walk-in greeting (Sim.RoomChanged) also on a basement level, NPC visitors, off
                case "basementgreethh": return Instantiator.kBasementGreetHh;  // BasementSweep.cs (docs/748): the same for household Sims, off
                case "aclothome": return Instantiator.kAcLotHome;  // AcLotHome.cs (docs/4815): an active career's work lot (ActiveCareerLotID, OfficeLocation: nearest salon, fire station) is measured from the owner's home, not the active household's home, and a missing home no longer throws; household Sims keep EA's exact answer, ON (logic improvement and crash guard)
                case "ghostjobload": return Instantiator.kGhostJobLoad;  // GhostJobLoad.cs (docs/4801): after a load, set-up Ghost Hunter jobs that are not the current job get EA's load fixup (their scan, banish, exorcise and investigate interactions); the static Scan count resets on world quit, ON (restores EA intent)
                case "renopurchaseflush": return Instantiator.kRenoPurchaseFlush;  // RenoPurchaseFlush.cs (docs/4902): a build/buy exit through EA's renovation (or Edit Town) branch no longer leaves the purchase list and funds delta for the player's next build/buy exit, ON
                case "compactionfail": return false;  // test only (Compaction.cs, docs/204 §6): the reload throws after the screen is up
                case "spotspread": return true;
                case "routefaillog": return true;  // ON in release (Rodney 2026-11-08): helps triage player reports in early releases
                case "asyncroute": case "asyncreplan": case "asyncreplanforeign": case "overwatchstuck": case "savedstacks": case "swapdelegates": case "gm6trace": case "savecleanup": return true;  // were on through the old default: true
                case "seashellfade": return Instantiator.kSeashellFade;  // ON (EA intent, water rule 2026-12-22) (SeashellFade.cs, docs/2154): a shell pick-up the inventory refuses gets its opacity back
                case "snorkelshellcount": return Instantiator.kSnorkelShellCount;  // ON (EA intent, water rule 2026-12-22) (SnorkelShellCount.cs, docs/2151): snorkel finds that are not shells no longer raise ScubaDivingSkill.ShellsCollected
                case "autoskilldesire": return Instantiator.kAutoSkillDesire;  // AutoSkillDesire.cs (docs/4503): SkillManager.AddAutomaticSkill (skill classes, Telescope, RockBand, Pianist) runs the steps EA's AddElement runs: desire motive, skills panel, preferred venues; a skill missing from the static table no longer throws, ON (restores EA intent)
                case "raidback": return Instantiator.kRaidback;  // CareerBack.cs (docs/12330): an International Super Spy who is promoted to level 10 again may raid the hideout again, ON (EA bug fix)
                case "newsstoryagent": return Instantiator.kNewsstoryagent;  // CareerBack.cs (docs/12330): the Special Agent (levels 8 to 10) gets "Tell Intriguing News Story"; the range is our choice, ON (EA bug fix)
                case "newsstorykeep": return Instantiator.kNewsstorykeep;  // CareerBack.cs (docs/12330): that social comes back when newer topics pushed it out, and after a new promotion, ON (EA bug fix)
                default: return false;  // new switches default off (AGENTS.md); a typo stays off
            }
        }

        static void Patch(Type target, string method, Type hook, string replacement, string stub)
        {
            Patch(target, method, null, hook, replacement, stub);
        }

        // args picks one overload of target.method (null when the name is unique). True when the patch went in.
        static void PatchSigCheck(MethodInfo t, MethodInfo h, string what)
        {
            if (t == null || h == null) return;
            bool tv = t.ReturnType == typeof(void), hv = h.ReturnType == typeof(void);
            if (tv != hv) throw new InvalidOperationException(what + " " + h.Name + " returns " + h.ReturnType.Name + ", original returns " + t.ReturnType.Name + ": not patched");
            int tn = t.GetParameters().Length + (t.IsStatic ? 0 : 1), hn = h.GetParameters().Length + (h.IsStatic ? 0 : 1);
            if (tn != hn) throw new InvalidOperationException(what + " " + h.Name + " takes " + hn + " stack arguments, original " + tn + ": not patched");
            if (!tv && t.ReturnType.IsValueType != h.ReturnType.IsValueType)
                throw new InvalidOperationException(what + " " + h.Name + " returns " + h.ReturnType.Name + ", original returns " + t.ReturnType.Name + ": not patched");
        }

        // docs/293: the callee bodies the game's IL transform inlines at a call site instead of emitting a call (GenerateCode
        // 0xE5DE08-0xE5E3A9 [verified, capstone]; tested on the body alone: no exception clause and no local unless it
        // starts with ret). 1 = starts with ret (the arguments are popped), 2 = ldsfld; ret, 3 = ldarg.0; ldfld; ret,
        // 4 = ldarg.0; ldarg.1; stfld; ret, 5 = volatile. ldsfld; ret, 6 = ldsfld; ldfld; ret; 0 = a call.
        internal static int InlineShape(byte[] il, bool localsOrClauses, int paramCount)
        {
            if (il == null || il.Length == 0) return 0;
            if (il[0] == 0x2A) return 1;
            if (localsOrClauses) return 0;
            int n = il.Length;
            if (n == 6 && paramCount == 0 && il[0] == 0x7E && il[5] == 0x2A) return 2;
            if (n == 7 && paramCount == 0 && il[0] == 2 && il[1] == 0x7B && il[6] == 0x2A) return 3;
            if (n == 8 && paramCount == 1 && il[0] == 2 && il[1] == 3 && il[2] == 0x7D && il[7] == 0x2A) return 4;
            if (n == 8 && paramCount == 0 && il[0] == 0xFE && il[1] == 0x13 && il[2] == 0x7E && il[7] == 0x2A) return 5;
            if (n == 11 && paramCount == 0 && il[0] == 0x7E && il[5] == 0x7B && il[10] == 0x2A) return 6;
            return 0;
        }

        // Pure: does replacing a body of this shape by one the transform calls (or the reverse) change the length of the
        // callers' code? Not for an instance field getter or setter of a non-struct type: ldfld / stfld take 2 words, as a
        // call does (struct fields take 4). Every other inlined shape differs from the 2-word call.
        internal static bool InlineShapeMovesLayout(int shape, bool structField)
        {
            return shape != 0 && ((shape != 3 && shape != 4) || structField);
        }

        static bool IsStructType(Type t) { return t != null && t.IsValueType && !t.IsPrimitive && !t.IsEnum; }

        // 0 = swapping this method's body leaves its callers' code layout alone, else its inline shape. A saved task frame
        // holds a raw word index into its method's code (ScriptCore.TaskFrame.mIPOffset, guarded only by an IL checksum), so
        // a swap that turns an inlined call site into a call, or back, makes saves resume inside an instruction: in the
        // game without this mod, in a build with another set of hooks, and a vanilla save here (the McCall+0x42 crash of
        // 2026-11-19: Lot.get_ChanceOfGoingToCommunityLotByCar, one word in MetaRabbitHoleInteraction.Run).
        static int SwapMovesLayout(MethodInfo m)
        {
            try
            {
                MethodBody b = m.GetMethodBody();
                if (b == null) return 0;
                ParameterInfo[] ps = m.GetParameters();
                int shape = InlineShape(b.GetILAsByteArray(), b.LocalVariables.Count != 0 || b.ExceptionHandlingClauses.Count != 0, ps.Length);
                bool structField = shape == 3 ? IsStructType(m.ReturnType) : shape == 4 && IsStructType(ps[0].ParameterType);
                return InlineShapeMovesLayout(shape, structField) ? shape : 0;
            }
            catch (Exception) { return 0; }  // no readable body: nothing the transform could inline
        }

        // Why m has no IL body to swap (abstract, pinvoke, icall / runtime / native implementation), null when it has one.
        internal static string NoBody(MethodInfo m)
        {
            if (m == null) return null;
            if (m.IsAbstract) return m.Name + " is abstract";
            if ((m.Attributes & MethodAttributes.PinvokeImpl) != 0) return m.Name + " is pinvoke";
            if ((m.GetMethodImplementationFlags() & (MethodImplAttributes.InternalCall | MethodImplAttributes.Runtime | MethodImplAttributes.Native)) != 0) return m.Name + " has no IL (icall/runtime)";
            return null;
        }

        // Swaps that went in, per hook class. A method swapped by two hooks (HitchCause's and a fix's on Lot.UpdateDoorPrivacy,
        // PetPoolOrphan's and petpoolghost's on PetPool.RandomRemovePet) chains: the later hook's stub receives the earlier
        // hook's body. sPatched maps the method to the later hook only, so the live-path asserts count here (s58).
        static readonly Dictionary<Type, int> sSwapsByHook = new Dictionary<Type, int>();
        static readonly Dictionary<IntPtr, List<Type>> sHooksOn = new Dictionary<IntPtr, List<Type>>();  // every hook swapped onto a method (PATCHED TWICE guard)

        static bool Patch(Type target, string method, Type[] args, Type hook, string replacement, string stub)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            try
            {
                MethodInfo t = args == null ? target.GetMethod(method, all) : target.GetMethod(method, all, null, args, null), r = hook.GetMethod(replacement, all);
                SaveNames.Target sn = null;
                if (t != null) try { sn = SaveNames.Record(t, target, hook.FullName); } catch (Exception e) { AppliedLog().Add("savenames: " + TypeName(target) + "." + method + ": " + e.Message); }
                if (Compiled(t)) throw new InvalidOperationException("already compiled");
                // the same hook on the same method twice (an Apply call listed twice, 2026-11-18): the stub would then hold the hook's
                // body and call itself (StackOverflowException on the first call; Gameflow.SetGameSpeed killed every world load)
                // also A,B,A: sPatched keeps only the last hook, so every hook ever swapped onto the method is checked
                List<Type> onIt;
                if (!sHooksOn.TryGetValue(t.MethodHandle.Value, out onIt)) sHooksOn[t.MethodHandle.Value] = onIt = new List<Type>();
                if (onIt.Contains(hook)) throw new InvalidOperationException("PATCHED TWICE by " + hook.Name + ", second swap refused");
                // a swapped body keeps the hook's signature: a void hook for a method that returns a value makes every
                // caller's pop/use of the result underflow Mono's transform (transform.c:1170 `td.sp >= td.stack`, int3 at
                // 0x58D9B6: the game dies on the first call, buycellrecycle v1/v2 2026-11-11), so refuse such pairs
                PatchSigCheck(t, r, "hook");
                // docs/293: never move the callers' saved frame offsets (counter [1263] = swaps refused for it)
                int moved = SwapMovesLayout(t);
                if (moved != 0) { PatchCounters()[1263]++; throw new InvalidOperationException("REFUSED: the game inlines this method at its call sites (shape " + moved + "), a hook would move saved task frames (docs/293)"); }
                moved = SwapMovesLayout(r);
                if (moved != 0) { PatchCounters()[1263]++; throw new InvalidOperationException("REFUSED: the hook body " + r.Name + " would be inlined at the call sites (shape " + moved + "), that would move saved task frames (docs/293)"); }
                if (stub != null) PatchSigCheck(t, hook.GetMethod(stub, all), "stub");
                // docs/04 F8: a static stub for an instance method runs the original body with a null `this` (MtHooks.AddSupOrig,
                // 0xE51F25, clouded-cost-1208 2026-12-08); refuse it, the stub must be an instance method
                MethodInfo st = stub != null ? hook.GetMethod(stub, all) : null;
                if (st != null && t != null && !t.IsStatic && st.IsStatic) throw new InvalidOperationException("REFUSED: static stub " + st.Name + " for instance method " + t.Name + " (null this, docs/04 F8): not patched");
                // a body-less method (abstract, pinvoke, icall) on either side of a swap: EA's transform reads its NULL IL header
                // and the game dies at 0x00E6463F (docs/51 I-530-3); refuse the pair
                string nb = NoBody(t) ?? NoBody(r) ?? (stub != null ? NoBody(hook.GetMethod(stub, all)) : null);
                if (nb != null) throw new InvalidOperationException(nb + ": not patched");
                Type sdOwner = sn != null ? sn.Owner : t.DeclaringType;  // docs/576 §1: the class the save must name (SwapMethod moves the class word)
                string swName = AutShadowCore.MemberName(t);  // G-M6: callers' IL hashes name t as before the swap
                if (swName != null) AutShadowCore.SwapNames[t.MethodHandle.Value] = swName;
                try { SmRecord(t, hook, stub != null ? hook.GetMethod(stub, all) : null, sn != null ? sn.Types : null); }  // savestackmap
                catch (Exception e) { AppliedLog().Add("savestackmap: " + TypeName(target) + "." + method + ": " + e.Message); }
                if (stub != null) { MethodInfo s = hook.GetMethod(stub, all); SwapMethod(s, t); StubDirect(s); }
                SwapMethod(t, r);
                sStubs.Add(t);  // docs/242: a frame in the hook's body saves as the hook's class, which often cannot find it again
                int nSw; sSwapsByHook.TryGetValue(hook, out nSw); sSwapsByHook[hook] = nSw + 1;  // per hook: sPatched keeps only the last hook of a stacked swap (s58)
                onIt.Add(hook);
                sPatched[t.MethodHandle.Value] = hook;  // docs/128 G-M4: our own swap, accepted by the closure sweep (by MonoMethod: GetMethods hands out other MethodInfo objects)
                AppliedLog().Add(target.Name + "." + method + ": ok");
                SdRecord(hook, sdOwner, t, r, stub != null ? hook.GetMethod(stub, all) : null);  // docs/576 §1 swapdelegates
                return true;
            }
            catch (Exception e) { AppliedLog().Add(TypeName(target) + "." + method + ": " + e.Message); return false; }
        }

        // Off-screen go-home (PLAN fix b): a townie whose trip home nobody can see skips the walk/drive and appears on its
        // home lot. Only the route is replaced: the game's own lead-in (carpool wait, leaving the visit and group) runs, and
        // the success bookkeeping matches a real arrival, so whatever the Sim does next is unchanged. Anything not clearly
        // safe runs the original. Counters: [0] runs, [1] shortcuts, [2] no safe spot on the lot, [3] loop guard.
        public class GoHomeHook : GoHome
        {
            static int[] sCounters;
            public bool RunHook()
            {
                PlhBefore(Actor, Target, SimFollowers, "gohome");  // docs/656 §8.2 petlonghome (PetLongHome.cs): pets only, off by default
                // docs/560 gohomewalk: EA requests WalkStyle on the Sim and never unrequests it
                int ghBefore = -1;
                if (WalkStyle != Sims3.Gameplay.Actors.Sim.WalkStyle.AutoSelect && ShortcutOn("gohomewalk")) ghBefore = GhWalkCount(Actor, WalkStyle);
                try
                {
                    if (sCounters == null) sCounters = PatchCounters();
                    sCounters[0]++;
                    sGhDestSeen = false;
                    if (!ShortcutOn("gohome") || !Unseen(Actor, Target))
                    {
                        if (sGhDestSeen) Stage();
                        return HgrRun(RunOrig());
                    }
                    // a Sim shortcut twice within 10 sim-minutes is in some loop the game drives: let it walk
                    ulong id = Actor.SimDescription.SimDescriptionId;
                    long now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
                    long last;
                    if (sLastShortcut.TryGetValue(id, out last) && now - last < kLoopTicks)
                    {
                        sCounters[3]++;
                        return HgrRun(RunOrig());
                    }
                    Sims3.SimIFace.Vector3 pos, fwd;
                    if (sGhShell) return ShellArrive(id, now);
                    if (!SafeSpot(Actor, Target, Target.GetRandomPosition(false, true), out pos, out fwd, "gohome", true)
                        && !(ShortcutOn("gohomespot2") && GhSecondSpot(Actor, Target, out pos, out fwd)))
                    {
                        sCounters[2]++;
                        return HgrRun(RunOrig());
                    }
                    // spotcheck (default ON): Unseen(Actor, Target) judged the home lot, but the spot is a random outdoor point
                    // anywhere on it (up to ~45 m from the centre on a 64 m lot): one in view = the Sim walks.
                    // (A merged copy of this check counted into 2713, which docs/registry.md never gave spotcheck; 2702 is its slot.)
                    if (ShortcutOn("spotcheck") && !UfGoalUnseen(pos)) { sCounters[2702]++; return HgrRun(RunOrig()); }
                    // docs/202 §3.6.4 unseenfbtriphold: D's walk-time hold first; given up = the game's own trip
                    if (UfPreCore.TripMode(false, false, ShortcutOn("unseenfbtriphold")) == 2 && !UfTripHold(Actor, Target, pos)) return HgrRun(RunOrig());
                    if (TgRefuse(Actor, pos, "home", Target.Name)) return HgrRun(RunOrig());   // docs/370 136 clouded teleport gate
                    sLastShortcut[id] = now;
                    ShortcutLog(Actor.FullName + " -> " + Target.Name + " from " + (Actor.LotCurrent != null ? Actor.LotCurrent.Name : "street"));
                    // same lead-in as GoHome.Run
                    if (!Sims3.Gameplay.Objects.Vehicles.CarpoolManager.WaitForCarpool(Actor)) return false;
                    Sims3.Gameplay.Situations.VisitSituation.OnSimLeavingLot(Actor);
                    Sims3.Gameplay.Situations.GroupingSituation.RemoveSimFromGroupSituation(Actor);
                    PlaceSim(Actor, pos, fwd, "home " + Target.Name);
                    sCounters[1]++;
                    NumSuccess++;
                    BeginCommodityUpdates();
                    EndCommodityUpdates(true);
                    return true;
                }
                finally { if (ghBefore >= 0) GhWalkRelease(Actor, WalkStyle, ghBefore); }
            }
            // v0.3.5 body of RunHook, kept for saves with a Sim asleep in it (SsRemap lands the frame here by IL checksum; docs/1021 §5)
            public bool RunHook_v035()
            {
                PlhBefore(Actor, Target, SimFollowers, "gohome");  // docs/656 §8.2 petlonghome (PetLongHome.cs): pets only, off by default
                // docs/560 gohomewalk: EA requests WalkStyle on the Sim and never unrequests it
                int ghBefore = -1;
                if (WalkStyle != Sims3.Gameplay.Actors.Sim.WalkStyle.AutoSelect && ShortcutOn("gohomewalk")) ghBefore = GhWalkCount(Actor, WalkStyle);
                try
                {
                    if (sCounters == null) sCounters = PatchCounters();
                    sCounters[0]++;
                    sGhDestSeen = false;
                    if (!ShortcutOn("gohome") || !Unseen(Actor, Target))
                    {
                        if (sGhDestSeen) Stage();
                        return HgrRun(RunOrig());
                    }
                    // a Sim shortcut twice within 10 sim-minutes is in some loop the game drives: let it walk
                    ulong id = Actor.SimDescription.SimDescriptionId;
                    long now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
                    long last;
                    if (sLastShortcut.TryGetValue(id, out last) && now - last < kLoopTicks)
                    {
                        sCounters[3]++;
                        return HgrRun(RunOrig());
                    }
                    Sims3.SimIFace.Vector3 pos, fwd;
                    if (sGhShell) return ShellArrive(id, now);
                    if (!SafeSpot(Actor, Target, Target.GetRandomPosition(false, true), out pos, out fwd, "gohome", true)
                        && !(ShortcutOn("gohomespot2") && GhSecondSpot(Actor, Target, out pos, out fwd)))
                    {
                        sCounters[2]++;
                        return HgrRun(RunOrig());
                    }
                    // spotcheck (default ON): Unseen(Actor, Target) judged the home lot, but the spot is a random outdoor point
                    // anywhere on it (up to ~45 m from the centre on a 64 m lot): one in view = the Sim walks.
                    // (A merged copy of this check counted into 2713, which docs/registry.md never gave spotcheck; 2702 is its slot.)
                    if (ShortcutOn("spotcheck") && !UfGoalUnseen(pos)) { sCounters[2702]++; return HgrRun(RunOrig()); }
                    // docs/202 §3.6.4 unseenfbtriphold: D's walk-time hold first; given up = the game's own trip
                    if (UfPreCore.TripMode(false, false, ShortcutOn("unseenfbtriphold")) == 2 && !UfTripHold(Actor, Target, pos)) return HgrRun(RunOrig());
                    sLastShortcut[id] = now;
                    ShortcutLog(Actor.FullName + " -> " + Target.Name + " from " + (Actor.LotCurrent != null ? Actor.LotCurrent.Name : "street"));
                    // same lead-in as GoHome.Run
                    if (!Sims3.Gameplay.Objects.Vehicles.CarpoolManager.WaitForCarpool(Actor)) return false;
                    Sims3.Gameplay.Situations.VisitSituation.OnSimLeavingLot(Actor);
                    Sims3.Gameplay.Situations.GroupingSituation.RemoveSimFromGroupSituation(Actor);
                    PlaceSim(Actor, pos, fwd, "home " + Target.Name);
                    sCounters[1]++;
                    NumSuccess++;
                    BeginCommodityUpdates();
                    EndCommodityUpdates(true);
                    return true;
                }
                finally { if (ghBefore >= 0) GhWalkRelease(Actor, WalkStyle, ghBefore); }
            }
            public bool RunOrig() { return false; } // receives GoHome.Run's original header
            // houseboatgangwayrescue (HouseboatGangwayRescue.cs): EA's GoHome.Run gave up; a Sim marked by a no-path gangway leg
            // is placed on its houseboat here, in its own task after Run, never inside the routing callback
            bool HgrRun(bool ok)
            {
                if (!ok && sHgr.Count > 0 && ShortcutOn("houseboatgangwayrescue")) HgrAfterGoHome(Actor, Target, this);
                return ok;
            }

            // stagedarrival: home in view or near the household (Unseen's last test): the Sim leaves its lot as GoHome.Run's lead-in
            // does, is placed at the nearest unseen street point, then GoHome.Run walks it in. Apartment shells keep EA's walk.
            static bool sGhDestSeen;  // read right after Unseen returns (no yield in between)
            void Stage()
            {
                if (!ShortcutOn("stagedarrival")) return;
                Sims3.Gameplay.Actors.Sim a = Actor;
                StageNear(a, Target.EntryPoint(), Target, kStageGoHome, UfPreCore.TripMode(false, false, ShortcutOn("unseenfbtriphold")), true);
            }

            // frozen released v0.3.5 body, same text (hookbodies keeps a body by text); live code never calls it
            void Stage_v035()
            {
                if (!ShortcutOn("stagedarrival")) return;
                Sims3.Gameplay.Actors.Sim a = Actor;
                StageNear(a, Target.EntryPoint(), Target, kStageGoHome, UfPreCore.TripMode(false, false, ShortcutOn("unseenfbtriphold")), delegate
                {
                    Sims3.Gameplay.Situations.VisitSituation.OnSimLeavingLot(a);
                    Sims3.Gameplay.Situations.GroupingSituation.RemoveSimFromGroupSituation(a);
                });
            }

            // gohomeshell (default off, townies only): an apartment home (a lot with a building shell) is always left to the walk: a
            // random spot on the lot can be inside the closed building. The shortcut ends the trip the way the house shortcut does, with
            // a safe spot inside the apartment's own rooms (Lot.GetRandomPosition(insideValid: true, outsideValid: false), found on that
            // point's floor and on this lot), out of view; then GoHome succeeds without a route: no door, no elevator. A home near the
            // camera or the household (UnseenBody refuses it), no room point, no such spot or a spot in view = EA's walk. (A first
            // version placed the Sim in front of the shell's door and let EA's Run walk it in: about 420 townies a game then went
            // through the shell door and up the tower, and Bridgeport apartment games crashed in EA's slot attach on freed physics;
            // that is what the native LotLevelPastEnd fix of PR #449 clamps, so this switch should be tested with it.)
            // Counters: [1294] shell homes asked, [1295] placed inside, [1296] walked, split [1297-1300].
            static bool sGhShell;
            bool ShellArrive(ulong id, long now)
            {
                Sims3.SimIFace.Vector3 pos = Sims3.SimIFace.Vector3.Invalid, fwd = Sims3.SimIFace.Vector3.Invalid;
                Sims3.SimIFace.Vector3 room = Target.GetRandomPosition(true, false);
                int walk = room == Sims3.SimIFace.Vector3.Invalid ? 1297 : !SafeSpot(Actor, Target, room, out pos, out fwd, "homeshell", false) ? 1298
                    : Math.Abs(pos.y - room.y) > 1f || LotManager.GetLotAtPoint(pos) != Target ? 1299 : !UfGoalUnseen(pos) ? 1300 : TgRefuse(Actor, pos, "homeshell", Target.Name) ? 1300 : 0;   // 1300 also counts a clouded-gate refusal (docs/370 136)
                if (walk != 0)
                {
                    sCounters[1296]++;
                    sCounters[walk]++;
                    return RunOrig();
                }
                sLastShortcut[id] = now;
                ShortcutLog(Actor.FullName + " -> inside " + Target.Name + " from " + (Actor.LotCurrent != null ? Actor.LotCurrent.Name : "street"));
                // same lead-in as GoHome.Run
                if (!Sims3.Gameplay.Objects.Vehicles.CarpoolManager.WaitForCarpool(Actor)) return false;
                Sims3.Gameplay.Situations.VisitSituation.OnSimLeavingLot(Actor);
                Sims3.Gameplay.Situations.GroupingSituation.RemoveSimFromGroupSituation(Actor);
                PlaceSim(Actor, pos, fwd, "homeshell " + Target.Name);
                sCounters[1295]++;
                NumSuccess++;
                BeginCommodityUpdates();
                EndCommodityUpdates(true);
                return true;
            }
            // v0.3.5 body of ShellArrive, kept for saves with a Sim asleep in it (SsRemap lands the frame here by IL checksum; docs/1021 §5)
            bool ShellArrive_v035(ulong id, long now)
            {
                Sims3.SimIFace.Vector3 pos = Sims3.SimIFace.Vector3.Invalid, fwd = Sims3.SimIFace.Vector3.Invalid;
                Sims3.SimIFace.Vector3 room = Target.GetRandomPosition(true, false);
                int walk = room == Sims3.SimIFace.Vector3.Invalid ? 1297 : !SafeSpot(Actor, Target, room, out pos, out fwd, "homeshell", false) ? 1298
                    : Math.Abs(pos.y - room.y) > 1f || LotManager.GetLotAtPoint(pos) != Target ? 1299 : !UfGoalUnseen(pos) ? 1300 : 0;
                if (walk != 0)
                {
                    sCounters[1296]++;
                    sCounters[walk]++;
                    return RunOrig();
                }
                sLastShortcut[id] = now;
                ShortcutLog(Actor.FullName + " -> inside " + Target.Name + " from " + (Actor.LotCurrent != null ? Actor.LotCurrent.Name : "street"));
                // same lead-in as GoHome.Run
                if (!Sims3.Gameplay.Objects.Vehicles.CarpoolManager.WaitForCarpool(Actor)) return false;
                Sims3.Gameplay.Situations.VisitSituation.OnSimLeavingLot(Actor);
                Sims3.Gameplay.Situations.GroupingSituation.RemoveSimFromGroupSituation(Actor);
                PlaceSim(Actor, pos, fwd, "homeshell " + Target.Name);
                sCounters[1295]++;
                NumSuccess++;
                BeginCommodityUpdates();
                EndCommodityUpdates(true);
                return true;
            }
            static readonly Dictionary<ulong, long> sLastShortcut = new Dictionary<ulong, long>();
            internal static int LoopCount { get { return sLastShortcut.Count; } }  // lanealoop (LaneA.cs, docs/321 L15)
            internal static void LoopClear() { sLastShortcut.Clear(); }
            static readonly long kLoopTicks = Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(10f, Sims3.Gameplay.Utilities.TimeUnit.Minutes);

            // Townie, alone, standing, going to its own ordinary lot, and neither it nor that lot near the camera or the
            // active household. Houseboats and apartment shells keep their own arrival code.
            bool Unseen(Sims3.Gameplay.Actors.Sim sim, Lot home)
            {
                long t = UcBegin(kUcGoHome, sim != null ? sim.ObjectId.Value : 0);  // docs/227 probe
                bool r = UnseenBody(sim, home);
                UcEnd(kUcGoHome, t);
                return r;
            }
            bool UnseenBody(Sims3.Gameplay.Actors.Sim sim, Lot home)
            {
                sGhShell = false;
                if (home == null || !TownieUnseen(sim, SimFollowers)) return false;
                // GoHome.Run may add the household horse as a follower after this point; keep pet households on foot
                if (sim.Household != null && sim.Household.Pets.Count > 0) return false;
                if (sim.LotHome != home || sim.LotCurrent == home || home == Household.ActiveHouseholdLot) return false;
                if (!HouseboatOk(home)) return false;
                if (home.BuildableShells.Length > 0)
                {
                    if (!ShortcutOn("gohomeshell")) return false;
                    sCounters[1294]++;
                    sGhShell = true;  // ShellArrive, read right after Unseen returns (no yield in between)
                }
                if (FarFromViewers(home.Position)) return true;
                sGhDestSeen = !sGhShell;  // stagedarrival: apartment shells keep EA's walk
                return false;
            }
        }

        // Outside the camera's reach (a radius that grows as the camera zooms out) and not near any active-household Sim.
        static bool FarFromViewers(Sims3.SimIFace.Vector3 p)
        {
            long t = UcBegin(kUcFar, 0);  // docs/227 probe
            bool r = FarFromViewersBody(p);
            UcEnd(kUcFar, t);
            return r;
        }
        // docs/227 probe run 2 (bp-uc-probe): 3.55 us a call. Now squared distances in plain floats (Vector3 operator- and
        // Length() are calls, Length a double sqrt), the tick test inline (RefreshViewers only on a new tick), and a per-tick
        // answer cache by the exact position (the answer only depends on the point and this tick's viewers: same answer, up to
        // float rounding exactly at the 80 m / reach edge). Broadcasters, lots and doors ask the same points many times a tick.
        static bool FarFromViewersBody(Sims3.SimIFace.Vector3 p)
        {
            long now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
            if (now != sViewTick) RefreshViewers(now);
            bool r;
            uint bx = Bits(p.x), by = Bits(p.y), bz = Bits(p.z);
            if (sFarCache.Get(now, bx, by, bz, 0, out r)) return r;
            r = FarCompute(p.x, p.y, p.z);
            sFarCache.Put(now, bx, by, bz, 0, r);
            return r;
        }
        static bool FarCompute(float x, float y, float z)
        {
            float dx = x - sCamTarget.x, dy = y - sCamTarget.y, dz = z - sCamTarget.z;
            float m2 = dx * dx + dy * dy + dz * dz;
            if (m2 < sOldReach2) return false;
            dx = x - sCamPos.x; dy = y - sCamPos.y; dz = z - sCamPos.z;
            float p2 = dx * dx + dy * dy + dz * dz;
            if (p2 < sOldReach2) return false;
            const float kMin2 = kShortcutMinDistance * kShortcutMinDistance;
            for (int i = 0; i < sViewerCount; i++)
            {
                dx = x - sViewers[i].x; dy = y - sViewers[i].y; dz = z - sViewers[i].z;
                if (dx * dx + dy * dy + dz * dz < kMin2) return false;
            }
            return CsFarSpot(Math.Min(m2, p2));  // camsafe (CamSafe.cs): the camera-safe reach, or only counted (camsafelog)
        }
        static readonly UcPosCache sFarCache = new UcPosCache();

        // Camera and active-household positions, read once per sim tick (the broadcaster hook alone asks ~800 times/s).
        static long sViewTick = -1;
        static Sims3.SimIFace.Vector3 sCamTarget, sCamPos;
        static float sReach, sReach2;
        static Sims3.SimIFace.Vector3[] sViewers = new Sims3.SimIFace.Vector3[16];
        static int sViewerCount;
        // the caller tests the tick (probe run 2: 1373 calls/s at 0.77 us, almost all the same-tick early return plus the probe
        // pair around it); the refresh site now times only the real reads
        static void RefreshViewers(long now)
        {
            long t = UcBegin(kUcRefresh, 0);  // docs/227 probe
            RefreshViewersBody(now);
            UcEnd(kUcRefresh, t);
        }
        static void RefreshViewersBody(long now)
        {
            sViewTick = now;
            UcCount(kUcViewRead);
            sCamTarget = CameraController.GetTarget();
            sCamPos = CameraController.GetPosition();
            sReach = Math.Max(kShortcutMinDistance, 2f * Math.Abs(sCamPos.y - sCamTarget.y));
            sReach2 = sReach * sReach;
            CsRefresh();  // camsafe (CamSafe.cs, docs/690): the camera sample; with camsafe on, sReach2 grows to its safe reach
            sViewerCount = 0;
            if (Household.ActiveHousehold == null) return;
            foreach (Sims3.Gameplay.Actors.Sim s in Household.ActiveHousehold.AllActors)
            {
                if (s == null) continue;
                if (sViewerCount == sViewers.Length) Array.Resize(ref sViewers, sViewers.Length * 2);
                sViewers[sViewerCount++] = s.Position;
            }
        }

        const float kShortcutMinDistance = 80f;

        // gohomespot2 (default off; townies only: GoHomeHook reaches it only for unseen townies, TownieUnseen). SafeSpot's three
        // fresh tries all search from one random outdoor point of the home lot; in Sunset Valley that found no landing spot in
        // 100 of 1,041 GoHomes (run gm4), so EA walked those Sims 140-480 m and 21 of the walks were cut at the 250 ms own-plan
        // deadline (NoPathToDestination), then replanned. One more SafeSpot search from a fixed, normally reachable origin (the
        // lot's mailbox, else its front door) before giving up. The same SafeSpot checks apply (on the lot, the
        // IsPointInLotSafelyRoutable verdict, the other SafeSpot rules), so a found spot is as safe as a first-try one; the caller
        // still tests the spot's view and the loop guard as for a first-try spot. The origin objects are the lot's own (an object
        // on another lot is refused). Counters: [1923] second searches, [1924] found, [1925] ms spent in them (sim thread).
        static bool GhSecondSpot(Sims3.Gameplay.Actors.Sim sim, Lot lot, out Sims3.SimIFace.Vector3 pos, out Sims3.SimIFace.Vector3 fwd)
        {
            pos = Sims3.SimIFace.Vector3.Invalid; fwd = Sims3.SimIFace.Vector3.Invalid;
            GameObject origin = lot.FindMailbox();
            if (origin == null || origin.HasBeenDestroyed || origin.LotCurrent != lot) origin = lot.FindFrontDoor();
            if (origin == null || origin.HasBeenDestroyed || origin.LotCurrent != lot) return false;
            int[] c = PatchCounters();
            c[1923]++;
            int t0 = System.Environment.TickCount;
            bool ok = SafeSpot(sim, lot, origin.Position, out pos, out fwd, "gohomespot2", true);
            c[1925] += unchecked(System.Environment.TickCount - t0);
            if (ok) c[1924]++;
            return ok;
        }

        // A spot for a shortcut Sim on `lot` near `near`: on the lot (else the game still sees the Sim away) and passing the
        // game's Sim.IsPointInLotSafelyRoutable (a plan from the spot to the lot's corners and edge midpoints), so the Sim can
        // walk on from there instead of standing stuck. That check is a full route plan (362 ms once in Bridgeport, docs/04
        // F18), so its verdict is cached per 0.5 m cell and route profile (SpotVerdict). Spots next to the lot's verified ones are tried first,
        // rotating through them so arrivals spread out; then fresh spots from `near` (the entrance), whose cells may cost a
        // full check within the per-tick budget. No verified spot = false, and the caller runs the game's own trip.
        // who (docs/616): the caller, for the ufplan "src spot" tag; asyncOk: the caller gated on TownieUnseen + FarFromViewers(near)
        // itself, so spotasync may send the fresh check as a job and re-apply that gate after the wait (SpotPlaceAfter).
        static bool SafeSpot(Sims3.Gameplay.Actors.Sim sim, Lot lot, Sims3.SimIFace.Vector3 near, out Sims3.SimIFace.Vector3 pos, out Sims3.SimIFace.Vector3 fwd,
            string who, bool asyncOk)
        {
            ulong task = Simulator.CurrentTask.Value;
            string oldWho;
            bool oldAsync;
            bool had = SpotCtxPush(task, who, lot, asyncOk, out oldWho, out oldAsync);
            try { return SafeSpotBody(sim, lot, near, out pos, out fwd); }
            finally { SpotCtxPop(task, had, oldWho, oldAsync); }
        }
        // No SpotCtx (ours) in SafeSpot's frame: the check below can sleep, and a save then would store the type name.
        static bool SpotCtxPush(ulong task, string who, Lot lot, bool asyncOk, out string oldWho, out bool oldAsync)
        {
            SpotCtx was;
            bool had = sSpotCtx.TryGetValue(task, out was);
            oldWho = was.Who; oldAsync = was.AsyncOk;
            if (sSpotCtx.Count >= 64) sSpotCtx.Clear();  // bounded: a task killed mid-check never removes itself
            sSpotCtx[task] = new SpotCtx { Who = who + "@" + lot.Name, AsyncOk = asyncOk };
            return had;
        }
        static void SpotCtxPop(ulong task, bool had, string oldWho, bool oldAsync)
        {
            if (had) sSpotCtx[task] = new SpotCtx { Who = oldWho, AsyncOk = oldAsync };
            else sSpotCtx.Remove(task);
        }
        // safespotnospot: the footprint FindGoodLocation(sim, ...) places, species and age flags (0 = unknown)
        static uint NoSpotKind(Sims3.Gameplay.Actors.Sim sim)
        {
            try
            {
                Sims3.Gameplay.CAS.SimDescription d = sim == null ? null : sim.SimDescription;
                return d == null ? 0u : (uint)(d.Species | d.Age);
            }
            catch (Exception) { return 0u; }
        }
        // Save stack (docs/handoff/save-stack-g3-1220.md): the body sleeps (safespotyield, safespotplanyield, spotasync), so its frame
        // holds only a SaveHold number for the lot's SpotVerdicts and the Sim's RouteProfile (SpotHold); every use goes through the Ss* /
        // Spv* helpers below. After a load the record is gone: the call ends false and the caller runs the game's own trip.
        static bool SafeSpotBody(Sims3.Gameplay.Actors.Sim sim, Lot lot, Sims3.SimIFace.Vector3 near, out Sims3.SimIFace.Vector3 pos, out Sims3.SimIFace.Vector3 fwd)
        {
            long h = SaveHold.Put(new SpotHold(Verdicts(lot), ProfileOf(sim)));
            try { return SafeSpotLoop(sim, lot, near, h, out pos, out fwd); }
            finally { SaveHold.Drop(h); }
        }
        sealed class SpotHold { public readonly SpotVerdicts V; public readonly RouteProfile P; public SpotHold(SpotVerdicts v, RouteProfile p) { V = v; P = p; } }
        static bool SsAlive(long h) { return SaveHold.Get<SpotHold>(h) != null; }
        static bool SsProfOk(long h) { SpotHold k = SaveHold.Get<SpotHold>(h); return k != null && k.P.Ok; }
        static int SsGoodCount(long h) { SpotHold k = SaveHold.Get<SpotHold>(h); return k == null ? 0 : k.V.Good.Count; }
        static Sims3.SimIFace.Vector3 SsPickGood(long h, bool spread)
        {
            SpotHold k = SaveHold.Get<SpotHold>(h);
            if (k == null || k.V.Good.Count == 0) return Sims3.SimIFace.Vector3.Invalid;
            return k.V.Good[spread ? k.V.Next++ % k.V.Good.Count : k.V.Good.Count - 1];
        }
        static bool SsFwd(long h, Sims3.SimIFace.Vector3 start, out Sims3.SimIFace.Vector3 sf)
        {
            SpotHold k = SaveHold.Get<SpotHold>(h);
            sf = Sims3.SimIFace.Vector3.Invalid;
            return k != null && k.P.Ok && k.V.Fwds.TryGetValue(KeyOf(k.P, start), out sf);
        }
        static void SsStoreFwd(long h, Sims3.SimIFace.Vector3 pos, Sims3.SimIFace.Vector3 fwd)
        {
            SpotHold k = SaveHold.Get<SpotHold>(h);
            if (k != null && k.P.Ok && k.V.Fwds.Count < 64) k.V.Fwds[KeyOf(k.P, pos)] = fwd;
        }
        static bool SsNoSpotHit(long h, uint kind, long nowNs, Sims3.SimIFace.Vector3 near)
        {
            SpotVerdicts v = SaveHold.Get<SpotHold>(h) == null ? null : SaveHold.Get<SpotHold>(h).V;
            return v != null && v.NoSpotSet && v.NoSpotWho == kind && nowNs >= v.NoSpotAt && nowNs - v.NoSpotAt < kNoSpotTicks && (near - v.NoSpotNear).Length() < 0.5f;
        }
        static void SsNoSpotSet(long h, long nowNs, Sims3.SimIFace.Vector3 near, uint kind)
        {
            SpotHold k = SaveHold.Get<SpotHold>(h);
            if (k == null) return;
            k.V.NoSpotSet = true; k.V.NoSpotAt = nowNs; k.V.NoSpotNear = near; k.V.NoSpotWho = kind;
        }
        static bool SafeSpotLoop(Sims3.Gameplay.Actors.Sim sim, Lot lot, Sims3.SimIFace.Vector3 near, long h, out Sims3.SimIFace.Vector3 pos, out Sims3.SimIFace.Vector3 fwd)
        {
            // "spotspread" off = the earlier build: always start from the lot's last verified spot (A/B for the Bridgeport slowdown)
            bool spread = ShortcutOn("spotspread");
            bool reuse = ShortcutOn("safespotreuse");
            int[] c = PatchCounters();
            // safespotpool (default ON): spots in a pool or under the ground outdoors are refused, so the caller runs EA's trip
            bool noPool = ShortcutOn("safespotpool");
            // safespotdedupe (ON 2026-11-20; docs/808): the three fresh tries all search from the same `near`, and with one verified
            // spot (or spotspread off) both verified tries start from the same spot, so a deterministic search repeats an answer this
            // call already turned down. Counted (always, counting only): fresh retry found [1476] the same spot as the try before,
            // [1477] another spot, [1478] none; [1479] a spot after none. With the switch on, such a repeat stops the fresh tries
            // [1480], and the second verified try is skipped when it would start from the same spot [1481].
            bool dedupe = ShortcutOn("safespotdedupe");
            // safespotnospot (default off; the s152-s189 runs, s152 -> s153): a fresh search that found nothing tested every tile of the lot
            // in every facing (s152: 15,072 placement tests, 115-145 ms each time), and the same start gives the same answer: the
            // three fresh tries were three identical failed searches in one call, and every next Sim bound for the lot repeated
            // them. With the switch on, one failed fresh search ends the call, and its start is remembered for kNoSpotTicks
            // (30 sim-minutes) per Sim footprint (species and age), so the caller runs the game's trip at once. Counters [1950]
            // fresh searches skipped by the memo, [1951] failed fresh searches remembered.
            bool noSpot = ShortcutOn("safespotnospot") && !HouseholdExempt(sim);  // household, selected and unknown-scope Sims keep EA's three fresh tries
            uint nsKind = noSpot ? NoSpotKind(sim) : 0u;
            Sims3.SimIFace.Vector3 lastFresh = Sims3.SimIFace.Vector3.Invalid;
            int freshTries = 0;
            bool lastFound = false;
            for (int i = 0; i < 2 + 3; i++)
            {
                if (!SsAlive(h)) break;  // a load cleared the record: the game's own trip
                bool fresh = i >= 2;
                if (!fresh && SsGoodCount(h) == 0) continue;
                if (dedupe && i == 1 && (SsGoodCount(h) == 1 || !spread)) { c[1481]++; continue; }
                Sims3.SimIFace.Vector3 start = fresh ? near : SsPickGood(h, spread);
                if (noPool && !fresh && BelowGroundOutdoors(start)) { c[2701]++; continue; }
                // A verified spot is itself an earlier FindGoodLocation result (a native placement search, hundreds of ms
                // in Isla Paradiso at the school run): answer with it and the facing stored then, while its cached verdict
                // (same cell and route profile; the lot's verdicts reset on a move-in, a moved lot or a day) still says
                // routable. A Sim already standing on the spot is not checked: placed Sims walk on at once.
                bool verify = false;
                Sims3.SimIFace.Vector3 sf;
                if (reuse && !fresh && SsFwd(h, start, out sf)
                    && LotManager.GetLotAtPoint(start) == lot && SpotVerdictH(sim, lot, h, start, false, false, false) == true)
                {
                    if (!VerifyNow("safespotreuseverify"))
                    {
                        c[90]++;
                        if (lot.IsHouseboatLot()) c[21]++;
                        pos = start; fwd = sf;
                        return true;
                    }
                    verify = true; // 1 in 8: also search, return the game's answer, count a different spot
                }
                long nowNs = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
                if (noSpot && fresh && SsNoSpotHit(h, nsKind, nowNs, near)) { c[1950]++; break; }
                c[91]++;
                bool radius = SafeSpotRadiusOn(sim);
                bool found = GlobalFunctions.FindGoodLocation(sim, SafeSpotParams(start, radius), out pos, out fwd);
                SafeSpotRadiusCount(found, start, pos, radius);
                if (noSpot && fresh && !found)
                {
                    SsNoSpotSet(h, nowNs, near, nsKind);
                    c[1951]++;
                    break;
                }
                if (fresh)
                {
                    bool same = found && lastFound && (pos - lastFresh).Length() < 0.001f;
                    if (freshTries > 0) c[!found ? 1478 : !lastFound ? 1479 : same ? 1476 : 1477]++;
                    freshTries++;
                    lastFound = found;
                    if (found) lastFresh = pos;
                    if (same && dedupe) { c[1480]++; break; }
                    // safespotnonestop (docs/960 �4.1, off): a fresh search that found nothing is repeated from the same `near` with
                    // no yield in between (safespotyield off), so the retry is the same deterministic whole-lot search and finds
                    // nothing again (docs/808: none 13,580 times, a spot after none [1479] rare); stop the fresh tries. Counted
                    // always: [5730] stopped (on) / [5731] would stop (off).
                    if (!found && freshTries < 3 && !ShortcutOn("safespotyield"))
                    {
                        if (ShortcutOn("safespotnonestop")) { c[5730]++; break; }
                        c[5731]++;
                    }
                }
                if (ShortcutOn("safespotyield") && !SafeSpotYield(sim, near)) break;
                if (!SsAlive(h)) break;
                if (!found) continue;
                if (noPool && BelowGroundOutdoors(pos)) { c[2700]++; continue; }
                if (verify && (pos - start).Length() > 0.5f) c[92]++;
                int plans0 = c[39];
                long tk = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
                bool good = LotManager.GetLotAtPoint(pos) == lot && SpotVerdictH(sim, lot, h, pos, fresh, false, true) == true;
                // safespotplanyield: the verdict's IsPointInLotSafelyRoutable plan and the next FindGoodLocation (or the caller's
                // placement) no longer share one sim slice; after the yield the Sim must still be there and unseen
                if (c[39] != plans0 && ShortcutOn("safespotplanyield") && !SafeSpotYield(sim, near, 4088, 4089, -1)) break;
                if (!SsAlive(h)) break;
                if (!good) continue;
                // spotasync (docs/616): the check may have slept on its job; place only if the caller's unseen gate still holds
                bool yielded = Sims3.Gameplay.Utilities.SimClock.CurrentTicks != tk && ShortcutOn("spotasync");  // other yields keep today's rule
                if (!H4Core.SpotPlaceAfter(yielded, !sim.HasBeenDestroyed && sim.InWorld, yielded && TownieUnseen(sim, null), yielded && FarFromViewers(near)))
                { c[3488]++; break; }
                if (reuse) SsStoreFwd(h, pos, fwd);
                if (lot.IsHouseboatLot()) PatchCounters()[21]++;
                return true;
            }
            pos = fwd = Sims3.SimIFace.Vector3.Invalid;
            return false;
        }

        // safespotradius (docs/960 �4.5, off): SafeSpot's searches stop placing past kSafeSpotRadius metres from their start.
        // [verified, docs/671] the native search walks tiles from the start in a spiral and tests the radius per tile before the
        // placement tests, so a spot the unbounded search finds within the radius is found the same way (same spiral, same first
        // pass); a search that would fail tests only the tiles within the radius instead of every tile of the lot (the 100-460 ms
        // SafeSpot frames of s1400 / s1401). A spot farther out is not used: the caller then runs the game's own trip (what
        // EA does without the shortcut). Counter [5729]: switch off: spots found farther than the radius (would be lost);
        // switch on: searches that found nothing within the radius.
        // The radius is a cap, not an EA bug fix: household, selected and unknown-scope Sims keep EA's unbounded search.
        static bool SafeSpotRadiusOn(Sims3.Gameplay.Actors.Sim sim) { return FixGateCore.Cap(ShortcutOn("safespotradius"), HouseholdExempt(sim)); }
        static World.FindGoodLocationParams SafeSpotParams(Sims3.SimIFace.Vector3 start, bool radius)
        {
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(start);
            if (radius) p.MaximumSearchRadius = Math.Max(4f, Math.Min(64f, Instantiator.kSafeSpotRadius));
            return p;
        }
        static void SafeSpotRadiusCount(bool found, Sims3.SimIFace.Vector3 start, Sims3.SimIFace.Vector3 pos, bool radius)
        {
            if (radius) { if (!found) PatchCounters()[5729]++; }
            else if (found && (pos - start).Length() > Instantiator.kSafeSpotRadius) PatchCounters()[5729]++;
        }

        // safespotpool: a pool point, or an outdoor point under the ground (room 0, level < 0). FindGoodLocation can answer with
        // the floor of a pool and IsPointInLotSafelyRoutable passes it, so every verified spot of a lot can lie in the water
        // (Sunset Valley's community pool lot: those Sims' plans all failed). Basements (room > 0, level < 0) stay allowed.
        static bool BelowGroundOutdoors(Sims3.SimIFace.Vector3 p)
        {
            if (World.IsInPool(p)) return true;
            LotLocation l = LotLocation.Invalid;
            World.GetLotLocation(p, ref l, eRoomDefinition.Default);
            return l.mLevel < 0 && l.mRoom == 0;
        }

        // safespotyield (docs/74 §11 (b)): one native placement search per sim tick instead of up to 5 in one run. Yields
        // only in the Sim's own task (both hook callers, RabbitHoleHook.EnterPre (via RheEnterHook) and GoHomeHook.Run, and the lot trips run
        // in its interaction) and where a Sleep is safe (MayYield, RouteBackoff.cs). The Sim has not moved yet, so the yield
        // changes no outcome; after it the Sim must still be there and unseen, else false = the caller runs the game's trip.
        // counters: yields / given up after the yield / not yielded (-1 = not counted): 276-278 safespotyield, 4088-4089 safespotplanyield
        static bool SafeSpotYield(Sims3.Gameplay.Actors.Sim sim, Sims3.SimIFace.Vector3 near) { return SafeSpotYield(sim, near, 276, 277, 278); }
        static bool SafeSpotYield(Sims3.Gameplay.Actors.Sim sim, Sims3.SimIFace.Vector3 near, int yields, int givenUp, int notYielded)
        {
            int[] c = PatchCounters();
            if (Simulator.CurrentTask != sim.ObjectId || !MayYield()) { if (notYielded >= 0) c[notYielded]++; return true; }
            c[yields]++;
            Simulator.Sleep(0);
            if (sim.HasBeenDestroyed || !TownieUnseen(sim, null) || !FarFromViewers(near)) { c[givenUp]++; return false; }
            return true;
        }

        // Verdicts of the game's Sim.IsPointInLotSafelyRoutable for one lot (SafeSpot and the stuck watchdog). The check
        // plans with CreateRouteAsAdult(): the Sim's own species/gender flags with the age forced to adult, plus every option
        // SetRouteOptions sets from the Sim (real age, posture, ghost buff, mermaid, lifeguard, UFO, frozen ponds, pet,
        // horse, special-service pass-through, or none at all under an IHasCustomRouteOptions interaction), then water
        // planning = IsHuman; no valid-room limit (the adult flags skip it). So a verdict is keyed by the cell plus that
        // exact route profile (RouteProfile, read back from a route built the same way), never by IsHuman alone. Kept for
        // one sim-day, and dropped when the lot's household changes (a move-in or move-out refurnishes it), the lot moved
        // (a houseboat at another dock) or the clock went back (another save or world was loaded).
        class SpotVerdicts
        {
            public long Created;
            public ulong Household;
            public Sims3.SimIFace.Vector3 LotPos;
            public bool NoSpotSet;                       // safespotnospot: a fresh FindGoodLocation from NoSpotNear found nothing at NoSpotAt
            public long NoSpotAt;
            public Sims3.SimIFace.Vector3 NoSpotNear;
            public uint NoSpotWho;                       // NoSpotKind of the Sim whose search failed
            public readonly Dictionary<VerdictKey, bool> Cells = new Dictionary<VerdictKey, bool>(new VerdictKeyComparer());
            public readonly List<Sims3.SimIFace.Vector3> Good = new List<Sims3.SimIFace.Vector3>();
            public readonly Dictionary<VerdictKey, bool> PlanOk = new Dictionary<VerdictKey, bool>(new VerdictKeyComparer()); // docs/202 D only: cells a normal plan proved (UfFillNote)
            public readonly Dictionary<VerdictKey, Sims3.SimIFace.Vector3> Fwds = new Dictionary<VerdictKey, Sims3.SimIFace.Vector3>(new VerdictKeyComparer()); // facing found with a verified spot (switch safespotreuse)
            public int Next;
        }
        static readonly Dictionary<ulong, SpotVerdicts> sSpotVerdicts = new Dictionary<ulong, SpotVerdicts>();
        static readonly long kVerdictTicks = Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(1f, Sims3.Gameplay.Utilities.TimeUnit.Days);
        static readonly long kNoSpotTicks = Sims3.Gameplay.Utilities.SimClock.ConvertToTicks(30f, Sims3.Gameplay.Utilities.TimeUnit.Minutes);
        const int kMaxGoodSpots = 8, kMaxSpotChecksPerTick = 1;
        static long sSpotCheckTick = -1;
        static int sSpotChecks;

        static SpotVerdicts Verdicts(Lot lot)
        {
            long now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
            ulong hh = lot.Household != null ? lot.Household.HouseholdId : 0;
            SpotVerdicts v;
            if (!sSpotVerdicts.TryGetValue(lot.LotId, out v) || now < v.Created || now - v.Created > kVerdictTicks || v.Household != hh
                || (lot.Position - v.LotPos).Length() > 0.5f)
            {
                v = new SpotVerdicts();
                v.Created = now;
                v.Household = hh;
                v.LotPos = lot.Position;
                sSpotVerdicts[lot.LotId] = v;
            }
            return v;
        }

        // What the game's check feeds the planner for this Sim right now: the route's age/gender/species flags and every
        // RouteOption/RouteOption2 bit, read back from a route built exactly as IsPointInLotSafelyRoutable builds it. Not
        // cacheable (Ok = false) for a Sim with a parent (a boat route gets the boat as follower and ignore-object, which
        // the option bits do not show; vehicles, beds).
        struct RouteProfile { public bool Ok; public uint Flags; public long Opts, Opts2; }
        static Route.RouteOption[] sRouteOpts;
        static Route.RouteOption2[] sRouteOpts2;
        static RouteProfile ProfileOf(Sims3.Gameplay.Actors.Sim sim)
        {
            RouteProfile p = new RouteProfile();
            if (sim == null || sim.Parent != null || sim.SimRoutingComponent == null || sim.SimDescription == null) return p;
            if (sRouteOpts == null)
            {
                sRouteOpts = (Route.RouteOption[])Enum.GetValues(typeof(Route.RouteOption));
                sRouteOpts2 = (Route.RouteOption2[])Enum.GetValues(typeof(Route.RouteOption2));
            }
            Route r = sim.SimRoutingComponent.CreateRouteAsAdult();
            r.SetOption(Route.RouteOption.EnableWaterPlanning, sim.IsHuman); // as the game's check does next
            foreach (Route.RouteOption o in sRouteOpts) if (o != Route.RouteOption.None && r.GetOption(o)) p.Opts |= (long)o;
            foreach (Route.RouteOption2 o in sRouteOpts2) if (o != Route.RouteOption2.None && r.GetOption2(o)) p.Opts2 |= (long)o;
            p.Flags = (sim.SimDescription.SimFlags & 0xFFFFFF80u) | 0x20u; // CreateRouteAsAdult's flags
            p.Ok = true;
            return p;
        }

        // Cells are 0.5 m and floor-aligned, so a cell never straddles a wall or fence on a tile edge; y in 1 m steps keeps
        // floors apart.
        struct VerdictKey { public long Cell, Opts, Opts2; public uint Flags; }
        class VerdictKeyComparer : IEqualityComparer<VerdictKey> // explicit: the default one boxes structs in this Mono
        {
            public bool Equals(VerdictKey a, VerdictKey b) { return a.Cell == b.Cell && a.Opts == b.Opts && a.Opts2 == b.Opts2 && a.Flags == b.Flags; }
            public int GetHashCode(VerdictKey k) { return k.Cell.GetHashCode() ^ (k.Opts.GetHashCode() * 31) ^ (k.Opts2.GetHashCode() * 17) ^ (int)k.Flags; }
        }

        // The verdict for `pos`: cached when the profile is cacheable, else a full check when `mayCheck` and this sim tick's
        // budget (shared by SafeSpot and the watchdog) allow; null = no verdict now (SafeSpot treats it as unsafe, the
        // watchdog retries next tick). `recheckBad`: a cached "not routable" is re-checked (the watchdog acts on it; a stale
        // bad verdict must not reset a Sim). `addGood`: remember the spot for SafeSpot's spreading.
        // Counters: [37] cache hits, [38] misses, [39] full checks run.
        static VerdictKey KeyOf(RouteProfile p, Sims3.SimIFace.Vector3 pos)
        {
            VerdictKey key = new VerdictKey();
            key.Cell = ((long)((int)Math.Floor(pos.x * 2f) & 0xFFFFF) << 40) | ((long)((int)Math.Floor(pos.z * 2f) & 0xFFFFF) << 20)
                | (long)(uint)((int)Math.Floor(pos.y) & 0xFFFFF);
            key.Opts = p.Opts; key.Opts2 = p.Opts2; key.Flags = p.Flags;
            return key;
        }

        // ---- docs/616 spotasync (default ON) and the spot caller tag ----------------------------------------------------------
        // The only game hitch of three Bridgeport sessions (314-370 ms, Sun 12:46 PM, tick ~28760) was one SpotVerdict full check:
        // Sim.IsPointInLotSafelyRoutable's PlanFromPoint, ~280 ms sync on the sim thread ("START refused": [RouteAsync] Kinds=0).
        // With the switch on, a SafeSpot full check of an unseen NPC in its own task that may yield, when ts3native would start it
        // (WdA1Would: q 9 = WatchdogKind2 or Kinds bit 2), sends its PlanFromPoint STARTs with the watchdog's tag (RouteBackoff.cs
        // AsyncKindStart): ts3native starts them as own jobs with no KindDeadlines cut (plandeadline.cpp: a tagged job is
        // "uncut: watchdog", KdUncutCeilMs only), so the verdict is the planner's own, one or more ticks later; it is cached as
        // today. SafeSpot places the Sim after a wait only when the caller's unseen gate still holds (H4Core.SpotPlaceAfter).
        // Shadow arm: watchdogasyncshadow also re-checks each async spot verdict sync (counter 3489, mismatch lines).
        // Counters: [3485] full checks answered by a job (sync plans avoided), [3486] their wall ms (the sync plan's cost moved
        // off the sim thread [inferred: job time ~ sync time]), [3487] eligible checks that still planned sync (START refused),
        // [3488] placements dropped after the wait (Sim seen or gone: the game's own trip runs), [3489] shadow mismatches.
        struct SpotCtx { public string Who; public bool AsyncOk; }
        static readonly Dictionary<ulong, SpotCtx> sSpotCtx = new Dictionary<ulong, SpotCtx>();  // by script task: SafeSpot's caller
        static readonly Dictionary<ulong, int> sSpotAsyncTasks = new Dictionary<ulong, int>();  // tasks whose check may go async -> jobs started
        static string SpotWhoHere()
        {
            SpotCtx sc;
            return sSpotCtx.Count > 0 && sSpotCtx.TryGetValue(Simulator.CurrentTask.Value, out sc) ? sc.Who : null;
        }
        // RouteBackoffHook.AsyncKindStart: this PlanFromPoint belongs to a spotasync check of this task
        static bool SpotAsyncHere()
        {
            return sSpotAsyncTasks.Count > 0 && sInRoutableCheck && sSpotAsyncTasks.ContainsKey(Simulator.CurrentTask.Value);
        }
        static void SpotAsyncStarted(bool started)
        {
            ulong task = Simulator.CurrentTask.Value;
            int n;
            if (started && sSpotAsyncTasks.TryGetValue(task, out n)) sSpotAsyncTasks[task] = n + 1;
        }
        static bool SpotAsyncWould(Sims3.Gameplay.Actors.Sim sim)
        {
            if (!ShortcutOn("spotasync")) return false;
            bool ownTask = Simulator.CurrentTask == sim.ObjectId;
            bool household = IsPlayerSim(sim) || sim.SimDescription == null || UfWhy(sim) != 0;  // household rule: unknown scope counts as household
            return H4Core.SpotAsync(true, true, ownTask, ownTask && MayYield(), ownTask && StuckWatchdog.WdA1Would(), household, sInWdCheck);
        }
        static void SpotAsyncDone(Sims3.Gameplay.Actors.Sim sim, Lot lot, Sims3.SimIFace.Vector3 pos, bool ok, int starts, int ms)
        {
            int[] c = PatchCounters();
            if (starts == 0) { c[3487]++; return; }
            c[3485]++;
            if (ms > 0) c[3486] += ms;
            if (!ShortcutOn("watchdogasyncshadow")) return;
            bool sync;
            sInOwnCheck = true;
            try { sync = sim.IsPointInLotSafelyRoutable(lot, pos); } finally { sInOwnCheck = false; }
            if (sync == ok) return;
            c[3489]++;
            DiagLine("spotasync shadow mismatch: " + sim.FullName + " async " + ok + " sync " + sync + " @" + Math.Round(pos.x, 2) + "," + Math.Round(pos.z, 2) + " on " + lot.Name);
        }

        // ---- docs/635 spotbusydefer (default ON) ------------------------------------------------------------------------------
        // The recurring Sun 12:47 PM hitch (s84 phase-20261117-1604, 305 ms; s86 0857 / 0127 / 0923 the same tick ~28760) with
        // spotasync on: Armstrong's spot:visit check started a tagged kind-2 job (route async: long job 286 ms, own START, watchdog
        // check, uncut); ~10 ms later Bianca's spot:rabbithole check sent its own tagged START, ts3native refused it (the worker
        // holds world+0x918 for that job: AsyncStart's M1 lock test) and RouteBackoff planned it sync ("sync 284 ms (START
        // refused)"), so the sim thread waited on the lock for the rest of the other job. With the switch on such a refused
        // spotasync START plans nothing: the check answers no verdict (null, not cached), as SpotVerdict already does past its
        // per-tick budget, and the caller keeps EA's own trip. Only spotasync's own unseen-NPC checks (H4Core.SpotAsync: never
        // household, selected or unknown scope). Counters: [3800] checks deferred (sync lock waits avoided), [3801] refused tagged
        // STARTs seen, [3802] check mismatches.
        static readonly Dictionary<ulong, bool> sSpotDeferred = new Dictionary<ulong, bool>();  // task -> this check's START was refused
        static void SpotStartRefused()
        {
            PatchCounters()[3801]++;
            if (!ShortcutOn("spotbusydefer")) return;
            if (sSpotDeferred.Count >= 64) sSpotDeferred.Clear();  // bounded: a task killed mid-check never takes its entry
            sSpotDeferred[Simulator.CurrentTask.Value] = true;
        }
        // RouteBackoffHook.PlanFromPointAsync: this task's spot check had its START refused just now
        static bool SpotBusyDeferNow()
        {
            return sSpotDeferred.Count > 0 && SpotAsyncHere() && sSpotDeferred.ContainsKey(Simulator.CurrentTask.Value);
        }
        static bool SpotDeferTake(ulong task)
        {
            return sSpotDeferred.Count > 0 && sSpotDeferred.Remove(task);
        }
        // ---- docs/635 spotcut (default ON) -------------------------------------------------------------------------------------
        // s82 (phase-20261117-1648, r93, spotbusydefer + spotasync on): the Sun 12:47 PM hitch stayed (326 ms, tick 28768) in a
        // new shape: no refused START, but Bart Hammer's spot:visit check of Bridgeport Eternal Rest Cemetery ran as a tagged job
        // of 275 ms ("watchdog check, uncut: watchdog (KdUncutCeilMs), scope unseen"); the hitch frame spans that job and every
        // task in it slept one poll of 341-356 ms. plandeadline.cpp exempts every watchdog-tagged job from KindDeadlines
        // (UCW_WATCHDOG), so only the 30 s ceiling bounds it while the worker holds the routing lock. With the switch on, a
        // spotasync check (unseen NPC only: H4Core.SpotAsync) also sends the [UnseenFallback] MARK before its START; ts3native
        // then caps the job at the unseen-fallback deadline (ufUs, 220 ms less the learned overrun) like any unseen Sim's plan,
        // and a cut check answers no verdict (null, not cached), as spotbusydefer does: the caller keeps EA's own trip.
        // Counters: [3803] spot checks marked, [3804] cut (no verdict), [3805] check mismatches.
        static readonly Dictionary<ulong, bool> sSpotCut = new Dictionary<ulong, bool>();  // task -> this check's job was cut
        static bool SpotCutMark()
        {
            return SpotAsyncHere() && ShortcutOn("spotcut");
        }
        static void SpotCutNote()
        {
            PatchCounters()[3804]++;
            if (sSpotCut.Count >= 64) sSpotCut.Clear();
            sSpotCut[Simulator.CurrentTask.Value] = true;
        }
        static bool SpotCutTake(ulong task)
        {
            return sSpotCut.Count > 0 && sSpotCut.Remove(task);
        }
        // Pure: 0 = the job runs uncut and its verdict is cached (today), 1 = marked: cut at the unseen deadline, a cut = no verdict
        internal static int SpotCutDecision(bool on, bool spotAsyncCheck)
        {
            return on && spotAsyncCheck ? 1 : 0;
        }
        // Pure: what SpotVerdict does with the answer: 0 cache it, 1 no verdict
        internal static int SpotCutVerdict(bool marked, bool cut)
        {
            return marked && cut ? 1 : 0;
        }
        public static object SpotCutCheck(string what)
        {
            string counters = B582Counters("spotcut", 3803, new[] { "spot checks marked", "cut (no verdict)", "check mismatches" }, "");
            if (what == "result") return counters;
            if (what != "run") return "spotcut <run|result>";
            bool on = ShortcutOn("spotcut");
            bool eaBug = SpotCutDecision(false, true) == 0;   // off: the tagged job runs uncut (the hitch)
            bool fixedPure = SpotCutDecision(on, true) == 1 && SpotCutVerdict(true, true) == 1;
            bool controls = eaBug && SpotCutDecision(true, false) == 0     // not a spotasync check (household, A1, other plans): unchanged
                && SpotCutVerdict(true, false) == 0                          // marked, not cut: the verdict is cached as today
                && SpotCutVerdict(false, true) == 0
                && !H4Core.SpotAsync(true, true, true, true, true, true, false);  // household never takes the spot async path
            bool liveOk = sSpotCut.Count < 64;
            if (!liveOk) PatchCounters()[3805]++;
            return B582Line("spotcut", on, "a spotasync check's job is capped at the unseen-fallback deadline and a cut answers no verdict", fixedPure,
                "today the tagged job is uncut (" + eaBug + "), other plans unchanged, a finished job's verdict cached as today, household never async; needs spotasync ("
                + ShortcutOn("spotasync") + ") and ts3native [UnseenFallback]; pending cuts " + sSpotCut.Count, controls && liveOk, "", counters);
        }

        // Pure: 0 = sync plan (EA / today), 1 = defer (no verdict now)
        internal static int SpotBusyDecision(bool on, bool spotAsyncCheck, bool startRefused)
        {
            return on && spotAsyncCheck && startRefused ? 1 : 0;
        }
        public static object SpotBusyDeferCheck(string what)
        {
            string counters = B582Counters("spotbusydefer", 3800, new[] { "checks deferred (sync lock waits avoided)", "refused tagged STARTs", "check mismatches" }, "");
            if (what == "result") return counters;
            if (what != "run") return "spotbusydefer <run|result>";
            bool on = ShortcutOn("spotbusydefer");
            bool eaBug = SpotBusyDecision(false, true, true) == 0;   // off: the refused START plans sync (the hitch)
            bool fixedPure = SpotBusyDecision(on, true, true) == 1;
            bool controls = eaBug && SpotBusyDecision(true, false, true) == 0   // not a spotasync check (household, other plans): sync as EA
                && SpotBusyDecision(true, true, false) == 0                       // START accepted: the job answers
                && H4Core.SpotAsync(true, true, true, true, true, false, false) && !H4Core.SpotAsync(true, true, true, true, true, true, false);  // household never async
            bool liveOk = sSpotDeferred.Count < 64;
            if (!liveOk) PatchCounters()[3802]++;
            return B582Line("spotbusydefer", on, "a spotasync check whose START was refused answers no verdict instead of a sync plan behind the worker's lock", fixedPure,
                "EA plans sync (" + eaBug + "), other plans and accepted STARTs unchanged, household never takes the spot async path; needs spotasync (" + ShortcutOn("spotasync")
                + "); pending deferrals " + sSpotDeferred.Count, controls && liveOk, "", counters);
        }

        // SpotAsyncCheck run: the hitch case (a SafeSpot full check of an unseen NPC in its own yielding task, ts3native would
        // start it) leaves the sim thread only with the switch on; controls: household / not own task / cannot yield / ts3native
        // refuses / inside the watchdog all stay sync, and a placement after a wait needs the Sim still there and unseen. Live
        // part: ts3native's q 9 answer now, and one unseen NPC's spot verdict planned sync here (this call is not the Sim's task,
        // so it never goes async; the async verdicts are compared in play by the watchdogasyncshadow arm, counter 3489).
        public static object SpotAsyncCheck(string what)
        {
            string counters = B582Counters("spotasync", 3485, new[] { "checks answered by a job (sync plans avoided)", "their wall ms", "eligible but planned sync",
                "placements dropped after the wait", "shadow mismatches" }, "");
            if (what == "result") return counters;
            // test only (repro spotasync-trip-loop): drop every lot's verdicts so the next shortcut's SafeSpot check is a cold miss
            if (what == "clear") { int n = sSpotVerdicts.Count; sSpotVerdicts.Clear(); return "spotasync: cleared verdicts of " + n + " lots; " + counters; }
            if (what != "run") return "spotasync <run|result|clear>";
            bool on = ShortcutOn("spotasync");
            bool hitchAsync = H4Core.SpotAsync(on, true, true, true, true, false, false);
            bool eaSync = !H4Core.SpotAsync(false, true, true, true, true, false, false);
            bool controls = eaSync && !H4Core.SpotAsync(true, true, true, true, true, true, false) && !H4Core.SpotAsync(true, true, false, true, true, false, false)
                && !H4Core.SpotAsync(true, true, true, false, true, false, false) && !H4Core.SpotAsync(true, true, true, true, false, false, false)
                && !H4Core.SpotAsync(true, true, true, true, true, false, true) && !H4Core.SpotAsync(true, false, true, true, true, false, false)
                && H4Core.SpotPlaceAfter(false, true, true, true) && !H4Core.SpotPlaceAfter(true, true, false, true) && H4Core.SpotPlaceAfter(true, true, true, true);
            string live = "no unseen NPC on a lot";
            try
            {
                bool would = StuckWatchdog.WdA1Would();
                live = "ts3native would start a tagged PlanFromPoint now=" + would;
                foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
                {
                    if (s == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || IsPlayerSim(s) || s.SimDescription == null || UfWhy(s) != 0) continue;
                    bool ok;
                    int t0 = System.Environment.TickCount;
                    sInOwnCheck = true;
                    try { ok = s.IsPointInLotSafelyRoutable(s.LotCurrent, s.Position); } finally { sInOwnCheck = false; }
                    live += ", sync verdict " + ok + " in " + unchecked(System.Environment.TickCount - t0) + " ms for an unseen NPC on " + s.LotCurrent.Name;
                    break;
                }
            }
            catch (Exception e) { live += ", error " + e.GetType().Name; }
            return B582Line("spotasync", on, "the hitch case's routability plan leaves the sim thread (uncut job, same verdict)", hitchAsync,
                "today sync (" + eaSync + "), household / other task / no yield / refused / watchdog stay sync, placement re-gated after a wait; " + live, controls, "", counters);
        }

        // SpotVerdict = SpvPre (cache, per-tick budget: no sleep) + SpvRun (the check, which can sleep on its job). SpvRun keeps no SpotVerdicts or
        // RouteProfile in its frame (SaveHold number h; gone after a load = the verdict is not cached); SafeSpotLoop calls SpotVerdictH with its number.
        // UfVerdict reads the cache through SpvPre with mayCheck=false: no plan, no sleep.
        const int kSpvFalse = 0, kSpvTrue = 1, kSpvNone = 2, kSpvRun = 3;
        static bool? SpvOf(int r) { return r == kSpvTrue ? (bool?)true : r == kSpvFalse ? (bool?)false : null; }
        static int SpvPre(SpotVerdicts v, RouteProfile p, Sims3.SimIFace.Vector3 pos, bool mayCheck, bool recheckBad)
        {
            int[] c = PatchCounters();
            VerdictKey key = KeyOf(p, pos);
            bool ok;
            if (p.Ok && v.Cells.TryGetValue(key, out ok) && (ok || !recheckBad)) { c[37]++; return ok ? kSpvTrue : kSpvFalse; }
            c[38]++;
            long now = Sims3.Gameplay.Utilities.SimClock.CurrentTicks;
            if (now != sSpotCheckTick) { sSpotCheckTick = now; sSpotChecks = 0; }
            if (!mayCheck || sSpotChecks >= kMaxSpotChecksPerTick) return kSpvNone;
            sSpotChecks++;
            c[39]++;
            return kSpvRun;
        }
        static int SpvPreH(long h, Sims3.SimIFace.Vector3 pos, bool mayCheck, bool recheckBad)
        {
            SpotHold k = SaveHold.Get<SpotHold>(h);
            return k == null ? kSpvNone : SpvPre(k.V, k.P, pos, mayCheck, recheckBad);
        }
        static bool SpvAsyncWould(Sims3.Gameplay.Actors.Sim sim, ulong task)
        {
            SpotCtx sc;
            return sSpotCtx.TryGetValue(task, out sc) && sc.AsyncOk && SpotAsyncWould(sim);
        }
        static void SpvStore(long h, Sims3.SimIFace.Vector3 pos, bool ok, bool addGood)
        {
            SpotHold k = SaveHold.Get<SpotHold>(h);
            if (k == null) return;
            if (k.P.Ok) k.V.Cells[KeyOf(k.P, pos)] = ok;
            if (ok && addGood && k.P.Ok && k.V.Good.Count < kMaxGoodSpots) k.V.Good.Add(pos);
        }
        static bool? SpotVerdictH(Sims3.Gameplay.Actors.Sim sim, Lot lot, long h, Sims3.SimIFace.Vector3 pos, bool mayCheck, bool recheckBad, bool addGood)
        {
            int r = SpvPreH(h, pos, mayCheck, recheckBad);
            return r == kSpvRun ? SpvRun(sim, lot, h, pos, addGood) : SpvOf(r);
        }
        // watchdog (RouteFixes CheckIdle, G4): the sleeping frame holds only the number. No sleep here: the lot's verdicts and the Sim's profile go
        // into one SpotHold; cached = the verdict cache already answers "routable" for the Sim's spot (profile cacheable).
        static long SpvHoldFor(Sims3.Gameplay.Actors.Sim sim, Lot lot, out bool cached)
        {
            SpotVerdicts v = Verdicts(lot);
            RouteProfile p = ProfileOf(sim);
            bool ok;
            cached = p.Ok && v.Cells.TryGetValue(KeyOf(p, sim.Position), out ok) && ok;
            return SaveHold.Put(new SpotHold(v, p));
        }
        static bool? SpvRun(Sims3.Gameplay.Actors.Sim sim, Lot lot, long h, Sims3.SimIFace.Vector3 pos, bool addGood)
        {
            int[] c = PatchCounters();
            bool ok;
            // spotasync (docs/616): the same check as a watchdog-tagged own-task job, the Sim's task sleeping until READY
            ulong task = Simulator.CurrentTask.Value;
            bool async = SpvAsyncWould(sim, task);
            int t0 = System.Environment.TickCount, starts = 0;
            bool wdA1 = sWdA1Task != 0 && sWdA1Task == task;  // docs/662 §3: the watchdog's A1 check (its refused START may defer)
            if (async) { sSpotAsyncTasks[task] = 0; sSpotDeferred.Remove(task); sSpotCut.Remove(task); }
            else if (wdA1) sSpotDeferred.Remove(task);
            sInOwnCheck = true;
            try { ok = sim.IsPointInLotSafelyRoutable(lot, pos); }
            finally
            {
                sInOwnCheck = false;
                if (async) { sSpotAsyncTasks.TryGetValue(task, out starts); sSpotAsyncTasks.Remove(task); }
            }
            bool deferred = (async || wdA1) && SpotDeferTake(task);
            if (deferred) { c[async ? 3800 : 1948]++; return null; }   // docs/635: no verdict, nothing cached; the caller takes EA's own trip (docs/662 §3: the watchdog retries)
            if (wdA1) WdDeferDone(sim);
            if (async && SpotCutTake(task)) return null;   // docs/635 spotcut: the job was cut, no verdict, nothing cached
            if (async) SpotAsyncDone(sim, lot, pos, ok, starts, unchecked(System.Environment.TickCount - t0));
            SpvStore(h, pos, ok, addGood);
            return ok;
        }

        // Houseboat lots (PLAN fix b2): most of their cost is Sims boarding and leaving through gangways
        // (SimRoutingComponent.CheckAndUpdateForHouseboats, 5-8% in Isla Paradiso), not the boats moving, so trips to a
        // houseboat may be shortcut too, but only while it is docked and not moving.
        static bool HouseboatOk(Lot lot)
        {
            if (!lot.IsHouseboatLot()) return true;
            Sims3.Gameplay.Objects.Island.Houseboat b = lot.GetHouseboat();
            return b != null && b.IsDocked;
        }

        static void PlaceSim(Sims3.Gameplay.Actors.Sim sim, Sims3.SimIFace.Vector3 pos, Sims3.SimIFace.Vector3 fwd)
        {
            sim.SimRoutingComponent.DisableDynamicFootprint();
            sim.SetPosition(pos);
            sim.SetForward(fwd);
        }

        // A townie on its own, on foot, standing, and not near anything the player can see. Shared by the trip shortcuts.
        static bool TownieUnseen(Sims3.Gameplay.Actors.Sim sim, List<Sims3.Gameplay.Actors.Sim> followers) { return TownieUnseen(sim, followers, false); }
        // hiddenOk: a Sim in a Late Night hidden room still counts (only the stuck watchdog's idle timer, which rescues it from there)
        static bool TownieUnseen(Sims3.Gameplay.Actors.Sim sim, List<Sims3.Gameplay.Actors.Sim> followers, bool hiddenOk)
        {
            long t = UcBegin(kUcTownie, sim != null ? sim.ObjectId.Value : 0);  // docs/227 probe
            bool r = TownieUnseenBody(sim, followers, hiddenOk, false);
            UcEnd(kUcTownie, t);
            return r;
        }
        // docs/1024 §1: the same test without the household line, for route choices (no teleport, no faked result)
        static bool TownieUnseenCut(Sims3.Gameplay.Actors.Sim sim)
        {
            long t = UcBegin(kUcTownie, sim != null ? sim.ObjectId.Value : 0);  // docs/227 probe
            bool r = TownieUnseenBody(sim, null, false, true);
            UcEnd(kUcTownie, t);
            return r;
        }
        static bool TownieUnseenBody(Sims3.Gameplay.Actors.Sim sim, List<Sims3.Gameplay.Actors.Sim> followers, bool hiddenOk, bool cut)
        {
            if (!cut && IsPlayerSim(sim)) return false;  // household rule (PlayerSims.cs)
            if (followers != null && followers.Count > 0) return false;
            if (sim.Posture != sim.Standing || sim.IsInRidingPosture || sim.IsInBeingRiddenPosture) return false;
            // docs/267 F2: Late Night hidden rooms too (allowHidden), same EA lookup as the tomb-only one
            if (Sims3.Gameplay.Controllers.TombRoomManager.IsObjectInATombOrHiddenRoom(sim, !hiddenOk)) return false;
            if (ShortcutOn("unseenhouseboatview")) { int hv = UfHbvTownie(sim); if (hv >= 0) return hv == 1; }  // docs/202 §3.10: a Sim on a foreign houseboat is judged where its boat shows
            // docs/227 §6 central table (b >= 0), else on screen / FarFromViewers; camsafe (CamSafe.cs, docs/690) judges both
            // rules there and returns the one in force (camsafe off: the old test, unchanged)
            return CsTownieCamera(sim, UtbBits(sim));
        }

        internal static void SaveHoldLog(string line) { ShortcutLog(line); DiagLine(line); }
        static void ShortcutLog(string line)
        {
            List<object> log = RecentLog();
            if (log.Count >= 40) log.RemoveAt(0);
            log.Add(line);
            if (sDsTrace) DiagLine(line);
        }

        // Every Sim a shortcut moved this session (name -> last move and where it was placed), so a stuck Sim found
        // later can be matched for certain; the 40-line log above only covers the last few seconds.
        static Dictionary<string, object> MovedSims()
        {
            Dictionary<string, object> d = AppDomain.CurrentDomain.GetData("ts3fixes.moved") as Dictionary<string, object>;
            if (d == null) { d = new Dictionary<string, object>(); AppDomain.CurrentDomain.SetData("ts3fixes.moved", d); }
            return d;
        }

        static void PlaceSim(Sims3.Gameplay.Actors.Sim sim, Sims3.SimIFace.Vector3 pos, Sims3.SimIFace.Vector3 fwd, string what)
        {
            TgBackstop(sim, pos, what);   // docs/370 §136: a site the clouded teleport gate missed (must be 0)
            PlaceSim(sim, pos, fwd);
            MovedSims()[sim.FullName] = what + " @" + Math.Round(pos.x, 1) + "," + Math.Round(pos.z, 1) + " " + Sims3.Gameplay.Utilities.SimClock.CurrentTime().ToString();
        }

        // Trips into buildings (PLAN fix b3): work, school, shops, restaurants. An unseen townie heading to an unseen rabbit
        // hole far away is placed at a safe spot by the entrance, then the game's own method runs: it plans only the last
        // few metres and does everything after the walk unchanged (entering animation, success count, followers).
        // Counters: [4] calls, [5] shortcuts, [6] no safe spot. EnterPre is not a hook: RheEnterHook (RhEntry627.cs), the
        // only hook on RouteNearEntranceAndEnterRabbitHole, derives from this class and calls it first (issue #92: one
        // frame less on every rabbit hole entry, docs/130 §11).
        public partial class RabbitHoleHook : Sims3.Gameplay.Abstracts.RabbitHole
        {
            static int[] sCounters;
            public override RabbitHoleTuningClass RabbitHoleTuning { get { return null; } } // never instantiated; required by the base class
            // kRhdPass: the game's method runs next; else its result (rabbitholedirect entered or failed)
            protected int EnterPre(Sims3.Gameplay.Actors.Sim a, IRabbitHoleFollowers inst, BeforeEnteringRabbitHoleDelegate beforeEntering, Route.RouteMetaType routeMetaType)
            {
                if (sCounters == null) sCounters = PatchCounters();
                sCounters[4]++;
                if (ShortcutOn("rabbitholedirect")) { int d = RhDirect(a, inst, beforeEntering, routeMetaType); if (d != kRhdPass) return d; }
                Sims3.Gameplay.Abstracts.RabbitHole proxy = RabbitHoleProxy;
                if (ShortcutOn("rabbithole") && proxy != null && proxy.EnterSlots.Count > 0 && TownieUnseen(a, inst != null ? inst.SimFollowers : null))
                {
                    Lot lot = proxy.LotCurrent;
                    Sims3.SimIFace.Vector3 door = proxy.GetPositionOfSlot(proxy.EnterSlots[0]);
                    bool doorSeen = UcOnScreen(proxy) || !FarFromViewers(door);
                    if (lot != null && !lot.IsWorldLot && a.LotCurrent != lot && (a.Position - door).Length() > kShortcutMinDistance && doorSeen)
                    {
                        // stagedarrival: only the door is in view
                        if (ShortcutOn("stagedarrival")) StageNear(a, door, lot, kStageRabbit, UfPreCore.TripMode(false, false, ShortcutOn("unseenfbtriphold")), false);
                    }
                    else if (lot != null && !lot.IsWorldLot && a.LotCurrent != lot && (a.Position - door).Length() > kShortcutMinDistance)
                    {
                        Sims3.SimIFace.Vector3 pos, fwd;
                        if (SafeSpot(a, lot, door, out pos, out fwd, "rabbithole", true)
                            && (UfPreCore.TripMode(false, false, ShortcutOn("unseenfbtriphold")) != 2 || UfTripHold(a, lot, pos)) && !TgRefuse(a, pos, "building", proxy.CatalogName))  // docs/202 §3.6.4
                        {
                            string from = a.LotCurrent != null ? a.LotCurrent.Name : "street";
                            PlaceSim(a, pos, fwd, "building " + proxy.CatalogName);
                            sCounters[5]++;
                            ShortcutLog(a.FullName + " => " + proxy.CatalogName + " from " + from);
                        }
                        else sCounters[6]++;
                    }
                }
                return kRhdPass;
            }
        }

        // Shared by the lot-trip shortcuts: counts a call in [idx], and if the townie and the lot are both unseen and far
        // apart, places the townie on a safe spot on the lot ([idx+1]) or gives up ([idx+2], no safe spot). Lots with their
        // own arrival code (moving houseboats, apartment shells, resorts, diving lots, the active household's lot) are left alone,
        // and so are townies whose household has pets (the game may add a pet or horse as a follower after the move, which
        // would then start far away).
        // newKind (docs/202 §3.6.4): a trip kind the shortcuts above miss (a mod subclass overriding Run); with D's walk-time hold
        // (UfTripHold, in transit) before the move, as covered kinds get with unseenfbtriphold.
        static bool ShortcutToLot(Sims3.Gameplay.Actors.Sim sim, Lot lot, string name, int idx) { return ShortcutToLot(sim, lot, name, idx, false); }
        static bool ShortcutToLot(Sims3.Gameplay.Actors.Sim sim, Lot lot, string name, int idx, bool newKind)
        {
            int[] c = PatchCounters();
            c[idx]++;
            int mode = UfPreCore.TripMode(newKind, ShortcutOn("unseenfbtrip"), ShortcutOn("unseenfbtriphold"));
            if (mode == 0 || !ShortcutOn(name) || sim == null || lot == null || lot.IsWorldLot || sim.LotCurrent == lot) return false;
            if (!HouseboatOk(lot) || lot.BuildableShells.Length > 0 || lot == Household.ActiveHouseholdLot) return false;
            if (lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort || lot.CommercialLotSubType == CommercialLotSubType.kEP10_Diving) return false;
            if (sim.Household != null && sim.Household.Pets.Count > 0) return false;
            if (!TownieUnseen(sim, null) || (sim.Position - lot.Position).Length() <= kShortcutMinDistance) return false;
            // stagedarrival: only the destination is in view: walk on from the nearest unseen street point (true = staged, so the
            // visit hooks preset no followers, as for a shortcut)
            if (!FarFromViewers(lot.Position)) return ShortcutOn("stagedarrival") && StageNear(sim, lot.EntryPoint(), lot, kStageLot, mode, false);
            Sims3.SimIFace.Vector3 pos, fwd;
            if (!SafeSpot(sim, lot, lot.EntryPoint(), out pos, out fwd, name, true)) { c[idx + 2]++; return false; }
            // spotcheck (default ON): the gate judged the lot's position; the spot itself must be out of view too
            if (ShortcutOn("spotcheck") && !UfGoalUnseen(pos)) { c[2703]++; return false; }
            if (mode == 2 && !UfTripHold(sim, lot, pos)) return false;  // the game's own trip runs (the Sim lost only the hold)
            if (TgRefuse(sim, pos, name, lot.Name)) return false;   // docs/370 136 clouded teleport gate: the game's own trip
            string from = sim.LotCurrent != null ? sim.LotCurrent.Name : "street";
            PlaceSim(sim, pos, fwd, name + " " + lot.Name);
            c[idx + 1]++;
            ShortcutLog(sim.FullName + " => " + lot.Name + " (" + name + " from " + from + ")");
            return true;
        }

        // Walk-style comparer (PLAN fix a): SimRoutingComponent's private WalkStyleComparer.Compare looks both walk styles up
        // in a Dictionary<WalkStyle, int>, and with the default enum comparer each lookup boxes and calls Enum.Equals and
        // GetHashCode: 5% of script time as Enum.Equals alone in Bridgeport (docs/04 F7). The enum is sequential from 0, so
        // an array indexed by value gives the same priorities; a style missing from the table still throws, as before.
        // Always patched (routing may compile Compare before the first world load); the tuning kWalkStyleComparer is read per
        // call, because Apply runs before the tuning loader sets it (docs/124 §17.8): a player's False now runs the game's code.
        public class WalkStyleCompareHook
        {
            static int[] sPrio;
            public int CompareHook(Sims3.Gameplay.Actors.Sim.WalkStyle x, Sims3.Gameplay.Actors.Sim.WalkStyle y)
            {
                if (!Instantiator.kWalkStyleComparer) return CompareOrig(x, y);
                if (sPrio == null) sPrio = WalkStylePriorities();
                int px = (int)x < sPrio.Length ? sPrio[(int)x] : -1, py = (int)y < sPrio.Length ? sPrio[(int)y] : -1;
                if (px < 0 || py < 0) throw new KeyNotFoundException();
                return py - px;
            }
            public int CompareOrig(Sims3.Gameplay.Actors.Sim.WalkStyle x, Sims3.Gameplay.Actors.Sim.WalkStyle y) { return 0; } // receives Compare's original header

            static int[] WalkStylePriorities()
            {
                Sims3.Gameplay.Actors.Sim.WalkStyle[] order = (Sims3.Gameplay.Actors.Sim.WalkStyle[])typeof(Sims3.Gameplay.Actors.SimRoutingComponent)
                    .GetField("kWalkStylePriorities", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                int max = 0;
                foreach (Sims3.Gameplay.Actors.Sim.WalkStyle w in order) max = Math.Max(max, (int)w);
                int[] p = new int[max + 1];
                for (int i = 0; i < p.Length; i++) p[i] = -1;
                for (int i = 0; i < order.Length; i++) p[(int)order[i]] = i; // later duplicates win, as the dictionary's indexer
                return p;
            }
        }

        // Reaction broadcasters (PLAN fix c): every broadcaster (music, fires, smells, ...) pulses about once per second:
        // a spatial query for Sims in its radius plus line-of-sight checks per Sim (ReactionBroadcaster.PulseSims, 7% of
        // script time in Bridgeport). One far from the camera and the active household now pulses about one call in four
        // (staggered by a shared call counter), so an unseen Sim starts or stops reacting a few sim-seconds later; near the
        // player nothing changes. ReactionBroadcaster has no parameterless constructor, so the hook is a plain class.
        // Counters: [22] pulses, [23] skipped.
        public class BroadcasterPulseHook
        {
            static int sCalls;
            public void PulseHook(float pulseRadius, bool fullSimulation)
            {
                Sims3.Gameplay.Autonomy.ReactionBroadcaster b = (Sims3.Gameplay.Autonomy.ReactionBroadcaster)(object)this;
                int[] c = PatchCounters();
                c[22]++;
                Sims3.Gameplay.Interfaces.IGameObject o = b.BroadcastingObject;
                if (DpOn()) DpPulseNote(o);  // dormantprobe (DormantProbe.cs, docs/630)
                // docs/144: per-broadcaster one pulse in kUnseenBroadcastEvery, staggered by the broadcaster, instead of the
                // shared 1-in-4 counter below (which can starve the same broadcasters when their pulses line up with it)
                if (o != null && ShortcutOn("unseenbroadcast"))
                {
                    int key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(b);
                    if (FarFromViewers(o.Position))
                    {
                        long ut = UcBegin(kUcGate, 0);  // docs/227 probe
                        bool run = sBroadcastGate.Unseen(key, Math.Max(1, Instantiator.kUnseenBroadcastEvery));
                        UcEnd(kUcGate, ut);
                        NoteGateClears(c);
                        if (!run) { c[23]++; c[153]++; return; }
                        c[152]++;
                    }
                    else sBroadcastGate.Seen(key);
                    PulseOrig(pulseRadius, fullSimulation);
                    return;
                }
                if (ShortcutOn("broadcast") && o != null && (++sCalls & 3) != 0 && FarFromViewers(o.Position))
                {
                    c[23]++;
                    return;
                }
                PulseOrig(pulseRadius, fullSimulation);
            }
            public void PulseOrig(float pulseRadius, bool fullSimulation) { } // receives ReactionBroadcaster.PulseSims' original header
        }

        // Home visits (VisitLot) and plain lot trips (GoToLot, GoToCommunityLot): same as community visits, the game's
        // Run follows with a short route to the door and its own arrival. Counters: visitlot [10-12], gotolot [13-15],
        // gotocommunity [16-18].
        public class VisitLotHook : VisitLot
        {
            public bool RunHook() { ShortcutToLot(Actor, Target, "visitlot", 10); return RunOrig(); }
            public bool RunOrig() { return false; } // receives VisitLot.Run's original header
        }
        public class GoToLotHook : GoToLot
        {
            public bool RunHook()
            {
                Sims3.Gameplay.Actors.Sim sim = Actor as Sims3.Gameplay.Actors.Sim;
                PlhBefore(sim, Target, Followers, "gotolot");  // docs/656 §8.2 petlonghome (PetLongHome.cs): pets only, off by default
                if (sim != null && (Followers == null || Followers.Count == 0)) ShortcutToLot(sim, Target, "gotolot", 13);
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives GoToLot.Run's original header
        }
        public class GoToCommunityLotHook : GoToCommunityLot
        {
            public bool RunHook() { ShortcutToLot(Actor, Target, "gotocommunity", 16); return RunOrig(); }
            public bool RunOrig() { return false; } // receives GoToCommunityLot.Run's original header
        }

        // Visits to community lots (PLAN fix b3): parks, beaches, venues. An unseen townie going alone to an unseen lot far
        // away is placed at a safe spot on that lot, then VisitCommunityLot.Run runs as usual: its route to the front door
        // is now a few metres, and arrival (success count, "do something after arriving") is the game's own. The follower
        // list is preset empty so the random "bring a pet or housemate" pick, whose followers would start far away, is
        // skipped for that trip. Resorts, diving lots, houseboats and apartment shells keep their own code.
        // Counters: [7] runs, [8] shortcuts, [9] no safe spot.
        public class VisitCommunityLotHook : VisitCommunityLot
        {
            // Released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            public bool RunHook_v035()
            {
                // visitonlot (default ON, townies only; nothing is moved): a townie already standing on the lot it visits arrives
                // without EA's route to the front door. EA's Run routes there anyway (RouteToFrontDoor, then PlanToLotEx); on a lot whose
                // front door cannot be reached from inside every such visit fails, idles and is picked again. Arrive() is the game's own
                // arrival. Household, selected Sims, followers, apartment shells, resorts and diving lots keep EA's Run.
                if (ShortcutOn("visitonlot") && (mFollowers == null || mFollowers.Count == 0) && Actor.LotCurrent == Target && VisitOnLotOk(Actor, Target))
                {
                    PatchCounters()[1293]++;
                    mFollowers = new List<Sims3.Gameplay.Actors.Sim>();
                    return Arrive();
                }
                if (mFollowers == null || mFollowers.Count == 0) PlhBefore(Actor, Target, null, "visit");  // petlongvisit (PetLongHome.cs, docs/656 §4.3)
                if ((mFollowers == null || mFollowers.Count == 0) && ShortcutToLot(Actor, Target, "visit", 7))
                {
                    mFollowers = new List<Sims3.Gameplay.Actors.Sim>();
                    if (ShortcutOn("visitarrive")) return Arrive();
                }
                Sims3.Gameplay.Actors.Sim actor = Actor;
                VwfTrip trip = VisitTripBegin(actor, Target, Autonomous);  // visitcar / visitwalkfinish (UnseenVisitTrip.cs); null when both are off
                try
                {
                    bool r = RunOrig();
                    if (r || trip == null || !trip.Finished || actor.HasBeenDestroyed || actor.LotCurrent != Target) return r;
                    // visitwalkfinish ended the walk on the lot and Run took it as a failed route: Run's own arrival step
                    actor.RemoveExitReason(Sims3.Gameplay.Actors.ExitReason.RouteFailed);
                    if (Autonomous && VwfLooks(this)) Target.MakeSimDoSomethingAfterArrivingAtVenue(Target.GetMetaAutonomyVenueType(), actor);
                    if (!Sims3.Gameplay.Situations.GroupingSituation.DoesGroupingSituationExistForFamily(actor))
                        Sims3.Gameplay.Situations.GroupingSituation.StartGroupingSitatuationWithFollowers(actor, mFollowers ?? new List<Sims3.Gameplay.Actors.Sim>());
                    return true;
                }
                finally { VisitTripEnd(actor, trip); }
            }
            public bool RunHook()
            {
                // visitonlot (default ON, townies only; nothing is moved): a townie already standing on the lot it visits arrives
                // without EA's route to the front door. EA's Run routes there anyway (RouteToFrontDoor, then PlanToLotEx); on a lot whose
                // front door cannot be reached from inside every such visit fails, idles and is picked again. Arrive() is the game's own
                // arrival. Household, selected Sims, followers, apartment shells, resorts and diving lots keep EA's Run.
                if (ShortcutOn("visitonlot") && (mFollowers == null || mFollowers.Count == 0) && Actor.LotCurrent == Target && VisitOnLotOk(Actor, Target))
                {
                    PatchCounters()[1293]++;
                    mFollowers = new List<Sims3.Gameplay.Actors.Sim>();
                    return Arrive();
                }
                if (mFollowers == null || mFollowers.Count == 0) PlhBefore(Actor, Target, null, "visit");  // petlongvisit (PetLongHome.cs, docs/656 §4.3)
                if ((mFollowers == null || mFollowers.Count == 0) && ShortcutToLot(Actor, Target, "visit", 7))
                {
                    mFollowers = new List<Sims3.Gameplay.Actors.Sim>();
                    if (ShortcutOn("visitarrive")) return Arrive();
                }
                Sims3.Gameplay.Actors.Sim actor = Actor;
                // The trip record stays in SaveHold (SaveStackHooks, docs/873): a record of our class in this sleeping frame fails the Sim's save.
                long hold = SaveHold.Put(VisitTripBegin(actor, Target, Autonomous));  // visitcar / visitwalkfinish (UnseenVisitTrip.cs); 0 when both are off
                bool r;
                bool ran = false;
                try { r = RunOrig(); ran = true; }
                finally { if (!ran) VisitTripDone(actor, hold); }
                return VisitTail(actor, hold, r);
            }
            // After RunOrig, never sleeps. A record lost to a load (Get answers null) leaves the game's own answer.
            bool VisitTail(Sims3.Gameplay.Actors.Sim actor, long hold, bool r)
            {
                VwfTrip trip = SaveHold.Get<VwfTrip>(hold);
                try
                {
                    if (r || trip == null || !trip.Finished || actor.HasBeenDestroyed || actor.LotCurrent != Target) return r;
                    // visitwalkfinish ended the walk on the lot and Run took it as a failed route: Run's own arrival step
                    actor.RemoveExitReason(Sims3.Gameplay.Actors.ExitReason.RouteFailed);
                    if (Autonomous && VwfLooks(this)) Target.MakeSimDoSomethingAfterArrivingAtVenue(Target.GetMetaAutonomyVenueType(), actor);
                    if (!Sims3.Gameplay.Situations.GroupingSituation.DoesGroupingSituationExistForFamily(actor))
                        Sims3.Gameplay.Situations.GroupingSituation.StartGroupingSitatuationWithFollowers(actor, mFollowers ?? new List<Sims3.Gameplay.Actors.Sim>());
                    return true;
                }
                finally { VisitTripEnd(actor, trip); SaveHold.Drop(hold); }
            }
            static void VisitTripDone(Sims3.Gameplay.Actors.Sim actor, long hold)
            {
                try { VisitTripEnd(actor, SaveHold.Get<VwfTrip>(hold)); } finally { SaveHold.Drop(hold); }
            }
            static bool VisitOnLotOk(Sims3.Gameplay.Actors.Sim sim, Lot lot)
            {
                if (IsPlayerSim(sim) || sim.Household == null || lot == null || lot.IsWorldLot || lot.BuildableShells.Length > 0 || lot == Household.ActiveHouseholdLot) return false;
                return lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort && lot.CommercialLotSubType != CommercialLotSubType.kEP10_Diving;
            }

            public bool RunOrig() { return false; } // receives VisitCommunityLot.Run's original header

            // visitarrive (default ON; only after the shortcut above placed an unseen townie on the lot): the game's Run then still
            // routed to the front door (RouteToFrontDoor) or planned to the lot (PlanToLotEx), one 110-150 ms plan for a Sim already
            // standing at the lot's entry point. Here the game's Run is followed line by line minus the route: carpool wait, outfits
            // (cocktail venue, own workplace), then its success tail (NumSuccess, "do something after arriving" when autonomous,
            // grouping situation). A Sim carrying a child (EA re-queues it standing first) keeps the game's Run. Resorts and diving
            // lots never get here (ShortcutToLot). Counter [1292] arrivals without a route.
            bool Arrive()
            {
                if (Actor.CarryingChildPosture != null) return RunOrig();
                if (!Sims3.Gameplay.Objects.Vehicles.CarpoolManager.WaitForCarpool(Actor)) return false;
                Sims3.Gameplay.Actors.Sim.SwitchToFormalOutfitIfCocktail(Actor, Target);  // its answer only dresses followers: none here
                Sims3.Gameplay.Careers.Occupation occ = Actor.Occupation;
                if (occ != null && occ.ActiveCareerLotID == Target.LotId && occ.IsAllowedToWork())
                {
                    occ.EnsureSimHasOccupationOutfit();
                    if (Actor.Posture == Actor.Standing) Actor.SwitchToOutfitWithSpin(Sims3.Gameplay.Actors.Sim.ClothesChangeReason.GoingToWork);
                    else
                    {
                        Sims3.SimIFace.CAS.OutfitCategories cat;
                        Actor.GetOutfitForClothingChange(Sims3.Gameplay.Actors.Sim.ClothesChangeReason.GoingToWork, out cat);
                        Actor.OutfitCategoryToUseForRoutingOffLot = cat;
                    }
                }
                PatchCounters()[1292]++;
                NumSuccess++;
                VisitCommunityLot.Definition def = InteractionDefinition as VisitCommunityLot.Definition;
                if (Autonomous && (def == null || def.mLookForAutonomousActionsUponArrival))
                    Target.MakeSimDoSomethingAfterArrivingAtVenue(Target.GetMetaAutonomyVenueType(), Actor);
                if (!Sims3.Gameplay.Situations.GroupingSituation.DoesGroupingSituationExistForFamily(Actor))
                    Sims3.Gameplay.Situations.GroupingSituation.StartGroupingSitatuationWithFollowers(Actor, mFollowers);
                return true;
            }
        }

        // docs/202 §3.6.4 (unseenfbtrip): a mod that installs its own VisitCommunityLot subclass as the game's visit singletons and
        // overrides Run skips VisitCommunityLotHook (LynMods University More Shell Entries: VisitCommunityLotLabLecture runs every
        // community visit in this install, SV ~2.2 / IP ~7.6 ms/s of sync plan samples). Its Run gets the same shortcut with D's
        // walk-time hold, only for instances of the current visit singletons (the mod's follower interactions keep their walk).
        // One stub per patched Run (the stub receives that Run's header); more overriding types than slots: logged, left alone.
        public abstract class VclSubBase : VisitCommunityLot
        {
            protected void Shortcut()
            {
                object d = InteractionDefinition;
                if (!ReferenceEquals(d, VisitCommunityLot.Singleton) && !ReferenceEquals(d, VisitCommunityLot.NoAdditionalActionsSingleton)) return;
                if (mFollowers != null && mFollowers.Count > 0) return;
                // docs/328 §7.5: a mod Run that is EA's for the lots the shortcut takes gets the game's visit shortcut ("visit", counters
                // [7]-[9]) instead of the opt-in unseenfbtrip path (CompatResolveCore.VisitEaShortcut)
                Type t = GetType();
                bool ea = CompatResolveCore.VisitEaShortcut(t.Assembly.GetName().Name, t.FullName, GameUtils.IsUniversityWorld(), ShortcutOn("unseenfbgohere"));
                if (ea ? ShortcutToLot(Actor, Target, "visit", 7) : ShortcutToLot(Actor, Target, "unseenfbtrip", 341, true))
                    mFollowers = new List<Sims3.Gameplay.Actors.Sim>();
            }
        }
        public class VclSubHook0 : VclSubBase { public bool RunHook() { Shortcut(); return RunOrig(); } public bool RunOrig() { return false; } }
        public class VclSubHook1 : VclSubBase { public bool RunHook() { Shortcut(); return RunOrig(); } public bool RunOrig() { return false; } }
        public class VclSubHook2 : VclSubBase { public bool RunHook() { Shortcut(); return RunOrig(); } public bool RunOrig() { return false; } }
        // 3-5 (docs/328 §7.5): GoHere (VisitCommunityLotEx, VisitCommunityLotWithEx) and More Shell Entries (two) in one install take 4
        public class VclSubHook3 : VclSubBase { public bool RunHook() { Shortcut(); return RunOrig(); } public bool RunOrig() { return false; } }
        public class VclSubHook4 : VclSubBase { public bool RunHook() { Shortcut(); return RunOrig(); } public bool RunOrig() { return false; } }
        public class VclSubHook5 : VclSubBase { public bool RunHook() { Shortcut(); return RunOrig(); } public bool RunOrig() { return false; } }
        static readonly Type[] kVclSubHooks = { typeof(VclSubHook0), typeof(VclSubHook1), typeof(VclSubHook2), typeof(VclSubHook3), typeof(VclSubHook4), typeof(VclSubHook5) };
        static readonly List<Type> sVclSubPatched = new List<Type>();
        static readonly List<Type> sVclSubOk = new List<Type>();  // Patch went in (CompatResolve's VisitRun line reports it)

        // at tuning time and again at world load (script mods may load after us); Run must not be compiled yet (Patch checks)
        internal static void ApplyTripSubclasses()
        { // reapply-safe: each subclass once (sVclSubPatched)
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            string ours = typeof(Fixes).Assembly.GetName().Name;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!UfPreCore.TripScanAssembly(a.GetName().Name, ours)) continue;
                Type[] ts;
                try { ts = a.GetTypes(); } catch (Exception) { continue; }
                foreach (Type t in ts)
                {
                    if (t.IsAbstract || !t.IsSubclassOf(typeof(VisitCommunityLot)) || sVclSubPatched.Contains(t) || t.GetMethod("Run", inst, null, Type.EmptyTypes, null) == null) continue;
                    sVclSubPatched.Add(t);
                    int slot = sVclSubPatched.Count - 1;
                    if (slot >= kVclSubHooks.Length) { AppliedLog().Add(t.FullName + ".Run: no unseenfbtrip hook slot, left alone"); continue; }
                    if (Patch(t, "Run", Type.EmptyTypes, kVclSubHooks[slot], "RunHook", "RunOrig")) sVclSubOk.Add(t);
                }
            }
        }

        static List<object> RecentLog()
        {
            List<object> l = AppDomain.CurrentDomain.GetData("ts3fixes.recent") as List<object>;
            if (l == null) { l = new List<object>(); AppDomain.CurrentDomain.SetData("ts3fixes.recent", l); }
            return l;
        }

    }
}
// Order of the two hooks on a save's Write: node tools/harness/run-mutants.ts mods/ts3fixes/src/Fixes.cs --check "node tools/selftest/savestackglue/run.ts"
// mutant: ["saved stacks before saved names","ApplySaveNames();  // before","ApplySaveStacks(); ApplySaveNames();  // before"]
// mutant: ["serializer compiled before saved stacks","ApplySaveStacks();  // savestackmap","ApplyCachedReflection(); ApplySaveStacks();  // savestackmap"]

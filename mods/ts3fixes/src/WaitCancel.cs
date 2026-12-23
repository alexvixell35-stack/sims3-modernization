using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // An order that never started must not clean up after the one that is running, also when both belong to the same Sim (docs/12323).
    // All switches ON by default, read at every call. No tuning value changes. [decompiled]. Counters: would / fixed / errors.
    //
    //   linekeep       [116966-116968] cancelling a waiting order for an object no longer throws the Sim out of the line he is standing in for it
    //   sleepkeep      [116969-116971] cancelling a waiting sleep or nap order no longer marks a sleeping Sim as awake
    //   wfhkeep        [116972-116974] cancelling a second work-from-home order no longer ends the working-from-home mark of the Sim at work
    //   rockkeep       [116975-116977] cancelling a waiting rock or read order no longer removes the moodlet of the Sim who is rocking
    //   swingwatchkeep [116978-116980] cancelling a waiting watch order no longer ends the bonus of the child who is being watched in the baby swing
    //   dollkeep       [116981-116983] cancelling a waiting dollhouse order no longer ends the shared play of the others
    //   doorpetkeep    [116984-116986] cancelling a waiting order to go through a door no longer takes the pass from the pet or Sim on the way
    //   flirtykeep     [116987-116989] cancelling a waiting Be Flirty order no longer ends the running one at the kissing booth
    //   queuekeep      [116990-116992] the same for the oil puddle, snow angel, scarecrow, cat jungle gym, jungle gym, pool table and tablet
    //
    // EA runs Cleanup for every order that leaves the queue. The mark for "never started" is InteractionStartedAt: 0 in a new order, set by
    // StartInteraction before Run, for running orders, transitions and sub-orders alike. It is saved with the order; an order that ran once
    // and waits again counts as started and keeps EA's Cleanup.
    public static partial class Fixes
    {
        const int kWcnLinekeep = 116966, kWcnSleepkeep = 116969, kWcnWfhkeep = 116972, kWcnRockkeep = 116975, kWcnSwingwatchkeep = 116978, kWcnDollkeep = 116981, kWcnDoorpetkeep = 116984, kWcnFlirtykeep = 116987, kWcnQueuekeep = 116990;
        const BindingFlags kWcnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sWcnLocked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kWcnAll);  // null: an order being prepared is not seen, EA's body runs
        static readonly Type sWcnPetSleep = typeof(PetBed).GetNestedType("SleepPet", kWcnAll);
        static readonly Type sWcnAltarSleep = typeof(Altar).GetNestedType("Sleep", kWcnAll);
        static readonly Type sWcnDoll = typeof(DollHouse).GetNestedType("Play", kWcnAll);
        static readonly Type sWcnDoorSide = typeof(CommonDoor).GetNestedType("GoToSideOfDoor", kWcnAll);
        static readonly Type sWcnFlirty = typeof(KissingBooth).GetNestedType("BeFlirty", kWcnAll);
        static readonly Type sWcnOilPuddle = typeof(ServoBotOilPuddle).GetNestedType("CleanUp", kWcnAll);
        static readonly Type sWcnScarecrow = typeof(JungleGym).Assembly.GetType("Sims3.Gameplay.Objects.Environment.Scarecrow+Watch");
        static readonly Type sWcnCatGym = typeof(CatJungleGym).GetNestedType("PlayIn", kWcnAll);
        static readonly Type sWcnGym = typeof(JungleGym).GetNestedType("PlayOn", kWcnAll);
        static readonly Type sWcnPoolPractice = typeof(PoolTable).GetNestedType("PracticeTrickShot", kWcnAll);
        static readonly Type sWcnPoolTrick = typeof(PoolTable).GetNestedType("PerformTrickShot", kWcnAll);
        static readonly Type sWcnPoolTips = typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll);

        static void ApplyWaitCancel()
        {
            Patch(typeof(InteractionInstance), "RemoveFromLine", Type.EmptyTypes, typeof(WcnLineHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(BedSleep), "Cleanup", Type.EmptyTypes, typeof(WcnBedSleepHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(BedNap), "Cleanup", Type.EmptyTypes, typeof(WcnBedNapHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Sims3.Gameplay.Objects.Seating.Nap), "Cleanup", Type.EmptyTypes, typeof(WcnSeatNapHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(SleepAndNapOnObject), "Cleanup", Type.EmptyTypes, typeof(WcnSurfaceNapHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Sims3.Gameplay.ActorSystems.Children.Sleep), "Cleanup", Type.EmptyTypes, typeof(WcnToddlerSleepHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(PetBed).GetNestedType("SleepPet", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnPetSleepHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(FairyHouse.Nap), "Cleanup", Type.EmptyTypes, typeof(WcnFairyNapHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(BedDreamPod.DreamPodSleep), "Cleanup", Type.EmptyTypes, typeof(WcnPodSleepHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Altar).GetNestedType("Sleep", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnAltarSleepHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(Computer.WorkFromHome), "Cleanup", Type.EmptyTypes, typeof(WcnWfhHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(RockingChair.Rock), "Cleanup", Type.EmptyTypes, typeof(WcnRockHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(ReadWhileRocking), "Cleanup", Type.EmptyTypes, typeof(WcnRockReadHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(DollHouse).GetNestedType("Play", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnDollHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(CommonDoor).GetNestedType("GoToSideOfDoor", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnDoorSideHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(GoOutside), "Cleanup", Type.EmptyTypes, typeof(WcnDoorOutHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(KissingBooth).GetNestedType("BeFlirty", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnFlirtyHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(ServoBotOilPuddle).GetNestedType("CleanUp", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnOilPuddleHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(SnowAngel.DestroySnowAngel), "Cleanup", Type.EmptyTypes, typeof(WcnSnowAngelHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(JungleGym).Assembly.GetType("Sims3.Gameplay.Objects.Environment.Scarecrow+Watch"), "Cleanup", Type.EmptyTypes, typeof(WcnScarecrowHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(CatJungleGym).GetNestedType("PlayIn", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnCatGymHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(JungleGym).GetNestedType("PlayOn", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnGymHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(PoolTable).GetNestedType("PracticeTrickShot", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnPoolPracticeHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(PoolTable).GetNestedType("PerformTrickShot", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnPoolTrickHook), "CleanupHook", "CleanupOrig");
            Patch(typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnPoolTipsHook), "CleanupHook", "CleanupOrig");
            // Store content: the assembly or the class may be missing
            try
            {
                sWcnSwingWatch = Type.GetType("Sims3.Store.Objects.BabySwing+WatchChild, Sims3StoreObjects", false);
                if (sWcnSwingWatch != null) Patch(typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnSwingWatchHook), "CleanupHook", "CleanupOrig");
                sWcnTabRead = Type.GetType("Sims3.Store.Objects.Tablet+ReadBookOnTablet, Sims3StoreObjects", false);
                if (sWcnTabRead != null) Patch(typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnTabReadHook), "CleanupHook", "CleanupOrig");
                sWcnTabShop = Type.GetType("Sims3.Store.Objects.Tablet+ShopForBooksOnTablet, Sims3StoreObjects", false);
                if (sWcnTabShop != null) Patch(typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnTabShopHook), "CleanupHook", "CleanupOrig");
                sWcnTabListen = Type.GetType("Sims3.Store.Objects.Tablet+ListenToAudioProgram, Sims3StoreObjects", false);
                if (sWcnTabListen != null) Patch(typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnTabListenHook), "CleanupHook", "CleanupOrig");
                sWcnTabGame = Type.GetType("Sims3.Store.Objects.Tablet+PlayGameOnTablet, Sims3StoreObjects", false);
                if (sWcnTabGame != null) Patch(typeof(PoolTable).GetNestedType("PerformForTips", kWcnAll), "Cleanup", Type.EmptyTypes, typeof(WcnTabGameHook), "CleanupHook", "CleanupOrig");
            }
            catch (Exception e) { AppliedLog().Add("waitcancel: Store classes not hooked: " + e.Message); }
        }

        static Type sWcnSwingWatch;
        static Type sWcnTabRead;
        static Type sWcnTabShop;
        static Type sWcnTabListen;
        static Type sWcnTabGame;

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal static bool WcnNeverStarted(long startedAtTicks) { return startedAtTicks == 0; }

        // Keep the place? The order never started, the Sim stands in this line, and another order of his is at work, so that one took the place.
        internal static bool WcnKeepPlace(bool neverStarted, bool inLine, bool otherAtWork) { return neverStarted && inLine && otherAtWork; }

        // ---- shared --------------------------------------------------------------------------------------------------------

        delegate void WcnVoidFn();

        // Is another order of this Sim running, in its transition, or being prepared (a computer gives the place in line before the order starts)?
        static bool WcnAtWork(InteractionInstance me, Sim a)
        {
            InteractionQueue q = a != null ? a.InteractionQueue : null;
            if (q == null) return false;
            InteractionInstance i = q.GetCurrentInteraction();
            if (i != null && i != me) return true;
            i = q.TransitionInteraction;
            if (i != null && i != me) return true;
            i = q.GetHeadInteraction();
            return i != null && i != me && sWcnLocked != null && (bool)sWcnLocked.GetValue(q);
        }

        // Would EA's body have done visible harm? Only for the counters; the skip does not depend on it.
        static bool WcnHarm(string sw, InteractionInstance i)
        {
            Sim a = i.InstanceActor;
            switch (sw)
            {
                case "sleepkeep": return a != null && a.IsSleeping;
                case "wfhkeep": return a != null && a.OccupationAsCareer != null && a.OccupationAsCareer.WorkingFromHome;
                case "rockkeep": return a != null && a.BuffManager != null && a.BuffManager.HasElement(BuffNames.RockingOut);
                case "doorpetkeep": return WcnAtWork(i, a);
                case "flirtykeep": return i.Target is KissingBooth && ((KissingBooth)i.Target).IsFlirty;
                default: return true;
            }
        }

        // True: the order never started and only the class above the hooked one has cleaned up. hooked is the class whose Cleanup is replaced.
        static bool WcnSkip(object me, Type hooked, string sw, int would)
        {
            WcnVoidFn up;
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                if (!WcnNeverStarted(i.InteractionStartedAt.Ticks)) return false;
                bool harm = WcnHarm(sw, i);
                if (!ShortcutOn(sw)) { if (harm) PatchCounters()[would]++; return false; }
                up = (WcnVoidFn)Bind(typeof(WcnVoidFn), me, hooked.BaseType.GetMethod("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null));
                if (harm) PatchCounters()[would + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; return false; }
            up();  // outside the try: what EA's base Cleanup throws goes where it always went
            return true;
        }

        // ---- linekeep ------------------------------------------------------------------------------------------------------

        static bool WcnKeepLine(object me)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)me;
                if (!WcnNeverStarted(i.InteractionStartedAt.Ticks)) return false;
                Sim a = i.InstanceActor;
                IGameObject t = i.Target;
                if (a == null || t == null || t.SimLine == null || t.IsActorUsingMe(a)) return false;
                List<Sim> line = t.SimLine.SimsInQueue;
                if (!WcnKeepPlace(true, line != null && line.Contains(a), WcnAtWork(i, a))) return false;
                bool on = ShortcutOn("linekeep");
                PatchCounters()[on ? kWcnLinekeep + 1 : kWcnLinekeep]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWcnLinekeep + 2]++; return false; }
        }

        public class WcnLineHook
        {
            public void RemoveHook() { if (!WcnKeepLine(this)) RemoveOrig(); }
            public void RemoveOrig() { }
        }

        // ---- the class list ------------------------------------------------------------------------------------------------

        public class WcnBedSleepHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(BedSleep), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnBedNapHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(BedNap), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnSeatNapHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(Sims3.Gameplay.Objects.Seating.Nap), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnSurfaceNapHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(SleepAndNapOnObject), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnToddlerSleepHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(Sims3.Gameplay.ActorSystems.Children.Sleep), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnPetSleepHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnPetSleep, "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnFairyNapHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(FairyHouse.Nap), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnPodSleepHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(BedDreamPod.DreamPodSleep), "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnAltarSleepHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnAltarSleep, "sleepkeep", kWcnSleepkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnWfhHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(Computer.WorkFromHome), "wfhkeep", kWcnWfhkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnRockHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(RockingChair.Rock), "rockkeep", kWcnRockkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnRockReadHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(ReadWhileRocking), "rockkeep", kWcnRockkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnDollHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnDoll, "dollkeep", kWcnDollkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnDoorSideHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnDoorSide, "doorpetkeep", kWcnDoorpetkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnDoorOutHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(GoOutside), "doorpetkeep", kWcnDoorpetkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnFlirtyHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnFlirty, "flirtykeep", kWcnFlirtykeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnOilPuddleHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnOilPuddle, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnSnowAngelHook
        {
            public void CleanupHook() { if (!WcnSkip(this, typeof(SnowAngel.DestroySnowAngel), "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnScarecrowHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnScarecrow, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnCatGymHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnCatGym, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnGymHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnGym, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnPoolPracticeHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnPoolPractice, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnPoolTrickHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnPoolTrick, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnPoolTipsHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnPoolTips, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnSwingWatchHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnSwingWatch, "swingwatchkeep", kWcnSwingwatchkeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnTabReadHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnTabRead, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnTabShopHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnTabShop, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnTabListenHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnTabListen, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
        public class WcnTabGameHook
        {
            public void CleanupHook() { if (!WcnSkip(this, sWcnTabGame, "queuekeep", kWcnQueuekeep)) CleanupOrig(); }
            public void CleanupOrig() { }
        }
    }
}

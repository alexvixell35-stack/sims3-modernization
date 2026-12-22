using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Hidden islands and treasure chests (docs/8302). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   islandresortevent  [70060-70062] the Grand Explorer wish sees the resort island, islands bought back, and old saves
    //   islandfogfade      [70063-70065] the fog of the last hidden island fades like the others
    //   chestmapfrag       [70066-70068] a map fragment from a chest counts for the map fragment wishes
    //   chestrefill        [70069-70071] chests refill when another household is played, not when the same one is selected again
    public static partial class Fixes
    {
        const int kIslWish = 70060, kIslFog = 70063, kIslFrag = 70066, kIslChest = 70069;
        const uint kIslGrandExplorer = 256311295u;  // "*Own all Hidden Islands" in the wish data
        const BindingFlags kIslAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). IslDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool IslTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void IslDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool IslHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sIslType = typeof(UnchartedIslandMarker).GetField("mDiscoveryType", kIslAll), sIslEffect = typeof(UnchartedIslandMarker).GetField("mEffect", kIslAll), sIslNow = typeof(PlumbBob).GetField("sCurrentNonNullHousehold", kIslAll);
        static readonly FieldInfo sIslOwner = typeof(RealEstateManager).GetField("mOwningHousehold", kIslAll);

        static void ApplyIslandFixes()
        {
            if (ShortcutOn("islandresortevent") && IslHave("islandresortevent", sIslOwner, "RealEstateManager.mOwningHousehold"))
            {
                Patch(typeof(UnchartedIslandMarker), "DiscoverByType", new Type[] { typeof(Household), typeof(UnchartedIslandMarker.DiscoveryType) }, typeof(IslWishHook), "FindHook", "FindOrig");
                Patch(typeof(RealEstateManager), "AddToProperties", new Type[] { typeof(PropertyData) }, typeof(IslBuyHook), "AddHook", "AddOrig");
                World.OnWorldLoadFinishedEventHandler -= IslWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += IslWorldLoaded;
            }
            if (ShortcutOn("islandfogfade") && IslHave("islandfogfade", sIslType, "UnchartedIslandMarker.mDiscoveryType") && IslHave("islandfogfade", sIslEffect, "UnchartedIslandMarker.mEffect"))
                Patch(typeof(UnchartedIslandMarker), "CheckIfAllMarkersDiscovered", Type.EmptyTypes, typeof(IslFogHook), "CheckHook", "CheckOrig");
            if (ShortcutOn("chestmapfrag"))
            {
                Patch(typeof(TreasureChestEP10Data), "TryAddTreasureToSim", new Type[] { typeof(Sim), typeof(TreasureChestEP10) }, typeof(IslTreasureHook), "GiveHook", "GiveOrig");
                Patch(typeof(IslandMapFragment), "GrantSimFragment", new Type[] { typeof(Sim) }, typeof(IslFragHook), "GrantHook", "GrantOrig");
            }
            if (ShortcutOn("chestrefill") && IslHave("chestrefill", sIslNow, "PlumbBob.sCurrentNonNullHousehold"))
                Patch(typeof(TreasureChestEP10), "OnHouseholdChanged", new Type[] { typeof(Event) }, typeof(IslChestHook), "ChangedHook", "ChangedOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The last island: does this marker still fade out (its effect is there and its lot is already discovered)?
        internal static bool IslFades(bool undiscovered, bool hasEffect, bool lotDiscovered) { return !undiscovered && hasEffect && lotDiscovered; }

        // Does the household event mean that another household is played now?
        internal static bool IslSame(object before, object now) { return before != null && before == now; }

        // Is the wish to be tested again? Only a promised, open Grand Explorer wish.
        internal static bool IslTest(uint wish, bool had, bool promised, bool complete) { return wish == kIslGrandExplorer && !had && promised && !complete; }

        // ---- islandresortevent ----------------------------------------------------------------------------------------------

        static Sim IslOne(Household h)
        {
            Sim s = PlumbBob.SelectedActor;
            if (s != null && s.Household == h) return s;
            foreach (Sim m in h.AllActors) if (m != null && !m.HasBeenDestroyed && m.SimDescription.YoungAdultOrAbove && m.IsHuman) return m;
            foreach (Sim m in h.AllActors) if (m != null && !m.HasBeenDestroyed) return m;
            return null;
        }

        public class IslWishHook
        {
            public static bool FindHook(Household household, UnchartedIslandMarker.DiscoveryType type)
            {
                bool r = FindOrig(household, type);
                try
                {
                    Sim s = r ? IslOne(household) : null;
                    if (s == null || !IslTry("islandresortevent", kIslWish)) return r;
                    EventTracker.SendEvent(new GuidEvent<UnchartedIslandMarker.DiscoveryType>(EventTypeId.kDiscoveredUnchartedIsland, s, type));  // as the overload for one Sim
                    IslDone(true, kIslWish);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIslWish + 2]++; }
                return r;
            }
            public static bool FindOrig(Household household, UnchartedIslandMarker.DiscoveryType type) { return false; }
        }

        // EA's own completion of a wish that turns out to be fulfilled when it is set (DreamsAndPromisesManager.TryAddLifetimeWish).
        static void IslAgain(Household h)
        {
            if (h == null) return;
            foreach (Sim s in new List<Sim>(h.AllActors))
            {
                if (s == null || s.HasBeenDestroyed || s.DreamsAndPromisesManager == null) continue;
                ActiveDreamNode n = s.DreamsAndPromisesManager.LifetimeWishNode;
                if (n == null || n.NodeInstance == null || n.NodeInstance.PrimitiveId != kIslGrandExplorer || !IslTest(s.SimDescription.LifetimeWish, s.SimDescription.HasCompletedLifetimeWish, n.IsPromised, n.IsComplete)) continue;
                if (n.RunCheckFunction() != ActiveNodeBase.CheckResult.kMajorDreamComplete || !IslTry("islandresortevent", kIslWish)) continue;
                n.RemoveListenerFromTracker();
                n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral);
                s.DreamsAndPromisesManager.SetToUpdate(true, false);
                IslDone(n.IsComplete, kIslWish);
            }
        }

        public class IslBuyHook
        {
            public void AddHook(PropertyData data)
            {
                AddOrig(data);
                try { IslAgain(sIslOwner.GetValue(this) as Household); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIslWish + 2]++; }
            }
            public void AddOrig(PropertyData data) { }
        }

        static void IslWorldLoaded(object sender, EventArgs e)
        {
            Simulator.AddObject(new LoopTask(delegate
            {
                try { IslAgain(Household.ActiveHousehold); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIslWish + 2]++; }
            }));
        }

        // ---- islandfogfade --------------------------------------------------------------------------------------------------

        static bool IslFound(UnchartedIslandMarker m)
        {
            if (m.LotCurrent == null || UnchartedIslandMarker.DiscoveredLotAndTypePairs == null) return false;
            foreach (Pair<ulong, UnchartedIslandMarker.DiscoveryType> p in UnchartedIslandMarker.DiscoveredLotAndTypePairs) if (p.First == m.LotCurrent.LotId) return true;
            return false;
        }

        public class IslFogHook
        {
            public static void CheckHook()
            {
                try
                {
                    UnchartedIslandMarker[] all = Sims3.Gameplay.Queries.GetObjects<UnchartedIslandMarker>();
                    List<UnchartedIslandMarker> fading = new List<UnchartedIslandMarker>();
                    foreach (UnchartedIslandMarker m in all)
                    {
                        bool open = (UnchartedIslandMarker.DiscoveryType)sIslType.GetValue(m) != UnchartedIslandMarker.DiscoveryType.None;
                        if (open) { fading.Clear(); break; }  // not the last one: EA does nothing
                        if (IslFades(open, sIslEffect.GetValue(m) != null, IslFound(m))) fading.Add(m);
                    }
                    if (fading.Count > 0 && IslTry("islandfogfade", kIslFog))
                    {
                        foreach (UnchartedIslandMarker m in all) if (!fading.Contains(m)) m.Destroy();
                        IslDone(!fading[0].HasBeenDestroyed, kIslFog);
                        return;  // the fading ones destroy themselves at the end of EA's fade
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIslFog + 2]++; }
                CheckOrig();
            }
            public static void CheckOrig() { }
        }

        // ---- chestmapfrag -----------------------------------------------------------------------------------------------------

        static bool sIslChestGives;  // the next fragment comes from a chest; a bottle in the same chest sends its own event

        public class IslTreasureHook
        {
            public void GiveHook(Sim actor, TreasureChestEP10 chest)
            {
                sIslChestGives = ((TreasureChestEP10Data)(object)this).GiveMapFragment;
                try { GiveOrig(actor, chest); }
                finally { sIslChestGives = false; }
            }
            public void GiveOrig(Sim actor, TreasureChestEP10 chest) { }
        }

        public class IslFragHook
        {
            public static IGameObject GrantHook(Sim s)
            {
                bool chest = sIslChestGives;
                sIslChestGives = false;
                IGameObject r = GrantOrig(s);
                try
                {
                    if (!chest || r == null || !IslTry("chestmapfrag", kIslFrag)) return r;
                    if (r.HasBeenDestroyed) r = null;  // no room: the chest does not list it as found
                    else EventTracker.SendEvent(EventTypeId.kFoundMapFrag, s);
                    IslDone(true, kIslFrag);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIslFrag + 2]++; }
                return r;
            }
            public static IGameObject GrantOrig(Sim s) { return null; }
        }

        // ---- chestrefill ------------------------------------------------------------------------------------------------------

        public class IslChestHook
        {
            public static ListenerAction ChangedHook(Event e)
            {
                try
                {
                    // PlumbBob sends the event before it stores the new household, so this is the one played until now
                    HouseholdUpdateEvent h = e as HouseholdUpdateEvent;
                    if (h != null && IslSame(sIslNow.GetValue(null), h.Household) && IslTry("chestrefill", kIslChest))
                    {
                        IslDone(true, kIslChest);
                        return ListenerAction.Keep;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIslChest + 2]++; }
                return ChangedOrig(e);
            }
            public static ListenerAction ChangedOrig(Event e) { return ListenerAction.Keep; }
        }
    }
}

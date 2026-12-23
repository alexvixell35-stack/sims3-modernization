using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Lists of EA that a later pack did not extend, and one test of the wrong vehicle (docs/12227). Four switches, all ON by default.
    // No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   occultbabypool  [114350-114352] the "Magic in the Air" draw holds only life states a baby can have
    //   joblotep5       [114353-114355] the Pets copies of the fire station and the salon are known as job lots
    //   prefbikegroup   [114356-114358] a preferred bike or broom is not handed out when the caller said no bikes
    //   swimwearplaces  [114359-114361] swimwear is fine on diving lots, at ports and on houseboats
    public static partial class Fixes
    {
        const int kXpkBaby = 114350, kXpkJob = 114353, kXpkBike = 114356, kXpkSwim = 114359;
        const BindingFlags kXpkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). XpkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool XpkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void XpkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool XpkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sXpkOutfit = typeof(Sim).GetField("mVisibleOutfitInfo", kXpkAll), sXpkPending = typeof(Sim).GetField("mPendingOutfitInfo", kXpkAll),
            sXpkBad = typeof(Sim).GetField("mIsDressedInappropriately", kXpkAll), sXpkCaster = typeof(Sim).GetField("mClothingReactionBroadcaster", kXpkAll);

        static void ApplyCrossPack()
        {
            if (ShortcutOn("occultbabypool"))
                Patch(typeof(Pregnancy), "GetAllowedOccultsForRandomOccultMutation", new Type[0], typeof(XpkPoolHook), "PoolHook", "PoolOrig");
            if (ShortcutOn("joblotep5"))
                Patch(typeof(Occupation), "IsLotAnActiveCareerLocation", new Type[] { typeof(Lot) }, typeof(XpkLotHook), "LotHook", "LotOrig");
            if (ShortcutOn("prefbikegroup"))
                Patch(typeof(Sim), "GetOwnedAndUsableVehicle", new Type[] { typeof(Lot), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(XpkRideHook), "RideHook", "RideOrig");
            if (ShortcutOn("swimwearplaces") && XpkHave("swimwearplaces", sXpkOutfit, "Sim.mVisibleOutfitInfo") && XpkHave("swimwearplaces", sXpkPending, "Sim.mPendingOutfitInfo")
                && XpkHave("swimwearplaces", sXpkBad, "Sim.mIsDressedInappropriately") && XpkHave("swimwearplaces", sXpkCaster, "Sim.mClothingReactionBroadcaster"))
                Patch(typeof(Sim), "ConsiderStartingClothingReactionBroadcaster", new Type[0], typeof(XpkSwimHook), "SwimHook", "SwimOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Entries of the draw that no baby can have: None is no occult at all, EA's AddOccultType has no class for Ghost, a robot has to be
        // an adult, and a time traveler is one person with his own traits who never ages.
        internal static bool XpkNoBaby(OccultTypes t) { return t == OccultTypes.None || t == OccultTypes.Ghost || t == OccultTypes.Robot || t == OccultTypes.TimeTraveler; }

        internal static bool XpkJobLot(CommercialLotSubType t) { return t == CommercialLotSubType.kEP5_FireStation || t == CommercialLotSubType.kEP5_Salon; }

        // EA's answer is the preferred vehicle although it is a bike or broom and none was asked for. A vehicle of the running action or a
        // reserved one was chosen for this trip and stays.
        internal static bool XpkWrongRide(bool bikesAllowed, bool isBikeOrBroom, bool isPreferred, bool isReserved) { return !bikesAllowed && isBikeOrBroom && isPreferred && !isReserved; }

        internal static bool XpkSwimFine(bool diving, bool port, bool houseboat) { return diving || port || houseboat; }

        // ---- occultbabypool ----------------------------------------------------------------------------------------------

        public class XpkPoolHook
        {
            public static List<OccultTypes> PoolHook()
            {
                List<OccultTypes> l = PoolOrig();
                try
                {
                    if (l != null && l.Exists(XpkNoBaby) && XpkTry("occultbabypool", kXpkBaby))
                    {
                        l.RemoveAll(XpkNoBaby);
                        XpkDone(!l.Exists(XpkNoBaby), kXpkBaby);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kXpkBaby + 2]++; }
                return l;
            }
            public static List<OccultTypes> PoolOrig() { return null; }
        }

        // ---- joblotep5 ---------------------------------------------------------------------------------------------------

        public class XpkLotHook
        {
            public static bool LotHook(Lot l)
            {
                bool r = LotOrig(l);
                if (r || l == null || !XpkJobLot(l.CommercialLotSubType) || !XpkTry("joblotep5", kXpkJob)) return r;
                XpkDone(true, kXpkJob);
                return true;
            }
            public static bool LotOrig(Lot l) { return false; }
        }

        // ---- prefbikegroup -----------------------------------------------------------------------------------------------

        public class XpkRideHook
        {
            public Vehicle RideHook(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO)
            {
                Vehicle v = RideOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO);
                if (bAllowBikes || v == null) return v;
                Sim s = (Sim)(object)this;
                IOwnableVehicle p = null;
                try
                {
                    p = v as IOwnableVehicle;
                    if (p == null || !XpkWrongRide(bAllowBikes, v is Bicycle || v is MagicBroom, p == s.GetPreferredVehicle(), v == s.GetReservedVehicle())
                        || XpkInAction(s, v) || !XpkTry("prefbikegroup", kXpkBike)) return v;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kXpkBike + 2]++; }
                if (p == null) return v;
                // EA's own search once more, for this call without the preference: the next choices are EA's, and each of them asks for bikes.
                if (bAddPending) p.PendingUse = false;
                s.SetPreferredVehicle(null);
                try { v = RideOrig(lot, bAddPending, bAllowBikes, bIgnoreCanDrive, bAllowUFO); }
                finally { s.SetPreferredVehicle(p); }
                XpkDone(v != p, kXpkBike);
                return v;
            }
            public Vehicle RideOrig(Lot lot, bool bAddPending, bool bAllowBikes, bool bIgnoreCanDrive, bool bAllowUFO) { return null; }
        }

        // Is the vehicle the target of what the Sim is doing now (a car the player picked)?
        static bool XpkInAction(Sim s, Vehicle v)
        {
            Sim.ISelectVehicleInteraction i = s.CurrentInteraction as Sim.ISelectVehicleInteraction;  // EA's own first question in this search
            return i != null && i.SelectedVehicle == v;
        }

        // ---- swimwearplaces ----------------------------------------------------------------------------------------------

        // Swimwear on one of the three places, where the pool and beach test would call the Sim badly dressed.
        static bool XpkSwimHere(Sim s)
        {
            Lot l = s.LotCurrent;
            if (l == null || !XpkSwimFine(l.IsDivingLot, l.IsPortLot(), l.IsHouseboatLot()) || s.SimDescription == null || s.SimDescription.ToddlerOrBelow) return false;
            if (((Sim.OutfitInfo)sXpkOutfit.GetValue(s)).Category != OutfitCategories.Swimwear || ((Sim.OutfitInfo)sXpkPending.GetValue(s)).RevealingScore != 0) return false;
            if (l.CountObjects<Sims3.Gameplay.Pools.Pool>() != 0) return false;
            // a party with another dress code: EA's answer stands
            foreach (Situation t in s.Autonomy.SituationComponent.Situations)
            {
                Party p = t as Party;
                if (p != null && p.Started && p.IsClothingStyleInappropriate(s, OutfitCategories.Swimwear)) return false;
            }
            return true;
        }

        public class XpkSwimHook
        {
            public void SwimHook()
            {
                try
                {
                    Sim s = (Sim)(object)this;
                    if (XpkSwimHere(s) && XpkTry("swimwearplaces", kXpkSwim))
                    {
                        // EA's end of the method for a Sim who is dressed well
                        sXpkBad.SetValue(s, false);
                        ReactionBroadcaster b = (ReactionBroadcaster)sXpkCaster.GetValue(s);
                        if (b != null)
                        {
                            b.Dispose();
                            sXpkCaster.SetValue(s, null);
                        }
                        XpkDone(true, kXpkSwim);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kXpkSwim + 2]++; }
                SwimOrig();
            }
            public void SwimOrig() { }
        }
    }
}

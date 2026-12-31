using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of SecondHomeValue.cs and ResortPayout.cs (docs/12659).
    // secondhomevalue: buy = an empty house of the town becomes the family's second home at today's price, by EA's own constructor and without taking money, and a
    // stereo is put there. force = EA's end of a build visit, EA's fix-up after a load, then the stereo is taken away and EA's move-away sum and sale run, all in one step; money, house and stereo are put back.
    // resortpayout: a venue alone in the family's list, then behind a resort whose lot is not in this world, each with EA's Monday payout. Forced: both properties
    // are made for the length of the call, and the missing lot is a made-up number instead of a journey.
    public static partial class Fixes
    {
        delegate void ShvVoid();
        delegate string ShvForce(Sim me, string what);

        static readonly FieldInfo sShvList = typeof(RealEstateManager).GetField("mAllProperties", kInstAll), sShvStored = typeof(PropertyData).GetField("mStoredValue", kInstAll),
            sShvType = typeof(PropertyData).GetField("mPropertyType", kInstAll), sShvLot = typeof(PropertyData.Venue).GetField("mLotId", kInstAll),
            sShvLevel = typeof(PropertyData.Venue).GetField("mVenueLevel", kInstAll);

        static PropertyData sShvHome;
        static GameObject sShvStereo;
        static int sShvPrice;

        static object ShvCheck(string sw, string what, int slot, ShvForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null || me.Household.RealEstateManager == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me, what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static List<PropertyData> ShvList(Sim me) { return (List<PropertyData>)sShvList.GetValue(me.Household.RealEstateManager); }

        static void ShvStatic(string method) { ((ShvVoid)Delegate.CreateDelegate(typeof(ShvVoid), typeof(RealEstateManager).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)))(); }

        static void ShvClean(Sim me)
        {
            if (sShvHome != null) { ShvList(me).Remove(sShvHome); GC.SuppressFinalize(sShvHome); }
            if (sShvStereo != null && !sShvStereo.HasBeenDestroyed) sShvStereo.Destroy();
            sShvHome = null;
            sShvStereo = null;
        }

        static string ShvBuy(Sim me)
        {
            ShvClean(me);
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RealEstateData.IsPurchaseablePrivateLot(l) || l.IsApartmentLot || l.Cost < 1000) continue;
                bool owned = false;
                foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds()) if (p.LotId == l.LotId) owned = true;
                if (owned) continue;
                l.UpdateCachedValues();
                sShvPrice = l.Cost;
                sShvHome = new PropertyData.PrivateLot(l, me.Household.RealEstateManager);
                ShvList(me).Add(sShvHome);
                sShvStereo = GlobalFunctions.CreateObjectOutOfWorld("StereoCheapContemporary") as GameObject;
                if (sShvStereo != null) { sShvStereo.SetPosition(l.Position); sShvStereo.AddToWorld(); }
                return "second home bought for " + sShvPrice + ", stereo there: " + (sShvStereo != null);
            }
            return "no empty house for sale in this town";
        }

        static string ShvForceRun(Sim me, string what)
        {
            if (what == "buy") return ShvBuy(me);
            Lot lot = sShvHome == null ? null : LotManager.GetLot(sShvHome.LotId);
            if (lot == null || !ShvList(me).Contains(sShvHome)) return "no second home, buy comes first; verdict: SETUP";
            Lot building = LotManager.sActiveBuildBuyLot;
            ResidentialLotSubType kind = lot.ResidentialLotSubType;
            bool armed = sBbExitArmed;
            int before = me.Household.FamilyFunds, worth, bare, visit, load, move, paid;
            string forced = "";
            try
            {
                lot.UpdateCachedValues();  // LotManager.ExitBuildBuyMode does this just before
                worth = lot.Cost;
                if (worth == sShvPrice) { sShvPrice = worth - 500; sShvStored.SetValue(sShvHome, sShvPrice); forced = " (price lowered by the test)"; }
                LotManager.sActiveBuildBuyLot = lot;
                RealEstateManager.OnExitBuildBuy();
                LotManager.sActiveBuildBuyLot = building;
                visit = sShvHome.StoredValue;
                sShvStored.SetValue(sShvHome, sShvPrice);
                ShvStatic("FixupRealEstate");
                load = sShvHome.StoredValue;
                // Live mode: the stereo goes out of the house after the build visit.
                Vector3 place = lot.Position;
                if (sShvStereo != null) sShvStereo.SetPosition(Vector3.OutOfWorld);
                lot.UpdateCachedCost();
                bare = lot.Cost;
                if (sShvStereo != null) sShvStereo.SetPosition(place);
                lot.UpdateCachedCost();  // the old number again: the fix has to look for itself
                if (sShvStereo != null) sShvStereo.SetPosition(Vector3.OutOfWorld);
                int last = visit;
                if (bare >= worth && visit == worth) { last = bare + 500; forced += " (500 taken out by the test)"; }
                sShvStored.SetValue(sShvHome, last);
                move = new MovingWorldsModel(me).GetRealEstateWorth();
                foreach (PropertyData p in ShvList(me)) if (p != sShvHome) move -= p.TotalValue;
                sShvStored.SetValue(sShvHome, last);
                me.Household.RealEstateManager.SellProperty(sShvHome, false);
                paid = me.Household.FamilyFunds - before;
            }
            finally
            {
                LotManager.sActiveBuildBuyLot = building;
                sBbExitArmed = armed;
                me.Household.ModifyFamilyFunds(before - me.Household.FamilyFunds);
                lot.ResidentialLotSubType = kind;
                ShvClean(me);
            }
            bool old = visit == sShvPrice && load == sShvPrice && move == sShvPrice && paid == sShvPrice, now = visit == worth && load == worth && move == bare && paid == bare;
            return "bought for " + sShvPrice + forced + ", worth " + worth + " now; value after a build visit " + visit + ", after a load " + load + "; without the stereo " + bare + ": moving away counts " + move
                + ", sold for " + paid + "; verdict: " + (old ? "BROKEN" : now ? "FIXED" : "WRONG");
        }

        public static object SecondHomeValueCheck(string what) { return ShvCheck("secondhomevalue", what, kShv, ShvForceRun); }

        // EA's Monday payout for this family with these properties; what the venue got. error: what ended the payout.
        static int RpoPay(List<PropertyData> list, PropertyData.Venue venue, PropertyData.Venue resort, out string error)
        {
            error = "nothing";
            venue.CurrentCollectibleFunds = 0;
            if (resort != null) list.Add(resort);
            list.Add(venue);
            try { ShvStatic("AlarmCallback"); }
            catch (ResetException) { throw; }
            catch (Exception ex) { error = ex.GetType().Name; }
            finally
            {
                list.Remove(venue);
                if (resort != null) list.Remove(resort);
            }
            return venue.CurrentCollectibleFunds;
        }

        static string RpoForce(Sim me, string what)
        {
            RealEstateManager rem = me.Household.RealEstateManager;
            PropertyData.Venue venue = null, resort = null;
            int income = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RealEstateData.IsPurchaseableVenue(l) || l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort) continue;
                venue = new PropertyData.Venue(l, rem);
                sShvLevel.SetValue(venue, RealEstateVenueLevels.Level3);
                income = RealEstateData.GetVenueWeeklyPayout(venue);
                if (income <= 0) continue;
                resort = new PropertyData.Venue(l, rem);
                break;
            }
            if (resort == null) return "no venue with a weekly income in this town; verdict: SETUP";
            ulong gone = 1234567;
            while (LotManager.GetLot(gone) != null) gone++;
            sShvType.SetValue(resort, RealEstatePropertyType.Resort);
            sShvLot.SetValue(resort, gone);
            // The payout goes to every family of the town: theirs is put back.
            List<PropertyData> all = RealEstateManager.AllPropertiesFromAllHouseholds();
            int[] had = new int[all.Count];
            for (int i = 0; i < had.Length; i++) had[i] = all[i].CurrentCollectibleFunds;
            int alone, behind;
            string error, none;
            try
            {
                alone = RpoPay(ShvList(me), venue, null, out none);
                behind = RpoPay(ShvList(me), venue, resort, out error);
            }
            finally { for (int i = 0; i < had.Length; i++) all[i].CurrentCollectibleFunds = had[i]; }
            return "weekly income " + income + ": paid " + alone + " with the venue alone, " + behind + " behind a resort in another world; ended by " + error
                + "; verdict: " + (alone != income || none != "nothing" ? "SETUP" : behind == 0 && error != "nothing" ? "BROKEN" : behind == income && error == "nothing" ? "FIXED" : "WRONG");
        }

        public static object ResortPayoutCheck(string what) { return ShvCheck("resortpayout", what, kRpo, RpoForce); }
    }
}

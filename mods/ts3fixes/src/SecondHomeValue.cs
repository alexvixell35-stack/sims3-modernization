using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // secondhomevalue (docs/12659), ON by default (EA bug). No tuning change; what a save keeps is EA's own number.
    // A property is sold for its stored value. RealEstateManager.OnExitBuildBuy brings that up to date after a build visit for holiday homes, resorts and venues,
    // but leaves out the kind PrivateLot (a second home in the home town), which has the same OnExitBuildBuy of its own. Such a home sells for the price of the day
    // it was bought: what was built in is lost, furniture sold out of it before is paid twice. Here EA's method is called for it too.
    // The family can take things out of a second home in live mode, so what it is worth is looked at again when the money is paid (a sale, or a move to another
    // town): the value only goes down there. Up it goes by a build visit alone, or an instrument put down for a moment would be paid for.
    // Older saves: Lot.Cost is the worth at the end of the last build visit and is saved, so the value is put right after a load as well.
    public static partial class Fixes
    {
        const int kShv = 121400;  // values out of date (off) / brought up to date (on) / errors

        static void ApplySecondHomeValue()
        {
            // The build visit itself: RealEstateManager.OnExitBuildBuy is hooked by speedlockowner (GameSpeed78.cs BbLockHook.ExitArmHook), which calls ShvBuildVisit.
            Patch(typeof(RealEstateManager), "FixupRealEstate", Type.EmptyTypes, typeof(ShvHook), "FixupHook", "FixupOrig");
            // secondorders (SecondOrders.cs, in a pull request of its own) hooks SellProperty too: two hooks of two classes stack, and neither depends on the order.
            Patch(typeof(RealEstateManager), "SellProperty", new Type[] { typeof(IPropertyData), typeof(bool) }, typeof(ShvSaleHook), "SellHook", "SellOrig");
            Patch(typeof(MovingWorldsModel), "GetRealEstateWorth", Type.EmptyTypes, typeof(ShvMoveHook), "WorthHook", "WorthOrig");
            Patch(typeof(Bin), "ExportHousehold", new Type[] { typeof(Household), typeof(bool), typeof(bool) }, typeof(ShvPackHook), "PackHook", "PackOrig");
        }

        static void ShvBuildVisit(bool on) { if (LotManager.sActiveBuildBuyLot != null) ShvUpdate(LotManager.sActiveBuildBuyLot, on); }

        // only: this lot; null = every second home of this world.
        static void ShvUpdate(Lot only, bool on)
        {
            int[] c = PatchCounters();
            try
            {
                WorldName world = GameUtils.GetCurrentWorld();
                foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds())
                {
                    if (p.PropertyType != RealEstatePropertyType.PrivateLot || p.World != world || (only != null && p.LotId != only.LotId)) continue;
                    Lot lot = only ?? LotManager.GetLot(p.LotId);
                    // A family living there is paid for the lot when it moves out.
                    if (lot == null || lot.Household != null || lot.Cost < 0 || lot.Cost == p.StoredValue) continue;
                    if (lot.Cost > p.StoredValue && ShvShared(p)) continue;
                    if (!on) { c[kShv]++; continue; }
                    p.OnExitBuildBuy(lot);
                    c[kShv + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kShv + 2]++; }
        }

        // The game lets two families buy the same empty house. Its worth may go up for neither of them, or what one built in would be paid out twice.
        static bool ShvShared(PropertyData p)
        {
            foreach (PropertyData q in RealEstateManager.AllPropertiesFromAllHouseholds())
                if (q != p && q.PropertyType == RealEstatePropertyType.PrivateLot && q.World == p.World && q.LotId == p.LotId) return true;
            return false;
        }

        // For the family that moves away; null = every family. On its own, because the packing sleeps and its hook may not hold the list.
        static void ShvTakenAll(Household only)
        {
            foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds())
                if (only == null || (p.Owner != null && p.Owner.OwningHousehold == only)) ShvTaken(p);
        }

        // Before money is paid for a second home: what was taken out since the last build visit no longer counts.
        static void ShvTaken(PropertyData p)
        {
            try
            {
                if (p == null || p.PropertyType != RealEstatePropertyType.PrivateLot || p.World != GameUtils.GetCurrentWorld() || !ShortcutOn("secondhomevalue")) return;
                Lot lot = LotManager.GetLot(p.LotId);
                if (lot == null || lot.Household != null) return;
                lot.UpdateCachedCost();
                if (lot.Cost < 0 || lot.Cost >= p.StoredValue) return;
                p.OnExitBuildBuy(lot);
                PatchCounters()[kShv + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShv + 2]++; }
        }

        public class ShvSaleHook
        {
            public void SellHook(IPropertyData data, bool showForceSaleTns)
            {
                ShvTaken(data as PropertyData);
                SellOrig(data, showForceSaleTns);
            }
            public void SellOrig(IPropertyData data, bool showForceSaleTns) { } // receives RealEstateManager.SellProperty
        }

        // Moving to another town: the window with the family's worth, then the packing, which pays for all properties. The family goes on living in between.
        public class ShvMoveHook
        {
            public int WorthHook()
            {
                ShvTakenAll(null);
                return WorthOrig();
            }
            public int WorthOrig() { return 0; } // receives MovingWorldsModel.GetRealEstateWorth
        }

        public class ShvPackHook
        {
            public string PackHook(Household household, bool includeLotContents, bool isMovingPacked)
            {
                if (!includeLotContents && household != null) ShvTakenAll(household);
                return PackOrig(household, includeLotContents, isMovingPacked);
            }
            public string PackOrig(Household household, bool includeLotContents, bool isMovingPacked) { return null; } // receives Bin.ExportHousehold
        }

        public static class ShvHook
        {
            public static void FixupHook()
            {
                FixupOrig();
                ShvUpdate(null, ShortcutOn("secondhomevalue"));
            }
            public static void FixupOrig() { } // receives RealEstateManager.FixupRealEstate
        }
    }
}

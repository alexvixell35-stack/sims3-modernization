using System;
using System.Reflection;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2312 two losses by NRaas mods.
    // addsimstuff: MasterController's "Add Sim" takes the last member of a household over with money, coins and property, but not the family inventory and the fridge; both are destroyed with
    //   the empty household. EA's own merge moves them (BinCommon.MoveInventoryInto).
    // tripdaysoff: after a trip Traveler copies the booked days off from the travelling copy of the job onto the job at home. No step gives that copy the days, so they become 0.
    public static partial class Fixes
    {
        static readonly FieldInfo sNlsPaid = typeof(Occupation).GetField("mDaysOff", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sNlsUnpaid = typeof(Occupation).GetField("mUnpaidDaysOff", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static bool sNlsTried;

        static void ApplyNraasLosses()
        {
            World.OnWorldLoadFinishedEventHandler += delegate { try { NlsPatchMods(); } catch (Exception e) { DiagLine("nraaslosses: " + e.GetType().Name + " " + e.Message); } };   // the mods load after our start
        }

        static void NlsPatchMods()
        {
            if (sNlsTried) return;
            sNlsTried = true;
            Assembly mc = GameAssembly("NRaasMasterController"), tr = GameAssembly("NRaasTraveler");
            Type t = mc == null ? null : mc.GetType("NRaas.CommonSpace.Helpers.Households");
            if (t != null) Patch(t, "TransferData", new Type[] { typeof(Household), typeof(Household) }, typeof(AddSimStuffHook), "TransferHook", "TransferOrig");
            t = tr == null ? null : tr.GetType("NRaas.TravelerSpace.CareerMergers.OccupationMerger");
            if (t != null && sNlsPaid != null && sNlsUnpaid != null) Patch(t, "Perform", new Type[] { typeof(Occupation), typeof(Occupation) }, typeof(TripDaysOffHook), "PerformHook", "PerformOrig");
        }

        // A service household with one member is not destroyed, so it keeps its things.
        static void NlsMoveStuff(Household to, Household from)
        {
            if (!ShortcutOn("addsimstuff") || to == null || from == null || to == from || to.IsSpecialHousehold || from.IsSpecialHousehold || from.NumMembers != 1) return;
            if (from.SharedFamilyInventory != null && to.SharedFamilyInventory != null) from.SharedFamilyInventory.Inventory.MoveObjectsTo(to.SharedFamilyInventory.Inventory);
            // spoiled food asks for the lot of the household
            if (from.LotHome != null && to.LotHome != null && from.SharedFridgeInventory != null && to.SharedFridgeInventory != null) from.SharedFridgeInventory.Inventory.MoveObjectsTo(to.SharedFridgeInventory.Inventory);
        }

        public class AddSimStuffHook
        {
            public static void TransferHook(Household newHouse, Household oldHouse)
            {
                TransferOrig(newHouse, oldHouse);
                try { NlsMoveStuff(newHouse, oldHouse); }
                catch (Exception e) { DiagLine("addsimstuff: " + e.GetType().Name + " " + e.Message); }   // the mod must still move the Sim
            }

            public static void TransferOrig(Household newHouse, Household oldHouse) { }   // receives the mod's body
        }

        public class TripDaysOffHook
        {
            public void PerformHook(Occupation newJob, Occupation oldJob)
            {
                int paid = (int)sNlsPaid.GetValue(newJob), unpaid = (int)sNlsUnpaid.GetValue(newJob);
                PerformOrig(newJob, oldJob);
                if (!ShortcutOn("tripdaysoff")) return;
                if (paid > (int)sNlsPaid.GetValue(newJob)) sNlsPaid.SetValue(newJob, paid);
                if (unpaid > (int)sNlsUnpaid.GetValue(newJob)) sNlsUnpaid.SetValue(newJob, unpaid);
            }

            public void PerformOrig(Occupation newJob, Occupation oldJob) { }   // receives the mod's body
        }
    }
}

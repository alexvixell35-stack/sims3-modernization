using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // nraas_losses_force (docs/2312, ts3fixes NraasLosses.cs):
    //   {"op":"addsim"}: MasterController's own Add Sim takes the only member of a town household into another town household; an apple in the family inventory and one in the fridge must come along.
    //   {"op":"later"}, some seconds after it: the game removes the emptied household with a delay. Gives the verdict.
    //   {"op":"trip"}: Traveler's own job merger runs on a town Sim's job with booked days off and a travelling copy without them, as after a trip. Job and days are put back.
    public static partial class Handlers
    {
        static void RegisterForceNraasLosses()
        {
            Dispatcher.Register("nraas_losses_force", NraasLossesForce);
        }

        static Type NlfType(string mod, string type)
        {
            foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies()) if (m.GetName().Name == mod) return m.GetType(type);
            throw new Exception("mod not loaded: " + mod);
        }

        static object NraasLossesForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = new Dictionary<string, object>();
            string op = a.Str("op");
            if (op == "trip") NlfTrip(r);
            else if (op == "addsim") NlfAddSim(r);
            else NlfLater(r);
            return r;
        }

        static void NlfTrip(Dictionary<string, object> r)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo paid = typeof(Occupation).GetField("mDaysOff", all), unpaid = typeof(Occupation).GetField("mUnpaidDaysOff", all);
            Type merger = NlfType("NRaasTraveler", "NRaas.TravelerSpace.CareerMergers.OccupationMerger");
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                Occupation job = s.Household == Household.ActiveHousehold ? null : s.SimDescription.Occupation;
                if (job == null) continue;
                object copy = typeof(object).GetMethod("MemberwiseClone", all).Invoke(job, null);
                object p0 = paid.GetValue(job), u0 = unpaid.GetValue(job);
                paid.SetValue(copy, 0);
                unpaid.SetValue(copy, 0);
                paid.SetValue(job, 2);
                unpaid.SetValue(job, 1);
                merger.GetMethod("IPerform").Invoke(Activator.CreateInstance(merger), new object[] { job, copy });
                int p = (int)paid.GetValue(job), u = (int)unpaid.GetValue(job);
                paid.SetValue(job, p0);
                unpaid.SetValue(job, u0);
                r["line"] = "nraaslosses: " + s.FullName + ", " + job.GetType().Name + ": 2 paid and 1 unpaid days off booked, after the merge " + p + " and " + u;
                r["verdict"] = p == 2 && u == 1 ? "verdict: FIXED" : "verdict: BROKEN";
                return;
            }
            throw new Exception("no town Sim with a job in the world");
        }

        static bool NlfTown(Household h) { return h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold && h.LotHome != null && h.SharedFamilyInventory != null && h.SharedFridgeInventory != null; }

        static void NlfAddSim(Dictionary<string, object> r)
        {
            Household from = null, to = null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (!NlfTown(h)) continue;
                if (from == null && h.NumMembers == 1 && h.AllSimDescriptions[0].IsHuman && h.AllSimDescriptions[0].AssignedRole == null) from = h;
                else if (to == null && h.NumMembers > 1 && h.NumMembers < 5) to = h;
            }
            if (from == null || to == null) throw new Exception("no two town households with a home that fit");
            SimDescription sd = from.AllSimDescriptions[0];
            GameObject inBox = Ingredient.Create(IngredientData.NameToDataMap["Apple"]), inFridge = Ingredient.Create(IngredientData.NameToDataMap["Apple"]);
            bool placed = from.SharedFamilyInventory.Inventory.TryToAdd(inBox) && from.SharedFridgeInventory.Inventory.TryToAdd(inFridge);
            int money = to.FamilyFunds;
            List<IMiniSimDescription> who = new List<IMiniSimDescription>();
            who.Add(sd);
            NlfType("NRaasMasterController", "NRaas.MasterControllerSpace.Households.AddSim").GetMethod("Perform", new Type[] { typeof(Sims3.Gameplay.Core.Lot), typeof(Household), typeof(List<IMiniSimDescription>) })
                .Invoke(null, new object[] { null, to, who });
            sNlfFrom = from;
            sNlfTo = to;
            sNlfBox = inBox;
            sNlfFridge = inFridge;
            r["line"] = "nraaslosses: " + sd.FullName + (sd.Household == to ? " moved to " : " did NOT move to ") + to.Name + ", money +" + (to.FamilyFunds - money);
            if (!placed || sd.Household != to) throw new Exception("no set-up: " + r["line"]);
        }

        static Household sNlfFrom, sNlfTo;
        static GameObject sNlfBox, sNlfFridge;

        static void NlfLater(Dictionary<string, object> r)
        {
            Household from = sNlfFrom, to = sNlfTo;
            GameObject inBox = sNlfBox, inFridge = sNlfFridge;
            bool box = !inBox.HasBeenDestroyed && to.SharedFamilyInventory.Inventory.Contains(inBox), fridge = !inFridge.HasBeenDestroyed && to.SharedFridgeInventory.Inventory.Contains(inFridge);
            r["line"] = "nraaslosses: old household " + (Household.sHouseholdList.Contains(from) ? "still there" : "gone")
                + ", family inventory " + (box ? "came along" : inBox.HasBeenDestroyed ? "destroyed" : "left behind") + ", fridge " + (fridge ? "came along" : inFridge.HasBeenDestroyed ? "destroyed" : "left behind");
            r["verdict"] = box && fridge ? "verdict: FIXED" : "verdict: BROKEN";
        }
    }
}

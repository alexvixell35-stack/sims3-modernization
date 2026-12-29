using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // promlimo (tuning kPromLimo, docs/2995) [verified, decompiled]. Two faults of the limousine that takes the played household's teens to the prom.
    // The date: at 16:00 EA sends the date of each teen to the house, at 16:45 the limousine makes its list of riders. A date who comes later, or
    // who has two things to do when it arrives, is never told to get in, and nobody else sends them: the town's teens go by themselves, but not one
    // whose date is played ("they ride in the limousine"). The limousine waits for them until 18:00, the played teen goes alone.
    // Now the date gets the same "Get In" as the riders when the limousine arrives, and a date who is still missing when the played teen enters the
    // prom goes there alone. Only dates who are not played are told anything.
    // The house: the limousine is ordered three days ahead, for the house where the played household lives then. After a move, or with another
    // household, it came to the old house. Now it comes to the house the played household has when it sets out.
    public static partial class Fixes
    {
        static readonly FieldInfo sPlProm = typeof(PromSituation).GetField("sInstance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sPlPlace = typeof(PromSituation).GetField("mLocation", kInstAll), sPlCar = typeof(PromSituation).GetField("mCarpool", kInstAll);
        static readonly FieldInfo sPlHouse = typeof(CarpoolManager.CarpoolData).GetField("mStartLotId", kInstAll);
        static readonly MethodInfo sPlDate = typeof(PromSituation).GetMethod("GetPromDate", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(SimDescription) }, null);

        static void ApplyPromLimo()
        {
            if (sPlProm == null || sPlPlace == null || sPlCar == null || sPlHouse == null || sPlDate == null) { AppliedLog().Add("promlimo: members of PromSituation / CarpoolData not found, off"); return; }
            Patch(typeof(CarpoolWithDriver), "SetOnCarEnteredDelegate", typeof(PromLimoCarHook), "SetHook", "SetOrig");
            Patch(typeof(PromSituation), "AddSim", typeof(PromLimoAtPromHook), "AddHook", "AddOrig");
            Patch(typeof(CarpoolManager.CarpoolData), "PickupSims", typeof(PromLimoOutHook), "PickHook", "PickOrig");
        }

        // The carpool runs this once at the house, right after it gave the car its "Get In" and before it tells the riders.
        public class PromLimoCarHook
        {
            public void SetHook(CarpoolWithDriver.OnCarEnteredDelegate entered)
            {
                SetOrig(entered);
                if (entered != null && ShortcutOn("promlimo")) PlAtHouse((CarpoolWithDriver)(object)this, entered.Target as CarpoolManager.CarpoolData);
            }
            public void SetOrig(CarpoolWithDriver.OnCarEnteredDelegate entered) { } // receives CarpoolWithDriver.SetOnCarEnteredDelegate's original header
        }

        // One call for each Sim who enters the prom.
        public class PromLimoAtPromHook
        {
            public static void AddHook(Sim sim)
            {
                AddOrig(sim);
                if (sim.IsSelectable && ShortcutOn("promlimo")) PlAtProm(sim);
            }
            public static void AddOrig(Sim sim) { } // receives PromSituation.AddSim's original header
        }

        // The limousine sets out (16:45).
        public class PromLimoOutHook
        {
            public void PickHook()
            {
                if (ShortcutOn("promlimo")) PlSetOut((CarpoolManager.CarpoolData)(object)this);
                PickOrig();
            }
            public void PickOrig() { } // receives CarpoolManager+CarpoolData.PickupSims's original header
        }

        static bool PlIsLimo(CarpoolManager.CarpoolData pool)
        {
            object prom = sPlProm.GetValue(null);
            return pool != null && prom != null && sPlCar.GetValue(prom) == pool;
        }

        // the date of a played teen, if the date is in the world, not played and not on the way already
        static Sim PlDateLeft(Sim teen)
        {
            SimDescription d = sPlDate.Invoke(null, new object[] { teen.SimDescription }) as SimDescription;
            Sim s = d == null ? null : d.CreatedSim;
            return s == null || s.HasBeenDestroyed || IsPlayerSim(s) || s.InteractionQueue.HasInteractionOfType(PromSituation.GoToProm.Singleton)
                || s.InteractionQueue.HasInteractionOfType(CarpoolManager.GetInCarpool.Singleton) ? null : s;
        }

        static void PlAtHouse(CarpoolWithDriver car, CarpoolManager.CarpoolData pool)
        {
            try
            {
                if (!PlIsLimo(pool)) return;
                CarpoolManager.GetInCarpool.Definition getIn = null;
                foreach (InteractionObjectPair p in car.Interactions) if (p.InteractionDefinition is CarpoolManager.GetInCarpool.Definition) getIn = (CarpoolManager.GetInCarpool.Definition)p.InteractionDefinition;
                if (getIn == null) return;
                foreach (Sim teen in new List<Sim>(getIn.Riders))
                {
                    Sim date = teen.IsSelectable ? PlDateLeft(teen) : null;
                    if (date == null || !getIn.Riders.Contains(date) || Array.IndexOf(car.Passengers, date) >= 0) continue;  // riders now: every teen on the lot
                    InteractionInstance i = getIn.CreateInstance(car, date, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.LowerPriority();  // as EA does for a rider who does not live here
                    date.InteractionQueue.AddNext(i);
                    DiagLine("promlimo: a date gets into the limousine");
                }
            }
            catch (Exception e) { DiagLine("promlimo: " + e.GetType().Name + " " + e.Message); }
        }

        static void PlAtProm(Sim teen)
        {
            try
            {
                PromSituation prom = sPlProm.GetValue(null) as PromSituation;
                Sim date = PlDateLeft(teen);
                RabbitHole place = prom == null ? null : sPlPlace.GetValue(prom) as RabbitHole;
                CarpoolManager.CarpoolData pool = prom == null ? null : sPlCar.GetValue(prom) as CarpoolManager.CarpoolData;
                if (date == null || place == null || pool != null && pool.Car != null && Array.IndexOf(pool.Car.Passengers, date) >= 0) return;
                prom.ForceSituationSpecificInteraction(place, date, PromSituation.GoToProm.Singleton, null, null, null);
                DiagLine("promlimo: a date who was left behind goes to the prom alone");
            }
            catch (Exception e) { DiagLine("promlimo: " + e.GetType().Name + " " + e.Message); }
        }

        static void PlSetOut(CarpoolManager.CarpoolData pool)
        {
            try
            {
                Household home = Household.ActiveHousehold;
                if (!PlIsLimo(pool) || home == null || home.LotHome == null || home.LotHome.LotId == pool.StartLotId) return;
                sPlHouse.SetValue(pool, home.LotHome.LotId);
                DiagLine("promlimo: the limousine comes to the house where the household lives now");
            }
            catch (Exception e) { DiagLine("promlimo: " + e.GetType().Name + " " + e.Message); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // trip_house (docs/2320, ts3fixes TripHouse.cs), on a trip, with NRaas Traveler and MasterController. op=move: MasterController's Add Sim takes the whole active household
    //   into the smallest local household. op=mark: notes the day of the trip. op=state: who travels for the game, the kind of world, the day, and whether Traveler lets the played Sim go home.
    public static partial class Handlers
    {
        static int sTripHouseDay = -1;

        static void RegisterForceTripHouse()
        {
            Dispatcher.Register("trip_house", TripHouseCmd);
        }

        static object TripHouseCmd(Args a)
        {
            RequireLive();
            string op = a.Has("op") ? a.Str("op") : "state";
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Assembly traveler = null, master = null;
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = x.GetName().Name;
                if (n == "NRaasTraveler") traveler = x; else if (n == "NRaasMasterController") master = x;
            }
            if (traveler == null || master == null) throw new Exception("needs NRaas Traveler and MasterController");
            object trip = typeof(GameStates).GetField("sTravelData", all).GetValue(null);
            if (trip == null) throw new Exception("no trip");
            int day = (int)trip.GetType().GetField("mCurrentDayOfTrip", all).GetValue(trip);
            Household mine = Household.ActiveHousehold;
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "mark") { sTripHouseDay = day; r["line"] = "day " + day; return r; }
            if (op == "move")
            {
                Household to = null;
                foreach (Household h in Household.sHouseholdList)
                    if (h != mine && !h.IsSpecialHousehold && h.LotHome != null && h.NumMembers > 0 && (to == null || h.NumMembers < to.NumMembers)) to = h;
                if (to == null) throw new Exception("no local household");
                List<IMiniSimDescription> movers = new List<IMiniSimDescription>();
                foreach (SimDescription sd in mine.AllSimDescriptions) movers.Add(sd);
                Type t = master.GetType("NRaas.CommonSpace.Helpers.AddSims");
                object done = Activator.CreateInstance(t, new object[] { to, movers, false, true, false });
                t.GetMethod("SendEvents", all).Invoke(done, null);
                r["line"] = movers.Count + " Sims of " + mine.Name + " moved to " + to.Name + ", now " + to.NumMembers + " members";
                return r;
            }
            Household th = GameStates.TravelHousehold;
            object[] args = new object[] { Sim.ActiveActor, null };
            MethodInfo can = null;
            foreach (Type x in traveler.GetTypes()) { MethodInfo m = x.GetMethod("CanSimTriggerTravelToHomeWorld", all | BindingFlags.DeclaredOnly); if (m != null && m.IsStatic && m.GetParameters().Length == 2) can = m; }
            bool home = (bool)can.Invoke(null, args);
            bool days = sTripHouseDay < 0 || day == sTripHouseDay + 1;
            bool fine = th != null && th == mine && GameUtils.IsOnVacation() && home && days;
            r["line"] = "triphouse: travelling household " + (th == null ? "none" : th.Name) + ", active " + (mine == null ? "none" : mine.Name) + ", world type " + GameUtils.GetCurrentWorldType() + ", day " + day
                + (sTripHouseDay < 0 ? "" : " (was " + sTripHouseDay + " before midnight)") + ", may go home " + home + ", home world of the Sim " + (Sim.ActiveActor == null ? "?" : Sim.ActiveActor.SimDescription.HomeWorld.ToString());
            r["verdict"] = fine ? "verdict: FIXED" : "verdict: BROKEN";
            sTripHouseDay = -1;
            return r;
        }
    }
}

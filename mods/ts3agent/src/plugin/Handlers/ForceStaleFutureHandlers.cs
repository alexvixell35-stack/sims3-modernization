using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.TimeTravel;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // stalefuture_force {}: forced repro of docs/2308 (ts3fixes StaleFuture.cs), in a throwaway load: a Sim leaves a household while the
    // descendant service has no data, as in the second new game of a session with NRaas Traveler. The data is put back at the end.
    public static partial class Handlers
    {
        static void RegisterForceStaleFuture()
        {
            Dispatcher.Register("stalefuture_force", StaleFutureForce);
        }

        static string StaleFutureRemove()
        {
            Household h = Household.Create();
            SimDescription sd = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), 1u);
            h.Add(sd);
            try { h.Remove(sd); }
            catch (Exception e) { return e.GetType().Name; }
            return "ok";
        }

        static object StaleFutureForce(Args a)
        {
            RequireLive();
            if (FutureDescendantService.GetInstance() == null) throw new Exception("no descendant service: Into the Future is not installed");
            FieldInfo f = typeof(FutureDescendantService).GetField("sPersistableData", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            object data = f.GetValue(null);
            if (data == null) throw new Exception("the descendant service has no data before the test");
            string control = StaleFutureRemove(), bare;
            f.SetValue(null, null);
            try { bare = StaleFutureRemove(); }
            finally { f.SetValue(null, data); }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = "stalefuture: a Sim leaves a household with the service's data: " + control + ", without it: " + bare;
            r["verdict"] = control != "ok" ? "verdict: UNEXPECTED" : bare == "ok" ? "verdict: FIXED" : "verdict: BROKEN";
            return r;
        }
    }
}

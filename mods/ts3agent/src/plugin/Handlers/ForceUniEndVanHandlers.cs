using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for dropoutfail (docs/12307), SIMULATED and in one command: the leaving mark that a failed way to the van leaves on a
    // Sim is set by hand at home, then our step of a world load is called. The failed way itself only counts in the university town
    // (UniEnd.cs UenTravels); it is read in EA's code, not forced in game.
    public static partial class Handlers
    {
        const int kFueVanWould = 116609;
        delegate void FueVanLoadFn(object sender, EventArgs e);

        static object FueVanRun(Args a)
        {
            RequireLive();
            if (GameUtils.IsUniversityWorld()) throw new McpException("dropoutfail_force: this test is for the home world");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFueVanWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Household h = Household.ActiveHousehold;
            if (h == null) throw new McpException("dropoutfail_force: no active household");
            foreach (Sim x in h.AllActors) if (x.SimDescription.IsDroppingOut) throw new McpException("dropoutfail_force: a Sim of the family is marked as leaving already");
            SimDescription d = null;
            foreach (Sim x in h.AllActors)
            {
                if (!x.IsHuman || x.HasBeenDestroyed || GameStates.IsEarlyDepartureSim(x.SimDescription.SimDescriptionId)) continue;
                x.SimDescription.IsDroppingOut = true;
                if (x.SimDescription.IsDroppingOut) { d = x.SimDescription; break; }  // EA keeps the mark only with a degree manager
            }
            if (d == null) throw new McpException("dropoutfail_force: no Sim of the family can carry EA's mark (University Life missing?)");
            bool on = ModOn("dropoutfail") == true, left;
            int err = c[kFueVanWould + 2];
            try
            {
                MethodInfo m = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes").GetMethod("UenWorldLoaded", BindingFlags.Static | BindingFlags.NonPublic);
                ((FueVanLoadFn)Delegate.CreateDelegate(typeof(FueVanLoadFn), m))(null, null);  // bind-ok: our own static method
                left = d.IsDroppingOut;
            }
            finally { d.IsDroppingOut = false; }
            err = c[kFueVanWould + 2] - err;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "dropoutfail force (switch " + (on ? "on" : "off") + "): after a load at home still marked as leaving " + left + "; errors " + err + "; verdict: " + (err > 0 || left == on ? "NOBUG" : on ? "FIXED" : "BROKEN");
            r["errors"] = err;
            return r;
        }
    }
}

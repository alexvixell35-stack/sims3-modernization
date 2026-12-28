using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Repro for docs/359 (SimDescription.Find from a kept list).
    // simdescindex_force: every Sim of every household is looked up by id, and 20 ids nobody has; each answer is compared with a walk of the
    //   households made here, then the time per lookup is read (hits and misses apart).
    // Line: "simdescindex force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceSimIndex() { Dispatcher.Register("simdescindex_force", ForceSimIndex); }

        static object ForceSimIndex(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 1922) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = ModOn("simdescindex") == true;
            Dictionary<ulong, SimDescription> want = new Dictionary<ulong, SimDescription>();
            List<ulong> ids = new List<ulong>(), none = new List<ulong>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h.IsPreviousTravelerHousehold) continue;
                foreach (SimDescription d in h.AllSimDescriptions) if (!want.ContainsKey(d.SimDescriptionId)) { want[d.SimDescriptionId] = d; ids.Add(d.SimDescriptionId); }
            }
            for (ulong k = 1; k <= 20; k++) if (!want.ContainsKey(k)) none.Add(k);
            SimDescription.Find(ids[0]); SimDescription.Find(ids[0]);  // the list is built at the second lookup after a change
            int hits = c[1900], miss = c[1901], wrong = 0, bad = c[1913] + c[1919];
            foreach (ulong id in ids) if (!ReferenceEquals(SimDescription.Find(id), want[id])) wrong++;
            foreach (ulong id in none) if (SimDescription.Find(id) != null) wrong++;
            hits = c[1900] - hits; miss = c[1901] - miss;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int k = 0; k < 3; k++) foreach (ulong id in ids) SimDescription.Find(id);
            float usHit = w.GetElapsedTimeFloat() / (3f * ids.Count);
            w.Restart();
            for (int k = 0; k < 3; k++) foreach (ulong id in none) SimDescription.Find(id);
            float usMiss = w.GetElapsedTimeFloat() / (3f * none.Count);
            w.Dispose();
            bad = c[1913] + c[1919] - bad;
            bool used = hits == ids.Count && miss == none.Count;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "simdescindex force (switch " + (on ? "on" : "off") + "): " + ids.Count + " Sims and " + none.Count + " unknown ids, wrong answers " + wrong + ", from the list " + hits + "/" + miss + ", errors " + bad
                + "; " + usHit.ToString("0.0") + " us a Sim, " + usMiss.ToString("0.0") + " us an unknown id; verdict: " + (wrong != 0 || bad != 0 ? "NOBUG" : on && used ? "FIXED" : !on && hits + miss == 0 ? "BROKEN" : "NOBUG");
            return r;
        }
    }
}

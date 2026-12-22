using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // prefvenuememo_force (repro prefvenuememo-force, docs/3021): MetaAutonomyManager.UpdatePreferredVenuesForSim asks the
    // trait / skill / career reason once per venue; the memo asks it once per venue tuning. Exact: same preferred venues.
    //   {op: "setup"}   picks up to `sims` (default 30) live Sims.
    //   {op: "trigger"} calls EA's UpdatePreferredVenuesForSim for each (the hook runs when it is in), then compares each
    //                   Sim's preferred venues with EA's own Sim.HasReasonToGoToVenue(IMetaObject) for every public venue.
    //                   The counters are taken right before and after the calls.
    //   {op: "read"}    line "prefvenuememo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's full walk ran (would up); FIXED = the memo ran (fixed up), every answer equal to EA's.
    public static partial class Handlers
    {
        static void RegisterForcePrefVenueMemo() { Dispatcher.Register("prefvenuememo_force", ForcePrefVenueMemo); }

        static List<Sim> sPvfSims;
        static int sPvfAnswers, sPvfDiff;
        static int[] sPvfBase, sPvfAfter;
        const int kPvfWould = 31770, kPvfFixed = 31771, kPvfErr = 31772, kPvfHits = 31773;
        static readonly MethodInfo sPvfByVenue = typeof(Sim).GetMethod("HasReasonToGoToVenue", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(IMetaObject) }, null);

        static int[] PvfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPvfHits) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool PvfLive(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.Autonomy != null; }

        static object ForcePrefVenueMemo(Args a)
        {
            RequireLive();
            if (sPvfByVenue == null) throw new McpException("prefvenuememo_force: Sim.HasReasonToGoToVenue(IMetaObject) not found");
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                int want = (int)a.Long("sims", 30);
                if (want < 1 || want > 500) throw new McpException("sims must be 1..500");
                sPvfSims = new List<Sim>();
                foreach (Sim s in LotManager.Actors) { if (PvfLive(s)) sPvfSims.Add(s); if (sPvfSims.Count >= want) break; }
                if (sPvfSims.Count == 0) throw new McpException("prefvenuememo_force: no live Sim");
                sPvfBase = (int[])PvfCounters().Clone();
                sPvfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sims"] = sPvfSims.Count; int nv = 0; foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects) nv++; r["venues"] = nv;
                return r;
            }
            if (sPvfSims == null || sPvfBase == null) throw new McpException("prefvenuememo_force: run op setup first");
            if (op == "trigger")
            {
                sPvfBase = (int[])PvfCounters().Clone();  // deltas of these synchronous calls only
                foreach (Sim s in sPvfSims) if (PvfLive(s)) MetaAutonomyManager.UpdatePreferredVenuesForSim(s);
                sPvfAfter = (int[])PvfCounters().Clone();
                sPvfAnswers = sPvfDiff = 0;
                foreach (Sim s in sPvfSims)
                {
                    if (!PvfLive(s)) continue;
                    foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
                    {
                        sPvfAnswers++;
                        if (s.Autonomy.PreferredVenues.ContainsKey(v) != (bool)sPvfByVenue.Invoke(s, new object[] { v })) sPvfDiff++;
                    }
                }
                Dictionary<string, object> t = Util.Obj();
                t["answers"] = sPvfAnswers; t["differ_from_ea"] = sPvfDiff;
                return t;
            }
            if (op != "read") throw new McpException("prefvenuememo_force: op setup|trigger|read");
            if (sPvfAfter == null) throw new McpException("prefvenuememo_force: run op trigger before read");
            int would = sPvfAfter[kPvfWould] - sPvfBase[kPvfWould], fix = sPvfAfter[kPvfFixed] - sPvfBase[kPvfFixed], err = sPvfAfter[kPvfErr] - sPvfBase[kPvfErr], hits = sPvfAfter[kPvfHits] - sPvfBase[kPvfHits];
            bool? on = ModOn("prefvenuememo");
            string verdict = err > 0 || sPvfDiff > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 && hits > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "prefvenuememo force (switch " + (on == true ? "on" : "off") + "): " + sPvfSims.Count + " Sims updated: EA's full walks " + would + ", memo walks " + fix
                + " (" + hits + " tuning answers reused), errors " + err + "; " + sPvfAnswers + " preferred-venue answers, " + sPvfDiff + " differ from EA's; verdict: " + verdict;
            res["would_31770"] = would; res["fixed_31771"] = fix; res["errors_31772"] = err; res["differ"] = sPvfDiff;
            return res;
        }
    }
}

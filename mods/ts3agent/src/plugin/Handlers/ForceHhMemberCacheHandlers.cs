using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // hhmembercache_force (repro hhmembercache-force, docs/3801): household member lists read again and again, then a real
    // membership change, with every read compared against a list this step builds itself from the member descriptions.
    //   {op: "setup"}   picks the active household (members read) and an NPC household with 2+ members (membership change).
    //   {op: "trigger"} 20 rounds of EA's Household.Sims / AllActors / Pets on both; then EA's Household.RemoveSimKeepHousehold
    //                   of the NPC household's last member, the same reads, EA's Household.Add of that member back, the same
    //                   reads. Each read is checked against the members as they are (CreatedSim set, EA's HasSameCASAGSFlags).
    //   {op: "read"}    "hhmembercache force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = reads the cache would
    //                   have served were rebuilt by EA (would up, nothing served); FIXED = reads served (fixed up), no wrong
    //                   list in this step's own comparison or in the verify mode.
    //   {op: "undo"}    puts the moved member back if a trigger stopped half way.
    public static partial class Handlers
    {
        static void RegisterForceHhMemberCache() { Dispatcher.Register("hhmembercache_force", ForceHhMemberCache); }

        static Household sHmfActive, sHmfNpc;
        static SimDescription sHmfMoved;
        static int[] sHmfBase, sHmfAfter;
        static int sHmfReads, sHmfWrong;
        const int kHmfWould = 36410, kHmfFixed = 36411, kHmfErr = 36412, kHmfMismatch = 36414, kHmfInval = 36415;

        static int[] HmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHmfInval) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // what EA's GetActorsOfType must return for these members right now
        static List<Sim> HmfExpect(Household h, CASAGSAvailabilityFlags type)
        {
            List<Sim> r = new List<Sim>();
            if ((type & CASAGSAvailabilityFlags.HumanAgeMask) != 0)
                foreach (SimDescription d in h.SimDescriptions) if (d.HasSameCASAGSFlags(type) && d.CreatedSim != null) r.Add(d.CreatedSim);
            if ((type & CASAGSAvailabilityFlags.AllAnimalsMask) != 0)
                foreach (SimDescription d in h.PetSimDescriptions) if (d.HasSameCASAGSFlags(type) && d.CreatedSim != null) r.Add(d.CreatedSim);
            return r;
        }

        static void HmfCheck(Household h, List<Sim> got, CASAGSAvailabilityFlags type)
        {
            List<Sim> want = HmfExpect(h, type);
            sHmfReads++;
            bool same = got.Count == want.Count;
            for (int i = 0; same && i < want.Count; i++) same = ReferenceEquals(got[i], want[i]);
            if (!same) sHmfWrong++;
        }

        static void HmfReadAll(Household h)
        {
            HmfCheck(h, h.Sims, CASAGSAvailabilityFlags.HumanAgeMask);
            HmfCheck(h, h.AllActors, CASAGSAvailabilityFlags.AllAnimalsMask | CASAGSAvailabilityFlags.HumanAgeMask);
            HmfCheck(h, h.Pets, CASAGSAvailabilityFlags.AllAnimalsMask);
        }

        static object ForceHhMemberCache(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HmfUndo();
                sHmfActive = Household.ActiveHousehold;
                sHmfNpc = null;
                foreach (Household h in Household.sHouseholdList)
                    if (h != null && h != sHmfActive && !h.IsSpecialHousehold && h.SimDescriptions.Count >= 2 && h.LotHome != null) { sHmfNpc = h; break; }
                if (sHmfActive == null || sHmfNpc == null) throw new McpException("hhmembercache_force: need an active household and an NPC household with 2+ members");
                sHmfBase = (int[])HmfCounters().Clone(); sHmfAfter = null; sHmfReads = 0; sHmfWrong = 0;
                Dictionary<string, object> r = Util.Obj();
                r["active"] = sHmfActive.Name; r["npc"] = sHmfNpc.Name;
                return r;
            }
            if (op == "undo") { bool had = sHmfMoved != null; HmfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHmfActive == null || sHmfBase == null) throw new McpException("hhmembercache_force: run op setup first");
            if (op == "trigger")
            {
                sHmfBase = (int[])HmfCounters().Clone(); sHmfReads = 0; sHmfWrong = 0;
                for (int i = 0; i < 20; i++) { HmfReadAll(sHmfActive); HmfReadAll(sHmfNpc); }
                List<SimDescription> l = sHmfNpc.SimDescriptions;
                sHmfMoved = l[l.Count - 1];
                sHmfNpc.RemoveSimKeepHousehold(sHmfMoved);
                for (int i = 0; i < 5; i++) HmfReadAll(sHmfNpc);
                sHmfNpc.Add(sHmfMoved);
                sHmfMoved = null;
                for (int i = 0; i < 5; i++) HmfReadAll(sHmfNpc);
                sHmfAfter = (int[])HmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["reads"] = sHmfReads; t["wrong"] = sHmfWrong;
                return t;
            }
            if (op != "read") throw new McpException("hhmembercache_force: op setup|trigger|read|undo");
            if (sHmfAfter == null) throw new McpException("hhmembercache_force: run op trigger before read");
            int would = sHmfAfter[kHmfWould] - sHmfBase[kHmfWould], fixd = sHmfAfter[kHmfFixed] - sHmfBase[kHmfFixed], err = sHmfAfter[kHmfErr] - sHmfBase[kHmfErr];
            int mism = sHmfAfter[kHmfMismatch] - sHmfBase[kHmfMismatch], inval = sHmfAfter[kHmfInval] - sHmfBase[kHmfInval];
            bool? on = ModOn("hhmembercache");
            string verdict = err > 0 || sHmfWrong > 0 || mism > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && inval > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhmembercache force (switch " + (on == true ? "on" : "off") + "): " + sHmfReads + " member-list reads (active household and "
                + sHmfNpc.Name + ", one member out and back), wrong lists " + sHmfWrong + "; rebuilt by EA though cached " + would + ", served from the cache "
                + fixd + ", invalidations " + inval + ", verify mismatches " + mism + ", errors " + err + "; verdict: " + verdict;
            res["would_36410"] = would; res["fixed_36411"] = fixd; res["errors_36412"] = err; res["mismatch_36414"] = mism; res["wrong"] = sHmfWrong;
            return res;
        }

        static void HmfUndo()
        {
            try { if (sHmfMoved != null && sHmfNpc != null && !sHmfNpc.Contains(sHmfMoved)) sHmfNpc.Add(sHmfMoved); }
            finally { sHmfMoved = null; }
        }
    }
}

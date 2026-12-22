using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Opportunities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3906, switch collectiblesdedup (tuning kCollectiblesDedup, default ON; performance, same list as EA).
    // [verified, decompiled Opportunity.CollectiblesForOpp] For every required item of an adventure opportunity it takes
    // the world's metals, gems, rocks or insect jigs (Queries.GetObjects) and adds each one after a List.Contains over
    // everything gathered so far: O(n^2) in the world's collectibles. MapTagManager calls it for every opportunity of the
    // active Sim at each map-tag reset (household switch, lot change, travel) and on opportunity add / remove; with a few
    // hundred spawned rocks, gems and insects that is ~10^5 compares per opportunity on the sim thread.
    // The hook builds the same list in the same order with a Dictionary membership set (GameObject has reference equality,
    // as List.Contains uses), then EA's IsObjectValidForAnAdventureCollectibleMaptag filter. Buffers are per call (the
    // method can be re-entered from map-tag code; no shared state).
    // Counters: [37040] calls given to EA's method (switch off: would), [37041] lists built by the hook (fixed), [37042]
    // errors (EA's method ran), [37043] objects gathered (before the filter), [37044] check mismatches. 37045-37047 spare.
    public static partial class Fixes
    {
        const int kCfoWould = 37040, kCfoFixed = 37041, kCfoErrors = 37042, kCfoGathered = 37043, kCfoMismatch = 37044;
        static readonly int kSwCfo = SwSlot("collectiblesdedup");

        static void ApplyCollectiblesDedup()
        {
            if (!ShortcutOn("collectiblesdedup")) return;
            Patch(typeof(Opportunity), "CollectiblesForOpp", Type.EmptyTypes, typeof(CfoHook), "CollHook", "CollOrig");
        }

        // Pure: EA's gather order with a set (first occurrence kept, order kept).
        internal static List<T> CfoGather<T>(IEnumerable<T>[] groups) where T : class
        {
            List<T> list = new List<T>();
            Dictionary<T, bool> seen = new Dictionary<T, bool>();
            foreach (IEnumerable<T> g in groups)
            {
                if (g == null) continue;
                foreach (T o in g) if (o != null && !seen.ContainsKey(o)) { seen[o] = true; list.Add(o); } else if (o == null && !list.Contains(null)) list.Add(o);
            }
            return list;
        }

        static IEnumerable<IGameObject> CfoQuery(OpportunityTargetInteractionItemTypes t)
        {
            switch (t)
            {
                case OpportunityTargetInteractionItemTypes.Metal: return Sims3.Gameplay.Queries.GetObjects<IMetal>();
                case OpportunityTargetInteractionItemTypes.Gem: return Sims3.Gameplay.Queries.GetObjects<IGem>();
                case OpportunityTargetInteractionItemTypes.Rock: return Sims3.Gameplay.Queries.GetObjects<IRock>();
                case OpportunityTargetInteractionItemTypes.Insect: return Sims3.Gameplay.Queries.GetObjects<IInsectJig>();
            }
            return null;
        }

        internal static List<GameObject> CfoBuild(Opportunity op)
        {
            List<GameObject> res = new List<GameObject>();
            Opportunity.OpportunitySharedData sd = op.SharedData;
            if (sd == null || sd.mRequiredItems == null) return res;
            IEnumerable<IGameObject>[] groups = new IEnumerable<IGameObject>[sd.mRequiredItems.Count];
            for (int i = 0; i < groups.Length; i++) groups[i] = CfoQuery(op.TargetInteractionItemRequiredType(i));
            List<IGameObject> all = CfoGather(groups);
            PatchCounters()[kCfoGathered] += all.Count;
            foreach (IGameObject o in all)
            {
                GameObject go = o as GameObject;
                if (go != null && op.IsObjectValidForAnAdventureCollectibleMaptag(go)) res.Add(go);
            }
            return res;
        }

        // EA's body, written out for the check: List.Contains gather, then the same filter.
        static List<GameObject> CfoEaBuild(Opportunity op)
        {
            List<IGameObject> all = new List<IGameObject>();
            Opportunity.OpportunitySharedData sd = op.SharedData;
            if (sd != null && sd.mRequiredItems != null)
                for (int i = 0; i < sd.mRequiredItems.Count; i++)
                {
                    IEnumerable<IGameObject> g = CfoQuery(op.TargetInteractionItemRequiredType(i));
                    if (g != null) foreach (IGameObject o in g) if (!all.Contains(o)) all.Add(o);
                }
            List<GameObject> res = new List<GameObject>();
            foreach (IGameObject o in all) { GameObject go = o as GameObject; if (go != null && op.IsObjectValidForAnAdventureCollectibleMaptag(go)) res.Add(go); }
            return res;
        }

        public class CfoHook
        {
            public List<GameObject> CollHook()
            {
                int[] c = PatchCounters();
                if (!SwOn(kSwCfo) || OnWorker()) { c[kCfoWould]++; return CollOrig(); }
                try { List<GameObject> r = CfoBuild((Opportunity)(object)this); c[kCfoFixed]++; return r; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCfoErrors]++; return CollOrig(); }
            }
            public List<GameObject> CollOrig() { return null; } // receives Opportunity.CollectiblesForOpp's body
        }

        // CollectiblesCheck (repro collectiblesdedup-force, docs/3906):
        //   run     the gather rule on a fixture (two groups sharing objects: first occurrence and order kept)
        //   force   for every opportunity of every household Sim: CollectiblesForOpp 20 times (through the hook when on),
        //           timed, and the answer compared item by item with EA's body written out (CfoEaBuild) (mismatches 0 = sane). Always
        //           also times a gather of the world's rocks, gems, metals and insects twice (EA's O(n^2) loop vs the
        //           set, same list); with no opportunity open (opps 0) the verdict comes from that timing alone.
        //           Line "collectibles force (switch on|off): opps <k>, objects <n>, calls <c>, us <t>, ea us <e>, set us <s>,
        //           would +<a>, fixed +<b>, errors +<x>, mismatches <m>; verdict: BROKEN|FIXED|NOBUG"
        //   result  "collectibles result (switch on|off): would 37040=, fixed 37041=, errors 37042=, gathered 37043=, mismatches 37044="
        public static object CollectiblesCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("collectiblesdedup");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 37040=" + c[kCfoWould] + ", fixed 37041=" + c[kCfoFixed] + ", errors 37042=" + c[kCfoErrors] + ", gathered 37043=" + c[kCfoGathered] + ", mismatches 37044=" + c[kCfoMismatch];
            if (what == "result") { string line = "collectibles result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                string a = "a", b = "b", d = "d";
                List<string> g = CfoGather(new IEnumerable<string>[] { new string[] { a, b }, null, new string[] { b, d, a } });
                bool rows = g.Count == 3 && ReferenceEquals(g[0], a) && ReferenceEquals(g[1], b) && ReferenceEquals(g[2], d);
                return "collectibles check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "collectibles <run|force|result>";
            // world collectibles, EA's loop vs the set (timing of the gather alone)
            IEnumerable<IGameObject>[] groups = { CfoQuery(OpportunityTargetInteractionItemTypes.Rock), CfoQuery(OpportunityTargetInteractionItemTypes.Gem),
                CfoQuery(OpportunityTargetInteractionItemTypes.Metal), CfoQuery(OpportunityTargetInteractionItemTypes.Insect) };
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Start();
            List<IGameObject> ea = new List<IGameObject>();
            for (int k = 0; k < 2; k++) foreach (IEnumerable<IGameObject> grp in groups) foreach (IGameObject o in grp) if (!ea.Contains(o)) ea.Add(o);
            t.Stop();
            float eaUs = t.GetElapsedTimeFloat();
            t.Restart();
            List<IGameObject> set = CfoGather(new IEnumerable<IGameObject>[] { groups[0], groups[1], groups[2], groups[3], groups[0], groups[1], groups[2], groups[3] });
            t.Stop();
            float setUs = t.GetElapsedTimeFloat();
            int mm = ea.Count == set.Count ? 0 : 1;
            for (int i = 0; mm == 0 && i < ea.Count; i++) if (!ReferenceEquals(ea[i], set[i])) mm = 1;
            // real opportunities
            int w0 = c[kCfoWould], f0 = c[kCfoFixed], e0 = c[kCfoErrors], opps = 0, calls = 0;
            t.Restart();
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.OpportunityManager == null || s.Household == null || s.Household != Sims3.Gameplay.CAS.Household.ActiveHousehold) continue;
                foreach (Opportunity op in s.OpportunityManager.List)
                {
                    if (op == null || op.SharedData == null || op.SharedData.mRequiredItems == null) continue;
                    opps++;
                    List<GameObject> got = null;
                    for (int r = 0; r < 20; r++) { got = op.CollectiblesForOpp(); calls++; }
                    List<GameObject> want = CfoEaBuild(op);
                    bool same = got != null && want != null && got.Count == want.Count;
                    for (int i = 0; same && i < want.Count; i++) same = ReferenceEquals(got[i], want[i]);
                    if (!same) mm++;
                }
            }
            t.Stop();
            c[kCfoMismatch] += mm;
            int dw = c[kCfoWould] - w0, df = c[kCfoFixed] - f0, de = c[kCfoErrors] - e0;
            string v = de > 0 || mm > 0 ? "NOBUG"
                : opps == 0 ? (ea.Count > 0 && setUs < eaUs ? (on ? "FIXED" : "BROKEN") : "NOBUG")
                : !on && dw >= calls && df == 0 ? "BROKEN" : on && df >= calls && dw == 0 ? "FIXED" : "NOBUG";
            return "collectibles force " + sw + ": opps " + opps + ", objects " + ea.Count + ", calls " + calls + ", us " + t.GetElapsedTimeFloat().ToString("F0")
                + ", ea us " + eaUs.ToString("F0") + ", set us " + setUs.ToString("F0") + ", would +" + dw + ", fixed +" + df + ", errors +" + de + ", mismatches " + mm + "; verdict: " + v;
        }
    }
}

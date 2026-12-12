using System.Collections.Generic;
using Sims3.Gameplay.DreamsAndPromises;

namespace Ts3Fixes
{
    // Diagnostic (docs/924 §6, log only): time per wish feedback call, by primitive. Runs only while event_cost timing is on
    // (switch eventcost), inside the shared wish feedback hook (Wishes86.cs W86FeedbackHook); off: one switch read per call.
    // reflect_call Ts3Fixes.Fixes.WishFeedbackCost "reset" | "top". Changes no game state.
    // shortcut: inclusive time, so a feedback that sends an event also holds the nested feedbacks; upgrade if they matter.
    public static partial class Fixes
    {
        static readonly Dictionary<uint, long[]> sWfc = new Dictionary<uint, long[]>();  // primitive id: calls, total us, max us, completions
        static readonly Dictionary<uint, string> sWfcNames = new Dictionary<uint, string>();

        static void WfcAdd(ActiveDreamNode n, uint us, bool done)
        {
            if (n == null) return;
            uint id = n.PrimitiveId;
            long[] a;
            if (!sWfc.TryGetValue(id, out a))
            {
                sWfc[id] = a = new long[4];
                string nm = null;
                try { nm = n.PrimitiveName; } catch { }
                sWfcNames[id] = (nm ?? "?") + (n.IsVisible ? "" : " (hidden)");
            }
            a[0]++; a[1] += us; if (us > a[2]) a[2] = us; if (done) a[3]++;
        }

        public static string WishFeedbackCost(string mode)
        {
            if (mode == "reset") { sWfc.Clear(); sWfcNames.Clear(); return "wishfeedbackcost: reset"; }
            List<KeyValuePair<uint, long[]>> l = new List<KeyValuePair<uint, long[]>>(sWfc);
            l.Sort(delegate(KeyValuePair<uint, long[]> x, KeyValuePair<uint, long[]> y) { return y.Value[1].CompareTo(x.Value[1]); });
            long calls = 0, us = 0;
            foreach (KeyValuePair<uint, long[]> kv in l) { calls += kv.Value[0]; us += kv.Value[1]; }
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishfeedbackcost: calls ").Append(calls)
                .Append(", total ms ").Append(us / 1000).Append(", primitives ").Append(l.Count);
            for (int i = 0; i < l.Count && i < 25; i++)
            {
                long[] a = l[i].Value;
                b.Append("; ").Append(sWfcNames[l[i].Key]).Append(": calls ").Append(a[0]).Append(", ms ").Append(a[1] / 1000)
                    .Append(", us/call ").Append(a[1] / a[0]).Append(", max ").Append(a[2]).Append(", completed ").Append(a[3]);
            }
            return b.ToString();
        }
    }
}

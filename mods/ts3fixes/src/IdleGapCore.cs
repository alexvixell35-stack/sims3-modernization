using System;
using System.Collections.Generic;
using System.Text;

namespace Ts3Fixes
{
    // idlegap census rules (docs/935), no game types: the bucket a household Sim's sample falls in, per-scope sim-time
    // totals, the wait-loop callers, and stuck spells. IdleGap.cs reads the Sim's state and feeds Classify / Add.
    public sealed class IdleGapCore
    {
        // buckets; Busy and Walk are acting, the rest is dead time
        public const int kBusy = 0, kWalk = 1, kAutoOff = 2, kDelay = 3, kManager = 4, kReady = 5, kStart = 6, kPosture = 7,
            kWaitSocial = 8, kWaitLine = 9, kWaitOther = 10, kSync = 11, kBuckets = 12;
        public static readonly string[] Names = { "busy", "walk", "empty-autooff", "empty-delay", "empty-manager", "empty-ready",
            "head-start", "posture", "wait-social", "wait-line", "wait-other", "wait-partner" };
        public const int kScopes = 2;  // 0 = active (selected) Sim, 1 = other household Sims

        // One sample's state. empty: no queue entry; head: an entry but none active yet; transition: a posture transition
        // runs; routing: the Sim walks; waitLoop: LoopIdle ran inside the running interaction lately (waitKind 1 social,
        // 2 line, 3 other); syncWait: the running interaction waits for its partner's linked half.
        public static int Classify(bool empty, bool autoOn, bool inManager, bool eaNow, bool head, bool transition, bool routing,
            int waitKind, bool syncWait)
        {
            if (empty)
            {
                if (!autoOn) return kAutoOff;
                if (inManager) return kManager;
                return eaNow ? kReady : kDelay;
            }
            if (transition) return kPosture;
            if (!head) return kStart;
            if (routing) return kWalk;
            if (waitKind == 1) return kWaitSocial;
            if (waitKind == 2) return kWaitLine;
            if (waitKind == 3) return kWaitOther;
            if (syncWait) return kSync;
            return kBusy;
        }

        public static bool IsDead(int b) { return b >= kAutoOff; }

        // wait-loop caller -> 1 social, 2 line, 3 other
        public static int WaitKind(string typeName, string ns)
        {
            if (typeName == null) return 3;
            if (typeName == "SimQueue") return 2;
            if (ns != null && ns.EndsWith("Socializing", StringComparison.Ordinal)) return 1;
            if (typeName.StartsWith("Social", StringComparison.Ordinal)) return 1;
            return 3;
        }

        public readonly double[,] Min = new double[kScopes, kBuckets];  // sim-minutes per scope and bucket
        public readonly int[] Started = new int[kScopes];  // distinct running heads seen (actions started)
        public readonly Dictionary<string, double> Callers = new Dictionary<string, double>();  // wait-loop caller -> sim-min
        public readonly Dictionary<string, double> Heads = new Dictionary<string, double>();    // dead bucket + head type -> sim-min
        public int StuckSpells, StuckOpen;
        public double LongestDeadMin;
        public string LongestDead = "";
        public double StuckMin = 60;  // a dead spell this long counts as stuck once

        sealed class SimState { public int Bucket = -1; public double DeadMin; public object Head; public bool Stuck; }
        readonly Dictionary<ulong, SimState> mSims = new Dictionary<ulong, SimState>();

        public void Reset()
        {
            Array.Clear(Min, 0, Min.Length); Array.Clear(Started, 0, Started.Length);
            Callers.Clear(); Heads.Clear(); mSims.Clear();
            StuckSpells = 0; StuckOpen = 0; LongestDeadMin = 0; LongestDead = "";
        }

        public void ClearOpen() { mSims.Clear(); }

        // one sample of one Sim; head = the running head (identity only), headName its type for the dead-time table,
        // caller = the wait loop's caller ("" if none)
        public void Add(ulong sim, int scope, int bucket, double minutes, object head, string headName, string caller, string who)
        {
            if (scope < 0 || scope >= kScopes || bucket < 0 || bucket >= kBuckets) return;
            Min[scope, bucket] += minutes;
            SimState s;
            if (!mSims.TryGetValue(sim, out s))
            {
                if (mSims.Count >= 64) mSims.Clear();  // household Sims only; bounded anyway
                s = new SimState(); mSims[sim] = s;
            }
            if (head != null && head != s.Head) { Started[scope]++; s.Head = head; }  // head = the active head only
            if (IsDead(bucket))
            {
                if (caller != null && caller.Length > 0) Bump(Callers, caller, minutes);
                Bump(Heads, Names[bucket] + " " + (headName != null && headName.Length > 0 ? headName : "-"), minutes);
                s.DeadMin += minutes;
                if (s.DeadMin > LongestDeadMin) { LongestDeadMin = s.DeadMin; LongestDead = who + " in " + Names[bucket] + (headName != null && headName.Length > 0 ? " " + headName : ""); }
                if (!s.Stuck && s.DeadMin >= StuckMin) { s.Stuck = true; StuckSpells++; }
            }
            else s.DeadMin = 0;
            if (!IsDead(bucket)) s.Stuck = false;
            s.Bucket = bucket;
            int open = 0;
            foreach (SimState x in mSims.Values) if (x.Stuck) open++;
            StuckOpen = open;
        }

        static void Bump(Dictionary<string, double> d, string k, double v)
        {
            double o;
            if (d.Count >= 512 && !d.ContainsKey(k)) k = "(other)";
            d.TryGetValue(k, out o); d[k] = o + v;
        }

        public double SimHours(int scope)
        {
            double t = 0;
            for (int b = 0; b < kBuckets; b++) t += Min[scope, b];
            return t / 60.0;
        }

        // dead sim-seconds per Sim-hour and actions started per Sim-hour, one scope or both (-1)
        public string Report(int scope)
        {
            double[] m = new double[kBuckets];
            int started = 0;
            for (int s = 0; s < kScopes; s++)
            {
                if (scope >= 0 && s != scope) continue;
                for (int b = 0; b < kBuckets; b++) m[b] += Min[s, b];
                started += Started[s];
            }
            double total = 0, dead = 0;
            for (int b = 0; b < kBuckets; b++) { total += m[b]; if (IsDead(b)) dead += m[b]; }
            double h = total / 60.0;
            StringBuilder sb = new StringBuilder();
            sb.Append("sim-h ").Append(h.ToString("0.0"));
            if (h <= 0) return sb.ToString();
            sb.Append(", dead s/sim-h ").Append((dead * 60.0 / h).ToString("0")).Append(" (").Append((100.0 * dead / total).ToString("0.0")).Append(" %)");
            sb.Append(", started/sim-h ").Append((started / h).ToString("0.00"));
            for (int b = 0; b < kBuckets; b++)
                if (m[b] > 0) sb.Append(", ").Append(Names[b]).Append(' ').Append((m[b] * 60.0 / h).ToString("0"));
            return sb.ToString();
        }

        public static string Top(Dictionary<string, double> d, int n)
        {
            List<KeyValuePair<string, double>> l = new List<KeyValuePair<string, double>>(d);
            l.Sort(delegate (KeyValuePair<string, double> a, KeyValuePair<string, double> b) { return b.Value.CompareTo(a.Value); });
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < l.Count && i < n; i++)
            {
                if (i > 0) sb.Append("; ");
                sb.Append(l[i].Key).Append(' ').Append(l[i].Value.ToString("0.0"));
            }
            return sb.ToString();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace Ts3Fixes
{
    // Game-independent part of lazyprobe (LZ-1 of docs/340 §6.5, docs/920): the far-lot sample table, the per-site query
    // counters, the sampling budget and the report lines. Read-only by design: it only stores what the caller measured.
    // Self-check: tools/selftest/lazyprobe.
    public static class LazyProbeCore
    {
        // [estimated] memory per instantiated object, docs/344 §5: native block + side data + proxy + GameObject + interactions.
        // shortcut: one range for every class (no per-object size reader exists; docs/362 reads main-heap totals only); replace
        // with a measured per-class size if LZ-8's A/B gives one
        public const double kKbLo = 2.0, kKbHi = 4.5;
        public const int kLotsPerPass = 4;    // budget: lots sampled per one-sim-minute pass
        public const int kSummaryMin = 60;    // one summary line per this many sim-minutes
        public const int kLotLines = 400, kSummaryLines = 200, kTop = 10;  // log caps per world load / table rows per block

        // Query families. objects-all and objects-count are docs/356 RX-2 families (column `family` of
        // docs/data/world-query-census.csv; a site joins the census by family + type name). lot-scoped is not an RX-2 site
        // (it names its lot, docs/344 §3.3 rule 1) but is what a lazy far lot would have to answer, so it is counted too.
        public const int kAll = 0, kCount = 1, kLot = 2, kFamilies = 3;
        static readonly string[] sFam = { "objects-all", "objects-count", "lot-scoped" };
        public static string Family(int f) { return f >= 0 && f < kFamilies ? sFam[f] : "family " + f; }

        public sealed class LotRec { public bool Far; public int Objects; public float Dist; public Dictionary<Type, int> ByClass; }
        public sealed class Site { public long Calls, FarCalls; }

        static readonly Dictionary<ulong, LotRec> sLots = new Dictionary<ulong, LotRec>();
        static readonly Dictionary<Type, Site>[] sSites = { new Dictionary<Type, Site>(), new Dictionary<Type, Site>(), new Dictionary<Type, Site>() };
        public static int Cursor, Passes, Sampled;

        public static void Reset()
        {
            sLots.Clear();
            for (int f = 0; f < kFamilies; f++) sSites[f].Clear();
            Cursor = 0; Passes = 0; Sampled = 0;
        }

        // Budget: the next at most `budget` indices of a list of n lots, in order; the cursor goes back to 0 after the last
        // one (the caller takes a fresh lot list whenever Cursor is 0). A shorter list than last time starts again at 0.
        public static int[] Batch(int n, int budget)
        {
            Passes++;
            if (Cursor >= n) Cursor = 0;
            int k = Math.Max(0, Math.Min(budget, n - Cursor));
            int[] r = new int[k];
            for (int i = 0; i < k; i++) r[i] = Cursor + i;
            Cursor += k;
            if (Cursor >= n) Cursor = 0;
            return r;
        }

        // Store one lot's sample; true = the lot is far now and was not far (or not known) before: the caller logs its line.
        public static bool Put(ulong id, LotRec r)
        {
            LotRec old;
            bool was = sLots.TryGetValue(id, out old) && old.Far;
            sLots[id] = r;
            Sampled++;
            return r.Far && !was;
        }
        public static void Drop(ulong id) { sLots.Remove(id); }
        public static bool IsFar(ulong id) { LotRec r; return sLots.TryGetValue(id, out r) && r.Far; }

        public static void Count(int family, Type t, bool far)
        {
            Dictionary<Type, Site> d = sSites[family];
            Site s;
            if (!d.TryGetValue(t, out s)) d[t] = s = new Site();
            s.Calls++;
            if (far) s.FarCalls++;
        }

        // ---- report -------------------------------------------------------------------------------------------------------

        public sealed class Totals
        {
            public int Lots, FarLots, FarObjects, Sites, FarClasses;
            public long WorldCalls, WorldHits, LotCalls, LotHits;
            public double MbLo, MbHi;
            public Dictionary<Type, int> ByClass = new Dictionary<Type, int>();
            public Dictionary<Type, int> LotsByClass = new Dictionary<Type, int>();
            public Dictionary<Type, int> Inst = new Dictionary<Type, int>();
        }

        // Far objects a world query of type q returns: the far classes q is assignable from (q is the class, a base class or an
        // interface of it). [inferred from the sampled far classes; a far lot's sample is as old as the sampler's cycle]
        public static int FarInstances(Totals t, Type q)
        {
            int n;
            return t.Inst.TryGetValue(q, out n) ? n : 0;
        }

        // every base class and interface of each far class, once per report (a site lookup is then one dictionary read)
        static void Ancestors(Totals t)
        {
            foreach (KeyValuePair<Type, int> e in t.ByClass)
            {
                for (Type b = e.Key; b != null; b = b.BaseType) Add(t.Inst, b, e.Value);
                foreach (Type i in e.Key.GetInterfaces()) Add(t.Inst, i, e.Value);
            }
        }
        static void Add(Dictionary<Type, int> d, Type k, int n) { int v; d.TryGetValue(k, out v); d[k] = v + n; }

        // A world-query call "hits" far lots when its answer holds at least one far object; a lot-scoped call when its lot is far.
        public static long Hits(Totals t, int family, Type q, Site s)
        {
            if (family == kLot) return s.FarCalls;
            return FarInstances(t, q) > 0 ? s.Calls : 0;
        }

        public static Totals Sum()
        {
            Totals t = new Totals();
            foreach (LotRec r in sLots.Values)
            {
                t.Lots++;
                if (!r.Far) continue;
                t.FarLots++; t.FarObjects += r.Objects;
                if (r.ByClass == null) continue;
                foreach (KeyValuePair<Type, int> e in r.ByClass) { Add(t.ByClass, e.Key, e.Value); Add(t.LotsByClass, e.Key, 1); }
            }
            t.FarClasses = t.ByClass.Count;
            Ancestors(t);
            t.MbLo = t.FarObjects * kKbLo / 1024.0; t.MbHi = t.FarObjects * kKbHi / 1024.0;
            for (int f = 0; f < kFamilies; f++)
                foreach (KeyValuePair<Type, Site> e in sSites[f])
                {
                    t.Sites++;
                    long h = Hits(t, f, e.Key, e.Value);
                    if (f == kLot) { t.LotCalls += e.Value.Calls; t.LotHits += h; }
                    else { t.WorldCalls += e.Value.Calls; t.WorldHits += h; }
                }
            return t;
        }

        static string R(double count, double min) { return (min > 0 ? count / min : 0).ToString("0.00"); }
        static string Mb(double lo, double hi) { return lo.ToString("0.00") + "-" + hi.ToString("0.00") + " MB"; }

        sealed class SiteRow { public int F; public Type T; public Site S; public long H; public int Inst; }

        static List<SiteRow> Rows(Totals t)
        {
            List<SiteRow> l = new List<SiteRow>();
            for (int f = 0; f < kFamilies; f++)
                foreach (KeyValuePair<Type, Site> e in sSites[f])
                {
                    SiteRow r = new SiteRow(); r.F = f; r.T = e.Key; r.S = e.Value; r.H = Hits(t, f, e.Key, e.Value);
                    r.Inst = f == kLot ? 0 : FarInstances(t, e.Key);
                    l.Add(r);
                }
            // most far hits first, then most calls; name last so the order is stable
            l.Sort(delegate(SiteRow a, SiteRow b)
            {
                int c = b.H.CompareTo(a.H);
                if (c == 0) c = b.S.Calls.CompareTo(a.S.Calls);
                return c != 0 ? c : string.CompareOrdinal(a.T.Name, b.T.Name);
            });
            return l;
        }

        static List<KeyValuePair<Type, int>> TopClasses(Totals t)
        {
            List<KeyValuePair<Type, int>> l = new List<KeyValuePair<Type, int>>(t.ByClass);
            l.Sort(delegate(KeyValuePair<Type, int> a, KeyValuePair<Type, int> b)
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : string.CompareOrdinal(a.Key.Name, b.Key.Name);
            });
            return l;
        }

        static string Head(string head, Totals t, double simMin, string world, int lotsInWorld)
        {
            return head + world + ", sim-min " + simMin.ToString("0.0") + ", lots " + lotsInWorld + " sampled " + t.Lots
                + " far " + t.FarLots + ", far objects " + t.FarObjects + " (" + t.FarClasses + " classes), at stake " + Mb(t.MbLo, t.MbHi)
                + " [est], world queries " + t.WorldCalls + " (" + R(t.WorldCalls, simMin) + "/sim-min) far hits " + t.WorldHits + " (" + R(t.WorldHits, simMin)
                + "/sim-min), lot queries " + t.LotCalls + " (" + R(t.LotCalls, simMin) + "/sim-min) far " + t.LotHits + " (" + R(t.LotHits, simMin) + "/sim-min)";
        }

        // One line (DiagLine keeps 470 characters): totals, the top 3 classes and the top 2 sites.
        public static string Summary(double simMin, string world, int lotsInWorld)
        {
            Totals t = Sum();
            StringBuilder b = new StringBuilder(Head("lazyprobe: summary world ", t, simMin, world, lotsInWorld));
            List<KeyValuePair<Type, int>> cl = TopClasses(t);
            b.Append("; top classes");
            for (int i = 0; i < cl.Count && i < 3; i++) b.Append(i == 0 ? " " : ", ").Append(cl[i].Key.Name).Append(' ').Append(cl[i].Value);
            List<SiteRow> rows = Rows(t);
            b.Append("; top sites");
            for (int i = 0; i < rows.Count && i < 2; i++) b.Append(i == 0 ? " " : ", ").Append(Family(rows[i].F)).Append(' ').Append(rows[i].T.Name).Append(' ').Append(R(rows[i].H, simMin));
            return b.ToString();
        }

        // The final table: the totals line, then kTop rows each of classes, sites and lots (lot ids only, the join key of the
        // clouded census lines `cloudedcensus lot=0x<16 hex>`, docs/370 P1).
        public static List<string> Table(double simMin, string world, int lotsInWorld)
        {
            Totals t = Sum();
            List<string> o = new List<string>();
            o.Add(Head("lazyprobe: table world ", t, simMin, world, lotsInWorld));
            o.Add("lazyprobe: bytes [estimated] " + kKbLo.ToString("0.0") + "-" + kKbHi.ToString("0.0") + " KB per object (docs/344 5, no per-object size reader); hits: world query = answer holds a far object (class table), lot query = its lot is far");
            List<KeyValuePair<Type, int>> cl = TopClasses(t);
            for (int i = 0; i < cl.Count && i < kTop; i++)
            {
                int lots; t.LotsByClass.TryGetValue(cl[i].Key, out lots);
                o.Add("lazyprobe: class " + cl[i].Key.Name + " far objects " + cl[i].Value + " on " + lots + " far lots, " + Mb(cl[i].Value * kKbLo / 1024.0, cl[i].Value * kKbHi / 1024.0) + " [estimated]");
            }
            List<SiteRow> rows = Rows(t);
            for (int i = 0; i < rows.Count && i < kTop; i++)
            {
                SiteRow r = rows[i];
                o.Add("lazyprobe: site " + Family(r.F) + " " + r.T.Name + " calls " + r.S.Calls + " (" + R(r.S.Calls, simMin) + "/sim-min), far hits " + r.H
                    + " (" + R(r.H, simMin) + "/sim-min)" + (r.F == kLot ? "" : ", far instances " + r.Inst));
            }
            List<KeyValuePair<ulong, LotRec>> lots2 = new List<KeyValuePair<ulong, LotRec>>();
            foreach (KeyValuePair<ulong, LotRec> e in sLots) if (e.Value.Far) lots2.Add(e);
            lots2.Sort(delegate(KeyValuePair<ulong, LotRec> a, KeyValuePair<ulong, LotRec> b)
            {
                int c = b.Value.Objects.CompareTo(a.Value.Objects);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });
            for (int i = 0; i < lots2.Count && i < kTop; i++) o.Add(LotLine("top ", lots2[i].Key, lots2[i].Value));
            return o;
        }

        // Per-lot line, joinable with `cloudedcensus lot=0x<16 hex>` by the lot id (no names).
        public static string LotLine(string what, ulong id, LotRec r)
        {
            return "lazyprobe: " + what + "lot=0x" + id.ToString("X16") + " objects " + r.Objects + " classes " + (r.ByClass == null ? 0 : r.ByClass.Count)
                + ", " + (r.Objects * kKbLo).ToString("0") + "-" + (r.Objects * kKbHi).ToString("0") + " KB [estimated], edge " + (int)r.Dist + " m";
        }
    }
}

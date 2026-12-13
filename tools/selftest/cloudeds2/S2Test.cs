using System;
using System.Collections.Generic;

// Offline equivalence check of docs/389 S2. run.ts pastes MtSweep (CloudedMapTag.cs) and CbLotIds (CloudedBorn.cs) into
// Ts3Fixes.Host below. MtSweep with the Gen / add gate must leave the reattach list exactly as the ungated sweep every frame
// does, over random add / page-in / re-cloud sequences (also when a reattach adds a tag); CbLotIds must equal the per-index
// LotObject loop (ic version 8, older native, a count that moved between LotCount and LotObjects).
namespace Ts3Fixes
{
    class MapTag { }
    class MtRec { public ulong Lot; }
    static class Nat
    {
        public static HashSet<ulong> Set = new HashSet<ulong>();
        public static uint G; public static int Ver = 8;
        public static List<ulong> Vec = new List<ulong>();
        public static int Skew;   // LotObjects answers Vec.Count + Skew (a vector that moved between the two calls)
    }
    static class CloudedIc
    {
        public static bool IcV8() { return Nat.Ver >= 8; }
        public static uint Gen() { return IcV8() ? Nat.G : 0; }
        public static int LotCount(uint lo, uint hi) { return Nat.Vec.Count; }
        public static ulong LotObject(uint lo, uint hi, int i) { return i < Nat.Vec.Count ? Nat.Vec[i] : 0; }
        public static int LotObjects(uint lo, uint hi, ulong[] buf)
        {
            if (!IcV8() || buf == null) return -1;
            for (int i = 0; i < Nat.Vec.Count && i < buf.Length; i++) buf[i] = Nat.Vec[i] + (ulong)(Nat.Skew != 0 ? 1000 : 0);
            return Nat.Vec.Count + Nat.Skew;
        }
    }
    static partial class Host
    {
        static readonly Dictionary<MapTag, MtRec> sMt = new Dictionary<MapTag, MtRec>();
        static bool sRhPaging; static bool OnWorker() { return false; }
        static long CbNowUs() { return 0; }
        static void CxSkip(string s) { }
        static void CxAdd(string s, long a, long b, long c, long d) { }
        static uint Lo(ulong v) { return (uint)v; }
        static uint Hi(ulong v) { return (uint)(v >> 32); }
        static int CbIndex(ulong id) { return Nat.Set.Contains(id) ? 0 : -1; }
        static Random sR;
        static bool sAddInReattach;
        // as CloudedMapTag.cs MtReattachLot / MtAttach with lotIn: every tag of the lot leaves the list (a dangling one may make EA add a
        // new tag; here sometimes a new clouded record joins, as MtNeed / MtAddPending can)
        static void MtReattachLot(ulong lot, bool lotIn)
        {
            List<MapTag> hit = new List<MapTag>();
            foreach (KeyValuePair<MapTag, MtRec> kv in sMt) if (kv.Value.Lot == lot) hit.Add(kv.Key);
            foreach (MapTag t in hit) sMt.Remove(t);
            if (sAddInReattach && sR.Next(4) == 0) { MtRec r = new MtRec(); r.Lot = (ulong)sR.Next(1, 9); sMt[new MapTag()] = r; sMtAdds++; }
        }
        static void Add(ulong lot) { MtRec r = new MtRec(); r.Lot = lot; sMt[new MapTag()] = r; sMtAdds++; }

        static string Key() { List<string> l = new List<string>(); foreach (MtRec r in sMt.Values) l.Add(r.Lot.ToString()); l.Sort(); return string.Join(",", l.ToArray()); }

        static int Main()
        {
            int bad = 0;
            // MtSweep: the gated sweep never leaves a tag whose lot is out (the ungated sweep's fixed point), frame by frame
            for (int seed = 1; seed <= 300; seed++)
            {
                sR = new Random(seed); sMt.Clear(); sMtSwAdds = -1; sMtAdds = 0; Nat.Set.Clear(); Nat.G = 0; Nat.Ver = seed % 7 == 0 ? 6 : 8;
                sAddInReattach = seed % 3 == 0;
                for (ulong l = 1; l <= 8; l++) if (sR.Next(2) == 0) { Nat.Set.Add(l); Nat.G++; }
                for (int f = 0; f < 200; f++)
                {
                    int op = sR.Next(6);
                    ulong lot = (ulong)sR.Next(1, 9);
                    if (op == 0) Add(lot);   // a tag of a lot clouds (or of a lot that is in: next sweep reattaches it)
                    else if (op == 1 && Nat.Set.Remove(lot)) Nat.G++;   // page-in by any path
                    else if (op == 2 && Nat.Set.Add(lot)) Nat.G++;   // re-cloud
                    MtSweep();
                    // after every sweep no tag sits on a lot that is in (what r2j's sweep every frame guarantees); a tag a reattach
                    // added inside the sweep may, until the next frame's sweep (r2j: the same frame lag)
                    bool stale = false;
                    foreach (MtRec r in sMt.Values) if (CbIndex(r.Lot) < 0) stale = true;
                    if (stale && sAddInReattach) { sAddInReattach = false; MtSweep(); sAddInReattach = true; stale = false; foreach (MtRec r in sMt.Values) if (CbIndex(r.Lot) < 0) stale = true; }
                    if (stale) { bad++; Console.WriteLine("FAIL maptag stale seed " + seed + " frame " + f + " left " + Key()); goto next; }
                }
                next:;
            }
            // CbLotIds = the per-index loop
            for (int seed = 1; seed <= 100; seed++)
            {
                Random r = new Random(seed);
                Nat.Vec.Clear(); int n0 = r.Next(0, 40); for (int i = 0; i < n0; i++) Nat.Vec.Add(r.Next(3) == 0 ? 0UL : (ulong)r.Next(1, 1 << 30));
                Nat.Ver = seed % 4 == 0 ? 6 : 8; Nat.Skew = seed % 5 == 0 ? 1 : 0;
                int n; ulong[] a = CbLotIds(0x6C11001C0000000Cul, out n);
                bool eq = n == Nat.Vec.Count && a.Length == n;
                for (int i = 0; eq && i < n; i++) eq = a[i] == Nat.Vec[i];
                if (!eq) { bad++; Console.WriteLine("FAIL lotids seed " + seed + " ver " + Nat.Ver + " skew " + Nat.Skew); }
            }
            Console.WriteLine(bad == 0 ? "cloudeds2: maptag 300 seeds + lotids 100 ok" : "cloudeds2: " + bad + " FAIL");
            return bad == 0 ? 0 : 1;
        }
    }
}

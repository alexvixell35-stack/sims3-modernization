using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FS-12 of docs/340 §6.3 (2026-12-04): the rules of FarSimVisit.cs without game types, checked offline by
    // tools/selftest/farsimvisit. Units: sim ticks, ms of real time (the prebuild lead only), ids. No float, no clock, no
    // random source: the visit order comes from FarSimModel's draw.
    //   - visits live: candidates (a parked Sim whose modelled venue trip ends at a lot near a viewer) are taken in draw
    //     order (slot SlotVisitLive, ties by id), each while its lot had fewer than VisitLotMax and the town fewer than
    //     VisitsPerHour visit go-lives in the last sim hour. Both caps need ME-10 (EA's visit-rate baseline).
    //   - prebuild: one build per Sim per park episode (Mark), dropped at the restore (Take: a hit) or when the Sim is no
    //     longer parked (Keep).
    //   - household visit pushes due at the visit hour (T16 + PrebuildMin): id -> due tick, taken once.
    public sealed class FarSimVisitCore
    {
        public const ulong SlotVisitLive = 8;  // after docs/911's slot 7 (venueGap); orders go-lives only, not F(t), so no model version bump
        public int VisitLotMax = 4;       // needs ME-10: per venue lot and sim hour; first value = the lowest DesiredNumSims cap of EA's meta autonomy (docs/347 §2.3 step 3)
        public int VisitsPerHour = 10;    // needs ME-10: town-wide per sim hour; first value = the 10-Sim visitor burst (docs/324 §6.1, docs/325)
        public int PrebuildLeadMs = 4000; // 2 x RingLeadMs: docs/355 §2.6 leaves a factor of 4 over a restore [inferred]
        public int LoadMarginCm = 5000;   // GapM (docs/355 §2.3): a Sim this close to R_far of a load viewer gets no dwell credit

        public struct Cand
        {
            public ulong Id, Lot, Key;
            public Cand(ulong id, ulong lot, ulong key) { Id = id; Lot = lot; Key = key; }
        }

        readonly List<long> mAt = new List<long>();    // accepted visit go-lives of the last sim hour, oldest first
        readonly List<ulong> mLot = new List<ulong>();
        readonly Dictionary<ulong, bool> mBuilt = new Dictionary<ulong, bool>();
        readonly Dictionary<ulong, long> mDue = new Dictionary<ulong, long>();

        public int InHour { get { return mAt.Count; } }
        public int Built { get { return mBuilt.Count; } }
        public int DueCount { get { return mDue.Count; } }

        public int LotCount(ulong lot) { int n = 0; foreach (ulong l in mLot) if (l == lot) n++; return n; }

        // The accepted candidates, in draw order; capped = those held back by a cap.
        public List<Cand> Pick(List<Cand> c, long now, long hourTicks, out int capped)
        {
            int old = 0;
            while (old < mAt.Count && mAt[old] <= now - hourTicks) old++;
            mAt.RemoveRange(0, old); mLot.RemoveRange(0, old);
            List<Cand> s = new List<Cand>(c);
            s.Sort(delegate(Cand a, Cand b) { int t = a.Key.CompareTo(b.Key); return t != 0 ? t : a.Id.CompareTo(b.Id); });
            List<Cand> ok = new List<Cand>();
            capped = 0;
            foreach (Cand x in s)
            {
                if (mAt.Count >= VisitsPerHour || LotCount(x.Lot) >= VisitLotMax) { capped++; continue; }
                mAt.Add(now); mLot.Add(x.Lot); ok.Add(x);
            }
            return ok;
        }

        public bool IsBuilt(ulong id) { return mBuilt.ContainsKey(id); }
        public void Mark(ulong id) { mBuilt[id] = true; }
        public bool Take(ulong id) { return mBuilt.Remove(id); }

        // Drops every prebuilt id the predicate does not keep (no longer parked).
        public void Keep(Predicate<ulong> parked)
        {
            List<ulong> gone = null;
            foreach (ulong id in mBuilt.Keys) if (!parked(id)) (gone ?? (gone = new List<ulong>())).Add(id);
            if (gone != null) foreach (ulong id in gone) mBuilt.Remove(id);
        }

        public void Due(ulong id, long tick) { mDue[id] = tick; }

        // The ids due at now, id order, removed from the table; null when none.
        public List<ulong> TakeDue(long now)
        {
            List<ulong> l = null;
            foreach (KeyValuePair<ulong, long> e in mDue) if (e.Value <= now) (l ?? (l = new List<ulong>())).Add(e.Key);
            if (l == null) return null;
            l.Sort();
            foreach (ulong id in l) mDue.Remove(id);
            return l;
        }

        public void Clear() { mAt.Clear(); mLot.Clear(); mBuilt.Clear(); mDue.Clear(); }
    }
}

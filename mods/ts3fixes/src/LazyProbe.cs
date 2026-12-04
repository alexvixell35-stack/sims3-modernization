using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lazyprobe (LZ-1 of docs/340 §6.5, docs/920; default off, read-only, log and counters only): sizes what lazy
    // instantiation (docs/344) and the clouded progressive load (docs/370) would save on far lots, before either is built.
    //   - Far lot: the FarLight boundary rule of docs/350 / docs/358 without its dwell and never-far rows: not FarLotExempt
    //     (world, active, home lot, household / selected / unknown-scope Sim on it), not a houseboat lot, no Sim on it, and
    //     the nearest viewer (FarViewerDist: camera + household Sims) farther than FarObjModel.ParkEdgeM (200 m) from the
    //     lot's bounding circle. shortcut: rows X1-X12 of docs/350 §4.3 are not read, so the far set is an upper bound.
    //   - Sampler: a NeverPersisted alarm once a sim-minute samples LazyProbeCore.kLotsPerPass lots in turn (the whole town
    //     every ~lots/4 sim-minutes): far or not, and for a far lot its objects by class (lot.GetObjects<GameObject>, Sims
    //     left out). Bytes per object are [estimated] (LazyProbeCore.kKbLo / kKbHi, docs/344 §5).
    //   - Query hits: the RX-2 choke points of docs/356 §2.2, count only, the answer is never touched. New swaps on
    //     Sims3.SimIFace.Queries.GetObjects(Type) and CountObjects(Type) (families objects-all / objects-count); the
    //     lot-scoped GetObjects(Type, ulong) is counted inside SpatialCacheHook, its existing swap. Not hooked:
    //     GetGlobalObjects (lot-less objects, 3 load-time sites), range and room forms (not in the census).
    //   - Output: a "lazyprobe: lot=0x<16 hex>" line the first time a lot is seen far (joins `cloudedcensus lot=0x...` by
    //     lot id), a summary line every LazyProbeCore.kSummaryMin sim-minutes, and the table on LazyProbeDiag("table").
    //     Lot ids and class names only, no names of Sims, lots or players. Capped per world load.
    // Off: the hooks read one static bool and call EA's method; the alarm reads the switch once a sim-minute.
    // Counters [5272-5289]: [5272] passes, [5273] lots sampled, [5274] far lots (last report), [5275] far objects (last),
    // [5276] MB at stake low x10 (last, [estimated]), [5277] MB high x10, [5278] objects-all calls, [5279] objects-count
    // calls, [5280] lot-scoped calls, [5281] lot-scoped calls on far lots, [5282] world calls that hit far objects (last
    // report), [5283] sites (types per family) seen, [5284] far classes (last), [5285] summary lines, [5286] lot lines,
    // [5287] errors, [5288] world hooks in (0-2), [5289] longest pass us.
    public static partial class Fixes
    {
        const int kLz = 5272;
        static bool sLzOn, sLzSelf;
        static int sLzHooks, sLzLotLines, sLzSumLines, sLzErrors, sLzPassUs;
        static long sLzStart = -1, sLzLastSum, sLzAll, sLzCount, sLzLot, sLzLotFar;
        static ulong[] sLzIds = new ulong[0];
        static AlarmHandle sLzAlarm = AlarmHandle.kInvalidHandle;
        static StopWatch sLzWatch;

        static void ApplyLazyProbe()
        {
            sLzHooks = 0;
            if (Patch(typeof(Sims3.SimIFace.Queries), "GetObjects", new Type[] { typeof(Type) }, typeof(LzQueryHook), "AllHook", "AllOrig")) sLzHooks++;
            if (Patch(typeof(Sims3.SimIFace.Queries), "CountObjects", new Type[] { typeof(Type) }, typeof(LzQueryHook), "CountHook", "CountOrig")) sLzHooks++;
        }

        public static class LzQueryHook
        {
            public static Array AllHook(Type type)
            {
                if (sLzOn) LzCount(LazyProbeCore.kAll, type, 0);
                return AllOrig(type);
            }
            public static Array AllOrig(Type type) { return null; }  // receives Queries.GetObjects(Type)'s original header
            public static uint CountHook(Type type)
            {
                if (sLzOn) LzCount(LazyProbeCore.kCount, type, 0);
                return CountOrig(type);
            }
            public static uint CountOrig(Type type) { return 0; }  // receives Queries.CountObjects(Type)'s original header
        }

        // Count only, sim thread only (no table writes off it, docs/128 G-M3); the probe's own lot walk is not counted.
        static void LzCount(int family, Type type, ulong lotId)
        {
            if (sLzSelf || type == null || OnWorker()) return;
            try
            {
                bool far = family == LazyProbeCore.kLot && LazyProbeCore.IsFar(lotId);
                LazyProbeCore.Count(family, type, far);
                if (family == LazyProbeCore.kAll) sLzAll++; else if (family == LazyProbeCore.kCount) sLzCount++; else { sLzLot++; if (far) sLzLotFar++; }
            }
            catch (Exception) { sLzErrors++; }
        }

        // every world load (UfTpCleanupWorldLoad)
        static void LazyProbeWorldLoad()
        {
            sLzOn = false; sLzStart = -1; sLzLotLines = 0; sLzSumLines = 0; sLzIds = new ulong[0];
            LazyProbeCore.Reset();
            if (AlarmManager.Global == null) return;
            if (sLzAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sLzAlarm);
            sLzAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { try { LzPass(); } catch (Exception) { sLzErrors++; } },
                1f, TimeUnit.Minutes, "Ts3Fixes.LazyProbe", AlarmType.NeverPersisted, null);
        }

        static void LzPass()
        {
            bool on = ShortcutOn("lazyprobe");
            if (on && !sLzOn) { LazyProbeCore.Reset(); sLzAll = sLzCount = sLzLot = sLzLotFar = 0; sLzStart = sLzLastSum = SimClock.CurrentTicks; }
            sLzOn = on;
            if (!on) return;
            if (sLzWatch == null) { sLzWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); sLzWatch.Start(); }
            uint t0 = sLzWatch.GetElapsedTime();
            if (LazyProbeCore.Cursor == 0) sLzIds = LzLotIds();
            foreach (int i in LazyProbeCore.Batch(sLzIds.Length, LazyProbeCore.kLotsPerPass)) LzSample(sLzIds[i]);
            int us = (int)unchecked(sLzWatch.GetElapsedTime() - t0);
            if (us > sLzPassUs) sLzPassUs = us;
            long now = SimClock.CurrentTicks;
            if (SimClock.ConvertFromTicks(now - sLzLastSum, TimeUnit.Minutes) >= LazyProbeCore.kSummaryMin)
            {
                sLzLastSum = now;
                if (sLzSumLines < LazyProbeCore.kSummaryLines) { sLzSumLines++; DiagLine(LazyProbeCore.Summary(LzMinutes(), GameUtils.GetCurrentWorld().ToString(), sLzIds.Length)); }
                LzCounters(LazyProbeCore.Sum());
            }
            else LzCounters(null);
        }

        static ulong[] LzLotIds()
        {
            List<ulong> l = new List<ulong>();
            foreach (Lot lot in LotManager.AllLots) if (lot != null) l.Add(lot.LotId);
            return l.ToArray();
        }

        static void LzSample(ulong id)
        {
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null || lot.HasBeenDestroyed) { LazyProbeCore.Drop(id); return; }
                LazyProbeCore.LotRec r = new LazyProbeCore.LotRec();
                r.Far = LzFar(lot, out r.Dist);
                if (r.Far)
                {
                    r.ByClass = new Dictionary<Type, int>();
                    GameObject[] objs;
                    sLzSelf = true;
                    try { objs = lot.GetObjects<GameObject>(); }
                    finally { sLzSelf = false; }
                    foreach (GameObject g in objs)
                    {
                        if (g == null || g is Sim) continue;
                        r.Objects++;
                        Type t = g.GetType();
                        int k; r.ByClass.TryGetValue(t, out k); r.ByClass[t] = k + 1;
                    }
                }
                if (LazyProbeCore.Put(id, r) && sLzLotLines < LazyProbeCore.kLotLines) { sLzLotLines++; DiagLine(LazyProbeCore.LotLine("", id, r)); }
            }
            catch (Exception) { sLzErrors++; }
        }

        // Far by the FarLight boundary rule (see the header); dist = nearest viewer to the lot's bounding circle, -1 if not read.
        static bool LzFar(Lot lot, out float dist)
        {
            dist = -1f;
            if (FarLotExempt(lot) || lot.IsHouseboatLot() || lot.GetAllActorsCount() != 0) return false;
            Vector3 c; float r;
            UfLotShape(lot, SimClock.CurrentTicks, out c, out r);
            if (!(r > 0f)) return false;  // no corners: the lot's extent is unknown, never far (as FarLight)
            dist = FarViewerDist(c.x, c.y, c.z) - r;
            return dist > FarObjModel.ParkEdgeM;
        }

        static double LzMinutes() { return sLzStart < 0 ? 0 : SimClock.ConvertFromTicks(SimClock.CurrentTicks - sLzStart, TimeUnit.Minutes); }

        static void LzCounters(LazyProbeCore.Totals t)
        {
            int[] c = PatchCounters();
            c[kLz] = LazyProbeCore.Passes; c[kLz + 1] = LazyProbeCore.Sampled;
            if (t != null)
            {
                c[kLz + 2] = t.FarLots; c[kLz + 3] = t.FarObjects; c[kLz + 4] = (int)(t.MbLo * 10); c[kLz + 5] = (int)(t.MbHi * 10);
                c[kLz + 10] = (int)t.WorldHits; c[kLz + 11] = t.Sites; c[kLz + 12] = t.FarClasses;
            }
            c[kLz + 6] = (int)sLzAll; c[kLz + 7] = (int)sLzCount; c[kLz + 8] = (int)sLzLot; c[kLz + 9] = (int)sLzLotFar;
            c[kLz + 13] = sLzSumLines; c[kLz + 14] = sLzLotLines; c[kLz + 15] = sLzErrors; c[kLz + 16] = sLzHooks; c[kLz + 17] = sLzPassUs;
        }

        // Harness entry (reflect_call), diagnostics only, never called by the game. "" / "counts": one read-back line;
        // "table": the final table (totals, top classes, top sites, top far lots by id).
        public static string LazyProbeDiag(string what)
        {
            string r;
            try
            {
                LazyProbeCore.Totals t = LazyProbeCore.Sum();
                LzCounters(t);
                if (what == "table")
                {
                    List<string> lines = LazyProbeCore.Table(LzMinutes(), GameUtils.GetCurrentWorld().ToString(), sLzIds.Length);
                    foreach (string s in lines) DiagLine(s);
                    return lines[0];
                }
                // whole words in literals ("sampler on", "switch on"): the queue preflight matches log rules against the build's strings
                r = "lazyprobe: counts; " + (sLzOn ? "sampler on" : "sampler off") + (ShortcutOn("lazyprobe") ? ", switch on" : ", switch off")
                    + ", hooks " + sLzHooks + "/2, passes " + LazyProbeCore.Passes
                    + ", sampled " + LazyProbeCore.Sampled + ", far lots " + t.FarLots + ", far objects " + t.FarObjects + ", calls " + sLzAll + "/" + sLzCount + "/" + sLzLot
                    + ", lot far " + sLzLotFar + ", pass max " + sLzPassUs + " us, lines " + sLzSumLines + "/" + sLzLotLines + ", errors " + sLzErrors;
            }
            catch (Exception e) { sLzErrors++; r = "lazyprobe: " + what + ": error " + e.GetType().Name + ", errors " + sLzErrors; }
            DiagLine(r);
            return r;
        }
    }
}

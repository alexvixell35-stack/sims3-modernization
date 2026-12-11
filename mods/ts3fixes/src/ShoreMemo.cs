using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // shorememo (docs/910 §3, default off). [measured: lead-queue hitch family, 40 single frames of 300-530 ms in 25 runs]
    // World.FindPlacesOnShoreline (IC World_FindPlacesOnShoreline, native A* over the routing quadtree) is the largest
    // script-side single-frame hitch in our storm logs that no doc covered: 337-527 ms per call in one sim frame. Its
    // managed caller in the stall stacks is FishHere.RouteToFishingLocation (autonomous fishing: FishAutonomously
    // sets the hit to the fishing target's position, so the same spot is asked again and again); also
    // PondManager.RouteToShoreline / RouteToSkatingLocation and Terrain.RouteToDrinkLocation (count 6) [verified decompiled].
    // With the switch on, the answer (result flag, positions, orientations) is kept per exact spot, request count,
    // above-ground flag and the asking Sim's species and age (the router's footprint class), for kShoreMemoMinutes
    // sim-minutes; a hit returns copies of the kept arrays. Callers only use the points as goal candidates for a route that
    // is planned afterwards (CreateRouteToNaturalWaterBody), so a point that got blocked meanwhile is refused by the plan as
    // with EA's own answer. Sim thread only (the autonomy worker gets EA's call). Cleared at world quit; at most 256 rows (full: cleared). shorememoverify (diagnostic) runs
    // EA's call on every hit and returns EA's answer when it differs (counted).
    // Counters: [5890] calls, [5891] EA calls made (misses + verify), [5892] hits, [5893] microseconds in EA calls,
    // [5894] largest EA call (us), [5895] EA calls >= 100 ms, [5896] verify mismatches, [5897] rows expired, [5898] errors,
    // [5899] spare.
    public static partial class Fixes
    {
        static readonly int kSwShoreMemo = SwSlot("shorememo");
        static readonly int kSwShoreMemoVerify = SwSlot("shorememoverify");
        static readonly Dictionary<ShoreKey, ShoreRow> sShore = new Dictionary<ShoreKey, ShoreRow>();

        internal struct ShoreKey : IEquatable<ShoreKey>
        {
            public float X, Y, Z; public uint N; public bool Above; public uint Cls;
            public bool Equals(ShoreKey o) { return X == o.X && Y == o.Y && Z == o.Z && N == o.N && Above == o.Above && Cls == o.Cls; }
            public override bool Equals(object o) { return o is ShoreKey && Equals((ShoreKey)o); }
            public override int GetHashCode() { return X.GetHashCode() ^ (Y.GetHashCode() * 31) ^ (Z.GetHashCode() * 17) ^ (int)(N * 7) ^ (int)(Cls * 13) ^ (Above ? 1 : 0); }
        }

        internal sealed class ShoreRow { public bool Ok; public Vector3[] Pos; public Quaternion[] Rot; public long At; }

        static void ApplyShoreMemo()
        {
            bool ok = Patch(typeof(World), "FindPlacesOnShoreline",
                new Type[] { typeof(IScriptProxy), typeof(Vector3), typeof(uint), typeof(bool), typeof(Vector3[]).MakeByRefType(), typeof(Quaternion[]).MakeByRefType() },
                typeof(ShoreMemoHook), "FindHook", "FindOrig");
            if (ok) World.OnWorldQuitEventHandler += delegate { sShore.Clear(); };
        }

        public class ShoreMemoHook
        {
            public static bool FindHook(IScriptProxy scriptHandle, Vector3 pos, uint requestCount, bool bAllowPointsAboveGroundLevel, out Vector3[] posResults, out Quaternion[] orientResults)
            {
                int[] c = PatchCounters();
                c[5890]++;
                if (OnWorker() || !SwOn(kSwShoreMemo)) return ShoreEa(scriptHandle, pos, requestCount, bAllowPointsAboveGroundLevel, out posResults, out orientResults, c);
                ShoreKey k = new ShoreKey();
                ShoreRow row = null;
                long now = 0;
                bool keyed = false;
                try
                {
                    uint cls;
                    if (ShoreClass(scriptHandle, out cls))
                    {
                        k.X = pos.x; k.Y = pos.y; k.Z = pos.z; k.N = requestCount; k.Above = bAllowPointsAboveGroundLevel; k.Cls = cls;
                        keyed = true;
                        now = SimClock.CurrentTicks;
                        if (sShore.TryGetValue(k, out row) && !SmoothCore.ShoreFresh(now, row.At, SimClock.ConvertToTicks(Math.Max(Instantiator.kShoreMemoMinutes, 0f), TimeUnit.Minutes)))
                        {
                            sShore.Remove(k); row = null; c[5897]++;
                        }
                    }
                }
                catch (Exception) { c[5898]++; keyed = false; row = null; }
                if (row != null)
                {
                    c[5892]++;
                    if (SwOn(kSwShoreMemoVerify))
                    {
                        bool ea = ShoreEa(scriptHandle, pos, requestCount, bAllowPointsAboveGroundLevel, out posResults, out orientResults, c);
                        if (ea != row.Ok || !ShoreSame(row.Pos, posResults) || !ShoreSame(row.Rot, orientResults))
                        {
                            c[5896]++;
                            sShore.Remove(k);
                            return ea;
                        }
                    }
                    posResults = row.Pos == null ? null : (Vector3[])row.Pos.Clone();
                    orientResults = row.Rot == null ? null : (Quaternion[])row.Rot.Clone();
                    return row.Ok;
                }
                bool r = ShoreEa(scriptHandle, pos, requestCount, bAllowPointsAboveGroundLevel, out posResults, out orientResults, c);
                if (keyed)
                {
                    try
                    {
                        if (sShore.Count >= 256) sShore.Clear();
                        sShore[k] = new ShoreRow { Ok = r, Pos = posResults == null ? null : (Vector3[])posResults.Clone(), Rot = orientResults == null ? null : (Quaternion[])orientResults.Clone(), At = now };
                    }
                    catch (Exception) { c[5898]++; }
                }
                return r;
            }
            public static bool FindOrig(IScriptProxy scriptHandle, Vector3 pos, uint requestCount, bool bAllowPointsAboveGroundLevel, out Vector3[] posResults, out Quaternion[] orientResults)
            { posResults = null; orientResults = null; return false; } // receives World.FindPlacesOnShoreline's original header
        }

        static StopWatch sShoreWatch;

        // EA's call, timed (both arms)
        static bool ShoreEa(IScriptProxy h, Vector3 pos, uint n, bool above, out Vector3[] p, out Quaternion[] q, int[] c)
        {
            if (sShoreWatch == null) { sShoreWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); if (sShoreWatch != null) sShoreWatch.Start(); }
            uint t0 = sShoreWatch == null ? 0 : sShoreWatch.GetElapsedTime();
            try { return ShoreMemoHook.FindOrig(h, pos, n, above, out p, out q); }
            finally
            {
                if (sShoreWatch != null)
                {
                    int us = (int)unchecked(sShoreWatch.GetElapsedTime() - t0);
                    c[5891]++;
                    c[5893] += us;
                    if (us > c[5894]) c[5894] = us;
                    if (us >= 100000) c[5895]++;
                }
            }
        }

        // the router's footprint class: species and age of a Sim; anything else (and every household, selected or unknown-scope Sim) is not memoised
        static bool ShoreClass(IScriptProxy h, out uint cls)
        {
            cls = 0;
            Sim s = h != null ? h.Target as Sim : null;
            SimDescription d = s != null ? s.SimDescription : null;
            if (d == null) return false;
            // a cached answer is not an EA fix: household, selected and unknown-scope Sims always get EA's own call (#908 review)
            if (!FixGateCore.Cap(true, HouseholdExempt(s))) return false;
            cls = (uint)d.Species | (uint)d.Age;
            return true;
        }

        static bool ShoreSame(Vector3[] a, Vector3[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i].x != b[i].x || a[i].y != b[i].y || a[i].z != b[i].z) return false;
            return true;
        }

        static bool ShoreSame(Quaternion[] a, Quaternion[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i].n != b[i].n || a[i].v.x != b[i].v.x || a[i].v.y != b[i].v.y || a[i].v.z != b[i].v.z) return false;
            return true;
        }
    }
}

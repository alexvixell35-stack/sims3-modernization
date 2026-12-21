using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // landmemo / landmemoverify (docs/984 §2, default off).
    // [measured: stall-watch script stacks of our run logs, 240 sim-thread stalls of 150-548 ms with the leaf
    // World_ArePointsConnectedByLand in 117 runs (189 before 2026-11-27, 51 after); attributed callers where the stack was
    // whole: StreetParking.ParkingIsOnSamePieceOfLand < Lot.HasValidStreetParking < CarNpcManager.InitCarForLotRoute (16),
    // SimRoutingComponent.EnterHouseboatThroughGangway (26), StrayPets (4)]
    // [verified, decompiled 1.67] World.ArePointsConnectedByLand (IC World_ArePointsConnectedByLand: two closest-waypoint
    // searches and a land-island compare, ClosestWaypoints_Find in the native stack scans) has no cache. Its hot asks are
    // fixed pairs of points: Lot.HasValidStreetParking asks it for the lot position against each of up to ten street parking
    // spots (StreetParking.ParkingIsOnSamePieceOfLand) on every NPC car sent to a lot (CarNpcManager.InitCarForLotRoute)
    // and for each lot LotManager.GetNearestLot(requireStreetParking) tests (nearestlotlazy shortens that loop but still
    // tests every lot nearer than the first good one: on island worlds most lots fail); CarpoolManager's
    // CheckIfSimShouldSkipCarpool asks lot against lot. Neither the lot positions nor the parking spots move in live mode.
    // With the switch on, the answer is kept per exact pair of points (order kept) for kLandMemoMinutes sim-minutes, in
    // live mode on the sim thread only. Not kept: any point on a houseboat lot (the lot moves with the boat). The table is
    // cleared when build/buy mode ends (LotManager.ExitingBuildBuyMode), on any call outside live mode (edit town, CAS),
    // when the pond frozen state changes (Seasons ice) and at world quit; at most 1024 rows (full: cleared).
    // The answer is a bool about terrain, so a kept answer is EA's answer for as long as the terrain stands; result-identical
    // [inferred: the native call reads only the static world routing graph; landmemoverify checks every kept answer
    // against EA's call and counts a difference].
    // Counters: [6620] calls, [6621] EA calls (misses, bypasses, verify), [6622] hits, [6623] microseconds in EA calls,
    // [6624] largest EA call (us), [6625] EA calls >= 50 ms, [6626] verify mismatches, [6627] calls not memoable (not live,
    // worker, houseboat lot), [6628] table clears, [6629] errors, [26220] would (switch off, live mode, sim thread).
    public static partial class Fixes
    {
        static readonly int kSwLandMemo = SwSlot("landmemo");
        static readonly int kSwLandMemoVerify = SwSlot("landmemoverify");
        static readonly Dictionary<LandKey, LandRow> sLand = new Dictionary<LandKey, LandRow>();
        static bool sLandReady;

        internal struct LandKey : IEquatable<LandKey>
        {
            public float X1, Y1, Z1, X2, Y2, Z2;
            public bool Equals(LandKey o) { return X1 == o.X1 && Y1 == o.Y1 && Z1 == o.Z1 && X2 == o.X2 && Y2 == o.Y2 && Z2 == o.Z2; }
            public override bool Equals(object o) { return o is LandKey && Equals((LandKey)o); }
            public override int GetHashCode()
            {
                return X1.GetHashCode() ^ (Z1.GetHashCode() * 31) ^ (Y1.GetHashCode() * 7) ^ (X2.GetHashCode() * 17) ^ (Z2.GetHashCode() * 13) ^ (Y2.GetHashCode() * 3);
            }
        }

        internal sealed class LandRow { public bool Ok; public long At; public bool Frozen; }

        static void ApplyLandMemo()
        {
            sLandReady = Patch(typeof(World), "ArePointsConnectedByLand", new Type[] { typeof(Vector3), typeof(Vector3) },
                typeof(LandMemoHook), "LandHook", "LandOrig");
            if (!sLandReady) return;
            World.OnWorldQuitEventHandler += delegate { LandClear(); };
            LotManager.ExitingBuildBuyMode += LandClear;
        }

        static void LandClear()
        {
            if (sLand.Count == 0) return;
            sLand.Clear();
            PatchCounters()[6628]++;
        }

        public class LandMemoHook
        {
            public static bool LandHook(Vector3 pos1, Vector3 pos2)
            {
                int[] c = PatchCounters();
                c[6620]++;
                if (!SwOn(kSwLandMemo))
                {
                    // [26220] would: a call the memo would take (live mode, sim thread); the houseboat test (two lot lookups) is
                    // skipped here so the off path costs no more than EA's
                    if (GameStates.IsLiveState && !OnWorker()) c[26220]++;
                    return LandEa(pos1, pos2, c);
                }
                LandKey k = new LandKey();
                LandRow row = null;
                long now = 0;
                bool frozen = false, keyed = false;
                try
                {
                    bool live = GameStates.IsLiveState;
                    bool worker = OnWorker();
                    if (!live && !worker) LandClear();
                    if (RworldCore.LandMemoable(live, worker, live && !worker && LandHouseboat(pos1), live && !worker && LandHouseboat(pos2)))
                    {
                        k.X1 = pos1.x; k.Y1 = pos1.y; k.Z1 = pos1.z; k.X2 = pos2.x; k.Y2 = pos2.y; k.Z2 = pos2.z;
                        keyed = true;
                        now = SimClock.CurrentTicks;
                        frozen = PondManager.ArePondsFrozen();
                        long ttl = SimClock.ConvertToTicks(Math.Max(Instantiator.kLandMemoMinutes, 0f), TimeUnit.Minutes);
                        if (sLand.TryGetValue(k, out row) && !RworldCore.LandFresh(now, row.At, ttl, frozen, row.Frozen))
                        {
                            sLand.Remove(k); row = null;
                        }
                    }
                    else c[6627]++;
                }
                catch (Exception) { c[6629]++; keyed = false; row = null; }
                if (row != null)
                {
                    c[6622]++;
                    if (SwOn(kSwLandMemoVerify))
                    {
                        bool ea = LandEa(pos1, pos2, c);
                        if (ea != row.Ok) { c[6626]++; sLand.Remove(k); }
                        return ea;
                    }
                    return row.Ok;
                }
                bool r = LandEa(pos1, pos2, c);
                if (keyed)
                {
                    try
                    {
                        if (RworldCore.LandFull(sLand.Count)) LandClear();
                        sLand[k] = new LandRow { Ok = r, At = now, Frozen = frozen };
                    }
                    catch (Exception) { c[6629]++; }
                }
                return r;
            }
            public static bool LandOrig(Vector3 pos1, Vector3 pos2) { return false; } // receives World.ArePointsConnectedByLand's original body
        }

        static bool LandHouseboat(Vector3 p)
        {
            Lot l = LotManager.GetLotAtPoint(p);
            return l != null && l.IsHouseboatLot();
        }

        static StopWatch sLandWatch;

        // EA's call, timed (both arms)
        static bool LandEa(Vector3 a, Vector3 b, int[] c)
        {
            if (sLandWatch == null) { sLandWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds); if (sLandWatch != null) sLandWatch.Start(); }
            uint t0 = sLandWatch == null ? 0 : sLandWatch.GetElapsedTime();
            try { return LandMemoHook.LandOrig(a, b); }
            finally
            {
                if (sLandWatch != null)
                {
                    int us = (int)unchecked(sLandWatch.GetElapsedTime() - t0);
                    c[6621]++;
                    c[6623] += us;
                    if (us > c[6624]) c[6624] = us;
                    if (us >= 50000) c[6625]++;
                }
            }
        }

        static string LandCounters()
        {
            int[] c = PatchCounters();
            return "landmemo: calls " + c[6620] + ", EA calls " + c[6621] + " (" + (c[6623] / 1000) + " ms, largest " + (c[6624] / 1000) + " ms, " + c[6625]
                + " of 50 ms or more), hits " + c[6622] + ", verify mismatches " + c[6626] + ", not memoable " + c[6627] + ", clears " + c[6628]
                + ", errors " + c[6629] + ", rows " + sLand.Count;
        }

        // LandMemoCheck run: for up to eight lots with street parking, EA's HasValidStreetParking twice through the hooked
        // call (the second ask of the same pairs must be a hit with the switch on) and the same answer both times; then
        // EA's own call for every kept pair against the kept answer.
        public static object LandMemoCheck(string what)
        {
            string counters = LandCounters();
            if (what == "result") return RwResult("landmemo", ShortcutOn("landmemo"), 26220, 6622, 6629, "; " + counters);
            if (what != "run") return "landmemo <run|result>";
            bool on = ShortcutOn("landmemo");
            string missing = sLandReady ? "" : "World.ArePointsConnectedByLand swap";
            int lots = 0, diff = 0, kept = 0, keptDiff = 0;
            int hits0 = PatchCounters()[6622];
            uint us1 = 0, us2 = 0;
            try
            {
                if (!GameStates.IsLiveState) missing = EpJoin(missing, "live mode");
                StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                w.Start();
                foreach (Lot l in LotManager.AllLots)
                {
                    if (lots >= 8) break;
                    if (l.IsWorldLot || l.StreetParking == null) continue;
                    lots++;
                    uint t0 = w.GetElapsedTime();
                    bool a = l.HasValidStreetParking();
                    uint t1 = w.GetElapsedTime();
                    bool b = l.HasValidStreetParking();
                    uint t2 = w.GetElapsedTime();
                    us1 += unchecked(t1 - t0); us2 += unchecked(t2 - t1);
                    if (a != b) diff++;
                }
                if (lots == 0) missing = EpJoin(missing, "lots with street parking");
                foreach (KeyValuePair<LandKey, LandRow> kv in new List<KeyValuePair<LandKey, LandRow>>(sLand))
                {
                    kept++;
                    Vector3 p1 = new Vector3(kv.Key.X1, kv.Key.Y1, kv.Key.Z1), p2 = new Vector3(kv.Key.X2, kv.Key.Y2, kv.Key.Z2);
                    if (LandMemoHook.LandOrig(p1, p2) != kv.Value.Ok) keptDiff++;
                }
                w.Stop();
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            int hits = PatchCounters()[6622] - hits0;
            bool controls = missing.Length == 0 && lots > 0 && diff == 0 && keptDiff == 0;
            bool fixedNow = on && hits > 0 && diff == 0 && keptDiff == 0;
            return B582Line("landmemo", on, "hits in the second pass " + hits + ", answers that differ " + diff + " of " + lots + " lots, kept rows that differ from EA " + keptDiff + " of " + kept, fixedNow,
                "first pass " + (us1 / 1000) + " ms, second pass " + (us2 / 1000) + " ms", controls, missing, counters);
        }
    }
}

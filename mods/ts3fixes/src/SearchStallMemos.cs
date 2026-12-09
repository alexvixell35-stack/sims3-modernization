using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two default-off exact memos for EA world queries that stall the sim thread inside all-lots or per-rider loops
    // (log leads 1209b #8 and #10). Both return EA's own answer: a stored answer is used only while nothing it depends on can
    // have changed, and every 8th use runs EA's call too and returns that (a difference counts, turns the memo off for the
    // session and is logged once). Both are dropped on world load / quit, lot added / removed, any build/buy enter
    // (Fixes.sBbEpoch) and while edit town or build/buy is open (EA's call answers there). Shared part: WorldMemoMayUse / WmForget.
    //
    // markerlotmemo [verified, decompiled UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker]: EA answers
    // `lot.CountObjects<UnchartedIslandMarker>() != 0`, a native walk of the lot's objects (Query_CountObjectsOnLot ->
    // Query_GetObjectsOnLot_impl). Jetpack.GetValidLot, RealEstateModel, RealEstateManager.PurchaseAdditionalHome, CarUFO,
    // MovingDialog and LotManager's lot lists ask it for every lot in one loop: 6 stall-watch stalls of 150-220 ms on Isla
    // Paradiso (0558:8100, 0558:9285-9291, 0633). On: the answer per lot id, kept while the world's marker set is the same:
    // Queries.GetObjects<UnchartedIslandMarker>() (the script host's per-class map, docs/125 §4.1, a few objects) gives the
    // same ids at the same positions. A lot's count changes only when a marker is made, destroyed or moved, or the lot table
    // changes (edit town, lot events, build/buy): each of those drops the answers. A class deriving from the marker (a mod)
    // keeps the memo off (the per-class map may not list it).
    //
    // carpoolskipmemo [verified, decompiled CarpoolManager.CarpoolData.DoCarpoolPickupAndDropoff.CheckIfSimShouldSkipCarpool]:
    // the check never reads its Sim: Terrain.ArePointsConnectedByLand(startLot.Position, destLot.Position) (two closest-waypoint
    // searches, World_ArePointsConnectedByLand) and then startLot.StreetParking.ParkingIsOnSamePieceOfLand (the same test per
    // parking spot). carpoolschoolskip's Run (Batch589Logic.cs CsRun) asked it once per rider on the lot, every morning:
    // 3 stalls 504 ms, 2 of them lock918 hitches (IP). On: one EA call per Run, and the answer per (start lot, destination
    // lot) kept while both lots stand where they stood (positions) and the world memo above holds.
    //
    // Counters 8400-8409: carpoolskipmemo 8400 memo answers, 8401 EA calls stored, 8402 riders answered by the Run's first
    // call, 8403 check differences (must stay 0), 8404 errors; markerlotmemo 8405 memo answers, 8406 EA calls stored,
    // 8407 check differences (must stay 0), 8408 marker set changed (answers dropped), 8409 errors.
    public static partial class Fixes
    {
        const int kCpmHit = 8400, kCpmStored = 8401, kCpmRun = 8402, kCpmDiff = 8403, kCpmErr = 8404,
            kMlmHit = 8405, kMlmStored = 8406, kMlmDiff = 8407, kMlmSetChanged = 8408, kMlmErr = 8409;
        const int kWmVerifyEvery = 8;

        // ---- shared: when a stored world answer may be used ------------------------------------------------------------
        static int sWmGen;          // bumped by every event that can change a lot's objects, the lot table or land links
        static bool sWmHooked;

        static void WmHook()
        {
            if (sWmHooked) return;
            sWmHooked = true;
            World.OnWorldLoadStartedEventHandler += WmForget;
            World.OnWorldQuitEventHandler += WmForget;
            World.OnLotAddedEventHandler += WmForget;
            World.OnLotRemovedEventHandler += WmForget;
        }
        static void WmForget(object sender, EventArgs e) { sWmGen++; }

        // False while build/buy or edit town is open: objects and lots change natively there, EA's call answers and nothing is stored.
        static bool WorldMemoMayUse() { return !(LotManager.sIsBuildBuyModeOn || GameStates.IsEditTownState); }

        // The stamp a stored answer carries: world events and build/buy enters since start
        static long WmStamp() { return ((long)sWmGen << 32) | (uint)sBbEpoch; }

        // ---- carpoolskipmemo -------------------------------------------------------------------------------------------
        sealed class CpmEntry { public bool Skip; public Vector3 A, B; public long Stamp; }
        static readonly Dictionary<ulong, CpmEntry> sCpm = new Dictionary<ulong, CpmEntry>();
        static int sCpmUses;
        static bool sCpmOff;

        // Called by CsRun for a rider on the pickup lot. once: the Run's answer (EA's check does not read the Sim), 0 unknown,
        // 1 skip, 2 ride.
        static bool CpmSkip(CsSkipFn ea, Sim rider, Lot start, Lot dest, ref int once)
        {
            if (sCpmOff || start == null || dest == null || !ShortcutOn("carpoolskipmemo")) return ea(rider, start, dest);
            int[] c = PatchCounters();
            if (once != 0) { c[kCpmRun]++; return once == 1; }
            bool r;
            try { r = CpmAnswer(ea, rider, start, dest, c); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCpmErr]++; r = ea(rider, start, dest); }
            once = r ? 1 : 2;
            return r;
        }

        static bool CpmAnswer(CsSkipFn ea, Sim rider, Lot start, Lot dest, int[] c)
        {
            WmHook();
            if (!WorldMemoMayUse()) return ea(rider, start, dest);
            ulong key = start.LotId * 1000003UL ^ dest.LotId;
            long stamp = WmStamp();
            Vector3 a = start.Position, b = dest.Position;
            CpmEntry e;
            if (sCpm.TryGetValue(key, out e) && e.Stamp == stamp && e.A == a && e.B == b)
            {
                if (++sCpmUses % kWmVerifyEvery != 0) { c[kCpmHit]++; return e.Skip; }
                bool now = ea(rider, start, dest);
                if (now != e.Skip)
                {
                    c[kCpmDiff]++;
                    sCpmOff = true; sCpm.Clear();
                    AppliedLog().Add("carpoolskipmemo: off for the session: stored " + e.Skip + ", EA " + now + " for " + start.Name + " -> " + dest.Name);
                }
                return now;
            }
            bool r = ea(rider, start, dest);
            if (sCpm.Count >= 256) sCpm.Clear();  // bounded
            e = new CpmEntry();
            e.Skip = r; e.A = a; e.B = b; e.Stamp = stamp;
            sCpm[key] = e;
            c[kCpmStored]++;
            return r;
        }

        // ---- markerlotmemo ---------------------------------------------------------------------------------------------
        static readonly Dictionary<ulong, bool> sMlm = new Dictionary<ulong, bool>();
        static ulong[] sMlmIds = new ulong[0];
        static Vector3[] sMlmPos = new Vector3[0];
        static long sMlmStamp = -1;
        static int sMlmUses, sMlmScanned = -1;
        static bool sMlmOff, sMlmReady;
        static string sMlmForeign;

        // ApplyTuned: installed only when the switch is on at load (no swap otherwise)
        static void ApplyMarkerLotMemo()
        {
            if (!Instantiator.kMarkerLotMemo) return;
            sMlmReady = Patch(typeof(UnchartedIslandMarker), "DoesLotHaveUnchartedIslandMarker", new Type[] { typeof(Lot) }, typeof(MlmHook), "HasHook", "HasOrig");
            if (!sMlmReady) AppliedLog().Add("markerlotmemo: DoesLotHaveUnchartedIslandMarker swap refused (memo never used)");
        }

        public static class MlmHook
        {
            public static bool HasHook(Lot lot)
            {
                if (sMlmOff || lot == null || lot.IsWorldLot || !ShortcutOn("markerlotmemo")) return HasOrig(lot);
                int[] c = PatchCounters();
                try { return MlmAnswer(lot, c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMlmErr]++; return HasOrig(lot); }
            }
            public static bool HasOrig(Lot lot) { return false; } // receives UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker
        }

        static bool MlmAnswer(Lot lot, int[] c)
        {
            WmHook();
            if (!WorldMemoMayUse() || MlmForeignClass() != null) return MlmHook.HasOrig(lot);
            if (!MlmSameSet(c)) return MlmHook.HasOrig(lot);
            bool have;
            if (sMlm.TryGetValue(lot.LotId, out have))
            {
                if (++sMlmUses % kWmVerifyEvery != 0) { c[kMlmHit]++; return have; }
                bool now = MlmHook.HasOrig(lot);
                if (now != have)
                {
                    c[kMlmDiff]++;
                    sMlmOff = true; sMlm.Clear();
                    AppliedLog().Add("markerlotmemo: off for the session: stored " + have + ", EA " + now + " for " + lot.Name);
                }
                return now;
            }
            bool r = MlmHook.HasOrig(lot);
            if (sMlm.Count < 1024) { sMlm[lot.LotId] = r; c[kMlmStored]++; }
            return r;
        }

        // The world's markers (ids and positions) and the world stamp are what the stored answers were taken with; when they
        // differ the answers go and the new set is kept. False = the set could not be read (EA's call answers).
        static bool MlmSameSet(int[] c)
        {
            UnchartedIslandMarker[] m = Sims3.Gameplay.Queries.GetObjects<UnchartedIslandMarker>();
            if (m == null) return false;
            long stamp = WmStamp();
            bool same = stamp == sMlmStamp && m.Length == sMlmIds.Length;
            for (int i = 0; same && i < m.Length; i++)
                same = m[i] != null && m[i].ObjectId.Value == sMlmIds[i] && m[i].Position == sMlmPos[i];
            if (same) return true;
            if (sMlm.Count > 0) c[kMlmSetChanged]++;
            sMlm.Clear();
            ulong[] ids = new ulong[m.Length];
            Vector3[] pos = new Vector3[m.Length];
            for (int i = 0; i < m.Length; i++)
            {
                if (m[i] == null) return false;
                ids[i] = m[i].ObjectId.Value; pos[i] = m[i].Position;
            }
            sMlmIds = ids; sMlmPos = pos; sMlmStamp = stamp;
            return true;
        }

        // A loaded class deriving from UnchartedIslandMarker: memo off (assemblies never unload: same count, same answer)
        static string MlmForeignClass()
        {
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            if (all.Length == sMlmScanned) return sMlmForeign;
            sMlmScanned = all.Length;
            sMlmForeign = null;
            foreach (Assembly a in all)
            {
                Type[] ts;
                try { ts = a.GetTypes(); } catch (Exception) { continue; }
                foreach (Type t in ts)
                    if (t != null && t.IsSubclassOf(typeof(UnchartedIslandMarker))) { sMlmForeign = t.FullName; break; }
                if (sMlmForeign != null) break;
            }
            if (sMlmForeign != null) AppliedLog().Add("markerlotmemo: off, other marker class " + sMlmForeign);
            return sMlmForeign;
        }

        // reflect_call Ts3Fixes.Fixes.SearchStallMemoCheck result: the counters and state of both memos
        public static object SearchStallMemoCheck(string what)
        {
            int[] c = PatchCounters();
            return "carpoolskipmemo " + (ShortcutOn("carpoolskipmemo") ? "on" : "off") + (sCpmOff ? " (off for the session)" : "")
                + ": memo answers " + c[kCpmHit] + ", EA calls stored " + c[kCpmStored] + ", riders from the Run's first call " + c[kCpmRun]
                + ", differences " + c[kCpmDiff] + ", errors " + c[kCpmErr] + ", pairs " + sCpm.Count
                + "; markerlotmemo " + (ShortcutOn("markerlotmemo") ? "on" : "off") + (sMlmReady ? "" : " (not installed)") + (sMlmOff ? " (off for the session)" : "")
                + ": memo answers " + c[kMlmHit] + ", EA calls stored " + c[kMlmStored] + ", differences " + c[kMlmDiff]
                + ", marker set changed " + c[kMlmSetChanged] + ", errors " + c[kMlmErr] + ", lots " + sMlm.Count + ", markers " + sMlmIds.Length;
        }
    }
}

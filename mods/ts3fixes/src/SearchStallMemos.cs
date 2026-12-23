using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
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
    // Paradiso (0558:8100, 0558:9285-9291, 0633). On: the answer per lot id. A lot's count changes only when a marker is
    // made, destroyed or moved, or the lot table changes (edit town, lot events, build/buy). The native object events
    // (OnObjectPlacedInLot, OnObjectPendingDestruction, OnObjectLotUpdate) drop the named lot's answer, and all answers when
    // the object is a marker; the world stamp drops them all. No world-wide query is ever made: the first version compared
    // Queries.GetObjects<UnchartedIslandMarker>() on every call: the native walk of the script host's object maps
    // (docs/125 §4) took 150-480 ms per call there and 4.2 s per all-lots loop in the s2792 soak. A class deriving from the marker (a mod) keeps the
    // memo off.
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
    // 8407 check differences (must stay 0), 8408 marker object events (answers dropped), 8409 errors.
    public static partial class Fixes
    {
        const int kCpmHit = 8400, kCpmStored = 8401, kCpmRun = 8402, kCpmDiff = 8403, kCpmErr = 8404,
            kMlmHit = 8405, kMlmStored = 8406, kMlmDiff = 8407, kMlmSetChanged = 8408, kMlmErr = 8409,
            kCpmWould = 21000, kMlmWould = 21001;  // would: a repeat ask the memo would answer, runtime switch off (EA answered)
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

        // Called by CsRun for a rider on the pickup lot. run: EA's interaction, whose check CsSkip asks. once: the Run's answer (EA's check does not read the Sim), 0 unknown,
        // 1 skip, 2 ride, 3 asked with the switch off (a later rider of the Run counts as would).
        static bool CpmSkip(object run, Sim rider, Lot start, Lot dest, ref int once)
        {
            if (sCpmOff || start == null || dest == null) return BCsHook.CsSkip(run, rider, start, dest);
            int[] c = PatchCounters();
            if (!ShortcutOn("carpoolskipmemo"))
            {
                if (once != 0) c[kCpmWould]++; else once = 3;
                return BCsHook.CsSkip(run, rider, start, dest);
            }
            if (once == 3) once = 0;
            if (once != 0) { c[kCpmRun]++; return once == 1; }
            bool r;
            try { r = CpmAnswer(run, rider, start, dest, c); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCpmErr]++; r = BCsHook.CsSkip(run, rider, start, dest); }
            once = r ? 1 : 2;
            return r;
        }

        static bool CpmAnswer(object run, Sim rider, Lot start, Lot dest, int[] c)
        {
            WmHook();
            if (!WorldMemoMayUse()) return BCsHook.CsSkip(run, rider, start, dest);
            ulong key = start.LotId * 1000003UL ^ dest.LotId;
            long stamp = WmStamp();
            Vector3 a = start.Position, b = dest.Position;
            CpmEntry e;
            if (sCpm.TryGetValue(key, out e) && e.Stamp == stamp && e.A == a && e.B == b)
            {
                if (++sCpmUses % kWmVerifyEvery != 0) { c[kCpmHit]++; return e.Skip; }
                bool now = BCsHook.CsSkip(run, rider, start, dest);
                if (now != e.Skip)
                {
                    c[kCpmDiff]++;
                    sCpmOff = true; sCpm.Clear();
                    AppliedLog().Add("carpoolskipmemo: off for the session: stored " + e.Skip + ", EA " + now + " for " + start.Name + " -> " + dest.Name);
                }
                return now;
            }
            bool r = BCsHook.CsSkip(run, rider, start, dest);
            if (sCpm.Count >= 256) sCpm.Clear();  // bounded
            e = new CpmEntry();
            e.Skip = r; e.A = a; e.B = b; e.Stamp = stamp;
            sCpm[key] = e;
            c[kCpmStored]++;
            return r;
        }

        // ---- markerlotmemo ---------------------------------------------------------------------------------------------
        static readonly Dictionary<ulong, bool> sMlm = new Dictionary<ulong, bool>();
        static long sMlmStamp = -1;
        static int sMlmUses, sMlmScanned = -1;
        static bool sMlmOff, sMlmReady;
        static string sMlmForeign;
        static EventHandler sMlmPlaced, sMlmGone, sMlmMoved;

        // ApplyTuned: installed only when the switch is on at load (no swap otherwise)
        static void ApplyMarkerLotMemo()
        {
            if (!Instantiator.kMarkerLotMemo) return;
            sMlmReady = Patch(typeof(UnchartedIslandMarker), "DoesLotHaveUnchartedIslandMarker", new Type[] { typeof(Lot) }, typeof(MlmHook), "HasHook", "HasOrig");
            if (!sMlmReady) { AppliedLog().Add("markerlotmemo: DoesLotHaveUnchartedIslandMarker swap refused (memo never used)"); return; }
            MlmEvents();
        }

        // The native object events (World.RegisterAllCallbacks registers all three): -= first, the event lists outlive a quit
        static void MlmEvents()
        {
            if (sMlmPlaced == null)
            {
                sMlmPlaced = delegate(object o, EventArgs e) { World.OnObjectPlacedInLotEventArgs a = e as World.OnObjectPlacedInLotEventArgs; if (a != null) MlmObjectEvent(a.ObjectId, a.LotId); };
                sMlmGone = delegate(object o, EventArgs e) { World.OnObjectPendingDestructionEventArgs a = e as World.OnObjectPendingDestructionEventArgs; if (a != null) MlmObjectEvent(a.ObjectId, a.LotId); };
                sMlmMoved = delegate(object o, EventArgs e) { World.OnObjectLotUpdateEventArgs a = e as World.OnObjectLotUpdateEventArgs; if (a != null) MlmObjectEvent(a.ObjectId, a.LotId); };
            }
            World.OnObjectPlacedInLotEventHandler -= sMlmPlaced;
            World.OnObjectPlacedInLotEventHandler += sMlmPlaced;
            World.OnObjectPendingDestructionEventHandler -= sMlmGone;
            World.OnObjectPendingDestructionEventHandler += sMlmGone;
            World.OnObjectLotUpdateEventHandler -= sMlmMoved;
            World.OnObjectLotUpdateEventHandler += sMlmMoved;
        }

        // An object put on, taken off or moved onto a lot: that lot's answer goes; a marker (from anywhere: a move does not
        // name the lot it left) drops every answer. Constant cost: one dictionary remove and one proxy lookup.
        static void MlmObjectEvent(ObjectGuid id, ulong lot)
        {
            if (sMlm.Count == 0) return;
            try
            {
                sMlm.Remove(lot);
                GameObject o = GameObject.GetObject(id) ?? GameObject.GetObjectPreInit(id);
                if (o is UnchartedIslandMarker) { sMlm.Clear(); PatchCounters()[kMlmSetChanged]++; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { sMlm.Clear(); PatchCounters()[kMlmErr]++; }
        }

        public static class MlmHook
        {
            public static bool HasHook(Lot lot)
            {
                if (sMlmOff || lot == null || lot.IsWorldLot) return HasOrig(lot);
                if (!ShortcutOn("markerlotmemo")) { MlmWould(lot); return HasOrig(lot); }
                int[] c = PatchCounters();
                try { return MlmAnswer(lot, c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMlmErr]++; return HasOrig(lot); }
            }
            public static bool HasOrig(Lot lot) { return false; } // receives UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker
        }

        // No world query here: the memo's own cost per call is one stamp compare and one dictionary lookup, below EA's per-lot
        // count. (The first version compared the world's marker set, Queries.GetObjects<UnchartedIslandMarker>(), on every
        // call: the native object-map walk, 150-480 ms per call and a 4.2 s hitch per all-lots loop in s2792.)
        static bool MlmAnswer(Lot lot, int[] c)
        {
            WmHook();
            if (!WorldMemoMayUse()) return MlmHook.HasOrig(lot);
            long stamp = WmStamp();
            if (stamp != sMlmStamp)
            {
                sMlm.Clear();
                sMlmStamp = stamp;
                MlmForeignClass();  // only here: GetAssemblies allocates
            }
            if (sMlmForeign != null) return MlmHook.HasOrig(lot);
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

        // Switch off at runtime: a second ask for the same lot under the same world stamp is one the memo would answer
        // (one stamp compare and one set lookup; the set is bounded and dropped with the stamp).
        static readonly Dictionary<ulong, bool> sMlmSeenOff = new Dictionary<ulong, bool>();  // a set (HashSet needs System.Core, not referenced)
        static long sMlmSeenStamp = -1;
        static void MlmWould(Lot lot)
        {
            try
            {
                WmHook();
                if (!WorldMemoMayUse()) return;
                long stamp = WmStamp();
                if (stamp != sMlmSeenStamp || sMlmSeenOff.Count >= 1024) { sMlmSeenOff.Clear(); sMlmSeenStamp = stamp; }
                if (sMlmSeenOff.ContainsKey(lot.LotId)) PatchCounters()[kMlmWould]++; else sMlmSeenOff[lot.LotId] = true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMlmErr]++; }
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
        // result: one line per memo, also to ts3native.log: "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n, ...".
        public static object SearchStallMemoCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string lc = "carpoolskipmemo result (switch " + (ShortcutOn("carpoolskipmemo") ? "on" : "off") + "): would " + kCpmWould + "=" + c[kCpmWould]
                    + ", fixed " + kCpmHit + "=" + c[kCpmHit] + ", fixed run " + kCpmRun + "=" + c[kCpmRun] + ", errors " + kCpmErr + "=" + c[kCpmErr]
                    + ", differences " + kCpmDiff + "=" + c[kCpmDiff] + ", stored " + kCpmStored + "=" + c[kCpmStored];
                string lm = "markerlotmemo result (switch " + (ShortcutOn("markerlotmemo") ? "on" : "off") + "): would " + kMlmWould + "=" + c[kMlmWould]
                    + ", fixed " + kMlmHit + "=" + c[kMlmHit] + ", errors " + kMlmErr + "=" + c[kMlmErr] + ", differences " + kMlmDiff + "=" + c[kMlmDiff]
                    + ", stored " + kMlmStored + "=" + c[kMlmStored] + ", marker events " + kMlmSetChanged + "=" + c[kMlmSetChanged];
                DiagLine(lc);
                DiagLine(lm);
                return lc + " | " + lm;
            }
            return "carpoolskipmemo " + (ShortcutOn("carpoolskipmemo") ? "on" : "off") + (sCpmOff ? " (off for the session)" : "")
                + ": memo answers " + c[kCpmHit] + ", EA calls stored " + c[kCpmStored] + ", riders from the Run's first call " + c[kCpmRun]
                + ", differences " + c[kCpmDiff] + ", errors " + c[kCpmErr] + ", pairs " + sCpm.Count
                + "; markerlotmemo " + (ShortcutOn("markerlotmemo") ? "on" : "off") + (sMlmReady ? "" : " (not installed)") + (sMlmOff ? " (off for the session)" : "")
                + ": memo answers " + c[kMlmHit] + ", EA calls stored " + c[kMlmStored] + ", differences " + c[kMlmDiff]
                + ", marker events " + c[kMlmSetChanged] + ", errors " + c[kMlmErr] + ", lots " + sMlm.Count;
        }
    }
}

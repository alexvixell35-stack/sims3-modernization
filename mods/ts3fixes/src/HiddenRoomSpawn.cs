using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hiddenroomspawn (docs/552 §2 and §10, off by default): prevention of the hidden-room trap at the three EA placements
    // that pick a spot with no room or route check (every other EA placement checks IsPointInLotSafelyRoutable, and the
    // scans measured 0 of ~120 FGL landings in problem rooms getting past that check). Every Sim, household too (docs/289:
    // Rodney 2026-11-18; it acts only when EA's spot is bad, where vanilla traps the Sim). A spot is bad when it lies in a hidden room (Lot.IsRoomHidden) or, with a
    // Sim to ask, in a room it has no allowed way outside from (HiddenRoom.cs HrReachesOutside).
    //   reset  Sim.AttemptToPutInSafeLocation: when EA's own search (AttemptToFindSafeLocation) finds nothing, EA puts the Sim
    //          at Lot.Position (home lot, else the current lot: the lot centre on the ground floor). If that is bad, the
    //          lot's entry point (outside the front door) is used, else EA's service start spot near the lot
    //          (Service.GetPositionInRandomLot: a sidewalk off screen). The success path is EA's code unchanged.
    //   corners Service.GetPositionNearLotCorners (services, burglars, firefighters, role givers, time travellers, virtual
    //          residents' last fallback): its mailbox and Lot.Position fallbacks are unchecked; a bad answer is replaced
    //          the same way.
    //   create Service.CreateSim: EA keeps a level-0 elevator spot whose room it did not accept as public; a service NPC
    //          created in a bad spot is moved to EA's service start spot near the lot before it ever routes.
    // Lot.EntryPoint is left alone: it has no Sim (household Sims use it too) and its Lot.Position fallback needs a lot with
    // neither front door nor mailbox (every Bridgeport problem lot scanned answered entry=outside).
    // Counters: [2387] reset fallbacks re-picked, [2388] corner spots re-picked, [2389] created service NPCs moved, [2390] errors.
    public static partial class Fixes
    {
        static void ApplyHiddenRoomSpawn()
        {
            Patch(typeof(Sim), "AttemptToPutInSafeLocation", typeof(HrResetHook), "PutHook", "PutOrig");
            if (!sQsrHooked)
            {
                sQsrHooked = true;
                QsrInstall("Sim.AttemptToPutInSafeLocation", sStubs.Contains(typeof(Sim).GetMethod("AttemptToPutInSafeLocation")));
                World.OnWorldQuitEventHandler += QsrWorldEvent;
                World.OnWorldLoadFinishedEventHandler += QsrWorldEvent;
                World.OnEnterNotInWorldEventHandler += QsrWorldEvent;  // after the teardown: totals on a quit with no next load
                // the old world is gone: nothing of it can be saved
                World.OnWorldLoadFinishedEventHandler += QsrForgetEvent;
                World.OnEnterNotInWorldEventHandler += QsrForgetEvent;
            }
            Patch(typeof(Service), "GetPositionNearLotCorners", typeof(HrCornersHook), "CornersHook", "CornersOrig");
            Patch(typeof(Service), "CreateSim", typeof(HrCreateHook), "CreateHook", "CreateOrig");
        }

        // Is p in a hidden room, or (with a Sim) in a room that Sim cannot leave? Invalid or outdoor spots are not bad.
        internal static bool HrSpotBad(Vector3 p, Sim probe)
        {
            if (p == Vector3.Invalid) return false;
            LotLocation loc = LotLocation.Invalid;
            Lot lot = LotManager.GetLot(World.GetLotLocation(p, ref loc));
            if (lot == null || lot.IsWorldLot) return false;
            int room = World.GetRoomId(p);
            if (LotManager.RoomIdIsOutside(room)) return false;
            if (lot.IsRoomHidden(room)) return true;
            if (probe == null) return false;
            int n;
            return HrReachesOutside(lot, room, probe, out n) == false;
        }

        // The replacement spot for a bad one on `lot`: its entry point if good, else EA's off-screen service start spot.
        internal static Vector3 HrGoodSpot(Lot lot, Sim probe)
        {
            Vector3 e = lot.EntryPoint();
            if (e != Vector3.Invalid && !HrSpotBad(e, probe)) return e;
            return Service.GetPositionInRandomLot(lot);
        }

        // Where the reset puts a Sim when EA's search found nothing: EA's Lot.Position, or with the switch on and a bad
        // Lot.Position the replacement. Shared with HiddenRoomCheck "fallback" (read-only there).
        internal static Vector3 HrResetFallback(Sim s, Lot lot, bool on, out bool repicked)
        {
            repicked = false;
            Vector3 p = lot.Position;
            if (!on || !HrSpotBad(p, s)) return p;
            Vector3 alt = HrGoodSpot(lot, s);
            if (alt == Vector3.Invalid) return p;
            repicked = true;
            return alt;
        }

        // quitsimreset (docs/12389): the decision is HhAuditCore.QsrSkip (exact state ids; anything thrown keeps EA's search)
        // SaveGameInProgress covers a running and a queued SaveGame. LiveModeState, Passport and PassportModel
        // .SaveWhenModalExits requeue while a dialog is open with the flag still false, one of them without a forced file
        // name: each requeue is a OneShotFunctionTask, counted in UIManager.TaskCount. A Passport upload in flight
        // (mUploadSim) has none of these yet, but Passport.Notify saves when the server answers. Returns why EA's reset
        // runs, null = nothing waits; a field that cannot be read throws, which also keeps EA's reset.
        static string QsrSaving()
        {
            object o = typeof(GameStates).GetField("sSingleton", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).GetValue(null);
            o = QsrField(o, "mInWorldState");
            Array subs = o == null ? null : QsrField(o, "mSubStates") as Array;
            LiveModeState live = subs == null ? null : subs.GetValue(0) as LiveModeState;
            return HhAuditCore.QsrBlock(
                Sims3.Gameplay.UI.Responder.Instance.OptionsModel.SaveGameInProgress,
                Sims3.UI.UIManager.TaskCount,
                Sims3.Gameplay.Passport.Passport.mForcedSaveFilename,
                live == null ? null : live.mForcedSaveFilename,
                typeof(Sims3.Gameplay.Passport.Passport).GetField("mUploadSim", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) != null);
        }
        static object QsrField(object o, string name)
        {
            return o == null ? null : o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
        }
        static int QsrState()
        {
            if (sQsrGame == null) sQsrGame = typeof(GameStates).GetField("sSingleton", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            object g = sQsrGame == null ? null : sQsrGame.GetValue(null);
            if (g == null) return -1;
            if (sQsrMachine == null) sQsrMachine = typeof(GameStates).GetField("mStateMachine", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            StateMachine m = sQsrMachine == null ? null : sQsrMachine.GetValue(g) as StateMachine;
            return m == null || m.CurState == null ? -1 : m.CurStateId;
        }
        static FieldInfo sQsrGame, sQsrMachine;
        static bool sQsrHooked, sQsrUnreadLogged;
        static int sQsrLeft;  // Sims of this world whose placement was skipped
        static int sQsrState = -2, sQsrSims, sQsrSkipped, sQsrMs, sQsrAt;
        static string sQsrWhy;

        // Totals per run of one state; a line at its first call, then at most one a second, and at each power of two.
        static void QsrLog(int state, bool skipped, string why, int ms)
        {
            int now = System.Environment.TickCount;
            bool first = state != sQsrState;
            if (first) { QsrFlush(); sQsrState = state; sQsrSims = sQsrSkipped = sQsrMs = 0; }
            sQsrSims++;
            sQsrWhy = why;
            if (skipped) sQsrSkipped++;
            sQsrMs += ms;
            if (!first && now - sQsrAt < 1000 && (sQsrSims & (sQsrSims - 1)) != 0) return;
            sQsrAt = now;
            QsrLine(first ? " first" : "");
        }

        // The exact totals of a run: at a state change, the world quit, after the teardown and at the next load.
        static void QsrFlush()
        {
            if (sQsrSims > 0) QsrLine(" final");
            sQsrState = -2;
            sQsrSims = 0;
        }
        static void QsrLine(string tail)
        {
            DiagLine("quitsimreset: state=" + sQsrState + " sims=" + sQsrSims + " skipped=" + sQsrSkipped + " ms=" + sQsrMs + tail
                + (sQsrSkipped == 0 ? " why=" + sQsrWhy : ""));  // why the last Sim kept EA's reset
        }
        // Kept until the first world event: a run without any "state=" line must still say whether the hooks went in.
        static readonly List<string> sQsrInstall = new List<string>();
        static void QsrInstall(string method, bool ok)
        {
            List<object> log = AppliedLog();  // a refused Patch leaves its reason as the last entry
            sQsrInstall.Add("quitsimreset: hook " + method + (ok ? " installed" : " NOT installed: " + (log.Count > 0 ? log[log.Count - 1] : "no reason logged")));
        }
        static void QsrWorldEvent(object sender, EventArgs e)
        {
            try { while (sQsrInstall.Count > 0 && DiagLine(sQsrInstall[0])) sQsrInstall.RemoveAt(0); }
            catch (Exception) { }
            try { QsrFlush(); }
            catch (Exception) { }
        }

        static void QsrForgetEvent(object sender, EventArgs e) { sQsrLeft = 0; }

        // No EA path saves after a skip (docs/12389), so nothing places the Sims; a save that does start (a mod's) is logged.
        static void QsrSaveStarts()
        {
            if (sQsrLeft > 0) DiagLine("quitsimreset: save started after a skip, unplaced=" + sQsrLeft);
        }

        public class HrResetHook
        {
            // the switch is named in the hook class so check-live-map.ts maps it (CkLive)
            static bool QsrOn() { return ShortcutOn("quitsimreset"); }
            // EA: if AttemptToFindSafeLocation finds a spot, place there (SetPosition, SetForward, out of and back into the
            // world, unhide, opaque, footprint); else Lot.Position of home lot / virtual home / current lot (non-world).
            public bool PutHook(bool sendHome)
            {
                Sim s = (Sim)(object)this;
                // quitsimreset (every Sim): the world is discarded and no save runs or waits, so the placement search is wasted
                int state;
                string why;
                bool skip = HhAuditCore.QsrSkip(QsrState, QsrOn, QsrSaving, out state, out why);
                if (skip) sQsrLeft++;
                int t0 = System.Environment.TickCount;
                try { return skip || Place(s, sendHome); }
                finally
                {
                    try
                    {
                        if (state == -1 && !sQsrUnreadLogged) { sQsrUnreadLogged = true; DiagLine("quitsimreset: game state not read, EA's reset runs, why=" + why); }
                        if (HhAuditCore.QsrLogs(state)) QsrLog(state, skip, why, System.Environment.TickCount - t0);
                    }
                    catch (Exception) { }
                }
            }
            bool Place(Sim s, bool sendHome)
            {
                bool hr = ShortcutOn("hiddenroomspawn");  // every Sim, household too (docs/289, Rodney 2026-11-18): acts only when the spot is bad (HrSpotBad)
                // safelocunhide (Batch582iLogic.cs, docs/582 B9 §5): any Sim; the copy below is EA's with the fallback unhide
                if (!hr && !ShortcutOn("safelocunhide")) return PutOrig(sendHome);
                Vector3 pos, fwd;
                bool found;
                try { found = s.AttemptToFindSafeLocation(sendHome, out pos, out fwd); }
                catch (Exception) { PatchCounters()[2390]++; return PutOrig(sendHome); }  // (EA's own call, which throws the same way)
                if (found)
                {
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    s.RemoveFromWorld();
                    s.AddToWorld();
                    s.SetHiddenFlags(HiddenFlags.Nothing);
                    s.SetOpacity(1f, 0f);
                    s.SimRoutingComponent.ForceUpdateDynamicFootprint();
                    return true;
                }
                Lot lot = s.LotHome ?? s.SimDescription.VirtualLotHome ?? s.LotCurrent;
                if (lot == null || lot.IsWorldLot) return true;
                bool repicked = false;
                Vector3 p = lot.Position;
                if (hr)
                {
                    try { p = HrResetFallback(s, lot, true, out repicked); }
                    catch (Exception) { PatchCounters()[2390]++; }
                }
                if (repicked) { PatchCounters()[2387]++; ShortcutLog(s.FullName + " -> hiddenroomspawn: reset fallback moved off the lot centre (hidden or closed room) on " + lot.Name); }
                s.SetPosition(p);
                SuAfterFallback(s);  // counts [3827] when safelocunhide is off
                s.SimRoutingComponent.ForceUpdateDynamicFootprint();
                return true;
            }
            // PutHook as released in v0.3.5 to v0.3.7, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen.
            public bool PutHook_v035(bool sendHome)
            {
                Sim s = (Sim)(object)this;
                bool hr = ShortcutOn("hiddenroomspawn");  // every Sim, household too (docs/289, Rodney 2026-11-18): acts only when the spot is bad (HrSpotBad)
                // safelocunhide (Batch582iLogic.cs, docs/582 B9 §5): any Sim; the copy below is EA's with the fallback unhide
                if (!hr && !ShortcutOn("safelocunhide")) return PutOrig(sendHome);
                Vector3 pos, fwd;
                bool found;
                try { found = s.AttemptToFindSafeLocation(sendHome, out pos, out fwd); }
                catch (Exception) { PatchCounters()[2390]++; return PutOrig(sendHome); }  // (EA's own call, which throws the same way)
                if (found)
                {
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    s.RemoveFromWorld();
                    s.AddToWorld();
                    s.SetHiddenFlags(HiddenFlags.Nothing);
                    s.SetOpacity(1f, 0f);
                    s.SimRoutingComponent.ForceUpdateDynamicFootprint();
                    return true;
                }
                Lot lot = s.LotHome ?? s.SimDescription.VirtualLotHome ?? s.LotCurrent;
                if (lot == null || lot.IsWorldLot) return true;
                bool repicked = false;
                Vector3 p = lot.Position;
                if (hr)
                {
                    try { p = HrResetFallback(s, lot, true, out repicked); }
                    catch (Exception) { PatchCounters()[2390]++; }
                }
                if (repicked) { PatchCounters()[2387]++; ShortcutLog(s.FullName + " -> hiddenroomspawn: reset fallback moved off the lot centre (hidden or closed room) on " + lot.Name); }
                s.SetPosition(p);
                SuAfterFallback(s);  // counts [3827] when safelocunhide is off
                s.SimRoutingComponent.ForceUpdateDynamicFootprint();
                return true;
            }
            public bool PutOrig(bool sendHome) { return false; } // receives Sim.AttemptToPutInSafeLocation's original header
        }

        public static class HrCornersHook
        {
            public static Vector3 CornersHook(Lot lot)
            {
                Vector3 p = CornersOrig(lot);
                if (lot == null || !ShortcutOn("hiddenroomspawn")) return p;
                try
                {
                    Sim probe = Sim.ActiveActor;  // EA's own probe for this search
                    if (!HrSpotBad(p, probe)) return p;
                    Vector3 alt = HrGoodSpot(lot, probe);
                    if (alt == Vector3.Invalid) return p;
                    PatchCounters()[2388]++;
                    return alt;
                }
                catch (Exception) { PatchCounters()[2390]++; return p; }
            }
            public static Vector3 CornersOrig(Lot lot) { return Vector3.Invalid; } // receives Service.GetPositionNearLotCorners' original header
        }

        public class HrCreateHook
        {
            public Sim CreateHook(Lot lot, SimDescription d)
            {
                SimDescription rsPrev = RsEnter(d);  // residentspawnslot (docs/582 B5 §8): resident placed by EA's door-slot test
                Sim s;
                try { s = CreateOrig(lot, d); }
                finally { RsLeave(rsPrev); }
                if (s == null || !ShortcutOn("hiddenroomspawn")) return s;
                try
                {
                    if (!HhAuditCore.HrActs(true, HrSpotBad(s.Position, s))) return s;  // every Sim, household too (docs/289)
                    Lot near = (d != null ? d.VirtualLotHome : null) ?? lot;
                    Vector3 alt = Service.GetPositionInRandomLot(near);
                    if (alt == Vector3.Invalid) return s;
                    // EA's placement sequence; the hidden and faded state EA gave the new Sim stays
                    s.SetPosition(alt);
                    s.RemoveFromWorld();
                    s.AddToWorld();
                    s.SimRoutingComponent.ForceUpdateDynamicFootprint();
                    PatchCounters()[2389]++;
                    ShortcutLog(s.FullName + " -> hiddenroomspawn: created service NPC moved from a hidden or closed room to the street near " + (near != null ? near.Name : "?"));
                }
                catch (Exception) { PatchCounters()[2390]++; }
                return s;
            }
            public Sim CreateOrig(Lot lot, SimDescription d) { return null; } // receives Service.CreateSim's original header
        }
    }
}

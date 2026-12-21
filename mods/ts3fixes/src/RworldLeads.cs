using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutCallback = Sims3.Gameplay.Autonomy.Callback;

namespace Ts3Fixes
{
    // docs/984 §5 leads, built 2026-12-04 (default off, not yet run in game). Four fixes:
    //
    // limoleak (counters 6635-6639). [verified, decompiled 1.67] Sim.GetOwnedAndUsableVehicle builds a new out-of-world
    // CarLimo (DestroyOnRelease) on every call for a FortuneTellerCareer ScamArtist at level >= kLevelNeededForLimoRide.
    // Most callers destroy a DestroyOnRelease answer they do not use; three only test its type and drop it:
    // SimRoutingComponent.SetRouteOptions (the Seasons UFO test, every route plan of the Sim),
    // SimRoutingComponent.UpdateRoutingOptionsFromLeader (UFO test for a new group leader) and
    // Sim.MakeSimGoHome(7 args) (`as IOwnableVehicle`: a CarLimo is not ownable, so the cast is null and the car is lost).
    // One car object leaks per call. Fix: while one of those three runs, VehPickHook notes each limo of that kind it
    // answers; when the site returns, a noted limo that is still out of the world, has no driver and is not the Sim's
    // reserved vehicle is destroyed, as EA's other callers do; only limos answered for the site's own Sim (a site can yield). Nothing visible changes (the car was never placed), so there
    // is no household variant. Counters: [6635] limos destroyed, [6636] noted limos left (placed, driven or reserved),
    // [6637] limos that would be destroyed with the switch off, [6638] errors.
    //
    // mailroute / mailroutehh (counters 6640-6643). [verified] Lot.RouteToMailbox(..., ref r, doRoute: false) always
    // leaves r set: an unplanned route when the lot has no mailbox, a failed one when the mailbox plan fails. VisitLot.Run
    // and Door's visit code test only `r != null` and run it: SimRoutingComponent.DoRoute on a failed plan runs
    // DoRouteFailureBehavior and adds ExitReason.RouteFailed before their own PlanToLotEx fallback (VisitLot removes that
    // exit reason, the Door code does not). [measured] 3,749 result-10 (NoDestinationSpecified) VisitLot / GoToLot rows in
    // our run logs. Fix: with doRoute false and a plan that did not succeed, r goes back as null; all five doRoute-false
    // callers then plan to the lot directly (VisitLot, Door, WelcomeWagonSituation, AskToStayOverDescendantHome test the
    // null or the bool). NPCs with mailroute; household and selectable Sims need mailroutehh as well.
    // Counters: [6640] routes dropped, [6641] household left (mailroutehh off), [6642] would drop (off), [6643] errors.
    //
    // lockvisit / lockvisithh (counters 6645-6650). [measured] 6,753 GoToLot plans with result 18 (DestinationPortalLocked),
    // up to 47 per Sim in one run: autonomous visits to a lot whose every door is locked to the Sim, planned again and again.
    // Fix: when an autonomous GoToLot below user-directed priority fails while every door of the target lot is locked to
    // the Sim (EA's CommonDoor.IsAllowedThrough), the pair (Sim, lot) is recorded; for kLockVisitMinutes sim-minutes the same
    // trip is refused at once (Run returns false, the same as EA's failure) while every door is still locked. A player lock
    // is never bypassed; a player order (not autonomous, or user-directed priority) is never refused or recorded; a
    // household Sim only with lockvisithh. Counters: [6645] rows recorded, [6646] trips refused, [6647] household left,
    // [6648] would refuse (off), [6649] rows dropped (expired or a door unlocked), [6650] errors.
    //
    // islandmemo / islandmemoverify (counters 6652-6657). [verified] UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker
    // counts the lot's objects of that type (Lot.CountObjects, native Query_CountObjectsOnLot) on every call; it runs for
    // every lot GetNearestLot tests (docs/677 stall leaf). Fix: the answer is kept per lot; the table is cleared when an
    // UnchartedIslandMarker starts up or is destroyed (object add / remove, lot placement), at build/buy exit, on any call
    // outside live mode and at world quit. Sim thread only. islandmemoverify counts a kept answer that differs from EA's.
    // Counters: [6652] calls, [6653] EA calls, [6654] hits, [6655] clears, [6656] verify mismatches, [6657] errors,
    // [26221] would (switch off, live mode, sim thread).
    public static partial class Fixes
    {
        static readonly int kSwLimoLeak = SwSlot("limoleak");
        static readonly int kSwMailRoute = SwSlot("mailroute");
        static readonly int kSwMailRouteHh = SwSlot("mailroutehh");
        static readonly int kSwLockVisit = SwSlot("lockvisit");
        static readonly int kSwLockVisitHh = SwSlot("lockvisithh");
        static readonly int kSwIslandMemo = SwSlot("islandmemo");
        static readonly int kSwIslandMemoVerify = SwSlot("islandmemoverify");

        static bool sLimoReady, sMailReady, sIslandReady;

        static void ApplyRworldLeads()
        {
            bool a = Patch(typeof(SimRoutingComponent), "UpdateRoutingOptionsFromLeader", new Type[] { typeof(Sim), typeof(Route) },
                typeof(LimoLeaderHook), "LeaderHook", "LeaderOrig");
            bool b = Patch(typeof(Sim), "MakeSimGoHome",
                new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(AutCallback), typeof(AutCallback), typeof(AutCallback) },
                typeof(LimoGoHomeHook), "GoHomeHook", "GoHomeOrig");
            sLimoReady = a && b;  // the third site is RouteOptionsHook (RouteFixes.cs)
            sMailReady = Patch(typeof(Lot), "RouteToMailbox",
                new Type[] { typeof(Sim), typeof(float), typeof(float), typeof(Route).MakeByRefType(), typeof(bool), typeof(Dictionary<Route.RouteOption, bool>), typeof(float), typeof(List<Sim>) },
                typeof(MailRouteHook), "MailHook", "MailOrig");
            bool c = Patch(typeof(UnchartedIslandMarker), "DoesLotHaveUnchartedIslandMarker", new Type[] { typeof(Lot) }, typeof(IslandMemoHook), "HasHook", "HasOrig");
            bool d = Patch(typeof(UnchartedIslandMarker), "OnStartup", Type.EmptyTypes, typeof(IslandMarkerHook), "StartHook", "StartOrig");
            bool e = Patch(typeof(UnchartedIslandMarker), "Destroy", Type.EmptyTypes, typeof(IslandMarkerHook), "DestroyHook", "DestroyOrig");
            sIslandReady = c && d && e;
            World.OnWorldQuitEventHandler += delegate { sLockVisit.Clear(); IslandClear(); sLimoNew.Clear(); sLimoSim.Clear(); sLimoDepth = 0; };
            LotManager.ExitingBuildBuyMode += IslandClear;
        }

        // ---- limoleak ------------------------------------------------------------------------------------------------
        static readonly List<Vehicle> sLimoNew = new List<Vehicle>();
        static readonly List<Sim> sLimoSim = new List<Sim>();  // the Sim each noted limo was answered for
        static int sLimoDepth;

        internal static int LimoEnter() { sLimoDepth++; return sLimoNew.Count; }

        internal static void LimoExit(int mark, Sim s)
        {
            sLimoDepth--;
            if (sLimoDepth < 0) sLimoDepth = 0;
            if (sLimoNew.Count <= mark || sLimoSim.Count != sLimoNew.Count) return;
            int[] c = PatchCounters();
            try
            {
                bool on = SwOn(kSwLimoLeak);
                Vehicle reserved = s != null ? s.GetReservedVehicle() : null;
                for (int i = mark; i < sLimoNew.Count; i++)
                {
                    Vehicle v = sLimoNew[i];
                    if (v == null) continue;
                    // a site can yield (MakeSimGoHome, SetRouteOptions): another Sim's limo noted meanwhile belongs to its own caller
                    if (!ReferenceEquals(sLimoSim[i], s)) { c[6636]++; continue; }
                    if (!RworldCore.LimoDrop(v.InWorld, v.Driver != null, ReferenceEquals(v, reserved))) { c[6636]++; continue; }
                    if (!on) { c[6637]++; continue; }
                    v.Destroy();
                    c[6635]++;
                }
            }
            catch (Exception) { c[6638]++; }
            finally { sLimoSim.RemoveRange(mark, sLimoNew.Count - mark); sLimoNew.RemoveRange(mark, sLimoNew.Count - mark); }
        }

        // VehPickHook: an answer of GetOwnedAndUsableVehicle while a leak site runs
        internal static void LimoNote(Sim s, Vehicle v)
        {
            if (sLimoDepth <= 0 || v == null || !(v is CarLimo) || !v.DestroyOnRelease || v.InWorld || OnWorker()) return;
            try { if (LimoScam(s) && !sLimoNew.Contains(v)) { sLimoNew.Add(v); sLimoSim.Add(s); } }
            catch (Exception) { PatchCounters()[6638]++; }
        }

        // the condition of EA's limo branch (FortuneTellerCareer ScamArtist at the limo level)
        static bool LimoScam(Sim s)
        {
            FortuneTellerCareer f = s != null && s.CareerManager != null ? s.CareerManager.Occupation as FortuneTellerCareer : null;
            return f != null && f.CurLevelBranchName == "ScamArtist" && f.Level >= FortuneTellerCareer.kLevelNeededForLimoRide;
        }

        public class LimoLeaderHook : SimRoutingComponent
        {
            public void LeaderHook(Sim newLeader, Route r)
            {
                int mark = LimoEnter();
                try { LeaderOrig(newLeader, r); }
                finally { LimoExit(mark, newLeader); }
            }
            public void LeaderOrig(Sim newLeader, Route r) { } // receives SimRoutingComponent.UpdateRoutingOptionsFromLeader's original body
        }

        public class LimoGoHomeHook
        {
            public static bool GoHomeHook(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, AutCallback startedCallback, AutCallback completedCallback, AutCallback failedCallback)
            {
                int mark = LimoEnter();
                try { return GoHomeOrig(sim, drivenSimsGoHomeWith, priority, walkStyle, startedCallback, completedCallback, failedCallback); }
                finally { LimoExit(mark, sim); }
            }
            public static bool GoHomeOrig(Sim sim, bool drivenSimsGoHomeWith, InteractionPriority priority, Sim.WalkStyle walkStyle, AutCallback startedCallback, AutCallback completedCallback, AutCallback failedCallback) { return false; } // receives Sim.MakeSimGoHome(7 args)'s original body
        }

        // ---- mailroute -----------------------------------------------------------------------------------------------
        public class MailRouteHook : Lot
        {
            public bool MailHook(Sim actor, float minDistance, float maxDistance, ref Route r, bool doRoute, Dictionary<Route.RouteOption, bool> routeOptions, float maxRouteDistance, List<Sim> followers)
            {
                bool res = MailOrig(actor, minDistance, maxDistance, ref r, doRoute, routeOptions, maxRouteDistance, followers);
                try
                {
                    if (!RworldCore.MailDrop(doRoute, r != null, r != null && r.PlanResult.Succeeded())) return res;
                    int[] c = PatchCounters();
                    if (!SwOn(kSwMailRoute)) { c[6642]++; return res; }
                    if (IsPlayerSim(actor) && !SwOn(kSwMailRouteHh)) { c[6641]++; return res; }
                    r = null;
                    c[6640]++;
                }
                catch (Exception) { PatchCounters()[6643]++; }
                return res;
            }
            public bool MailOrig(Sim actor, float minDistance, float maxDistance, ref Route r, bool doRoute, Dictionary<Route.RouteOption, bool> routeOptions, float maxRouteDistance, List<Sim> followers) { return false; } // receives Lot.RouteToMailbox(8 args)'s original body
        }

        // ---- lockvisit (called from GoToLotHook, Fixes.cs) -----------------------------------------------------------
        static readonly Dictionary<ulong, Dictionary<ulong, float>> sLockVisit = new Dictionary<ulong, Dictionary<ulong, float>>();

        // the trip's scope; out: the Sim (null = out of scope)
        static Sim LockVisitScope(GoToLot g)
        {
            Sim s = g.Actor as Sim;
            if (s == null || s.SimDescription == null || g.Target == null || g.Target.IsWorldLot || OnWorker()) return null;
            bool user = g.GetPriority().Level >= InteractionPriorityLevel.UserDirected;
            bool hh = IsPlayerSim(s);
            if (!g.Autonomous || user) return null;
            if (hh && !SwOn(kSwLockVisitHh)) { if (SwOn(kSwLockVisit)) PatchCounters()[6647]++; return null; }
            return RworldCore.LockScope(true, false, hh, true) ? s : null;
        }

        static void LockDoors(Sim s, Lot lot, out int doors, out int locked)
        {
            doors = 0; locked = 0;
            foreach (CommonDoor door in lot.GetObjects<CommonDoor>())
            {
                doors++;
                if (!door.IsAllowedThrough(s)) locked++;
            }
        }

        // true = refuse this trip now (EA's failure result, no route plan)
        internal static bool LockVisitBefore(GoToLot g)
        {
            try
            {
                Dictionary<ulong, float> row;
                Sim s = sLockVisit.Count == 0 ? null : LockVisitScope(g);
                if (s == null || !sLockVisit.TryGetValue(s.SimDescription.SimDescriptionId, out row)) return false;
                float at;
                if (!row.TryGetValue(g.Target.LotId, out at)) return false;
                int doors, locked;
                LockDoors(s, g.Target, out doors, out locked);
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                int[] c = PatchCounters();
                if (!RworldCore.LockRefuse(now, at, Math.Max(Instantiator.kLockVisitMinutes, 0f), RworldCore.LockAll(doors, locked, s.LotCurrent == g.Target)))
                {
                    row.Remove(g.Target.LotId);
                    if (row.Count == 0) sLockVisit.Remove(s.SimDescription.SimDescriptionId);
                    c[6649]++;
                    return false;
                }
                if (!SwOn(kSwLockVisit)) { c[6648]++; return false; }
                c[6646]++;
                return true;
            }
            catch (Exception) { PatchCounters()[6650]++; return false; }
        }

        internal static void LockVisitAfter(GoToLot g, bool ok)
        {
            if (ok) return;
            try
            {
                Sim s = LockVisitScope(g);
                if (s == null) return;
                int doors, locked;
                LockDoors(s, g.Target, out doors, out locked);
                if (!RworldCore.LockAll(doors, locked, s.LotCurrent == g.Target)) return;
                ulong id = s.SimDescription.SimDescriptionId;
                Dictionary<ulong, float> row;
                if (!sLockVisit.TryGetValue(id, out row))
                {
                    if (sLockVisit.Count >= 512) sLockVisit.Clear();
                    row = new Dictionary<ulong, float>();
                    sLockVisit[id] = row;
                }
                row[g.Target.LotId] = SimClock.ElapsedTime(TimeUnit.Minutes);
                PatchCounters()[6645]++;
            }
            catch (Exception) { PatchCounters()[6650]++; }
        }

        // ---- islandmemo ----------------------------------------------------------------------------------------------
        static readonly Dictionary<ulong, bool> sIsland = new Dictionary<ulong, bool>();

        static void IslandClear()
        {
            if (sIsland.Count == 0) return;
            sIsland.Clear();
            PatchCounters()[6655]++;
        }

        public class IslandMemoHook
        {
            public static bool HasHook(Lot lot)
            {
                int[] c = PatchCounters();
                c[6652]++;
                if (lot == null || !SwOn(kSwIslandMemo) || OnWorker())
                {
                    if (lot != null && !OnWorker() && GameStates.IsLiveState) c[26221]++;  // would: a memoable call with the switch off
                    c[6653]++;
                    return HasOrig(lot);
                }
                bool kept;
                try
                {
                    if (!GameStates.IsLiveState) { IslandClear(); c[6653]++; return HasOrig(lot); }
                    if (sIsland.TryGetValue(lot.LotId, out kept))
                    {
                        c[6654]++;
                        if (SwOn(kSwIslandMemoVerify))
                        {
                            bool ea = HasOrig(lot);
                            c[6653]++;
                            if (ea != kept) { c[6656]++; sIsland[lot.LotId] = ea; }
                            return ea;
                        }
                        return kept;
                    }
                }
                catch (Exception) { c[6657]++; }
                bool r = HasOrig(lot);
                c[6653]++;
                try { sIsland[lot.LotId] = r; } catch (Exception) { c[6657]++; }
                return r;
            }
            public static bool HasOrig(Lot lot) { return false; } // receives UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker's original body
        }

        public class IslandMarkerHook : UnchartedIslandMarker
        {
            public void StartHook() { IslandClear(); StartOrig(); }
            public void StartOrig() { } // receives UnchartedIslandMarker.OnStartup's original body
            public void DestroyHook() { IslandClear(); DestroyOrig(); }
            public void DestroyOrig() { } // receives UnchartedIslandMarker.Destroy's original body
        }

        static string RwLeadCounters()
        {
            int[] c = PatchCounters();
            return "limoleak: destroyed " + c[6635] + ", left " + c[6636] + ", would " + c[6637] + ", errors " + c[6638]
                + "; mailroute: dropped " + c[6640] + ", household left " + c[6641] + ", would " + c[6642] + ", errors " + c[6643]
                + "; lockvisit: recorded " + c[6645] + ", refused " + c[6646] + ", household left " + c[6647] + ", would " + c[6648] + ", dropped " + c[6649] + ", errors " + c[6650]
                + "; islandmemo: calls " + c[6652] + ", EA " + c[6653] + ", hits " + c[6654] + ", clears " + c[6655] + ", verify mismatches " + c[6656] + ", errors " + c[6657];
        }

        // RworldLeadsCheck run: islandmemo asks every lot twice (second pass hits, same answers as EA); mailroute asks the
        // active Sim's mailbox route of a lot with no mailbox (or the first other lot) with doRoute false and reports whether
        // r came back null; limoleak runs the go-home site for nobody (null Sim is refused by EA) only to prove the swap.
        public static object RworldLeadsCheck(string what)
        {
            string counters = RwLeadCounters();
            if (what == "result") return counters;
            if (what != "run") return "rworldleads <run|result>";
            string missing = "";
            if (!sLimoReady) missing = EpJoin(missing, "limoleak swaps");
            if (!sMailReady) missing = EpJoin(missing, "Lot.RouteToMailbox swap");
            if (!sIslandReady) missing = EpJoin(missing, "islandmemo swaps");
            int lots = 0, diff = 0, hits0 = PatchCounters()[6654];
            string mail = "not asked";
            try
            {
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.IsWorldLot) continue;
                    lots++;
                    bool a = UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(l);
                    bool b = UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(l);
                    if (a != b || b != IslandMemoHook.HasOrig(l)) diff++;
                }
                Sim s = Sim.ActiveActor;
                if (s != null)
                    foreach (Lot l in LotManager.AllLots)
                    {
                        if (l.IsWorldLot || l == s.LotCurrent || l.FindMailbox() != null) continue;
                        Route r = null;
                        l.RouteToMailbox(s, Lot.kMailboxRouteMin, Lot.kMailboxRouteMax, ref r, false);
                        mail = "lot without a mailbox: route " + (r == null ? "null (fixed)" : "kept unplanned (EA)");
                        break;
                    }
            }
            catch (Exception e) { missing = EpJoin(missing, "threw " + e.GetType().Name); }
            int hits = PatchCounters()[6654] - hits0;
            bool on = ShortcutOn("islandmemo") && ShortcutOn("mailroute") && ShortcutOn("mailroutehh");
            bool fixedNow = on && hits > 0 && diff == 0 && mail.IndexOf("null") >= 0;
            return B582Line("rworldleads", on, "island hits " + hits + ", answers that differ " + diff + " of " + lots + "; " + mail, fixedNow,
                "limoleak and lockvisit are counted in natural play", missing.Length == 0 && lots > 0 && diff == 0, missing, counters);
        }
    }
}

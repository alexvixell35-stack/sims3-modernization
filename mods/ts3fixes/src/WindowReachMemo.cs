using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // windowreachmemo / windowreachmemohh (tunings kWindowReachMemo, kWindowReachMemoHh, kWindowReachMemoMinutes 30; default
    // off; docs/714). Lag in the firefighter's large-fire emergency on tall apartment buildings.
    // [measured, player ts3native.log 2026-12-09, Bridgeport apartment fire] 2,794 failing sync route plans to the
    // building's own window spots in 6 bursts about a minute apart (272-660 plans, 322-976 ms of planning each, 3,585 ms in
    // all), every one routed as whichever Sim was selected: the firefighter (ExtinguishWindow, ConvinceToRun, idle), his
    // wife at home on another lot (GoHome, a social), an elder (MournInteraction). Each window gives two plans, both
    // FailedBecauseNoDestinationSpecified (the radial range around a window 17-31 m up, then at terrain height, has no
    // valid outdoor point on the lot).
    // [verified, decompiled] Windows.SpreadWindowFire (a repeating 5 sim-minute alarm on every burning window) walks
    // all the lot's windows and asks TestCanBeSetOnFire of each until one passes; TestCanBeSetOnFire ends with
    // PlanRouteToExtinguish(Sim.ActiveActor), two sync plans (Route.Plan at the window, then at terrain height). EA's
    // intent: only light a window a firefighter can reach. Nothing remembers the answer, so every alarm of every burning
    // window plans every unreachable window again; FireFightingJob's WindowFires setup asks the same test.
    // ExtinguishBase.RemoveFire (the firefighter's own ExtinguishWindow) plans every burning window the same way each pass.
    // Fix: Windows.PlanRouteToExtinguish remembers, per (window, router, cone side), an answer whose final plan found no
    // destination (geometry, not the router's path), for kWindowReachMemoMinutes sim-minutes while the window stays in
    // place; a fresh entry returns a route that failed the same way without planning. The caller sees EA's answer: the
    // spread picks the same next window, RemoveFire starts EA's 15-minute self-extinguish alarm as it does on a failure.
    // No teleport, no route change. windowreachmemo: the spread / setup probe (no Sim acts on it) and NPC firefighters;
    // windowreachmemohh: the household firefighter's own extinguish runs. Installed when either is on at load.
    // Counters: [8220] probe plans skipped, [8221] NPC plans skipped, [8222] household plans skipped, [8223] would skip
    // (switch off), [8224] answers remembered, [8225] errors, [8226-8229] spare (each skip saves two sync plans).
    public static partial class Fixes
    {
        const int kWrm = 8220;
        sealed class WrmEntry { public float Min; public Vector3 Pos; }
        static readonly Dictionary<string, WrmEntry> sWrm = new Dictionary<string, WrmEntry>();
        static int sWrmProbe;  // > 0 while TestCanBeSetOnFire runs (sim thread)
        static string sWrmMissing = "";

        static void ApplyWindowReachMemo()
        {
            if (!Instantiator.kWindowReachMemo && !Instantiator.kWindowReachMemoHh) return;
            sWrmMissing = ((NotPatchable(typeof(Windows), "PlanRouteToExtinguish", new Type[] { typeof(Sim) }) ?? "") + " "
                + (NotPatchable(typeof(Windows), "TestCanBeSetOnFire", Type.EmptyTypes) ?? "")).Trim();
            if (sWrmMissing.Length > 0) { AppliedLog().Add("windowreachmemo: not patchable: " + sWrmMissing); return; }
            TunedLog("kWindowReachMemo", Patch(typeof(Windows), "PlanRouteToExtinguish", new Type[] { typeof(Sim) }, typeof(WrmHook), "PlanHook", "PlanOrig")
                & Patch(typeof(Windows), "TestCanBeSetOnFire", Type.EmptyTypes, typeof(WrmHook), "TestHook", "TestOrig"),
                "Windows.PlanRouteToExtinguish, Windows.TestCanBeSetOnFire");
        }

        static string WrmKey(Windows w, Sim actor)
        {
            bool front = w.GetRoomIdContainingFrontTile() == actor.RoomId;  // EA's cone side
            return w.ObjectId.Value.ToString("X") + "/" + actor.ObjectId.Value.ToString("X") + (front ? "/f" : "/b");
        }

        public class WrmHook
        {
            public bool TestHook()
            {
                sWrmProbe++;
                try { return TestOrig(); }
                finally { sWrmProbe--; }
            }
            public bool TestOrig() { return false; } // receives Windows.TestCanBeSetOnFire's original

            public Route PlanHook(Sim actor)
            {
                Windows w = (Windows)(object)this;
                string key = null;
                bool probe = sWrmProbe > 0;
                try
                {
                    if (actor != null)
                    {
                        key = WrmKey(w, actor);
                        WrmEntry e;
                        float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                        bool hit = sWrm.TryGetValue(key, out e)
                            && WindowReachMemoCore.Fresh(now, e.Min, Instantiator.kWindowReachMemoMinutes, (e.Pos - w.Position).LengthSqr() < 0.01f);
                        bool player = !probe && IsPlayerSim(actor);
                        int v = WindowReachMemoCore.Decide(hit, probe, player, ShortcutOn("windowreachmemo"), ShortcutOn("windowreachmemohh"));
                        if (v == WindowReachMemoCore.kSkip)
                        {
                            PatchCounters()[probe ? kWrm : (player ? kWrm + 2 : kWrm + 1)]++;
                            Route r = actor.CreateRoute();
                            RoutePlanResult pr = r.PlanResult;
                            pr.mType = RoutePlanResultType.FailedBecauseNoDestinationSpecified;
                            r.PlanResult = pr;
                            return r;
                        }
                        if (v == WindowReachMemoCore.kWould) PatchCounters()[kWrm + 3]++;
                        if (!hit && e != null) sWrm.Remove(key);
                    }
                }
                catch (Exception) { PatchCounters()[kWrm + 5]++; key = null; }
                int t0 = System.Environment.TickCount;
                Route route = PlanOrig(actor);
                try
                {
                    int[] pc = PatchCounters();
                    pc[kWrm + 6]++;
                    pc[kWrm + 7] += unchecked(System.Environment.TickCount - t0);
                    if (key != null && route != null && WindowReachMemoCore.Remember(route.PlanResult.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified))
                    {
                        if (sWrm.Count > 4096) sWrm.Clear();  // bound: a long session on many lots
                        sWrm[key] = new WrmEntry { Min = SimClock.ElapsedTime(TimeUnit.Minutes), Pos = w.Position };
                        PatchCounters()[kWrm + 4]++;
                    }
                }
                catch (Exception) { PatchCounters()[kWrm + 5]++; }
                return route;
            }
            public Route PlanOrig(Sim actor) { return null; } // receives Windows.PlanRouteToExtinguish(Sim)'s original
        }

        // ---- WindowReachMemoCheck (test only, docs/714 §5): the emergency's own WindowFires step on a chosen lot ----
        //   light   pick a lot (an apartment building first, never the active household's home) with upper-floor outside
        //           windows (level 1, EA's spread limit is below 2) and light the first 3 the way FireFightingJob does
        //           (Windows.StartOnFire(OnFire, spreadable: true)); the memo is emptied so each arm starts cold
        //   state   burning windows on that lot (count and ids) and the counters 8220-8227
        //   clear   put every window fire on that lot out (Windows.ExtinguishFire) and empty the memo
        static Lot sWrmLot;

        static List<Windows> WrmUpper(Lot lot)
        {
            List<Windows> l = new List<Windows>();
            foreach (Windows w in lot.GetObjects<Windows>())
                if (w != null && !w.HasBeenDestroyed && w.Level == 1 && w.ConnectsToRoom(0) && !w.IsOnFire()) l.Add(w);
            return l;
        }

        static string WrmCounters()
        {
            int[] c = PatchCounters();
            return "skipped probe " + c[kWrm] + " npc " + c[kWrm + 1] + " hh " + c[kWrm + 2] + ", would " + c[kWrm + 3] + ", remembered " + c[kWrm + 4]
                + ", errors " + c[kWrm + 5] + ", EA calls " + c[kWrm + 6] + " (" + (2 * c[kWrm + 6]) + " plans) " + c[kWrm + 7] + " ms";
        }

        public static object WindowReachMemoCheck(string what)
        {
            try
            {
                if (what == "light")
                {
                    Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                    Lot best = null; int bestN = 0;
                    foreach (Lot lot in LotManager.AllLots)
                    {
                        if (lot == null || lot.IsWorldLot || lot == home) continue;
                        int n = WrmUpper(lot).Count;
                        if (n < 6) continue;
                        int score = n + (lot.HasVirtualResidentialSlots ? 1000 : 0);
                        if (score > bestN) { bestN = score; best = lot; }
                    }
                    if (best == null) return "windowreachmemo light: NO CASE (no lot with 6 upper outside windows)";
                    sWrmLot = best;
                    sWrm.Clear();
                    List<Windows> up = WrmUpper(best);
                    StringBuilder sb = new StringBuilder("windowreachmemo light: lot " + best.LotId.ToString("X") + (best.HasVirtualResidentialSlots ? " apt" : "")
                        + ", upper outside windows " + up.Count + ", lit");
                    for (int i = 0; i < 3 && i < up.Count; i++) { up[i].StartOnFire(Windows.FireStates.OnFire, true); sb.Append(' ').Append(up[i].ObjectId.Value.ToString("X")); }
                    return sb.Append("; ").Append(WrmCounters()).ToString();
                }
                if (sWrmLot == null) return "windowreachmemo " + what + ": no lot (run light first)";
                List<string> ids = new List<string>();
                foreach (Windows w in sWrmLot.GetObjects<Windows>())
                    if (w != null && w.IsOnFire()) { if (what == "clear") w.ExtinguishFire(); else ids.Add(w.ObjectId.Value.ToString("X")); }
                if (what == "clear") { sWrm.Clear(); return "windowreachmemo clear: done; " + WrmCounters(); }
                ids.Sort();
                return "windowreachmemo state: burning " + ids.Count + " [" + string.Join(" ", ids.ToArray()) + "]; switch " + (ShortcutOn("windowreachmemo") ? "on" : "off") + "; " + WrmCounters();
            }
            catch (Exception e) { return "windowreachmemo " + what + ": error " + e.GetType().Name + " " + e.Message; }
        }
    }
}

using System;
using System.Collections.Generic;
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
                Route route = PlanOrig(actor);
                try
                {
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
    }
}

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
    // windowreachmemohh: the household firefighter's own extinguish runs (needs windowreachmemo). Installed when windowreachmemo is on at load.
    // Counters: [8220] probe plans skipped, [8221] NPC plans skipped, [8222] household plans skipped, [8223] would skip
    // (switch off), [8224] answers remembered, [8225] errors, [8226] EA calls, [8227] EA ms, [8228] spread test with no
    // active Sim answered false (windowreachmemo; EA would throw), [8229] spare (each skip saves two sync plans).
    public static partial class Fixes
    {
        const int kWrm = 8220;
        sealed class WrmEntry { public float Min; public Vector3 Pos; }
        static readonly Dictionary<string, WrmEntry> sWrm = new Dictionary<string, WrmEntry>();
        static int sWrmProbe;  // > 0 while TestCanBeSetOnFire runs (sim thread)
        static string sWrmMissing = "";
        static bool sWrmInstalled;

        static void ApplyWindowReachMemo()
        {
            if (!Instantiator.kWindowReachMemo) return;  // windowreachmemohh needs windowreachmemo
            sWrmMissing = ((NotPatchable(typeof(Windows), "PlanRouteToExtinguish", new Type[] { typeof(Sim) }) ?? "") + " "
                + (NotPatchable(typeof(Windows), "TestCanBeSetOnFire", Type.EmptyTypes) ?? "")).Trim();
            if (sWrmMissing.Length > 0) { AppliedLog().Add("windowreachmemo: not patchable: " + sWrmMissing); return; }
            sWrmInstalled = Patch(typeof(Windows), "PlanRouteToExtinguish", new Type[] { typeof(Sim) }, typeof(WrmHook), "PlanHook", "PlanOrig")
                & Patch(typeof(Windows), "TestCanBeSetOnFire", Type.EmptyTypes, typeof(WrmHook), "TestHook", "TestOrig");
            TunedLog("kWindowReachMemo", sWrmInstalled, "Windows.PlanRouteToExtinguish, Windows.TestCanBeSetOnFire");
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
                // EA plans the reach as Sim.ActiveActor and never checks it: with no active Sim (a load, a household switch,
                // edit town) PlanRouteToExtinguish(null) throws out of the spread alarm / FireFightingJob's setup. EA's own
                // answer for a window nobody can reach is false (the window is not lit).
                if (Sim.ActiveActor == null && ShortcutOn("windowreachmemo")) { PatchCounters()[kWrm + 8]++; return false; }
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

        // ---- WindowReachMemoCheck (test only, docs/714 §5): EA's window spread test, forced on a chosen lot ----
        //   pick     a lot (an apartment building first, never the active household's home) with 6+ upper outside windows
        //   probe N  N passes of EA's own Windows.TestCanBeSetOnFire over every window of that lot not on fire (the loop of
        //            FireFightingJob's WindowFires setup and of every SpreadWindowFire alarm, without its stop at the first
        //            pass), routed as EA routes it (Sim.ActiveActor); per pass: windows that pass, EA calls, ms, skips
        //   reset    empty the memo (each arm starts cold)
        //   hh N     N passes of EA's Windows.PlanRouteToExtinguish(Sim.ActiveActor) called directly over the same windows: the
        //            household firefighter's own extinguish plan (ExtinguishBase.RemoveFire's path, router = a household Sim),
        //            judged by windowreachmemohh; per pass: no-destination answers, EA calls, household skips, would
        //   result   one log line per switch: would [8223], fixed [8220] probe / [8222] household, errors [8225]
        // Read-only for the world: no window is lit (lighting by hand leaves them charred for the next arm).
        static Lot sWrmLot;

        static string WrmCounters()
        {
            int[] c = PatchCounters();
            return "skipped probe " + c[kWrm] + " npc " + c[kWrm + 1] + " hh " + c[kWrm + 2] + ", would " + c[kWrm + 3] + ", remembered " + c[kWrm + 4]
                + ", errors " + c[kWrm + 5] + ", EA calls " + c[kWrm + 6] + " (" + (2 * c[kWrm + 6]) + " plans) " + c[kWrm + 7] + " ms";
        }

        // BROKEN: switch off and a remembered no-destination window was planned again; FIXED: switch on and it was skipped.
        static string WrmVerdict(bool on, int skipped, int would)
        {
            return on ? (skipped > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && skipped == 0 ? "BROKEN" : "NOBUG");
        }

        public static object WindowReachMemoCheck(string what)
        {
            try
            {
                if (what == "reset") { sWrm.Clear(); return "windowreachmemo reset: hook " + (sWrmInstalled ? "live" : "NOT installed") + "; " + WrmCounters(); }
                if (what == "pick" || sWrmLot == null)
                {
                    Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                    Lot best = null; int bestN = 0;
                    foreach (Lot lot in LotManager.AllLots)
                    {
                        if (lot == null || lot.IsWorldLot || lot == home) continue;
                        int n = 0;
                        foreach (Windows w in lot.GetObjects<Windows>()) if (w != null && w.Level == 1 && w.ConnectsToRoom(0)) n++;
                        if (n < 6) continue;
                        int score = n + (lot.HasVirtualResidentialSlots ? 1000 : 0);
                        if (score > bestN) { bestN = score; best = lot; }
                    }
                    if (best == null) return "windowreachmemo pick: NO CASE (no lot with 6 upper outside windows)";
                    sWrmLot = best;
                    if (what == "pick") return "windowreachmemo pick: lot " + best.LotId.ToString("X") + (best.HasVirtualResidentialSlots ? " apt" : "") + ", windows " + best.GetObjects<Windows>().Length;
                }
                if (what.StartsWith("probe"))
                {
                    int passes = 1;
                    if (what.Length > 6) int.TryParse(what.Substring(6), out passes);
                    StringBuilder sb = new StringBuilder("windowreachmemo probe: switch " + (ShortcutOn("windowreachmemo") ? "on" : "off") + ", router "
                        + (Sim.ActiveActor != null ? Sim.ActiveActor.FullName : "none") + ", hook " + (sWrmInstalled ? "live" : "NOT installed"));
                    int[] c = PatchCounters();
                    int sk00 = c[kWrm], wo00 = c[kWrm + 3];
                    for (int p = 1; p <= passes; p++)
                    {
                        int calls0 = c[kWrm + 6], ms0 = c[kWrm + 7], sk0 = c[kWrm], wo0 = c[kWrm + 3], ok = 0, asked = 0;
                        int t0 = System.Environment.TickCount;
                        foreach (Windows w in sWrmLot.GetObjects<Windows>())
                        {
                            if (w == null || w.HasBeenDestroyed || w.IsOnFire()) continue;
                            asked++;
                            if (w.TestCanBeSetOnFire()) ok++;
                        }
                        sb.Append("; pass ").Append(p).Append(": asked ").Append(asked).Append(" pass ").Append(ok).Append(", EA calls ").Append(c[kWrm + 6] - calls0)
                          .Append(" (").Append(2 * (c[kWrm + 6] - calls0)).Append(" plans) ").Append(c[kWrm + 7] - ms0).Append(" ms, skipped ").Append(c[kWrm] - sk0)
                          .Append(", would ").Append(c[kWrm + 3] - wo0).Append(", wall ").Append(unchecked(System.Environment.TickCount - t0)).Append(" ms");
                    }
                    return sb.Append("; verdict: ").Append(WrmVerdict(ShortcutOn("windowreachmemo"), c[kWrm] - sk00, c[kWrm + 3] - wo00))
                        .Append("; total ").Append(WrmCounters()).ToString();
                }
                if (what.StartsWith("hh"))
                {
                    int passes = 1;
                    if (what.Length > 3) int.TryParse(what.Substring(3), out passes);
                    Sim a = Sim.ActiveActor;
                    if (a == null) return "windowreachmemo hh: NO CASE (no active Sim)";
                    StringBuilder sb = new StringBuilder("windowreachmemo hh: switch " + (ShortcutOn("windowreachmemo") ? "on" : "off") + ", hh "
                        + (ShortcutOn("windowreachmemohh") ? "on" : "off") + ", household router " + IsPlayerSim(a) + ", hook " + (sWrmInstalled ? "live" : "NOT installed"));
                    int[] c = PatchCounters();
                    int hh00 = c[kWrm + 2], wo00 = c[kWrm + 3];
                    for (int p = 1; p <= passes; p++)
                    {
                        int calls0 = c[kWrm + 6], hh0 = c[kWrm + 2], wo0 = c[kWrm + 3], asked = 0, noDest = 0;
                        foreach (Windows w in sWrmLot.GetObjects<Windows>())
                        {
                            if (w == null || w.HasBeenDestroyed || w.IsOnFire()) continue;
                            asked++;
                            Route r = w.PlanRouteToExtinguish(a);  // the hooked EA method, called directly
                            if (r != null && r.PlanResult.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified) noDest++;
                        }
                        sb.Append("; pass ").Append(p).Append(": asked ").Append(asked).Append(" no dest ").Append(noDest).Append(", EA calls ").Append(c[kWrm + 6] - calls0)
                          .Append(", skipped hh ").Append(c[kWrm + 2] - hh0).Append(", would ").Append(c[kWrm + 3] - wo0);
                    }
                    return sb.Append("; verdict: ").Append(WrmVerdict(ShortcutOn("windowreachmemo") && ShortcutOn("windowreachmemohh"), c[kWrm + 2] - hh00, c[kWrm + 3] - wo00))
                        .Append("; total ").Append(WrmCounters()).ToString();
                }
                if (what == "result")
                {
                    int[] c = PatchCounters();
                    string l1 = "windowreachmemo result (switch " + (ShortcutOn("windowreachmemo") ? "on" : "off") + "): would 8223=" + c[kWrm + 3]
                        + ", fixed 8220=" + c[kWrm] + ", errors 8225=" + c[kWrm + 5];
                    string l2 = "windowreachmemohh result (switch " + (ShortcutOn("windowreachmemo") && ShortcutOn("windowreachmemohh") ? "on" : "off") + "): would 8223="
                        + c[kWrm + 3] + ", fixed 8222=" + c[kWrm + 2] + ", errors 8225=" + c[kWrm + 5];
                    DiagLine(l1);
                    DiagLine(l2);
                    return l1 + "; " + l2;
                }
                return "windowreachmemo <pick|probe N|hh N|reset|result>";
            }
            catch (Exception e) { return "windowreachmemo " + what + ": error " + e.GetType().Name + " " + e.Message; }
        }
    }
}

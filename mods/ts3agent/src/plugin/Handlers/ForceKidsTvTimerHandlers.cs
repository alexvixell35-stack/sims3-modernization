using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // kidstvtimer_force (repro kidstvtimer-force, docs/5500): the state EA's WatchTV leaves behind when a watch exits
    // between Pregnancy.StartWatchingKidsTv and its end-of-Run stop (home movie in use, reset, channel change before the
    // Sim joins the watcher list): the timer open while no watch runs.
    //   {op: "setup"}   picks a pregnant NPC (not selectable, not in the active household) with no TV watch running and a TV
    //                   in the world; if no NPC is pregnant, starts one with EA's Pregnancy.Start (undone by "undo"). Saves
    //                   her timer and multiplier (restored by "undo") and closes the timer.
    //   {op: "trigger"} EA's StartWatchingKidsTv twice (the second start finds the timer open, as a later watch does after a
    //                   leak), then a TV.WatchTV instance of hers (EA's Singleton.CreateInstance on that TV) whose Cleanup
    //                   runs, as EA runs it for a watch that exits or is cancelled. Counters are taken around these calls.
    //   {op: "read"}    line "kidstvtimer force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = timer still open after Cleanup and would counted; FIXED = timer closed by the fix, no
    //                   pay-out (multiplier unchanged), fixed counters up.
    //   {op: "undo"}    restores the timer and multiplier; clears a pregnancy setup started.
    public static partial class Handlers
    {
        static void RegisterForceKidsTvTimer() { Dispatcher.Register("kidstvtimer_force", ForceKidsTvTimer); }

        const int kKtfWould = 46600, kKtfClosed = 46601, kKtfDropped = 46602, kKtfErr = 46603, kKtfStart = 46604;
        static readonly FieldInfo sKtfStart = typeof(Pregnancy).GetField("mTvStartTime", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sKtfMult = typeof(Pregnancy).GetField("mMultipleBabiesMultiplier", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static Sim sKtfMom;
        static TV sKtfTv;
        static bool sKtfStarted;
        static object sKtfSavedStart, sKtfSavedMult;
        static int[] sKtfBase, sKtfAfter;
        static long sKtfTicksAfter;
        static float sKtfMultBefore, sKtfMultAfter;

        static int[] KtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kKtfStart) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static long KtfTicks(Pregnancy p) { return ((DateAndTime)sKtfStart.GetValue(p)).Ticks; }

        static void KtfClose(Pregnancy p)
        {
            DateAndTime t = (DateAndTime)sKtfStart.GetValue(p);
            t.Ticks = 0L;
            sKtfStart.SetValue(p, t);
        }

        static bool KtfFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && (s.Household == null || s.Household != Household.ActiveHousehold) && !(s.CurrentInteraction is TV.WatchTV);
        }

        static object ForceKidsTvTimer(Args a)
        {
            RequireLive();
            if (sKtfStart == null || sKtfMult == null) throw new McpException("kidstvtimer_force: Pregnancy.mTvStartTime / mMultipleBabiesMultiplier not found");
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                KtfUndo();
                Sim mom = null, woman = null; SimDescription man = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!KtfFree(s)) continue;
                    SimDescription d = s.SimDescription;
                    if (d.IsPregnant && d.Pregnancy != null) { mom = s; break; }
                    if (woman == null && d.IsFemale && d.YoungAdultOrAdult) woman = s;
                    if (man == null && d.IsMale && d.YoungAdultOrAdult) man = d;
                }
                if (mom == null && woman != null && man != null && Pregnancy.Start(woman, man) && woman.SimDescription.Pregnancy != null) { mom = woman; sKtfStarted = true; }
                if (mom == null) throw new McpException("kidstvtimer_force: no pregnant NPC and no NPC couple to start one");
                TV[] tvs = Sims3.Gameplay.Queries.GetObjects<TV>();
                foreach (TV t in tvs) if (t != null && !t.HasBeenDestroyed) { sKtfTv = t; break; }
                if (sKtfTv == null) throw new McpException("kidstvtimer_force: no TV in the world");
                sKtfMom = mom;
                Pregnancy p = mom.SimDescription.Pregnancy;
                sKtfSavedStart = sKtfStart.GetValue(p);
                sKtfSavedMult = sKtfMult.GetValue(p);
                KtfClose(p);
                sKtfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = mom.FullName; r["pregnancy_started"] = sKtfStarted; r["tv"] = sKtfTv.GetType().Name;
                return r;
            }
            if (op == "undo") { bool had = sKtfMom != null; KtfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sKtfMom == null || sKtfMom.SimDescription == null || sKtfMom.SimDescription.Pregnancy == null) throw new McpException("kidstvtimer_force: run op setup first");
            Pregnancy pr = sKtfMom.SimDescription.Pregnancy;
            if (op == "trigger")
            {
                sKtfBase = (int[])KtfCounters().Clone();
                sKtfMultBefore = (float)sKtfMult.GetValue(pr);
                pr.StartWatchingKidsTv();
                pr.StartWatchingKidsTv();
                InteractionInstance w = TV.WatchTV.Singleton.CreateInstance(sKtfTv, sKtfMom, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                w.Cleanup();
                sKtfAfter = (int[])KtfCounters().Clone();
                sKtfTicksAfter = KtfTicks(pr);
                sKtfMultAfter = (float)sKtfMult.GetValue(pr);
                Dictionary<string, object> t = Util.Obj();
                t["ticks_after"] = sKtfTicksAfter; t["mult_before"] = sKtfMultBefore; t["mult_after"] = sKtfMultAfter;
                return t;
            }
            if (op != "read") throw new McpException("kidstvtimer_force: op setup|trigger|read|undo");
            if (sKtfAfter == null) throw new McpException("kidstvtimer_force: run op trigger before read");
            int[] c = sKtfAfter;
            int would = c[kKtfWould] - sKtfBase[kKtfWould], closed = c[kKtfClosed] - sKtfBase[kKtfClosed], dropped = c[kKtfDropped] - sKtfBase[kKtfDropped],
                start = c[kKtfStart] - sKtfBase[kKtfStart], err = c[kKtfErr] - sKtfBase[kKtfErr];
            bool? on = ModOn("kidstvtimer");
            bool open = sKtfTicksAfter != 0L, paid = sKtfMultAfter != sKtfMultBefore;
            string verdict = err > 0 ? "NOBUG" : open && would > 0 && dropped + closed + start == 0 ? "BROKEN"
                : !open && !paid && dropped > 0 && start > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "kidstvtimer force (switch " + (on == true ? "on" : "off") + "): " + sKtfMom.FullName + (sKtfStarted ? " (pregnancy started)" : "")
                + ", timer open after Cleanup " + open + ", multiplier " + sKtfMultBefore + " -> " + sKtfMultAfter + "; would " + would + ", closed " + closed
                + ", dropped " + dropped + ", start dropped " + start + ", errors " + err + "; verdict: " + verdict;
            res["would_46600"] = would; res["closed_46601"] = closed; res["dropped_46602"] = dropped; res["start_dropped_46604"] = start; res["errors_46603"] = err;
            return res;
        }

        static void KtfUndo()
        {
            if (sKtfMom != null && !sKtfMom.HasBeenDestroyed && sKtfMom.SimDescription != null)
            {
                Pregnancy p = sKtfMom.SimDescription.Pregnancy;
                if (sKtfStarted) sKtfMom.SimDescription.ClearPregnancyData();
                else if (p != null && sKtfSavedStart != null) { sKtfStart.SetValue(p, sKtfSavedStart); sKtfMult.SetValue(p, sKtfSavedMult); }
            }
            sKtfMom = null; sKtfTv = null; sKtfStarted = false; sKtfSavedStart = null; sKtfSavedMult = null;
        }
    }
}

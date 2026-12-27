using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // pregreveal_force (repro pregreveal-force, docs/5003): a pregnancy whose ShowPregnancy (pushed once at hour 24) was lost
    // is never revealed.
    //   {op: "setup"}   an NPC woman (young adult or adult, not pregnant, not in the active household, not a tourist) gets
    //                   EA's Pregnancy.Start with an NPC man; then hour 30, mHasShownPregnancy false, no Pregnant buff,
    //                   no ShowPregnancy queued: the state a reveal removed from the queue in hour 24 leaves.
    //   {op: "trigger"} EA's Pregnancy.HourlyCallback once (hour 31).
    //   {op: "read"}    line "pregreveal force (switch off|on): ...; verdict: BROKEN|FIXED|NOCASE". BROKEN = no reveal
    //                   queued or shown and would up; FIXED = EA's ShowPregnancy queued or already run, fixed up.
    //   {op: "undo"}    cancels a queued reveal and clears the pregnancy (SimDescription.ClearPregnancyData).
    public static partial class Handlers
    {
        static void RegisterForcePregReveal() { Dispatcher.Register("pregreveal_force", ForcePregReveal); }

        const int kPrfqFixed = 43630, kPrfqWould = 43631, kPrfqErr = 43632;
        static Sim sPrfqMom;
        static int[] sPrfqBase;
        static readonly BindingFlags kPrfqAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] PrfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPrfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Type PrfqShowType() { return typeof(Pregnancy).GetNestedType("ShowPregnancy", BindingFlags.NonPublic | BindingFlags.Public); }

        static bool PrfqQueued(Sim s) { Type t = PrfqShowType(); return t != null && s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(t); }

        static void PrfqCancelReveal(Sim s)
        {
            Type t = PrfqShowType();
            if (t == null || s.InteractionQueue == null) return;
            List<InteractionInstance> found = new List<InteractionInstance>();
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList) if (ii != null && ii.GetType() == t) found.Add(ii);
            foreach (InteractionInstance ii in found) s.InteractionQueue.CancelInteraction(ii, false);
        }

        static bool PrfqNpc(Sim s, bool female)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.IsFemale == female && (s.SimDescription.YoungAdult || s.SimDescription.Adult) && s.Household != null
                && s.Household != Household.ActiveHousehold && !s.Household.IsTouristHousehold && s.BuffManager != null && s.InteractionQueue != null;
        }

        static object ForcePregReveal(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                PrfqUndo();
                Sim mom = null, dad = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (mom == null && PrfqNpc(s, true) && !s.SimDescription.IsPregnant) mom = s;
                    else if (dad == null && PrfqNpc(s, false)) dad = s;
                }
                if (mom == null || dad == null) throw new McpException("pregreveal_force: need an NPC young adult or adult woman (not pregnant) and man");
                if (!Pregnancy.Start(mom, dad) || mom.SimDescription.Pregnancy == null) throw new McpException("pregreveal_force: EA's Pregnancy.Start refused");
                sPrfqMom = mom;
                Pregnancy p = mom.SimDescription.Pregnancy;
                typeof(Pregnancy).GetField("mHourOfPregnancy", kPrfqAll).SetValue(p, 30);
                typeof(Pregnancy).GetField("mHasShownPregnancy", kPrfqAll).SetValue(p, false);
                mom.BuffManager.RemoveElement(BuffNames.Pregnant);
                PrfqCancelReveal(mom);
                sPrfqBase = (int[])PrfqCounters().Clone();
                Dictionary<string, object> r = Util.Obj(); r["mom"] = mom.FullName; r["dad"] = dad.FullName; return r;
            }
            if (op == "undo") { bool had = PrfqUndo(); Dictionary<string, object> u = Util.Obj(); u["cleared"] = had; return u; }
            if (sPrfqMom == null || sPrfqBase == null || sPrfqMom.SimDescription.Pregnancy == null) throw new McpException("pregreveal_force: run op setup first");
            Pregnancy pr = sPrfqMom.SimDescription.Pregnancy;
            if (op == "trigger")
            {
                pr.HourlyCallback();  // EA's hourly update (hour 30 -> 31)
                Dictionary<string, object> t = Util.Obj(); t["hour"] = typeof(Pregnancy).GetField("mHourOfPregnancy", kPrfqAll).GetValue(pr); return t;
            }
            if (op != "read") throw new McpException("pregreveal_force: op setup|trigger|read|undo");
            int[] c = PrfqCounters();
            int would = c[kPrfqWould] - sPrfqBase[kPrfqWould], fixd = c[kPrfqFixed] - sPrfqBase[kPrfqFixed], err = c[kPrfqErr] - sPrfqBase[kPrfqErr];
            bool shown = (bool)typeof(Pregnancy).GetField("mHasShownPregnancy", kPrfqAll).GetValue(pr), queued = PrfqQueued(sPrfqMom);
            bool? on = ModOn("pregreveal");
            string verdict = err > 0 ? "NOCASE" : !shown && !queued && would >= 1 && fixd == 0 ? "BROKEN" : (shown || queued) && fixd >= 1 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "pregreveal force (switch " + (on == true ? "on" : "off") + "): " + sPrfqMom.FullName + "; reveal queued " + queued + ", shown " + shown
                + "; lost reveals seen " + would + ", pushed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43631"] = would; res["fixed_43630"] = fixd; res["errors_43632"] = err;
            return res;
        }

        static bool PrfqUndo()
        {
            if (sPrfqMom == null || sPrfqMom.HasBeenDestroyed || sPrfqMom.SimDescription == null) return false;
            PrfqCancelReveal(sPrfqMom);
            bool had = sPrfqMom.SimDescription.Pregnancy != null;
            if (had) sPrfqMom.SimDescription.ClearPregnancyData();
            if (sPrfqMom.BuffManager != null) sPrfqMom.BuffManager.RemoveElement(BuffNames.Pregnant);
            return had;
        }
    }
}

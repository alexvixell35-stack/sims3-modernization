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

        const int kPrfFixed = 43630, kPrfWould = 43631, kPrfErr = 43632;
        static Sim sPrfMom;
        static int[] sPrfBase;
        static readonly BindingFlags kPrfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] PrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Type PrfShowType() { return typeof(Pregnancy).GetNestedType("ShowPregnancy", BindingFlags.NonPublic | BindingFlags.Public); }

        static bool PrfQueued(Sim s) { Type t = PrfShowType(); return t != null && s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(t); }

        static void PrfCancelReveal(Sim s)
        {
            Type t = PrfShowType();
            if (t == null || s.InteractionQueue == null) return;
            List<InteractionInstance> found = new List<InteractionInstance>();
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList) if (ii != null && ii.GetType() == t) found.Add(ii);
            foreach (InteractionInstance ii in found) s.InteractionQueue.CancelInteraction(ii, false);
        }

        static bool PrfNpc(Sim s, bool female)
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
                PrfUndo();
                Sim mom = null, dad = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (mom == null && PrfNpc(s, true) && !s.SimDescription.IsPregnant) mom = s;
                    else if (dad == null && PrfNpc(s, false)) dad = s;
                }
                if (mom == null || dad == null) throw new McpException("pregreveal_force: need an NPC young adult or adult woman (not pregnant) and man");
                if (!Pregnancy.Start(mom, dad) || mom.SimDescription.Pregnancy == null) throw new McpException("pregreveal_force: EA's Pregnancy.Start refused");
                sPrfMom = mom;
                Pregnancy p = mom.SimDescription.Pregnancy;
                typeof(Pregnancy).GetField("mHourOfPregnancy", kPrfAll).SetValue(p, 30);
                typeof(Pregnancy).GetField("mHasShownPregnancy", kPrfAll).SetValue(p, false);
                mom.BuffManager.RemoveElement(BuffNames.Pregnant);
                PrfCancelReveal(mom);
                sPrfBase = (int[])PrfCounters().Clone();
                Dictionary<string, object> r = Util.Obj(); r["mom"] = mom.FullName; r["dad"] = dad.FullName; return r;
            }
            if (op == "undo") { bool had = PrfUndo(); Dictionary<string, object> u = Util.Obj(); u["cleared"] = had; return u; }
            if (sPrfMom == null || sPrfBase == null || sPrfMom.SimDescription.Pregnancy == null) throw new McpException("pregreveal_force: run op setup first");
            Pregnancy pr = sPrfMom.SimDescription.Pregnancy;
            if (op == "trigger")
            {
                pr.HourlyCallback();  // EA's hourly update (hour 30 -> 31)
                Dictionary<string, object> t = Util.Obj(); t["hour"] = typeof(Pregnancy).GetField("mHourOfPregnancy", kPrfAll).GetValue(pr); return t;
            }
            if (op != "read") throw new McpException("pregreveal_force: op setup|trigger|read|undo");
            int[] c = PrfCounters();
            int would = c[kPrfWould] - sPrfBase[kPrfWould], fixd = c[kPrfFixed] - sPrfBase[kPrfFixed], err = c[kPrfErr] - sPrfBase[kPrfErr];
            bool shown = (bool)typeof(Pregnancy).GetField("mHasShownPregnancy", kPrfAll).GetValue(pr), queued = PrfQueued(sPrfMom);
            bool? on = ModOn("pregreveal");
            string verdict = err > 0 ? "NOCASE" : !shown && !queued && would >= 1 && fixd == 0 ? "BROKEN" : (shown || queued) && fixd >= 1 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "pregreveal force (switch " + (on == true ? "on" : "off") + "): " + sPrfMom.FullName + "; reveal queued " + queued + ", shown " + shown
                + "; lost reveals seen " + would + ", pushed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43631"] = would; res["fixed_43630"] = fixd; res["errors_43632"] = err;
            return res;
        }

        static bool PrfUndo()
        {
            if (sPrfMom == null || sPrfMom.HasBeenDestroyed || sPrfMom.SimDescription == null) return false;
            PrfCancelReveal(sPrfMom);
            bool had = sPrfMom.SimDescription.Pregnancy != null;
            if (had) sPrfMom.SimDescription.ClearPregnancyData();
            if (sPrfMom.BuffManager != null) sPrfMom.BuffManager.RemoveElement(BuffNames.Pregnant);
            return had;
        }
    }
}

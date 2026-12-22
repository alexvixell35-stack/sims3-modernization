using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // rhtrybaby_force (repro rhtrybaby-force, docs/5001): rabbit-hole Try for Baby rolls on both Sims' visit instances and
    // never goes through Pregnancy.ShouldImpregnate.
    //   {op: "setup"}   picks an NPC woman (young adult or adult, not pregnant) and an NPC man (young adult or older), not
    //                   selectable, not in the active household, and a rabbit hole offering EA's VisitRabbitHole. Builds one
    //                   visit instance per Sim from that definition and sets them the way WooHooInRabbitHoleWithBase.Run does:
    //                   IsGettingItOn, WooHooer (the man), WooHooee (the woman), RomanticType TryForBaby.
    //   {op: "trigger"} EA's InteractionInstance.EndCommodityUpdates(true) on both instances, the call InRabbitHole makes
    //                   right before its roll; then counts the instances on which EA's next line would still roll
    //                   (RomanticType still TryForBaby). Counters taken around these synchronous calls.
    //   {op: "read"}    line "rhtrybaby force (switch off|on): EA rolls left n, ...; verdict: BROKEN|FIXED|NOCASE".
    //                   BROKEN = both instances still roll (2) and would up; FIXED = none rolls and both were handled
    //                   (fixed +2, the man's one roll through ShouldImpregnate counted as conceived or refused).
    //   {op: "undo"}    clears a pregnancy the on arm's ShouldImpregnate roll started.
    public static partial class Handlers
    {
        static void RegisterForceRhTryBaby() { Dispatcher.Register("rhtrybaby_force", ForceRhTryBaby); }

        const int kRtfFixed = 43610, kRtfWould = 43611, kRtfErr = 43612, kRtfConc = 43613, kRtfRef = 43614;
        static Sim sRtfWoman, sRtfMan;
        static RabbitHole.VisitRabbitHole sRtfW, sRtfM;
        static int[] sRtfBase, sRtfAfter;
        static int sRtfLeft = -1;
        static bool sRtfPregBefore;

        static int[] RtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRtfRef) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool RtfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && (s.Household == null || s.Household != Household.ActiveHousehold) && s.InteractionQueue != null;
        }

        static RabbitHole.VisitRabbitHole RtfVisit(InteractionDefinition d, RabbitHole rh, Sim actor)
        {
            RabbitHole.VisitRabbitHole v = d.CreateInstance(rh, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as RabbitHole.VisitRabbitHole;
            if (v == null) throw new McpException("rhtrybaby_force: the visit definition made no VisitRabbitHole");
            v.IsGettingItOn = true; v.WooHooer = sRtfMan; v.WooHooee = sRtfWoman; v.RomanticType = RabbitHoleRomanticType.TryForBaby;
            return v;
        }

        static object ForceRhTryBaby(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sRtfWoman = null; sRtfMan = null; sRtfW = null; sRtfM = null; sRtfAfter = null; sRtfLeft = -1;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!RtfNpc(s)) continue;
                    if (sRtfWoman == null && s.IsFemale && s.SimDescription.YoungAdultOrAdult && !s.SimDescription.IsPregnant) sRtfWoman = s;
                    else if (sRtfMan == null && s.IsMale && s.SimDescription.YoungAdultOrAbove) sRtfMan = s;
                }
                if (sRtfWoman == null || sRtfMan == null) throw new McpException("rhtrybaby_force: no NPC woman and man in the world");
                InteractionDefinition def = null; RabbitHole hole = null;
                foreach (RabbitHole rh in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                {
                    if (rh == null || rh.Interactions == null) continue;
                    foreach (InteractionObjectPair iop in rh.Interactions)
                        if (iop != null && iop.InteractionDefinition is RabbitHole.VisitRabbitHoleBase<RabbitHole.VisitRabbitHole>.BaseDefinition) { def = iop.InteractionDefinition; break; }
                    if (def != null) { hole = rh; break; }
                }
                if (def == null) throw new McpException("rhtrybaby_force: no rabbit hole offers EA's VisitRabbitHole");
                sRtfM = RtfVisit(def, hole, sRtfMan);
                sRtfW = RtfVisit(def, hole, sRtfWoman);
                sRtfPregBefore = sRtfWoman.SimDescription.IsPregnant;
                Dictionary<string, object> r = Util.Obj();
                r["woman"] = sRtfWoman.FullName; r["man"] = sRtfMan.FullName; r["rabbithole"] = hole.GetType().Name;
                return r;
            }
            if (op == "undo")
            {
                bool cleared = false;
                if (sRtfWoman != null && !sRtfWoman.HasBeenDestroyed && !sRtfPregBefore && sRtfWoman.SimDescription.IsPregnant) { sRtfWoman.SimDescription.ClearPregnancyData(); cleared = true; }
                Dictionary<string, object> u = Util.Obj(); u["cleared"] = cleared; return u;
            }
            if (sRtfW == null || sRtfM == null) throw new McpException("rhtrybaby_force: run op setup first");
            if (op == "trigger")
            {
                sRtfBase = (int[])RtfCounters().Clone();
                sRtfM.EndCommodityUpdates(true);
                sRtfW.EndCommodityUpdates(true);
                sRtfAfter = (int[])RtfCounters().Clone();
                sRtfLeft = (sRtfM.RomanticType == RabbitHoleRomanticType.TryForBaby ? 1 : 0) + (sRtfW.RomanticType == RabbitHoleRomanticType.TryForBaby ? 1 : 0);
                Dictionary<string, object> t = Util.Obj(); t["ea_rolls_left"] = sRtfLeft; return t;
            }
            if (op != "read") throw new McpException("rhtrybaby_force: op setup|trigger|read|undo");
            if (sRtfAfter == null) throw new McpException("rhtrybaby_force: run op trigger before read");
            int[] c = sRtfAfter;
            int would = c[kRtfWould] - sRtfBase[kRtfWould], fixd = c[kRtfFixed] - sRtfBase[kRtfFixed], err = c[kRtfErr] - sRtfBase[kRtfErr];
            int conc = c[kRtfConc] - sRtfBase[kRtfConc], refused = c[kRtfRef] - sRtfBase[kRtfRef];
            bool? on = ModOn("rhtrybaby");
            string verdict = err > 0 ? "NOCASE" : sRtfLeft == 2 && would > 0 && fixd == 0 ? "BROKEN" : sRtfLeft == 0 && fixd == 2 && conc + refused == 1 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "rhtrybaby force (switch " + (on == true ? "on" : "off") + "): " + sRtfMan.FullName + " with " + sRtfWoman.FullName + "; EA rolls left "
                + sRtfLeft + " (of 2 visit instances), second roll seen " + would + ", instances handled " + fixd + ", ShouldImpregnate rolls " + (conc + refused)
                + " (conceived " + conc + "), errors " + err + "; verdict: " + verdict;
            res["would_43611"] = would; res["fixed_43610"] = fixd; res["errors_43612"] = err;
            return res;
        }
    }
}

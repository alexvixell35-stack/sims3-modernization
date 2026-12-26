using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // discouragetrait_force (repro discouragetrait-force, docs/2480): EA's autonomy scorer scores an output that raises a
    // trait commodity the Sim's own traits conflict with (a Slob and TraitNeat) like any other; kDiscourageTraitScore is unread.
    //   {op: "setup"}   picks an NPC Sim (not selectable, not in the active household) with a trait that conflicts with Neat;
    //                   if none has one, gives one NPC the Slob trait with EA's TraitManager.AddElement (undone by "undo").
    //                   Remembers the counters.
    //   {op: "trigger"} EA's own InteractionScorer.ScoreList (the Sim's Autonomy.InteractionScorer, output side, the call
    //                   Tradeoff.GetScore makes) on one output TraitNeat +10, the shape of a Clean interaction's Neat output.
    //                   The counters are taken right before this synchronous call, so "read" shows only its deltas.
    //   {op: "read"}    line "discouragetrait force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger call's counter deltas.
    //                   BROKEN = the conflict was seen and EA's score kept (would counter up, no penalty); FIXED = the penalty
    //                   went in (fixed counter up, score lower by kDiscourageTraitScore than EA's would be).
    //   {op: "undo"}    removes a Slob trait setup added.
    public static partial class Handlers
    {
        static void RegisterForceDiscourageTrait() { Dispatcher.Register("discouragetrait_force", ForceDiscourageTrait); }

        static Sim sDtfSim;
        static bool sDtfAdded;
        static int[] sDtfBase, sDtfAfter;
        static float sDtfScore = float.NaN;
        const int kDtfNpc = 13110, kDtfHh = 13111, kDtfErr = 13112, kDtfWould = 14000;

        static int[] DtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDtfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool DtfConflict(Sim s)
        {
            if (s.TraitManager == null || s.TraitManager.HasElement(TraitNames.Neat)) return false;
            foreach (Trait t in s.TraitManager.List)
                if (t != null && TraitManager.DoTraitsConflict(t.Guid, TraitNames.Neat)) return true;
            return false;
        }

        static object ForceDiscourageTrait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                DtfUndo1281();
                Sim pick = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Autonomy == null || s.Autonomy.InteractionScorer == null
                        || s.SimDescription == null || !s.SimDescription.IsHuman || s.TraitManager == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (DtfConflict(s)) { pick = s; break; }
                    if (spare == null && !s.TraitManager.HasElement(TraitNames.Neat) && !s.TraitManager.TraitsMaxed()) spare = s;
                }
                if (pick == null && spare != null && spare.TraitManager.AddElement(TraitNames.Slob) && DtfConflict(spare)) { pick = spare; sDtfAdded = true; }
                if (pick == null) throw new McpException("discouragetrait_force: no NPC Sim in the world has (or could take) a trait that conflicts with Neat");
                sDtfSim = pick;
                sDtfBase = (int[])DtfCounters().Clone();
                sDtfScore = float.NaN;
                sDtfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["slob_added"] = sDtfAdded;
                return r;
            }
            if (op == "undo") { bool had = sDtfAdded; DtfUndo1281(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sDtfSim == null || sDtfBase == null) throw new McpException("discouragetrait_force: run op setup first");
            if (op == "trigger")
            {
                List<CommodityChange> outs = new List<CommodityChange>();
                outs.Add(new CommodityChange(CommodityKind.TraitNeat, 10f));
                string ignored;
                sDtfBase = (int[])DtfCounters().Clone(); // deltas of this one synchronous call only (other Sims' autonomy also scores)
                sDtfScore = sDtfSim.Autonomy.InteractionScorer.ScoreList(outs, TradeoffSide.kOutput, out ignored, 1f, CommodityKind.None);
                sDtfAfter = (int[])DtfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["score"] = sDtfScore;
                return t;
            }
            if (op != "read") throw new McpException("discouragetrait_force: op setup|trigger|read|undo");
            if (sDtfAfter == null) throw new McpException("discouragetrait_force: run op trigger before read");
            int[] c = sDtfAfter;
            int would = c[kDtfWould] - sDtfBase[kDtfWould], npc = c[kDtfNpc] - sDtfBase[kDtfNpc], hh = c[kDtfHh] - sDtfBase[kDtfHh], err = c[kDtfErr] - sDtfBase[kDtfErr];
            bool? on = ModOn("discouragetrait");
            string verdict = err > 0 ? "NOBUG" : would > 0 && npc + hh == 0 ? "BROKEN" : npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "discouragetrait force (switch " + (on == true ? "on" : "off") + "): " + sDtfSim.FullName + " (conflicts with Neat"
                + (sDtfAdded ? ", Slob added" : "") + "), ScoreList TraitNeat +10 output = " + sDtfScore + ", kDiscourageTraitScore "
                + InteractionScorer.kDiscourageTraitScore + "; conflict seen and EA's score kept " + would + ", penalty added " + (npc + hh)
                + ", errors " + err + "; verdict: " + verdict;
            res["would_14000"] = would; res["fixed_npc_13110"] = npc; res["fixed_hh_13111"] = hh; res["errors_13112"] = err;
            return res;
        }

        static void DtfUndo1281()
        {
            if (sDtfAdded && sDtfSim != null && !sDtfSim.HasBeenDestroyed && sDtfSim.TraitManager != null) sDtfSim.TraitManager.RemoveElement(TraitNames.Slob);
            sDtfAdded = false;
        }
    }
}

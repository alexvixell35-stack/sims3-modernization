using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // hydrophobicroll_force (repro hydrophobicroll-force, docs/2909): EA's Trait.TraitValidForSimOccultType refuses Hydrophobic (its row
    // lists eleven occults) for every Sim with no occult, so age-up and random trait rolls never give it to a normal Sim.
    //   {op: "setup"}   picks a human NPC (child or older, not selectable, not in the active household) with no occult and without
    //                   Hydrophobic. Nothing in the world changes.
    //   {op: "trigger"} EA's own TraitValidForSimOccultType on the dictionary's Hydrophobic entry for that Sim (the fix wraps it), and
    //                   EA's AgingManager.GetValidTraits(desc, true, true, true) (the age-up trait list) for the Sim; counter deltas of
    //                   these synchronous calls only.
    //   {op: "read"}    line "hydrophobicroll force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = EA refused and would
    //                   counted; FIXED = accepted with fixed counted. Nothing to undo.
    public static partial class Handlers
    {
        static void RegisterForceHydrophobicRoll() { Dispatcher.Register("hydrophobicroll_force", ForceHydrophobicRoll); }

        static SimDescription sHrfDesc;
        static int[] sHrfBase, sHrfAfter;
        static bool sHrfValid, sHrfListed;
        const int kHrfFixed = 30650, kHrfWould = 30651, kHrfErr = 30652;

        static int[] HrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHydrophobicRoll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sHrfDesc = null; sHrfBase = sHrfAfter = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    SimDescription d = s == null ? null : s.SimDescription;
                    if (d == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !d.IsHuman || !d.ChildOrAbove || d.OccultManager == null
                        || d.OccultManager.CurrentOccultTypes != OccultTypes.None || d.TraitManager == null || d.TraitManager.HasElement(TraitNames.Hydrophobic)) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    sHrfDesc = d; break;
                }
                if (sHrfDesc == null) throw new McpException("hydrophobicroll_force: no human NPC without an occult in the world");
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sHrfDesc.FullName;
                return r;
            }
            if (sHrfDesc == null) throw new McpException("hydrophobicroll_force: run op setup first");
            if (op == "trigger")
            {
                Trait hydro = null;
                foreach (Trait t in TraitManager.GetDictionaryTraits) if (t != null && t.Guid == TraitNames.Hydrophobic) { hydro = t; break; }
                if (hydro == null) throw new McpException("hydrophobicroll_force: Hydrophobic not in the trait dictionary");
                sHrfBase = (int[])HrfCounters().Clone();
                sHrfValid = hydro.TraitValidForSimOccultType(sHrfDesc);
                sHrfListed = false;
                try
                {
                    foreach (Trait t in AgingManager.GetValidTraits(sHrfDesc, true, true, true)) if (t != null && t.Guid == TraitNames.Hydrophobic) { sHrfListed = true; break; }
                }
                catch (Exception) { } // the list is extra information; the verdict reads the direct call
                sHrfAfter = (int[])HrfCounters().Clone();
                Dictionary<string, object> t2 = Util.Obj();
                t2["valid"] = sHrfValid; t2["in_ageup_list"] = sHrfListed;
                return t2;
            }
            if (op != "read") throw new McpException("hydrophobicroll_force: op setup|trigger|read");
            if (sHrfAfter == null) throw new McpException("hydrophobicroll_force: run op trigger before read");
            int would = sHrfAfter[kHrfWould] - sHrfBase[kHrfWould], fx = sHrfAfter[kHrfFixed] - sHrfBase[kHrfFixed], err = sHrfAfter[kHrfErr] - sHrfBase[kHrfErr];
            bool? on = ModOn("hydrophobicroll");
            string verdict = err > 0 ? "NOBUG" : !sHrfValid && would > 0 && fx == 0 ? "BROKEN" : sHrfValid && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hydrophobicroll force (switch " + (on == true ? "on" : "off") + "): " + sHrfDesc.FullName + ", Hydrophobic valid " + sHrfValid
                + ", in age-up list " + sHrfListed + "; refused " + would + ", accepted " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_30651"] = would; res["fixed_30650"] = fx; res["errors_30652"] = err;
            return res;
        }
    }
}

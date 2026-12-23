using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // repro_spoccultremove (repro spoccultremove-forced, docs/2107): story progression's "Decrease Vampire Population" action
    // scored by EA's own Demographics.CalculateNewError, the call that runs the action's UpdateDemographics.
    //   {op: "setup"}   up to 12 human teen+ NPCs of resident non-active households become vampires (EA's
    //                   OccultManager.AddOccultType), so the vampire share is above the tuned curve; the first is the action's
    //                   Sim. Answer line "spoccultremove repro setup: vampires_made=N sim=...".
    //   {op: "predict"} the live StoryProgressionService demographics are collected (EA's Collect), then EA's
    //                   CalculateNewError(RemoveVampires for that Sim). Line "spoccultremove repro: sim=... vampire=True
    //                   total_error=... predicted_error=... drop=...": EA's prediction keeps the vampire (drop 0), the
    //                   fixed one removes it (drop > 0). The switch is set by the repro's patches steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproSpOccult() { Dispatcher.Register("repro_spoccultremove", ReproSpOccult); }

        const BindingFlags kRsoF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static ulong sRsoSim;

        static object ReproSpOccult(Args a)
        {
            RequireLive();
            string op = a.Str("op", "predict");
            Dictionary<string, object> res = Util.Obj();
            if (op == "setup")
            {
                int made = 0;
                SimDescription first = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsActive || h.IsSpecialHousehold || h.IsServiceNpcHousehold || h.LotHome == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        if (made >= 12 || d == null || !d.IsHuman || !d.TeenOrAbove || d.OccultManager == null || d.OccultManager.HasAnyOccultType()) continue;
                        if (d.OccultManager.AddOccultType(Sims3.UI.Hud.OccultTypes.Vampire, false, false, false)) { made++; if (first == null) first = d; }
                    }
                }
                if (first == null) throw new McpException("spoccultremove repro: no NPC could be made a vampire");
                sRsoSim = first.SimDescriptionId;
                res["line"] = "spoccultremove repro setup: vampires_made=" + made + " sim=" + first.FullName;
                return res;
            }
            if (sRsoSim == 0) throw new McpException("spoccultremove repro: no setup");
            SimDescription sd = SimDescription.Find(sRsoSim);
            if (sd == null) throw new McpException("spoccultremove repro: the setup Sim is gone");
            Assembly asm = typeof(Sims3.Gameplay.StoryProgression.StoryAction).Assembly;
            Type spt = asm.GetType("Sims3.Gameplay.StoryProgression.StoryProgressionService");
            object svc = spt != null ? spt.GetField("sService", kRsoF).GetValue(null) : null;
            if (svc == null) throw new McpException("spoccultremove repro: no story progression service");
            object dem = spt.GetField("mDemographics", kRsoF).GetValue(svc);
            if (dem == null) throw new McpException("spoccultremove repro: no demographics");
            // Demographics.Collect is swapped by ts3fixes (Batch588 BSpCollectHook): MethodInfo.Invoke on the swapped body throws
            // TargetException (m1221a), so it is called compiled (public method of a public type).
            Sims3.Gameplay.StoryProgression.Demographics demo = dem as Sims3.Gameplay.StoryProgression.Demographics;
            if (demo == null) throw new McpException("spoccultremove repro: mDemographics is not a Demographics");
            demo.Collect();
            float total = (float)dem.GetType().GetField("TotalError", kRsoF).GetValue(dem);
            Type rv = asm.GetType("Sims3.Gameplay.StoryProgression.RemoveVampires");
            object act = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(rv);
            rv.GetField("mSimDescriptionId", kRsoF).SetValue(act, sRsoSim);
            float ne = demo.CalculateNewError((Sims3.Gameplay.StoryProgression.StoryAction)act);  // compiled for the same reason
            res["line"] = "spoccultremove repro: sim=" + sd.FullName + " vampire=" + sd.OccultManager.HasOccultType(Sims3.UI.Hud.OccultTypes.Vampire)
                + " total_error=" + Math.Round(total, 5) + " predicted_error=" + Math.Round(ne, 5) + " drop=" + Math.Round(total - ne, 5);
            return res;
        }
    }
}

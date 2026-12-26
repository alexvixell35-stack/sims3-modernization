using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // autoskilldesire_force (repro autoskilldesire-force, docs/4503): EA's SkillManager.AddAutomaticSkill (skill classes,
    // Telescope, RockBand, Pianist) adds a skill without the desire motive EA's AddElement gives.
    //   {op: "setup"}   picks an instantiated human Sim and a skill it does not have whose static data has a desire
    //                   commodity, the Sim's age can take and the Sim has no motive for yet.
    //   {op: "trigger"} EA's AddAutomaticSkill(skill) on that Sim; reads whether the Sim now has the skill's motive.
    //   {op: "read"}    line "autoskilldesire force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = skill added, no motive, would counter up; FIXED = skill added with its motive, fixed up.
    //   {op: "undo"}    EA's SkillManager.RemoveElement(skill) (also removes the motive).
    public static partial class Handlers
    {
        static void RegisterForceAutoSkillDesire() { Dispatcher.Register("autoskilldesire_force", ForceAutoSkillDesire); }

        static Sim sAsfSim;
        static SkillNames sAsfSkill;
        static bool sAsfAdded, sAsfHasSkill, sAsfMotive;
        static int[] sAsfBase, sAsfAfter;
        const int kAsfFixed = 40630, kAsfWould = 40631, kAsfErr = 40633;

        static int[] AsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kAsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceAutoSkillDesire(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                AsfUndo();
                sAsfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove
                        || s.SkillManager == null || s.Autonomy == null || s.Autonomy.Motives == null) continue;
                    foreach (SkillNames g in Enum.GetValues(typeof(SkillNames)))
                    {
                        Skill p = SkillManager.GetStaticSkill(g);
                        if (p == null || p.Commodity == CommodityKind.None || s.SkillManager.HasElement(g) || s.Autonomy.Motives.HasMotive(p.Commodity)) continue;
                        if ((p.AvailableAgeSpecies & s.SimDescription.GetCASAGSAvailabilityFlags()) == 0) continue;
                        sAsfSim = s; sAsfSkill = g; break;
                    }
                    if (sAsfSim != null) break;
                }
                if (sAsfSim == null) throw new McpException("autoskilldesire_force: no Sim lacks a skill that has a desire commodity");
                sAsfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sAsfSim.FullName; r["skill"] = sAsfSkill.ToString();
                return r;
            }
            if (op == "undo") { bool had = sAsfAdded; AsfUndo(); Dictionary<string, object> u = Util.Obj(); u["removed"] = had; return u; }
            if (sAsfSim == null) throw new McpException("autoskilldesire_force: run op setup first");
            if (op == "trigger")
            {
                sAsfBase = (int[])AsfCounters().Clone();
                sAsfSim.SkillManager.AddAutomaticSkill(sAsfSkill);
                sAsfAfter = (int[])AsfCounters().Clone();
                sAsfHasSkill = sAsfSim.SkillManager.HasElement(sAsfSkill);
                sAsfAdded = sAsfHasSkill;
                Skill p = SkillManager.GetStaticSkill(sAsfSkill);
                sAsfMotive = p != null && sAsfSim.Autonomy.Motives.HasMotive(p.Commodity);
                Dictionary<string, object> t = Util.Obj();
                t["skill_added"] = sAsfHasSkill; t["motive"] = sAsfMotive;
                return t;
            }
            if (op != "read") throw new McpException("autoskilldesire_force: op setup|trigger|read|undo");
            if (sAsfAfter == null) throw new McpException("autoskilldesire_force: run op trigger before read");
            int would = sAsfAfter[kAsfWould] - sAsfBase[kAsfWould], fixd = sAsfAfter[kAsfFixed] - sAsfBase[kAsfFixed], err = sAsfAfter[kAsfErr] - sAsfBase[kAsfErr];
            bool? on = ModOn("autoskilldesire");
            string verdict = err > 0 || !sAsfHasSkill ? "NOBUG" : !sAsfMotive && would > 0 ? "BROKEN" : sAsfMotive && fixd > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "autoskilldesire force (switch " + (on == true ? "on" : "off") + "): " + sAsfSim.FullName + ", AddAutomaticSkill " + sAsfSkill + ": skill added "
                + sAsfHasSkill + ", desire motive " + sAsfMotive + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_40631"] = would; res["fixed_40630"] = fixd; res["errors_40633"] = err;
            return res;
        }

        static void AsfUndo()
        {
            if (sAsfAdded && sAsfSim != null && !sAsfSim.HasBeenDestroyed && sAsfSim.SkillManager != null) sAsfSim.SkillManager.RemoveElement(sAsfSkill);
            sAsfAdded = false;
        }
    }
}

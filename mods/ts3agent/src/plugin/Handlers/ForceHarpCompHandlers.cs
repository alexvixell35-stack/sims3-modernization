using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // harpcomp_force (repro harpcomp-force, docs/3403). Gives the active Sim the Laser Harp skill when it lacks it, appends
    // one laser harp composition it does not know to the skill's known list (what EA's level-up does), runs ts3fixes'
    // after-level-up step (Fixes.HcAfter, the code the SkillLeveledUp swap runs after EA's body) with its own listener on
    // kLearnedLaserHarpComposition, then takes the composition out again (and the skill, when the step added it).
    //   Line "harpcomp force (switch off|on): laser harp events seen N; would .., fixed .., errors ..; verdict: ...".
    //   BROKEN = 0 seen and would 34030 +1; FIXED = 1 seen and fixed 34031 +1.
    public static partial class Handlers
    {
        static void RegisterForceHarpComp() { Dispatcher.Register("harpcomp_force", ForceHarpComp); }

        static int sHcSeen;
        static ListenerAction HcSeen(Event e) { sHcSeen++; return ListenerAction.Keep; }

        static int[] HcCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34032) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForceHarpComp(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.SkillManager == null) throw new McpException("harpcomp_force: no active Sim");
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            bool addedSkill = false;
            LaserHarpSkill skill = sim.SkillManager.GetSkill<LaserHarpSkill>(SkillNames.LaserHarp);
            if (skill == null) { sim.SkillManager.AddElement(SkillNames.LaserHarp); addedSkill = true; skill = sim.SkillManager.GetSkill<LaserHarpSkill>(SkillNames.LaserHarp); }
            if (skill == null) throw new McpException("harpcomp_force: no Laser Harp skill (Into the Future not loaded?)");
            IList known = typeof(BandSkill).GetField("mKnownCompositions", all).GetValue(skill) as IList;
            IEnumerable tracks = typeof(LaserHarpSkill).GetProperty("Tracks", all).GetValue(skill, null) as IEnumerable;
            if (known == null || tracks == null) throw new McpException("harpcomp_force: composition lists not found");
            Guitar.Composition comp = null;
            foreach (Guitar.Composition t in tracks) if (t != null && t.InstrumentSkillNameKey == SkillNames.LaserHarp && !known.Contains(t)) { comp = t; break; }
            if (comp == null) throw new McpException("harpcomp_force: the Sim already knows every laser harp composition");
            MethodInfo after = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                if (fx != null && (after = fx.GetMethod("HcAfter", BindingFlags.Public | BindingFlags.Static)) != null) break;
            }
            if (after == null) throw new McpException("harpcomp_force: Ts3Fixes.Fixes.HcAfter not found (older package)");
            EventListener l = null;
            int[] before = HcCounters(), aft;
            sHcSeen = 0;
            int n0 = known.Count;
            try
            {
                l = EventTracker.AddListener(EventTypeId.kLearnedLaserHarpComposition, HcSeen);
                known.Add(comp);
                after.Invoke(null, new object[] { skill, n0 });
                aft = HcCounters();
            }
            finally
            {
                if (l != null) EventTracker.RemoveListener(l);
                known.Remove(comp);
                if (addedSkill) sim.SkillManager.RemoveElement(SkillNames.LaserHarp);
            }
            int would = aft[34030] - before[34030], fixedN = aft[34031] - before[34031], err = aft[34032] - before[34032];
            bool? on = ModOn("harpcomp");
            string verdict = err > 0 ? "NOBUG" : sHcSeen == 0 && would == 1 && fixedN == 0 ? "BROKEN" : sHcSeen == 1 && fixedN == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "harpcomp force (switch " + (on == true ? "on" : "off") + "): laser harp events seen " + sHcSeen
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34030"] = would; res["fixed_34031"] = fixedN; res["errors_34032"] = err;
            return res;
        }
    }
}

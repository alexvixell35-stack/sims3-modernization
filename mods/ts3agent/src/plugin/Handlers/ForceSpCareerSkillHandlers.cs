using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // spcareerskill_force (repro spcareerskill-force, docs/4006): EA's GetJob.ChooseRandomCareer never looks at the Sim's
    // skills, though every career level lists the skills it measures.
    //   {op: "setup"}   picks an NPC young adult, adult or elder whose best skill some careers measure and others do not.
    //                   Nothing changes.
    //   {op: "trigger"} calls EA's GetJob.ChooseRandomCareer for that Sim 200 times (the call GetJob's ctor makes; it only
    //                   builds candidate objects) and counts draws whose career measures one of the Sim's skills.
    //   {op: "read"}    line "spcareerskill force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's first draws kept, would up; FIXED = better-fitting second draws kept, fixed up.
    //   {op: "undo"}    nothing to undo (no world change); clears the pick.
    public static partial class Handlers
    {
        static void RegisterForceSpCareerSkill() { Dispatcher.Register("spcareerskill_force", ForceSpCareerSkill); }

        static SimDescription sCsSim;
        static int[] sCsBase, sCsAfter;
        static int sCsDraws, sCsFitDraws, sCsCareersFit, sCsCareersAll;
        const int kCsWould = 37660, kCsFixed = 37661, kCsErr = 37662, kCsTries = 200;
        const BindingFlags kCsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] CsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCsErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo CsFixes(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kCsAll);
                if (m != null) return m;
            }
            throw new McpException("spcareerskill_force: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static object ForceSpCareerSkill(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sCsSim = null; sCsAfter = null;
                MethodInfo fit = CsFixes("CzFit");
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h.IsActive) continue;
                    foreach (SimDescription sd in h.SimDescriptions)
                    {
                        if (sd == null || !sd.YoungAdultOrAbove || sd.IsServicePerson || sd.CareerManager == null) continue;
                        int yes = 0, all = 0;
                        foreach (Career k in CareerManager.CareerList)
                        {
                            if (k == null || k.Locations.Count == 0 || k is School) continue;
                            all++;
                            if ((float)fit.Invoke(null, new object[] { sd, k }) > 0f) yes++;
                        }
                        // the most fitting careers up to half of all: with one in 23 a second draw seldom fits better
                        if (yes > 0 && yes * 2 <= all && (sCsSim == null || yes > sCsCareersFit)) { sCsSim = sd; sCsCareersFit = yes; sCsCareersAll = all; }
                    }
                }
                if (sCsSim == null) throw new McpException("spcareerskill_force: no NPC adult with a skill some careers measure");
                sCsBase = (int[])CsCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sCsSim.FullName; r["careers_fit"] = sCsCareersFit; r["careers"] = sCsCareersAll;
                return r;
            }
            if (op == "undo") { bool had = sCsSim != null; sCsSim = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sCsSim == null || sCsBase == null) throw new McpException("spcareerskill_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
                MethodInfo choose = t == null ? null : t.GetMethod("ChooseRandomCareer", kCsAll);
                Type ct = t == null ? null : t.GetNestedType("CandidateJob", kCsAll);
                FieldInfo cf = ct == null ? null : ct.GetField("CareerChoice", kCsAll);
                if (choose == null || cf == null) throw new McpException("spcareerskill_force: GetJob.ChooseRandomCareer or CandidateJob.CareerChoice not found");
                MethodInfo fit = CsFixes("CzFit");
                sCsBase = (int[])CsCounters().Clone();
                sCsDraws = sCsFitDraws = 0;
                for (int i = 0; i < kCsTries; i++)
                {
                    object cand = choose.Invoke(null, new object[] { sCsSim });
                    if (cand == null) continue;
                    sCsDraws++;
                    if ((float)fit.Invoke(null, new object[] { sCsSim, cf.GetValue(cand) as Career }) > 0f) sCsFitDraws++;
                }
                sCsAfter = (int[])CsCounters().Clone();
                Dictionary<string, object> t2 = Util.Obj();
                t2["draws"] = sCsDraws; t2["fitting_draws"] = sCsFitDraws;
                return t2;
            }
            if (op != "read") throw new McpException("spcareerskill_force: op setup|trigger|read|undo");
            if (sCsAfter == null) throw new McpException("spcareerskill_force: run op trigger before read");
            int would = sCsAfter[kCsWould] - sCsBase[kCsWould], fx = sCsAfter[kCsFixed] - sCsBase[kCsFixed], err = sCsAfter[kCsErr] - sCsBase[kCsErr];
            bool? on = ModOn("spcareerskill");
            string verdict = err > 0 || sCsDraws == 0 ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spcareerskill force (switch " + (on == true ? "on" : "off") + "): " + sCsSim.FullName + " (" + sCsCareersFit + " of " + sCsCareersAll
                + " careers measure a skill the Sim has), " + sCsDraws + " draws, " + sCsFitDraws + " in such a career; would " + would + ", fixed " + fx
                + ", errors " + err + "; verdict: " + verdict;
            res["would_37660"] = would; res["fixed_37661"] = fx; res["errors_37662"] = err;
            return res;
        }
    }
}

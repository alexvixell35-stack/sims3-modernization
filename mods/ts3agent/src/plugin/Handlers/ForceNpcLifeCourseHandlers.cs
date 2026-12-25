using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros npcchildtrait-force, retiredstay-force (docs/12411). Each {op: "trigger"} makes one test Sim without a body in
    // a household of its own, asks EA's own method and removes both in the same call; {op: "read"} gives the verdict line.
    public static partial class Handlers
    {
        static void RegisterForceNpcLifeCourse()
        {
            Dispatcher.Register("npcchildtrait_force", ForceNpcChildTrait);
            Dispatcher.Register("retiredstay_force", ForceRetiredStay);
        }

        const BindingFlags kNlcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kNlcBirthdays = 30;
        static string sNlcTraitLine = "npcchildtrait force: setup: no trigger ran", sNlcRetLine = "retiredstay force: setup: no trigger ran";

        static object NlcFixes(string method, params object[] args)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(method, kNlcAll);
                if (m != null) return m.Invoke(null, args);
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + method + " not found (older ts3fixes package)");
        }

        static int[] NlcCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119920) throw new McpException("setup: ts3fixes counters missing or too short");
            return c;
        }

        static SimDescription NlcMake(CASAgeGenderFlags age)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = CASAgeGenderFlags.Female; s.GivenName = "Made"; s.FamilyName = "Nlc";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            Household h = Household.Create();
            h.Name = "Nlc";
            h.Add(d);
            return d;
        }

        static void NlcRemove(SimDescription d)
        {
            if (d == null) return;
            Household h = d.Household;
            try { if (h != null) h.Remove(d); } catch (Exception) { }
            try { d.Dispose(); } catch (Exception) { }
        }

        // ---- npcchildtrait_force ----

        // EA's birthday step this many times, each time from no traits: how many bad, neutral and good ones he got.
        static int[] NlcBirthdays(SimDescription d)
        {
            int[] n = new int[3];
            for (int i = 0; i < kNlcBirthdays; i++)
            {
                d.TraitManager.RemoveAllElements();
                AgingManager.Singleton.AssignNewTraitsAfterAgeUp(d, null);
                foreach (Trait t in d.TraitManager.List)
                    if (t.IsVisible) n[t.Score < 0 ? 0 : t.Score == 0 ? 1 : 2]++;
            }
            d.TraitManager.RemoveAllElements();
            return n;
        }

        static string NlcText(int[] n) { return n[0] + " bad " + n[1] + " neutral " + n[2] + " good"; }

        static object ForceNpcChildTrait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sNlcTraitLine; return res; }
            sNlcTraitLine = "npcchildtrait force: setup: the trigger gave no answer";
            int[] c = NlcCounters();
            if (AgingManager.Singleton == null || Household.ActiveHousehold == null) throw new McpException("setup: no aging manager or no played household");
            FieldInfo home = typeof(SimDescription).GetField("mHousehold", kNlcAll);
            if (home == null) throw new McpException("setup: SimDescription.mHousehold not found");
            bool on = (bool)NlcFixes("ShortcutOn", "npcchildtrait");
            int errors = c[119893], would, done;
            int[] town, played, taught;
            bool still;
            SimDescription d = null;
            try
            {
                d = NlcMake(CASAgeGenderFlags.Child);  // as the birthday leaves him: a child since a moment ago, no toddler skill
                foreach (SkillNames s in new SkillNames[] { SkillNames.LearnToWalk, SkillNames.LearnToTalk, SkillNames.PottyTrain })
                    if (d.SkillManager.GetSkillLevel(s) > 0) throw new McpException("setup: the test child has a toddler skill");
                int w0 = c[119891], f0 = c[119892];
                town = NlcBirthdays(d);
                would = c[119891] - w0; done = c[119892] - f0;
                object own = home.GetValue(d);
                home.SetValue(d, Household.ActiveHousehold);  // a child of the played household, for these calls only
                try { played = NlcBirthdays(d); } finally { home.SetValue(d, own); }
                Skill walk = d.SkillManager.AddElement(SkillNames.LearnToWalk);
                if (walk != null) walk.ForceSkillLevelUp(1);
                if (d.SkillManager.GetSkillLevel(SkillNames.LearnToWalk) < 1) throw new McpException("setup: the skill did not take");
                taught = NlcBirthdays(d);
                still = c[119891] == w0 + would && c[119892] == f0 + done;
            }
            finally { NlcRemove(d); }
            errors = c[119893] - errors;
            bool control = still && town[0] + town[1] + town[2] > 0 && played[0] > 0 && played[1] + played[2] == 0 && taught[0] > 0 && taught[1] + taught[2] > 0;
            sNlcTraitLine = "npcchildtrait force (switch " + (on ? "on" : "off") + "): SIMULATED " + kNlcBirthdays + " birthdays to child each; town child who learned nothing: " + NlcText(town)
                + "; the same in the played household: " + NlcText(played) + "; town child who can walk: " + NlcText(taught) + "; control " + (control ? "ok" : "failed")
                + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : town[1] + town[2] == 0 && would == kNlcBirthdays ? "BROKEN" : town[0] > 0 && town[1] > 0 && town[2] > 0 && done == kNlcBirthdays ? "FIXED" : "NOBUG");
            res["line"] = sNlcTraitLine;
            return res;
        }

        // ---- retiredstay_force ----

        // EA's rule of the story action "Get Job", through a delegate: a reflected call would run the body before the hook.
        static bool NlcAsk(CASAgeGenderFlags age, SimDescription d)
        {
            Type job = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.GetJob");
            Type search = job == null ? null : job.GetNestedType("SimSearchContext", kNlcAll);
            if (search == null) throw new McpException("setup: GetJob.SimSearchContext not found");
            object ctx = Activator.CreateInstance(search, new object[] { age });
            Predicate<SimDescription> rule = (Predicate<SimDescription>)NlcFixes("Bind", typeof(Predicate<SimDescription>), ctx, search.GetMethod("IsValid", kNlcAll));
            return rule(d);
        }

        static object ForceRetiredStay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sNlcRetLine; return res; }
            sNlcRetLine = "retiredstay force: setup: the trigger gave no answer";
            int[] c = NlcCounters();
            Career old = null;
            foreach (Career k in CareerManager.CareerList) if (!(k is School) && !k.IsPartTime) { old = k; break; }
            if (old == null) throw new McpException("setup: no career found");
            bool on = (bool)NlcFixes("ShortcutOn", "retiredstay");
            int w0 = c[119894], f0 = c[119895], s0 = c[119896], e0 = c[119897], would, done;
            bool never, retired, kept, young;
            SimDescription d = null;
            try
            {
                d = NlcMake(CASAgeGenderFlags.Elder);
                if (d.CareerManager == null || d.CareerManager.Occupation != null) throw new McpException("setup: the test elder has a job or no career manager");
                never = NlcAsk(CASAgeGenderFlags.Elder, d);
                Occupation pension = old.Clone();
                d.CareerManager.RetiredCareer = pension;  // as RetireNoConfirmation leaves him, without the pay alarm
                retired = NlcAsk(CASAgeGenderFlags.Elder, d);
                kept = d.CareerManager.RetiredCareer == pension;
                would = c[119894] - w0; done = c[119895] - f0;
                d.Age = CASAgeGenderFlags.Adult;  // made young again
                young = NlcAsk(CASAgeGenderFlags.Adult, d);
                d.CareerManager.RetiredCareer = null;
            }
            finally { NlcRemove(d); }
            if (c[119896] != s0 || !retired && done == 0) throw new McpException("setup: simler90's core decides here, no verdict");
            int errors = c[119897] - e0;
            bool control = never && young && kept && c[119894] == w0 + would && c[119895] == f0 + done;
            sNlcRetLine = "retiredstay force (switch " + (on ? "on" : "off") + "): SIMULATED one town elder without a job, may story progression hire him? never retired: " + (never ? "yes" : "no")
                + "; retired: " + (retired ? "yes" : "no") + "; retired, then made young again: " + (young ? "yes" : "no") + "; control " + (control ? "ok" : "failed")
                + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : retired && would == 1 ? "BROKEN" : !retired && done == 1 ? "FIXED" : "NOBUG");
            res["line"] = sNlcRetLine;
            return res;
        }
    }
}

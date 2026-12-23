using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // storyaddsim_force (repro storyaddsim-force, docs/5000): EA's story progression action AddSim ("Add Sim" / "Have Baby")
    // is never valid, because its CanParticipateInPregnancy refuses every household that can still take a human.
    //   {op: "trigger", n: 50}  builds EA's own AddSim (bForceBaby false, the constructor StoryProgressionService's factory
    //                           calls) n times and counts IsValid(); the counters are taken around these synchronous calls.
    //   {op: "execute"}         runs EA's Execute on the first valid action of the last trigger and reports what it made
    //                           (a pregnancy started or a new member in that NPC household). Only after a FIXED trigger.
    //   {op: "read"}            line "storyaddsim force (switch off|on): n tries, v valid, ...; verdict: BROKEN|FIXED|NOCASE"
    //                           BROKEN = no action valid and the would counter up; FIXED = some valid and the fixed counter up;
    //                           NOCASE = no NPC household with room and adults (or the hook stood down: not EA's core).
    public static partial class Handlers
    {
        static void RegisterForceStoryAddSim() { Dispatcher.Register("storyaddsim_force", ForceStoryAddSim); }

        const int kSafqFixed = 43600, kSafqWould = 43601, kSafqErr = 43602, kSafqStood = 43603;
        static int[] sSafqBase, sSafqAfter;
        static int sSafqTries, sSafqValid;
        static object sSafqFirst;
        static string sSafqExec = "";

        static int[] SafqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSafqStood) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceStoryAddSim(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type t = typeof(Lot).Assembly.GetType("Sims3.Gameplay.StoryProgression.AddSim");
            if (t == null) throw new McpException("storyaddsim_force: StoryProgression.AddSim not found");
            if (op == "trigger")
            {
                int n = (int)a.Long("n", 50);
                ConstructorInfo ctor = null;
                foreach (ConstructorInfo ci in t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (ci.GetParameters().Length == 2) ctor = ci;
                MethodInfo valid = t.GetMethod("IsValid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ctor == null || valid == null) throw new McpException("storyaddsim_force: AddSim(bool, ActionTuning) or IsValid not found");
                sSafqBase = (int[])SafqCounters().Clone();
                sSafqTries = 0; sSafqValid = 0; sSafqFirst = null; sSafqExec = "";
                for (int i = 0; i < n; i++)
                {
                    object act = ctor.Invoke(new object[] { false, null });  // the tuning is only stored; IsValid does not read it
                    sSafqTries++;
                    if ((bool)valid.Invoke(act, null)) { sSafqValid++; if (sSafqFirst == null) sSafqFirst = act; }
                }
                sSafqAfter = (int[])SafqCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["tries"] = sSafqTries; r["valid"] = sSafqValid;
                return r;
            }
            if (op == "execute")
            {
                if (sSafqFirst == null) throw new McpException("storyaddsim_force: no valid action from the last trigger");
                FieldInfo hh = t.GetField("mHouseholdId", BindingFlags.Instance | BindingFlags.NonPublic), mom = t.GetField("mMom", BindingFlags.Instance | BindingFlags.NonPublic);
                Household h = Household.Find((ulong)hh.GetValue(sSafqFirst));
                SimDescription m = SimDescription.Find((ulong)mom.GetValue(sSafqFirst));
                int before = h != null ? h.NumMembers : -1;
                bool pregBefore = m != null && m.IsPregnant;
                t.GetMethod("Execute", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(sSafqFirst, null);
                int after = h != null ? h.NumMembers : -1;
                bool preg = m != null && m.IsPregnant;
                sSafqExec = "execute: household members " + before + " -> " + after + ", mom pregnant " + pregBefore + " -> " + preg
                    + (after > before || (preg && !pregBefore) ? " (made)" : " (nothing made)");
                Dictionary<string, object> e = Util.Obj();
                e["line"] = "storyaddsim force " + sSafqExec;
                return e;
            }
            if (op != "read") throw new McpException("storyaddsim_force: op trigger|execute|read");
            if (sSafqAfter == null) throw new McpException("storyaddsim_force: run op trigger before read");
            int[] c = sSafqAfter;
            int would = c[kSafqWould] - sSafqBase[kSafqWould], fixd = c[kSafqFixed] - sSafqBase[kSafqFixed], err = c[kSafqErr] - sSafqBase[kSafqErr];
            bool? on = ModOn("storyaddsim");
            string verdict = err > 0 || c[kSafqStood] != 0 ? "NOCASE" : sSafqValid == 0 && would > 0 && fixd == 0 ? "BROKEN" : sSafqValid > 0 && fixd > 0 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "storyaddsim force (switch " + (on == true ? "on" : "off") + "): " + sSafqTries + " tries, " + sSafqValid + " valid; refused by EA's inverted test "
                + would + ", accepted by the fix " + fixd + ", errors " + err + ", stood down " + c[kSafqStood] + (sSafqExec.Length > 0 ? "; " + sSafqExec : "") + "; verdict: " + verdict;
            res["would_43601"] = would; res["fixed_43600"] = fixd; res["errors_43602"] = err;
            return res;
        }
    }
}

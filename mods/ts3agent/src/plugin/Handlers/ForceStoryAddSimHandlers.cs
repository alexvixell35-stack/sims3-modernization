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

        const int kSafFixed = 43600, kSafWould = 43601, kSafErr = 43602, kSafStood = 43603;
        static int[] sSafBase, sSafAfter;
        static int sSafTries, sSafValid;
        static object sSafFirst;
        static string sSafExec = "";

        static int[] SafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSafStood) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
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
                sSafBase = (int[])SafCounters().Clone();
                sSafTries = 0; sSafValid = 0; sSafFirst = null; sSafExec = "";
                for (int i = 0; i < n; i++)
                {
                    object act = ctor.Invoke(new object[] { false, null });  // the tuning is only stored; IsValid does not read it
                    sSafTries++;
                    if ((bool)valid.Invoke(act, null)) { sSafValid++; if (sSafFirst == null) sSafFirst = act; }
                }
                sSafAfter = (int[])SafCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["tries"] = sSafTries; r["valid"] = sSafValid;
                return r;
            }
            if (op == "execute")
            {
                if (sSafFirst == null) throw new McpException("storyaddsim_force: no valid action from the last trigger");
                FieldInfo hh = t.GetField("mHouseholdId", BindingFlags.Instance | BindingFlags.NonPublic), mom = t.GetField("mMom", BindingFlags.Instance | BindingFlags.NonPublic);
                Household h = Household.Find((ulong)hh.GetValue(sSafFirst));
                SimDescription m = SimDescription.Find((ulong)mom.GetValue(sSafFirst));
                int before = h != null ? h.NumMembers : -1;
                bool pregBefore = m != null && m.IsPregnant;
                t.GetMethod("Execute", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(sSafFirst, null);
                int after = h != null ? h.NumMembers : -1;
                bool preg = m != null && m.IsPregnant;
                sSafExec = "execute: household members " + before + " -> " + after + ", mom pregnant " + pregBefore + " -> " + preg
                    + (after > before || (preg && !pregBefore) ? " (made)" : " (nothing made)");
                Dictionary<string, object> e = Util.Obj();
                e["line"] = "storyaddsim force " + sSafExec;
                return e;
            }
            if (op != "read") throw new McpException("storyaddsim_force: op trigger|execute|read");
            if (sSafAfter == null) throw new McpException("storyaddsim_force: run op trigger before read");
            int[] c = sSafAfter;
            int would = c[kSafWould] - sSafBase[kSafWould], fixd = c[kSafFixed] - sSafBase[kSafFixed], err = c[kSafErr] - sSafBase[kSafErr];
            bool? on = ModOn("storyaddsim");
            string verdict = err > 0 || c[kSafStood] != 0 ? "NOCASE" : sSafValid == 0 && would > 0 && fixd == 0 ? "BROKEN" : sSafValid > 0 && fixd > 0 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "storyaddsim force (switch " + (on == true ? "on" : "off") + "): " + sSafTries + " tries, " + sSafValid + " valid; refused by EA's inverted test "
                + would + ", accepted by the fix " + fixd + ", errors " + err + ", stood down " + c[kSafStood] + (sSafExec.Length > 0 ? "; " + sSafExec : "") + "; verdict: " + verdict;
            res["would_43601"] = would; res["fixed_43600"] = fixd; res["errors_43602"] = err;
            return res;
        }
    }
}

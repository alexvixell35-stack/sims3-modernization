using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // topicbind_force (repro topicbind-force, docs/3406). For every topic type with a test function, makes an ActiveTopic
    // (parameter and active = the active Sim) and runs PassesTestFunction 20 times (EA's method, or the swap on it),
    // with the time taken. No topic is added to a Sim.
    //   Line "topicbind force (switch off|on): topics N, tests T, answers <hash>, ms ..; would .., fixed .., errors ..;
    //   verdict: ...". BROKEN = would 34060 +T (Invoke); FIXED = fixed 34061 +T (delegates). Answers match across arms.
    public static partial class Handlers
    {
        static void RegisterForceTopicBind() { Dispatcher.Register("topicbind_force", ForceTopicBind); }

        static int[] TpbCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34062) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForceTopicBind(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null) throw new McpException("topicbind_force: no active Sim");
            SimDescription sd = sim.SimDescription;
            FieldInfo dataF = typeof(ActiveTopicData).GetField("sData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Dictionary<string, ActiveTopicData> data = dataF == null ? null : dataF.GetValue(null) as Dictionary<string, ActiveTopicData>;
            if (data == null) throw new McpException("topicbind_force: ActiveTopicData.sData not found");
            List<ActiveTopic> topics = new List<ActiveTopic>();
            foreach (KeyValuePair<string, ActiveTopicData> kv in data)
                if (kv.Value != null && kv.Value.TestFunction != null && kv.Value.Duration == 0f) topics.Add(new ActiveTopic(kv.Key, sd, sd));
            if (topics.Count == 0) throw new McpException("topicbind_force: no topic with a test function");
            int[] before = TpbCounters();
            int tests = 0, hash = 17, thrown = 0;
            long t0 = DateTime.Now.Ticks;
            for (int r = 0; r < 20; r++)
                for (int i = 0; i < topics.Count; i++)
                {
                    bool ok;
                    try { ok = topics[i].PassesTestFunction(); }
                    catch (TargetInvocationException) { ok = false; thrown++; }
                    tests++;
                    if (r == 0) hash = hash * 31 + (ok ? 1 : 0);
                }
            long ms = (DateTime.Now.Ticks - t0) / 10000;
            int[] aft = TpbCounters();
            int would = aft[34060] - before[34060], fixedN = aft[34061] - before[34061], err = aft[34062] - before[34062];
            bool? on = ModOn("topicbind");
            string verdict = would == tests && fixedN == 0 ? "BROKEN" : fixedN + err > 0 && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "topicbind force (switch " + (on == true ? "on" : "off") + "): topics " + topics.Count + ", tests " + tests + ", answers " + hash.ToString("x8")
                + ", thrown " + thrown + ", ms " + ms + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34060"] = would; res["fixed_34061"] = fixedN; res["errors_34062"] = err; res["answers"] = hash.ToString("x8");
            return res;
        }
    }
}

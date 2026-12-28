using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // bgpause_force (repro bgpause-force, docs/2970): do two background loops still stop the town for their whole length?
    //   {op: "run"}    makes one round of story progression's candidates (nothing is executed), then lets 40 alarms of 2 ms each come due at
    //                  the same moment on the home lot; the 11th takes the 31st away
    //   {op: "read"}   the result, one line per switch
    public static partial class Handlers
    {
        delegate List<StoryAction> BgpGenerate(Demographics d, bool ignore);
        const int kBgpAlarms = 40;
        static Dictionary<string, object> sBgp;

        static void RegisterForceBackgroundPause() { Dispatcher.Register("bgpause_force", ForceBackgroundPause); }

        static void BgpStory(Dictionary<string, object> r)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type fixes = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) fixes = fixes ?? asm.GetType("Ts3Fixes.Fixes", false);
            object svc = typeof(StoryProgressionService).GetField("sService", all).GetValue(null);
            if (svc == null) throw new McpException("story progression is off in this town");
            Demographics d = (Demographics)typeof(StoryProgressionService).GetField("mDemographics", all).GetValue(svc);
            BgpGenerate make = (BgpGenerate)Delegate.CreateDelegate(typeof(BgpGenerate), fixes.GetMethod("SpGenerate", all));
            d.Collect();
            Simulator.Sleep(0u);
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            try
            {
                int found = 0; long steps = 0; float ms = 0f;
                for (int i = 0; i < 5; i++)
                {
                    long t = Simulator.TicksElapsed();
                    sw.Restart();
                    found += make(d, false).Count;
                    ms += sw.GetElapsedTimeFloat() / 1000f;
                    steps += Simulator.TicksElapsed() - t;
                    Simulator.Sleep(0u);
                }
                r["story"] = "5 rounds, " + found + " candidates, " + (ms / 5f).ToString("F1") + " ms a round from start to end, sim ticks in between " + steps;
                r["storyok"] = found > 0 && steps > 0;
            }
            finally { sw.Dispose(); }
        }

        static void BgpAlarmTest(Dictionary<string, object> r)
        {
            Lot lot = Household.ActiveHousehold.LotHome;
            int[] ran = new int[kBgpAlarms];
            AlarmHandle[] h = new AlarmHandle[kBgpAlarms];
            Dictionary<long, int> perTick = new Dictionary<long, int>();
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            try
            {
                sw.Start();
                int done = 0, gone = -1;
                for (int i = 0; i < kBgpAlarms; i++)
                {
                    int n = i;
                    h[i] = lot.AlarmManager.AddAlarm(2f, TimeUnit.Minutes, delegate
                    {
                        long t = Simulator.TicksElapsed();
                        int k; perTick.TryGetValue(t, out k); perTick[t] = k + 1;
                        ran[n]++;
                        if (++done == 11)  // takes away one that has not run yet
                            for (int j = kBgpAlarms - 1; j >= 0 && gone < 0; j--) if (ran[j] == 0) { gone = j; lot.AlarmManager.RemoveAlarm(h[j]); }
                        float t0 = sw.GetElapsedTimeFloat();
                        while (sw.GetElapsedTimeFloat() - t0 < 2000f) { }
                    }, "bgpause_force", AlarmType.NeverPersisted, lot);
                }
                for (int i = 0; i < 600 && done < kBgpAlarms - 1; i++) Simulator.Sleep(10u);
                Simulator.Sleep(60u);
                int once = 0, most = 0;
                foreach (int k in ran) if (k == 1) once++;
                foreach (int k in perTick.Values) if (k > most) most = k;
                bool same = once == kBgpAlarms - 1 && gone >= 0 && ran[gone] == 0;
                r["alarm"] = once + " of " + kBgpAlarms + " alarms ran once, the one taken away ran " + (gone < 0 ? -1 : ran[gone]) + " times; most in one sim tick " + most + " (2 ms each), ticks used " + perTick.Count;
                if (!same) throw new McpException("alarms lost or run twice: " + r["alarm"]);
                r["alarmok"] = most <= 5;
            }
            finally
            {
                for (int i = 0; i < h.Length; i++) lot.AlarmManager.RemoveAlarm(h[i]);
                sw.Dispose();
            }
        }

        static object ForceBackgroundPause(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sBgp != null && !sBgp.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sBgp = Util.Obj();
                RunAsync("bgpause_force", delegate
                {
                    try { BgpStory(r); BgpAlarmTest(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sBgp == null) throw new McpException("not started");
            if (!sBgp.ContainsKey("done")) throw new McpException("still running");
            if (sBgp.ContainsKey("error")) throw new McpException((string)sBgp["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (string n in new string[] { "story", "alarm" })
                o[n] = n + "slice force (switch " + (ModOn(n + "slice") == true ? "on" : "off") + "): " + sBgp[n] + "; verdict: " + ((bool)sBgp[n + "ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}

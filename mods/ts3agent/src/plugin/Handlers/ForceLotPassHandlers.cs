using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // lotpass_force (repro lotpass-force, docs/2975): what does one pass of all lots cost, and do their alarms still come in time?
    //   {op: "run"}    240 passes of every lot in a row, with the four steps of Lot.Simulate, as when nothing is due. Then two alarms on each of
    //                  up to 12 lots: the first in 6 sim-minutes, and one added after it that is due sooner, in 3. Run it with the switch off first
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        delegate void LpfDetail();
        delegate void LpfTime(float timePassed);
        delegate void LpfReact(float timePassed, bool simulateFullLot);
        static Dictionary<string, object> sLpf;
        static float sLpfOffMs;

        static MethodInfo LpfMethod(string name, params Type[] args)
        {
            MethodInfo m = typeof(Lot).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, args, null);
            if (m == null) throw new McpException("Lot." + name + " not found");
            return m;
        }

        static void LpfRun(Dictionary<string, object> r)
        {
            bool on = ModOn("lotpasslite") == true;
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot && l.AlarmManager != null) lots.Add(l);
            int n = lots.Count;
            LpfDetail[] detail = new LpfDetail[n];
            LpfTime[] zombie = new LpfTime[n];
            LpfReact[] react = new LpfReact[n];
            for (int i = 0; i < n; i++)
            {
                detail[i] = (LpfDetail)Delegate.CreateDelegate(typeof(LpfDetail), lots[i], LpfMethod("UpdateDetailPriority"));  // bind-ok: EA's method, swapped or not
                zombie[i] = (LpfTime)Delegate.CreateDelegate(typeof(LpfTime), lots[i], LpfMethod("UpdateNumZombiesOnLot", typeof(float)));  // bind-ok: EA's method, swapped or not
                react[i] = (LpfReact)Delegate.CreateDelegate(typeof(LpfReact), lots[i], LpfMethod("UpdateReactions", typeof(float), typeof(bool)));  // bind-ok: EA's method, swapped or not
            }
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int pass = 0; pass < 240; pass++)
                for (int i = 0; i < n; i++)
                {
                    lots[i].AlarmManager.Simulate();
                    detail[i]();
                    react[i](0f, lots[i].ShouldSimulate);
                    zombie[i](0f);
                }
            float ms = w.GetElapsedTimeFloat() / 1000f;
            w.Dispose();

            int k = Math.Min(12, n);
            DateAndTime t0 = SimClock.CurrentTime();
            float[] late = new float[2 * k], soon = new float[2 * k];
            for (int i = 0; i < 2 * k; i++) late[i] = -1f;
            for (int i = 0; i < 2 * k; i++)
            {
                int a = i, lot = i / 2;
                soon[a] = (i & 1) == 0 ? 6f : 3f;
                lots[lot].AlarmManager.AddAlarm(soon[a], TimeUnit.Minutes, delegate { late[a] = SimClock.ElapsedTime(TimeUnit.Minutes, t0) - soon[a]; }, "lotpass_force", AlarmType.NeverPersisted, lots[lot]);
            }
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t0) < 9f; i++) Simulator.Sleep(1u);
            int inTime = 0;
            float worst = 0f;
            for (int i = 0; i < 2 * k; i++) { if (late[i] >= -0.05f && late[i] < 1f) inTime++; if (late[i] > worst) worst = late[i]; }
            r["line"] = n + " lots, one pass of all " + (ms / 240f).ToString("F3") + " ms" + (on ? " (off " + (sLpfOffMs / 240f).ToString("F3") + ")" : "")
                + "; alarms in time " + inTime + " of " + 2 * k + ", the latest " + worst.ToString("F2") + " sim-minutes after its time";
            if (!on) { sLpfOffMs = ms; r["ok"] = false; return; }
            if (sLpfOffMs <= 0f) throw new McpException("run it with the switch off first");
            r["ok"] = inTime == 2 * k && ms < sLpfOffMs * 0.75f;
        }

        static object ForceLotPass(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sLpf != null && !sLpf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sLpf = Util.Obj();
                RunAsync("lotpass_force", delegate
                {
                    try { LpfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sLpf == null) throw new McpException("not started");
            if (!sLpf.ContainsKey("done")) throw new McpException("still running");
            if (sLpf.ContainsKey("error")) throw new McpException((string)sLpf["error"]);
            return "lot pass force (switch " + (ModOn("lotpasslite") == true ? "on" : "off") + "): " + sLpf["line"] + "; verdict: " + ((bool)sLpf["ok"] ? "FIXED" : "BROKEN");
        }

        static void RegisterForceLotPass() { Dispatcher.Register("lotpass_force", ForceLotPass); }
    }
}

using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // finslice_force (repro finslice-force, docs/2982).
    //   {op: "run"}    gives the game's finalizer task 400 test objects, each of them 50 us of work
    //   {op: "read"}   how many of them it let go of, and over how many steps of the game
    public static partial class Handlers
    {
        const int kFsfObjects = 400;
        static int sFsfGone, sFsfSteps, sFsfStep, sFsfPass;  // sFsfPass: steps of the test's own task, one a step of the game
        static StopWatch sFsfWatch;
        static Dictionary<string, object> sFsf;

        public class FsfThing : IDisposable
        {
            public void Dispose()
            {
                sFsfGone++;
                if (sFsfPass != sFsfStep) { sFsfStep = sFsfPass; sFsfSteps++; }
                sFsfWatch.Restart();
                while (sFsfWatch.GetElapsedTime() < 50) { }
            }
        }

        static void RegisterForceFinSlice() { Dispatcher.Register("finslice_force", ForceFinSlice); }

        static object ForceFinSlice(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sFsf != null && !sFsf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sFsf = Util.Obj();
                RunAsync("finslice_force", delegate
                {
                    try
                    {
                        sFsfWatch = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                        sFsfGone = 0; sFsfSteps = 0; sFsfStep = -1;
                        for (int i = 0; i < kFsfObjects; i++) if (!FinalizerTask.DelayFinalization(new FsfThing())) throw new McpException("setup: the game has no finalizer task");
                        for (int i = 0; i < 2000 && sFsfGone < kFsfObjects; i++) { sFsfPass++; Simulator.Sleep(0u); }
                        r["objects"] = sFsfGone + " of " + kFsfObjects + " let go of, over " + sFsfSteps + " step(s) of the game";
                        r["ok"] = sFsfGone == kFsfObjects && sFsfSteps > 2;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sFsf == null) throw new McpException("not started");
            if (!sFsf.ContainsKey("done")) throw new McpException("still running");
            if (sFsf.ContainsKey("error")) throw new McpException((string)sFsf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sFsf) if (k.Key != "ok" && k.Key != "done") o[k.Key] = k.Value;
            o["line"] = "finslice force (switch " + (ModOn("finslice") == true ? "on" : "off") + "); verdict: " + ((bool)sFsf["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}

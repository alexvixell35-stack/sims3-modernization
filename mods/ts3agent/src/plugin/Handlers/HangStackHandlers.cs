using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // TEST-ONLY freeze triggers for ts3native [HangStack] (docs/884): a one-shot script task freezes the sim thread for `sec`
    // seconds (default 45, 1-300) in a method with a known name, so the hang stack line can be checked against it. The
    // command returns at once; the freeze starts on the next sim tick. Rendering goes on, as in a player's freeze.
    //   hang_spin {sec?}   busy loop in managed code (Ts3Agent.Handlers.HangStackSpin)
    //   hang_native {sec?} mostly in native code: back-to-back GC.Collect inside Ts3Agent.Handlers.HangStackNative (the game's
    //                      mscorlib has no Thread.Sleep; a full collection runs tens of ms in the Mono runtime per call)
    public static partial class Handlers
    {
        static int sHangSpins;  // read by nothing; keeps the loop body from being dropped

        static void RegisterHangStack()
        {
            Dispatcher.Register("hang_spin", HangSpin);
            Dispatcher.Register("hang_native", HangNative);
        }

        static object HangSpin(Args a) { return HangSchedule(a, "spin"); }
        static object HangNative(Args a) { return HangSchedule(a, "native"); }

        static object HangSchedule(Args a, string kind)
        {
            int sec = (int)Math.Max(1, Math.Min(300, a.Long("sec", 45)));
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                if (kind == "spin") HangStackSpin(sec * 1000);
                else HangStackNative(sec * 1000);
            }));
            Dictionary<string, object> r = Util.Obj();
            r["scheduled"] = kind;
            r["sec"] = sec;
            r["method"] = kind == "spin" ? "Ts3Agent.Handlers.HangStackSpin" : "Ts3Agent.Handlers.HangStackNative";
            return r;
        }

        // the sim thread stays in this method for `ms`
        static void HangStackSpin(int ms)
        {
            int t0 = System.Environment.TickCount;
            while (System.Environment.TickCount - t0 < ms) sHangSpins++;
        }

        static void HangStackNative(int ms)
        {
            int t0 = System.Environment.TickCount;
            while (System.Environment.TickCount - t0 < ms) { GC.Collect(); sHangSpins++; }
        }
    }
}

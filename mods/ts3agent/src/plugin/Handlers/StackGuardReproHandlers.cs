using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ts3Agent
{
    // TEST-ONLY forced repro for ts3native [Interp] StackGuardKB (docs/873 §9, interpdepth.cpp IdExecGuard).
    //   stackguard_repro {depth?}  native->managed recursion on the sim thread: every level calls the next through
    //                              MethodInfo.Invoke (mono_runtime_invoke -> interp_mono_invoke_with_state 0xE5A489), so each
    //                              one is a FRESH ves_exec activation (state+0x140 == -1) with its own ~40 KB C frame under
    //                              Depth128. depth (default 200, 2..1000) is far past the ~22 that fit in the 1 MB main stack.
    // Guard on: the activation that would leave less than frame + StackGuardKB gets EA's StackOverflowException; it comes back
    // wrapped in TargetInvocationException per level, is caught here and answered as "stackguard-repro: refused at depth N".
    // Guard off: the same call is a native stack overflow and the game dies (no answer). Nothing in the game state is touched.
    public static partial class Handlers
    {
        static MethodInfo sSgrLevel;
        static int sSgrDeepest;

        static void RegisterStackGuardRepro()
        {
            Dispatcher.Register("stackguard_repro", StackGuardRepro);
        }

        static object StackGuardRepro(Args a)
        {
            int cap = (int)Math.Max(2, Math.Min(1000, a.Long("depth", 200)));
            sSgrLevel = typeof(Handlers).GetMethod("StackGuardLevel", BindingFlags.NonPublic | BindingFlags.Static);
            sSgrDeepest = 0;
            string line;
            try
            {
                int d = (int)sSgrLevel.Invoke(null, new object[] { 1, cap });
                line = "stackguard-repro: not refused, reached depth " + d + " of " + cap;
            }
            catch (Exception e)
            {
                Exception x = e;
                while (x is TargetInvocationException && x.InnerException != null) x = x.InnerException;
                line = x is StackOverflowException
                    ? "stackguard-repro: refused at depth " + (sSgrDeepest + 1) + " of " + cap
                    : "stackguard-repro: other exception at depth " + sSgrDeepest + " of " + cap + ": " + x.GetType().Name + ": " + x.Message;
            }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            r["deepest"] = sSgrDeepest;
            r["cap"] = cap;
            return r;
        }

        // one fresh interpreter activation per level
        static int StackGuardLevel(int d, int cap)
        {
            sSgrDeepest = d;
            return d >= cap ? d : (int)sSgrLevel.Invoke(null, new object[] { d + 1, cap });
        }
    }
}

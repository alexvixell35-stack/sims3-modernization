using System;
using System.Reflection;

namespace Ts3Agent
{
    // Forced test of the moodlet panel fix (docs/1040, buffgridtick). The test-only part lives here, in the agent (never in a
    // player build): it drives ts3fixes through reflection and calls nothing the game would not call itself.
    // bgt_forced {mode: "probe" | "ab" | "ba" | "last"}
    //   ab / ba: toggles Inspired on the selected Sim A then the household Sim B (ba: B then A), exactly as BuffGridTickCheck does
    //   (both Sims raise a real buff event in this one call, so they share the frame), then runs the queued rebuild task body at
    //   once in the same call (the work the next simulator frame would do), then reads the panel cells against the Sim's SimInfo
    //   and BuffManager. No natural buff event of the household can sit between the change and the read (docs/1040: in the first
    //   run one did, 1 s later, and healed the panel: HOLLOW).
    //   probe: ts3fixes found, switch on, a second household Sim exists, the panel grid exists; changes nothing.
    //   last: the text of the last ab / ba again (the harness reads one answer with several regexes).
    public static partial class Handlers
    {
        static void RegisterBuffGridForced() { Dispatcher.Register("bgt_forced", BuffGridForced); }

        static string sBgtForcedLast = "bgt_forced: not run yet";

        static object BuffGridForced(Args a)
        {
            RequireLive();
            string mode = a.Str("mode", "ab");
            if (mode == "last") return sBgtForcedLast;
            Type fx = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null && fx.GetMethod("BuffGridTickCheck") != null) break; fx = null; }
            if (fx == null) return "bgt_forced: ts3fixes with BuffGridTickCheck not loaded";
            MethodInfo check = fx.GetMethod("BuffGridTickCheck");
            if (mode == "probe") return "bgt_forced probe: " + check.Invoke(null, new object[] { "prep" }) + " | " + check.Invoke(null, new object[] { "cleanup" }) + " | " + check.Invoke(null, new object[] { "grid" });
            if (mode != "ab" && mode != "ba") return "bgt_forced: unknown mode " + mode;
            Type hook = fx.GetNestedType("BuffGridTickHook", BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo coreGet = hook == null ? null : hook.GetMethod("Core", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            object core = coreGet == null ? null : coreGet.Invoke(null, null);
            if (core == null) return "bgt_forced: BuffGridTickHook.Core not found";
            string changed, ran, grid;
            try
            {
                changed = (string)check.Invoke(null, new object[] { mode });            // both Sims change; ClearLog first; events are logged
                string log = (string)core.GetType().GetMethod("Log").Invoke(core, null);  // the events of this change only
                core.GetType().GetMethod("Run").Invoke(core, null);                       // the queued rebuild, now
                ran = (string)core.GetType().GetMethod("Log").Invoke(core, null);
                grid = (string)check.Invoke(null, new object[] { "grid" });              // panel cells vs SimInfo vs BuffManager, same call
                sBgtForcedLast = "bgt_forced " + mode + " | changed: " + changed + " | events before run: " + log + " | events after run: " + ran + " | read: " + grid;
            }
            catch (Exception e) { Exception x = e.InnerException ?? e; sBgtForcedLast = "bgt_forced " + mode + " threw " + x.GetType().Name + ": " + x.Message; }
            return sBgtForcedLast;
        }
    }
}

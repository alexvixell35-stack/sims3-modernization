using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // statuearrowquit_force (repro statuearrowquit-force, docs/2103): PushableStatue keeps its arrow alarm handles in two
    // statics that nothing resets at a world quit, so after a quit they name alarms that no longer exist.
    //   {op: "setup"}   puts the state a statue push leaves when the world quits within 30 Sim minutes into EA's statics:
    //                   sDirectionIndicatorFadeAlarm / sDirectionIndicatorDisposeAlarm = handles of alarms that were added and
    //                   removed again (dead handles, as after the lot's AlarmManager went with the world). Works in any world.
    //   {op: "trigger"} takes the counters, runs the ts3fixes world-quit handler once (StatueArrowQuitCheck "quit", the
    //                   delegate World.OnWorldQuitEventHandler calls), takes them again and reads EA's statics.
    //   {op: "read"}    line "statuearrowquit force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = dead handles kept past the quit (would up, fixed 0); FIXED = reset to kInvalidHandle (fixed up, would 0).
    //   {op: "undo"}    EA's statics back to what setup found.
    public static partial class Handlers
    {
        const int kSaqWould = 97940, kSaqFixed = 10104, kSaqErr = 10106;
        static readonly FieldInfo sSaqFadeF = typeof(PushableStatue).GetField("sDirectionIndicatorFadeAlarm", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sSaqDisposeF = typeof(PushableStatue).GetField("sDirectionIndicatorDisposeAlarm", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static object sSaqOldFade, sSaqOldDispose;
        static bool sSaqSet;
        static string sSaqFacts;
        static int[] sSaqBase, sSaqAfter;

        static void RegisterForceStatueArrowQuit() { Dispatcher.Register("statuearrowquit_force", ForceStatueArrowQuit); }

        static int[] SaqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSaqWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without the statuearrowquit would counter)");
            return c;
        }

        static AlarmHandle SaqDeadHandle(string name)
        {
            AlarmHandle h = AlarmManager.Global.AddAlarm(30f, TimeUnit.Minutes, delegate { }, name, AlarmType.NeverPersisted, null);
            if (h == AlarmHandle.kInvalidHandle) throw new McpException("statuearrowquit_force: AlarmManager.Global.AddAlarm gave no handle");
            AlarmManager.Global.RemoveAlarm(h);
            return h;
        }

        static object ForceStatueArrowQuit(Args a)
        {
            RequireLive();
            if (sSaqFadeF == null || sSaqDisposeF == null) throw new McpException("statuearrowquit_force: PushableStatue arrow alarm statics not found");
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                if (sSaqSet) { sSaqFadeF.SetValue(null, sSaqOldFade); sSaqDisposeF.SetValue(null, sSaqOldDispose); sSaqSet = false; u["undone"] = true; }
                else u["undone"] = false;
                return u;
            }
            if (op == "setup")
            {
                if (!sSaqSet) { sSaqOldFade = sSaqFadeF.GetValue(null); sSaqOldDispose = sSaqDisposeF.GetValue(null); sSaqSet = true; }
                sSaqFadeF.SetValue(null, SaqDeadHandle("repro statuearrowquit fade"));
                sSaqDisposeF.SetValue(null, SaqDeadHandle("repro statuearrowquit dispose"));
                sSaqBase = null; sSaqAfter = null; sSaqFacts = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["fade_set"] = (AlarmHandle)sSaqFadeF.GetValue(null) != AlarmHandle.kInvalidHandle;
                r0["dispose_set"] = (AlarmHandle)sSaqDisposeF.GetValue(null) != AlarmHandle.kInvalidHandle;
                return r0;
            }
            if (!sSaqSet) throw new McpException("statuearrowquit_force: run op setup first");
            if (op == "trigger")
            {
                Type fx = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null) break; }
                MethodInfo m = fx == null ? null : fx.GetMethod("StatueArrowQuitCheck", BindingFlags.Static | BindingFlags.Public);
                if (m == null) throw new McpException("statuearrowquit_force: Ts3Fixes.Fixes.StatueArrowQuitCheck not found (ts3fixes not loaded)");
                sSaqBase = (int[])SaqCounters().Clone();
                m.Invoke(null, new object[] { "quit" });  // ts3fixes' own world-quit handler, not an EA method
                sSaqAfter = (int[])SaqCounters().Clone();
                bool fade = (AlarmHandle)sSaqFadeF.GetValue(null) != AlarmHandle.kInvalidHandle, dispose = (AlarmHandle)sSaqDisposeF.GetValue(null) != AlarmHandle.kInvalidHandle;
                sSaqFacts = "dead fade / dispose handles set before the quit, after it: fade " + (fade ? "kept" : "reset") + ", dispose " + (dispose ? "kept" : "reset");
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sSaqFacts;
                return t;
            }
            if (op != "read") throw new McpException("statuearrowquit_force: op setup|trigger|read|undo");
            if (sSaqAfter == null) throw new McpException("statuearrowquit_force: run op trigger before read");
            int would = sSaqAfter[kSaqWould] - sSaqBase[kSaqWould], fixd = sSaqAfter[kSaqFixed] - sSaqBase[kSaqFixed], err = sSaqAfter[kSaqErr] - sSaqBase[kSaqErr];
            bool? on = ModOn("statuearrowquit");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "statuearrowquit force (switch " + (on == true ? "on" : "off") + "): " + sSaqFacts
                + "; case seen and EA's state kept " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kSaqWould] = would; res["fixed_" + kSaqFixed] = fixd; res["errors_" + kSaqErr] = err;
            return res;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.UI;

namespace Ts3Agent
{
    // savestaleflag_force (repro savestaleflag-force, docs/2074): a save cut off by travel (NRaas Traveler's async
    // OptionsModel.SaveGame right before the trip) leaves OptionsModel.mSaveInProgress true in the new world; EA's Mirror /
    // Dresser / TattooChair ... then refuse (they read SaveGameInProgress) until the next completed save.
    //   {op: "setup"}   sets mSaveInProgress true on the session's OptionsModel (the state the dead SaveGameTask leaves);
    //                   refuses when it is already true and not set by this step (a real save is running). Remembers the counters.
    //   {op: "trigger"} runs the fix's world-load handler Ts3Fixes.Fixes.SsfWorldLoaded, the exact call CbWorldLoaded makes
    //                   when a world has finished loading (the only place the fix acts).
    //   {op: "read"}    line "savestaleflag force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the flag is still true after world start (would counter up); FIXED = cleared (fixed counter up).
    //   {op: "undo"}    puts the flag back to false if this step set it and it is still true.
    public static partial class Handlers
    {
        static void RegisterForceSaveStaleFlag() { Dispatcher.Register("savestaleflag_force", ForceSaveStaleFlag); }

        static bool sSsfSet;
        static int[] sSsfBase;
        const int kSsfWouldA = 24600, kSsfFixedA = 24601, kSsfErrA = 24602;

        static int[] SsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSsfErrA) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo SsfField()
        {
            FieldInfo f = typeof(OptionsModel).GetField("mSaveInProgress", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("savestaleflag_force: OptionsModel.mSaveInProgress not found");
            if (Responder.Instance == null || Responder.Instance.OptionsModel == null) throw new McpException("savestaleflag_force: no OptionsModel");
            return f;
        }

        static bool SsfFlagA() { return (bool)SsfField().GetValue(Responder.Instance.OptionsModel); }

        static object ForceSaveStaleFlag(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (SsfFlagA() && !sSsfSet) throw new McpException("savestaleflag_force: a save is in progress right now; not touching the flag");
                SsfField().SetValue(Responder.Instance.OptionsModel, true);
                sSsfSet = true;
                sSsfBase = (int[])SsfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["flag"] = SsfFlagA();
                return r;
            }
            if (op == "undo")
            {
                bool had = sSsfSet && SsfFlagA();
                if (had) SsfField().SetValue(Responder.Instance.OptionsModel, false);
                sSsfSet = false;
                Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u;
            }
            if (sSsfBase == null) throw new McpException("savestaleflag_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type ty = asm.GetType("Ts3Fixes.Fixes", false);
                    if (ty != null) { m = ty.GetMethod("SsfWorldLoaded", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); break; }
                }
                if (m == null) throw new McpException("savestaleflag_force: Ts3Fixes.Fixes.SsfWorldLoaded not found (older package)");
                m.Invoke(null, null);
                Dictionary<string, object> t = Util.Obj();
                t["flag"] = SsfFlagA();
                return t;
            }
            if (op != "read") throw new McpException("savestaleflag_force: op setup|trigger|read|undo");
            int[] c = SsfCounters();
            int would = c[kSsfWouldA] - sSsfBase[kSsfWouldA], fixd = c[kSsfFixedA] - sSsfBase[kSsfFixedA], err = c[kSsfErrA] - sSsfBase[kSsfErrA];
            bool flag = SsfFlagA();
            bool inProgress = Responder.Instance.OptionsModel.SaveGameInProgress;
            bool? on = ModOn("savestaleflag");
            string verdict = err > 0 ? "NOBUG" : flag && would > 0 && fixd == 0 ? "BROKEN" : !flag && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "savestaleflag force (switch " + (on == true ? "on" : "off") + "): stale save-in-progress flag set, world-load handler run; flag after "
                + (flag ? "true" : "false") + ", SaveGameInProgress " + (inProgress ? "true" : "false") + "; stale flag kept " + would + ", cleared " + fixd
                + ", errors " + err + "; verdict: " + verdict;
            res["would_24600"] = would; res["fixed_24601"] = fixd; res["errors_24602"] = err;
            return res;
        }
    }
}

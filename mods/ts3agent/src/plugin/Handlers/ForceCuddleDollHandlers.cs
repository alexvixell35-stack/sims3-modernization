using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Agent
{
    // cuddledollload_force (repro cuddledollload-force, docs/2057): BuffInstanceCuddleTimeImaginaryDoll saves nothing, so after a
    // load its mDoll is null and the moodlet tooltip's DescriptionParameter3 (mDoll.GetLocalizedName()) throws.
    //   {op: "setup"}   makes the buff instance the way EA's BuffManager does (Clone of the static instance in
    //                   BuffManager.BuffDictionary): mDoll stays null, the state a load leaves. Remembers the counters.
    //   {op: "trigger"} reads EA's DescriptionParameter3 getter once (the call the HUD's buff text makes); a throw is caught here.
    //   {op: "read"}    line "cuddledollload force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas.
    //                   BROKEN = EA's getter threw (would counter up); FIXED = no throw, the hook answered (fixed counters up).
    public static partial class Handlers
    {
        static void RegisterForceCuddleDoll() { Dispatcher.Register("cuddledollload_force", ForceCuddleDoll); }

        static BuffInstance sCdlBuff;
        static int[] sCdlBase, sCdlAfter;
        static string sCdlOut;
        const int kCdlWould = 23840, kCdlWouldHh = 23841, kCdlFound = 23842, kCdlEmpty = 23843, kCdlErr = 23844;

        static int[] CdlCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCdlErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceCuddleDoll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                BuffInstance proto;
                if (!BuffManager.BuffDictionary.TryGetValue((ulong)BuffNames.CuddleTimeImaginaryDoll, out proto) || proto == null)
                    throw new McpException("cuddledollload_force: no static CuddleTimeImaginaryDoll buff (Generations not loaded?)");
                sCdlBuff = proto.Clone();
                if (!(sCdlBuff is BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll))
                    throw new McpException("cuddledollload_force: EA's Clone did not give a BuffInstanceCuddleTimeImaginaryDoll");
                sCdlBase = (int[])CdlCounters().Clone();
                sCdlAfter = null; sCdlOut = null;
                Dictionary<string, object> r = Util.Obj();
                r["buff"] = sCdlBuff.GetType().Name;
                return r;
            }
            if (sCdlBuff == null || sCdlBase == null) throw new McpException("cuddledollload_force: run op setup first");
            if (op == "trigger")
            {
                sCdlBase = (int[])CdlCounters().Clone();
                try { object o = sCdlBuff.DescriptionParameter3; sCdlOut = "returned '" + (o == null ? "null" : o.ToString()) + "'"; }
                catch (Exception e) { sCdlOut = "threw " + e.GetType().Name; }
                sCdlAfter = (int[])CdlCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["out"] = sCdlOut;
                return t;
            }
            if (op != "read") throw new McpException("cuddledollload_force: op setup|trigger|read");
            if (sCdlAfter == null) throw new McpException("cuddledollload_force: run op trigger before read");
            int[] c = sCdlAfter;
            int would = c[kCdlWould] - sCdlBase[kCdlWould] + c[kCdlWouldHh] - sCdlBase[kCdlWouldHh];
            int fixedN = c[kCdlFound] - sCdlBase[kCdlFound] + c[kCdlEmpty] - sCdlBase[kCdlEmpty];
            int err = c[kCdlErr] - sCdlBase[kCdlErr];
            bool threw = sCdlOut != null && sCdlOut.StartsWith("threw");
            bool? on = ModOn("cuddledollload");
            string verdict = err > 0 ? "NOBUG" : threw && would > 0 && fixedN == 0 ? "BROKEN" : !threw && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "cuddledollload force (switch " + (on == true ? "on" : "off") + "): fresh BuffInstanceCuddleTimeImaginaryDoll (mDoll null), DescriptionParameter3 "
                + sCdlOut + "; EA's throw kept " + would + ", hook answered " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_23840"] = would; res["fixed_23842_23843"] = fixedN; res["errors_23844"] = err;
            return res;
        }
    }
}

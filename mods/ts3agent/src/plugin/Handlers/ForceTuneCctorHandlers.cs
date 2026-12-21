using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // tunecctor_force (docs/2601 forced repro): puts NpcParty.kPartyTimes back to what EA's own .cctor builds (the code-default
    // day arrays), with every other NpcParty static (the tuned k-fields included) as loaded: the state EA leaves after load.
    // Test only.
    //   {op: "setup"}    snapshots every NpcParty static, runs NpcParty's type initializer (EA's field initializers) again,
    //                    keeps the kPartyTimes it built, restores every other static, and snapshots the counters.
    //   {op: "trigger"}  runs the fix's world-load pass again (Ts3Fixes.Fixes.TuneCctorCheck "rerun"; switch read now).
    //   {op: "read"}     line "tunecctor force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    // BROKEN = kPartyTimes still holds the .cctor (code) Sunday times after the pass; FIXED = it holds the tuned
    // kPartyTimesSunday; NOBUG = the tuned Sunday times equal the code ones (nothing to show).
    public static partial class Handlers
    {
        static void RegisterForceTuneCctor() { Dispatcher.Register("tunecctor_force", ForceTuneCctor); }

        static readonly int[] kFtcSlots = { 14330, 13710, 13711, 13712, 13713 };
        static readonly string[] kFtcNames = { "would", "fixed", "changed", "kept", "errors" };
        static int[] sFtcBase;
        static string sFtcStale = "", sFtcRerun = "";
        static bool sFtcDiffers, sFtcTriggered;
        const BindingFlags kFtcStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FtcCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFtcSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFtcSlots[i] ? c[kFtcSlots[i]] : 0;
            return r;
        }

        static string FtcArr(float[] a)
        {
            if (a == null) return "none";
            string[] s = new string[a.Length];
            for (int i = 0; i < a.Length; i++) s[i] = a[i].ToString();
            return string.Join("/", s);
        }

        static bool FtcSame(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static object ForceTuneCctor(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            Type t = typeof(NpcParty);
            if (op == "setup")
            {
                ConstructorInfo cctor = t.TypeInitializer;
                if (cctor == null) throw new McpException("tunecctor_force: NpcParty has no type initializer");
                FieldInfo times = t.GetField("kPartyTimes", kFtcStatic);
                if (times == null) throw new McpException("tunecctor_force: NpcParty.kPartyTimes missing");
                List<FieldInfo> fields = new List<FieldInfo>();
                List<object> values = new List<object>();
                foreach (FieldInfo f in t.GetFields(kFtcStatic))
                {
                    if (f.IsLiteral || f == times) continue;
                    fields.Add(f); values.Add(f.GetValue(null));
                }
                try { cctor.Invoke(null, null); }
                finally { for (int i = 0; i < fields.Count; i++) fields[i].SetValue(null, values[i]); }
                float[][] stale = times.GetValue(null) as float[][];
                float[] sunday = t.GetField("kPartyTimesSunday", kFtcStatic).GetValue(null) as float[];
                if (stale == null || stale.Length != 7 || sunday == null) throw new McpException("tunecctor_force: EA's .cctor built no 7-day kPartyTimes");
                sFtcStale = FtcArr(stale[0]);
                sFtcDiffers = !FtcSame(stale[0], sunday);
                sFtcTriggered = false;
                sFtcBase = FtcCounters();
                r["stale_sunday"] = sFtcStale; r["tuned_sunday"] = FtcArr(sunday); r["differs"] = sFtcDiffers;
                return r;
            }
            if (sFtcBase == null) throw new McpException("tunecctor_force: run op setup first");
            if (op == "trigger")
            {
                Type fx = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    fx = asm.GetType("Ts3Fixes.Fixes", false);
                    if (fx != null) break;
                }
                MethodInfo chk = fx == null ? null : fx.GetMethod("TuneCctorCheck", kFtcStatic);
                if (chk == null) throw new McpException("tunecctor_force: Ts3Fixes.Fixes.TuneCctorCheck not loaded");
                sFtcRerun = Convert.ToString(chk.Invoke(null, new object[] { "rerun" }));
                sFtcTriggered = true;
                r["rerun"] = sFtcRerun;
                return r;
            }
            bool? on = ModOn("tunecctor");
            int[] now = FtcCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFtcBase[i];
                r[kFtcNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFtcNames[i] + " " + kFtcSlots[i] + " +" + dv;
            }
            float[][] cur = t.GetField("kPartyTimes", kFtcStatic).GetValue(null) as float[][];
            float[] tuned = t.GetField("kPartyTimesSunday", kFtcStatic).GetValue(null) as float[];
            bool holdsTuned = cur != null && cur.Length > 0 && FtcSame(cur[0], tuned);
            string verdict = !sFtcTriggered || !sFtcDiffers ? "NOBUG" : holdsTuned ? "FIXED" : "BROKEN";
            r["line"] = "tunecctor force (switch " + (on == true ? "on" : "off") + "): NpcParty.kPartyTimes Sunday after the pass "
                + FtcArr(cur != null && cur.Length > 0 ? cur[0] : null) + " (.cctor " + sFtcStale + ", tuned kPartyTimesSunday " + FtcArr(tuned)
                + "); " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}

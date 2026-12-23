using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/11604 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceCareerPanel()
        {
            Dispatcher.Register("careerminutestack_force", delegate (Args a) { return FcmRun(a, 0); });
            Dispatcher.Register("careerarrows_force", delegate (Args a) { return FcmRun(a, 1); });
        }

        static readonly string[] kFcmSwitch = { "careerminutestack", "careerarrows" };
        static readonly int[] kFcmWould = { 103120, 103123 };
        const BindingFlags kFcmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFcmBase;
        static bool sFcmSet;
        static bool sFcmBug, sFcmJob1865;
        static object sFcmWas;
        static string sFcmWhat;
        delegate void FcmVoidFn();
        static object FcmGet(object o, Type t, string f) { return t.GetField(f, kFcmAll).GetValue(o); }
        static void FcmSet(object o, Type t, string f, object v) { t.GetField(f, kFcmAll).SetValue(o, v); }
        static Delegate FcmFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFcmAll)); }  // bind-ok: EA's concrete methods

        static object FcmPanel()
        {
            Type t = typeof(Sims3.UI.WindowBase).Assembly.GetType("Sims3.UI.Hud.CareerPanel");
            object p = t.GetField("sInstance", kFcmAll).GetValue(null);
            if (p == null) throw new McpException("the career panel is not loaded");
            return FcmGet(p, t, "mActiveCareerPanel");
        }

        static int FcmMinutes(object panel, bool off)
        {
            object model = FcmGet(panel, panel.GetType(), "mHudModel");
            FieldInfo f = typeof(Sims3.Gameplay.UI.HudModel).GetField("MinuteChanged", kFcmAll);
            Delegate all = f.GetValue(model) as Delegate;
            int n = 0;
            if (all != null) foreach (Delegate d in all.GetInvocationList()) if (d.Target == panel) { n++; if (off) all = Delegate.Remove(all, d); }
            if (off) f.SetValue(model, all);
            return n;
        }

        static object FcmRun(Args a, int part)
        {
            RequireLive();
            string sw = kFcmSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FcmUndo(); sFcmSet = true; FcmSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFcmSet; FcmUndo(); return r; }
            if (!sFcmSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 103125) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFcmBase = (int[])c.Clone(); FcmTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFcmBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFcmWould[part];
            int would = c[ws] - sFcmBase[ws], fixd = c[ws + 1] - sFcmBase[ws + 1], err = c[ws + 2] - sFcmBase[ws + 2];
            bool bug;
            string detail = FcmRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FcmSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFcmSwitch[part];
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            switch (sw)
            {
                case "careerminutestack":
                {
                    if (me.Occupation == null)
                    {
                        if (!me.AcquireOccupation(new Sims3.Gameplay.Careers.AcquireOccupationParameters(Sims3.Gameplay.Careers.OccupationNames.Fisher, false, false))) throw new McpException("the played Sim has no job and got none (Ambitions is not installed?)");
                        sFcmJob1865 = true;
                    }
                    FcmPanel();
                    break;
                }
                case "careerarrows":
                {
                    FcmPanel();
                    break;
                }
            }
        }

        static void FcmTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFcmSwitch[part];
            switch (sw)
            {
                case "careerminutestack":
                {
                    object panel = FcmPanel();
                    Type t = panel.GetType();
                    sFcmWas = FcmGet(panel, t, "mUpdateControls");
                    FcmSet(panel, t, "mUpdateControls", true);
                    for (int i = 0; i < 3; i++) ((FcmVoidFn)FcmFn(typeof(FcmVoidFn), panel, t, "FillInInfo"))();
                    int n = FcmMinutes(panel, false);
                    if (n == 0) throw new McpException("the panel was not filled in");
                    sFcmBug = n > 1;
                    sFcmWhat = n + " time(s)";
                    break;
                }
                case "careerarrows":
                {
                    object panel = FcmPanel();
                    Sims3.UI.WindowBase w = (Sims3.UI.WindowBase)FcmGet(panel, panel.GetType(), "mProgressDownArrow");
                    w.Visible = true;
                    ((FcmVoidFn)FcmFn(typeof(FcmVoidFn), panel, panel.GetType(), "ResetArrows"))();
                    sFcmBug = w.Visible;
                    w.Visible = false;
                    break;
                }
            }
        }

        static string FcmRead(int part, out bool bug)
        {
            string sw = kFcmSwitch[part];
            bug = sFcmBug;
            if (sw == "careerminutestack") return "the panel was filled in three times and listens to each game minute " + sFcmWhat + "; it piles up " + bug;
            return "the arrows were reset; the one that points down is still there " + bug;
        }

        static void FcmUndo()
        {
            if (sFcmWas != null)
            {
                object panel = FcmPanel();
                FcmMinutes(panel, true);
                FcmSet(panel, panel.GetType(), "mUpdateControls", sFcmWas);
            }
            if (sFcmJob1865 && Sim.ActiveActor != null && Sim.ActiveActor.Occupation != null) Sim.ActiveActor.Occupation.LeaveJob(Sims3.Gameplay.Careers.Career.LeaveJobReason.kDebug);
            sFcmWas = null; sFcmJob1865 = false; sFcmWhat = null; sFcmBug = false;
            sFcmSet = false; sFcmBase = null;
        }
    }
}

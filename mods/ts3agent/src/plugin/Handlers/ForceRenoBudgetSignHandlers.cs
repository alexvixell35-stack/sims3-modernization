using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // renobudgetsign_force (docs/2580 forced repro): {op: "run"} = setup, trigger and read in one command; or one of
    // {op: "setup"|"trigger"|"read"}. designerfunds (docs/2047, on by default) corrects the same method, so it must be off.
    //   setup: a test-only InteriorDesigner.Renovation (EA's private constructor; no gig, not registered anywhere) with
    //          mSim = the selected Sim (only its FamilyFunds is read) and mBalance = 1000 budget left.
    //   trigger: EA's CouldChangeBalance(-(1000 + funds)) by reflection: an item the budget plus the family funds just cover.
    //   read: BROKEN = false (EA greys it out: it tests funds + delta - balance), FIXED = true with the switch on; deltas.
    public static partial class Handlers
    {
        delegate bool FrbCouldFn(int delta);

        static void RegisterForceRenoBudgetSign() { Dispatcher.Register("renobudgetsign_force", ForceRenoBudgetSign); }

        static object sFrbReno;
        static int[] sFrbC0;
        static int sFrbFunds, sFrbDelta;
        static bool? sFrbAnswer;

        static object ForceRenoBudgetSign(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool? on = ModOn("renobudgetsign");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14490) throw new McpException("ts3fixes counters missing or too short (need slot 14490)");
            BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = typeof(InteriorDesigner.Renovation);
            string sw = "switch " + (on == true ? "on" : "off");
            Dictionary<string, object> r = new Dictionary<string, object>();
            bool run = op == "run";
            if (op == "setup" || run)
            {
                if (ModOn("designerfunds") == true) throw new McpException("designerfunds is on: it corrects CouldChangeBalance too and hides the case; turn it off first");
                Sim sim = PlumbBob.SelectedActor;
                if (sim == null) throw new McpException("no selected Sim");
                sFrbFunds = sim.FamilyFunds;
                if (sFrbFunds <= 0) throw new McpException("the selected Sim's household has no funds (needs > 0)");
                ConstructorInfo ctor = t.GetConstructor(inst, null, Type.EmptyTypes, null);
                FieldInfo fBal = t.GetField("mBalance", inst), fSim = t.GetField("mSim", inst);
                if (ctor == null || fBal == null || fSim == null) throw new McpException("Renovation() / mBalance / mSim not found");
                sFrbReno = ctor.Invoke(null);
                fBal.SetValue(sFrbReno, 1000);
                fSim.SetValue(sFrbReno, sim);
                sFrbDelta = -(1000 + sFrbFunds);
                sFrbC0 = (int[])c.Clone();
                sFrbAnswer = null;
                r["line"] = "renobudgetsign force setup (" + sw + "): budget left 1000, family funds " + sFrbFunds + ", item worth " + (-sFrbDelta);
                if (!run) return r;
            }
            if (sFrbReno == null || sFrbC0 == null) throw new McpException("run op setup first");
            if (op == "trigger" || run)
            {
                MethodInfo could = t.GetMethod("CouldChangeBalance", inst, null, new Type[] { typeof(int) }, null);
                if (could == null) throw new McpException("Renovation.CouldChangeBalance not found");
                sFrbAnswer = ((FrbCouldFn)Delegate.CreateDelegate(typeof(FrbCouldFn), sFrbReno, could))(sFrbDelta);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                r["line"] = "renobudgetsign force trigger (" + sw + "): CouldChangeBalance(" + sFrbDelta + ") = " + sFrbAnswer;
                if (!run) return r;
            }
            if (sFrbAnswer == null) throw new McpException("run op trigger first");
            int would = c[14490] - sFrbC0[14490], allowed = c[13600] - sFrbC0[13600], refused = c[13601] - sFrbC0[13601], err = c[13602] - sFrbC0[13602];
            string verdict = sFrbAnswer == false ? "BROKEN" : on == true && allowed > 0 ? "FIXED" : "NOBUG";
            r["line"] = "renobudgetsign force (" + sw + "): budget 1000 + funds " + sFrbFunds + " cover an item of " + (-sFrbDelta) + ", CouldChangeBalance = "
                + sFrbAnswer + "; deltas would 14490=" + would + ", fixed 13600=" + allowed + ", fixed refused 13601=" + refused + ", errors 13602=" + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = allowed; r["errors"] = err; r["verdict"] = verdict;
            return r;
        }
    }
}

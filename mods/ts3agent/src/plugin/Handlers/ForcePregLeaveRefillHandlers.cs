using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;

namespace Ts3Agent
{
    // pregleaverefill_force (docs/2621 forced repro): {op: "setup"|"trigger"|"read"}.
    //   setup: a non-household adult woman with a job (the first found, then the same one by SimDescriptionId) is made visibly
    //          pregnant at hour 24 (EA's Pregnancy.Start, then mHourOfPregnancy / IsVisuallyPregnant by reflection, as
    //          ShowPregnancy leaves them), and her paid leave is set to 1 day running (mDaysOff 1, mUnpaidDaysOff 0).
    //   trigger: EA's own Pregnancy.Continue(mom, false), the call Sim.OnCreation makes on every re-instantiation.
    //   read: paid days off after; BROKEN = EA refilled it (> 1), FIXED = still 1 with the switch on; counter deltas since setup.
    // Test only: the pregnancy stays (the load is not saved).
    public static partial class Handlers
    {
        static void RegisterForcePregLeaveRefill() { Dispatcher.Register("pregleaverefill_force", ForcePregLeaveRefill); }

        delegate void FplBoolFn(bool value);  // EA's private IsVisuallyPregnant setter called like EA's ShowPregnancy calls it
        static ulong sFplMom;
        static int[] sFplC0;
        static int sFplBefore = -1, sFplAfter = -1;
        const BindingFlags kFplInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FplCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static Sim FplMom()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                SimDescription d = s.SimDescription;
                if (sFplMom != 0) { if (d.SimDescriptionId == sFplMom) return s; continue; }
                if (!d.IsHuman || !d.IsFemale || !d.YoungAdultOrAdult || d.Household == null || d.Household.IsActive) continue;
                if (s.CareerManager == null || s.CareerManager.Occupation == null) continue;
                if (d.Pregnancy != null && !d.IsVisuallyPregnant) continue;
                if (d.AgingState != null && d.AgingState.IsAgingInProgress()) continue;
                if (d.Pregnancy == null && !d.Household.IsTouristHousehold && s.LotHome == null) continue;
                return s;
            }
            return null;
        }

        static SimDescription FplDad()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.IsMale
                    && s.SimDescription.YoungAdultOrAdult) return s.SimDescription;
            return null;
        }

        static object ForcePregLeaveRefill(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            bool? on = ModOn("pregleaverefill");
            int[] c = FplCounters();
            if (c == null || c.Length <= 14450) throw new McpException("ts3fixes counters missing or too short (need slot 14450)");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                Sim mom = FplMom();
                if (mom == null) throw new McpException("no adult woman with a job outside the active household (or the chosen one is gone)");
                SimDescription d = mom.SimDescription;
                if (d.Pregnancy == null)
                {
                    SimDescription dad = FplDad();
                    if (dad == null) throw new McpException("no adult man to be the father");
                    if (!Pregnancy.Start(mom, dad) || d.Pregnancy == null) throw new McpException("Pregnancy.Start refused " + d.FullName);
                }
                FieldInfo fHour = typeof(Pregnancy).GetField("mHourOfPregnancy", kFplInst);
                if (fHour == null) throw new McpException("Pregnancy.mHourOfPregnancy not found");
                if ((int)fHour.GetValue(d.Pregnancy) < 24) fHour.SetValue(d.Pregnancy, 24);
                PropertyInfo pVis = typeof(SimDescription).GetProperty("IsVisuallyPregnant", kFplInst);
                MethodInfo setVis = pVis == null ? null : pVis.GetSetMethod(true);
                if (setVis == null) throw new McpException("SimDescription.IsVisuallyPregnant setter not found");
                ((FplBoolFn)Delegate.CreateDelegate(typeof(FplBoolFn), d, setVis))(true);  // bind-ok: private non-virtual setter of SimDescription; MethodInfo.Invoke on the swapped body (doorgen hooks it) throws TargetException
                Occupation occ = mom.CareerManager.Occupation;
                FieldInfo fDays = typeof(Occupation).GetField("mDaysOff", kFplInst), fUnpaid = typeof(Occupation).GetField("mUnpaidDaysOff", kFplInst);
                if (fDays == null || fUnpaid == null) throw new McpException("Occupation.mDaysOff / mUnpaidDaysOff not found");
                fDays.SetValue(occ, 1);
                fUnpaid.SetValue(occ, 0);
                if (!d.IsVisuallyPregnant || occ.PaidDaysOff != 1) throw new McpException("setup did not take: visibly pregnant " + d.IsVisuallyPregnant + ", paid days off " + occ.PaidDaysOff);
                sFplMom = d.SimDescriptionId;
                sFplC0 = (int[])c.Clone();
                sFplBefore = occ.PaidDaysOff; sFplAfter = -1;
                r["line"] = "pregleaverefill force setup (switch " + (on == true ? "on" : "off") + "): " + d.FullName + " (" + occ.GetType().Name
                    + ") visibly pregnant, paid days off " + sFplBefore;
                return r;
            }
            if (sFplC0 == null) throw new McpException("run op setup first");
            Sim m = FplMom();
            if (m == null || m.SimDescription.Pregnancy == null || m.CareerManager == null || m.CareerManager.Occupation == null)
                throw new McpException("the forced mother is gone, no longer pregnant or lost her job");
            if (op == "trigger")
            {
                m.SimDescription.Pregnancy.Continue(m, false);
                sFplAfter = m.CareerManager.Occupation.PaidDaysOff;
                r["line"] = "pregleaverefill force trigger (switch " + (on == true ? "on" : "off") + "): Pregnancy.Continue ran, paid days off " + sFplBefore + " -> " + sFplAfter;
                return r;
            }
            if (sFplAfter < 0) throw new McpException("run op trigger first");
            int would = c[14450] - sFplC0[14450], skipped = c[13810] - sFplC0[13810], through = c[13811] - sFplC0[13811], err = c[13812] - sFplC0[13812];
            string verdict = sFplAfter > sFplBefore ? "BROKEN" : on == true && sFplAfter == sFplBefore && skipped > 0 ? "FIXED" : "NOBUG";
            r["line"] = "pregleaverefill force (switch " + (on == true ? "on" : "off") + "): " + m.SimDescription.FullName + " paid days off " + sFplBefore + " -> " + sFplAfter
                + " after Pregnancy.Continue; deltas would 14450=" + would + ", fixed 13810=" + skipped + ", let through 13811=" + through + ", errors 13812=" + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = skipped; r["errors"] = err; r["verdict"] = verdict;
            return r;
        }
    }
}

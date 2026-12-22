using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // ptopayevent_force (repro ptopayevent-force, docs/2812): EA's paid-time-off pay (Occupation.PayPto) and pension
    // (Occupation.RetirementAlarmCallback) send GotPaidEvent twice: once in PayOwnerSim, once more themselves.
    //   {op: "setup"}   picks an NPC with a Career and a household whose paid day off is worth more than 0.
    //   {op: "trigger"} listens on kGotPaid for that Sim, marks a paid day off (mPaySimForTimeOff, as UpdateDaysOff does)
    //                   and calls EA's PayPto, then calls EA's RetirementAlarmCallback on the same career (the pension
    //                   path; an NPC gets no notice), counts the events per call, gives the money back and restores
    //                   mCalledInSick. The counters are taken right before.
    //   {op: "read"}    line "ptopayevent force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = 2 events per call (would up); FIXED = 1 per call (fixed up).
    public static partial class Handlers
    {
        static void RegisterForcePtoPayEvent() { Dispatcher.Register("ptopayevent_force", ForcePtoPayEvent); }

        static Sim sPpfSim;
        static int sPpfPto = -1, sPpfPension = -1, sPpfPtoPay, sPpfPensionPay;
        static int[] sPpfBase, sPpfAfter;
        const int kPpfWould = 30220, kPpfFixed = 30221, kPpfErr = 30222;
        const BindingFlags kPpfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] PpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool PpfOk(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || s.SimDescription.Household == null) return false;
            Career c = s.SimDescription.Occupation as Career;
            return c != null && c.CurLevel != null && c.PayPerHourOrStipend * c.DayLength >= 1f;
        }

        static object ForcePtoPayEvent(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                if (!PpfOk(sPpfSim))
                {
                    sPpfSim = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())  // NPCs only: EA's pension notice reads RetiredCareer for a selectable Sim
                    {
                        if (!PpfOk(s) || s.IsSelectable || s.Household == Household.ActiveHousehold) continue;
                        sPpfSim = s; break;
                    }
                }
                if (sPpfSim == null) throw new McpException("ptopayevent_force: no NPC with a paying Career and a household in the world");
                sPpfBase = (int[])PpfCounters().Clone();
                sPpfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sPpfSim.FullName; r["career"] = sPpfSim.SimDescription.Occupation.GetType().Name; r["selectable"] = sPpfSim.IsSelectable;
                return r;
            }
            if (sPpfSim == null || sPpfBase == null) throw new McpException("ptopayevent_force: run op setup first");
            if (op == "trigger")
            {
                if (!PpfOk(sPpfSim)) throw new McpException("ptopayevent_force: the setup no longer holds (run op setup again)");
                Career c = (Career)sPpfSim.SimDescription.Occupation;
                SimDescription d = sPpfSim.SimDescription;
                FieldInfo pay = typeof(Occupation).GetField("mPaySimForTimeOff", kPpfAll), sick = typeof(Occupation).GetField("mCalledInSick", kPpfAll);
                MethodInfo pto = typeof(Occupation).GetMethod("PayPto", kPpfAll), pension = typeof(Occupation).GetMethod("RetirementAlarmCallback", kPpfAll);
                if (pay == null || sick == null || pto == null || pension == null) throw new McpException("ptopayevent_force: an Occupation member is missing");
                int count = 0;
                Sim who = sPpfSim;
                EventListener l = EventTracker.AddListener(EventTypeId.kGotPaid, delegate (Event e) { if (e is GotPaidEvent && e.Actor == who) count++; return ListenerAction.Keep; });
                object wasSick = sick.GetValue(c);
                int funds = d.FamilyFunds;
                sPpfBase = (int[])PpfCounters().Clone();  // deltas of these synchronous calls only
                try
                {
                    pay.SetValue(c, true);
                    ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), c, pto))();  // bind-ok: concrete; hooked, so Invoke would throw
                    sPpfPto = count;
                    count = 0;
                    ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), c, pension))();  // bind-ok: concrete; hooked, so Invoke would throw
                    sPpfPension = count;
                }
                finally
                {
                    sPpfAfter = (int[])PpfCounters().Clone();
                    EventTracker.RemoveListener(l);
                    pay.SetValue(c, false);
                    sick.SetValue(c, wasSick);
                    int paid = d.FamilyFunds - funds;
                    if (paid != 0) d.ModifyFunds(-paid);  // the test pays nothing in the end
                }
                sPpfPtoPay = (int)(c.PayPerHourOrStipend * c.DayLength);
                sPpfPensionPay = c.PensionAmount();
                Dictionary<string, object> t = Util.Obj();
                t["pto_events"] = sPpfPto; t["pension_events"] = sPpfPension; t["pto_pay"] = sPpfPtoPay; t["pension_pay"] = sPpfPensionPay;
                return t;
            }
            if (op != "read") throw new McpException("ptopayevent_force: op setup|trigger|read");
            if (sPpfAfter == null) throw new McpException("ptopayevent_force: run op trigger before read");
            int would = sPpfAfter[kPpfWould] - sPpfBase[kPpfWould], fix = sPpfAfter[kPpfFixed] - sPpfBase[kPpfFixed], err = sPpfAfter[kPpfErr] - sPpfBase[kPpfErr];
            bool? on = ModOn("ptopayevent");
            string verdict = err > 0 ? "NOBUG" : sPpfPto == 2 && sPpfPension == 2 && would == 2 && fix == 0 ? "BROKEN" : sPpfPto == 1 && sPpfPension == 1 && fix == 2 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "ptopayevent force (switch " + (on == true ? "on" : "off") + "): " + sPpfSim.FullName + " (" + sPpfSim.SimDescription.Occupation.GetType().Name
                + "): paid day off " + sPpfPtoPay + " sent " + sPpfPto + " GotPaidEvent, pension " + sPpfPensionPay + " sent " + sPpfPension
                + "; doubled kept " + would + ", dropped " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30220"] = would; res["fixed_30221"] = fix; res["errors_30222"] = err;
            return res;
        }
    }
}

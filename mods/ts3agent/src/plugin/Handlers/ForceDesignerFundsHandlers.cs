using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // designerfunds_force (repro designerfunds-force, docs/2047): an Interior Designer renovation over budget. ChangeBalance has
    // already taken the overspend from the family funds (mDebitToFamilyFunds = mBalance < 0), and EA's AvailableFunds returns
    // mBalance + FamilyFunds, so the overspend is subtracted twice.
    //   {op: "setup"}   a Renovation made with EA's own private constructor (no job state, nothing registered), worker = an NPC Sim
    //                   with a household; mBalance and mDebitToFamilyFunds set to -500, the state ChangeBalance leaves after
    //                   spending 1500 of a 1000 budget (the family funds are not touched here). Remembers the counters.
    //   {op: "trigger"} reads EA's Renovation.AvailableFunds once (the buy-mode money readout).
    //   {op: "read"}    line "designerfunds force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas.
    //                   BROKEN = the readout is family funds - 500 (overspend counted twice, would up); FIXED = family funds (fixed up).
    public static partial class Handlers
    {
        static void RegisterForceDesignerFunds() { Dispatcher.Register("designerfunds_force", ForceDesignerFunds); }

        static InteriorDesigner.Renovation sDffReno;
        static Sim sDffSim;
        static int sDffFunds, sDffOut;
        static int[] sDffBase, sDffAfter;
        const int kDffWould = 23400, kDffFixed = 23401, kDffLock = 23402, kDffErr = 23403, kDffOver = 500;

        static int[] DffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDffErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceDesignerFunds(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                FieldInfo over = typeof(InteriorDesigner).GetField("kAllowPlayerToUseFamilyFundsToGoOverBudget", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (over == null || !(bool)over.GetValue(null)) throw new McpException("designerfunds_force: kAllowPlayerToUseFamilyFundsToGoOverBudget missing or off (EA's off branch has no bug)");
                FieldInfo fSim = typeof(InteriorDesigner.Renovation).GetField("mSim", inst);
                FieldInfo fBal = typeof(InteriorDesigner.Renovation).GetField("mBalance", inst);
                FieldInfo fDeb = typeof(InteriorDesigner.Renovation).GetField("mDebitToFamilyFunds", inst);
                if (fSim == null || fBal == null || fDeb == null) throw new McpException("designerfunds_force: Renovation fields mSim / mBalance / mDebitToFamilyFunds not found");
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || s.Household == null || s.Household == Household.ActiveHousehold) continue;
                    if (s.FamilyFunds >= kDffOver) { pick = s; break; }
                }
                if (pick == null) throw new McpException("designerfunds_force: no NPC Sim with a household and at least 500 family funds");
                InteriorDesigner.Renovation r = Activator.CreateInstance(typeof(InteriorDesigner.Renovation), true) as InteriorDesigner.Renovation;
                if (r == null) throw new McpException("designerfunds_force: EA's Renovation constructor gave nothing");
                fSim.SetValue(r, pick);
                fBal.SetValue(r, -kDffOver);
                fDeb.SetValue(r, -kDffOver);
                sDffReno = r; sDffSim = pick; sDffFunds = pick.FamilyFunds;
                sDffBase = (int[])DffCounters().Clone();
                sDffAfter = null;
                Dictionary<string, object> res0 = Util.Obj();
                res0["worker"] = pick.FullName; res0["family_funds"] = sDffFunds;
                return res0;
            }
            if (sDffReno == null || sDffBase == null) throw new McpException("designerfunds_force: run op setup first");
            if (op == "trigger")
            {
                sDffBase = (int[])DffCounters().Clone();
                sDffFunds = sDffSim.FamilyFunds;
                sDffOut = sDffReno.AvailableFunds;
                sDffAfter = (int[])DffCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["available"] = sDffOut; t["family_funds"] = sDffFunds;
                return t;
            }
            if (op != "read") throw new McpException("designerfunds_force: op setup|trigger|read");
            if (sDffAfter == null) throw new McpException("designerfunds_force: run op trigger before read");
            int[] c = sDffAfter;
            int would = c[kDffWould] - sDffBase[kDffWould], fixedN = c[kDffFixed] - sDffBase[kDffFixed], err = c[kDffErr] - sDffBase[kDffErr];
            bool? on = ModOn("designerfunds");
            string verdict = err > 0 ? "NOBUG" : sDffOut == sDffFunds - kDffOver && would > 0 && fixedN == 0 ? "BROKEN"
                : sDffOut == sDffFunds && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "designerfunds force (switch " + (on == true ? "on" : "off") + "): renovation 500 over budget (already debited 500), family funds "
                + sDffFunds + ", AvailableFunds " + sDffOut + " (EA counts the debit twice: " + (sDffFunds - kDffOver) + ", once: " + sDffFunds
                + "); EA's readout kept " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_23400"] = would; res["fixed_23401"] = fixedN; res["errors_23403"] = err;
            return res;
        }
    }
}

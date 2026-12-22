using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of bartendinghourlypay (EpBatch2Logic.cs, docs/587 EP2 section 7.2) and of its NRaas Overwatch stand-down (#1015).
    // Counters 3902 fixed (wage paid), 3903 would (unpaid, switch off, nobody else pays), 3904 errors.
    //   bartendinghourlypay_force {op: "setup"}    a selectable young adult or older of the active household (Bartending
    //                                               skill added when missing) and a lot whose venue has EA bar data with an
    //                                               hourly pay; household funds and counters are taken.
    //                             {op: "trigger", hours?: 2, ignoreOverwatch?: false}
    //                                               EA's Bartending.OnStopBartending(lot, now - hours): the end of a bartending
    //                                               shift as StopTending calls it (hours x HourlyPay into the totals, the
    //                                               kMadeMoneyBartending event NRaas Overwatch pays from, the notice); the
    //                                               fix's hook runs around it. ignoreOverwatch: for this one call the fix's
    //                                               cached Overwatch lookup says "not loaded" (what the fix did before #1015).
    //                             {op: "read"}     "bartendinghourlypay force (switch off|on): <facts>; would n, fixed n,
    //                                               errors n; verdict: BROKEN|FIXED|NOBUG", from the funds change:
    //                                               no Overwatch: BROKEN = the wage is not paid (would up), FIXED = paid once
    //                                               (fixed up). Overwatch paying: BROKEN = the wage is paid twice (the fix paid
    //                                               on top, fixed up: ignoreOverwatch), FIXED = paid once (Overwatch's) and
    //                                               the fix stood down (fixed and would 0).
    public static partial class Handlers
    {
        static void RegisterForceBartendingPay()
        {
            Dispatcher.Register("bartendinghourlypay_force", ForceBartendingPay);
        }

        static Sim sBhfSim;
        static Lot sBhfLot;
        static int sBhfPay, sBhfFunds0, sBhfFunds1, sBhfWage;
        static int[] sBhfBase, sBhfAfter;
        static bool sBhfOw, sBhfIgnored;

        static int[] BhfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 3904) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo BhfOwField()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                FieldInfo f = t.GetField("sBhOverwatch", BindingFlags.Static | BindingFlags.NonPublic);
                if (f != null) return f;
            }
            throw new McpException("bartendinghourlypay_force: Ts3Fixes.Fixes.sBhOverwatch not found (an older ts3fixes)");
        }

        static bool BhfOverwatchLoaded()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == "NRaasOverwatch" && asm.GetType("NRaas.OverwatchSpace.Loadup.BarMoonlightingListener", false) != null) return true;
            return false;
        }

        static object ForceBartendingPay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Household act = Household.ActiveHousehold;
                if (act == null) throw new McpException("bartendinghourlypay_force: no active household");
                Sim sim = null;
                foreach (Sim s in act.Sims)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove) { sim = s; break; }
                if (sim == null) throw new McpException("bartendinghourlypay_force: no selectable young adult or older in the active household");
                Lot lot = null;
                int pay = 0;
                foreach (Lot l in LotManager.AllLots)
                {
                    Bartending.BarData d;
                    if (l == null || !Bartending.TryGetBarData(l.GetMetaAutonomyType, out d) || d == null || d.HourlyPay <= 0) continue;
                    lot = l; pay = d.HourlyPay;
                    break;
                }
                if (lot == null) throw new McpException("bartendinghourlypay_force: no lot whose venue has EA bar data with an hourly pay (needs Late Night bars)");
                SimDescription sd = sim.SimDescription;
                if (sd.SkillManager.GetSkill<Bartending>(SkillNames.Bartending) == null) sd.SkillManager.AddElement(SkillNames.Bartending);
                if (sd.SkillManager.GetSkill<Bartending>(SkillNames.Bartending) == null) throw new McpException("bartendinghourlypay_force: the Sim did not take the Bartending skill");
                sBhfSim = sim; sBhfLot = lot; sBhfPay = pay; sBhfAfter = null;
                sBhfBase = (int[])BhfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["lot"] = lot.Name; r["hourly_pay"] = pay; r["funds"] = act.FamilyFunds; r["overwatch_loaded"] = BhfOverwatchLoaded();
                return r;
            }
            if (sBhfSim == null || sBhfBase == null) throw new McpException("bartendinghourlypay_force: run op setup first");
            if (op == "trigger")
            {
                if (sBhfSim.HasBeenDestroyed || sBhfSim.Household == null) throw new McpException("bartendinghourlypay_force: the Sim left; run op setup again");
                Bartending b = sBhfSim.SimDescription.SkillManager.GetSkill<Bartending>(SkillNames.Bartending);
                if (b == null) throw new McpException("bartendinghourlypay_force: the Sim lost the Bartending skill");
                float hours = (float)a.Double("hours", 2);
                sBhfIgnored = a.Bool("ignoreOverwatch", false);
                FieldInfo ow = sBhfIgnored ? BhfOwField() : null;
                object ow0 = ow == null ? null : ow.GetValue(null);
                int made0 = b.AmountOfMoneyMadeBartending;
                sBhfFunds0 = sBhfSim.Household.FamilyFunds;
                sBhfBase = (int[])BhfCounters().Clone();
                try
                {
                    if (ow != null) ow.SetValue(null, 0);  // the fix's cached lookup: "Overwatch not loaded" for this call
                    b.OnStopBartending(sBhfLot, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, hours));
                }
                finally { if (ow != null) ow.SetValue(null, ow0); }
                sBhfAfter = (int[])BhfCounters().Clone();
                sBhfFunds1 = sBhfSim.Household.FamilyFunds;
                sBhfWage = b.AmountOfMoneyMadeBartending - made0;
                sBhfOw = BhfOverwatchLoaded();
                Dictionary<string, object> t = Util.Obj();
                t["wage"] = sBhfWage; t["funds_change"] = sBhfFunds1 - sBhfFunds0; t["overwatch_loaded"] = sBhfOw; t["ignore_overwatch"] = sBhfIgnored;
                return t;
            }
            if (op != "read") throw new McpException("bartendinghourlypay_force: op setup|trigger|read");
            if (sBhfAfter == null) throw new McpException("bartendinghourlypay_force: run op trigger before read");
            int would = sBhfAfter[3903] - sBhfBase[3903], fix = sBhfAfter[3902] - sBhfBase[3902], err = sBhfAfter[3904] - sBhfBase[3904];
            int got = sBhfFunds1 - sBhfFunds0, w = sBhfWage;
            string verdict;
            if (err > 0 || w <= 0) verdict = "NOBUG";
            else if (sBhfOw) verdict = got == 2 * w && fix > 0 ? "BROKEN" : got == w && fix == 0 && would == 0 ? "FIXED" : "NOBUG";
            else verdict = got == 0 && would > 0 && fix == 0 ? "BROKEN" : got == w && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            bool? on = ModOn("bartendinghourlypay");
            Dictionary<string, object> r2 = Util.Obj();
            r2["line"] = "bartendinghourlypay force (switch " + (on == true ? "on" : "off") + "): " + sBhfSim.FullName + " ends a shift at " + sBhfLot.Name
                + " (hourly pay " + sBhfPay + "): wage " + w + ", household funds " + sBhfFunds0 + " -> " + sBhfFunds1 + " (+" + got + "); NRaas Overwatch loaded "
                + sBhfOw + (sBhfIgnored ? ", the fix's Overwatch lookup forced off" : "") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            r2["would_3903"] = would; r2["fixed_3902"] = fix; r2["errors_3904"] = err; r2["paid_times"] = w > 0 ? got / (double)w : 0;
            return r2;
        }
    }
}

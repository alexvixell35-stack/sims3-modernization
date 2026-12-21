using System;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // renobudgetsign (tuning kRenoBudgetSign, ON by default: restores EA's intended behavior; docs/2580). EA bug fix
    // [verified, decompiled InteriorDesigner.Renovation]: CouldChangeBalance(delta), which FireModelUpdated uses to reserve
    // (grey out) family-inventory items the renovation budget cannot take, tests the over-budget case as
    // FamilyFunds + (delta - mBalance) >= 0. Everywhere else the class adds the balance: AvailableFunds and the build/buy
    // funds query return mBalance + FamilyFunds, and ChangeBalance charges the family the overrun mBalance + delta. With
    // budget left B and an owned item worth V > B, EA needs funds >= V + B instead of V - B, so items the household can cover
    // stay greyed out; with the budget already overspent the test lets through items AvailableFunds does not cover.
    // Fix: EA's own sum, mBalance + FamilyFunds + delta >= 0 (RenoBudgetSignCore.Could). Reads EA's values at use, no
    // tuning value changes; the kAllowPlayerToUseFamilyFundsToGoOverBudget gate stays. Money UI of the Architect active career
    // only, every household. The hook goes in only when the switch is on at load.
    // Counters [13600] items let through that EA greyed out, [13601] items greyed out that EA let through, [13602] errors,
    // [14490] would: switch off, EA's answer differs from the fixed one (EA's answer returned).
    public static partial class Fixes
    {
        const int kRbsAllowed = 13600, kRbsRefused = 13601, kRbsErrors = 13602, kRbsWould = 14490;
        static readonly FieldInfo sRbsBalance = typeof(InteriorDesigner.Renovation).GetField("mBalance", kInstAll);
        static readonly FieldInfo sRbsSim = typeof(InteriorDesigner.Renovation).GetField("mSim", kInstAll);
        static readonly FieldInfo sRbsAllow = typeof(InteriorDesigner).GetField("kAllowPlayerToUseFamilyFundsToGoOverBudget", kStaticAll);

        static void ApplyRenoBudgetSign()
        {
            if (!ShortcutOn("renobudgetsign")) return;
            Patch(typeof(InteriorDesigner.Renovation), "CouldChangeBalance", typeof(RbsHook), "CouldHook", "CouldOrig");
        }

        // Agent check: hooks, switch, the rows of the rule, counters.
        public static string RenoBudgetSignCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "renobudgetsign result (switch " + (ShortcutOn("renobudgetsign") ? "on" : "off") + "): would 14490=" + c[kRbsWould]
                    + ", fixed 13600=" + c[kRbsAllowed] + ", errors 13602=" + c[kRbsErrors] + ", fixed refused 13601=" + c[kRbsRefused];
                DiagLine(line);
                return line;
            }
            bool rows = !RenoBudgetSignCore.EaCould(1000, -1500, 2000, true) && RenoBudgetSignCore.Could(1000, -1500, 2000, true)
                && RenoBudgetSignCore.EaCould(-200, -100, 0, true) && !RenoBudgetSignCore.Could(-200, -100, 0, true);
            return "renobudgetsign " + what + ": hooks=" + EpSwapCount(typeof(RbsHook)) + "/1 switch=" + (ShortcutOn("renobudgetsign") ? 1 : 0)
                + " fields=" + (sRbsBalance != null && sRbsSim != null && sRbsAllow != null ? 1 : 0) + " rows=" + rows
                + " allowed=" + c[kRbsAllowed] + " refused=" + c[kRbsRefused] + " errors=" + c[kRbsErrors] + " would=" + c[kRbsWould];
        }

        // Swapped onto InteriorDesigner.Renovation.CouldChangeBalance: `this` is EA's renovation.
        public class RbsHook
        {
            public bool CouldHook(int delta)
            {
                bool ea = CouldOrig(delta);
                // Read-only detection (two field reads) runs with the switch off too: the forced repro's off arm counts would.
                try
                {
                    int balance = (int)sRbsBalance.GetValue(this);
                    Sim sim = sRbsSim.GetValue(this) as Sim;
                    if (sim == null) return ea;
                    bool fixedResult = RenoBudgetSignCore.Could(balance, delta, sim.FamilyFunds, (bool)sRbsAllow.GetValue(null));
                    if (fixedResult == ea) return ea;
                    if (!ShortcutOn("renobudgetsign")) { PatchCounters()[kRbsWould]++; return ea; }
                    PatchCounters()[fixedResult ? kRbsAllowed : kRbsRefused]++;
                    return fixedResult;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRbsErrors]++; }
                return ea;
            }
            public bool CouldOrig(int delta) { return false; } // receives InteriorDesigner.Renovation.CouldChangeBalance
        }
    }
}

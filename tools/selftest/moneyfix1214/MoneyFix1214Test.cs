using System;
using Ts3Fixes;

// Offline checks of MoneyFix1214Core (mods/ts3fixes/src/MoneyFix1214.cs, docs/2047). The mutant rows are EA's own
// formulas: each one must give the broken number the fix is there to change. Change() is EA's
// InteriorDesigner.Renovation.ChangeBalance with kAllowPlayerToUseFamilyFundsToGoOverBudget = True (shipped).
static class MoneyFix1214Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's ChangeBalance: an overspend is taken from the family funds at once and recorded in debit
    static void Change(ref int b, ref int d, ref int ff, int delta)
    {
        if (b + delta < 0) { int num = b + delta; ff += num - d; d = num; }
        else if (d != 0) { ff += 0 - d; d = 0; }
        b += delta;
    }

    static int EaAvailable(int b, int ff) { return b + ff; }  // AvailableFunds / World_FamilyFundsQueryAvailableEventHandler
    static bool EaCould(int b, int ff, int delta) { return b + delta >= 0 || ff + (delta - b) >= 0; }  // CouldChangeBalance

    // does EA's ChangeBalance(delta) leave the family funds >= 0?
    static bool Affordable(int b, int d, int ff, int delta) { Change(ref b, ref d, ref ff, delta); return ff >= 0; }

    static int Main()
    {
        // the report's example: budget 1000, family 5000, spend 1500
        int b = 1000, d = 0, ff = 5000;
        Change(ref b, ref d, ref ff, -1500);
        Check(b == -500 && d == -500 && ff == 4500, "example: EA's ChangeBalance leaves balance -500, debit -500, family 4500");
        Check(EaAvailable(b, ff) == 4000, "mutant (EA): available 4000");
        Check(MoneyFix1214Core.Available(b, d, ff) == 4500, "fix: available 4500");
        Check(Affordable(b, d, ff, -4500) && !Affordable(b, d, ff, -4501), "fix: 4500 is what the family can still pay");

        // under budget: balance 1000, spend 1500 needs 500 of family funds
        Check(MoneyFix1214Core.CouldChange(1000, 0, 500, -1500) && !MoneyFix1214Core.CouldChange(1000, 0, 499, -1500), "fix: under budget needs family >= 500");
        Check(!EaCould(1000, 500, -1500) && !EaCould(1000, 2499, -1500) && EaCould(1000, 2500, -1500), "mutant (EA): under budget needs family >= 2500");
        Check(Affordable(1000, 0, 500, -1500) && !Affordable(1000, 0, 499, -1500), "ChangeBalance: 500 covers it, 499 does not");

        // over budget: balance -500 (debit -500), family 50, spend 100 more: the family cannot pay
        Check(!MoneyFix1214Core.CouldChange(-500, -500, 50, -100) && MoneyFix1214Core.CouldChange(-500, -500, 100, -100), "fix: over budget needs family >= 100");
        Check(EaCould(-500, 50, -100), "mutant (EA): over budget allows it with family 50");
        Check(!Affordable(-500, -500, 50, -100), "ChangeBalance: family 50 goes negative");

        // within budget: EA's first branch, true whatever the family has
        Check(MoneyFix1214Core.CouldChange(1000, 0, 0, -1000) && MoneyFix1214Core.CouldChange(-500, -500, 0, 600), "budget covers it / a refund: true");
        Check(MoneyFix1214Core.Available(1000, 0, 5000) == EaAvailable(1000, 5000), "no overspend: EA's sum");

        // every state EA's ChangeBalance reaches from budgets 0 / 1000 / 2500 and family 0 / 300 / 5000, two steps of
        // -6000 .. +3000 (step 250): Available is the most the family can pay, CouldChange is exactly "ChangeBalance
        // leaves the family >= 0"; EA's formulas miss both somewhere
        int[] budgets = { 0, 1000, 2500 }, funds = { 0, 300, 5000 };
        bool availOk = true, couldOk = true, eaAvailOk = true, eaCouldOk = true;
        int states = 0;
        foreach (int b0 in budgets)
            foreach (int f0 in funds)
                for (int s1 = -6000; s1 <= 3000; s1 += 250)
                {
                    int sb = b0, sd = 0, sf = f0;
                    if (!Affordable(sb, sd, sf, s1)) continue;  // the catalog refuses it: not reachable
                    Change(ref sb, ref sd, ref sf, s1);
                    states++;
                    int a = MoneyFix1214Core.Available(sb, sd, sf);
                    if (!Affordable(sb, sd, sf, -a) || Affordable(sb, sd, sf, -a - 1)) availOk = false;
                    if (!Affordable(sb, sd, sf, -EaAvailable(sb, sf)) || Affordable(sb, sd, sf, -EaAvailable(sb, sf) - 1)) eaAvailOk = false;
                    for (int s2 = -6000; s2 <= 3000; s2 += 250)
                    {
                        bool real = Affordable(sb, sd, sf, s2);
                        if (MoneyFix1214Core.CouldChange(sb, sd, sf, s2) != real) couldOk = false;
                        if (EaCould(sb, sf, s2) != real) eaCouldOk = false;
                    }
                }
        Check(states > 200, "reachable states enumerated (" + states + ")");
        Check(availOk, "fix: Available = the most the family can pay, every state");
        Check(couldOk, "fix: CouldChange = ChangeBalance leaves the family >= 0, every state and step");
        Check(!eaAvailOk, "mutant (EA): available wrong in some state");
        Check(!eaCouldOk, "mutant (EA): lock test wrong in some state");

        // no int overflow near the top of the funds
        Check(MoneyFix1214Core.Available(0, -10, int.MaxValue) == int.MaxValue, "Available clamps at int.MaxValue");
        Check(MoneyFix1214Core.CouldChange(-10, -10, int.MaxValue, -100) && !MoneyFix1214Core.CouldChange(int.MinValue + 1, int.MinValue + 1, 0, -100), "CouldChange: no wrap-around");

        Console.WriteLine("moneyfix1214: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}

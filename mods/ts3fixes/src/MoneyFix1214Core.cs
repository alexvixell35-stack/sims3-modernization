// mutant: ["overspend counted twice (EA)","(long)balance - debit + familyFunds","(long)balance + familyFunds"]
// mutant: ["no clamp at int.MaxValue","a > int.MaxValue ? int.MaxValue : (int)a","(int)a"]
// mutant: ["EA's change test","(long)familyFunds + balance + delta - debit >= 0","(long)familyFunds + delta - balance >= 0"]
// mutant: ["debit already taken ignored","+ balance + delta - debit >= 0","+ balance + delta >= 0"]
namespace Ts3Fixes
{
    // Game-independent rules of designerfunds (MoneyFix1214.cs, docs/2047). Self-check: tools/selftest/moneyfix1214.
    // balance = Renovation.mBalance (budget left, negative once over budget), debit = Renovation.mDebitToFamilyFunds (the
    // overspend ChangeBalance already took from the family funds: min(balance, 0), so <= 0).
    public static class MoneyFix1214Core
    {
        // What the renovation can still spend: the budget left (never below 0) plus the family funds. EA's
        // balance + familyFunds subtracts the overspend twice (once in balance, once in the funds).
        public static int Available(int balance, int debit, int familyFunds)
        {
            long a = (long)balance - debit + familyFunds;
            return a > int.MaxValue ? int.MaxValue : (int)a;
        }

        // Can the renovation take delta (a spend is < 0)? ChangeBalance then charges the family
        // min(balance + delta, 0) - debit, so the funds must cover it. EA tests familyFunds + delta - balance.
        public static bool CouldChange(int balance, int debit, int familyFunds, int delta)
        {
            return (long)balance + delta >= 0 || (long)familyFunds + balance + delta - debit >= 0;
        }
    }
}

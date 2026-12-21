namespace Ts3Fixes
{
    // Game-independent rule of renobudgetsign (RenoBudgetSign.cs, docs/2580). Self-check: tools/selftest/renobudgetsign.
    public static class RenoBudgetSignCore
    {
        // EA's InteriorDesigner.Renovation.CouldChangeBalance as shipped: the over-budget test uses delta - balance.
        public static bool EaCould(int balance, int delta, int funds, bool allowFamilyFunds)
        {
            if (balance + delta >= 0) return true;
            return allowFamilyFunds && funds + (delta - balance) >= 0;
        }

        // The same test with EA's own sum: the renovation's AvailableFunds (balance + family funds) covers the change.
        // mutant: ["sign error back","return allowFamilyFunds && funds + balance + delta >= 0;","return allowFamilyFunds && funds + (delta - balance) >= 0;"]
        public static bool Could(int balance, int delta, int funds, bool allowFamilyFunds)
        {
            if (balance + delta >= 0) return true;
            return allowFamilyFunds && funds + balance + delta >= 0;
        }
    }
}

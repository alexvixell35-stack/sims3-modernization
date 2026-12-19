namespace Ts3Fixes
{
    // Game-independent rule of hospitalexactcost (HospitalExactCost.cs, docs/2105). Self-check: tools/selftest/hospitalexactcost.
    public static class HospitalExactCostCore
    {
        // What a finished therapy / allergy shot / flu shot costs the Sim. kCharge = funds pay it, kBill = "not enough
        // Simoleons" notice and an unpaid bill, kFree = nothing (EA: the future world never bills).
        public const int kCharge = 0, kBill = 1, kFree = 2;
        // mutant: ["strict again","if (on ? funds >= cost : funds > cost) return kCharge;","if (funds > cost) return kCharge;"]
        // mutant: ["future billed","return futureWorld ? kFree : kBill;","return kBill;"]
        // on: the Tests' rule (only funds < cost is "can't afford"); off: EA's charge rule (funds > cost).
        public static int Decide(bool on, int funds, int cost, bool futureWorld)
        {
            if (on ? funds >= cost : funds > cost) return kCharge;
            return futureWorld ? kFree : kBill;
        }
    }
}

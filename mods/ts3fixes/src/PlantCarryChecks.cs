namespace Ts3Fixes
{
    // Harness checks of PlantCarry.cs (docs/8002). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CrystalcarryCheck(string what) { return PcrCheck("crystalcarry", what, kPcrCrystal); }
        public static object PlantcarryCheck(string what) { return PcrCheck("plantcarry", what, kPcrPlant); }
        public static object GardenskillcarryCheck(string what) { return PcrCheck("gardenskillcarry", what, kPcrSkill); }
        public static object StoreovenpayCheck(string what) { return PcrCheck("storeovenpay", what, kPcrOven); }
        public static object DishlinkCheck(string what) { return PcrCheck("dishlink", what, kPcrDish); }
        public static object SeedfootprintCheck(string what) { return PcrCheck("seedfootprint", what, kPcrFoot); }

        // would / fixed / errors are three slots in a row
        static object PcrCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = PcrPays(100, 50) && !PcrPays(40, 50) && !PcrPays(40, int.MinValue) && !PcrCharge((int)Sims3.Gameplay.Objects.Gardening.CrystalPlant.ChargeTypes.Neutral) && PcrCharge((int)Sims3.Gameplay.Objects.Gardening.CrystalPlant.ChargeTypes.Love) && !PcrCharge(99);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

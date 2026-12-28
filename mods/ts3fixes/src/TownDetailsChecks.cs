using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;

namespace Ts3Fixes
{
    // Harness checks of TownDetails.cs (docs/12569).
    public static partial class Fixes
    {
        static string TdResult(string sw, int slot, string what)
        {
            if (what != "result") return sw + " <result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }

        public static object VaulthistoryCheck(string what) { return TdResult("vaulthistory", kTdVault, what); }
        public static object PhotohomeCheck(string what) { return TdResult("photohome", kTdPhoto, what); }
        public static object ComboconvictCheck(string what) { return TdResult("comboconvict", kTdConvict, what); }

        // For the forced repro: the wait is over.
        public static bool ComboconvictRing(DrillHole hole) { return TdConvicts(hole); }
    }
}

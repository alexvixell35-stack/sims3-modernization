using System;

namespace Ts3Fixes
{
    // Harness check of FoosballTeams.cs (docs/6501). Read-only.
    public static partial class Fixes
    {
        public static object FoosballTeamsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("foosballteams");
            if (what == "result")
            {
                string line = "foosballteams result (switch " + (on ? "on" : "off") + "): would " + kFbtWould + "=" + c[kFbtWould] + ", fixed " + kFbtFixed + "=" + c[kFbtFixed] + ", errors " + kFbtErrors + "=" + c[kFbtErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "foosballteams <run|result>";
            bool rows = FbtNear(FbtChance(0.5f, 0.1f, 0.05f, 0.11f, 0, 0, 0), 0.5f) && FbtNear(FbtChance(0.5f, 0.1f, 0.05f, 0.11f, 1, 2, 1), 0.81f)
                && FbtNear(FbtChance(0.5f, 0.1f, 0.05f, 0.11f, -1, -2, -1), 0.19f)  // the mirror of the row above
                && FbtNear(FbtOverturn(0.5f, 0), 0f) && FbtNear(FbtOverturn(0.5f, 1), 0.5f) && FbtNear(FbtOverturn(0.5f, -2), 0.75f);
            return "foosballteams check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }

        static bool FbtNear(float a, float b) { return Math.Abs(a - b) < 0.001f; }
    }
}

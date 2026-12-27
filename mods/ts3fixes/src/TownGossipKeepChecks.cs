using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // Harness check of TownGossipKeep.cs (docs/12544). Read-only.
    public static partial class Fixes
    {
        // TowngossipkeepCheck run: the pure rows; result: one line "towngossipkeep result (switch on|off): would family N=, death N=,
        // fixed family N=, death N=, errors N=" (also to ts3native.log for the queue's logRequire)
        public static object TowngossipkeepCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("towngossipkeep") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "towngossipkeep result " + arm + ": would family " + kTgkWould + "=" + c[kTgkWould] + ", death " + (kTgkWould + 2) + "=" + c[kTgkWould + 2]
                    + ", fixed family " + (kTgkWould + 1) + "=" + c[kTgkWould + 1] + ", death " + (kTgkWould + 3) + "=" + c[kTgkWould + 3]
                    + ", errors " + (kTgkWould + 4) + "=" + c[kTgkWould + 4];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "towngossipkeep <run|result>";
            bool rows = TgkSilent(SimDescription.DeathType.Freeze, true) && TgkSilent(SimDescription.DeathType.Robot, true) && !TgkSilent(SimDescription.DeathType.Freeze, false)
                && !TgkSilent(SimDescription.DeathType.None, true) && !TgkSilent(SimDescription.DeathType.OldAge, true) && !TgkSilent(SimDescription.DeathType.MermaidDehydrated, true)
                && !TgkSilent(SimDescription.DeathType.PetOldAgeBad, true);
            return "towngossipkeep check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("towngossipkeep") ? "FIXED" : "BROKEN");
        }
    }
}

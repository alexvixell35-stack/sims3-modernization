using Sims3.Gameplay.CAS;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // relrelatives / kinnews harness checks (docs/12399). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static object KnwReport(string name, string what, bool rows, bool hooks, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "rows " + rows + ", hooks " + hooks + "; verdict: " + (rows && hooks ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object RelRelativesCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = RrlMissing(RelationshipCategory.kJustKnown, "x") && !RrlMissing(RelationshipCategory.kJustKnown, "") && !RrlMissing(RelationshipCategory.kJustKnown, null)
                && !RrlMissing(RelationshipCategory.kJustKnown | RelationshipCategory.kRelative, "x");
            return KnwReport("relrelatives", what, rows, sRrlSwaps == 1, "would 119571=" + c[kRrlWould] + ", fixed 119572=" + c[kRrlMarked] + ", errors 119573=" + c[kRrlErrors]);
        }

        public static object KinNewsCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = KnwDeathKey(SimDescription.DeathType.OldAge) == "SimDied:OldAge" && KnwDeathKey(SimDescription.DeathType.Shark) == null && KnwDeathKey(SimDescription.DeathType.None) == null
                && KnwMet(LongTermRelationshipTypes.Acquaintance) && !KnwMet(LongTermRelationshipTypes.Stranger) && !KnwMet(LongTermRelationshipTypes.Undefined);
            return KnwReport("kinnews", what, rows, sKnwSwaps == 4, "would 119581=" + c[kKnwWould] + ", fixed 119582=" + c[kKnwCalls] + ", errors 119583=" + c[kKnwErrors]);
        }
    }
}

namespace Ts3Fixes
{
    // Harness checks of SnAlchemy.cs (docs/6900). Read-only.
    public static partial class Fixes
    {
        public static object PotionResetCheck(string what) { return ApsCheck("potionreset", what, kApsReset); }
        public static object ElixirWhyCheck(string what) { return ApsCheck("elixirwhy", what, kApsWhy); }
        public static object SpikeCreditCheck(string what) { return ApsCheck("spikecredit", what, kApsSpike); }
        public static object AlchShareXpCheck(string what) { return ApsCheck("alchsharexp", what, kApsShare); }
        public static object CloneOppositeCheck(string what) { return ApsCheck("cloneopposite", what, kApsClone); }
        public static object MasterAlchBookCheck(string what) { return ApsCheck("masteralchbook", what, kApsMaster); }
        public static object AlchSpawnerFailCheck(string what) { return ApsCheck("alchspawnerfail", what, kApsSpawner); }
        public static object AlchCandleKeepCheck(string what) { return ApsCheck("alchcandlekeep", what, kApsCandle); }

        // would / fixed / errors are three slots in a row
        static object ApsCheck(string sw, string what, int would)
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
            bool rows = ApsFate(true, false, true) == 0 && ApsFate(false, true, false) == 0 && ApsFate(false, false, false) == 1 && ApsFate(false, false, true) == 2
                && ApsReadable("Too young") && !ApsReadable("") && !ApsReadable(null) && !ApsReadable("Gameplay/Excel/AlchemyRecipes/AlchemyRecipes:IsTooYoung")
                && ApsRest(300f, 300f) == 0f && ApsRest(300f, 150f) == 150f && ApsRest(100f, 200f) == 0f
                && ApsOthers(true, false) && !ApsOthers(true, true) && !ApsOthers(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

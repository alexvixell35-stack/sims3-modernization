namespace Ts3Fixes
{
    // Harness checks of VampSocial.cs (docs/6602). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AskToTurnSelfCheck(string what) { return VsoCheck("asktoturnself", what, kAtsWould); }
        public static object OccultLtwKeepCheck(string what) { return VsoCheck("occultltwkeep", what, kOlkWould); }
        public static object HuntValidPreyCheck(string what) { return VsoCheck("huntvalidprey", what, kHvpWould); }

        // would / fixed / errors are three slots in a row
        static object VsoCheck(string sw, string what, int would)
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
            OlkProgress a = new OlkProgress(), b = new OlkProgress();
            a.Drunk.Add(1); a.Drunk.Add(2); b.Drunk.Add(2); b.Drunk.Add(3); a.Wolves = 4; b.Wolves = 2;
            a.Join(b);
            bool rows = a.Drunk.Count == 3 && a.Turned.Count == 0 && a.Wolves == 4 && a.Any && !new OlkProgress().Any;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

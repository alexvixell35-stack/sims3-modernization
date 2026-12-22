namespace Ts3Fixes
{
    // vehrespectowner / vehrespectownerhh harness check (docs/2664). Read-only.
    public static partial class Fixes
    {
        // VehRespectOwnerCheck run       the rule table
        //                      result    vehrespectowner counters; also written to ts3native.log
        //                      hhresult  vehrespectownerhh counters; also written to ts3native.log
        public static object VehRespectOwnerCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result" || what == "hhresult")
            {
                bool hh = what == "hhresult";
                string sw = hh ? "vehrespectownerhh" : "vehrespectowner";
                int would = hh ? kVroWouldHh : kVroWould, done = hh ? kVroFixedHh : kVroFixed;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done]
                    + ", errors " + kVroErrors + "=" + c[kVroErrors] + ", only usable " + kVroOnly + "=" + c[kVroOnly];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "vehrespectowner <run|result|hhresult>";
            // VroChoice(anyClaimedByOther, eaPickIsClaimed, unclaimedPickExists)
            bool rows = VroChoice(true, true, true) == 1 && VroChoice(true, true, false) == 2 && VroChoice(true, false, true) == 0
                && VroChoice(false, true, true) == 0 && VroChoice(false, false, false) == 0;
            bool on = ShortcutOn("vehrespectowner"), hhOn = ShortcutOn("vehrespectownerhh");
            return "vehrespectowner check (vehrespectowner " + (on ? "on" : "off") + ", vehrespectownerhh " + (hhOn ? "on" : "off") + "): rows=" + rows + ", hooked=" + sVroHooked
                + "; verdict: " + (!rows ? "UNEXPECTED" : on && hhOn ? "FIXED" : "BROKEN") + "; picked another " + c[kVroFixed] + ", household " + c[kVroFixedHh]
                + ", would " + c[kVroWould] + ", household would " + c[kVroWouldHh] + ", only usable " + c[kVroOnly] + ", errors " + c[kVroErrors];
        }
    }
}

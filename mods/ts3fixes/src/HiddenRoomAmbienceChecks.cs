namespace Ts3Fixes
{
    // hiddenroomambience harness check (docs/4603). Read-only.
    public static partial class Fixes
    {
        //   run     pure rows (HraOff).
        //   result  "hiddenroomambience result (switch on|off): would 41261=n, fixed 41260=n, already right 41263=n, errors 41262=n"
        public static object HiddenRoomAmbienceCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "hiddenroomambience result (switch " + (ShortcutOn("hiddenroomambience") ? "on" : "off") + "): would 41261=" + c[kHraWould] + ", fixed 41260=" + c[kHraMoved]
                    + ", already right 41263=" + c[kHraOk] + ", errors 41262=" + c[kHraErr];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hiddenroomambience <run|result>";
            bool rows = !HraOff(9f, 9f) && !HraOff(9f, 9.01f) && HraOff(9f, 9.5f) && !HraOff(23.995f, 0.005f) && HraOff(23f, 1f) && HraOff(18f, 20f);
            return "hiddenroomambience check: rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}

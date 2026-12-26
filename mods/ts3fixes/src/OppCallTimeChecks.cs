namespace Ts3Fixes
{
    // oppcalltime harness check (docs/3505). Read-only.
    public static partial class Fixes
    {
        // OppCallTimeCheck run: at 14:45, a draw of 21:59 one day ahead: EA 45 min late, the fix on time; a draw already past
        //   today with 0 days rolls to tomorrow (EA's helper rule).
        //   result  one line "oppcalltime result (switch on|off): would 34640=, fixed 34641=, errors 34642="
        public static object OppCallTimeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("oppcalltime");
            string counts = "would 34640=" + c[kOctWould] + ", fixed 34641=" + c[kOctFixed] + ", errors 34642=" + c[kOctErrors];
            if (what == "result")
            {
                string line = "oppcalltime result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "oppcalltime <run|result>";
            float draw = 21f * 60f + 59f, passed = 14f * 60f + 45f;
            bool rows = OctEaDelay(1, 14, draw) - OctDelay(1, passed, draw) == 45f
                && OctDelay(1, passed, draw) == 1440f + draw - passed
                && OctDelay(0, passed, 600f) == 1440f + 600f - passed
                && OctDelay(1, 14f * 60f, draw) == OctEaDelay(1, 14, draw);
            return "oppcalltime check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}

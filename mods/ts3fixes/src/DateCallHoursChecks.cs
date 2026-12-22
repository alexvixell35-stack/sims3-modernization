using Sims3.Gameplay.Controllers;

namespace Ts3Fixes
{
    // datecallhours harness check (docs/3011). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DateCallHoursCheck run: the clamp rows against PhoneService's live window (EA's values, read now).
        //   result  one line "datecallhours result (switch on|off): would 31690=, fixed 31691=, errors 31692=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object DateCallHoursCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("datecallhours");
            string counters = "would 31690=" + c[kDchWould] + ", fixed 31691=" + c[kDchFixed] + ", errors 31692=" + c[kDchErrors];
            if (what == "result")
            {
                string line = "datecallhours result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "datecallhours <run|result>";
            float early = PhoneService.HourItsTooEarlyToCall, late = PhoneService.HourItsTooLateToCall;
            float mid = (early + late) / 2f;
            bool rows = DchClamp(mid, early, late) == mid && DchClamp(early, early, late) == early && DchClamp(late, early, late) == late
                && DchClamp(late + 3f, early, late) == late && DchClamp(late + 6f, early, late) == late && DchClamp(early - 1f, early, late) == early
                && DchClamp(late + 0.001f, early, late) == late + 0.001f;
            return "datecallhours check (switch " + (on ? "on" : "off") + "): window " + early + "-" + late + ", rows=" + rows
                + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}

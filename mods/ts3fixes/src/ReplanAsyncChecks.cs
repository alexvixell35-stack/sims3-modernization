using System;

namespace Ts3Fixes
{
    // replanasyncnpc (RouteBackoff.cs RpaKeepSync) and boattripasync (BoatTrip.cs BtPlanOrig), docs/716: counter lines.
    // ReplanAsyncCheck(sw, "result") also writes the line to the log (queue logRequire reads ts3native.log).
    public static partial class Fixes
    {
        public static string ReplanAsyncCheck(string sw, string what)
        {
            int[] c = PatchCounters();
            string line;
            if (sw == "replanasyncnpc")
                line = "would 8770=" + c[8770] + ", fixed 8771=" + c[8771] + ", errors 27310=" + c[27310] + ", not unseen 8772=" + c[8772];
            else if (sw == "boattripasync")
                line = "would 27311=" + c[27311] + ", fixed 8773=" + c[8773] + ", errors 27312=" + c[27312] + ", refused 8774=" + c[8774];
            else return "ReplanAsyncCheck <replanasyncnpc|boattripasync> <run|result>";
            if (what != "run" && what != "result") return "ReplanAsyncCheck <replanasyncnpc|boattripasync> <run|result>";
            line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): " + line;
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}

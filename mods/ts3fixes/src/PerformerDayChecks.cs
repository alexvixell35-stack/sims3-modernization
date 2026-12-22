namespace Ts3Fixes
{
    // Harness checks of PerformerDay.cs (docs/10600). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GigendcleanCheck(string what) { return GdyCheck("gigendclean", what, kGdyEnd); }
        public static object GiglatestartCheck(string what) { return GdyCheck("giglatestart", what, kGdyLate); }
        public static object SingagramdaysCheck(string what) { return GdyCheck("singagramdays", what, kGdySing); }
        public static object EngagingmeterCheck(string what) { return GdyCheck("engagingmeter", what, kGdyMeter); }
        public static object CrowdwishownCheck(string what) { return GdyCheck("crowdwishown", what, kGdyWish); }
        public static object SingercarryonCheck(string what) { return GdyCheck("singercarryon", what, kGdyOn); }
        public static object SavedstagegoCheck(string what) { return GdyCheck("savedstagego", what, kGdyStage); }

        // would / fixed / errors are three slots in a row
        static object GdyCheck(string sw, string what, int would)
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
            bool rows = GdyOver(4f) && !GdyOver(1f) && GdyIsLate(10f, 1f, 60f) && !GdyIsLate(1f, 1f, 60f) && !GdyIsLate(200f, 1f, -1f)
                && System.Math.Abs(GdyMeter(0.5f, 0.6f * 1.15f, 0.15f) - 0.615f) < 0.0001f && System.Math.Abs(GdyMeter(0.5f, 0.49f * 1.15f, 0.15f) - 0.4915f) < 0.0001f && GdyMeter(0.5f, 0.5f, 0.15f) == 0.5f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

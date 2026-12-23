namespace Ts3Fixes
{
    // Harness checks of ArchitectBench.cs (docs/8803). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RenonoclientCheck(string what) { return AbnCheck("renonoclient", what, kAbnClient); }
        public static object RenojobsCheck(string what) { return AbnCheck("renojobs", what, kAbnJobs); }
        public static object RenoreserveCheck(string what) { return AbnCheck("renoreserve", what, kAbnReserve); }
        public static object BenchmodelCheck(string what) { return AbnCheck("benchmodel", what, kAbnBench); }
        public static object WidgetwishCheck(string what) { return AbnCheck("widgetwish", what, kAbnWidget); }
        public static object TimeexitCheck(string what) { return AbnCheck("timeexit", what, kAbnExit); }

        // would / fixed / errors are three slots in a row
        static object AbnCheck(string sw, string what, int would)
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
            bool rows = AbnLostJob(Sims3.Gameplay.Careers.JobId.ToddlerRoomAddition) == Sims3.Gameplay.Careers.JobId.ToddlerRoomRedesign && AbnLostJob(Sims3.Gameplay.Careers.JobId.KitchenRedesign) == Sims3.Gameplay.Careers.JobId.Invalid
                && AbnNeedsModel(0.5f, false) && !AbnNeedsModel(0.5f, true) && !AbnNeedsModel(0f, false);
            string live = sw == "widgetwish" ? EpLive(typeof(AbnWidgetHook), 1) : "";  // a hook that Patch refused shows here
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + (live.Length > 0 ? " (live path: " + live + ")" : "");
        }
    }
}

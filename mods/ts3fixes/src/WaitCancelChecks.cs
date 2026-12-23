namespace Ts3Fixes
{
    // Harness checks of WaitCancel.cs (docs/12323). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object LinekeepCheck(string what) { return WcnCheck("linekeep", what, kWcnLinekeep); }
        public static object SleepkeepCheck(string what) { return WcnCheck("sleepkeep", what, kWcnSleepkeep); }
        public static object WfhkeepCheck(string what) { return WcnCheck("wfhkeep", what, kWcnWfhkeep); }
        public static object RockkeepCheck(string what) { return WcnCheck("rockkeep", what, kWcnRockkeep); }
        public static object SwingwatchkeepCheck(string what) { return WcnCheck("swingwatchkeep", what, kWcnSwingwatchkeep); }
        public static object DollkeepCheck(string what) { return WcnCheck("dollkeep", what, kWcnDollkeep); }
        public static object DoorpetkeepCheck(string what) { return WcnCheck("doorpetkeep", what, kWcnDoorpetkeep); }
        public static object FlirtykeepCheck(string what) { return WcnCheck("flirtykeep", what, kWcnFlirtykeep); }
        public static object QueuekeepCheck(string what) { return WcnCheck("queuekeep", what, kWcnQueuekeep); }

        static object WcnCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            string on = ShortcutOn(sw) ? "on" : "off";
            if (what == "result")
            {
                string line = sw + " result (switch " + on + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = WcnNeverStarted(0) && !WcnNeverStarted(1) && WcnKeepPlace(true, true, true) && !WcnKeepPlace(false, true, true) && !WcnKeepPlace(true, false, true) && !WcnKeepPlace(true, true, false);
            return sw + " check (switch " + on + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on == "on" ? "FIXED" : "BROKEN");
        }
    }
}

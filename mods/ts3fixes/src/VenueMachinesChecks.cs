namespace Ts3Fixes
{
    // Harness checks of VenueMachines.cs (docs/8602). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object KaraokependingCheck(string what) { return VmcCheck("karaokepending", what, kVmcPending); }
        public static object KaraokeotherCheck(string what) { return VmcCheck("karaokeother", what, kVmcOther); }
        public static object PhotoboothlockCheck(string what) { return VmcCheck("photoboothlock", what, kVmcLock); }
        public static object PhotoboothotherCheck(string what) { return VmcCheck("photoboothother", what, kVmcDoor); }
        public static object DjgrooveoddsCheck(string what) { return VmcCheck("djgrooveodds", what, kVmcOdds); }
        public static object DjlastgenreCheck(string what) { return VmcCheck("djlastgenre", what, kVmcGenre); }
        public static object DjboothdanceCheck(string what) { return VmcCheck("djboothdance", what, kVmcDance); }

        // would / fixed / errors are three slots in a row
        static object VmcCheck(string sw, string what, int would)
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
            bool rows = VmcPick(new float[] { 0.5f, 0.5f, 0.5f, 0f, 0f }, 0.999f) == 2 && VmcPick(new float[] { 0.5f, 0.5f, 0.5f, 0f, 0f }, 0f) == 0 && VmcPick(new float[] { 0f, 1f, 0f }, 1f) == 1
                && VmcPick(new float[] { 0.1f, 0.9f, 0.9f, 0.9f, 0.9f }, 0.9f) == 4 && VmcForeign(1, false) && !VmcForeign(0, false) && !VmcForeign(2, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

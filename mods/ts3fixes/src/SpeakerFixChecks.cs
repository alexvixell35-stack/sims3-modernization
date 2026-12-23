namespace Ts3Fixes
{
    // Harness checks of SpeakerFix.cs (docs/12271). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SpeakerghostCheck(string what) { return WspCheck("speakerghost", what, kWspGhost); }
        public static object SpeakersparksCheck(string what) { return WspCheck("speakersparks", what, kWspSparks); }
        public static object SpeakersilentCheck(string what) { return WspCheck("speakersilent", what, kWspSilent); }
        public static object KegvenuehomeCheck(string what) { return WspCheck("kegvenuehome", what, kWspKeg); }
        public static object SpeakernostereoCheck(string what) { return WspCheck("speakernostereo", what, kWspNoStereo); }

        static object WspCheck(string sw, string what, int would)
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
            bool rows = WspKeep(true, true, true, 0) && !WspKeep(false, true, true, 0) && !WspKeep(true, false, true, 0) && !WspKeep(true, true, false, 0) && !WspKeep(true, true, true, 1)
                && WspGoes(true, false, false) && !WspGoes(false, false, false) && !WspGoes(true, true, false) && !WspGoes(true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

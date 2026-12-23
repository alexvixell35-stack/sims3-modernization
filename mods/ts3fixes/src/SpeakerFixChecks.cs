namespace Ts3Fixes
{
    // Harness checks of SpeakerFix.cs (docs/12271). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SpeakerghostCheck(string what) { return WspqCheck("speakerghost", what, kWspqGhost); }
        public static object SpeakersparksCheck(string what) { return WspqCheck("speakersparks", what, kWspqSparks); }
        public static object SpeakersilentCheck(string what) { return WspqCheck("speakersilent", what, kWspqSilent); }
        public static object KegvenuehomeCheck(string what) { return WspqCheck("kegvenuehome", what, kWspqKeg); }
        public static object SpeakernostereoCheck(string what) { return WspqCheck("speakernostereo", what, kWspqNoStereo); }

        static object WspqCheck(string sw, string what, int would)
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
            bool rows = WspqKeep(true, true, true, 0) && !WspqKeep(false, true, true, 0) && !WspqKeep(true, false, true, 0) && !WspqKeep(true, true, false, 0) && !WspqKeep(true, true, true, 1)
                && WspqGoes(true, false, false) && !WspqGoes(false, false, false) && !WspqGoes(true, true, false) && !WspqGoes(true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

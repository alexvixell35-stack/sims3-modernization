namespace Ts3Fixes
{
    // Harness checks of MoonPets.cs (docs/6703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SkittishDogAnimCheck(string what) { return MpCheck("skittishdoganim", what, kMpClip); }
        public static object SkittishMoonOnlyCheck(string what) { return MpCheck("skittishmoononly", what, kMpTest); }

        // would / fixed / errors are three slots in a row
        static object MpCheck(string sw, string what, int would)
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
            bool rows = MpDogClip(true, false) == "cd_trait_skittish_x" && MpDogClip(true, true) == "cd_trait_skittish_x" && MpDogClip(false, false) == "ad_trait_skittish_x" && MpDogClip(false, true) == "al_trait_skittish_x";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

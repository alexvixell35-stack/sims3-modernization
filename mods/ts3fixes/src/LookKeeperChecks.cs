namespace Ts3Fixes
{
    // Harness checks of LookKeeper.cs (docs/11601). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CareeroutfitflagCheck(string what) { return LkpCheck("careeroutfitflag", what, kLkpCareer); }
        public static object SurgeryoutfitCheck(string what) { return LkpCheck("surgeryoutfit", what, kLkpSurgery); }
        public static object OcculttanCheck(string what) { return LkpCheck("occulttan", what, kLkpTan); }
        public static object GifaceCheck(string what) { return LkpCheck("giface", what, kLkpGi); }
        public static object BlanknameCheck(string what) { return LkpCheck("blankname", what, kLkpBlank); }

        // would / fixed / errors are three slots in a row
        static object LkpCheck(string sw, string what, int would)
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
            bool rows = LkpGoes(true, false) && !LkpGoes(true, true) && !LkpGoes(false, false) && LkpSurgeryKnows(Sims3.SimIFace.CAS.OutfitCategories.Athletic) && !LkpSurgeryKnows(Sims3.SimIFace.CAS.OutfitCategories.Career) && LkpStrip(" \t ") == "" && LkpStrip(" a b") == "ab";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

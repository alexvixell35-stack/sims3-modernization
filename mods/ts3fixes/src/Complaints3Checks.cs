using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of Complaints3.cs (docs/12235). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CostumepartydressCheck(string what) { return CmpCheck("costumepartydress", what, kCmpDress); }
        public static object AdoptpetarriveCheck(string what) { return CmpCheck("adoptpetarrive", what, kCmpPet); }
        public static object NewsimvoiceCheck(string what) { return CmpCheck("newsimvoice", what, kCmpVoice); }

        // would / fixed / errors are three slots in a row
        static object CmpCheck(string sw, string what, int would)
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
            bool rows = CmpCostume(true, true, OutfitCategories.Special) && !CmpCostume(true, false, OutfitCategories.Special) && !CmpCostume(true, true, OutfitCategories.Sleepwear) && !CmpCostume(false, true, OutfitCategories.Special) && CmpDefaultVoice(VoiceVariationType.A, 0.5f) && !CmpDefaultVoice(VoiceVariationType.B, 0.5f) && !CmpDefaultVoice(VoiceVariationType.A, 0.4f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

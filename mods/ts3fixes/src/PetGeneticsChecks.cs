namespace Ts3Fixes
{
    // Harness checks of PetGenetics.cs (docs/11701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PetsameeggCheck(string what) { return PgnCheck("petsameegg", what, kPgnEgg); }
        public static object PetcoatmutateCheck(string what) { return PgnCheck("petcoatmutate", what, kPgnCoat); }
        public static object PetmarkpresetCheck(string what) { return PgnCheck("petmarkpreset", what, kPgnMark); }
        public static object PeteyemixCheck(string what) { return PgnCheck("peteyemix", what, kPgnEye); }

        // would / fixed / errors are three slots in a row
        static object PgnCheck(string sw, string what, int would)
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
            bool rows = PgnFurScale(3f, 1.5f) == 0.5f && PgnFurScale(1f, 1.5f) == 1f && PgnFurScale(0f, 1.5f) == 1f && PgnOffer("a", "c", "c") && !PgnOffer("a", "c", "a") && !PgnOffer("a", "a", "a");
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

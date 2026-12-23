namespace Ts3Fixes
{
    // storyaddsim harness check (docs/5000). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StoryAddSimCheck run: pure rows of the household and age rules; whether the hook stood down (not EA's core).
        //   result  one line "storyaddsim result (switch on|off): would 43601=, fixed 43600=, errors 43602=, stood down 43603="
        //           (also to ts3native.log for the queue's logRequire)
        public static object StoryAddSimCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "storyaddsim result (switch " + (ShortcutOn("storyaddsim") ? "on" : "off") + "): would " + kSasWould + "=" + c[kSasWould]
                    + ", fixed " + kSasFixed + "=" + c[kSasFixed] + ", errors " + kSasErrors1597 + "=" + c[kSasErrors1597] + ", stood down " + kSasStoodDown + "=" + c[kSasStoodDown];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "storyaddsim <run|result>";
            bool rows = SasHouseholdOk(false, false, true) && !SasHouseholdOk(false, false, false) && !SasHouseholdOk(true, false, true)
                && !SasHouseholdOk(false, true, true)
                && SasAgeOk(false, true, false, false, true, false) && !SasAgeOk(false, false, false, false, true, true)
                && SasAgeOk(true, false, false, true, true, true) && !SasAgeOk(true, true, true, false, true, false);
            return "storyaddsim check (switch " + (ShortcutOn("storyaddsim") ? "on" : "off") + ", body " + BodyWord(SasBody()) + ", type " + (sSasType != null)
                + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}

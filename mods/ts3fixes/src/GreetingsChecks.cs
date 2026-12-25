using System;

namespace Ts3Fixes
{
    // animalloverwave / couplewave / greetnext / clothingkin harness checks (docs/12407). Read-only.
    public static partial class Fixes
    {
        static object GrtReport(string name, string what, int would, int done, int errors)
        {
            int[] c = PatchCounters();
            string counters = "would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + errors + "=" + c[errors];
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return name + " <run|result>";
            bool rules = GrtFond(true, 80f, false) && !GrtFond(true, 0f, false) && !GrtFond(true, 80f, true) && !GrtFond(false, 80f, false);
            bool ok = rules && sGrtSwaps == 4;
            return head + "rules " + rules + ", hooks " + sGrtSwaps + " of 4; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object AnimalLoverWaveCheck(string what) { return GrtReport("animalloverwave", what, kGrtPetWould, kGrtPetDone, kGrtPetErrors); }
        public static object CoupleWaveCheck(string what) { return GrtReport("couplewave", what, kGrtPairWould, kGrtPairDone, kGrtPairErrors); }
        public static object GreetNextCheck(string what) { return GrtReport("greetnext", what, kGrtNextWould, kGrtNextDone, kGrtNextErrors); }
        public static object ClothingKinCheck(string what) { return GrtReport("clothingkin", what, kGrtKinWould, kGrtKinDone, kGrtKinErrors); }
    }
}

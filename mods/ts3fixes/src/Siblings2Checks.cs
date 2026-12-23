namespace Ts3Fixes
{
    // docs/12344 harness check. Changes nothing.
    public static partial class Fixes
    {
        // Siblings2Check run: every hook is in, EA's live Night Owl number.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object Siblings2Check(string what)
        {
            if (what == "result")
                return SbqvLine("wallworkout", 117791) + "\n"
                    + SbqvLine("fertilizehelped", 117794) + "\n"
                    + SbqvLine("nightowlfun", 117797) + "\n"
                    + SbqvLine("cleanwish", 117800) + "\n"
                    + SbqvLine("sonicbathwish", 117803) + "\n"
                    + SbqvLine("piggyeats", 117806) + "\n"
                    + SbqvLine("nightowlcost", 117809);
            if (what != "run") return "siblings2 <run|result>";
            string gone = "";
            foreach (System.Type h in new System.Type[] { typeof(SbqvWallHook), typeof(SbqvFeedHook), typeof(SbqvOwlHook), typeof(SbqvCostHook), typeof(SbqvReadHook), typeof(SbqvStallHook), typeof(SbqvBeeHook), typeof(SbqvQuickHook), typeof(SbqvPowerHook), typeof(SbqvPileHook), typeof(SbqvBoxHook), typeof(SbqvScrapHook), typeof(SbqvTreatHook) })
                if (EpSwapCount(h) == 0) gone += " " + h.Name;
            return "siblings2 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; Night Owl bonus " + Sims3.Gameplay.TuningValues.TraitTuning.NightOwlFunModifier + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string SbqvLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

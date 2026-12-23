namespace Ts3Fixes
{
    // docs/12333 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SmallFinds3Check run: every hook is in, and the golf rule gives EA's two table values at the two ends.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object SmallFinds3Check(string what)
        {
            if (what == "result") return SfqzLine("nectarracksale", kSfqzRack) + "\n" + SfqzLine("altarelixir", kSfqzAltar) + "\n" + SfqzLine("golfmood", kSfqzGolf) + "\n" + SfqzLine("artvalue", kSfqzArt) + "\n" + SfqzLine("harvestbest", kSfqzHarvest);
            if (what != "run") return "smallfinds3 <run|result>";
            string gone = SfqzMissing(typeof(SfqzBuyableHook)) + SfqzMissing(typeof(SfqzTasteableHook)) + SfqzMissing(typeof(SfqzSleepHook)) + SfqzMissing(typeof(SfqzGolfHook)) + SfqzMissing(typeof(SfqzArtHook)) + SfqzMissing(typeof(SfqzHarvestHook));
            // the shipped row of level 0 (-20 and 50)
            bool rule = SfqzGolfMood(-100, -20, 50, true) == -20 && SfqzGolfMood(0, -20, 50, true) == 15 && SfqzGolfMood(100, -20, 50, true) == 50 && SfqzGolfMood(150, -20, 50, true) == 50
                && SfqzGolfMood(0, -20, 50, false) == 20 && SfqzGolfMood(100, -20, 50, false) == 90;
            return "smallfinds3 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; golf rule " + (rule ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rule ? "OK" : "UNEXPECTED");
        }

        static string SfqzMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string SfqzLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

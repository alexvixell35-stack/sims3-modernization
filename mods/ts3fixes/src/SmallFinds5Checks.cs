namespace Ts3Fixes
{
    // docs/12337 harness check. Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SmallFinds5Check run: every hook is in, and the loaded rows give a prize for the Science Fair.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object SmallFinds5Check(string what)
        {
            if (what == "result") return SfvqLine("robotclapend", kSfvqClap) + "\n" + SfvqLine("devicedoorstep", kSfvqDoor) + "\n" + SfvqLine("sciencefairprize", kSfvqPrize);
            if (what != "run") return "smallfinds5 <run|result>";
            string gone = SfvqMissing(typeof(SfvqWatchHook)) + SfvqMissing(typeof(SfvqWatchLoopHook)) + SfvqMissing(typeof(SfvqKeyHook)) + SfvqMissing(typeof(SfvqWinHook));
            int sum = SfvqPrize();
            return "smallfinds5 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; prize of the other science tasks " + sum + "; verdict: " + (gone.Length == 0 && sum > 0 ? "OK" : "UNEXPECTED");
        }

        static string SfvqMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string SfvqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // docs/12363 harness check. Changes nothing.
    public static partial class Fixes
    {
        // Leftovers1223Check run: every hook is in, and the decisions on made-up rows.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object Leftovers1223Check(string what)
        {
            if (what == "result") return VdnLine("cowplantvictim", kVdnCow) + "\n" + VdnLine("dancerchild", kVdnDancer);
            if (what != "run") return "leftovers1223 <run|result>";
            string gone = VdnMissing(typeof(VdnLureHook)) + VdnMissing(typeof(VdnRoomHook));
            bool rules = VdnForgets(true, true, false, false, false) && !VdnForgets(false, true, false, false, false) && !VdnForgets(true, false, false, false, false)
                && !VdnForgets(true, true, true, false, false) && !VdnForgets(true, true, false, true, false) && !VdnForgets(true, true, false, false, true)
                && VdnRoom(true, true) == 0 && VdnRoom(false, false) == 0 && VdnRoom(false, true) == 1 && VdnRoom(true, false) == -1;
            return "leftovers1223 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "WRONG") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string VdnMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string VdnLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

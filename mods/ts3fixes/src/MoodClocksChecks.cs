namespace Ts3Fixes
{
    // docs/12347 harness check. Changes nothing.
    public static partial class Fixes
    {
        // MoodClocksCheck run: every hook is in.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object MoodClocksCheck(string what)
        {
            if (what == "result") return MdckLine("chatmoodstay", kMdckChat) + "\n" + MdckLine("hoverbedreset", kMdckBed);
            if (what != "run") return "moodclocks <run|result>";
            string gone = MdckMissing(typeof(MdckChatHook)) + MdckMissing(typeof(MdckBedHook));
            return "moodclocks check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string MdckMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string MdckLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

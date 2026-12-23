namespace Ts3Fixes
{
    // docs/12361 harness check. Changes nothing.
    public static partial class Fixes
    {
        // PetLifeBCheck run: the hook is in.
        //   result  "birdeatennotice result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        public static object PetLifeBCheck(string what)
        {
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = "birdeatennotice result (switch " + (ShortcutOn("birdeatennotice") ? "on" : "off") + "): would " + kPlfbBird + "=" + c[kPlfbBird]
                    + ", fixed " + (kPlfbBird + 1) + "=" + c[kPlfbBird + 1] + ", errors " + (kPlfbBird + 2) + "=" + c[kPlfbBird + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "petlifeb <run|result>";
            bool there = EpSwapCount(typeof(PlfbBirdHook)) > 0;
            return "petlifeb check: hooks missing: " + (there ? "none" : "PlfbBirdHook") + "; verdict: " + (there ? "OK" : "UNEXPECTED");
        }
    }
}

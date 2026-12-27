namespace Ts3Fixes
{
    // physedsports harness check (docs/3401). Read-only.
    public static partial class Fixes
    {
        //   result  "physedsports result (switch on|off): would 34010=, fixed 34011=, errors 34012=" (also to ts3native.log)
        public static object PhysEdSportsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("physedsports");
            string line = "physedsports result (switch " + (on ? "on" : "off") + "): would 34010=" + c[kPesWould] + ", fixed 34011=" + c[kPesFixed] + ", errors 34012=" + c[kPesErrors];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}

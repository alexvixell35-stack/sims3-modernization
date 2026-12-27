namespace Ts3Fixes
{
    // Harness checks of PickAlone.cs (docs/12549). Read-only.
    public static partial class Fixes
    {
        // <result>: one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log); <hooks>: definitions found
        public static object PickaloneCheck(string what)
        {
            if (what == "hooks") return "pickalone: " + sPkaOrders.Count + " of " + PickAloneRule.kLast + " definitions found";
            if (what != "result") return "pickalone <result|hooks>";
            return PkaResult("pickalone", kPkaWould) + "\n" + PkaResult("pickaloneno", kPkaNoWould);
        }

        static string PkaResult(string name, int slot)
        {
            int[] c = PatchCounters();
            string line = name + " result (switch " + (ShortcutOn(name) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

namespace Ts3Fixes
{
    // oppupdatefast harness check (docs/3506). Read-only.
    public static partial class Fixes
    {
        // OppUpdateFastCheck run: the fast path only with no opportunity, nothing queued from travel and a history.
        //   result  one line "oppupdatefast result (switch on|off): would 34648=, fast 34649=, errors 34650="
        public static object OppUpdateFastCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("oppupdatefast");
            string counts = "would 34648=" + c[kOufWould] + ", fast 34649=" + c[kOufFast] + ", errors 34650=" + c[kOufErrors];
            if (what == "result")
            {
                string line = "oppupdatefast result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "oppupdatefast <run|result>";
            bool rows = OufFast(0, 0, true) && !OufFast(1, 0, true) && !OufFast(0, 1, true) && !OufFast(0, 0, false);
            return "oppupdatefast check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}

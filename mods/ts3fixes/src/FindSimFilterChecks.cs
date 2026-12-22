namespace Ts3Fixes
{
    // findsimfilter harness check (docs/3508). Read-only.
    public static partial class Fixes
    {
        // FindSimFilterCheck run: EA's reject test (pets, non-playable ghosts unless the ghost type, non-ghosts for the ghost type,
        //   service mummies, gender, home world).
        //   result  one line "findsimfilter result (switch on|off): would 34664=, fast 34665=, removed 34666=, errors 34667="
        public static object FindSimFilterCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("findsimfilter");
            string counts = "would 34664=" + c[kFsfWould] + ", fast 34665=" + c[kFsfFast] + ", removed 34666=" + c[kFsfRemoved] + ", errors 34667=" + c[kFsfErrors];
            if (what == "result")
            {
                string line = "findsimfilter result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "findsimfilter <run|result>";
            bool rows = !FsfReject(false, false, false, false, false, false, true, true, true)
                && FsfReject(true, false, false, false, false, false, true, true, true)
                && FsfReject(false, true, false, false, false, false, true, true, true)
                && !FsfReject(false, true, true, false, false, false, true, true, true)
                && !FsfReject(false, true, false, true, false, false, true, true, true)
                && FsfReject(false, false, false, true, false, false, true, true, true)
                && FsfReject(false, false, false, false, true, true, true, true, true)
                && FsfReject(false, false, false, false, false, false, false, true, true)
                && FsfReject(false, false, false, false, false, false, true, true, false)
                && !FsfReject(false, false, false, false, false, false, true, false, false);
            return "findsimfilter check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}

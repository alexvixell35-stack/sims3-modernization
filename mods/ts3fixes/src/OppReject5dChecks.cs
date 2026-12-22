namespace Ts3Fixes
{
    // oppreject5d harness check (docs/3500). Read-only.
    public static partial class Fixes
    {
        // OppReject5dCheck run: the limit rows. EA's limit is 7,200 (5 days read as minutes, compared with ticks); the intended
        //   one is ConvertToTicks(5 days) = 270,000; an entry 8,000 ticks old is past EA's limit and inside the intended one; an
        //   entry 280,000 ticks old is past both.
        //   result  one line "oppreject5d result (switch on|off): would 34600=, kept 34601=, dropped 34602=, errors 34603="
        //           (also to ts3native.log for the queue's logRequire)
        public static object OppReject5dCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("oppreject5d");
            string counts = "would 34600=" + c[kOrjWould] + ", kept 34601=" + c[kOrjKept] + ", dropped 34602=" + c[kOrjDropped] + ", errors 34603=" + c[kOrjErrors];
            if (what == "result")
            {
                string line = "oppreject5d result (switch " + (on ? "on" : "off") + "): " + counts;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "oppreject5d <run|result>";
            float now = 1000000f, ea = OrjEaLimit(5), lim = OrjLimit(5);
            bool rows = ea == 7200f && lim == 270000f && OrjExpired(now, now - 8000f, ea) && !OrjExpired(now, now - 8000f, lim)
                && OrjExpired(now, now - 280000f, lim) && !OrjExpired(now, now - 100f, ea);
            return "oppreject5d check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + counts;
        }
    }
}

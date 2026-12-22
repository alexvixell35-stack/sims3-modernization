namespace Ts3Fixes
{
    // mermaidgohome harness check (docs/2164). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // MermaidGoHomeCheck run: decision rows (player scope -> nothing; off -> would; on -> send home) and the trip match
        //   (the noted GoHereAndScubaDive itself, or an interaction whose completion callback belongs to it; nothing else).
        //   result  one line "mermaidgohome result (switch on|off): would 28706=<n>, fixed trip 28704=<n>, fixed add 28705=<n>,
        //           noted 28708=<n>, errors 28707=<n>", also to ts3native.log
        public static object MermaidGoHomeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("mermaidgohome");
            string counters = "would 28706=" + c[kMghWould] + ", fixed trip 28704=" + c[kMghTrip] + ", fixed add 28705=" + c[kMghAdd]
                + ", noted 28708=" + c[kMghNoted] + ", errors 28707=" + c[kMghErrors];
            if (what == "result")
            {
                string line = "mermaidgohome result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "mermaidgohome <run|result>";
            object a = new object(), b = new object();
            bool rows = MghDecide(true, true) == 0 && MghDecide(false, true) == 0 && MghDecide(false, false) == 1 && MghDecide(true, false) == 2
                && MghIsTrip(a, a, null) && MghIsTrip(b, a, a) && !MghIsTrip(b, a, b) && !MghIsTrip(b, a, null) && !MghIsTrip(a, null, null);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "mermaidgohome check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", trips noted now " + sMghTrips.Count + "; verdict: " + verdict + "; " + counters;
        }
    }
}

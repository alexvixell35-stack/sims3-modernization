namespace Ts3Fixes
{
    // kissretry harness check (docs/2346). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // KissRetryCheck run: a kissing-booth attend whose route failed is tried again until 3 tries in all (NPC: kissretry,
        //   household: kissretryhh). Controls: another false return (not the route-fail shape) or 3 tries done -> EA's result.
        //   off BROKEN = one try only; on FIXED = retried.
        //   result  counters 12705-12709
        public static object KissRetryCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "kissretry: retries 12705=" + c[12705] + ", retries hh 12706=" + c[12706] + ", won on retry 12707=" + c[12707]
                + ", hh left to EA 12708=" + c[12708] + ", errors 12709=" + c[12709];
            if (what == "result") return counters;
            if (what != "run") return "kissretry <run|result>";
            bool on = ShortcutOn("kissretry"), onHh = ShortcutOn("kissretryhh");
            bool npc = KrDecide(on, onHh, false, true, 1) == 1 && KrDecide(on, onHh, false, true, 2) == 1;
            bool hh = KrDecide(on, onHh, true, true, 1) == 1;
            bool control = KrDecide(on, onHh, false, false, 1) != 0 || KrDecide(on, onHh, true, false, 1) != 0
                || KrDecide(on, onHh, false, true, 3) != 0 || KrDecide(on, onHh, true, true, 3) != 0;
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "kissretry check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): route retried npc=" + npc + " household=" + hh
                + ", controls=" + control + "; verdict: " + verdict + "; " + counters;
        }
    }
}

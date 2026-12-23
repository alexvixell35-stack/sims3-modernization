using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // spprotectflags harness check (docs/4000). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpProtectFlagsCheck run: rows for every list shape (EA's value, the fixed value, the "full" and "partial" tests EA's
        //   readers make), plus a live count of minis whose list holds a role/job protection without PartialFromPlayer.
        //   result  one line "spprotectflags result (switch on|off): would 37600=, fixed 37601=, errors 37602="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SpProtectFlagsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "spprotectflags result (switch " + (ShortcutOn("spprotectflags") ? "on" : "off") + "): would 37600=" + c[kSpfqWould]
                    + ", fixed 37601=" + c[kSpfqFixed] + ", errors 37602=" + c[kSpfErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spprotectflags <run|result>";
            bool on = ShortcutOn("spprotectflags");
            bool rows = true;
            for (int i = 0; i < 8; i++)
            {
                bool p = (i & 1) != 0, o = (i & 2) != 0, j = (i & 4) != 0;
                int ea = SpfEa(p, o, j), fx = SpfFixed(p, o, j);
                rows &= SpfFull(fx) == SpfFull(ea);      // "full" (IsFullProtected) unchanged for every shape
                rows &= SpfPartial(fx) == p;             // "partial from player" only when the list holds it
                rows &= (fx == ea) == (p || !j);         // the value changes only for a role/job protection without the player's
            }
            int minis = 0, jobOnly = 0;
            if (sSpfList != null)
                foreach (SimDescription sd in Household.EverySimDescription())
                {
                    MiniSimDescription m = sd == null ? null : MiniSimDescription.Find(sd.SimDescriptionId);
                    if (m == null) continue;
                    minis++;
                    System.Collections.Generic.List<MiniSimDescription.ProtectionFlag> l = sSpfList.GetValue(m) as System.Collections.Generic.List<MiniSimDescription.ProtectionFlag>;
                    if (l != null && l.Contains(MiniSimDescription.ProtectionFlag.FullFromOccupationJob) && !l.Contains(MiniSimDescription.ProtectionFlag.PartialFromPlayer)) jobOnly++;
                }
            string verdict = !rows || sSpfList == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spprotectflags check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + minis + " minis of resident Sims, " + jobOnly
                + " protected by a role or job only; verdict: " + verdict + "; would 37600=" + c[kSpfqWould] + ", fixed 37601=" + c[kSpfqFixed] + ", errors 37602=" + c[kSpfErrors];
        }
    }
}

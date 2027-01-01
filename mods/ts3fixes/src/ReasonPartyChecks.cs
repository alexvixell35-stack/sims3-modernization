namespace Ts3Fixes
{
    // Harness checks of ReasonParty.cs (docs/12572).
    public static partial class Fixes
    {
        // Why this Sim cannot be the host of a party the family is asked to; "" = can.
        public static string ReasonpartyHost(Sims3.Gameplay.CAS.SimDescription d)
        {
            if (RpyHost(d)) return "";
            Sims3.Gameplay.CAS.Household mine = Sims3.Gameplay.CAS.Household.ActiveHousehold;
            if (mine == null) return "no active household";
            string s = "limit " + sRpyKnown.GetValue(null) + ", home " + (d.LotHome != null) + ", active " + d.Household.IsActive + ", special " + d.Household.IsSpecialHousehold;
            foreach (Sims3.Gameplay.CAS.SimDescription m in mine.SimDescriptions)
            {
                Sims3.Gameplay.Socializing.Relationship r = Sims3.Gameplay.Socializing.Relationship.Get(m, d, false);
                s += "; member guest " + Sims3.Gameplay.Situations.NpcParty.SelectableGuestTest(m) + ", liking " + (r == null ? "none" : r.CurrentLTRLiking.ToString());
            }
            return s;
        }

        // hooks = the log lines of its swaps; clear = forget the waiting reason; demote = as if the promotion had been lost again; reason = its text key, or "none"; result = the counters.
        public static object ReasonpartyCheck(string what)
        {
            if (what == "clear") { sRpyNext = null; return "cleared"; }
            if (what == "demote") { if (sRpyNext == null) return "none"; sRpyNext.Level++; return "noted level " + sRpyNext.Level; }
            if (what == "reason") return sRpyNext == null ? "none" : sRpyNext.Text;
            if (what == "hooks")
            {
                string all = "";
                foreach (object o in AppliedLog())
                {
                    string s = o as string;
                    if (s != null && (s.IndexOf("NpcParty", System.StringComparison.Ordinal) >= 0 || s.IndexOf("Notifications.", System.StringComparison.Ordinal) >= 0 || s.IndexOf("reasonparty", System.StringComparison.Ordinal) >= 0)) all += s + " | ";
                }
                return all;
            }
            if (what != "result") return "reasonparty <clear|demote|reason|hooks|result>";
            int[] c = PatchCounters();
            string line = "reasonparty result (switch " + (ShortcutOn("reasonparty") ? "on" : "off") + "): would " + kRpySlot + "=" + c[kRpySlot] + ", fixed " + (kRpySlot + 1) + "=" + c[kRpySlot + 1] + ", errors " + (kRpySlot + 2) + "=" + c[kRpySlot + 2];
            DiagLine(line);
            return line;
        }
    }
}

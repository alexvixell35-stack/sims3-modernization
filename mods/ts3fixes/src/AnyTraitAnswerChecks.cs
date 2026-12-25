using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // Harness check of AnyTraitAnswer.cs (docs/12435).
    public static partial class Fixes
    {
        // run: EA's lists hold the copies exactly when the switch is on, and are still sorted. result <switch>: its counter line, also written to ts3native.log.
        // Both bring the lists in line with the switches first (a switch changed by the agent does not call us).
        public static object AnyTraitAnswerCheck(string what, string sw)
        {
            AtaSync();
            int[] c = PatchCounters();
            if (what == "result" && (sw == "anytraitanswer" || sw == "reputationflirt"))
            {
                int slot = sw == "anytraitanswer" ? kAtaAnswer : kAtaFlirt;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "AnyTraitAnswerCheck <run|result> <anytraitanswer|reputationflirt>";
            string s = ""; bool ok = true;
            foreach (AtaPart p in sAtaParts)
            {
                int inList = 0;
                if (p.Copies != null)
                    foreach (SocialRuleLHS r in p.Copies)
                    {
                        System.Collections.Generic.List<SocialRuleLHS> l = SocialRuleLHS.Get(r.Key);
                        if (l.Contains(r)) inList++;
                        for (int i = 1; i < l.Count; i++) if (l[i - 1].SpecificityOverride < l[i].SpecificityOverride) ok = false;
                    }
                bool on = ShortcutOn(p.Name);
                ok = ok && p.Copies != null && p.Rules > 0 && inList == (on ? p.Copies.Count : 0) && c[p.Slot + 2] == 0;
                s += p.Name + " " + (on ? "on" : "off") + ", rules " + p.Rules + ", copies in the lists " + inList + "; ";
            }
            return "anytraitanswer check: " + s + "verdict: " + (ok ? "OK" : "UNEXPECTED");
        }
    }
}

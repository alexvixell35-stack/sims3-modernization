using System.Collections.Generic;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // Harness check of SocialSlips.cs (docs/12445).
    public static partial class Fixes
    {
        // run: EA's loaded lists are as the switches say. result <switch>: its counter line, also written to ts3native.log.
        // Both bring the lists in line with the switches first (a switch changed by the agent does not call us).
        public static object SocialSlipsCheck(string what, string sw)
        {
            SlipSync();
            int[] c = PatchCounters();
            if (what == "result")
            {
                int slot = sw == "reboundkiss" ? kSlipKiss : sw == "nohumortalk" ? kSlipWish : sw == "friendschat" ? kSlipChat : 0;
                if (slot == 0) return "SocialSlipsCheck result <reboundkiss|nohumortalk|friendschat>";
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "SocialSlipsCheck <run|result> <switch>";
            List<SocialRuleLHS> kiss = SocialRuleLHS.Get(kSlipKissKey);
            bool sorted = true;
            for (int i = 1; i < kiss.Count; i++) if (kiss[i - 1].SpecificityOverride < kiss[i].SpecificityOverride) sorted = false;
            bool kissOk = sSlipRule != null && sorted && kiss.Contains(sSlipRule) && sSlipKissIn == ShortcutOn("reboundkiss");
            int lists = 0, chat = 0, added = 0;
            if (sSlipGaps != null) foreach (SlipGap g in sSlipGaps) { lists++; added += g.Add.Count; if (g.List.Contains("Chat")) chat++; }
            bool chatOk = lists == 2 && chat == (ShortcutOn("friendschat") ? 2 : 0);
            bool wishOk = sSlipWished != null && sSlipOrdered != null;
            bool ok = kissOk && chatOk && wishOk && c[kSlipKiss + 2] + c[kSlipWish + 2] + c[kSlipChat + 2] == 0;
            return "socialslips check: reboundkiss rules " + kiss.Count + (kissOk ? " ok" : " wrong") + "; friendschat lists " + lists + ", with Chat " + chat + ", socials " + added + (chatOk ? " ok" : " wrong")
                + "; nohumortalk fields " + (wishOk ? "ok" : "missing") + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }
    }
}

using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // influenceunlock harness check (docs/5301). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // InfluenceUnlockCheck run: the pure rules, then the playable Sims with an influence skill past an unlock level.
        //   result  one line "influenceunlock result (switch on|off): would 45413=, items 45410=, skins 45411=, pickers 45412=,
        //           errors 45414=" (also to ts3native.log)
        public static object InfluenceUnlockCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("influenceunlock");
            if (what == "result")
            {
                string line = "influenceunlock result (switch " + (on ? "on" : "off") + "): would 45413=" + c[kIucWould] + ", items 45410=" + c[kIucItems]
                    + ", skins 45411=" + c[kIucSkin] + ", pickers 45412=" + c[kIucPicker] + ", errors 45414=" + c[kIucErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "influenceunlock <run|result>";
            bool rows = IucOwed(0, 0) == 0 && IucOwed(1, 0) == 1 && IucOwed(0, 1) == 2 && IucOwed(0, 3) == 6 && IucOwed(2, 5) == 7
                && IucItemsAllowed(true, true, false) && !IucItemsAllowed(false, true, false) && !IucItemsAllowed(true, false, false) && !IucItemsAllowed(true, true, true);
            int sims = 0, owners = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.SimDescription == null || s.SimDescription.SkillManager == null) continue;
                sims++;
                foreach (Skill k in s.SimDescription.SkillManager.List) { InfluenceSkill i = k as InfluenceSkill; if (i != null && i.CurrentUnlockLevel > 0) { owners++; break; } }
            }
            return "influenceunlock check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " playable Sims, " + owners
                + " past an influence unlock level; world loaded=" + sIucLive + ", known=" + sIucKnown.Count + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}

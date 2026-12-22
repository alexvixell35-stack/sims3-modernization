using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // repsocialeff / faithfulawaytns harness check (docs/5300). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RepSocialEffCheck run: the pure rules, then the live Sims whose reputation / Comedian count owns an entry
        //   their SocialComponent lacks right now.
        //   result  one line "repsocialeff result (switch on|off): would 45402=, removed 45400=, build 45401=, load 45404=,
        //           errors 45403=" (also to ts3native.log)
        //   faw     one line "faithfulawaytns result (switch on|off): would 45406=, fixed 45405=, errors 45407="
        public static object RepSocialEffCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "repsocialeff result (switch " + (ShortcutOn("repsocialeff") ? "on" : "off") + "): would 45402=" + c[kRseWould] + ", removed 45400="
                    + c[kRseFixedRemove] + ", build 45401=" + c[kRseFixedBuild] + ", load 45404=" + c[kRseFixedLoad] + ", errors 45403=" + c[kRseErrors];
                DiagLine(line);
                return line;
            }
            if (what == "faw")
            {
                string line = "faithfulawaytns result (switch " + (ShortcutOn("faithfulawaytns") ? "on" : "off") + "): would 45406=" + c[kFawWould] + ", fixed 45405="
                    + c[kFawFixed] + ", errors 45407=" + c[kFawErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "repsocialeff <run|result|faw>";
            bool rows = RseTrack(Reputation.Manipulator) == 1 && RseTrack(Reputation.Casanova) == 1 && RseTrack(Reputation.Player) == 2
                && RseTrack(Reputation.DonJuan) == 2 && RseTrack(Reputation.Faithful) == 0 && RseTrack(Reputation.None) == 0 && RseTrack(Reputation.Naughty) == 0
                && RseComedian(5, 5) && RseComedian(9, 5) && !RseComedian(4, 5) && !RseComedian(3, 0)
                && FawPureChange(Reputation.None, Reputation.Faithful, true) && FawPureChange(Reputation.Faithful, Reputation.EternallyFaithful, true)
                && !FawPureChange(Reputation.Faithful, Reputation.Faithful, true) && !FawPureChange(Reputation.None, Reputation.Faithful, false)
                && !FawPureChange(Reputation.None, Reputation.Casanova, true);
            int sims = 0, owners = 0, missing = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SocialComponent == null || s.SimDescription == null) continue;
                sims++;
                var owned = RseOwned(s, true);
                if (owned.Count == 0) continue;
                owners++;
                foreach (SocialManager.SocialEffectiveness t in owned) if (!s.SocialComponent.HasIncreasedEffectiveness(t)) { missing++; break; }
            }
            return "repsocialeff check (switch " + (ShortcutOn("repsocialeff") ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + owners
                + " with a reputation / Comedian / buff bonus, " + missing + " missing it; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}

using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Pets;

namespace Ts3Fixes
{
    // petfoodtest harness check (docs/3301).
    public static partial class Fixes
    {
        // PetFoodTestCheck
        //   force   calls EA's (hooked) FeedPetGourmetFood.Definition.Test for up to 40 instantiated Sims and compares each answer with
        //           EA's rule computed from its two parts (GetCatDogToFeed count, any empty bowl on the lot). Off: the Sims on lots
        //           without an empty bowl count would 33411; on: they are answered early (33410). Any difference is a mismatch.
        //           Line "petfoodtest force (switch on|off): ...; verdict: BROKEN|FIXED|UNEXPECTED"
        //   result  "petfoodtest result (switch on|off): would 33411=, fixed 33410=, errors 33412=" (also to ts3native.log)
        public static object PetFoodTestCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("petfoodtest");
            string arm = "petfoodtest " + (what == "result" ? "result " : "force ") + "(switch " + (on ? "on" : "off") + "): ";
            if (what == "result")
            {
                string line = arm + "would 33411=" + c[kPftWould] + ", fixed 33410=" + c[kPftFast] + ", errors 33412=" + c[kPftErrors];
                DiagLine(line);
                return line;
            }
            if (what != "force") return "petfoodtest <force|result>";
            if (sPftDef == null) return arm + "Definition type not found; verdict: UNEXPECTED";
            int w0 = c[kPftWould], f0 = c[kPftFast], e0 = c[kPftErrors];
            object def = Activator.CreateInstance(sPftDef, true);
            MethodInfo test = sPftDef.GetMethod("Test", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            int n = 0, mismatch = 0, yes = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (n >= 40) break;
                if (s == null || s.HasBeenDestroyed || s.LotCurrent == null) continue;
                n++;
                bool ea = PftEaRule(PetBowl.FeedPet.GetCatDogToFeed(s).Count, PftAnyEmptyBowl(s));
                object[] args = new object[] { s, null, true, null };
                bool got = (bool)test.Invoke(def, args);
                if (got) yes++;
                if (got != ea) mismatch++;
            }
            int would = c[kPftWould] - w0, fixd = c[kPftFast] - f0, err = c[kPftErrors] - e0;
            string verdict = n == 0 || err > 0 || mismatch > 0 ? "UNEXPECTED" : !on && would > 0 ? "BROKEN" : on && fixd > 0 ? "FIXED" : "UNEXPECTED";
            return arm + n + " Sims tested, " + yes + " true, mismatches " + mismatch + "; would 33411 +" + would + ", fixed 33410 +" + fixd + ", errors 33412 +" + err + "; verdict: " + verdict;
        }
    }
}

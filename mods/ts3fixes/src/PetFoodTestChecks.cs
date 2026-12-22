using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petfoodtest harness check (docs/3301).
    public static partial class Fixes
    {
        delegate bool PftTestFn(Sim a, PetFood target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback);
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
            MethodInfo test = sPftDef.GetMethod("Test", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new Type[] { typeof(Sim), typeof(PetFood), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);  // 12-22 load: the name alone was ambiguous
            int n = 0, mismatch = 0, yes = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (n >= 40) break;
                if (s == null || s.HasBeenDestroyed || s.LotCurrent == null) continue;
                n++;
                bool ea = PftEaRule(PetBowl.FeedPet.GetCatDogToFeed(s).Count, PftAnyEmptyBowl(s));
                GreyedOutTooltipCallback tip = null;
                bool got = ((PftTestFn)Delegate.CreateDelegate(typeof(PftTestFn), def, test))(s, null, true, ref tip);  // bind-ok: EA's concrete Definition.Test (hooked: Invoke throws TargetException)
                if (got) yes++;
                if (got != ea) mismatch++;
            }
            int would = c[kPftWould] - w0, fixd = c[kPftFast] - f0, err = c[kPftErrors] - e0;
            string verdict = n == 0 || err > 0 || mismatch > 0 ? "UNEXPECTED" : !on && would > 0 ? "BROKEN" : on && fixd > 0 ? "FIXED" : "UNEXPECTED";
            return arm + n + " Sims tested, " + yes + " true, mismatches " + mismatch + "; would 33411 +" + would + ", fixed 33410 +" + fixd + ", errors 33412 +" + err + "; verdict: " + verdict;
        }
    }
}

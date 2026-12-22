using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // hhpetmsg (tuning kHhPetMsg, ON by default, EA intent, message only; docs/3807). The moving dialog says a household has
    // too many pets "with a pregnancy" when it simply has too many pets.
    //
    // [verified, decompiled Household.IsValidHousehold(IEnumerable<ISimDescription>, out string)] (GameEntryMovingModel's
    // move check) counts humans (num), pets (num2) and pregnant ones. Its human branch picks TooManySims when `num > 8`
    // and TooManySims_Pregnant otherwise; its pet branch (`num2 + num4 > 6`) copies the human test, `if (num > 8)`, so with
    // 7 pets and no pregnancy it shows TooManyPets_Pregnant. The pet branch is only reached when humans <= 8, so the plain
    // TooManyPets text is never shown.
    // Fix: in the pet branch the test is `pets > 6`, as the human branch tests humans. The verdict (valid or not) is EA's;
    // only the text changes.
    //
    // Counters: [36470] would (pregnancy text shown for a plain pet overflow, switch off), [36471] fixed, [36472] errors.
    public static partial class Fixes
    {
        const int kHpmWould = 36470, kHpmFixed = 36471, kHpmErrors = 36472;

        static void ApplyHhPetMsg()
        {
            if (!ShortcutOn("hhpetmsg")) return;
            Patch(typeof(Household), "IsValidHousehold", new Type[] { typeof(IEnumerable<ISimDescription>), typeof(string).MakeByRefType() },
                typeof(HpmHook), "ValidHook", "ValidOrig");
        }

        // Pure: is this EA's pet branch with the wrong text? (humans/pets/pregnant counts as EA counts them)
        internal static bool HpmWrongText(int humans, int humansPregnant, int pets, int petsPregnant)
        {
            return humans + humansPregnant <= 8 && pets + petsPregnant > 6 && pets > 6;
        }

        public static object HhPetMsgResult(string what)
        {
            int[] c = PatchCounters();
            string line = "hhpetmsg result (switch " + (ShortcutOn("hhpetmsg") ? "on" : "off") + "): would " + kHpmWould + "=" + c[kHpmWould]
                + ", fixed " + kHpmFixed + "=" + c[kHpmFixed] + ", errors " + kHpmErrors + "=" + c[kHpmErrors];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = HpmWrongText(2, 0, 7, 0) && !HpmWrongText(2, 0, 6, 1) && !HpmWrongText(9, 0, 7, 0) && !HpmWrongText(2, 0, 6, 0);
            return "hhpetmsg check: rows=" + rows + "; " + line;
        }

        public class HpmHook
        {
            public static bool ValidHook(IEnumerable<ISimDescription> simDescs, out string reason)
            {
                List<ISimDescription> list = simDescs != null ? new List<ISimDescription>(simDescs) : null;  // read once, as EA reads it
                bool ok = ValidOrig(list, out reason);
                if (ok || list == null) return ok;
                int[] c = PatchCounters();
                try
                {
                    int h = 0, hp = 0, p = 0, pp = 0;
                    foreach (ISimDescription d in list)
                    {
                        if (d.Species == CASAgeGenderFlags.Human) { h++; if (d.IsPregnant) hp++; }
                        else { p++; if (d.IsPregnant) pp++; }
                    }
                    if (!HpmWrongText(h, hp, p, pp)) return ok;
                    if (!ShortcutOn("hhpetmsg")) { c[kHpmWould]++; return ok; }
                    reason = Localization.LocalizeString("Ui/Caption/MovingDialog:TooManyPets");
                    c[kHpmFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHpmErrors]++; }
                return ok;
            }
            public static bool ValidOrig(IEnumerable<ISimDescription> simDescs, out string reason) { reason = null; return false; }
        }
    }
}

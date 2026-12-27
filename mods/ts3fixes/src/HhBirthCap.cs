using System;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hhbirthcap (tuning kHhBirthCap, ON by default, EA intent; docs/3803). Twins, triplets and litters are cut one short of
    // EA's 10-member cap.
    //
    // [verified, decompiled] Household.GetAllowableNumChildren(desc, desired, simCount, petCount) is called only from
    // Pregnancy.GetNumForBirth and PetPregnancy.GetNumForBirth, always with counts that already include the pregnancy (the
    // pregnant member counts 2: GetNumberOfSimsAndPets(includePregnancyInCount: true) or MiniSimDescription
    // Num*IncludingPregnant). Its species tests subtract that placeholder (`desired + simCount - 1 > 8`, `desired + petCount
    // - 1 > 6`); its total test does not (`simCount + petCount + desired > 10`). So a household of 8 members with one
    // pregnant (counts 9) gets 1 baby instead of twins, though 8 + 2 = 10 is EA's cap; litters the same.
    // Fix: the total test subtracts the placeholder too, like the species tests. Everything else is EA's: the species caps,
    // the minimum of 1, the number wanted (traits, random roll).
    //
    // Counters: [36430] would (EA cut a birth below the cap, switch off), [36431] fixed (that birth gets the babies the cap
    // allows), [36432] errors.
    public static partial class Fixes
    {
        const int kHbcWould = 36430, kHbcFixed = 36431, kHbcErrors = 36432;

        static void ApplyHhBirthCap()
        {
            if (!ShortcutOn("hhbirthcap")) return;
            Patch(typeof(Household), "GetAllowableNumChildren", new Type[] { typeof(SimDescription), typeof(int), typeof(int), typeof(int) },
                typeof(HbcHook), "AllowHook", "AllowOrig");
        }

        // Pure: EA's GetAllowableNumChildren with the total test counting the pregnancy once, as its species tests do.
        internal static int HbcAllowed(bool human, int desired, int simCount, int petCount)
        {
            if (simCount + petCount - 1 + desired > 10) desired = 10 - (simCount + petCount - 1);
            if (human) { if (desired + simCount - 1 > 8) desired = 8 - simCount + 1; }
            else if (desired + petCount - 1 > 6) desired = 6 - petCount + 1;
            return desired < 1 ? 1 : desired;
        }

        public static object HhBirthCapResult(string what)
        {
            int[] c = PatchCounters();
            string line = "hhbirthcap result (switch " + (ShortcutOn("hhbirthcap") ? "on" : "off") + "): would " + kHbcWould + "=" + c[kHbcWould]
                + ", fixed " + kHbcFixed + "=" + c[kHbcFixed] + ", errors " + kHbcErrors + "=" + c[kHbcErrors];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = HbcAllowed(true, 2, 6, 3) == 2 && HbcAllowed(true, 3, 9, 0) == 1 && HbcAllowed(true, 2, 8, 0) == 1
                && HbcAllowed(false, 3, 1, 4) == 3 && HbcAllowed(true, 1, 10, 1) == 1 && HbcAllowed(false, 4, 1, 8) == 1;
            return "hhbirthcap check: rows=" + rows + "; " + line;
        }

        public class HbcHook
        {
            public static int AllowHook(SimDescription desc, int desiredNumChilderen, int simCount, int petCount)
            {
                int ea = AllowOrig(desc, desiredNumChilderen, simCount, petCount);
                int[] c = PatchCounters();
                try
                {
                    if (desc == null) return ea;
                    int mine = HbcAllowed(desc.IsHuman, desiredNumChilderen, simCount, petCount);
                    if (mine == ea) return ea;
                    if (!ShortcutOn("hhbirthcap")) { c[kHbcWould]++; return ea; }
                    c[kHbcFixed]++;
                    return mine;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHbcErrors]++; return ea; }
            }
            public static int AllowOrig(SimDescription desc, int desiredNumChilderen, int simCount, int petCount) { return 0; }
        }
    }
}

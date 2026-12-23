using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12336 harness check. "run" and "result" change nothing; "heal" does what a load does.
    public static partial class Fixes
    {
        // SmallFinds4Check run: every hook is in, and the pure rules.
        //   result  one line per switch "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log)
        //   heal    the look at every Sim after a load, now
        public static object SmallFinds4Check(string what)
        {
            if (what == "result") return SfkqLine("sleepflagreset", kSfkqSleep) + "\n" + SfkqLine("massagetowel", kSfkqTowel) + "\n" + SfkqLine("stylist7", kSfkqStyle);
            if (what == "heal") return "smallfinds4 heal: " + SfkqHeal();
            if (what != "run") return "smallfinds4 <run|result|heal>";
            string gone = SfkqMissing(typeof(SfkqResetHook)) + SfkqMissing(typeof(SfkqGuestHook)) + SfkqMissing(typeof(SfkqStyleHook));
            bool rules = SfkqAwakeForCertain(true, 0, true) && !SfkqAwakeForCertain(true, 1, true) && !SfkqAwakeForCertain(true, 0, false) && !SfkqAwakeForCertain(false, 0, true)
                && SfkqStillInTowel(true, OutfitCategories.SkinnyDippingTowel) && SfkqStillInTowel(true, OutfitCategories.Sleepwear)
                && !SfkqStillInTowel(false, OutfitCategories.SkinnyDippingTowel) && !SfkqStillInTowel(true, OutfitCategories.Everyday)
                && SfkqChance(15f, 7, true) == 0.15f && SfkqChance(0.3f, 7, true) == 0.3f && SfkqChance(15f, 6, true) == 15f && SfkqChance(15f, 7, false) == 15f;
            return "smallfinds4 check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; rules " + (rules ? "right" : "wrong") + "; verdict: " + (gone.Length == 0 && rules ? "OK" : "UNEXPECTED");
        }

        static string SfkqMissing(System.Type hook) { return EpSwapCount(hook) > 0 ? "" : " " + hook.Name; }

        static string SfkqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}

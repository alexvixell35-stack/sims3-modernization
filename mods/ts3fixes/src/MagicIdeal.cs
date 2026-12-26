using System;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // magicideal (kMagicIdeal, docs/6201), ON by default (EA bug fix) [verified, decompiled]: Motive.GetIdealMotiveValue is the value
    //   every "fill the needs" path uses (SetMax, ForceSetMax, MaxEverything, DisableMotive, FreezeDecayEverythingExcept). It
    //   returns Tuning.Max for all motives but Temperature (0), Juiced and UniversityStudy (Tuning.Min). MagicFatigue also runs the
    //   other way (-100 is full magic, +100 gives Depleted Magic), but EA left it out, so Make Needs Static, being frozen solid,
    //   Heart of Gold and others empty a witch's magic. Fix: Tuning.Min for MagicFatigue too, in that one method. The other motives
    //   of the shipped Motives XML were checked: none else is reversed. Counters [51020] would, [51021] fixed, [51022] errors.
    //   Applies to all Sims (docs/1024). No tuning value changes. 51023-51039 spare.
    public static partial class Fixes
    {
        const int kMgiWould = 51020, kMgiFixed = 51021, kMgiErrors = 51022;

        static void ApplyMagicIdeal()
        {
            if (ShortcutOn("magicideal")) Patch(typeof(Motive), "GetIdealMotiveValue", Type.EmptyTypes, typeof(MgiHook), "IdealHook", "IdealOrig");
        }

        // Pure: the ideal value of a motive EA gave the wrong end of its range.
        internal static float MgiIdeal(bool magic, float ea, float min) { return magic ? min : ea; }

        public class MgiHook
        {
            public float IdealHook()
            {
                float ea = IdealOrig();
                Motive m = (Motive)(object)this;
                if (m.Commodity != CommodityKind.MagicFatigue) return ea;
                int[] c = PatchCounters();
                try
                {
                    if (m.Tuning == null) return ea;
                    if (!ShortcutOn("magicideal")) { c[kMgiWould]++; return ea; }
                    c[kMgiFixed]++;
                    return MgiIdeal(true, ea, m.Tuning.Min);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMgiErrors]++; return ea; }
            }
            public float IdealOrig() { return 0f; }
        }

        // MagicIdealCheck run: the pure rows; result: one line "magicideal result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire). Read-only.
        public static object MagicIdealCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("magicideal");
            if (what == "result")
            {
                string line = "magicideal result (switch " + (on ? "on" : "off") + "): would " + kMgiWould + "=" + c[kMgiWould] + ", fixed " + kMgiFixed + "=" + c[kMgiFixed]
                    + ", errors " + kMgiErrors + "=" + c[kMgiErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "magicideal <run|result>";
            bool rows = MgiIdeal(true, 100f, -100f) == -100f && MgiIdeal(false, 100f, -100f) == 100f && MgiIdeal(false, 0f, -100f) == 0f;
            return "magicideal check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}

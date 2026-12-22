using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // simbuilderdispose harness check and forced repro (docs/4202).
    public static partial class Fixes
    {
        // SimBuilderDisposeCheck run: pure rows of the note rule; result: one counter line (also to ts3native.log).
        //   "simbuilderdispose result (switch on|off): would 38832=, fixed 38830=, errors 38831="
        public static object SimBuilderDisposeCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "simbuilderdispose result (switch " + (ShortcutOn("simbuilderdispose") ? "on" : "off") + "): would 38832=" + c[kSbdWould]
                    + ", fixed 38830=" + c[kSbdFixed] + ", errors 38831=" + c[kSbdErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "simbuilderdispose <run|result>";
            bool rows = SbdNote(1, kSbdUniform, "OccultManager.CreateOutfit_MummyInstance", false)
                && !SbdNote(0, kSbdUniform, "OccultManager.CreateOutfit_MummyInstance", false)
                && !SbdNote(1, kSbdUniform, "OccultManager.CreateOutfit_MummyInstance", true)
                && !SbdNote(1, kSbdService, "CASCore.CommitBuilder_Everyday0", false)
                && !SbdNote(1, kSbdGto, "Aging_AnnLee", false) && !SbdNote(1, null, "Service_x", false);
            return "simbuilderdispose check (switch " + (ShortcutOn("simbuilderdispose") ? "on" : "off") + ", hooks " + (sSbdReady ? "in" : "not in")
                + ", depth " + sSbdDepth + ", held " + sSbdHeld.Count + "): rows=" + rows + "; verdict: " + (rows && sSbdDepth == 0 ? "OK" : "UNEXPECTED");
        }

        // Forced repro simbuilderdispose-force (reflect_call Ts3Fixes.Fixes.SimBuilderDisposeForce):
        //   setup   nothing to set up (the mummy uniform of EP1 is the input); remembers nothing.
        //   trigger EA's own OccultBaseClass.CreateUniform with the adult male mummy uniform (the call OccultMummy makes), counters
        //           around this one synchronous call; the cached outfit it returns is released again (SimOutfit.Uncache).
        //   read    "simbuilderdispose force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; BROKEN = the builder was left to the
        //           finalizer (would up), FIXED = disposed on return (fixed up).
        static int[] sSbfBase, sSbfAfter;
        const BindingFlags kSbfAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static string SbfName()
        {
            MethodInfo m = typeof(OccultMummy).GetMethod("CreateUniformName", kSbfAll, null, new Type[] { typeof(CASAgeGenderFlags), typeof(CASAgeGenderFlags) }, null);
            return m == null ? null : m.Invoke(null, new object[] { CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male }) as string;
        }
        static bool sSbfValid;

        public static string SimBuilderDisposeForce(string op)
        {
            if (op == "setup")
            {
                sSbfAfter = null;
                if (!sSbdReady) return "simbuilderdispose force: hooks not in (package built with kSimBuilderDispose False)";
                string n = SbfName();
                return n == null ? "simbuilderdispose force: OccultMummy.CreateUniformName not found" : "simbuilderdispose force setup: mummy uniform " + n;
            }
            if (op == "trigger")
            {
                sSbfBase = (int[])PatchCounters().Clone();
                MethodInfo cu = typeof(OccultBaseClass).GetMethod("CreateUniform", kSbfAll, null,
                    new Type[] { typeof(string), typeof(CASAgeGenderFlags), typeof(ProductVersion), typeof(CASSkinTones), typeof(float) }, null);
                string n = SbfName();
                SimOutfit o = cu == null || n == null ? null : cu.Invoke(null, new object[] { n, CASAgeGenderFlags.Adult, ProductVersion.EP1, CASSkinTones.NoSkinTone, 0f }) as SimOutfit;
                sSbfAfter = (int[])PatchCounters().Clone();
                sSbfValid = o != null && o.IsValid;
                if (o != null) o.Uncache();
                return "simbuilderdispose force trigger: CreateUniform outfit " + (sSbfValid ? "valid" : "invalid");
            }
            if (op != "read") return "simbuilderdispose force: op setup|trigger|read";
            if (sSbfAfter == null) return "simbuilderdispose force: run op trigger before read";
            int would = sSbfAfter[kSbdWould] - sSbfBase[kSbdWould], fixd = sSbfAfter[kSbdFixed] - sSbfBase[kSbdFixed], err = sSbfAfter[kSbdErrors] - sSbfBase[kSbdErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            string line = "simbuilderdispose force (switch " + (ShortcutOn("simbuilderdispose") ? "on" : "off") + "): CreateUniform mummy outfit "
                + (sSbfValid ? "valid" : "invalid") + "; builders left to the finalizer " + would + ", disposed " + fixd + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            return line;
        }
    }
}

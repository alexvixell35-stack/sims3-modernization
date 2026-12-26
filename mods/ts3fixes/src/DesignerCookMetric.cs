using System;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // designercookmetric (tuning kDesignerCookMetric, off by default; docs/2226).
    // EA bug fix in Ambitions' Architect (interior designer) profession.
    //
    // [verified, IL via ilspycmd] InteriorDesigner+Renovation.Metric_Trait_NaturalCook adds
    // CalculateMetricPointsForTypeExcludingCheapObjects(IFoodPrepObject, kMetricNaturalCookPointsAwardedPerNonCheapFoodPrepObject)
    // and CalculateMetricPointsForTypeExcludingCheapObjects(ICookingAppliance, kMetricNaturalCookPointsAwardedPerNonCheapFoodPrepObject):
    // the second call passes the food-prep tunable again (IL_0020 ldsfld ...FoodPrepObject). Its own tunable,
    // kMetricNaturalCookPointsAwardedPerNonCheapCookingAppliance ("Metric Points added per non-cheap cooking appliance",
    // 100 in EA's XML; food prep is 50), is read nowhere. A Natural Cook client's renovation gets half the points EA tuned for
    // every non-cheap stove, microwave or grill. Fix: the same two calls with the cooking-appliance tunable on the second one.
    // The method is reached only through EA's reflection lookup (Renovation.GetTraitMetricMethod), so the swap is the only
    // entry. An EA bug fix with no teleport, fake or save change, so it applies to every renovation (CLAUDE.md).
    //
    // Counters: [12200] Natural Cook metrics computed with the cooking-appliance points, [12201] left to EA (switch off),
    // [12202] errors (EA's method used), [12203] metrics the fix changed (a non-cheap cooking appliance was scored).
    // DesignerCookMetricCheck("result") logs them; forced repro designercookmetric-force (agent step designercook_force).
    public static partial class Fixes
    {
        const BindingFlags kDcmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sDcmType = typeof(InteriorDesigner.Renovation);
        static readonly MethodInfo sDcmCalc = sDcmType.GetMethod("CalculateMetricPointsForTypeExcludingCheapObjects", kDcmAll, null, new Type[] { typeof(Type), typeof(float) }, null);
        static readonly FieldInfo sDcmPrep = sDcmType.GetField("kMetricNaturalCookPointsAwardedPerNonCheapFoodPrepObject", kDcmAll);
        static readonly FieldInfo sDcmCook = sDcmType.GetField("kMetricNaturalCookPointsAwardedPerNonCheapCookingAppliance", kDcmAll);

        internal static string DcmMissing()
        {
            string m = "";
            if (sDcmCalc == null) m += "CalculateMetricPointsForTypeExcludingCheapObjects ";
            if (sDcmPrep == null || sDcmCook == null) m += "NaturalCook metric tunables ";
            return m.Trim();
        }

        static void ApplyDesignerCookMetric()
        {
            if (!ShortcutOn("designercookmetric")) return;  // swapped only when on at load
            string m = DcmMissing();
            if (m.Length > 0) { AppliedLog().Add("designercookmetric: members not found (" + m + "), not patched"); return; }
            Patch(sDcmType, "Metric_Trait_NaturalCook", Type.EmptyTypes, typeof(DcmHook), "CookHook", "CookOrig");
        }

        // Agent check (repro designercookmetric-force): one line, also to ts3native.log.
        public static string DesignerCookMetricCheck(string op)
        {
            if (op != "result") return "designercookmetric <result>";
            int[] c = PatchCounters();
            string line = "designercookmetric result (switch " + (ShortcutOn("designercookmetric") ? "on" : "off") + "): would 12201=" + c[12201]
                + ", fixed 12200=" + c[12200] + ", errors 12202=" + c[12202] + ", changed 12203=" + c[12203];
            DiagLine(line);
            return line;
        }

        public class DcmHook
        {
            public float CookHook()
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("designercookmetric")) { c[12201]++; return CookOrig(); }
                try
                {
                    object self = this;
                    float prepPts = (float)sDcmPrep.GetValue(null), cookPts = (float)sDcmCook.GetValue(null);
                    float prep = (float)sDcmCalc.Invoke(self, new object[] { typeof(IFoodPrepObject), prepPts });
                    float cook = (float)sDcmCalc.Invoke(self, new object[] { typeof(ICookingAppliance), DesignerCookMetricCore.PointsPerCookingAppliance(true, prepPts, cookPts) });
                    c[12200]++;
                    if (cook != 0f && cookPts != prepPts) c[12203]++;
                    return prep + cook;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[12202]++; }
                return CookOrig();
            }

            public float CookOrig() { return 0f; } // InteriorDesigner+Renovation.Metric_Trait_NaturalCook
        }
    }
}

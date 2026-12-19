using System;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // xpskillcap / xpskillcaphh (docs/2125, default off). EA bug fix [verified, decompiled + ilspycmd].
    //
    // XpBasedCareer.ApplyXpBasedCareerModifiers (every active-career XP gain) sums 1 + each contributing skill's
    // XP_Gain_Multiplier_Contribution, then: `if (num > 1 + Max) num = Max;`. With EA's ActiveCareers data (Max 0.3 from
    // the default row, 0.015-0.25 per skill level) only a career with two contributing skills can pass 1.3: a Firefighter
    // with Athletic and Handiness high (e.g. 9 and 8) gets job XP x0.3 where EA meant x1.3.
    // Fix: when that branch would fire, the method's result is computed with 1 + Max (EA's Entrepreneurial Mind factor
    // kept); every other call runs the game's body. xpskillcap: Sims outside the player's household; xpskillcaphh: the
    // household (career XP is save data). Swapped only when one of them is on at load (ApplyTuned).
    // Counters: [10450] calls that hit the cap branch, [10451] fixed, [10452] household exempt, [10453] errors.
    public static partial class Fixes
    {
        const int kXscHit = 10450, kXscFixed = 10451, kXscExempt = 10452, kXscErrors = 10453;
        static readonly FieldInfo sXscSkill = typeof(SkillContribution).GetField("SkillName", kInstAll);
        static readonly FieldInfo sXscMult = typeof(SkillContribution).GetField("XpMultiplierContribution", kInstAll);
        static bool sXscSwapped;
        static string sXscLastError = "";

        static void ApplyXpSkillCap()
        {
            if (!ShortcutOn("xpskillcap") && !ShortcutOn("xpskillcaphh")) return;  // the swap only when on at load
            if (sXscSkill == null || sXscMult == null) { AppliedLog().Add("xpskillcap: SkillContribution fields not found, not patched"); return; }
            sXscSwapped = Patch(typeof(XpBasedCareer), "ApplyXpBasedCareerModifiers", new Type[] { typeof(float).MakeByRefType(), typeof(bool) },
                typeof(XpSkillCapHook), "ModHook", "ModOrig");
            if (!sXscSwapped) AppliedLog().Add("xpskillcap: not found: XpBasedCareer.ApplyXpBasedCareerModifiers");
        }

        public class XpSkillCapHook
        {
            public void ModHook(ref float xp, bool fromSkillGain)
            {
                XpBasedCareer car = (object)this as XpBasedCareer;
                if (car == null || fromSkillGain && !XpBasedCareer.kApplyXpBonusFromSkillLevelToXpEarnedFromSkillGain) { ModOrig(ref xp, fromSkillGain); return; }
                int[] c = PatchCounters();
                bool applied = false;
                try
                {
                    SimDescription d = car.OwnerDescription;
                    XpBasedCareerStaticData sd = car.GetOccupationStaticDataForXpBasedCareer();
                    if (d == null || sd == null || sd.SkillContributions == null || d.SkillManager == null) { ModOrig(ref xp, fromSkillGain); return; }
                    float sum = 1f;
                    foreach (SkillContribution sc in sd.SkillContributions)
                    {
                        if (sc == null) continue;
                        int level = d.SkillManager.GetSkillLevel((SkillNames)sXscSkill.GetValue(sc));
                        float[] m = sXscMult.GetValue(sc) as float[];
                        if (level >= 0 && m != null && level < m.Length) sum += m[level];
                    }
                    float cap = sd.XpGainMultiplierFromSkillContributionMax;
                    int dec = XpSkillCapCore.Decide(sum, cap, ShortcutOn("xpskillcap"), ShortcutOn("xpskillcaphh"), IsPlayerDesc(d));
                    if (dec == XpSkillCapCore.kGame) { ModOrig(ref xp, fromSkillGain); return; }
                    c[kXscHit]++;
                    if (dec == XpSkillCapCore.kExempt) { c[kXscExempt]++; ModOrig(ref xp, fromSkillGain); return; }
                    float f = XpSkillCapCore.Meant(sum, cap);
                    if (d.HasTrait(TraitNames.EntrepreneurialMind)) f *= TraitTuning.EntrepreneurialMindXPMultiplier;
                    applied = true;
                    xp *= f;
                    c[kXscFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    if (c[kXscErrors]++ < 3) { sXscLastError = e.GetType().Name + ": " + e.Message; DiagLine("xpskillcap: error " + sXscLastError); }
                    if (!applied) ModOrig(ref xp, fromSkillGain);
                }
            }
            public void ModOrig(ref float xp, bool fromSkillGain) { }  // receives XpBasedCareer.ApplyXpBasedCareerModifiers's original body
        }

        // XpSkillCapCheck run: the cap rule on EA's numbers (offline-equal) plus the counters. result: counters.
        public static object XpSkillCapCheck(string what)
        {
            if (what == "result") return XscCounters();
            bool ok = XpSkillCapCore.Decide(1.45f, 0.3f, true, true, false) == XpSkillCapCore.kFix
                && Math.Abs(XpSkillCapCore.Meant(1.45f, 0.3f) - 1.3f) < 1e-4f
                && XpSkillCapCore.Decide(1.25f, 0.3f, true, true, true) == XpSkillCapCore.kGame
                && XpSkillCapCore.Decide(1.45f, 0.3f, true, false, true) == XpSkillCapCore.kExempt;
            return "XpSkillCapCheck run: rules " + (ok ? "ok" : "WRONG") + "; " + XscCounters();
        }

        static string XscCounters()
        {
            int[] c = PatchCounters();
            return "xpskillcap (" + (ShortcutOn("xpskillcap") ? "on" : "off") + ", hh " + (ShortcutOn("xpskillcaphh") ? "on" : "off") + ", swapped " + sXscSwapped
                + "): cap branch " + c[kXscHit] + ", fixed " + c[kXscFixed] + ", household exempt " + c[kXscExempt] + ", errors " + c[kXscErrors]
                + (sXscLastError.Length > 0 ? " (last " + sXscLastError + ")" : "");
        }
    }
}

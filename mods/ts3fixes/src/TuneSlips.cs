using System;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Five shipped tuning values that are slips (docs/12352), all ON by default. No tuning file changes. The number EA
    // meant is our reading each time; the evidence is in the doc. Each fix acts only while the slip is still in the value,
    // so a tuning mod that repaired or replaced it keeps its own.
    //   conjureapplecrit [118051-118053] ConjureApple.kChanceToCriticalFailConjuring 0.33, 0.1, 0.9, 0.8 ... 0.1: levels
    //                    2-10 lost a zero; a tenth of each is used
    //   botshopprice     [118054-118056] BotShopRegister.kSaleProbabilityValueXValues ends in 400, the two sibling
    //                    registers in 4000: the value curve gets the sibling's points
    //   surftopskill     [118057-118059] SurfArea.kChanceToFail level 10 (0.5) is above level 9 (0.1): level 9's is used
    //   gradgnomestudy   [118060-118062] GraduationGnome adds 3 to a study multiplier of 0.5 - 2: AcademicCourse's own
    //                    values for the same gnome (0.25 / 0.5) are used
    //   feelingbluemusic [118063-118066] Feeling Blue adds its multiplier (1.25) to a sum that starts at 1: 1 comes off
    //                    when the gain is read; the saved sum is never written, so nothing can be left behind in a save
    // Counters per switch: would (switch off, EA's value used), fixed, errors; [118066] Feeling Blue held, its amount not in the sum.
    // The list and curve fixes put a corrected copy into EA's static right before EA's method reads it and put EA's own
    // object back when the switch is off. A static set by anybody else later is taken as the new original.
    public static partial class Fixes
    {
        const int kTslApple = 118051, kTslBot = 118054, kTslSurf = 118057, kTslGnome = 118060, kTslBlue = 118063, kTslBlueGuard = 118066;
        const float kTslBlueShipped = 1.25f;
        const BindingFlags kTslStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static readonly FieldInfo sTslAppleF = typeof(TraitFunctions.ConjureApple).GetField("kChanceToCriticalFailConjuring", kTslStatic);
        static readonly FieldInfo sTslSurfF = typeof(SurfArea).GetField("kChanceToFail", kTslStatic);
        static readonly FieldInfo sTslBotCurve = typeof(BotShopRegister).GetField("sValueVsSaleChanceCurve", kTslStatic);
        static readonly FieldInfo sTslBotX = typeof(BotShopRegister).GetField("kSaleProbabilityValueXValues", kTslStatic);
        static readonly FieldInfo sTslBotY = typeof(BotShopRegister).GetField("kSaleProbabilityValueYValues", kTslStatic);
        static readonly FieldInfo sTslShopX = typeof(ConsignmentRegister).GetField("kSaleProbabilityValueXValues", kTslStatic);
        static readonly FieldInfo sTslPotionX = typeof(PotionShopConsignmentRegister).GetField("kSaleProbabilityValueXValues", kTslStatic);
        static readonly FieldInfo sTslBlueF = typeof(BuffFeelingBlue).GetField("kSkillGainModifierFeelingBlue", kTslStatic);
        static readonly Type sTslSurfRun = typeof(SurfArea).GetNestedType("Surf", BindingFlags.NonPublic | BindingFlags.Public);

        // what stands in the static when it is not ours, and our copy of it (null = none made)
        static float[] sTslAppleEa, sTslAppleOwn, sTslSurfEa, sTslSurfOwn;
        static Curve sTslBotEa, sTslBotOwn;
        static string sTslMissing = "";

        static void ApplyTuneSlips()
        {
            string miss = "";
            if (sTslAppleF == null || !Patch(typeof(TraitFunctions.ConjureApple), "Run", Type.EmptyTypes, typeof(TslAppleHook), "RunHook", "RunOrig")) miss += "conjureapplecrit ";
            if (sTslBotCurve == null || sTslBotX == null || sTslBotY == null || sTslShopX == null || sTslPotionX == null
                || !Patch(typeof(BotShopRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(TslBotHook), "AlarmHook", "AlarmOrig")) miss += "botshopprice ";
            if (sTslSurfF == null || sTslSurfRun == null || !Patch(sTslSurfRun, "Run", Type.EmptyTypes, typeof(TslSurfHook), "RunHook", "RunOrig")) miss += "surftopskill ";
            if (!Patch(typeof(GraduationGnome), "GetGraduationGnomeStudyMultiplier", new Type[] { typeof(Sim) }, typeof(TslGnomeHook), "GnomeHook", "GnomeOrig")) miss += "gradgnomestudy ";
            if (sTslBlueF == null || !Patch(typeof(Skill), "ComputeSkillGainMod", Type.EmptyTypes, typeof(TslBlueHook), "GainHook", "GainOrig")) miss += "feelingbluemusic ";
            sTslMissing = miss.Trim();
            if (sTslMissing.Length > 0) AppliedLog().Add("tuneslips: not in: " + sTslMissing);
        }

        // ---- rules (pure) ---------------------------------------------------------------------------------------------
        // Conjure Apple, critical failure by level 0-10: null = the slip is not there. The slip: level 2 is above level 1,
        // the rest falls from there, and a tenth of level 2 fits below level 1.
        internal static float[] TslAppleRule(float[] v)
        {
            if (v == null || v.Length != 11 || v[1] <= 0f || v[2] <= v[1] || v[2] > v[1] * 10f) return null;
            for (int i = 3; i < 11; i++) if (v[i] > v[i - 1]) return null;
            float[] r = (float[])v.Clone();
            for (int i = 2; i < 11; i++) r[i] = v[i] / 10f;
            return r;
        }

        // Surfing, fall chance per loop by level 0-10: level 10 above level 9 after nine falling steps.
        internal static float[] TslSurfRule(float[] v)
        {
            if (v == null || v.Length != 11 || v[10] <= v[9]) return null;
            for (int i = 1; i < 10; i++) if (v[i] > v[i - 1]) return null;
            float[] r = (float[])v.Clone();
            r[10] = v[9];
            return r;
        }

        // Bot shop, X points of the value curve: only the last one is out of order, and the sibling's list is the same but
        // for that one and rises all the way.
        internal static float[] TslBotRule(float[] x, float[] sibling)
        {
            if (x == null || sibling == null || x.Length < 3 || x.Length != sibling.Length) return null;
            int n = x.Length;
            if (x[n - 1] >= x[n - 2] || sibling[n - 1] <= sibling[n - 2]) return null;
            for (int i = 0; i < n - 1; i++) if (x[i] != sibling[i] || (i > 0 && x[i] <= x[i - 1])) return null;
            return (float[])sibling.Clone();
        }

        // Study multiplier part of the gnome: EA's own class value instead of one above 1 (0 = no value to use).
        internal static float TslGnomeRule(float ea, float inClass) { return ea > 1f && inClass > 0f && inClass < ea ? inClass : ea; }

        // Musical skill gain with Feeling Blue: 1 off, EA's floor of 0 kept.
        internal static float TslBlueRule(float gain) { return gain <= 0f ? gain : Math.Max(0f, gain - 1f); }

        // ---- the two lists and the curve ------------------------------------------------------------------------------
        static void TslList(string sw, int slot, FieldInfo f, bool apple, ref float[] ea, ref float[] own)
        {
            try
            {
                float[] now = f.GetValue(null) as float[];
                if (now == null) return;
                if (!object.ReferenceEquals(now, own)) { ea = now; own = null; }
                float[] want = apple ? TslAppleRule(ea) : TslSurfRule(ea);
                if (want == null || !ShortcutOn(sw))
                {
                    if (!object.ReferenceEquals(now, ea)) f.SetValue(null, ea);
                    if (want != null) PatchCounters()[slot]++;
                    return;
                }
                own = want;
                f.SetValue(null, own);
                PatchCounters()[slot + 1]++;
            }
            catch (Exception) { PatchCounters()[slot + 2]++; }
        }

        static void TslBot()
        {
            try
            {
                Curve now = sTslBotCurve.GetValue(null) as Curve;
                if (now == null) return;
                if (!object.ReferenceEquals(now, sTslBotOwn)) { sTslBotEa = now; sTslBotOwn = null; }
                float[] x = sTslBotX.GetValue(null) as float[], y = sTslBotY.GetValue(null) as float[];
                float[] want = TslBotRule(x, sTslShopX.GetValue(null) as float[]) ?? TslBotRule(x, sTslPotionX.GetValue(null) as float[]);
                if (want == null || y == null || y.Length != want.Length || !ShortcutOn("botshopprice"))
                {
                    if (!object.ReferenceEquals(now, sTslBotEa)) sTslBotCurve.SetValue(null, sTslBotEa);
                    if (want != null) PatchCounters()[kTslBot]++;
                    return;
                }
                sTslBotOwn = new Curve(want, y);
                sTslBotCurve.SetValue(null, sTslBotOwn);
                PatchCounters()[kTslBot + 1]++;
            }
            catch (Exception) { PatchCounters()[kTslBot + 2]++; }
        }

        public class TslAppleHook
        {
            // EA reads the list at the start of Run, before anything in it waits
            public bool RunHook() { TslList("conjureapplecrit", kTslApple, sTslAppleF, true, ref sTslAppleEa, ref sTslAppleOwn); return RunOrig(); }
            public bool RunOrig() { return false; } // receives TraitFunctions.ConjureApple.Run's body
        }

        public class TslSurfHook
        {
            // EA reads the list in every loop while surfing
            public bool RunHook() { TslList("surftopskill", kTslSurf, sTslSurfF, false, ref sTslSurfEa, ref sTslSurfOwn); return RunOrig(); }
            public bool RunOrig() { return false; } // receives SurfArea.Surf.Run's body
        }

        public class TslBotHook
        {
            // on top of consignskillcurve's hook (DeadTuning.cs), which sets another curve of the same class
            public static void AlarmHook() { TslBot(); AlarmOrig(); }
            public static void AlarmOrig() { } // receives BotShopRegister.OnDailyAlarm's body (EA's, or consignskillcurve's hook)
        }

        // ---- gradgnomestudy -------------------------------------------------------------------------------------------
        public class TslGnomeHook
        {
            public static float GnomeHook(Sim sim)
            {
                float ea = GnomeOrig(sim);
                try
                {
                    if (ea <= 1f) return ea;   // no gnome, or a value that fits
                    float v = TslGnomeRule(ea, AcademicCourse.GetGraduationGnomeStudyModifier(sim));
                    if (v == ea) return ea;
                    if (!ShortcutOn("gradgnomestudy")) { PatchCounters()[kTslGnome]++; return ea; }
                    PatchCounters()[kTslGnome + 1]++;
                    return v;
                }
                catch (Exception) { PatchCounters()[kTslGnome + 2]++; return ea; }
            }
            public static float GnomeOrig(Sim sim) { return 0f; } // receives GraduationGnome.GetGraduationGnomeStudyMultiplier's body
        }

        // ---- feelingbluemusic -----------------------------------------------------------------------------------------
        public class TslBlueHook
        {
            public float GainHook()
            {
                float r = GainOrig();
                try
                {
                    Skill sk = (Skill)(object)this;
                    if (r <= 0f || !sk.HasCategory(SkillCategory.Musical)) return r;
                    SimDescription o = sk.SkillOwner;
                    Sim s = o == null ? null : o.CreatedSim;
                    BuffManager bm = s == null ? null : s.BuffManager;
                    if (bm == null || o.SkillManager == null || !bm.HasElement(BuffNames.FeelingBlue)) return r;
                    float mult = (float)sTslBlueF.GetValue(null);
                    if (Math.Abs(mult - kTslBlueShipped) > 0.0005f) return r;   // a tuning mod's value stays as it is
                    BuffTransformation.BuffTransformationInstance bi = bm.GetElement(BuffNames.FeelingBlue) as BuffTransformation.BuffTransformationInstance;
                    if (bi == null || !bi.EffectsApplied) return r;             // EA adds the amount only after the change of clothes
                    if (o.SkillManager.GetSkillGainModifier(sk.Guid) < mult - 0.001f) { PatchCounters()[kTslBlueGuard]++; return r; }
                    if (!ShortcutOn("feelingbluemusic")) { PatchCounters()[kTslBlue]++; return r; }
                    PatchCounters()[kTslBlue + 1]++;
                    return TslBlueRule(r);
                }
                catch (Exception) { PatchCounters()[kTslBlue + 2]++; return r; }
            }
            public float GainOrig() { return 0f; } // receives Skill.ComputeSkillGainMod's body (EA's, or another hook of ours)
        }
    }
}

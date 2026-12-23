using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Dead tuning fixes (docs/2024). Four EA defects where a tunable or a method exists and nothing reads it, or the
    // wrong one is read. Each has a base switch (default on, never a household, selected or unknown-scope Sim) and an
    // `...hh` switch (default on: each is an EA bug and the fix uses EA's own tunables) that widens it to those Sims.
    // simler90's core and objects DLL have the same code in the places marked [s90 same]. Rules: DeadTuningCore.cs,
    // tools/selftest/deadtuning. The tunables are read when used, so XML tuning and tuning mods apply.
    // Counters (PatchCounters, block 21920-21959): consignskillcurve [21920] would (a daily alarm installed EA's curve while
    // the skill arrays were usable: switch off) / [21921] fixed (skill curve installed; every roll is a household Sim) /
    // [21922] errors; studybuffbonus [21923] would / [21924] fixed NPC / [21925] fixed household / [21926] errors;
    // geniusiqboost [21927] would / [21928] fixed NPC / [21929] fixed household / [21930] errors; lunacychance [21931] would
    // / [21932] fixed NPC / [21933] fixed household / [21934] errors. "would" = the same read-only detection as on, with
    // the switch off for the Sim's scope: EA's value kept. The motive hook is shared: its catch counts 21926 and 21930.
    // Check: DeadTuningCheck (consign / status / result-<switch>).
    //
    // 1. consignskillcurve / consignskillcurvehh [verified, decompiled; s90 same, ILSpy on all three InitializeData]
    //    ConsignmentRegister, BotShopRegister and PotionShopConsignmentRegister build sSkillVsSaleChanceCurve from
    //    kSaleProbabilityFrequencyXValues / YValues (the "consign attempts" arrays). kSaleProbabilitySkillXValues /
    //    YValues have no reader. GetChanceOfSale adds kSaleProbabilitySkillWeight * curve(Consignment skill level), so
    //    with the code defaults the skill term falls from 0.175 at level 0 to 0.025 at level 5; EA's skill arrays give
    //    0.025 to 0.225. GetChanceOfSale has one caller per register, OnDailyAlarm, and it rolls only for Sims of the
    //    active household: the base switch alone changes nothing here, both switches are needed.
    //    Fix: a hook before each OnDailyAlarm sets the curve from the skill arrays (switches on, arrays usable); off it
    //    leaves the curve as it is (consignmentskillcurve, docs/587 EP3 8.2, repairs the same curve at InitializeData).
    // 2. studybuffbonus / studybuffbonushh [dead tunables verified; where EA meant the bonus: inferred]
    //    BuffStudiousStudier (+0.2), BuffStudyHolic (+0.4) and BuffStudyFatigue (-0.2) each have
    //    kBonusToAcademicPerformanceMotive, "Added bonus to the AcademicPerformance Motive multiplier when the Sim has
    //    this buff", with no reader. AcademicTextBook's SetupInteractionTones adds a local that is always 0 to its three
    //    tone multipliers. Fix: a hook on InteractionInstance.SetMotiveMultiplier(CommodityKind, float) adds the bonus
    //    of each such buff the actor has when the commodity is AcademicPerformance and the interaction is a class
    //    (AcademicCourse.AttendUniversityClassInRabbitHole, tests included) or offers an AcademicStudyTone (textbook,
    //    computer, phone). In class the bonus takes EA's course load and term length factors, and a buff that EA's own
    //    kBuffsThatModifyAcademic list already covers is skipped. The sum never goes below 0.
    // 3. geniusiqboost / geniusiqboosthh [dead multiplier verified; the sites: inferred from the tunable's comment]
    //    BuffGeniusIQ.kPerformanceGainMultiplier (1.15, "Performance multiplier boost to Sim in class and studying for
    //    tests") is read only by BuffInstanceGeniusIQ.GetPerformanceBoostSimStudying, which has no caller. Fix: the
    //    same hook multiplies the AcademicPerformance multiplier by it at the same sites while the Sim has the buff.
    //    kTeenPerformanceGainMultiplier is not wired (docs/2024).
    // 4. lunacychance / lunacychancehh [verified, decompiled; s90 same]
    //    BuffLunacy.AddRandomSocial rolls RandomChance01(0.33f) for the solo freak out; kChanceFreakOutSocial (code
    //    default 0.5) has no reader. Fix: EA's method runs; while it runs, the first RandomChance01(0.33f) on the sim
    //    thread rolls the tunable (a scoped hook on RandomUtil.RandomChance01). A tuned value of 0.33 runs EA's as it is.
    public static partial class Fixes
    {
        static int sDtnErrors;  // of v0.3.6, used only by the kept released bodies
        static int sDtnLunacy;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sDtnTones = typeof(InteractionInstance).GetField("mAvailableTones", kInstAll);
        static readonly FieldInfo sDtnLunActor = typeof(BuffLunacy).GetField("mActorSim", kInstAll);
        static readonly Type[] kDtnRegisters = { typeof(ConsignmentRegister), typeof(BotShopRegister), typeof(PotionShopConsignmentRegister) };
        static readonly string[] kDtnRegisterFields = { "sSkillVsSaleChanceCurve", "kSaleProbabilitySkillXValues", "kSaleProbabilitySkillYValues", "kSaleProbabilityFrequencyXValues", "kSaleProbabilityFrequencyYValues" };
        const int kDtnConWould = 21920, kDtnConFixed = 21921, kDtnConErr = 21922;
        const int kDtnStuWould = 21923, kDtnStuNpc = 21924, kDtnStuHh = 21925, kDtnStuErr = 21926;
        const int kDtnGenWould = 21927, kDtnGenNpc = 21928, kDtnGenHh = 21929, kDtnGenErr = 21930;
        const int kDtnLunWould = 21931, kDtnLunNpc = 21932, kDtnLunHh = 21933, kDtnLunErr = 21934;
        static string sDtnMissing = "";

        static void ApplyDeadTuning()
        {
            string miss = (sDtnTones == null ? "InteractionInstance.mAvailableTones " : "") + (sDtnLunActor == null ? "BuffLunacy.mActorSim " : "");
            foreach (Type reg in kDtnRegisters)
            {
                bool all = true;
                foreach (string f in kDtnRegisterFields)
                    if (DtnStatic(reg, f) == null) { all = false; miss += reg.Name + "." + f + " "; }
                if (all) Patch(reg, "OnDailyAlarm", Type.EmptyTypes, typeof(DtnConsignHook), reg.Name + "Hook", reg.Name + "Orig");
            }
            sDtnMissing = miss.Trim();
            if (sDtnMissing.Length > 0) AppliedLog().Add("deadtuning: not found: " + sDtnMissing);
            if (sDtnTones != null)
                Patch(typeof(InteractionInstance), "SetMotiveMultiplier", new Type[] { typeof(CommodityKind), typeof(float) }, typeof(DtnMotiveHook), "SetHook", "SetOrig");
            if (sDtnLunActor != null)
            {
                Patch(typeof(BuffLunacy), "AddRandomSocial", Type.EmptyTypes, typeof(DtnLunacyHook), "SocialHook", "SocialOrig");
                Patch(typeof(RandomUtil), "RandomChance01", new Type[] { typeof(float) }, typeof(DtnChanceHook), "ChanceHook", "ChanceOrig");
            }
        }

        static bool DtnOn(string name, bool player) { return DeadTuningCore.Applies(ShortcutOn(name), ShortcutOn(name + "hh"), player); }

        static FieldInfo DtnStatic(Type t, string name) { return t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); }

        // ---- 1. consignskillcurve ----------------------------------------------------------------------------------
        // Before a register's daily sale rolls: the skill curve from EA's skill arrays, or EA's own (frequency arrays).
        // Every roll is for a Sim of the active household (EA's test in OnDailyAlarm), so the household rule decides.
        static void DtnConsign(Type reg)
        {
            try
            {
                float[] xs = DtnStatic(reg, "kSaleProbabilitySkillXValues").GetValue(null) as float[];
                float[] ys = DtnStatic(reg, "kSaleProbabilitySkillYValues").GetValue(null) as float[];
                bool usable = DeadTuningCore.CurveOk(xs, ys);  // read-only, the same on and off
                bool on = usable && DtnOn("consignskillcurve", true);
                if (!on)
                {
                    // Off: the curve is left as it is (EA's from InitializeData, or consignmentskillcurve's repair, docs/587
                    // EP3 8.2; writing EA's frequency curve back here undid that fix every day). would = the skill arrays are
                    // usable and the curve in place is not the skill curve.
                    if (usable && !DtnIsCurve(DtnStatic(reg, "sSkillVsSaleChanceCurve").GetValue(null) as Curve, xs, ys)) PatchCounters()[kDtnConWould]++;
                    return;
                }
                DtnStatic(reg, "sSkillVsSaleChanceCurve").SetValue(null, new Curve(xs, ys));
                PatchCounters()[kDtnConFixed]++;
            }
            catch (Exception) { PatchCounters()[kDtnConErr]++; }
        }

        // true = the curve gives ys at every xs (Fx only moves the curve's last-x cache)
        static bool DtnIsCurve(Curve c, float[] xs, float[] ys)
        {
            if (c == null) return false;
            for (int i = 0; i < xs.Length; i++) if (Math.Abs(c.Fx(xs[i]) - ys[i]) > 1e-4f) return false;
            return true;
        }

        public class DtnConsignHook
        {
            public static void ConsignmentRegisterHook() { DtnConsign(typeof(ConsignmentRegister)); ConsignmentRegisterOrig(); }
            public static void ConsignmentRegisterOrig() { } // receives ConsignmentRegister.OnDailyAlarm's original header
            public static void BotShopRegisterHook() { DtnConsign(typeof(BotShopRegister)); BotShopRegisterOrig(); }
            public static void BotShopRegisterOrig() { } // receives BotShopRegister.OnDailyAlarm's original header
            public static void PotionShopConsignmentRegisterHook() { DtnConsign(typeof(PotionShopConsignmentRegister)); PotionShopConsignmentRegisterOrig(); }
            public static void PotionShopConsignmentRegisterOrig() { } // receives PotionShopConsignmentRegister.OnDailyAlarm's original header
        }

        // ---- 2. studybuffbonus, 3. geniusiqboost -----------------------------------------------------------------------
        // true = the buff is in EA's class list (the list is used only when its three arrays have one length)
        static bool DtnInClassList(BuffNames b)
        {
            BuffNames[] l = AcademicCourse.AttendUniversityClassInRabbitHole.kBuffsThatModifyAcademic;
            float[] m = AcademicCourse.AttendUniversityClassInRabbitHole.kBuffMultipliers, c = AcademicCourse.AttendUniversityClassInRabbitHole.kBuffChanceToGetCaught;
            return l != null && m != null && c != null && l.Length == m.Length && m.Length == c.Length && Array.IndexOf(l, b) >= 0;
        }

        static bool DtnStudyTones(InteractionInstance ii)
        {
            List<Tone> l = sDtnTones.GetValue(ii) as List<Tone>;
            if (l == null) return false;
            foreach (Tone t in l) if (t is AcademicStudyTone) return true;
            return false;
        }

        // The AcademicPerformance multiplier an interaction is about to set, with the buff bonuses and the Genius IQ boost.
        static float DtnAcademic(InteractionInstance ii, float m)
        {
            Sim a = ii.InstanceActor;
            if (a == null || a.BuffManager == null) return m;
            bool inClass = ii is AcademicCourse.AttendUniversityClassInRabbitHole;
            if (!inClass && !DtnStudyTones(ii)) return m;
            bool player = IsPlayerSim(a);
            BuffManager bm = a.BuffManager;
            int[] k = PatchCounters();
            {
                // the bonus is worked out the same way on and off (read-only); off it is only counted
                float b = DeadTuningCore.BuffBonus(bm.HasElement(BuffNames.StudiousStudier), inClass && DtnInClassList(BuffNames.StudiousStudier), BuffStudiousStudier.kBonusToAcademicPerformanceMotive)
                    + DeadTuningCore.BuffBonus(bm.HasElement(BuffNames.StudyHolic), inClass && DtnInClassList(BuffNames.StudyHolic), BuffStudyHolic.kBonusToAcademicPerformanceMotive)
                    + DeadTuningCore.BuffBonus(bm.HasElement(BuffNames.StudyFatigue), inClass && DtnInClassList(BuffNames.StudyFatigue), BuffStudyFatigue.kBonusToAcademicPerformanceMotive);
                if (b != 0f && inClass)
                {
                    AcademicCareer c = a.OccupationAsAcademicCareer;
                    if (c != null) b *= DeadTuningCore.ClassScale(AcademicCourse.kCourseLoadMultipliersToAcademicPerformance, (int)c.NumberOfCoursesPerDay, AcademicCourse.kTermLengthMultipliersToAcademicPerformance, (int)AcademicCareer.sTermLengthEx);
                }
                float r = DeadTuningCore.AddBonus(m, b);
                if (r != m)
                {
                    if (!DtnOn("studybuffbonus", player)) k[kDtnStuWould]++;
                    else { k[player ? kDtnStuHh : kDtnStuNpc]++; m = r; }
                }
            }
            {
                float r = DeadTuningCore.Genius(m, bm.HasElement(BuffNames.GeniusIQ), BuffGeniusIQ.PerformanceGainMultiplier);
                if (r != m)
                {
                    if (!DtnOn("geniusiqboost", player)) k[kDtnGenWould]++;
                    else { k[player ? kDtnGenHh : kDtnGenNpc]++; m = r; }
                }
            }
            return m;
        }

        public class DtnMotiveHook
        {
            public void SetHook(CommodityKind motive, float multiplier)
            {
                if (motive == CommodityKind.AcademicPerformance)
                {
                    try { multiplier = DtnAcademic((InteractionInstance)(object)this, multiplier); }
                    catch (Exception) { int[] k = PatchCounters(); k[kDtnStuErr]++; k[kDtnGenErr]++; }
                }
                SetOrig(motive, multiplier);
            }

            // SetHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void SetHook_v036(CommodityKind motive, float multiplier)
            {
                if (motive == CommodityKind.AcademicPerformance)
                {
                    try { multiplier = DtnAcademic((InteractionInstance)(object)this, multiplier); }
                    catch (Exception) { sDtnErrors++; }
                }
                SetOrig(motive, multiplier);
            }
            public void SetOrig(CommodityKind motive, float multiplier) { } // receives InteractionInstance.SetMotiveMultiplier(CommodityKind, float)'s original header
        }

        // ---- 4. lunacychance -----------------------------------------------------------------------------------------
        // EA's AddRandomSocial always runs. With the fix on it runs armed: the first RandomUtil.RandomChance01 call with
        // EA's literal 0.33 made on the sim thread while it runs (EA's freak-out roll; the alone-on-the-lot case makes
        // none) rolls kChanceFreakOutSocial instead, through EA's RandomChance01. Every other call is EA's.
        static bool sDtnLunArmed;
        static float sDtnLunChance;

        public class DtnLunacyHook
        {
            public void SocialHook()
            {
                float k = 0.33f;
                bool own = false, player = false;
                try
                {
                    Sim a = sDtnLunActor.GetValue((object)this) as Sim;
                    k = BuffLunacy.kChanceFreakOutSocial;
                    own = a != null && a.LotCurrent != null && a.InteractionQueue != null && DeadTuningCore.LunacyOwnRoll(k);  // read-only, the same on and off
                    if (own)
                    {
                        player = IsPlayerSim(a);
                        if (!DtnOn("lunacychance", player)) { own = false; PatchCounters()[kDtnLunWould]++; }  // EA's 0.33 roll kept
                    }
                }
                catch (Exception) { PatchCounters()[kDtnLunErr]++; own = false; }
                if (!own) { SocialOrig(); return; }
                PatchCounters()[player ? kDtnLunHh : kDtnLunNpc]++;
                bool was = sDtnLunArmed;
                float wasK = sDtnLunChance;
                sDtnLunArmed = true; sDtnLunChance = k;
                try { SocialOrig(); }
                finally { sDtnLunArmed = was; sDtnLunChance = wasK; }
            }

            // SocialHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void SocialHook_v036()
            {
                float k = 0.33f;
                bool own = false;
                try
                {
                    Sim a = sDtnLunActor.GetValue((object)this) as Sim;
                    k = BuffLunacy.kChanceFreakOutSocial;
                    own = a != null && a.LotCurrent != null && a.InteractionQueue != null && DeadTuningCore.LunacyOwnRoll(k) && DtnOn("lunacychance", IsPlayerSim(a));
                }
                catch (Exception) { sDtnErrors++; own = false; }
                if (!own) { SocialOrig(); return; }
                bool was = sDtnLunArmed;
                float wasK = sDtnLunChance;
                sDtnLunArmed = true; sDtnLunChance = k;
                try { SocialOrig(); }
                finally { sDtnLunArmed = was; sDtnLunChance = wasK; }
            }
            public void SocialOrig() { } // receives BuffLunacy.AddRandomSocial's original header
        }

        public class DtnChanceHook
        {
            public static bool ChanceHook(float chance)
            {
                if (sDtnLunArmed)
                {
                    try
                    {
                        if (DeadTuningCore.LunacyTakeRoll(true, chance, OnWorker())) { sDtnLunArmed = false; chance = sDtnLunChance; }
                    }
                    catch (Exception) { PatchCounters()[kDtnLunErr]++; }
                }
                return ChanceOrig(chance);
            }

            // ChanceHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static bool ChanceHook_v036(float chance)
            {
                if (sDtnLunArmed)
                {
                    try
                    {
                        if (DeadTuningCore.LunacyTakeRoll(true, chance, OnWorker())) { sDtnLunArmed = false; chance = sDtnLunChance; sDtnLunacy++; }
                    }
                    catch (Exception) { sDtnErrors++; }
                }
                return ChanceOrig(chance);
            }
            public static bool ChanceOrig(float chance) { return false; } // receives RandomUtil.RandomChance01(float)'s original header
        }

        // ---- check (tools/harness/repros.json deadtuning-check) --------------------------------------------------------
        // "consign": runs the curve step of the three registers now and prints each skill term (level 0 / level 5 /
        // direction). "status": one line. consign-skill-days / consign-ea-days: register daily alarms that ran with the skill curve /
        // with EA's curve. consign-term: the skill term of the sale chance at Consignment level 0 and 5 from the consignment
        // register's curve as it is now. study-sets / genius-sets: AcademicPerformance multipliers the fix changed.
        // lunacy-rolls: AddRandomSocial runs armed with the tunable (a Sim alone on the lot makes no roll). The tuned values follow, read now: lunacy-chance, the three
        // study bonuses, the Genius IQ multiplier, class-list = entries of EA's class buff list / how many of the three
        // study buffs it holds.
        public static string DeadTuningCheck(string op)
        {
            if (op == "consign")
            {
                string r = "deadtuning: consign";
                foreach (Type reg in kDtnRegisters) { DtnConsign(reg); r += " " + reg.Name + "=" + DtnTerm(reg); }
                return r + " errors=" + PatchCounters()[kDtnConErr] + " ";
            }
            int[] c = PatchCounters();
            if (op.StartsWith("result-"))
            {
                // one line per switch, also to ts3native.log for the queue's logRequire
                string sw = op.Substring(7);
                int w, f, h = -1, e;
                if (sw == "consignskillcurve") { w = kDtnConWould; f = kDtnConFixed; e = kDtnConErr; }
                else if (sw == "studybuffbonus") { w = kDtnStuWould; f = kDtnStuNpc; h = kDtnStuHh; e = kDtnStuErr; }
                else if (sw == "geniusiqboost") { w = kDtnGenWould; f = kDtnGenNpc; h = kDtnGenHh; e = kDtnGenErr; }
                else if (sw == "lunacychance") { w = kDtnLunWould; f = kDtnLunNpc; h = kDtnLunHh; e = kDtnLunErr; }
                else return "deadtuning result-<consignskillcurve|studybuffbonus|geniusiqboost|lunacychance>";
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + w + "=" + c[w] + ", fixed " + f + "=" + c[f]
                    + (h >= 0 ? ", fixed hh " + h + "=" + c[h] : "") + ", errors " + e + "=" + c[e];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "deadtuning <status|consign|result-<switch>>";
            string term = DtnTerm(typeof(ConsignmentRegister));
            int listed = 0, list = -1;
            try
            {
                BuffNames[] l = AcademicCourse.AttendUniversityClassInRabbitHole.kBuffsThatModifyAcademic;
                list = l == null ? 0 : l.Length;
                listed = (DtnInClassList(BuffNames.StudiousStudier) ? 1 : 0) + (DtnInClassList(BuffNames.StudyHolic) ? 1 : 0) + (DtnInClassList(BuffNames.StudyFatigue) ? 1 : 0);
            }
            catch (Exception) { c[kDtnStuErr]++; }
            return "deadtuning: status consign-skill-days=" + c[kDtnConFixed] + " consign-ea-days=" + c[kDtnConWould] + " consign-term=" + term
                + " study-sets=" + (c[kDtnStuNpc] + c[kDtnStuHh]) + " genius-sets=" + (c[kDtnGenNpc] + c[kDtnGenHh]) + " lunacy-rolls=" + (c[kDtnLunNpc] + c[kDtnLunHh])
                + " lunacy-chance=" + BuffLunacy.kChanceFreakOutSocial.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + " study-bonus=" + BuffStudiousStudier.kBonusToAcademicPerformanceMotive.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "/" + BuffStudyHolic.kBonusToAcademicPerformanceMotive.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "/" + BuffStudyFatigue.kBonusToAcademicPerformanceMotive.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + " genius=" + BuffGeniusIQ.PerformanceGainMultiplier.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " class-list=" + list + "/" + listed + " errors=" + (c[kDtnConErr] + c[kDtnStuErr] + c[kDtnGenErr] + c[kDtnLunErr])
                + " hooks=" + (EpSwapCount(typeof(DtnConsignHook)) + EpSwapCount(typeof(DtnMotiveHook)) + EpSwapCount(typeof(DtnLunacyHook)) + EpSwapCount(typeof(DtnChanceHook))) + "/6"
                + " switches=" + DtnSw("consignskillcurve") + DtnSw("studybuffbonus") + DtnSw("geniusiqboost") + DtnSw("lunacychance")
                + (sDtnMissing.Length > 0 ? " not-found=" + sDtnMissing.Replace(' ', ',') : "");
        }

        // The skill term of a register's sale chance at Consignment level 0 and 5, and its direction.
        static string DtnTerm(Type reg)
        {
            try
            {
                Curve c = DtnStatic(reg, "sSkillVsSaleChanceCurve").GetValue(null) as Curve;
                float w = (float)DtnStatic(reg, "kSaleProbabilitySkillWeight").GetValue(null);
                if (c == null) return "none";
                float lo = w * c.Fx(0f), hi = w * c.Fx(5f);
                return lo.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "/" + hi.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + (hi > lo ? "/rising" : hi < lo ? "/falling" : "/flat");
            }
            catch (Exception) { PatchCounters()[kDtnConErr]++; return "?"; }
        }

        static string DtnSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Skill challenges whose promised benefit nothing in EA's code asks for (docs/12160). One switch per challenge, ON by default except muralmaster.
    // [verified, decompiled]. No tuning value changes. Counters are would / fixed / errors. EA's own counters decide, so challenges
    // that are complete in a save count at once.
    //
    //   sprayerfast    [109900-109902] Precision Sprayer: street art takes 15 percent less time (the number in EA's text), and tags count as projects, as the text says
    //   muralmaster    [109903-109905] OFF by default (the number is our choice: Painting's Proficient Painter bonus). Master Muralist: murals are more often a masterpiece
    //   freerangewait  [109906-109908] Free Range Scientist: shorter wait for Correlate Scientific Data (EA's scaler for it)
    //   homingrarest   [109909-109911] Homing Whiskers: the very rarest catches count as rare prey too
    public static partial class Fixes
    {
        const int kChrSpray = 109900, kChrMural = 109903, kChrRange = 109906, kChrHoming = 109909;
        const float kChrSprayFaster = 0.15f;  // EA's text: "will complete 15 percent faster"
        const BindingFlags kChrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ChrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ChrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ChrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ChrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sChrSprayNeed = typeof(StreetArtSkill).GetField("kNumberOfPiecesForPrecisionSprayer", kChrAll),
            sChrMuralNeed = typeof(StreetArtSkill).GetField("kWallMuralsForMasterMuralist", kChrAll),
            sChrPaint = typeof(PaintingSkill).GetField("kChanceMasterpiece", kChrAll),
            sChrPaintBest = typeof(PaintingSkill).GetField("kChanceMasterpieceForProficientPainter", kChrAll);
        static readonly Type sChrArt = typeof(StreetArtSkill).GetNestedType("StreetArtData", kChrAll);
        static FieldInfo ChrArt(string f) { return sChrArt == null ? null : sChrArt.GetField(f, kChrAll); }
        static readonly FieldInfo sChrRows = ChrArt("sStreetArtData"), sChrType = ChrArt("mType"), sChrWeights = ChrArt("mWeights"), sChrQuality = ChrArt("mQuality");
        static readonly FieldInfo[] sChrVars = { ChrArt("mSmallVariations"), ChrArt("mMediumVariations"), ChrArt("mLargeVariations") },
            sChrTimes = { ChrArt("mSmallDuration"), ChrArt("mMediumDuration"), ChrArt("mLargeDuration") };

        static void ApplyChallengeRewards()
        {
            bool spray = ShortcutOn("sprayerfast") && ChrHave("sprayerfast", sChrSprayNeed, "StreetArtSkill.kNumberOfPiecesForPrecisionSprayer");
            bool mural = ShortcutOn("muralmaster") && ChrHave("muralmaster", sChrMuralNeed, "StreetArtSkill.kWallMuralsForMasterMuralist")
                && ChrHave("muralmaster", sChrPaint, "PaintingSkill.kChanceMasterpiece") && ChrHave("muralmaster", sChrPaintBest, "PaintingSkill.kChanceMasterpieceForProficientPainter")
                && ChrHave("muralmaster", sChrRows, "StreetArtData.sStreetArtData") && ChrHave("muralmaster", sChrType, "StreetArtData.mType")
                && ChrHave("muralmaster", sChrWeights, "StreetArtData.mWeights") && ChrHave("muralmaster", sChrQuality, "StreetArtData.mQuality")
                && ChrHave("muralmaster", Array.IndexOf(sChrVars, null) < 0 && Array.IndexOf(sChrTimes, null) < 0 ? sChrVars : null, "StreetArtData variations / durations");
            if (spray || mural)
                Patch(typeof(StreetArtSkill), "GetMuralData", new Type[] { typeof(StreetArtSkill.Type), typeof(int), typeof(string).MakeByRefType(), typeof(string).MakeByRefType(),
                    typeof(float).MakeByRefType(), typeof(bool).MakeByRefType() }, typeof(ChrMuralHook), "DataHook", "DataOrig");
            if (spray) Patch(typeof(StreetArtSkill), "IsPrecisionSprayer", Type.EmptyTypes, typeof(ChrSprayerHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("homingrarest") && ChrHave("homingrarest", sChrRare, "CatHuntingSkill.mPreyCaughtRarityStats"))
                Patch(typeof(CatHuntingSkill), "get_OppHomingWhiskersCompleted", Type.EmptyTypes, typeof(ChrHomingHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("freerangewait"))
            {
                Type def = null;
                foreach (Type t in typeof(ScienceLab).GetNestedTypes(kChrAll))
                {
                    Type d = t.GetNestedType("Definition", kChrAll);
                    if (d != null && d.GetMethod("CorrelateOnCooldown", kChrAll) != null) def = d;
                }
                if (ChrHave("freerangewait", def, "ScienceLab CorrelateOnCooldown"))
                    Patch(def, "CorrelateOnCooldown", new Type[] { typeof(Sim), typeof(int).MakeByRefType() }, typeof(ChrWaitHook), "WaitHook", "WaitOrig");
            }
        }

        // ---- Homing Whiskers ---------------------------------------------------------------------------------------------

        // EA counts only prey filed as Rare; the rarest are filed as ExtraordinarilyUnusual. Also asked for the benefit.
        public class ChrHomingHook
        {
            public bool DoneHook()
            {
                bool done = DoneOrig();
                try
                {
                    Dictionary<MinorPetRarity, int> n = done || sChrRare == null ? null : sChrRare.GetValue(this) as Dictionary<MinorPetRarity, int>;
                    if (n == null) return done;
                    int rare, rarest;
                    n.TryGetValue(MinorPetRarity.Rare, out rare);
                    n.TryGetValue(MinorPetRarity.ExtraordinarilyUnusual, out rarest);
                    if (rare + rarest < CatHuntingSkill.kNumRarePreyForHomingWhiskers || !ChrTry("homingrarest", kChrHoming)) return done;
                    ChrDone(true, kChrHoming);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChrHoming + 2]++; }
                return done;
            }
            public bool DoneOrig() { return false; }
        }
        static readonly FieldInfo sChrRare = typeof(CatHuntingSkill).GetField("mPreyCaughtRarityStats", kChrAll);

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal static float ChrSprayTime(float minutes) { return minutes * (1f - kChrSprayFaster); }

        // The chance to turn another result into a masterpiece so that the whole roll comes out as if "extra" had been added to the
        // masterpiece's weight, the way EA adds the Avant Garde bonus. Only where EA's table gives a chance at this level at all.
        internal static float ChrMuralChance(float master, float total, float extra)
        {
            return master <= 0f || extra <= 0f ? 0f : extra / (total + extra);
        }

        // EA's own rounding of the hours left; 0 = the wait is over.
        internal static int ChrHoursLeft(float wait, float since) { return since >= wait ? 0 : Math.Max(1, (int)Math.Round(wait - since)); }

        // Finished projects of the Precision Sprayer. EA's test leaves out the tags.
        internal static int ChrProjects(int murals, int tags) { return murals + tags; }

        // ---- street art --------------------------------------------------------------------------------------------------

        public class ChrMuralHook
        {
            public void DataHook(StreetArtSkill.Type streetArtType, int size, out string quality, out string variation, out float duration, out bool isMasterpeice)
            {
                DataOrig(streetArtType, size, out quality, out variation, out duration, out isMasterpeice);
                StreetArtSkill skill = (StreetArtSkill)(object)this;
                try
                {
                    if (!isMasterpeice && streetArtType != StreetArtSkill.Type.Graffiti && size >= 0 && size < 3 && sChrMuralNeed != null && skill.mMuralsCompleted >= (int)sChrMuralNeed.GetValue(null))
                    {
                        object best;
                        float chance = ChrMuralRow(skill, streetArtType, size, out best);
                        if (chance > 0f && ChrTry("muralmaster", kChrMural))
                        {
                            if (RandomUtil.RandomChance01(chance))
                            {
                                quality = (string)sChrQuality.GetValue(best);
                                variation = ((StreetArtSkill.Variation)RandomUtil.GetInt((int)sChrVars[size].GetValue(best) - 1)).ToString();
                                duration = (float)sChrTimes[size].GetValue(best) * 60f;
                                isMasterpeice = true;
                            }
                            ChrDone(true, kChrMural);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChrMural + 2]++; }
                try
                {
                    // The text gives the speed for all projects, tags included.
                    if (sChrSprayNeed != null && ChrProjects(skill.mMuralsCompleted, skill.mObjectsTagged) >= (int)sChrSprayNeed.GetValue(null) && ChrTry("sprayerfast", kChrSpray))
                    {
                        duration = ChrSprayTime(duration);
                        ChrDone(true, kChrSpray);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChrSpray + 2]++; }
            }
            public void DataOrig(StreetArtSkill.Type streetArtType, int size, out string quality, out string variation, out float duration, out bool isMasterpeice)
            { quality = null; variation = null; duration = 0f; isMasterpeice = false; }
        }

        // Asked by the journal and the notice.
        public class ChrSprayerHook
        {
            public bool DoneHook()
            {
                bool done = DoneOrig();
                try
                {
                    StreetArtSkill skill = (StreetArtSkill)(object)this;
                    if (done || ChrProjects(skill.mMuralsCompleted, skill.mObjectsTagged) < (int)sChrSprayNeed.GetValue(null) || !ChrTry("sprayerfast", kChrSpray)) return done;
                    ChrDone(true, kChrSpray);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChrSpray + 2]++; }
                return done;
            }
            public bool DoneOrig() { return false; }
        }

        static float ChrMuralRow(StreetArtSkill skill, StreetArtSkill.Type type, int size, out object best)
        {
            best = null;
            float total = 0f, master = 0f;
            foreach (object row in (IList)sChrRows.GetValue(null))
            {
                if ((StreetArtSkill.Type)sChrType.GetValue(row) != type || (int)sChrVars[size].GetValue(row) <= 0) continue;
                float w = ((int[])sChrWeights.GetValue(row))[skill.SkillLevel];
                total += w;
                if ((string)sChrQuality.GetValue(row) == "Master") { best = row; master = w; }
            }
            Sim s = skill.SkillOwner == null ? null : skill.SkillOwner.CreatedSim;
            if (s != null && s.HasTrait(TraitNames.AvantGarde)) total += TraitTuning.BoostCreatingStreetArtMasterpieceWithAvantGardeTrait;
            return best == null ? 0f : ChrMuralChance(master, total, (int)sChrPaintBest.GetValue(null) - (int)sChrPaint.GetValue(null));
        }

        // ---- Free Range Scientist ----------------------------------------------------------------------------------------

        // EA asks for the other challenge (Experienced Experimentalist, number 1 of the list), whose text promises a plaque and money.
        // That one keeps the shorter wait; with both complete the wait is shortened once, as before.
        public class ChrWaitHook
        {
            public bool WaitHook(Sim sim, out int cooldownRemaining)
            {
                bool wait = WaitOrig(sim, out cooldownRemaining);
                try
                {
                    ScienceSkill k = !wait || sim == null ? null : sim.SkillManager.GetSkill<ScienceSkill>(SkillNames.Science);
                    if (k == null || k.SkillLevel < 0 || k.SkillLevel > 10 || !k.LifetimeOpportunities[0].Completed || k.LifetimeOpportunities[1].Completed) return wait;
                    if (!ChrTry("freerangewait", kChrRange)) return wait;
                    cooldownRemaining = ChrHoursLeft(ChrWait(k.SkillLevel), SimClock.ConvertFromTicks(SimClock.CurrentTicks - ChrLast(), TimeUnit.Hours));
                    ChrDone(true, kChrRange);
                    return cooldownRemaining > 0;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kChrRange + 2]++; }
                return wait;
            }
            public bool WaitOrig(Sim sim, out int cooldownRemaining) { cooldownRemaining = 0; return false; }
        }

        static readonly Type sChrLab = typeof(ScienceLab).GetNestedType("CorrelateScientificData", kChrAll);
        static object ChrLab(string f) { return sChrLab.GetField(f, kChrAll).GetValue(null); }
        static float ChrWait(int level) { return ((float[])ChrLab("kCorrelationCooldownPerLevel"))[level] * (float)ChrLab("kExperiencedExperimentalistCooldownScaler"); }
        static long ChrLast() { return (long)ChrLab("mLastCorrelationTime"); }
    }
}

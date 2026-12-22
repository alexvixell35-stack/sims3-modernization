using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // skillgainmult (tuning kSkillGainMult, ON by default, restores EA intent; docs/2950). Five buffs give the skill gain
    // EA tuned for them, not that value plus 1.
    //
    // [verified, decompiled] SkillManager.AddToSkillGainModifier adds its amount to a per-skill sum, and
    // Skill.ComputeSkillGainMod returns 1 + (that sum + the other additive bonuses), floored at 0. Every trait caller
    // passes "multiplier - 1". These buffs pass the multiplier itself, so a tuned 1.5x arrives as 2.5x:
    //  - BuffFairyAuraEffect creative / mind effect (kCreativeAuraSkillGainMultiplier / kMindAuraSkillGainMultiplier 1.5),
    //    on the Sim in the aura and, through BuffFairyAuraProjecting, on the fairy herself;
    //  - BuffHiveMind (kHiveMindSkillMultiplier 2, "the multiplier that will be applied to all skill gains");
    //  - BuffOrganicMidnightMudBuzz (kMidnightMudSkillGainMultiplier 1.15, eight game skills);
    //  - BuffGeniusIQ (kInfluenceSkillGainMultiplier, the three influence skills).
    // Fix (stateless): a hook on Skill.ComputeSkillGainMod takes 1 back off the result for each of those buffs the Sim
    // holds right now that covers the skill, with EA's floor kept. The saved per-skill sums are never written, so the
    // switch off, or the mod removed, is EA's state exactly, and SocialCallback's own reader of the sum is unchanged.
    // Guard: 1 is only taken off while the stored sum is at least the sum of the held buffs' multipliers (the buff's
    // own addition is really in it); a Sim whose sum is lower (an old save whose sums were rebuilt from traits only, a
    // negative trait modifier on the same skill) keeps EA's result and counts [31003].
    // All Sims, household included: this is EA's tuned gameplay value. No EA tuning value changes; all are read at use.
    // The hook rides on top of awkwardscience's (Batch591Logic.cs): both subtract from the same floored sum, so the
    // order does not matter. It goes in only when the switch is on at load.
    //
    // Counters: [31000] gains corrected, [31001] would (runtime switch off: EA's result kept), [31002] errors,
    // [31003] guard (buff held but its multiplier is not in the stored sum: left alone). Check: SkillGainMultChecks.cs.
    public static partial class Fixes
    {
        const int kSgmFixed = 31000, kSgmWould = 31001, kSgmErrors = 31002, kSgmGuard = 31003;
        const BindingFlags kSgmStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSgmNoBoost = typeof(BuffHiveMind).GetField("kSkillsToNotBoost", kSgmStatic);
        static readonly FieldInfo sSgmHive = typeof(BuffHiveMind).GetField("kHiveMindSkillMultiplier", kSgmStatic);
        const int kSgmCreative = 1, kSgmMind = 2, kSgmMud = 4, kSgmGenius = 8;
        static Dictionary<ulong, int> sSgmSets;   // skill guid -> the buff groups that cover it (EA's own lists)

        static void ApplySkillGainMult()
        {
            if (!ShortcutOn("skillgainmult")) return;
            if (sSgmNoBoost == null || sSgmHive == null) { AppliedLog().Add("skillgainmult: not found: BuffHiveMind.kSkillsToNotBoost / kHiveMindSkillMultiplier"); return; }
            SgmSets();
            Patch(typeof(Skill), "ComputeSkillGainMod", Type.EmptyTypes, typeof(SgmHook), "GainHook", "GainOrig");
        }

        static Dictionary<ulong, int> SgmSets()
        {
            if (sSgmSets != null) return sSgmSets;
            Dictionary<ulong, int> d = new Dictionary<ulong, int>();
            // BuffInstanceCreativeAuraEffect.ApplyBuffEffects
            SgmAdd(d, kSgmCreative, SkillNames.Painting, SkillNames.Writing, SkillNames.Guitar, SkillNames.ChildGuitar, SkillNames.Piano, SkillNames.ChildPiano,
                SkillNames.Drums, SkillNames.ChildDrums, SkillNames.BassGuitar, SkillNames.ChildBassGuitar, SkillNames.Cooking, SkillNames.ChildCooking);
            // BuffInstanceMindAuraEffect.ApplyBuffEffects
            SgmAdd(d, kSgmMind, SkillNames.Athletic, SkillNames.ChildAthletic, SkillNames.Logic, SkillNames.Handiness, SkillNames.MartialArts, SkillNames.Charisma);
            // BuffOrganicMidnightMudBuzz.OnAddition
            SgmAdd(d, kSgmMud, SkillNames.Dominoes, SkillNames.ArcadeMachine, SkillNames.VideoGame, SkillNames.Foosball, SkillNames.Darts, SkillNames.Shuffleboard,
                SkillNames.Bowling, SkillNames.PingPong);
            // BuffGeniusIQ.OnAddition
            SgmAdd(d, kSgmGenius, SkillNames.InfluenceNerd, SkillNames.InfluenceRebel, SkillNames.InfluenceSocialite);
            sSgmSets = d;
            return d;
        }

        static void SgmAdd(Dictionary<ulong, int> d, int bit, params SkillNames[] skills)
        {
            foreach (SkillNames s in skills) { int m; d.TryGetValue((ulong)s, out m); d[(ulong)s] = m | bit; }
        }

        // Pure: EA's result r (1 + max(-1, sum)) with 1 taken off the sum for each of n buffs.
        internal static float SgmGain(float r, int n)
        {
            if (n <= 0 || r <= 0f) return r;   // at EA's floor: taking more off keeps it there
            return Math.Max(0f, r - n);
        }

        // Pure: is the held buffs' own addition (the sum of their multipliers) really in the stored per-skill sum?
        internal static bool SgmInSum(float stored, float multipliers)
        {
            return multipliers > 0f && stored >= multipliers - 0.001f;
        }

        // Pure: does Hive Mind cover this skill? (EA's loop: every SkillNames value but None and kSkillsToNotBoost)
        internal static bool SgmHiveCovers(SkillNames guid, SkillNames[] notBoosted)
        {
            return guid != SkillNames.None && (notBoosted == null || Array.IndexOf(notBoosted, guid) < 0);
        }

        // The mis-scaled buffs bm holds that cover guid: how many, and the sum of their multipliers (EA's values, read now).
        internal static int SgmCount(BuffManager bm, SkillNames guid, out float multipliers)
        {
            multipliers = 0f;
            int n = 0, mask;
            if (SgmSets().TryGetValue((ulong)guid, out mask))
            {
                if ((mask & kSgmCreative) != 0)
                {
                    if (bm.HasElement(BuffNames.FairyAuraEffectCreative)) { n++; multipliers += BuffFairyAuraEffect.CreativeAuraSkillGainMultiplier; }
                    if (bm.HasElement(BuffNames.FairyAuraProjectingCreative)) { n++; multipliers += BuffFairyAuraEffect.CreativeAuraSkillGainMultiplier; }
                }
                if ((mask & kSgmMind) != 0)
                {
                    if (bm.HasElement(BuffNames.FairyAuraEffectMind)) { n++; multipliers += BuffFairyAuraEffect.MindAuraSkillGainMultiplier; }
                    if (bm.HasElement(BuffNames.FairyAuraProjectingMind)) { n++; multipliers += BuffFairyAuraEffect.MindAuraSkillGainMultiplier; }
                }
                if ((mask & kSgmMud) != 0 && bm.HasElement(BuffNames.OrganicMidnightMudBuzz)) { n++; multipliers += BuffOrganicMidnightMudBuzz.MidnightMudSkillGainMultiplier; }
                if ((mask & kSgmGenius) != 0 && bm.HasElement(BuffNames.GeniusIQ)) { n++; multipliers += BuffGeniusIQ.InfluenceSkillGainMultiplier; }
            }
            if (bm.HasElement(BuffNames.HiveMind) && SgmHiveCovers(guid, sSgmNoBoost.GetValue(null) as SkillNames[])) { n++; multipliers += (float)sSgmHive.GetValue(null); }
            return n;
        }

        public class SgmHook
        {
            public float GainHook()
            {
                float r = GainOrig();
                try
                {
                    if (r <= 0f) return r;
                    Skill sk = (Skill)(object)this;
                    SimDescription o = sk.SkillOwner;
                    SkillManager sm = o == null ? null : o.SkillManager;
                    if (sm == null) return r;
                    float stored = sm.GetSkillGainModifier(sk.Guid);
                    if (stored <= 0f) return r;   // nothing added for this skill: the common case, no buff lookups
                    Sim s = o.CreatedSim;
                    BuffManager bm = s == null ? null : s.BuffManager;
                    if (bm == null) return r;
                    float mult;
                    int n = SgmCount(bm, sk.Guid, out mult);
                    if (n == 0) return r;
                    int[] c = PatchCounters();
                    if (!SgmInSum(stored, mult)) { c[kSgmGuard]++; return r; }
                    if (!ShortcutOn("skillgainmult")) { c[kSgmWould]++; return r; }   // EA: the multiplier plus 1
                    c[kSgmFixed]++;
                    return SgmGain(r, n);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSgmErrors]++; return r; }
            }
            public float GainOrig() { return 0f; } // receives Skill.ComputeSkillGainMod's body (EA's, or awkwardscience's hook)
        }
    }
}

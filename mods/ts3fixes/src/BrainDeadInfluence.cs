using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // braindeadinfluence (tuning kBrainDeadInfluence, ON by default, restores EA intent; docs/2950 section 7). The Brain
    // Dead debuff (University brain enhancer failure) slows social group influence gain, as its tunable says, instead of
    // speeding it up.
    //
    // [verified, decompiled] BuffBrainDead.OnAddition adds kInfluenceSkillDropMultiplier (1.15, "Skill drop multiplier
    // for influence to social groups") to the three influence skills' additive gain sum with
    // SkillManager.AddToSkillGainModifier; OnRemoval subtracts it. Skill.ComputeSkillGainMod returns 1 + that sum, so a
    // Brain Dead Sim gains influence at 2.15x, the same as a buff. SocialCallback's Add*Influence callbacks also read the
    // stored sum as a factor when it is above 1 (EA's reader for Genius IQ's 1.35) and multiply the influence by 1.15.
    // The performance getters of the buff have no callers: the influence modifier is the buff's only effect.
    // Fix (stateless, the stored sum is never written; same shape as skillgainmult):
    //  - a hook on Skill.ComputeSkillGainMod: for an influence skill of a Sim holding Brain Dead, EA's +k is taken back
    //    and the drop applied as a divisor (x 1/k, the reading of a "drop multiplier" above 1 that mirrors the gain
    //    multipliers): result - k - (1 - 1/k), with EA's floor at 0;
    //  - a hook on SocialCallback.ModulateInfluence(actor, target, skill, amountActor, amountTarget), called only by the
    //    Add*Influence callbacks with amount x stored sum: Brain Dead's k is taken out of that factor (EA's factor
    //    max(1, stored - k)), so the drop is applied once, by AddPoints.
    // Guard: only while the stored sum still holds the buff's k (stored >= k). Stacks with skillgainmult's and
    // awkwardscience's ComputeSkillGainMod hooks: all take a fixed amount off the same floored result, so the order does
    // not matter. Hooks only when the switch is on at load. No tuning value changes. All Sims (EA's buff effect).
    //
    // Counters: [45420] skill gains corrected, [45421] influence callback amounts corrected, [45422] would (runtime
    // switch off), [45423] errors, [45424] guard (buff held, k not in the stored sum: left alone).
    public static partial class Fixes
    {
        const int kBdiGain = 45420, kBdiCallback = 45421, kBdiWould = 45422, kBdiErrors = 45423, kBdiGuard = 45424;

        static void ApplyBrainDeadInfluence()
        {
            if (!ShortcutOn("braindeadinfluence")) return;
            Patch(typeof(Skill), "ComputeSkillGainMod", Type.EmptyTypes, typeof(BdiGainHook), "GainHook", "GainOrig");
            Patch(typeof(SocialCallback), "ModulateInfluence", new Type[] { typeof(Sim), typeof(Sim), typeof(SkillNames), typeof(float), typeof(float) },
                typeof(BdiCallbackHook), "ModHook", "ModOrig");
        }

        internal static bool BdiInfluence(SkillNames g)
        {
            return g == SkillNames.InfluenceNerd || g == SkillNames.InfluenceRebel || g == SkillNames.InfluenceSocialite;
        }

        // Pure: EA's result r (1 + max(-1, sum), the sum holding +k) with k taken back and x 1/k applied, floored at 0.
        internal static float BdiGain(float r, float k)
        {
            if (k <= 1f || r <= 0f) return r;   // a "drop multiplier" at or below 1 is not EA's tuning: leave it
            return Math.Max(0f, r - k - (1f - 1f / k));
        }

        // Pure: the callback's factor without Brain Dead's k (EA's reader: stored when above 1, else 1).
        internal static float BdiFactor(float stored, float k)
        {
            float used = stored > 1f ? stored : 1f, want = stored - k > 1f ? stored - k : 1f;
            return used <= 0f ? 1f : want / used;
        }

        static bool BdiHolds(SimDescription sd, out float k)
        {
            k = BuffBrainDead.InfluenceSkillDropMultiplier;
            Sim s = sd == null ? null : sd.CreatedSim;
            return s != null && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.BrainDead);
        }

        static float BdiAmount(Sim s, SkillNames skill, float amount)
        {
            if (s == null || amount <= 0f) return amount;
            SimDescription sd = s.SimDescription;
            SkillManager sm = sd == null ? null : sd.SkillManager;
            float k;
            if (sm == null || !BdiHolds(sd, out k) || k <= 1f) return amount;
            float stored = sm.GetSkillGainModifier(skill);
            int[] c = PatchCounters();
            if (stored < k - 0.001f) { c[kBdiGuard]++; return amount; }
            if (!ShortcutOn("braindeadinfluence")) { c[kBdiWould]++; return amount; }
            c[kBdiCallback]++;
            return amount * BdiFactor(stored, k);
        }

        public class BdiGainHook
        {
            public float GainHook()
            {
                float r = GainOrig();
                try
                {
                    if (r <= 0f) return r;
                    Skill sk = (Skill)(object)this;
                    if (!BdiInfluence(sk.Guid)) return r;
                    SimDescription o = sk.SkillOwner;
                    SkillManager sm = o == null ? null : o.SkillManager;
                    float k;
                    if (sm == null || !BdiHolds(o, out k) || k <= 1f) return r;
                    int[] c = PatchCounters();
                    if (sm.GetSkillGainModifier(sk.Guid) < k - 0.001f) { c[kBdiGuard]++; return r; }
                    if (!ShortcutOn("braindeadinfluence")) { c[kBdiWould]++; return r; }   // EA: 1 + k
                    c[kBdiGain]++;
                    return BdiGain(r, k);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBdiErrors]++; return r; }
            }
            public float GainOrig() { return 0f; } // receives Skill.ComputeSkillGainMod's body (EA's, or skillgainmult's / awkwardscience's hook)
        }

        public class BdiCallbackHook
        {
            public static void ModHook(Sim actor, Sim target, SkillNames skill, float amountActor, float amountTarget)
            {
                try { amountActor = BdiAmount(actor, skill, amountActor); amountTarget = BdiAmount(target, skill, amountTarget); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBdiErrors]++; }
                ModOrig(actor, target, skill, amountActor, amountTarget);
            }
            public static void ModOrig(Sim actor, Sim target, SkillNames skill, float amountActor, float amountTarget) { } // receives SocialCallback.ModulateInfluence's 5-argument body
        }
    }
}

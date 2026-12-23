using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Singing at a karaoke machine teaches the singing skill (SkillNames.Entertainer) without the singer career (docs/12325).
    // Both ON by default. No tuning value and no skill data changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   karaokeskill [117026-117028] a Sim who sings alone gets the skill first, so that EA's own rate for the order counts
    //   duetskill    [117029-117031] the duet gives both singers the rate that EA's "Sing with" order lists and never starts
    //
    // Neither hook sleeps, so no save holds one of our frames. The gain is one of the order's own updates: EA ends it with the others
    // (end of the song, cancel, reset).
    public static partial class Fixes
    {
        const int kSnksSolo = 117026, kSnksDuet = 117029;
        const BindingFlags kSnksAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSnksSingers = typeof(KaraokeMachine).GetField("mSingers", kSnksAll);

        static void ApplySingingSkill()
        {
            // always patched, the switches are read per song
            Patch(typeof(KaraokeMachine), "StartSingingSolo", new Type[] { typeof(Sim) }, typeof(SnksSoloHook), "SoloHook", "SoloOrig");
            if (sSnksSingers == null) { AppliedLog().Add("duetskill: not found: KaraokeMachine.mSingers"); return; }
            Patch(typeof(KaraokeMachine), "StartDuetBroadcaster", Type.EmptyTypes, typeof(SnksDuetHook), "DuetHook", "DuetOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the Sim need the skill added? He sings now, does not have it, and his age can learn it.
        internal static bool SnksAdds(bool sings, bool has, bool canLearn) { return sings && !has && canLearn; }

        // The entry for the singing skill in an order's list of changes: a steady gain, or null.
        internal static CommodityChange SnksRate(InteractionTuning t)
        {
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return null;
            foreach (CommodityChange c in t.mTradeoff.mOutputs)
                if (c.Commodity == CommodityKind.SkillEntertainer) return c.mUpdateType == OutputUpdateType.ContinuousFlow && c.mActualValue > 0f ? c : null;
            return null;
        }

        static InteractionTuning SnksTuning(string order)
        {
            string machine = typeof(KaraokeMachine).FullName;
            return AutonomyTuning.GetTuning(machine + "+" + order + "+Definition", machine);
        }

        // ---- karaokeskill ----------------------------------------------------------------------------------------------------

        // EA adds only the Karaoke skill before the song; StartSkillGain does nothing for a skill the Sim does not have.
        static void SnksSolo(Sim s)
        {
            if (s == null || s.SkillManager == null) return;
            if (!SnksAdds(!s.HasExitReason(), s.SkillManager.HasElement(SkillNames.Entertainer), SkillManager.SimCanLearnSkill(SkillNames.Entertainer, s.SimDescription))) return;
            if (SnksRate(SnksTuning("SingAlone")) == null) return;  // a mod took the gain out of the order
            if (!ShortcutOn("karaokeskill")) { PatchCounters()[kSnksSolo]++; return; }
            s.SkillManager.AddElement(SkillNames.Entertainer);
            PatchCounters()[s.SkillManager.HasElement(SkillNames.Entertainer) ? kSnksSolo + 1 : kSnksSolo + 2]++;
        }

        public class SnksSoloHook
        {
            public bool SoloHook(Sim sim)
            {
                bool r = SoloOrig(sim);
                if (!r) return r;
                try { SnksSolo(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnksSolo + 2]++; }
                return r;
            }
            public bool SoloOrig(Sim sim) { return false; }
        }

        // ---- duetskill -------------------------------------------------------------------------------------------------------

        // Each singer's own Sing order calls StartDuetBroadcaster right before it begins its updates. The order running in this task
        // gets one more update, with the rate of "Sing with".
        static void SnksDuet(KaraokeMachine m)
        {
            List<Sim> singers = sSnksSingers.GetValue(m) as List<Sim>;
            if (singers == null) return;
            foreach (Sim s in singers)
            {
                if (s == null || s.ObjectId != Simulator.CurrentTask) continue;
                KaraokeMachine.Sing sing = s.CurrentInteraction as KaraokeMachine.Sing;
                if (sing == null || sing.Target != m || !SkillManager.SimCanLearnSkill(SkillNames.Entertainer, s.SimDescription)) return;
                if (SnksRate(sing.InteractionObjectPair.Tuning) != null) return;  // a mod gave the duet its own rate
                CommodityChange c = SnksRate(SnksTuning("SingWith"));
                if (c == null) return;
                if (!ShortcutOn("duetskill")) { PatchCounters()[kSnksDuet]++; return; }
                Skill k = s.SkillManager.AddElement(SkillNames.Entertainer);
                float before = k != null ? k.SkillGainRate : 0f;
                sing.BeginCommodityUpdate(c, 1f);
                PatchCounters()[k != null && k.SkillGainRate > before ? kSnksDuet + 1 : kSnksDuet + 2]++;
                return;
            }
        }

        public class SnksDuetHook
        {
            public void DuetHook()
            {
                DuetOrig();
                try { SnksDuet((KaraokeMachine)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnksDuet + 2]++; }
            }
            public void DuetOrig() { }
        }
    }
}

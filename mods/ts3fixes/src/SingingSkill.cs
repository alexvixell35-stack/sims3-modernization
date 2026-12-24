using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Singing at a karaoke machine teaches the singing skill (SkillNames.Entertainer) without the singer career (docs/12325).
    // All ON by default. No tuning value and no skill data changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   karaokeskill [117026-117028] a Sim who sings alone gets the skill first, so that EA's own rate for the order counts
    //   duetskill    [117029-117031] the duet gives both singers the rate that EA's "Sing with" order lists and never starts
    //
    //   singfast     [117301-117303] both gains run at the rate of EA's stage order (SingerCareer.PerformSong), read from the loaded tuning.
    //                That speed for karaoke is OUR choice, not EA's; off = EA's karaoke speed
    //
    // No hook sleeps, so no save holds one of our frames. The gain is one of the order's own updates: EA ends it with the others
    // (end of the song, cancel, reset). singfast only sets the multiplier EA keeps per order and skill (mSkillMultipliers):
    // EndSkillUpdate subtracts what that says, so a switch changed during a song leaves nothing running.
    public static partial class Fixes
    {
        const int kSnksSolo = 117026, kSnksDuet = 117029, kSnksFast = 117301;
        const BindingFlags kSnksAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSnksSingers = typeof(KaraokeMachine).GetField("mSingers", kSnksAll);
        static readonly Type sSnksAlone = typeof(KaraokeMachine).GetNestedType("SingAlone", kSnksAll);

        static void ApplySingingSkill()
        {
            // always patched, the switches are read per song
            Patch(typeof(KaraokeMachine), "StartSingingSolo", new Type[] { typeof(Sim) }, typeof(SnksSoloHook), "SoloHook", "SoloOrig");
            if (sSnksAlone == null) AppliedLog().Add("singfast: not found: KaraokeMachine.SingAlone");
            Patch(typeof(KaraokeMachine), "StartAudio", Type.EmptyTypes, typeof(SnksAudioHook), "AudioHook", "AudioOrig");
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

        // How many times faster than the karaoke entry the stage entry is; 1 = nothing to change (no entry, or not faster).
        internal static float SnksTimes(CommodityChange karaoke, CommodityChange stage)
        {
            return karaoke == null || stage == null || !(stage.mActualValue > karaoke.mActualValue) ? 1f : stage.mActualValue / karaoke.mActualValue;
        }

        static InteractionTuning SnksStage()
        {
            return AutonomyTuning.GetTuning(typeof(SingerCareer.PerformSong.Definition).FullName, typeof(IGameObject).FullName);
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
        static void SnksDuet(KaraokeMachine m, ObjectGuid singer)
        {
            List<Sim> singers = sSnksSingers.GetValue(m) as List<Sim>;
            if (singers == null) return;
            foreach (Sim s in singers)
            {
                if (s == null || s.ObjectId != singer) continue;
                KaraokeMachine.Sing sing = s.CurrentInteraction as KaraokeMachine.Sing;
                if (sing == null || sing.Target != m || !SkillManager.SimCanLearnSkill(SkillNames.Entertainer, s.SimDescription)) return;
                if (SnksRate(sing.InteractionObjectPair.Tuning) != null) return;  // a mod gave the duet its own rate
                CommodityChange c = SnksRate(SnksTuning("SingWith"));
                if (c == null) return;
                if (!ShortcutOn("duetskill")) { PatchCounters()[kSnksDuet]++; return; }
                Skill k = s.SkillManager.AddElement(SkillNames.Entertainer);
                float before = k != null ? k.SkillGainRate : 0f, times = SnksTimes(c, SnksRate(SnksStage()));
                bool fast = k != null && times > 1f && ShortcutOn("singfast");
                sing.BeginCommodityUpdate(c, fast ? times : 1f);
                if (fast) PatchCounters()[k.SkillGainRate - before > c.mActualValue / 60f ? kSnksFast + 1 : kSnksFast + 2]++;
                else if (k != null && times > 1f) PatchCounters()[kSnksFast]++;
                PatchCounters()[k != null && k.SkillGainRate > before ? kSnksDuet + 1 : kSnksDuet + 2]++;
                return;
            }
        }

        public class SnksDuetHook
        {
            public void DuetHook()
            {
                DuetOrig();
                try { SnksDuet((KaraokeMachine)(object)this, Simulator.CurrentTask); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnksDuet + 2]++; }
            }
            public void DuetOrig() { }
        }

        // ---- singfast, the solo song (the duet sets the speed when it begins its update) --------------------------------------

        // SingAlone starts the sound right after BeginCommodityUpdates, without a pause between. EA's own AlterSkillUpdateMultiplier adds to
        // the multiplier of the running update (1): it stops the old rate, starts the new one, and the end of the order subtracts that.
        static void SnksAudio(KaraokeMachine m, ObjectGuid singer)
        {
            Sim s = GameObject.GetObject<Sim>(singer);
            InteractionInstance i = s != null ? s.CurrentInteraction : null;
            if (i == null || i.GetType() != sSnksAlone || i.Target != m) return;
            Skill k = s.SkillManager.GetElement(SkillNames.Entertainer);
            if (k == null || !(k.SkillGainRate > 0f)) return;  // no skill (karaokeskill off): nothing runs
            float times = SnksTimes(SnksRate(i.InteractionObjectPair.Tuning), SnksRate(SnksStage()));
            if (!(times > 1f)) return;
            if (!ShortcutOn("singfast")) { PatchCounters()[kSnksFast]++; return; }
            float before = k.SkillGainRate;
            i.AlterSkillUpdateMultiplier(CommodityKind.SkillEntertainer, times - 1f);
            PatchCounters()[k.SkillGainRate > before ? kSnksFast + 1 : kSnksFast + 2]++;
        }

        public class SnksAudioHook
        {
            public void AudioHook()
            {
                AudioOrig();
                try { SnksAudio((KaraokeMachine)(object)this, Simulator.CurrentTask); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSnksFast + 2]++; }
            }
            public void AudioOrig() { }
        }
    }
}

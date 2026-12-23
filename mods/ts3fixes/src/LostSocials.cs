using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two socials that run without their own class (docs/12266). Both ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   mindcontrolfx  [115613-115615] Mind Control hands its two light effects to the animation
    //   theoryballoon  [115616-115618] the listener to Postulate Theory answers with the like or dislike balloon
    //
    // The menu and free will build every listed social as plain SocialInteractionA, so AlienUtils.MindControl and
    // ScienceSkill.PostulateTheory are never made. The plain social gets here what the special class would have added. A social that
    // is of the special class (another mod may make it) is left alone.
    public static partial class Fixes
    {
        const int kLsocFx = 115613, kLsocTheory = 115616;
        const string kLsocMind = "Mind Control";
        const BindingFlags kLsocAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sLsocSpeech = typeof(SocialInteractionA).GetField("mSpeechBalloon", kLsocAll);
        static readonly FieldInfo sLsocIcon = typeof(ScienceSkill.PostulateTheory).GetField("mBalloonKey", kLsocAll);

        // Effects of the Mind Controls that are running: disposed in the social's own clean-up.
        static readonly Dictionary<SocialInteractionA, VisualEffect[]> sLsocFx = new Dictionary<SocialInteractionA, VisualEffect[]>();

        static void ApplyLostSocials()
        {
            if (ShortcutOn("mindcontrolfx"))
            {
                Patch(typeof(SocialInteractionA), "Cleanup", Type.EmptyTypes, typeof(LsocFxHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(SocialInteractionA), "SetupAnimationParameters", new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(string) }, typeof(LsocFxHook), "SetupHook", "SetupOrig");
            }
            if (!ShortcutOn("theoryballoon")) return;
            if (sLsocSpeech == null || sLsocIcon == null)
            {
                AppliedLog().Add("theoryballoon: not found: " + (sLsocSpeech == null ? "SocialInteractionA.mSpeechBalloon" : "PostulateTheory.mBalloonKey"));
                return;
            }
            Type[] args = { typeof(StateMachineClient), typeof(IEvent) };
            Patch(typeof(InstanceData), "OnFriendlyPostulation", args, typeof(LsocTheoryHook), "FriendlyHook", "FriendlyOrig");
            Patch(typeof(InstanceData), "OnInsultingPostulation", args, typeof(LsocTheoryHook), "InsultHook", "InsultOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this social miss its effects? It is Mind Control and not of the class that brings them.
        internal static bool LsocNeedsFx(string key, bool special) { return !special && key == kLsocMind; }

        // Does the listener miss his balloon? The speaker showed a topic, and the social is not of the class that remembers it.
        internal static bool LsocNeedsBalloon(bool social, bool special, string icon) { return social && !special && !string.IsNullOrEmpty(icon); }

        // ---- mindcontrolfx ------------------------------------------------------------------------------------------------

        public class LsocFxHook
        {
            // EA calls this once per social, right before the place where MindControl.StateMachineSetup would run.
            public string SetupHook(bool actorIsRidingTarget, bool actorBeingRidden, bool targetBeingRidden, string exitState)
            {
                string r = SetupOrig(actorIsRidingTarget, actorBeingRidden, targetBeingRidden, exitState);
                try { LsocGiveFx((SocialInteractionA)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLsocFx + 2]++; }
                return r;
            }
            public string SetupOrig(bool actorIsRidingTarget, bool actorBeingRidden, bool targetBeingRidden, string exitState) { return null; }

            public void CleanupHook()
            {
                try { if (sLsocFx.Count > 0) LsocDropFx((SocialInteractionA)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLsocFx + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        static void LsocGiveFx(SocialInteractionA s)
        {
            SocialInteractionA.Definition d = s.InteractionDefinition as SocialInteractionA.Definition;
            if (d == null || s.mCurrentStateMachine == null || !LsocNeedsFx(d.ActionKey, s is AlienUtils.MindControl)) return;
            if (!ShortcutOn("mindcontrolfx")) { PatchCounters()[kLsocFx]++; return; }
            LsocDropFx(s);
            // names as in AlienUtils.MindControl.StateMachineSetup; the graph starts the one that fits the outcome
            VisualEffect[] fx = { VisualEffect.Create("ep8AlienMentalServant"), VisualEffect.Create("ep8AlienMentalServantFail") };
            sLsocFx[s] = fx;
            s.mCurrentStateMachine.SetEffectActor("alienMentalServantFx", fx[0]);
            s.mCurrentStateMachine.SetEffectActor("alienMentalServantFailFx", fx[1]);
            PatchCounters()[kLsocFx + 1]++;
        }

        static void LsocDropFx(SocialInteractionA s)
        {
            VisualEffect[] fx;
            if (!sLsocFx.TryGetValue(s, out fx)) return;
            sLsocFx.Remove(s);
            foreach (VisualEffect v in fx) if (v != null) v.Dispose();
        }

        // ---- theoryballoon ------------------------------------------------------------------------------------------------

        // EA's handler shows the balloon only for a PostulateTheory. While it runs it is given one that knows the speaker's topic.
        public class LsocTheoryHook
        {
            public void FriendlyHook(StateMachineClient sender, IEvent evt)
            {
                InstanceData d = (InstanceData)(object)this;
                Sims3.Gameplay.Interactions.InteractionInstance was = LsocLend(d);
                try { FriendlyOrig(sender, evt); }
                finally { if (was != null) d.Interaction = was; }
                if (was != null) PatchCounters()[kLsocTheory + 1]++;
            }
            public void FriendlyOrig(StateMachineClient sender, IEvent evt) { }

            public void InsultHook(StateMachineClient sender, IEvent evt)
            {
                InstanceData d = (InstanceData)(object)this;
                Sims3.Gameplay.Interactions.InteractionInstance was = LsocLend(d);
                try { InsultOrig(sender, evt); }
                finally { if (was != null) d.Interaction = was; }
                if (was != null) PatchCounters()[kLsocTheory + 1]++;
            }
            public void InsultOrig(StateMachineClient sender, IEvent evt) { }
        }

        // The social that was there when a PostulateTheory was put in its place, or null when nothing was changed.
        static Sims3.Gameplay.Interactions.InteractionInstance LsocLend(InstanceData d)
        {
            try
            {
                SocialInteractionA s = d.Interaction as SocialInteractionA;
                ThoughtBalloonManager.BalloonData b = s != null ? sLsocSpeech.GetValue(s) as ThoughtBalloonManager.BalloonData : null;
                string icon = b != null ? b.Icon : null;
                if (!LsocNeedsBalloon(s != null, s is ScienceSkill.PostulateTheory, icon)) return null;
                if (!ShortcutOn("theoryballoon")) { PatchCounters()[kLsocTheory]++; return null; }
                ScienceSkill.PostulateTheory p = new ScienceSkill.PostulateTheory();
                sLsocIcon.SetValue(p, icon);
                d.Interaction = p;
                return s;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLsocTheory + 2]++; return null; }
        }
    }
}

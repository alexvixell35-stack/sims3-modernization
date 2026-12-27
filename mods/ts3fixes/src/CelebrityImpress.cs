using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Late Night celebrity impress socials (docs/701 2.3), EA bug fix, default off. Rule in CelebrityFansCore.ImpressScope.
    //
    // celebimpress / celebimpresshh [verified, decompiled SocialCallback / SocialComponent.AddSocials /
    // SeatedSocialInteractionA]: the impress socials (Talk About Skill / Occupation / Wealth, Name Drop) show the impress
    // meter over the celebrity through the celebrity's Sim.SocializingPosture: ImpressCelebrityCallbackBeforeAnimation (the
    // social rule's before-update callback) and UpdateCelebrityImpressProgress (from the success / failure callbacks) cast
    // target.Posture to SocializingPosture and call it without a null check. Only the standing paired social puts the
    // celebrity in that posture (SocialInteractionB.Run -> EnterSocializingPosture). When either Sim sits (ISeatedSocialPosture:
    // sofa, bar stool, dining chair), AddSocials builds the impress social as a SeatedSocialInteractionA, which never
    // enters it: the before callback throws a NullReferenceException out of StartSocial, before any impress points are
    // added, so a seated celebrity can never be impressed. EnterSocializingPosture also returns early for scuba and
    // jetpack postures; EA pops the jetpack before a social and its social data blocks these socials under water, so those
    // are guarded the same way here but not seen as reachable. Fix: with no SocializingPosture on the celebrity, the meter
    // is skipped; the points, the impress attempt and EA's "impressed" notice run as EA wrote them. The meter is left off
    // in that case: only SocializingPosture's exit hides it.
    // Scope: celebimpress = every pair, household and selected Sims too (docs/1024 §1; celebimpresshh, once that gate,
    // is dead).
    //
    // Counters: [8289] before callbacks: meter skipped, [8290] after callbacks: meter skipped after EA's points,
    // [8291] exempt (household, hh off), [8292] would (switch off), [8293] errors. Check: CelebrityFansChecks.cs "impress".
    public static partial class Fixes
    {
        static void ApplyCelebrityImpress()
        {
            if (!Instantiator.kCelebImpress) return;  // celebimpresshh needs celebimpress
            Type[] cb = { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            Patch(typeof(SocialCallback), "ImpressCelebrityCallbackBeforeAnimation", cb, typeof(CiHook), "BeforeHook", "BeforeOrig");
            Patch(typeof(SocialCallback), "UpdateCelebrityImpressProgress",
                new Type[] { typeof(Sim), typeof(Sim), typeof(float), typeof(CelebrityManager.CelebrityImpressType), typeof(ulong) },
                typeof(CiHook), "UpdateHook", "UpdateOrig");
        }

        // True when the meter is skipped for this pair (the case is seen and the scope says go). Counts exempt / would.
        static bool CiGo(Sim actor, Sim target)
        {
            if (actor == null || target == null) return false;  // EA's body (it throws for a null Sim as before)
            int s = CelebrityFansCore.ImpressScope(!(target.Posture is Sim.SocializingPosture), IsPlayerSim(actor) || IsPlayerSim(target),
                ShortcutOn("celebimpress"), ShortcutOn("celebimpress"));  // docs/1024 §1: an EA NRE fix, household too; celebimpresshh dead
            if (s == CelebrityFansCore.kGo) return true;
            if (s == CelebrityFansCore.kExempt) PatchCounters()[8291]++;
            else if (s == CelebrityFansCore.kWould) PatchCounters()[8292]++;
            return false;
        }

        public static class CiHook
        {
            public static void BeforeHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                try
                {
                    if (CiGo(actor, target)) { PatchCounters()[8289]++; return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[8293]++; }
                BeforeOrig(actor, target, interaction, topic, i);
            }
            public static void BeforeOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.ImpressCelebrityCallbackBeforeAnimation

            // EA's body adds the points and the attempt, then reads the posture last: with the case seen it still runs whole,
            // and only the NullReferenceException of that last read is taken (the celebrity still out of SocializingPosture).
            // Its earlier reads are actor, target, target.CelebrityManager and the relationship (EA null-checks it): the first
            // three are checked here first, so an exception from them still goes to the caller as in EA.
            public static void UpdateHook(Sim actor, Sim target, float impressPoints, CelebrityManager.CelebrityImpressType impressType, ulong impressValue)
            {
                bool go = false;
                try { go = actor != null && actor.SimDescription != null && target != null && target.SimDescription != null && target.CelebrityManager != null && CiGo(actor, target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[8293]++; }
                if (!go) { UpdateOrig(actor, target, impressPoints, impressType, impressValue); return; }
                try { UpdateOrig(actor, target, impressPoints, impressType, impressValue); }
                catch (NullReferenceException)
                {
                    if (target.Posture is Sim.SocializingPosture) throw;
                    PatchCounters()[8290]++;
                }
            }
            public static void UpdateOrig(Sim actor, Sim target, float impressPoints, CelebrityManager.CelebrityImpressType impressType, ulong impressValue) { } // receives SocialCallback.UpdateCelebrityImpressProgress
        }
    }
}

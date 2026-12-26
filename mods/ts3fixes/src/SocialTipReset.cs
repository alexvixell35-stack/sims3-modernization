using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // socialtipreset (tuning kSocialTipReset, ON by default, EA bug fix; docs/4400).
    //
    // [verified, decompiled SocialComponent.AddSocials] AddSocials declares one greyed-out tooltip callback before its loop
    // and hands it by ref to every candidate's Test. A candidate is listed when its Test passes or the callback is non-null,
    // and each listed social counts towards the per-menu cap (STCData.GetNumSocials, 24). Once one social greys out, the
    // callback stays set, so every later candidate that fails with no tooltip of its own (it should be hidden) is listed
    // and counted as well. The pie menu (PieMenu.TestAndBringUpPieMenu) tests each pair again with a fresh callback and
    // drops the hidden ones, so the player never sees them, but they have used up the cap: real socials later in the list
    // are cut off. Autonomy's social lists go through the same code.
    // Fix: inside AddSocials, each SocialInteractionA.Definition Test starts with a fresh callback (EA's intent: the callback
    // describes the social just tested). The seated and mounted variants inherit that Test, so they are covered too.
    // Nothing else changes: the same candidates are tested in the same order; only hidden socials stop taking slots.
    // The hooks go in only when the switch is on at load; the runtime switch flips between this and EA's shared callback.
    //
    // Counters: [40000] stale tooltip dropped before a social that then failed with no tooltip of its own (NPC actor),
    // [40001] the same for a household or selected actor, [40002] errors, [40003] would (switch off: a social failed silently
    // while an earlier social's tooltip was still set, so EA lists and counts it).
    public static partial class Fixes
    {
        const int kStrFixed = 40000, kStrFixedHh = 40001, kStrErrors = 40002, kStrWould = 40003;
        static int sStrDepth;  // > 0 while AddSocials runs (it does not yield; it can nest only through a Test that builds socials)

        static void ApplySocialTipReset()
        {
            if (!ShortcutOn("socialtipreset")) return;
            if (!Patch(typeof(SocialComponent), "AddSocials", null, typeof(StrHook), "AddHook", "AddOrig")) return;
            Patch(typeof(SocialInteractionA.Definition), "Test",
                new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(StrTestHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): does EA list this social? (AddSocials' rule, PieMenuShowFailureReason aside)
        internal static bool StrListed(bool pass, bool callbackSet) { return pass || callbackSet; }

        public class StrHook
        {
            public void AddHook(Sim actor, Sim target, System.Collections.Generic.List<SocialInteractionCandidate> socials, bool isAutonomous, int maxNumSocials,
                System.Collections.Generic.List<Sims3.Gameplay.Autonomy.InteractionObjectPair> results, string[] inlineParentMenu, TraitNames trait)
            {
                sStrDepth++;
                try { AddOrig(actor, target, socials, isAutonomous, maxNumSocials, results, inlineParentMenu, trait); }
                finally { sStrDepth--; }
            }
            public void AddOrig(Sim actor, Sim target, System.Collections.Generic.List<SocialInteractionCandidate> socials, bool isAutonomous, int maxNumSocials,
                System.Collections.Generic.List<Sims3.Gameplay.Autonomy.InteractionObjectPair> results, string[] inlineParentMenu, TraitNames trait) { } // the original
        }

        public class StrTestHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                GreyedOutTooltipCallback carried = greyedOutTooltipCallback;
                if (sStrDepth <= 0 || carried == null) return TestOrig(ref parameters, ref greyedOutTooltipCallback);
                if (!ShortcutOn("socialtipreset"))
                {
                    InteractionTestResult ea = TestOrig(ref parameters, ref greyedOutTooltipCallback);
                    if (!IUtil.IsPass(ea) && (object)greyedOutTooltipCallback == (object)carried) PatchCounters()[kStrWould]++;
                    return ea;
                }
                GreyedOutTooltipCallback own = null;
                InteractionTestResult r = TestOrig(ref parameters, ref own);
                greyedOutTooltipCallback = own;
                if (!IUtil.IsPass(r) && own == null)
                {
                    int[] c = PatchCounters();
                    try { c[IsPlayerSim(parameters.Actor as Sim) ? kStrFixedHh : kStrFixed]++; }
                    catch (Exception) { c[kStrErrors]++; }
                }
                return r;
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.GenericFail; } // the original
        }

        // SocialTipResetCheck run|result (docs/4400). Read-only.
        //   run     rows of StrListed plus the counters.
        //   result  one line "socialtipreset result (switch on|off): would 40003=, fixed 40000=, fixed hh 40001=, errors 40002="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SocialTipResetCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("socialtipreset");
            string line = "socialtipreset result (switch " + (on ? "on" : "off") + "): would 40003=" + c[kStrWould] + ", fixed 40000=" + c[kStrFixed]
                + ", fixed hh 40001=" + c[kStrFixedHh] + ", errors 40002=" + c[kStrErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "socialtipreset <run|result>";
            bool rows = StrListed(true, false) && StrListed(false, true) && !StrListed(false, false);
            return "socialtipreset check: rows=" + rows + ", AddSocials depth " + sStrDepth + "; " + line;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Leftover EA fixes from two static audits (docs/2033). One fix is built; the doc gives the reasons the other four
    // items were dropped or only documented. simler90's core has the same code [verified, decompiled]. Rules:
    // LeftoversCore.cs, tools/selftest/leftovers. Nothing saved.
    // Counters (block 22720-22759, PatchCounters): [22720] would (an empty-list rule seen for the active Sim with the switch or
    // the hh switch off: EA's call ran with the list; the detection is read-only and the same on and off), [22721] fixed (list
    // hidden for EA's call), [22722] errors; 22723-22759 spare. LeftoversCheck("result") logs one line.
    //
    // traitlearnempty: Relationship.ConsiderLearningAboutTargetSim (after every social of the active Sim) picks one arm of
    //    an else-if chain: partner, target traits, target increased / reduced effectiveness, random trait. The target-trait
    //    arm is taken whenever LHS.TargetTraits is not null and can teach only a positive entry. SocialRuleLHSBase's XML
    //    loader gives every rule with a Trait element a list (empty for a missing `y`), and the shipped social XML writes a
    //    Trait element in every rule, so the three later arms never run (Chat's 25% random trait included). For a rule whose
    //    list has no positive entry the hook hides the list (null) for the length of EA's call, then puts it back; EA's
    //    method does the rest. EA returns at once for a Sim that is not the active one, so only the hh switch reaches it.
    public static partial class Fixes
    {
        static int sLftErrors;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sLftTargetTraits = typeof(SocialRuleLHSBase).GetField("mTargetTraits", kInstAll);
        const int kLftWould = 22720, kLftFixed = 22721, kLftErrors = 22722;

        static void ApplyLeftovers()
        {
            if (sLftTargetTraits == null) { AppliedLog().Add("traitlearnempty: not found: SocialRuleLHSBase.mTargetTraits"); return; }
            Patch(typeof(Relationship), "ConsiderLearningAboutTargetSim", new Type[] { typeof(Sim), typeof(Sim), typeof(SocialRule) }, typeof(LftLearnHook), "LearnHook", "LearnOrig");
        }

        // ---- traitlearnempty ---------------------------------------------------------------------------------------
        // The rule's LHS when its target-trait list is to be hidden for this call, else null. `saved` is the list to put back.
        static SocialRuleLHS LftLearnLhs(Sim sim, Sim target, SocialRule rule, out List<Pair<TraitNames, bool>> saved)
        {
            saved = null;
            if (rule == null || rule.LHS == null || sim == null || target == null) return null;
            SocialRuleLHS lhs = rule.LHS;
            List<Pair<TraitNames, bool>> list = lhs.TargetTraits;
            int positives = 0;
            if (list != null) foreach (Pair<TraitNames, bool> p in list) if (p.Second) positives++;
            if (!LeftoversCore.SkipTargetArm(lhs.Partner == MaybeBool.True, list != null, positives)) return null;
            if (!sim.IsActiveSim) return null;  // EA returns before the arms
            if (!LeftoversCore.Applies(ShortcutOn("traitlearnempty"), ShortcutOn("traitlearnemptyhh"), IsPlayerSim(sim) || IsPlayerSim(target))) { PatchCounters()[kLftWould]++; return null; }  // EA's call runs with the list
            PatchCounters()[kLftFixed]++;
            saved = list;
            return lhs;
        }

        public class LftLearnHook
        {
            public void LearnHook(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                SocialRuleLHS lhs = null;
                List<Pair<TraitNames, bool>> saved = null;
                try { lhs = LftLearnLhs(sim, targetSim, bestEffect, out saved); } catch (Exception) { PatchCounters()[kLftErrors]++; lhs = null; saved = null; }
                if (lhs == null) { LearnOrig(sim, targetSim, bestEffect); return; }
                sLftTargetTraits.SetValue(lhs, null);  // shared rule object: EA's call does not yield, and it is put back below
                try { LearnOrig(sim, targetSim, bestEffect); }
                finally { sLftTargetTraits.SetValue(lhs, saved); }
            }

            // LearnHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void LearnHook_v036(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                SocialRuleLHS lhs = null;
                List<Pair<TraitNames, bool>> saved = null;
                try { lhs = LftLearnLhs(sim, targetSim, bestEffect, out saved); } catch (Exception) { sLftErrors++; lhs = null; saved = null; }
                if (lhs == null) { LearnOrig(sim, targetSim, bestEffect); return; }
                sLftTargetTraits.SetValue(lhs, null);  // shared rule object: EA's call does not yield, and it is put back below
                try { LearnOrig(sim, targetSim, bestEffect); }
                finally { sLftTargetTraits.SetValue(lhs, saved); }
            }
            public void LearnOrig(Sim sim, Sim targetSim, SocialRule bestEffect) { } // receives Relationship.ConsiderLearningAboutTargetSim(Sim, Sim, SocialRule)'s original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string LftSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (1 on a full install) and how often the target-trait arm was skipped this session.
        // 'result': one line "traitlearnempty result (switch on|off): would 22720=<n>, fixed 22721=<n>, errors 22722=<n>", also to ts3native.log.
        public static string LeftoversCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "traitlearnempty result (switch " + (ShortcutOn("traitlearnempty") ? "on" : "off") + "): would " + kLftWould + "=" + c[kLftWould]
                    + ", fixed " + kLftFixed + "=" + c[kLftFixed] + ", errors " + kLftErrors + "=" + c[kLftErrors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "leftovers <status|result>";
            int hooks = EpSwapCount(typeof(LftLearnHook));
            return "leftovers: status hooks=" + hooks + "/1 traitlearnempty=" + c[kLftFixed] + " errors=" + c[kLftErrors]
                + " not-found=" + (sLftTargetTraits == null ? "SocialRuleLHSBase.mTargetTraits" : "none") + " switches=" + LftSw("traitlearnempty");
        }
    }
}

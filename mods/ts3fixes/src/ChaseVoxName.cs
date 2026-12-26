using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // chasevoxname (tuning kChaseVoxName, ON by default, restores EA intent; docs/5603).
    //
    // [verified, decompiled Sim+ChaseBaseClass::PlayVoxCallback and Sim+ChaseSocialInteractionB::PlayVoxCallback] the route
    // callback of a human's chase picks a voice line; on a mean chase a coin flip picks "vo_playchase_meanC" for a child and
    // "\tvo_playchase_meanA" for a teen or older: the adult name starts with a TAB. Every other name in both methods (run,
    // mean_chased, child variants) has none, and a whole-tree grep finds no other string literal that starts with a tab.
    // Audio.StartObjectSound passes the name to the engine unchanged. [inferred, not checked in the native code] the
    // engine does not trim it, so half of the adult mean-chase voice rolls play nothing.
    // Fix: the two callbacks run EA's body with the name "vo_playchase_meanA". If the engine trims names, this changes
    // nothing. Hooks only when the switch is on at load. All Sims (a voice line).
    //
    // Counters: [47230] fixed (the adult mean-chase line played under its real name), [47231] would (switch off, the
    // tab name was played), [47232] errors.
    public static partial class Fixes
    {
        const int kCvnFixed = 47230, kCvnWould = 47231, kCvnErrors = 47232;
        static readonly Type sCvnBType = typeof(Sim).GetNestedType("ChaseSocialInteractionB", BindingFlags.Public | BindingFlags.NonPublic);
        const string kCvnBad = "\tvo_playchase_meanA", kCvnGood = "vo_playchase_meanA";

        static void ApplyChaseVoxName()
        {
            if (!ShortcutOn("chasevoxname")) return;
            Type[] sig = new Type[] { typeof(Route), typeof(RouteEvent) };
            Patch(typeof(Sim.ChaseBaseClass), "PlayVoxCallback", sig, typeof(CvnHook), "BaseHook", "BaseOrig");
            if (sCvnBType == null) { AppliedLog().Add("chasevoxname: not found: Sim+ChaseSocialInteractionB (its callback stays EA's)"); return; }
            Patch(sCvnBType, "PlayVoxCallback", sig, typeof(CvnHook), "BHook", "BOrig");
        }

        // Pure (also used by the check): EA's name pick for one call. mean: a mean chase; heads: EA's coin flip; child: ChildOrBelow.
        internal static string CvnName(bool on, bool mean, bool heads, bool child)
        {
            if (mean && heads) return child ? "vo_playchase_meanC" : (on ? kCvnGood : kCvnBad);
            if (mean) return child ? "vo_mean_chasedC" : "vo_mean_chasedA";
            return child ? "vo_playtag_runC" : "vo_playtag_runA";
        }

        // EA's PlayVoxCallback body for actor with the chase's mean flag (the same single coin flip, only when mean).
        static void CvnPlay(Sim actor, bool mean)
        {
            bool child = actor.SimDescription.ChildOrBelow;
            bool heads = mean && RandomUtil.CoinFlip();
            bool on = ShortcutOn("chasevoxname");
            string name = CvnName(on, mean, heads, child);
            if (name == kCvnBad) PatchCounters()[kCvnWould]++;
            else if (mean && heads && !child) PatchCounters()[kCvnFixed]++;
            Audio.StartObjectSound(actor.ObjectId, name, false);
        }

        public class CvnHook
        {
            public void BaseHook(Route r, RouteEvent re)
            {
                Sim.ChaseBaseClass self = (object)this as Sim.ChaseBaseClass;
                bool done = false;
                try { if (self != null && self.Actor != null) { CvnPlay(self.Actor, self.IsMeanChase); done = true; } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCvnErrors]++; }
                if (!done) BaseOrig(r, re);
            }
            public void BaseOrig(Route r, RouteEvent re) { } // receives Sim+ChaseBaseClass.PlayVoxCallback

            public void BHook(Route r, RouteEvent re)
            {
                InteractionInstance self = (object)this as InteractionInstance;
                bool done = false;
                try
                {
                    if (self != null && self.InstanceActor != null)
                    {
                        Sim.ChaseBaseClass chase = self.LinkedInteractionInstance as Sim.ChaseBaseClass;
                        if (chase != null) CvnPlay((Sim)self.InstanceActor, chase.IsMeanChase);  // EA: nothing without a linked chase
                        done = true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCvnErrors]++; }
                if (!done) BOrig(r, re);
            }
            public void BOrig(Route r, RouteEvent re) { } // receives Sim+ChaseSocialInteractionB.PlayVoxCallback
        }

        // ChaseVoxNameCheck run|result (read-only). Rows: only the adult mean-chase heads pick changes, to the name without the tab.
        public static object ChaseVoxNameCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "chasevoxname result (switch " + (ShortcutOn("chasevoxname") ? "on" : "off") + "): would " + kCvnWould + "=" + c[kCvnWould]
                    + ", fixed " + kCvnFixed + "=" + c[kCvnFixed] + ", errors " + kCvnErrors + "=" + c[kCvnErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "chasevoxname <run|result>";
            bool on = ShortcutOn("chasevoxname");
            bool rows = CvnName(false, true, true, false) == kCvnBad && CvnName(true, true, true, false) == kCvnGood
                && CvnName(true, true, true, true) == "vo_playchase_meanC" && CvnName(true, true, false, false) == "vo_mean_chasedA"
                && CvnName(true, false, true, false) == "vo_playtag_runA";
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "chasevoxname check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; hooks=" + EpSwapCount(typeof(CvnHook)) + "/2; verdict: " + verdict
                + "; would " + kCvnWould + "=" + c[kCvnWould] + ", fixed " + kCvnFixed + "=" + c[kCvnFixed] + ", errors " + kCvnErrors + "=" + c[kCvnErrors];
        }
    }
}

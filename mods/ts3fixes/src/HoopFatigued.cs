using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // hoopfatigued (tuning kHoopFatigued, ON by default, restores EA intent; docs/2137). Store basketball hoop.
    //
    // [verified, decompiled Sims3.Store.Objects.BBallHoop] The Dunk / Free-throw contest (ChallengePlayer) greys out with
    // the "Fatigued" tooltip when the asking Sim has the Fatigued moodlet. Its partner list (FindPossiblePlayer2s) filters
    // the other Sims on motive distress and three mood states, but not on Fatigued. Both Sims then get a PlayTogether, whose
    // Test is always true and whose Run returns false at once for a Sim with Fatigued. So a contest with a fatigued partner
    // is offered, picked, and then falls apart with no tooltip and no reason.
    // Fix: the partner list also leaves out Sims with Fatigued, the test EA applies to the asking Sim and to PlayTogether.
    // With nobody left EA's own "no one to play with" tooltip shows. Nothing a player ordered is blocked that EA's Run
    // would not have failed anyway. All Sims.
    //
    // Counters: [28604] would (a fatigued Sim in the list with the runtime switch off: EA's list kept), [28605] fixed
    // (lists a fatigued Sim was taken out of), [28606] errors. Check: HoopFatiguedChecks.cs.
    public static partial class Fixes
    {
        const int kHfgWould = 28604, kHfgFixed = 28605, kHfgErrors = 28606;

        static void ApplyHoopFatigued()
        {
            if (!ShortcutOn("hoopfatigued")) return;
            Type ch = typeof(BBallHoop).GetNestedType("ChallengePlayer", BindingFlags.NonPublic | BindingFlags.Public);
            Type def = ch == null ? null : ch.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
            if (def == null) { AppliedLog().Add("hoopfatigued: not found: BBallHoop+ChallengePlayer+Definition (not patched)"); return; }
            Patch(def, "FindPossiblePlayer2s", null, typeof(HfgHook), "FindHook", "FindOrig");
        }

        // Pure (also used by the check): does a listed partner stay? A fatigued one goes only with the switch on.
        internal static bool HfgKeep(bool fatigued, bool on)
        {
            return !(fatigued && on);
        }

        static bool HfgFatigued(SimDescription d)
        {
            Sim s = d == null ? null : d.CreatedSim;
            return s != null && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.Fatigued);
        }

        public class HfgHook
        {
            public static List<SimDescription> FindHook(Sim Actor, Lot lot, bool isDunkContest)
            {
                List<SimDescription> list = FindOrig(Actor, lot, isDunkContest);
                if (list == null || list.Count == 0) return list;
                int[] c = PatchCounters();
                try
                {
                    int n = 0;
                    for (int i = 0; i < list.Count; i++) if (HfgFatigued(list[i])) n++;  // index loop: a hook may not hold an enumerator across a game call
                    if (n == 0) return list;
                    bool on = ShortcutOn("hoopfatigued");
                    if (!on) { c[kHfgWould]++; return list; }
                    list.RemoveAll(delegate(SimDescription d) { return !HfgKeep(HfgFatigued(d), true); });
                    c[kHfgFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHfgErrors]++; }
                return list;
            }
            public static List<SimDescription> FindOrig(Sim Actor, Lot lot, bool isDunkContest) { return null; } // receives FindPossiblePlayer2s's original body
        }
    }
}

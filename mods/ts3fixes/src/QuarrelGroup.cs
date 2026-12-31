using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // quarrelgroup (docs/12619), ON by default (EA bug fix). No tuning change, nothing new in a save.
    // [verified, decompiled] When a Sim leaves a talk that went badly, Conversation.RemoveSim takes every Sim who STAYS out of the stayer's group
    // (MemberConflict). It asks neither whether the one who left is in that group nor whether the stayer leads it. EA's own check every 15 minutes
    // (GroupingSituation.ValidateGroupCallback) compares members of one group only and never takes the leader out for a quarrel.
    // The same rule here: no shared group, nobody leaves. The stayer leads the group: the one who left the talk leaves it. Two plain members: as EA has it.
    public static partial class Fixes
    {
        const int kGtlWould = 121000;  // would / quarrel with a Sim outside the group / quarrel with the leader / errors
        static Sim sGtlLeaves;         // the Sim who is leaving a talk right now

        class GtlTalkHook
        {
            public void RemoveHook(Sim sim)
            {
                Sim before = sGtlLeaves;
                sGtlLeaves = sim;
                try { RemoveOrig(sim); }
                finally { sGtlLeaves = before; }
            }
            public void RemoveOrig(Sim sim) { } // receives Conversation.RemoveSim
        }

        // Who has to leave the group instead of the Sim who stayed in the talk; null = nobody.
        static Sim GtlWho(Sim stays, Sim left)
        {
            GroupingSituation g = stays.GetSituationOfType<GroupingSituation>();
            if (g == null || left == null || left == stays) return stays;
            if (left.GetSituationOfType<GroupingSituation>() != g) return null;
            return g.Leader == stays ? left : stays;
        }

        class GtlGroupHook
        {
            public static void GroupHook(Sim s, GroupingSituation.LeavingReasons reason)
            {
                Sim who = s;
                try
                {
                    if (reason == GroupingSituation.LeavingReasons.MemberConflict && sGtlLeaves != null && s != null) who = GtlWho(s, sGtlLeaves);
                    if (who != s)
                    {
                        int[] c = PatchCounters();
                        c[kGtlWould]++;
                        if (!ShortcutOn("quarrelgroup")) who = s;
                        else c[who == null ? kGtlWould + 1 : kGtlWould + 2]++;
                    }
                }
                catch (Exception) { PatchCounters()[kGtlWould + 3]++; who = s; }
                if (who != null) GroupOrig(who, reason);
            }
            public static void GroupOrig(Sim s, GroupingSituation.LeavingReasons reason) { } // receives GroupingSituation.RemoveSimFromGroupSituation
        }

        static void ApplyQuarrelGroup()
        {
            Patch(typeof(Conversation), "RemoveSim", new Type[] { typeof(Sim) }, typeof(GtlTalkHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(GroupingSituation), "RemoveSimFromGroupSituation", new Type[] { typeof(Sim), typeof(GroupingSituation.LeavingReasons) }, typeof(GtlGroupHook), "GroupHook", "GroupOrig");
            AppliedLog().Add("quarrelgroup: a quarrel takes nobody out of a group the other Sim is not in, and never its leader (docs/12619)");
        }
    }
}

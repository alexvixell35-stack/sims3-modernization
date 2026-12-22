using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // groupieclear (tuning kGroupieClear, ON by default, restores EA intent; docs/5006). A group keeps the Excellent Groupie
    // bonus after the groupie has left it.
    //
    // [verified, decompiled GroupingSituation] The periodic group check sets mExcellentGroupieId to the first participant
    // with the ExcellentGroupie trait (only while it is 0). GetLeavingHappiness then loosens every member's unhappy-exit
    // thresholds (TraitTuning.ExcellentGroupie* modifiers) while it is non-zero, and the end-of-group message names that Sim
    // (GroupEpicFailAppend and siblings). Nothing ever clears it: OnParticipantRemoved, RemoveFromParticipantList and the
    // leader swap leave it, so after the groupie goes home the rest of the group still gets the bonus and the final message
    // credits a Sim who is not there. The check would pick a new groupie only once the id is 0.
    // Fix: after EA's OnParticipantRemoved (which already scored and showed the leaving Sim's own result), the id is cleared
    // when it is the leaving Sim's. The next group check then picks another Excellent Groupie in the group, if any.
    // Counters: [43660] cleared (on), [43661] would (runtime switch off), [43662] errors. Check: GroupieClearChecks.cs.
    public static partial class Fixes
    {
        const int kGcFixed = 43660, kGcWould = 43661, kGcErrors = 43662;
        static FieldInfo sGcGroupie;

        static void ApplyGroupieClear()
        {
            if (!ShortcutOn("groupieclear")) return;
            sGcGroupie = typeof(GroupingSituation).GetField("mExcellentGroupieId", kInstAll);
            if (sGcGroupie == null) { AppliedLog().Add("groupieclear: GroupingSituation.mExcellentGroupieId not found, not patched"); return; }
            Patch(typeof(GroupingSituation), "OnParticipantRemoved", new Type[] { typeof(Sim), typeof(GroupingSituation.LeavingReasons) }, typeof(GcHook), "RemovedHook", "RemovedOrig");
        }

        // Pure (also used by the check): 0 nothing, 1 would (off), 2 clear.
        internal static int GcAction(bool on, ulong groupieId, ulong leavingId)
        {
            if (groupieId == 0 || leavingId != groupieId) return 0;
            return on ? 2 : 1;
        }

        public class GcHook
        {
            public void RemovedHook(Sim participant, GroupingSituation.LeavingReasons reason)
            {
                ulong leaving = 0;
                try { leaving = participant != null && participant.SimDescription != null ? participant.SimDescription.SimDescriptionId : 0; }
                catch (Exception) { PatchCounters()[kGcErrors]++; }
                RemovedOrig(participant, reason);
                try
                {
                    int act = GcAction(ShortcutOn("groupieclear"), (ulong)sGcGroupie.GetValue(this), leaving);
                    if (act == 1) PatchCounters()[kGcWould]++;
                    else if (act == 2) { sGcGroupie.SetValue(this, 0UL); PatchCounters()[kGcFixed]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGcErrors]++; }
            }
            public void RemovedOrig(Sim participant, GroupingSituation.LeavingReasons reason) { } // GroupingSituation.OnParticipantRemoved
        }
    }
}

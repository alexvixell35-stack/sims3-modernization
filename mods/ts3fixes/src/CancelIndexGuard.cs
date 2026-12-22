using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // cancelindexguard (tuning kCancelIndexGuard, ON by default, crash guard; docs/4402).
    //
    // [verified, decompiled InteractionQueue] CancelUserDirectedInteractions / CancelAutonomousInteractions /
    // CancelAllInteractions count an index down from Count-1 and call CancelNthInteraction(index) for each entry. That runs
    // RemoveInteraction -> CleanupInteraction, which cancels the linked interaction (InstanceActor's queue, which can be this
    // queue), fires the entry's OnFailure callback (situation, carpool, put-down callbacks) and raises QueueChanged. When one
    // of those removes another entry of the same queue, the next index is past the end and mInteractionList[index] throws
    // ArgumentOutOfRangeException in the middle of a reset, a travel cleanup or a situation exit; the entries below it are
    // never cancelled. CancelNthInteraction itself indexes without a range check too (a caller with a stale index).
    // Fix: an index that no longer exists is skipped and the loop goes on with the entries that are left. Nothing extra is
    // cancelled and nothing is reordered: the same entries are cancelled in the same order as when nothing shrinks the list.
    // The hooks go in only when the switch is on at load; with the runtime switch off they keep EA's throw and count it.
    //
    // Counters: [40020] stale index skipped (NPC queue), [40021] the same on a household or selected Sim's queue,
    // [40022] errors, [40023] would (switch off: the stale index throws as in EA).
    public static partial class Fixes
    {
        const int kCigFixed = 40020, kCigHh = 40021, kCigErrors = 40022, kCigWould = 40023;
        static FieldInfo sCigActor;

        static void ApplyCancelIndexGuard()
        {
            if (!ShortcutOn("cancelindexguard")) return;
            sCigActor = typeof(InteractionQueue).GetField("mActor", BindingFlags.Instance | BindingFlags.NonPublic);
            Patch(typeof(InteractionQueue), "CancelUserDirectedInteractions", null, typeof(CigHook), "UserHook", "UserOrig");
            Patch(typeof(InteractionQueue), "CancelAutonomousInteractions", null, typeof(CigHook), "AutoHook", "AutoOrig");
            Patch(typeof(InteractionQueue), "CancelAllInteractions", null, typeof(CigHook), "AllHook", "AllOrig");
            Patch(typeof(InteractionQueue), "CancelNthInteraction", new Type[] { typeof(int), typeof(bool), typeof(ExitReason) }, typeof(CigHook), "NthHook", "NthOrig");
        }

        // Pure (also used by the check): is this index still in the list?
        internal static bool CigInRange(int index, int count) { return index >= 0 && index < count; }

        // A stale index: counted; with the switch off EA's indexer runs and throws as before.
        static void CigStale(InteractionQueue q, List<InteractionInstance> l, int index)
        {
            int[] c = PatchCounters();
            if (!ShortcutOn("cancelindexguard")) { c[kCigWould]++; InteractionInstance throws = l[index]; return; }
            bool hh = true;
            try { hh = IsPlayerSim(sCigActor != null ? sCigActor.GetValue(q) as Sim : null); } catch (Exception) { c[kCigErrors]++; }
            c[hh ? kCigHh : kCigFixed]++;
        }

        // EA's loop (count down, cancel each match) with a range check before each index. kind: 0 all, 1 user-directed, 2 autonomous.
        static void CigCancel(InteractionQueue q, int kind)
        {
            List<InteractionInstance> l = q.InteractionList as List<InteractionInstance>;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                if (!CigInRange(i, l.Count)) { CigStale(q, l, i); continue; }
                InteractionInstance ii = l[i];
                if (kind == 1 && !ii.GetInteractionParameters().UserDirected) continue;
                if (kind == 2 && !ii.Autonomous) continue;
                q.CancelNthInteraction(i);
            }
        }

        public class CigHook
        {
            public void UserHook()
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                if (!(q.InteractionList is List<InteractionInstance>)) { UserOrig(); return; }
                CigCancel(q, 1);
            }
            public void UserOrig() { } // the original
            public void AutoHook()
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                if (!(q.InteractionList is List<InteractionInstance>)) { AutoOrig(); return; }
                CigCancel(q, 2);
            }
            public void AutoOrig() { } // the original
            public void AllHook()
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                if (!(q.InteractionList is List<InteractionInstance>)) { AllOrig(); return; }
                CigCancel(q, 0);
            }
            public void AllOrig() { } // the original
            public void NthHook(int index, bool succeeded, ExitReason reasonToExit)
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                List<InteractionInstance> l = q.InteractionList as List<InteractionInstance>;
                if (l != null && !CigInRange(index, l.Count))
                {
                    if (!ShortcutOn("cancelindexguard")) { PatchCounters()[kCigWould]++; NthOrig(index, succeeded, reasonToExit); return; }  // EA throws
                    CigStale(q, l, index);
                    return;
                }
                NthOrig(index, succeeded, reasonToExit);
            }
            public void NthOrig(int index, bool succeeded, ExitReason reasonToExit) { } // the original
        }

        // CancelIndexGuardCheck run|result (docs/4402). Read-only.
        public static object CancelIndexGuardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("cancelindexguard");
            string line = "cancelindexguard result (switch " + (on ? "on" : "off") + "): would 40023=" + c[kCigWould] + ", fixed 40020=" + c[kCigFixed]
                + ", fixed hh 40021=" + c[kCigHh] + ", errors 40022=" + c[kCigErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "cancelindexguard <run|result>";
            bool rows = CigInRange(0, 1) && !CigInRange(1, 1) && !CigInRange(-1, 3) && !CigInRange(0, 0);
            return "cancelindexguard check: rows=" + rows + ", mActor field " + (sCigActor != null) + "; " + line;
        }
    }
}

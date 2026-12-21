using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // dancerleave (tuning kDancerLeave, ON by default: a stuck-NPC cleanup through EA's own path; docs/2565).
    //
    // [verified, decompiled DancerServiceSituation+PerformingChildSituation]
    //  1. OnStereoTurnOnFailure (route to or turn-on of the stereo failed; also reached from OnStereoPutDownFailure with no
    //     stereo on the lot, and for a helper dancer whose WaitForStereo timed out because the first dancer's stereo never
    //     came on) shows "CantReachObject" (first dancer) and calls OnFinished, which only destroys the stereo and stops the
    //     watchers. Nothing changes the state: the only ways out of Performing are the dance's callbacks (OnDanceFinished /
    //     OnDanceCancelled -> SetToSocializingState). The first dancer's mFinishedAlarm later calls OnFinished again, still
    //     with no state change; a helper has no alarm. The dancer stays on the lot with the BeDancer work motive and the
    //     service role until the player dismisses or fires them.
    //     Fix: after EA's body, run EA's OnDanceFinished(actor, x), the same tail EA's OnDanceCancelled runs after its own
    //     OnFinished: the worker's dancer interactions are removed and EA's SetToSocializingState / SetVisitToSocializing
    //     end the service (EA's leaving message and charge, as on every other end of a dance) and make the dancer a guest
    //     who later leaves by EA's visit rules. Only while this Performing state is still the leaf.
    //  2. OnRouteToHostSuccess (first dancer): when Worker.TryAddObjectToInventory(new stereo) fails it calls Exit() with no
    //     return, then arms an AlwaysPersisted mFinishedAlarm owned by the exited state and force-pushes PutDown of a stereo
    //     the exit's Dispose already destroyed (mStereo is null by then). Fix: the hook does EA's stereo creation and
    //     inventory add first (the same two calls), and on failure runs EA's Exit() and returns; on success it stores the
    //     stereo and EA's body runs (it skips creation when mStereo is set).
    // Service NPCs only in practice; no teleport, fake or save change (CLAUDE.md, docs/1024).
    //
    // Counters: [13550] dancer sent to socializing after a stereo failure, [13551] exit with return (inventory add failed),
    // [13552] errors (EA's body only), [14410] would (switch off: a live Performing state left stuck after EA's stereo
    // failure), [14411] would (switch off: EA's inventory-failure Exit ran on and armed the alarm and PutDown).
    // Check: DancerLeaveChecks.cs.
    public static partial class Fixes
    {
        const int kDlvLeft = 13550, kDlvInvExit = 13551, kDlvErrors = 13552, kDlvWould = 14410, kDlvWouldInv = 14411;
        static readonly Type sDlvPerf = typeof(DancerServiceSituation).GetNestedType("PerformingChildSituation", BindingFlags.NonPublic);
        static readonly MethodInfo sDlvDanceFinished = sDlvPerf == null ? null : sDlvPerf.GetMethod("OnDanceFinished", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo sDlvStereo = sDlvPerf == null ? null : sDlvPerf.GetField("mStereo", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly FieldInfo sDlvFirst = typeof(DancerServiceSituation).GetField("mIsFirstDancer", BindingFlags.NonPublic | BindingFlags.Instance);

        static void ApplyDancerLeave()
        {
            if (!ShortcutOn("dancerleave")) return;
            if (sDlvPerf == null || sDlvDanceFinished == null || sDlvStereo == null || sDlvFirst == null)
            { AppliedLog().Add("dancerleave: DancerServiceSituation+PerformingChildSituation members not found, not patched"); return; }
            Patch(sDlvPerf, "OnStereoTurnOnFailure", typeof(DlvFailHook), "OnStereoTurnOnFailureHook", "OnStereoTurnOnFailureOrig");
            Patch(sDlvPerf, "OnRouteToHostSuccess", typeof(DlvRouteHook), "OnRouteToHostSuccessHook", "OnRouteToHostSuccessOrig");
        }

        // Pure (also used by the check): does the failure path move the dancer on? Only for a live, current Performing state.
        internal static bool DlvMoveOn(bool on, bool exited, bool isLeaf)
        {
            return on && !exited && isLeaf;
        }

        static bool DlvCurrent(Situation st)
        {
            Situation p = st.GenericParent;
            return p != null && !p.SituationExited && p.GetLeaf() == st;
        }

        public class DlvFailHook
        {
            public void OnStereoTurnOnFailureHook(Sim actor, float x)
            {
                OnStereoTurnOnFailureOrig(actor, x);
                try
                {
                    object self = this;
                    Situation st = (Situation)self;
                    // read-only detection first (the same cost as the on path), so the off arm counts the case too
                    if (actor == null || !DlvMoveOn(true, st.SituationExited, DlvCurrent(st))) return;
                    if (!ShortcutOn("dancerleave")) { PatchCounters()[kDlvWould]++; return; }
                    PatchCounters()[kDlvLeft]++;
                    sDlvDanceFinished.Invoke(self, new object[] { actor, x });
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDlvErrors]++; }
            }
            public void OnStereoTurnOnFailureOrig(Sim actor, float x) { } // receives PerformingChildSituation.OnStereoTurnOnFailure's original body
        }

        public class DlvRouteHook
        {
            public void OnRouteToHostSuccessHook(Sim actor, float x)
            {
                object self = this;
                Situation st = (Situation)self;
                DancerServiceSituation parent = st.GenericParent as DancerServiceSituation;
                bool firstNoStereo = parent != null && (bool)sDlvFirst.GetValue(parent) && sDlvStereo.GetValue(self) == null;
                bool on = ShortcutOn("dancerleave");
                if (firstNoStereo && on)
                {
                    // EA's two calls, then EA's Exit with the missing return
                    IStereo stereo = GlobalFunctions.CreateObjectOutOfWorld("StereoCheapContemporary", "Sims3.Gameplay.Objects.Electronics.StereoCheapDancer", null) as IStereo;
                    sDlvStereo.SetValue(self, stereo);
                    if (!parent.Worker.TryAddObjectToInventory(stereo))
                    {
                        PatchCounters()[kDlvInvExit]++;
                        st.Exit();
                        return;
                    }
                }
                try { OnRouteToHostSuccessOrig(actor, x); }
                finally
                {
                    // off: EA's body exited the state on a failed inventory add and still ran on (it may throw on the null stereo)
                    if (firstNoStereo && !on && st.SituationExited) PatchCounters()[kDlvWouldInv]++;
                }
            }
            public void OnRouteToHostSuccessOrig(Sim actor, float x) { } // receives PerformingChildSituation.OnRouteToHostSuccess's original body
        }
    }
}

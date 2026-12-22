using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three fixes for transformations whose outfit is late (docs/6101), each behind its own switch, all ON by default (EA bug
    // fixes). No tuning value changes, no player order is touched, every Sim (docs/1024). [verified, decompiled] each.
    //
    // feralcancel (kFeralCancel): OccultWerewolf+TransformationBase.Run returns true on its Canceled path too, and
    //   TransformationToWerewolf.Run then adds FeralChange for a forced change, so a change that was cancelled (outfitwaitcap's
    //   cap, a cure, any script cancel) leaves a Sim in human form with the feral moodlet and its socials. Fix: the base Run
    //   clears the feral mark when the Sim did not get the wolf buff. Counters [50220] would, [50221] fixed, [50222] errors.
    // transformlateswap (kTransformLateSwap): the wolf, zombie (two), robot form and toad changes wait for the outfit with
    //   DoLoop(ExitReason.Default) and then test only Canceled, so any other exit reason (a higher priority push, an
    //   interruption) plays the change before the outfit is ready. ApplyTransformedOutfitSwap then applies the effects and swaps
    //   to an outfit that is not there; when it arrives only the interaction's own flag is set, so the Sim keeps the buff and
    //   the old look. Fix: when the outfit is still on its way, apply the effects (EA's ApplyEffects) and do EA's swap when it
    //   arrives, or drop it if the buff is gone by then. Counters [50223] would, [50224] fixed, [50225] errors.
    // moodlampwait (kMoodLampWait): MoodLamp.GoToMoodLamp waits for the Singed outfit after the shock with no other end. A Sim
    //   that still has the Singed moodlet but wears something else only gets the moodlet refreshed (Buff.OnReAddition), so no
    //   outfit change starts and the fairy stays in the lamp, hidden, for good. Fix: when no outfit change is on its way the wait
    //   ends as if ready, and EA's shock and exit animations play. Counters [50226] would, [50227] fixed, [50228] errors.
    // 50229-50239 spare.
    public static partial class Fixes
    {
        const int kFcnWould = 50220, kFcnFixed = 50221, kFcnErrors = 50222;
        const int kTlsWould = 50223, kTlsFixed = 50224, kTlsErrors = 50225;
        const int kMlwWould = 50226, kMlwFixed = 50227, kMlwErrors = 50228;
        static readonly FieldInfo sTlsWaiting = typeof(CASUtils).GetField("sClothingSwapDelegates", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static object sMlwCounted;  // the last lamp visit counted with the switch off (one count per wait)

        static void ApplyTransformSwap()
        {
            if (ShortcutOn("feralcancel"))
                Patch(typeof(OccultWerewolf.TransformationBase), "Run", Type.EmptyTypes, typeof(FcnHook), "RunHook", "RunOrig");
            if (ShortcutOn("transformlateswap"))
            {
                if (sTlsWaiting == null) AppliedLog().Add("transformlateswap: not found: CASUtils.sClothingSwapDelegates");
                else Patch(typeof(BuffTransformation.BuffTransformationInstance), "ApplyTransformedOutfitSwap", Type.EmptyTypes, typeof(TlsHook), "SwapHook", "SwapOrig");
            }
            if (ShortcutOn("moodlampwait"))
            {
                Type lamp = typeof(Sims3.Gameplay.Objects.Electronics.TV).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp+GoToMoodLamp");  // MoodLamp is internal
                if (lamp == null) AppliedLog().Add("moodlampwait: not found: MoodLamp+GoToMoodLamp");
                else Patch(lamp, "IdleUntilOutfitIsReady", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(MlwHook), "IdleHook", "IdleOrig");
            }
        }

        // Pure (also used by the check): is the outfit still on its way? pending: Sim.IsOutfitPending; waiting: the engine has not
        // called back yet; ours: the callback belongs to an interaction (the five waits), not to EA's own swap or a clothes change.
        internal static bool TlsLate(bool pending, bool waiting, bool ours) { return ours && (waiting || !pending); }

        public class FcnHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                if (!r) return false;
                int[] c = PatchCounters();
                try
                {
                    OccultWerewolf.TransformationToWerewolf t = (object)this as OccultWerewolf.TransformationToWerewolf;
                    if (t != null && t.FeralChange)
                    {
                        Sim s = t.InstanceActor;
                        if (s != null && s.BuffManager != null && !s.BuffManager.HasElement(BuffNames.Werewolf))
                        {
                            if (ShortcutOn("feralcancel")) { t.FeralChange = false; c[kFcnFixed]++; }
                            else c[kFcnWould]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFcnErrors]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // Derives from EA's class for its protected ApplyEffects (a virtual call: the werewolf's override runs) and mAbort.
        public class TlsHook : BuffTransformation.BuffTransformationInstance
        {
            public void SwapHook()
            {
                int[] c = PatchCounters();
                bool late = false;
                try
                {
                    Sim s = !mAbort && TargetSim != null ? TargetSim.CreatedSim : null;
                    if (s != null)
                    {
                        Dictionary<ulong, CASUtils.SwapReadyCallback> d = (Dictionary<ulong, CASUtils.SwapReadyCallback>)sTlsWaiting.GetValue(null);
                        CASUtils.SwapReadyCallback cb;
                        bool pending = s.IsOutfitPending(), waiting = d.TryGetValue(s.ObjectId.Value, out cb);
                        if (!waiting) cb = OutfitReadyCallback;
                        // not generated yet: nothing pending and the buff still holds the interaction's callback
                        late = TlsLate(pending, waiting, cb != null && cb.Target is InteractionInstance);
                        if (late)
                        {
                            if (!ShortcutOn("transformlateswap")) { c[kTlsWould]++; late = false; }
                            else
                            {
                                TlsLater l = new TlsLater(this, s);
                                if (waiting) d[s.ObjectId.Value] = l.Ready;
                                else SetOutfitReadyCallback(l.Ready);
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTlsErrors]++; late = false; }
                if (late) ApplyEffects(TargetSim.CreatedSim, this);
                else SwapOrig();
            }
            public void SwapOrig() { }
        }

        // The outfit has arrived: EA's second half of ApplyTransformedOutfitSwap, unless the transformation is over by then.
        sealed class TlsLater
        {
            readonly BuffTransformation.BuffTransformationInstance mBi;
            readonly Sim mSim;
            public TlsLater(BuffTransformation.BuffTransformationInstance bi, Sim s) { mBi = bi; mSim = s; }
            public void Ready()
            {
                int[] c = PatchCounters();
                try
                {
                    if (mSim.HasBeenDestroyed || mSim.BuffManager == null) return;
                    if (!object.ReferenceEquals(mSim.BuffManager.GetElement(mBi.BuffGuid), mBi)) { mSim.AbortOutfitDelayedSwap(); return; }
                    Sim.CensorType censor = mSim.GetCensorType;
                    mSim.DoOutfitDelayedSwap();
                    if (censor != Sim.CensorType.None) mSim.EnableCensor(censor);
                    c[kTlsFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTlsErrors]++; }
            }
        }

        public class MlwHook
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                IdleOrig(smc, loopData);
                int[] c = PatchCounters();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s == null || s.CurrentOutfitCategory == OutfitCategories.Singed || s.IsOutfitPending()) return;
                    if (ShortcutOn("moodlampwait")) { s.AddExitReason(ExitReason.StageComplete); c[kMlwFixed]++; }
                    else if (!object.ReferenceEquals(sMlwCounted, this)) { sMlwCounted = this; c[kMlwWould]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMlwErrors]++; }
            }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }
    }
}

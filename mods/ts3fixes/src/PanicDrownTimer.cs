using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // panicdrowntimer (tuning kPanicDrownTimer, default ON as an EA-intent fix; docs/2747). EA bug fix, all Sims.
    //
    // [verified, decompiled Lifeguard+PanicAttack.DrownDelegate, InteractionInstance.LoopData] A drowning Sim (Island
    // Paradise lifeguard career) loops until the lifeguard arrives. Past kDrownTimeout the loop gives up, unless the
    // lifeguard's current interaction is Rescue: then EA writes `loopData.mLifeTime = 0f` to restart the timeout.
    // LoopData is a struct passed by value, so the write changes a copy and the timeout never restarts. While the
    // lifeguard stays in Rescue the Sim still waits (the check repeats each pass); but once the timeout has passed, any
    // pass on which Rescue is not the lifeguard's current interaction ends the wait at once, where EA meant a further
    // kDrownTimeout.
    // Fix: DrownDelegate is swapped. The hook keeps, per running interaction, the lifetime at EA's last reset, and hands
    // EA's body a LoopData whose lifetime counts from there. EA's body always runs; only the lifetime it sees changes.
    // No tuning value changes. The reset points are held in a small static table (not saved; after a load the timer
    // counts from the loop's own lifetime again, as EA's does).
    // The hook installs only when the switch is on at load; the runtime switch decides per call.
    //
    // Counters: [28516] waits EA ended early with the switch off (once per interaction), [28517] waits kept on the
    // restarted timeout (once per reset), [28518] errors. Rule: PanicDrownTimerCore.cs (tools/selftest/panicdrowntimer).
    public static partial class Fixes
    {
        const int kPdtWould = 28516, kPdtFixed = 28517, kPdtErrors = 28518, kPdtMax = 32;
        const BindingFlags kPdtAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sPdtTimeout = typeof(Lifeguard.PanicAttack).GetField("kDrownTimeout", kPdtAny), sPdtArrived = typeof(Lifeguard.PanicAttack).GetField("mLifeguardArrived", kPdtAny);

        class PdtEntry { public float ResetAt; public bool Counted; }
        static readonly Dictionary<Lifeguard.PanicAttack, PdtEntry> sPdt = new Dictionary<Lifeguard.PanicAttack, PdtEntry>();

        static void ApplyPanicDrownTimer()
        {
            if (!Instantiator.kPanicDrownTimer) return;
            if (sPdtTimeout == null || sPdtArrived == null) { AppliedLog().Add("panicdrowntimer: not found: Lifeguard+PanicAttack.kDrownTimeout / mLifeguardArrived"); return; }
            Patch(typeof(Lifeguard.PanicAttack), "DrownDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PdtHook), "DrownHook", "DrownOrig");
        }

        public class PdtHook
        {
            public void DrownHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                loopData.mLifeTime = PdtLife((object)this as Lifeguard.PanicAttack, loopData.mLifeTime);
                DrownOrig(smc, loopData);
            }
            public void DrownOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives Lifeguard+PanicAttack.DrownDelegate
        }

        // Is the lifeguard's current interaction Rescue? (EA's own test; a missing lifeguard Sim is "no" here.)
        static bool PdtRescuing(Lifeguard.PanicAttack pa)
        {
            SimDescription d = SimDescription.Find(pa.mLifeguardID);
            Sim s = d == null ? null : d.CreatedSim;
            return s != null && s.CurrentInteraction is Lifeguard.Rescue;
        }

        // The lifetime EA's body gets: the loop's own, or counted from EA's last reset.
        static float PdtLife(Lifeguard.PanicAttack pa, float life)
        {
            int[] c = PatchCounters();
            try
            {
                if (pa == null) return life;
                if ((bool)sPdtArrived.GetValue(pa)) { sPdt.Remove(pa); return life; }
                float timeout = (float)sPdtTimeout.GetValue(null);
                if (!(life >= timeout)) return life;
                PdtEntry e;
                sPdt.TryGetValue(pa, out e);
                float resetAt = e == null ? 0f : e.ResetAt;
                bool rescuing = PdtRescuing(pa);
                if (PanicDrownTimerCore.ResetsNow(life, resetAt, timeout, rescuing))
                {
                    if (e == null) { if (sPdt.Count >= kPdtMax) sPdt.Clear(); e = new PdtEntry(); sPdt[pa] = e; }
                    e.ResetAt = life; e.Counted = false;
                    return life;  // EA's body takes its Rescue branch and returns
                }
                if (e == null) return life;
                if (!PanicDrownTimerCore.GivesUpEarly(life, resetAt, timeout, rescuing))
                {
                    if (!rescuing) sPdt.Remove(pa);  // the restarted timeout ran out: EA's body ends the wait
                    return life;
                }
                if (!ShortcutOn("panicdrowntimer")) { c[kPdtWould]++; sPdt.Remove(pa); return life; }
                if (!e.Counted) { e.Counted = true; c[kPdtFixed]++; }
                return PanicDrownTimerCore.Effective(life, resetAt);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPdtErrors]++; }
            return life;
        }
    }
}

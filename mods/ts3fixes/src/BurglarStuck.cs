using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // burglarstuck (tuning kBurglarStuck, on by default; docs/2512; hooks install only when on at load, then follow the runtime switch). EA bug fix.
    //
    // [verified, decompiled PoliceSituation / BurglarSituation] After an arrest the burglar's situation is in WaitByCar
    // (autonomy off, walks to the police car) or WaitToBeApprehended (autonomy off, stands). Only PoliceSituation.Leave
    // collects him: GoToPoliceCar, GetInCarPassenger, then OnRoute exits his situation. Every other end of the police
    // situation leaves him standing for good: "Ask to Hang Out" with the cop (SetToSocializingState ends the service),
    // the cop deleted or reset (OnParticipantDeleted), Services EndService. WaitByCar and WaitToBeApprehended have no
    // alarm and no exit (WaitToBeFought has a 30-minute lot check; these two do not), and no situation overrides
    // OnReset, so the state survives saves.
    // Also Leave.OnRoute calls Exit() on the burglar's situation without a null check; when it is already gone the
    // NullReferenceException skips the police Exit() after it.
    //
    // Fix: (1) after PoliceSituation.CleanUp, a burglar it held whose situation is still in WaitByCar or
    // WaitToBeApprehended, and whom no other live police situation holds, gets EA's
    // BurglarSituation.SetToLeavingUnsuccessfulState (the state EA uses for a defeated burglar: it returns the stolen
    // goods and runs off to the hideout, EA's own leave path). (2) Leave.OnRoute: when the burglar's situation is
    // already gone, Leave's burglar field is cleared first, so EA's body skips the dead Exit() and still ends the police
    // situation. (3) Saves where he is already stuck: at world load, the same check over every burglar situation whose
    // lot has no live police situation. Burglars are never household Sims; no player order is touched.
    //
    // Counters: [13260] released after a police situation ended, [13261] released at world load, [13262] Leave.OnRoute
    // with the burglar's situation gone (EA would throw), [13263] errors, [14270] would: the switch is off at run time
    // and one of the three cases was seen (the detection is read-only; EA's code runs unchanged).
    // Check: BurglarStuckChecks.cs.
    public static partial class Fixes
    {
        const int kBsPolice = 13260, kBsLoad = 13261, kBsLeaveGone = 13262, kBsErrors = 13263, kBsWould = 14270;

        static readonly FieldInfo sBsPoliceBurglar = typeof(PoliceSituation).GetField("mBurglar", kInstAll);
        static readonly FieldInfo sBsLeaveBurglar = typeof(PoliceSituation.Leave).GetField("mBurglar", kInstAll);

        static void ApplyBurglarStuck()
        {
            if (!ShortcutOn("burglarstuck")) return;
            if (sBsPoliceBurglar == null || sBsLeaveBurglar == null) { PatchCounters()[kBsErrors]++; return; }
            Patch(typeof(PoliceSituation), "CleanUp", Type.EmptyTypes, typeof(BsPoliceHook), "CleanUpHook", "CleanUpOrig");
            Patch(typeof(PoliceSituation.Leave), "OnRoute", new Type[] { typeof(Sim), typeof(float) }, typeof(BsLeaveHook), "OnRouteHook", "OnRouteOrig");
            World.OnWorldLoadFinishedEventHandler -= BsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += BsWorldLoaded;
        }

        // Pure (also used by the check): is this burglar state one only a police Leave ends?
        internal static bool BsWaitState(Situation child)
        {
            return child is BurglarSituation.WaitByCar || child is BurglarSituation.WaitToBeApprehended;
        }

        // Pure: release him? Only from a waiting state, with nobody left to collect him.
        internal static bool BsShouldRelease(bool waiting, bool exited, bool heldByLivePolice)
        {
            return waiting && !exited && !heldByLivePolice;
        }

        static bool BsHeldByLivePolice(Sim burglar, Situation except)
        {
            foreach (PoliceSituation p in Situation.GetSituations<PoliceSituation>())
                if (p != null && p != except && !p.SituationExited && sBsPoliceBurglar.GetValue(p) == burglar) return true;
            return false;
        }

        static bool BsLotHasLivePolice(BurglarSituation b)
        {
            foreach (PoliceSituation p in Situation.GetSituations<PoliceSituation>())
                if (p != null && !p.SituationExited && p.Lot == b.Lot) return true;
            return false;
        }

        // EA's own leave path for a defeated burglar. True when he was released; with the switch off the same read-only
        // detection counts would and EA's state stays.
        static bool BsRelease(Sim burglar, Situation except)
        {
            if (burglar == null || burglar.HasBeenDestroyed) return false;
            BurglarSituation b = ServiceSituation.FindServiceSituationInvolving(burglar) as BurglarSituation;
            if (b == null || !BsShouldRelease(BsWaitState(b.Child), b.SituationExited, BsHeldByLivePolice(burglar, except))) return false;
            if (!ShortcutOn("burglarstuck")) { PatchCounters()[kBsWould]++; return false; }
            BurglarSituation.SetToLeavingUnsuccessfulState(burglar);
            return true;
        }

        static void BsWorldLoaded(object sender, EventArgs e)
        {
            Simulator.AddObject(new LoopTask(delegate { BsSweep(); }));
        }

        // World load: burglars stuck in a waiting state on a lot with no police situation.
        internal static int BsSweep()
        {
            int n = 0;
            try
            {
                foreach (BurglarSituation b in Situation.GetSituations<BurglarSituation>())
                {
                    if (b == null || b.SituationExited || !BsWaitState(b.Child) || BsLotHasLivePolice(b)) continue;
                    if (BsRelease(b.Worker, null)) { PatchCounters()[kBsLoad]++; n++; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBsErrors]++; }
            return n;
        }

        public class BsPoliceHook
        {
            public void CleanUpHook()
            {
                Sim burglar = null;
                try { burglar = sBsPoliceBurglar.GetValue(this) as Sim; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBsErrors]++; }
                CleanUpOrig();
                if (burglar == null) return;
                try
                {
                    if (BsRelease(burglar, (Situation)(object)this)) PatchCounters()[kBsPolice]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBsErrors]++; }
            }
            public void CleanUpOrig() { } // receives PoliceSituation.CleanUp's original body
        }

        public class BsLeaveHook
        {
            public void OnRouteHook(Sim actor, float x)
            {
                try
                {
                    Sim burglar = sBsLeaveBurglar.GetValue(this) as Sim;
                    if (burglar != null && ServiceSituation.FindServiceSituationInvolving(burglar) == null)
                    {
                        if (!ShortcutOn("burglarstuck")) PatchCounters()[kBsWould]++;
                        else
                        {
                            sBsLeaveBurglar.SetValue(this, null);
                            PatchCounters()[kBsLeaveGone]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBsErrors]++; }
                OnRouteOrig(actor, x);
            }
            public void OnRouteOrig(Sim actor, float x) { } // receives PoliceSituation.Leave.OnRoute's original body
        }
    }
}

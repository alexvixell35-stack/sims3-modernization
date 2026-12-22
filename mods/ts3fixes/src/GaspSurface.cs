using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // gaspsurface (tuning kGaspSurface, ON by default; docs/2159). Water/beach improvement (Island Paradise scuba).
    //
    // [verified, decompiled EndScubaDive.Run] "Return to surface" requests the posture's Idle state, then idles in
    // DoTimedLoop(ScubaDiving.kScubaEndScubaDiveIdleTime - time spent in the Idle request) = about 10 sim-minutes, then plays
    // InScuba + Surface and swaps the posture to SwimmingInPool. A player cancel is honoured only up to that point
    // (UserCanceled after the loop ends the Run before Surface).
    // [verified, BuffGaspingForAir / Shark.SharkAttack] A Sim out of air has GaspingForAir (60 sim-min; at its timeout
    // OnTimeout kills the Sim, DeathType ScubaDrown); its idle pushes EndScubaDive with chance kChanceToSurface every
    // 5-10 sim-min; a lost shark fight adds GaspingForAir + MauledByShark. The buff goes only in ScubaDiving.Reset, i.e. at
    // the posture change after Surface. So a gasping Sim treads water for 10 more sim-minutes before it surfaces, and one
    // whose surface push came late can run out the buff (and drown) inside that idle.
    //
    // Fix: when EndScubaDive.Run starts for a Sim in ScubaDiving posture that has GaspingForAir or MauledByShark, the
    // Sim gets ExitReason.Finished before EA's Run (whole-method wrap, EA's body runs unchanged). Run's only exit-reason
    // test before Surface is that DoTimedLoop (ExitReason.Default includes Finished), so the idle ends on its first pass
    // and EA's own InScuba / Surface / posture swap follow at once. EA's UserCanceled test after the loop is untouched: a
    // player cancel during the Idle request still stops the Run as today. Our Finished is removed again after Run; when
    // the Sim surfaced (and was not cancelled) the hook reports true, as EA's Run does after a full idle (EA's flag is
    // false because the loop ended on an exit reason; EndCommodityUpdates already ran with it). The tuning value
    // kScubaEndScubaDiveIdleTime is never written. All Sims (an EA-intent smoothing; nothing is skipped but an idle).
    //
    // Counters: [28688] idle skipped and surfaced (switch on), [28689] gasping Sim entered EndScubaDive with the switch off
    // (would skip), [28690] errors, [28691] armed but the Run did not surface (cancel or EA's early false), [28692] length of
    // the last such Run (either arm) in tenths of a sim-minute; 28693-28695 spare. Check: GaspSurfaceChecks.cs.
    public static partial class Fixes
    {
        const int kGsFixed = 28688, kGsWould = 28689, kGsErrors = 28690, kGsNoSurface = 28691, kGsLastTenths = 28692;
        static readonly Type sGsType = typeof(ScubaDiving).Assembly.GetType("Sims3.Gameplay.Scuba.EndScubaDive");
        static bool sGsPatched;

        static void ApplyGaspSurface()
        {
            if (!Instantiator.kGaspSurface) return;  // installed only when on at load (default ON); the runtime switch still gates it
            if (sGsType == null) { TunedLog("kGaspSurface", false, "gaspsurface: Sims3.Gameplay.Scuba.EndScubaDive not found"); return; }
            sGsPatched = Patch(sGsType, "Run", Type.EmptyTypes, typeof(GspHook), "RunHook", "RunOrig");
            TunedLog("kGaspSurface", sGsPatched, "gaspsurface EndScubaDive.Run wrap");
        }

        // Pure (also the check's rows): does this EndScubaDive.Run get the idle skipped? on = switch, diving = posture is
        // ScubaDiving, gasping = GaspingForAir or MauledByShark.
        internal static bool GsArm(bool on, bool diving, bool gasping) { return on && diving && gasping; }

        // the case: in EA's diving posture and out of air (or mauled by a shark)
        static bool GsCase(Sim a)
        {
            if (a == null || a.HasBeenDestroyed || !(a.Posture is ScubaDiving) || a.BuffManager == null) return false;
            return a.BuffManager.HasElement(BuffNames.GaspingForAir) || a.BuffManager.HasElement(BuffNames.MauledByShark);
        }

        public class GspHook
        {
            public bool RunHook()
            {
                int[] c = PatchCounters();
                Sim a = null;
                bool seen = false, armed = false;
                long t0 = 0;
                try
                {
                    a = ((InteractionInstance)(object)this).InstanceActor;
                    seen = GsCase(a);
                    if (seen)
                    {
                        t0 = SimClock.CurrentTicks;
                        if (GsArm(ShortcutOn("gaspsurface"), true, true))
                        {
                            if (!a.HasExitReason(ExitReason.Finished)) { a.AddExitReason(ExitReason.Finished); armed = true; }
                        }
                        else c[kGsWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGsErrors]++; armed = false; }
                bool r;
                try { r = RunOrig(); }
                finally
                {
                    if (armed) { try { a.RemoveExitReason(ExitReason.Finished); } catch (Exception) { c[kGsErrors]++; } }
                }
                if (!seen) return r;
                try
                {
                    c[kGsLastTenths] = (int)(SimClock.ConvertFromTicks(SimClock.CurrentTicks - t0, TimeUnit.Minutes) * 10f);
                    if (armed)
                    {
                        bool surfaced = !(a.Posture is ScubaDiving) && !a.HasExitReason(ExitReason.UserCanceled);
                        if (surfaced) { c[kGsFixed]++; return true; }
                        c[kGsNoSurface]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGsErrors]++; }
                return r;
            }
            public bool RunOrig() { return false; } // receives Sims3.Gameplay.Scuba.EndScubaDive.Run
        }
    }
}

using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.Seating;

namespace Ts3Fixes
{
    // sitonsimseat (local 2026-12-03, tuning kSitOnSimSeat, default ON since 2026-12-26: a player's log from 25 Dec 2026 shows this error at the same spot).
    // [verified, decompiled, and the script error of an Isla Paradiso natural run 2026-12-02] SitOnSim.Run (a pet sits on
    // a seated Sim's lap) starts the sync with the Sim, waits up to 60 minutes for it
    // (WaitForSynchronizationLevelWithSim), and then tests only that the Sim's posture is an ISeatPosture:
    // "if (!(Target.Posture is ISeatPosture { Seat: var seat })) return false;". The next statement reads
    // seat.RoutingSlot with no null test. SittingPosture.Seat is "Part.Target as Seat": a Sim on a dining chair has a
    // plain SitData part (ChairDining), not a Seat (Sofa, ChairLiving), so Seat is null there and Run throws a
    // NullReferenceException. The error's top frame is an object field load in Run, and the only field loads on something
    // other than the interaction itself near that offset are the two of seat.RoutingSlot.
    // [inferred] Definition.Test wants a MultiSeatObject, so the Sim changed to a single chair during the sync wait.
    // Fix: a NullReferenceException out of Run ends the interaction as false, the result of EA's own posture test one
    // statement earlier (no state changes between the two), but only when it is that missing seat: the Sim's posture is
    // an ISeatPosture with a null Seat and the pet's SynchronizationLevel is still Started (Run sets Routed after its two
    // routes, so later errors are rethrown). Anything else is rethrown unchanged (throw;), so EA's error and its script
    // error stay.
    // Household: an EA bug fix for every Sim: only the exception goes away, the interaction ends as EA ends it when the
    // posture test fails. No Sim is moved, reset or cancelled by the fix.
    // Limit: another NullReferenceException during the two routes, with the Sim on a seat-less chair by then, also ends
    // as false.
    // Counters [2756] interactions ended as false (missing seat), [2757] missing seats seen with the switch off (EA throws).
    public static partial class Fixes
    {
        const int cSos = 2756;

        static void ApplySitOnSimSeat()
        {
            Patch(typeof(SitOnSim), "Run", typeof(SitOnSimSeatHook), "RunHook", "RunOrig");
        }

        // true: EA's NullReferenceException at seat.RoutingSlot (a seat posture with no Seat, before the pet's routes)
        internal static bool SosNoSeat(bool seatPosture, bool seatNull, bool started) { return seatPosture && seatNull && started; }

        public class SitOnSimSeatHook : SitOnSim
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    if (!SosEnd(Actor, Target, ShortcutOn("sitonsimseat"))) throw;  // not the missing seat, or the switch is off: EA's error
                    return false;  // EA's own end one statement earlier (the posture is no seat posture)
                }
            }
            public bool RunOrig() { return false; } // receives SitOnSim.Run's original body
        }

        // After a NullReferenceException out of Run: true = it was the missing seat and the switch is on. Never throws
        // (an error here keeps EA's).
        static bool SosEnd(Sim actor, Sim target, bool on)
        {
            try
            {
                ISeatPosture p = target != null && !target.HasBeenDestroyed ? target.Posture as ISeatPosture : null;
                if (!SosNoSeat(p != null, p != null && p.Seat == null, actor != null && actor.SynchronizationLevel == Sim.SyncLevel.Started)) return false;
                if (!on) { PatchCounters()[cSos + 1]++; return false; }
                PatchCounters()[cSos]++;
                return true;
            }
            catch (Exception) { return false; }
        }

        // repro sitonsimseat-check: the decision with controls (read-only), the hook's live path, and the counters
        public static object SitOnSimSeatCheck(string what)
        {
            bool f = false, c = false;
            try { f = SosNoSeat(true, true, true); c = !SosNoSeat(false, false, true) && !SosNoSeat(true, false, true) && !SosNoSeat(true, true, false); } catch (Exception) { }
            return B12Check(what, "sitonsimseat", cSos, new string[] { "ended as false (missing seat)", "missing seat (switch off)" },
                CkLive("sitonsimseat"), "seat posture with no Seat: Run ends as false", f, "no seat posture, a Seat, or past the routes: EA's error", c);
        }
    }
}

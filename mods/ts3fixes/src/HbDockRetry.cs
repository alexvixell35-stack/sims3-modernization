using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hbdockretry (docs/2652, tuning kHbDockRetry, ON by default: an improvement, water/boats rule 12-22).
    //
    // [verified, decompiled Houseboat / Gangway] Houseboat.ReturnToPort routes the boat to the port gangway's lead slot, then
    // calls Gangway.EnableDockingFootprint(waitForPush: true): one push of every Sim off the docking footprint (EA's
    // PushSimsFromFootprint, gangway push), then, if any Sim still intersects the footprint (or the push failed), EA plays the
    // route-fail and returns false. The boat stays at sea beside its port; an NPC household tries again only at the next daily
    // alarm (NpcMovePortCallback), a player has to order Return To Port again. Houseboat.LeavePort runs the same one-shot
    // footprint step before it undocks. EnableDockingFootprint has no other callers.
    // Fix: when EA's step fails, for a Sim at the helm (the current task is a Sim: the helm interaction's actor) and for the
    // autopilot (no driver, the boat's own worker), wait kHdrWaitMinutes
    // sim-minutes and run EA's step again (its own push), up to kHdrTries more times. An exit reason on the driver (cancel,
    // higher-priority push) ends it at once with EA's failure; so does a gone driver. No Sim is moved by anything but EA's push.
    // For the autopilot the wait ends as EA's own WaitForSafeToRoute does: when a stop was asked for (mAutopilotStopRequested), or
    // when the boat or its goals are gone. A boat sent home without a driver (houseboathelmend docs/711, the end of a rental) has
    // nobody who could order the dock step again, so it needs the retry most (corrected 2026-12-22). Not a fake or a skip: it applies to all drivers, household included
    // (docs/1024); the player can cancel the wait like EA's own WaitForSafeToRoute.
    // The hook goes in only when the switch is on at load; flipped off at runtime it keeps EA's single try and counts "would".
    // Counters: [28720] docked after a retry (ReturnToPort), [28721] footprint cleared after a retry (LeavePort), [28722] would
    // (switch off), [28723] errors, [28724] gave up after kHdrTries (EA's failure), [28725] ended by the driver's exit reason,
    // [28726] neither a driver Sim nor the autopilot (EA's single try), [28727] retries run. The autopilot counts in the same slots. Check: HbDockRetryChecks.cs.
    public static partial class Fixes
    {
        const int kHdrReturn = 28720, kHdrLeave = 28721, kHdrWould = 28722, kHdrErrors = 28723, kHdrGaveUp = 28724, kHdrExit = 28725,
            kHdrNoDriver = 28726, kHdrRetries = 28727;
        static readonly FieldInfo sHdrStop = typeof(Houseboat).GetField("mAutopilotStopRequested", BindingFlags.Instance | BindingFlags.NonPublic);
        internal const int kHdrTries = 3;
        internal const float kHdrWaitMinutes = 2f;

        static void ApplyHbDockRetry()
        {
            if (!ShortcutOn("hbdockretry")) return;
            Patch(typeof(Gangway), "EnableDockingFootprint", new Type[] { typeof(bool), typeof(Sim[]).MakeByRefType() }, typeof(HdrHook), "EnableHook", "EnableOrig");
        }

        // Pure (also used by the check): retry once more? driver = a Sim at the helm or the autopilot; tries = retries already run.
        internal static bool HdrRetry(bool ok, bool waitForPush, bool driver, bool on, bool exit, int tries)
        {
            return !ok && waitForPush && driver && on && !exit && tries < kHdrTries;
        }

        static Sim HdrDriver()
        {
            IScriptProxy p = Simulator.GetProxy(Simulator.CurrentTask);
            return p != null ? p.Target as Sim : null;
        }

        // Is the wait over? A Sim at the helm: gone or any exit reason. Autopilot (s null): boat or goals gone, or a stop asked for.
        static bool HdrExit(Sim s, Houseboat hb)
        {
            if (s != null) return s.HasBeenDestroyed || s.HasExitReason(ExitReason.Default);
            return hb == null || hb.HasBeenDestroyed || HdrAutoEnds(hb.IsAutopiloting, sHdrStop == null || (bool)sHdrStop.GetValue(hb));
        }

        // Pure (also used by the check): the autopilot's wait ends without goals or with a stop.
        internal static bool HdrAutoEnds(bool autopiloting, bool stop) { return !autopiloting || stop; }

        // EA's own wait shape (WaitForSafeToRoute sleeps 10 ticks per round and stops on ExitReason.Default or the stop flag). false = over.
        static bool HdrWait(Sim driver, Houseboat hb)
        {
            DateAndTime until = SimClock.Add(SimClock.CurrentTime(), TimeUnit.Minutes, kHdrWaitMinutes);
            while (SimClock.CurrentTime() < until)
            {
                if (HdrExit(driver, hb)) return false;
                Simulator.Sleep(10u);
            }
            return !HdrExit(driver, hb);
        }

        public class HdrHook
        {
            public bool EnableHook(bool waitForPush, out Sim[] blockers)
            {
                bool ok = EnableOrig(waitForPush, out blockers);
                if (ok || !waitForPush) return ok;
                int[] c = PatchCounters();
                Gangway g = (Gangway)(object)this;
                Sim driver = null;
                bool leaving = false;
                Houseboat hb = null;
                try
                {
                    driver = HdrDriver();
                    hb = g.GetHouseboat();
                    if (driver == null && (hb == null || !hb.IsAutopiloting)) { c[kHdrNoDriver]++; return false; }
                    leaving = hb != null && hb.CurrentStatus == Houseboat.Status.Docked;  // LeavePort runs this step Docked, ReturnToPort beside the port
                    if (!ShortcutOn("hbdockretry")) { c[kHdrWould]++; return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHdrErrors]++; return false; }
                for (int tries = 0; HdrRetry(ok, true, true, ShortcutOn("hbdockretry"), HdrExit(driver, hb), tries); tries++)
                {
                    if (!HdrWait(driver, hb)) break;
                    c[kHdrRetries]++;
                    ok = EnableOrig(true, out blockers);
                    if (ok) { c[leaving ? kHdrLeave : kHdrReturn]++; return true; }
                }
                c[HdrExit(driver, hb) ? kHdrExit : kHdrGaveUp]++;
                return false;
            }
            public bool EnableOrig(bool waitForPush, out Sim[] blockers) { blockers = null; return false; } // the original
        }
    }
}

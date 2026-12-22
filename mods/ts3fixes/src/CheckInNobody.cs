using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // checkinnobody (tuning kCheckInNobody, ON by default: an improvement beyond EA's code, a notice only; docs/2808).
    //
    // [verified, decompiled Sims3.Gameplay.Objects.Resort.ResortFrontDesk+AskToCheckInOffLot.Run] "Check in" ordered from off
    // the resort lot routes to the front desk and then waits up to the tuning kTimeoutDuration (90 sim-minutes) for a clerk in
    // the AttendingResortFrontDesk posture. When none comes, Run ends its commodity updates and returns false: the player's
    // order just disappears, with no word why. EA already has the reason as a string, ResortFrontDesk:NobodyManning (the
    // greyed-out tooltip of AskToCheckInOffLotDisabledInteraction when the desk is closed or has no shift now).
    // Fix: after EA's Run returned false, when that was the clerk wait running out (Sim on the desk's lot, the wait took at
    // least kTimeoutDuration, no exit reason such as a cancel set, still nobody attending the desk), show EA's NobodyManning
    // string once as a notice. The order itself is untouched: nothing is skipped, retried or pushed.
    //
    // Counters: [30180] would (a timeout with the runtime switch off: no notice), [30181] fixed (notice shown), [30182] errors,
    // 30183-30189 spare. Check: CheckInNobodyChecks.cs.
    public static partial class Fixes
    {
        const int kCinWould = 30180, kCinFixed = 30181, kCinErrors = 30182;
        const string kCinString = "Gameplay/Objects/Miscellaneous/ResortFrontDesk:NobodyManning";

        static readonly Type sCinOffLot = typeof(ResortFrontDesk).GetNestedType("AskToCheckInOffLot", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sCinPosture = typeof(ResortFrontDesk).GetNestedType("AttendingResortFrontDesk", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sCinTimeout = sCinOffLot == null ? null : sCinOffLot.GetField("kTimeoutDuration", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyCheckInNobody()
        {
            if (!ShortcutOn("checkinnobody")) return;
            string missing = ((sCinOffLot == null ? "ResortFrontDesk.AskToCheckInOffLot " : "") + (sCinPosture == null ? "ResortFrontDesk.AttendingResortFrontDesk " : "")
                + (sCinTimeout == null ? "AskToCheckInOffLot.kTimeoutDuration" : "")).Trim();
            if (missing.Length > 0) { AppliedLog().Add("checkinnobody: not found: " + missing); return; }
            Patch(typeof(ResortFrontDesk).GetNestedType("AskToCheckInOffLot", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(CinHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): was a failed Run the clerk wait running out?
        internal static bool CinTimedOut(bool result, bool onDeskLot, float waitedMin, float timeoutMin, bool exitReason, bool attended)
        {
            return !result && onDeskLot && waitedMin >= timeoutMin && !exitReason && !attended;
        }

        static float CinTimeoutMin()
        {
            try { object v = sCinTimeout.GetValue(null); if (v is float) return (float)v; } catch (Exception) { }
            return 90f;
        }

        static bool CinAttended(ResortFrontDesk desk)
        {
            Sim clerk = desk.GetSimAttendingDesk();
            return clerk != null && clerk.Posture != null && sCinPosture.IsInstanceOfType(clerk.Posture);
        }

        public class CinHook
        {
            public bool RunHook()
            {
                float t0 = SimClock.ElapsedTime(TimeUnit.Minutes);
                bool r = RunOrig();
                if (r) return r;
                int[] c = PatchCounters();
                try
                {
                    InteractionInstance me = (object)this as InteractionInstance;
                    Sim actor = me != null ? me.InstanceActor : null;
                    ResortFrontDesk desk = me != null ? me.Target as ResortFrontDesk : null;
                    if (actor == null || desk == null || actor.HasBeenDestroyed || desk.LotCurrent == null) return r;
                    bool timedOut = CinTimedOut(r, actor.LotCurrent == desk.LotCurrent, SimClock.ElapsedTime(TimeUnit.Minutes) - t0, CinTimeoutMin(),
                        actor.HasExitReason(ExitReason.Default), CinAttended(desk));
                    if (!timedOut) return r;
                    if (!ShortcutOn("checkinnobody")) { c[kCinWould]++; return r; }
                    c[kCinFixed]++;
                    StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(kCinString), actor.ObjectId, desk.ObjectId,
                        StyledNotification.NotificationStyle.kGameMessageNegative));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCinErrors]++; }
                return r;
            }
            public bool RunOrig() { return false; } // receives ResortFrontDesk.AskToCheckInOffLot.Run's original body
        }
    }
}

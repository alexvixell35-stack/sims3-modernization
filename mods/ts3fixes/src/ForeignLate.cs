using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // foreignlate (docs/12542, on by default: EA bug fix). [read in decompiled ForeignVisitorsSituation, HostedSituation]
    // A visit from abroad waits until a host is home and only then sends the guests. From two hours after the booked time on,
    // the 15-minute pulse takes "nobody has arrived" for a no-show, also when the guests were sent a moment ago.
    // Fix, at ForeignVisitorsSituation.Pulse: no no-show while a sent guest is on the list, until 23:00 of the booked day (the
    // hour at which EA gives up sending them). EA's own failure path takes a guest who cannot come off the list. Nothing is
    // stored: the list, the arrival mark and the booked time are EA's saved fields.
    // [120503-120505] would / fixed / errors
    public static partial class Fixes
    {
        const int kFvlWould = 120503;
        const int kFvlGiveUpHour = 23;  // EA's fixed hour in TryInvite.InviteGuestsIfHostAtHome

        // from ApplyTuned
        static void ApplyForeignLate()
        {
            if (!ShortcutOn("foreignlate")) return;
            Patch(typeof(ForeignVisitorsSituation), "Pulse", typeof(ForeignLateHook), "PulseHook", "PulseOrig");
        }

        // Pure: EA's pulse would call the visit off, a sent guest may still come, and the give-up hour of the booked day is not over.
        internal static bool FvlWait(bool arrived, bool stillInviting, bool guestSent, long now, long earliestEnd, long start, long hour)
        {
            return !arrived && !stillInviting && guestSent && now >= earliestEnd && now < start - start % (24 * hour) + kFvlGiveUpHour * hour;
        }

        static bool FvlKeep(ForeignVisitorsSituation v)
        {
            try
            {
                if (v == null || v.SomeGuestsHaveArrived) return false;
                bool sent = false;
                foreach (Sim g in v.Guests) if (g != null && !g.HasBeenDestroyed) { sent = true; break; }
                if (!FvlWait(false, v.Child is ForeignVisitorsSituation.TryInvite, sent, SimClock.CurrentTime().Ticks, v.EarliestPossibleEndTime.Ticks,
                    v.StartTime.Ticks, SimClock.ConvertToTicks(1f, TimeUnit.Hours))) return false;
                bool on = ShortcutOn("foreignlate");
                PatchCounters()[on ? kFvlWould + 1 : kFvlWould]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFvlWould + 2]++; return false; }
        }

        public class ForeignLateHook
        {
            // Before the first arrival EA's pulse does nothing but the no-show, so a pulse that waits skips nothing else.
            public void PulseHook() { if (!FvlKeep((object)this as ForeignVisitorsSituation)) PulseOrig(); }
            public void PulseOrig() { } // receives ForeignVisitorsSituation.Pulse
        }
    }
}

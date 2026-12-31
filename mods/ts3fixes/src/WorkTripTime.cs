using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // worktriptime (docs/12625), ON by default (our own bug). No tuning change, no game method hooked.
    // EA remembers how long the last five trips to work took and sends the Sim off that much before the shift (Career.AverageTimeToReachWork,
    // Occupation.CreateGoToWorkHandle). A townie out of view is put at the door by our shortcuts, so EA stored about 5 minutes each time (clothes, door), and after
    // five shifts he was sent off just before the shift. Seen by the player, he then comes late by most of the trip.
    // Career.UpdateHistoryOfTimeTakeToReachWork stores only the first time of a shift. So the shortcut stores a time that fits the distance before EA
    // stores its own. Saves heal within five shifts.
    public static partial class Fixes
    {
        const int kWttWould = 121060;  // trips that will be stored too short (off) / stored with a time that fits (on) / errors
        const float kWttMaxHours = 1.5f;  // EA lets a Sim start up to 2 hours early

        // only while the check runs: Sim id -> hours that fit the distance, for each trip the shortcut took
        static System.Collections.Generic.Dictionary<ulong, float> sWttTrips;

        static void ApplyWorkTripTime()
        {
            AppliedLog().Add("worktriptime: a trip to work out of view counts with the time it would take (docs/12625)");
        }

        internal static float WttHours(float metres)
        {
            float h = UfPreCore.TravelMinutes(metres, true) / 60f;
            return h > kWttMaxHours ? kWttMaxHours : h;
        }

        // called right before a Sim is put at the building
        static void WttNote(Sim a, Vector3 goal)
        {
            try
            {
                if (a == null || !(a.CurrentInteraction is WorkInRabbitHole)) return;
                Career job = a.OccupationAsCareer;
                if (job == null) return;
                float fit = WttHours((goal - a.Position).Length());
                if (sWttTrips != null) sWttTrips[a.SimDescription.SimDescriptionId] = fit;
                if (!ShortcutOn("worktriptime")) { PatchCounters()[kWttWould]++; return; }
                job.UpdateHistoryOfTimeTakeToReachWork(fit);
                PatchCounters()[kWttWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWttWould + 2]++; }
        }
    }
}

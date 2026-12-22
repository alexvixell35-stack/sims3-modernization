using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // venuetotalonce (tuning kVenueTotalOnce, ON by default, exact efficiency; docs/3022).
    //
    // [verified, decompiled Sims3.Gameplay.Autonomy.MetaAutonomyManager] CalculateTotalDesiredNumSims (hourly alarm from
    // Autonomy, Edit Town changes, Sim.cs) builds the town's desired-population curve: for each of 24 hours, for each public
    // meta object, GetMetaAutonomyVenueType() + GetTuning(type) + tuning.DesiredNumSims(venue, hour, false). Venue type and
    // tuning do not depend on the hour (type getters read the object's own fields; GetTuning reads the startup tuning table
    // and the current world), and nothing in the loop writes them.
    // Fix (exact): the same method body with the (venue, tuning) pairs collected once, then the 24-hour loop over them: the
    // same DesiredNumSims calls in the same order, the same sums, the same day / night events, the same
    // sVenueToPlayerSimAtVenueMap set and cleared around the loop. Composes with venuememo (GetTuning memo, docs/97 H4):
    // GetTuning is still called through EA's entry, 1 time per venue instead of 24. lotprune (PruneLotsThatAreNotPlayerPreferred)
    // is another method. Off the sim thread, with the runtime switch off, or with a private field missing: EA's method.
    //
    // Counters: [31780] would (calls given to EA's method, runtime switch off), [31781] fixed (curves built by the hook),
    // [31782] errors (rethrown, as EA's own loop would), [31783] check mismatches (VenueTotalOnceCheck).
    public static partial class Fixes
    {
        const int kVtoWould = 31780, kVtoFixed = 31781, kVtoErrors = 31782, kVtoMismatch = 31783;
        static FieldInfo sVtoMap, sVtoCurve;  // MetaAutonomyManager.sVenueToPlayerSimAtVenueMap (internal), sTotalSimsRequired (private)

        static void ApplyVenueTotalOnce()
        {
            if (!ShortcutOn("venuetotalonce")) return;
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            sVtoMap = typeof(MetaAutonomyManager).GetField("sVenueToPlayerSimAtVenueMap", st);
            sVtoCurve = typeof(MetaAutonomyManager).GetField("sTotalSimsRequired", st);
            if (sVtoMap == null || sVtoCurve == null) { AppliedLog().Add("VenueTotalOnce: MetaAutonomyManager fields not found, not patched"); return; }
            Patch(typeof(MetaAutonomyManager), "CalculateTotalDesiredNumSims", Type.EmptyTypes, typeof(VtoHook), "CalcHook", "CalcOrig");
        }

        // EA's day / night events at the top of the method, unchanged.
        static void VtoEvents()
        {
            float h = SimClock.HoursPassedOfDay;
            float rise = World.GetSunriseTime();
            float set = World.GetSunsetTime();
            if (h >= rise && (double)h < (double)rise + 1.0) EventTracker.SendEvent(EventTypeId.kBecameDaytime);
            else if (h >= set && (double)h < (double)set + 1.0) EventTracker.SendEvent(EventTypeId.kBecameNighttime);
        }

        // True when the hour is inside one of the event windows (the check skips them: EA's method would send the event again).
        internal static bool VtoEventHour()
        {
            float h = SimClock.HoursPassedOfDay, rise = World.GetSunriseTime(), set = World.GetSunsetTime();
            return (h >= rise && (double)h < (double)rise + 1.0) || (h >= set && (double)h < (double)set + 1.0);
        }

        // EA's curve body with the venue type and tuning read once per venue.
        static void VtoCurve()
        {
            try
            {
                sVtoMap.SetValue(null, new Dictionary<IMetaObject, bool>());
                List<IMetaObject> venues = new List<IMetaObject>();
                List<MetaAutonomyTuning> tunings = new List<MetaAutonomyTuning>();
                foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
                {
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v.GetMetaAutonomyVenueType());
                    if (t == null) continue;  // EA skips a venue with no tuning in every hour
                    venues.Add(v);
                    tunings.Add(t);
                }
                Vector2[] points = new Vector2[24];
                for (int i = 0; i < 24; i++)
                {
                    float sum = 0f;
                    float hour = i;
                    for (int k = 0; k < venues.Count; k++)
                    {
                        float n = tunings[k].DesiredNumSims(venues[k], hour, false);
                        sum += n;
                    }
                    points[i] = new Vector2(hour, sum);
                }
                sVtoCurve.SetValue(null, new DesireCurve(points));
            }
            finally
            {
                sVtoMap.SetValue(null, null);
            }
        }

        public class VtoHook
        {
            public static void CalcHook()
            {
                if (sVtoCurve == null || OnWorker()) { CalcOrig(); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("venuetotalonce")) { c[kVtoWould]++; CalcOrig(); return; }
                VtoEvents();
                try { VtoCurve(); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVtoErrors]++; throw; }  // the exception EA's own loop would throw (same calls)
                c[kVtoFixed]++;
            }
            public static void CalcOrig() { } // receives MetaAutonomyManager.CalculateTotalDesiredNumSims's original body
        }
    }
}
